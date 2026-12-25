using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Reflection;
namespace SkinAdapter {

// Run the launcher's own importer against a private copy of its registry.
// Nothing in the real installation changes until Plan.Commit.
public static class NativeImport {
    static Assembly Load(string app,string name,string expected){
        var path=IO.Safe(Path.Combine(app,"NightreignModLauncher."+name+".dll"));
        IO.Require(IO.Hash(IO.Read(path))==expected,"当前启动器组件尚未验证，已停止导入 "+name);
        return Assembly.LoadFrom(path);
    }
    static object Service(string app,string data){
        Load(app,"Core","06a07afe48e4fcf83a98e1c5d04af749beff5d66dbd66f1e291ae0ac1a1e3172");
        var lib=Load(app,"Infrastructure","ad8009e7c483aab0aeba1cb2e232adb28a4a11108663641a4d501c5f2e41dfba");
        var paths=Activator.CreateInstance(lib.GetType("NightreignModLauncher.Infrastructure.DataPaths"),new object[]{data});
        return Activator.CreateInstance(lib.GetType("NightreignModLauncher.Infrastructure.Services.SkinService"),new[]{paths});
    }
    static JsonElement Call(object svc,string name,params object[] args){
        try{return Util.Parse(JsonSerializer.Serialize(svc.GetType().GetMethod(name).Invoke(svc,args)));}
        catch(TargetInvocationException e){throw new InvalidDataException(e.InnerException.Message,e.InnerException);}
    }
    public static string Fingerprint(Plan plan,Package p){return Run(plan,p,true);}
    public static string Prepare(Plan plan,Package p){return Run(plan,p,false);}
    static string Run(Plan plan,Package p,bool inspect){
        string temp=Path.Combine(Path.GetTempPath(),"Hachimi-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try{
            string zip=Path.Combine(temp,"parts.zip");
            p.ExportModels(zip);
            string app=Directory.GetParent(plan.Root).FullName;
            string game=IO.Json(plan.Get("settings-v1.json")).Str("gameDirectory");
            IO.Require(File.Exists(Path.Combine(game,"nightreign.exe")),"请先在基米包设置中指定游戏路径");
            var parked=inspect?new JsonElement[0]:plan.Disabled();
            var before=inspect?new JsonElement[0]:plan.Installed().Concat(parked).ToArray();
            IO.Require(before.Select(x=>x.Num("slot")).Distinct().Count()==before.Length,"停用的槽位已被占用，请核对登记");
            string data=Path.Combine(temp,"Data"),registry=Path.Combine(data,Plan.Registry);
            Directory.CreateDirectory(Path.GetDirectoryName(registry));
            if(!inspect&&plan.Get(Plan.Registry)!=null)File.WriteAllBytes(registry,Availability.WithRows(plan.Get(Plan.Registry),before));
            var svc=Service(app,data);
            var scan=Call(svc,"UserInspect",zip,game);
            var sets=scan.GetProperty("sets").EnumerateArray().ToArray();
            IO.Require(sets.Length==1,"启动器没有识别出唯一模型");
            var set=sets[0];
            IO.Require(set.Str("status")=="ok","启动器不允许导入 "+set.Str("status"));
            IO.Require(set.Num("model").ToString()==p.Source,"模型编号不一致");
            string label=p.Source=="7154"&&p.Profile!=null?"灰姑娘":p.Name;
            if(label.Length>40)label=label.Substring(0,40);
            Call(svc,"UserImport",zip,new[]{new ValueTuple<string,string>(set.Str("key"),label)},game);
            var bytes=IO.Read(registry);
            var doc=IO.Json(bytes);
            var rows=doc.GetProperty("skins").EnumerateArray().ToArray();
            IO.Require(doc.Str("schema")=="EldenNR.UserSkins.v1"&&rows.Length==before.Length+1,"登记数量异常");
            foreach(var r in before)
                IO.Require(rows.Any(q=>System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(q.GetRawText()),System.Text.Json.Nodes.JsonNode.Parse(r.GetRawText()))),"启动器试图修改已有登记，已取消");
            var row=rows.Single(q=>before.All(r=>q.Num("slot")!=r.Num("slot")));
            int slot=row.Num("slot");
            IO.Require(slot>=0&&slot<10&&row.Num("model")==7900+slot&&row.Num("source").ToString()==p.Source,"槽位异常");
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
        }finally{Directory.Delete(temp,true);}
    }
}
}
