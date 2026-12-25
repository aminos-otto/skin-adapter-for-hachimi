using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Runtime.Loader;
namespace SkinAdapter {

// Run the launcher's own importer against a private copy of its registry.
// Nothing in the real installation changes until Plan.Commit.
public static class NativeImport {
    // Scope assembly resolution to one import, including when the player switches installations.
    internal sealed class Launcher : AssemblyLoadContext {
        readonly string app;
        object service;
        MethodInfo inspect,import;
        public Launcher(string folder):base("SkinAdapter.Import",true){app=IO.Safe(folder);}
        Assembly Component(string suffix){
            var name="NightreignModLauncher."+suffix;
            var path=IO.Safe(Path.Combine(app,name+".dll"));
            IO.Require(File.Exists(path),"缺少基米包组件 "+name);
            using(var file=File.OpenRead(path)){
                var lib=LoadFromStream(file);
                IO.Require(lib.GetName().Name==name,"组件名称异常 "+name);
                return lib;
            }
        }
        public void Open(string data){
            Component("Core");
            var lib=Component("Infrastructure");
            var paths=lib.GetType("NightreignModLauncher.Infrastructure.DataPaths");
            var type=lib.GetType("NightreignModLauncher.Infrastructure.Services.SkinService");
            IO.Require(paths!=null&&type!=null,"基米包缺少皮肤导入服务");
            var ctor=paths.GetConstructor(new[]{typeof(string)});
            var factory=type.GetConstructor(new[]{paths});
            IO.Require(ctor!=null&&factory!=null,"基米包皮肤服务初始化接口已变化");
            inspect=Find(type,"UserInspect",typeof(string),typeof(string));
            import=Find(type,"UserImport",typeof(string),typeof(IReadOnlyList<ValueTuple<string,string>>),typeof(string));
            service=factory.Invoke(new[]{ctor.Invoke(new object[]{data})});
        }
        internal static MethodInfo Find(Type type,string name,params Type[] args){
            var method=type.GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.ExactBinding,null,args,null);
            IO.Require(method!=null&&!method.ContainsGenericParameters&&method.ReturnType!=typeof(void)&&
                !typeof(System.Threading.Tasks.Task).IsAssignableFrom(method.ReturnType),"基米包导入接口不兼容 "+name);
            return method;
        }
        object Call(MethodInfo method,params object[] args){
            try{return method.Invoke(service,args);}
            catch(TargetInvocationException e){throw new InvalidDataException(e.InnerException.Message,e.InnerException);}
        }
        public JsonElement Inspect(string zip,string game){
            var data=Call(inspect,zip,game);
            return Util.Parse(JsonSerializer.Serialize(data,new JsonSerializerOptions()));
        }
        public void Import(string zip,string key,string label,string game){
            Call(import,zip,new[]{new ValueTuple<string,string>(key,label)},game);
        }
    }
    public static string Fingerprint(Plan plan,Package p){return Run(plan,p,true);}
    public static string Prepare(Plan plan,Package p){return Run(plan,p,false);}
    static string Run(Plan plan,Package p,bool inspect){
        string temp=Path.Combine(Path.GetTempPath(),"Hachimi-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var svc=new Launcher(Directory.GetParent(plan.Root).FullName);
        try{
            string zip=Path.Combine(temp,"parts.zip");
            p.ExportModels(zip);
            string game=IO.Json(plan.Get("settings-v1.json")).Str("gameDirectory");
            IO.Require(File.Exists(Path.Combine(game,"nightreign.exe")),"请先在基米包设置中指定游戏路径");
            var parked=inspect?new JsonElement[0]:plan.Disabled();
            var before=inspect?new JsonElement[0]:plan.Installed().Concat(parked).ToArray();
            IO.Require(before.Select(x=>x.Num("slot")).Distinct().Count()==before.Length,"停用的槽位已被占用，请核对登记");
            string data=Path.Combine(temp,"Data"),registry=Path.Combine(data,Plan.Registry);
            Directory.CreateDirectory(Path.GetDirectoryName(registry));
            if(!inspect&&plan.Get(Plan.Registry)!=null)File.WriteAllBytes(registry,Availability.WithRows(plan.Get(Plan.Registry),before));
            svc.Open(data);
            var scan=svc.Inspect(zip,game);
            var sets=scan.GetProperty("sets").EnumerateArray().ToArray();
            IO.Require(sets.Length==1,"启动器没有识别出唯一模型");
            var set=sets[0];
            IO.Require(set.Str("status")=="ok","启动器不允许导入 "+set.Str("status"));
            IO.Require(set.Num("model").ToString()==p.Source,"模型编号不一致");
            string label=p.Source=="7154"&&p.Profile!=null?"灰姑娘":p.Name;
            if(label.Length>40)label=label.Substring(0,40);
            svc.Import(zip,set.Str("key"),label,game);
            var bytes=IO.Read(registry);
            var doc=IO.Json(bytes);
            var rows=doc.GetProperty("skins").EnumerateArray().ToArray();
            IO.Require(doc.Str("schema")=="EldenNR.UserSkins.v1"&&rows.Length==before.Length+1,"登记数量异常");
            foreach(var r in before)
                IO.Require(rows.Any(q=>System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(q.GetRawText()),System.Text.Json.Nodes.JsonNode.Parse(r.GetRawText()))),"启动器试图修改已有登记，已取消");
            var row=rows.Single(q=>before.All(r=>q.Num("slot")!=r.Num("slot")));
            int slot=row.Num("slot");
            IO.Require(slot>=0&&slot<10&&row.Num("model")==7900+slot&&row.Num("source").ToString()==p.Source,"槽位异常");
            IO.Require(!string.IsNullOrWhiteSpace(row.Str("print"))&&row.GetProperty("files").GetArrayLength()>0,"导入结果缺少指纹或模型");
            if(inspect)return row.Str("print");
            IO.Require(!parked.Any(r=>r.Str("print")==row.Str("print")),"此皮肤已停用，请到已安装列表勾选启用");
            var repeated=before.Where(r=>r.Str("print")==row.Str("print")).ToArray();
            string result;
            if(repeated.Length>0){
                IO.Require(repeated.Length==1,"已有多份相同登记");
                result="已安装 · "+repeated[0].Num("model");
            }else{
                foreach(var f in row.GetProperty("files").EnumerateArray()){
                    string n=f.Str("name");
                    IO.Require(Package.Part.Match(n).Groups[2].Value==(7900+slot).ToString(),"导入文件名异常");
                    string rel="Skins/_user/content/parts/"+n;
                    byte[] b=IO.Read(Path.Combine(data,rel));
                    IO.Require(b!=null&&IO.Hash(b)==f.Str("sha256"),"转换结果校验失败");
                    IO.Require(plan.Get(rel)==null,"已有同名模型 "+n);
                    plan.Put(rel,b);
                }
                plan.Put(Plan.Registry,parked.Length==0?bytes:Availability.WithRows(bytes,rows.Where(r=>!parked.Any(x=>x.Num("slot")==r.Num("slot")))));
                result="新安装 · "+row.Num("model");
            }
            if(p.Profile!=null){
                string status=Adapter.Prepare(plan,p);
                IO.Require(status!="待导入模型","附加配置与导入结果不匹配");
                result+=" · "+status;
            }
            if(scan.Num("badMaterialCount")>0)result+=" · 部分材质无法使用";
            return result;
        }catch(KeyNotFoundException ex){throw new InvalidDataException("基米包返回的数据缺少必要字段",ex);}
        finally{svc.Unload();Directory.Delete(temp,true);}
    }
}
}
