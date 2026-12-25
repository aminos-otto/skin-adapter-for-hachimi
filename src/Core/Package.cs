using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SkinAdapter {

public static class IO {
    public static void Require(bool ok,string why) {
        if(!ok) throw new InvalidDataException(why);
    }
    public static string Hash(byte[] data) {
        if(data==null) return "-";
        using(var h=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(h.ComputeHash(data)).Replace("-","").ToLowerInvariant();
    }
    public static string Text(byte[] data){return new UTF8Encoding(false,true).GetString(data).TrimStart('\uFEFF');}
    public static byte[] Bytes(string s){return Encoding.UTF8.GetBytes(s);}
    public static JsonElement Json(byte[] data){return Util.Parse(Text(data));}
    public static string Str(this JsonElement o,string k){return o.GetProperty(k).GetString();}
    public static int Num(this JsonElement o,string k){return o.GetProperty(k).GetInt32();}
    public static string Safe(string path){
        path=Path.GetFullPath(path);
        for(string p=path;p!=null;p=Path.GetDirectoryName(p)){
            if(File.Exists(p)||Directory.Exists(p))
                Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"不支持链接 "+p);
        }
        return path;
    }
    public static byte[] Read(string path){
        var file=new FileInfo(Safe(path));
        if(!file.Exists)return null;
        Require(file.Length<200000000,"文件过大 "+path);
        return File.ReadAllBytes(path);
    }
}
public sealed class Package {
    public string PathName,Name,Source,Kind,Profile,Manifest;
    public int Programs,Depth;
    public readonly Dictionary<string,byte[]> Files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    public static readonly Regex Part=new Regex(@"^(hd|bd|am|lg)_m_(\d{4})(_l)?\.partsbnd\.dcx$",RegexOptions.IgnoreCase);
    long remaining=500000000;
    int entries=2048;
    public IEnumerable<string> Parts {get{return Files.Keys.Where(x=>Part.IsMatch(x));}}
    public string Identity {get{return IO.Hash(IO.Bytes(string.Join("|",Parts.OrderBy(n=>n).Select(n=>n+IO.Hash(Files[n])))));}}
    void Add(string name,long size,Func<Stream> open,int depth){
        IO.Require(--entries>=0 && depth<=3,"压缩层数或文件数量超限");
        Depth=Math.Max(depth,Depth);
        name=name.Replace('\\','/');
        IO.Require(!name.StartsWith("/")&&!name.Contains(":")&&!name.Split('/').Contains(".."),"不安全的包路径");
        name=Path.GetFileName(name);
        var ext=Path.GetExtension(name).ToLowerInvariant();
        if(new[]{".exe",".dll",".cmd",".bat",".ps1",".vbs",".js"}.Contains(ext)){Programs++;return;}
        if(!new[]{".zip",".dcx",".json",".tsv",".bin",".voice",".png"}.Contains(ext))return;
        IO.Require(size>0 && size<180000000 && (remaining-=size)>=0,"资源大小异常 "+name);
        byte[] data=new byte[(int)size];
        using(var input=open()){
            for(int i=0;i<data.Length;){
                int n=input.Read(data,i,data.Length-i);
                IO.Require(n>0,"资源截断"); i+=n;
            }
            IO.Require(input.ReadByte()==-1,"资源长度不匹配");
        }
        if(ext==".zip"){
            using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read))
                foreach(var e in zip.Entries)Add(e.FullName,e.Length,e.Open,depth+1);
            return;
        }
        if(ext==".dcx"&&!Part.IsMatch(name))return;
        IO.Require(!Files.ContainsKey(name),"同名资源，请一次选择一套 "+name);
        Files.Add(name,data);
        if(ext==".json"){
            var j=IO.Json(data);
            JsonElement schema,fp;
            if(j.ValueKind!=JsonValueKind.Object)return;
            if(j.TryGetProperty("schema",out schema)&&schema.GetString()=="EldenNR.PoseRetarget.Profile.v1"){
                IO.Require(Profile==null,"存在多份骨架"); Profile=name;
            }
            if(j.TryGetProperty("fingerprint",out fp)&&name=="manifest.json")Manifest=name;
        }
    }
    void Folder(string dir,int level){
        IO.Require(level<=6,"目录过深");
        foreach(var f in new DirectoryInfo(IO.Safe(dir)).EnumerateFileSystemInfos()){
            IO.Safe(f.FullName);
            if(f is DirectoryInfo){IO.Require(--entries>0,"目录过多");Folder(f.FullName,level+1);}
            else {var file=(FileInfo)f;Add(file.Name,file.Length,file.OpenRead,0);}
        }
    }
    public static Package Inspect(string path){
        var p=new Package{PathName=IO.Safe(path),Name=Path.GetFileNameWithoutExtension(path)};
        if(Directory.Exists(path)){p.Name=new DirectoryInfo(path).Name;p.Folder(path,0);}
        else {var f=new FileInfo(path);p.Add(f.Name,f.Length,f.OpenRead,0);}
        var ids=p.Parts.Select(n=>Part.Match(n).Groups[2].Value).Distinct().ToArray();
        IO.Require(ids.Length==1 && p.Parts.Any(n=>!Part.Match(n).Groups[3].Success),"请选择含一套完整模型的目录或包");
        p.Source=ids[0];
        foreach(string n in p.Parts){
            var d=p.Files[n];
            IO.Require(d.Length>76 && Encoding.ASCII.GetString(d,0,4)=="DCX\0" &&
               (uint)System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(d,32))<=d.Length-76,"无效 DCX "+n);
        }
        p.Kind=p.Profile==null?"仅外观":p.Manifest==null?"独立骨架":"骨架 / 表情 / 语音";
        if(p.Manifest!=null){
            var m=IO.Json(p.Files[p.Manifest]);
            foreach(var f in m.GetProperty("files").EnumerateObject())
                IO.Require(IO.Hash(p.Files[f.Name])==f.Value.GetString(),"校验失败 "+f.Name);
            foreach(var n in p.Parts)
                IO.Require(IO.Hash(p.Files[n])==m.GetProperty("parts").GetProperty(n.Substring(0,2)).Str("sha256"),"模型校验失败");
            p.Name=m.Str("skin");
        }
        return p;
    }
    public void ExportModels(string output){
        using(var zip=new ZipArchive(new FileStream(output,FileMode.CreateNew),ZipArchiveMode.Create))
            foreach(var n in Parts)
                using(var stream=zip.CreateEntry("parts/"+n,CompressionLevel.NoCompression).Open())
                    stream.Write(Files[n],0,Files[n].Length);
    }
}
}
