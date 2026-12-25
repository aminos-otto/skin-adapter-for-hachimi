using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SkinAdapter {

public sealed class Plan {
    public const string Pose="Runtime/Native/SponsorPose/pose-retarget/";
    public const string Icons="Runtime/Native/WardrobePanel/WardrobePanel/icons/";
    public const string Voices="Skins/_voices/";
    public const string Registry="Skins/_user/user-skins.json";
    public readonly string Root,Store,Version;
    readonly Dictionary<string,byte[]> old=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,byte[]> edits=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> Changes {get{return edits.Keys;}}
    public Plan(string root){
        Root=IO.Safe(root);
        Store=IO.Safe(Path.Combine(root,"../../../SkinAdapterBackups"));
        Version=IO.Json(Get("Runtime/release-version.json")).Str("releaseId");
    }
    string Resolve(string rel){
        IO.Require(!rel.Contains("..")&&!rel.Contains(":")&&!rel.Contains("\\")&&!Path.IsPathRooted(rel),"非法路径");
        return IO.Safe(Path.Combine(Root,rel));
    }
    internal byte[] Get(string rel){
        if(edits.ContainsKey(rel))return edits[rel];
        if(!old.ContainsKey(rel))old[rel]=IO.Read(Resolve(rel));
        return old[rel];
    }
    internal void Put(string rel,byte[] data,bool restore=false){
        IO.Require(rel==Registry||rel==Availability.Shelf||Regex.IsMatch(rel,@"^(Skins/_user/content|SkinAdapterDisabled)/parts/(hd|bd|am|lg)_m_790[0-9](_l)?\.partsbnd\.dcx\z")||
            Regex.IsMatch(rel,"^("+Pose+@"(config\.toml|[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\.json|expressions/(faces\.tsv|[\w-]+-morph\.bin))|"+Icons+@"\d+\.png|"+Voices+@"\d+-1\.0\.0-full\.nrvoice)\z"),"不允许的写入 "+rel);
        var prior=Get(rel);
        if(IO.Hash(data)==IO.Hash(prior))return;
        IO.Require(restore||prior==null||rel==Registry||rel==Pose+"config.toml"||rel==Pose+"expressions/faces.tsv","已有不同文件 "+rel);
        edits[rel]=data;
    }
    public JsonElement[] Installed(){
        byte[] b=Get(Registry);
        if(b==null)return new JsonElement[0];
        var j=IO.Json(b);
        IO.Require(j.Str("schema")=="EldenNR.UserSkins.v1","未知登记格式");
        return j.GetProperty("skins").EnumerateArray().ToArray();
    }
    public Plan RestoreLast(){
        IO.Require(Directory.Exists(Store),"没有完成的备份");
        string dir=Directory.GetDirectories(IO.Safe(Store)).OrderByDescending(p=>p).FirstOrDefault(p=>File.Exists(Path.Combine(p,"done")));
        IO.Require(dir!=null,"没有完成的备份");
        var rows=IO.Json(IO.Read(Path.Combine(dir,"changes.json")));
        IO.Require(rows.Str("registry")==IO.Hash(Get(Registry)) && rows.Str("version")==Version,"版本或登记已变化，不回写旧备份");
        int i=0;
        foreach(var r in rows.GetProperty("files").EnumerateArray()){
            var rel=r.Str("path");
            var data=IO.Read(Path.Combine(dir,(i++).ToString()));
            IO.Require(IO.Hash(data)==r.Str("before")&&IO.Hash(Get(rel))==r.Str("after"),"文件有变化 "+rel);
            Put(rel,data,true);
        }
        return this;
    }
    static void Write(string p,byte[] data){
        if(data==null){File.Delete(p);return;}
        Directory.CreateDirectory(Path.GetDirectoryName(p));
        string tmp=p+"."+Guid.NewGuid().ToString("N");
        try {File.WriteAllBytes(tmp,data);File.Move(tmp,p,true);}
        finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
    public string Commit(){
        if(edits.Count==0)return "";
        foreach(var n in new[]{"NightreignModLauncher","nightreign","LauncherEntry","HajimiMod","start_protected_game"})
            IO.Require(System.Diagnostics.Process.GetProcessesByName(n).Length==0,"请先退出游戏和启动器 "+n);
        return WritePlan();
    }
    internal string WritePlan(){
        Get(Registry);
        foreach(var row in old)IO.Require(IO.Hash(IO.Read(Resolve(row.Key)))==IO.Hash(row.Value),"预览已过期 "+row.Key);
        string dir=IO.Safe(Path.Combine(Store,DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff")+"-"+Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(dir);
        var rows=new List<object>();
        foreach(var kv in edits){
            var prev=old[kv.Key];
            if(prev!=null)File.WriteAllBytes(Path.Combine(dir,rows.Count.ToString()),prev);
            rows.Add(new {path=kv.Key,before=IO.Hash(prev),after=IO.Hash(kv.Value)});
        }
        File.WriteAllText(Path.Combine(dir,"changes.json"),JsonSerializer.Serialize(new {version=Version,registry=IO.Hash(Get(Registry)),files=rows}));
        var written=new Stack<string>();
        try{
            foreach(var kv in edits){
                string file=Resolve(kv.Key);
                IO.Require(IO.Hash(IO.Read(file))==IO.Hash(old[kv.Key]),"写入前发生变化 "+kv.Key);
                Write(file,kv.Value);written.Push(kv.Key);
                IO.Require(IO.Hash(IO.Read(file))==IO.Hash(kv.Value),"写入验证失败");
            }
            File.WriteAllText(Path.Combine(dir,"done"),"ok");
        }catch(Exception failure){
            var errors=new List<Exception>{failure};
            foreach(var rel in written){
                try{
                    string file=Resolve(rel);
                    IO.Require(IO.Hash(IO.Read(file))==IO.Hash(edits[rel]),"文件已被其他程序更改 "+rel);
                    Write(file,old[rel]);
                    IO.Require(IO.Hash(IO.Read(file))==IO.Hash(old[rel]),"回滚校验失败 "+rel);
                }catch(Exception recovery){
                    errors.Add(new IOException(rel+" 回滚失败",recovery));
                }
            }
            if(errors.Count>1)throw new AggregateException("部分文件未能还原，请保留备份 "+dir,errors);
            throw;
        }
        return dir;
    }
}
}
