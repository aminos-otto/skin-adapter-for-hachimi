using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SkinAdapter {

public static class Adapter {
    const string P=Plan.Pose;
    public static string Prepare(Plan plan,Package p){
        if(p.Profile==null)return "仅外观，请使用原启动器登记";
        var reg=plan.Installed();
        bool full=p.Manifest!=null;
        JsonElement m=full?IO.Json(p.Files[p.Manifest]):default(JsonElement);
        var rows=reg.Where(r=>r.Num("source").ToString()==p.Source && (!full||r.Str("print")==m.Str("fingerprint"))).ToArray();
        if(rows.Length==0)return "待导入模型";
        IO.Require(rows.Length==1,"同编号登记有多项");
        var row=rows[0];
        int slot=row.Num("slot"),model=7900+slot;
        IO.Require(slot>=0&&slot<10&&row.Num("model")==model&&reg.Count(r=>r.Num("slot")==slot||r.Num("model")==model)==1,"槽位冲突");
        var files=row.GetProperty("files").EnumerateArray().ToArray();
        IO.Require(files.Length==8&&files.Select(t=>t.Str("name")).Distinct().Count()==8,"需完整四部件登记");
        foreach(var file in files){
            string n=file.Str("name"),hash=file.Str("sha256").ToLowerInvariant();
            IO.Require(Package.Part.IsMatch(n)&&Package.Part.Match(n).Groups[2].Value==model.ToString()&&
                IO.Hash(plan.Get("Skins/_user/content/parts/"+n))==hash,"模型不符，请重新导入 "+n);
            if(full)IO.Require(m.GetProperty("models")[slot].Str(n)==hash,"已安装模型与清单不同");
        }
        if(!full){
            IO.Require(p.Source=="7154" && p.Parts.Count()==4 && p.Parts.All(n=>!n.Contains("_l.")) &&
               row.Str("name").Contains("灰姑娘"),"独立骨架仅试配原编号 7154，请将登记名设为灰姑娘");
        }
        var ids=Enumerable.Range(0,10).Select(i=>1720001+i*100+slot).ToArray();
        string text=IO.Text(p.Files[p.Profile]);
        var doc=Util.Parse(text);
        IO.Require(doc.GetProperty("source").GetArrayLength()==150,"源骨架结构未知");
        string name;
        if(full){
            IO.Require(p.Profile=="Maple-7902-Dim2.json","未知增强包骨架");
            IO.Require(p.Source=="7902"&&row.Num("hero")==-1&&doc.GetProperty("target").GetArrayLength()==430,"未支持的增强包");
            name=p.Profile.Replace("7902",model.ToString());
            text=text.Replace(Path.GetFileNameWithoutExtension(p.Profile),Path.GetFileNameWithoutExtension(name));
            var facial=doc.GetProperty("facial");
            var morph=facial.Str("profileAsset");
            IO.Require(morph=="expressions/maple-dim-2-morph.bin"&&facial.Str("eventAsset")=="expressions/events.tsv","表情路径异常");
            var data=(byte[])p.Files[Path.GetFileName(morph)].Clone();
            for(int i=0;i<10;i++){
                int src=1720003+i*100;
                IO.Require(BitConverter.ToInt32(data,144+4*i)==src,"表情索引错误");
                BitConverter.GetBytes(ids[i]).CopyTo(data,144+4*i);
                text=Regex.Replace(text,@"(?m)^([ \t]*)"+src+@"(?=,?\s*$)",match=>match.Groups[1].Value+ids[i]);
            }
            plan.Put(P+morph,data);
            Faces(plan,p,m);
            Voice(plan,p);
        }else{
            IO.Require(doc.GetProperty("skinIds").GetArrayLength()==0&&doc.Str("name")=="Cinderella 2.0"&&
                doc.GetProperty("target").GetArrayLength()==255,"灰姑娘配置不匹配");
            name="Cinderella-"+model+".json";
            text=Regex.Replace(text,"\"skinIds\"\\s*:\\s*\\[\\s*\\]","\"skinIds\": ["+string.Join(",",ids)+"]");
        }
        IO.Require(Util.Parse(text).GetProperty("skinIds").EnumerateArray().Select(x=>x.GetInt32()).SequenceEqual(ids),"绑定不匹配");
        Register(plan,name,IO.Bytes(text),ids);
        return (full?"枫糖":"灰姑娘（实验性，核对登记）")+" · "+model;
    }
    static void Register(Plan plan,string name,byte[] data,int[] ids){
        const string cfg=P+"config.toml";
        var raw=IO.Text(plan.Get(cfg));
        string[] chunks=raw.Split(new[]{"[[profiles]]"},StringSplitOptions.None);
        IO.Require(chunks.Length>1&&chunks[0].Contains("schema = \"EldenNR.PoseRetarget.Config.v1\"")&&
            Regex.IsMatch(chunks[0],@"(?m)^enabled = true\s*$"),"骨架配置或启用状态变化");
        bool found=false;
        foreach(string chunk in chunks.Skip(1)){
            var match=Regex.Match(chunk,"^\\s*file\\s*=\\s*\"([a-zA-Z0-9_.-]+\\.json)\"\\s+sha256\\s*=\\s*\"([a-f0-9]{64})\"\\s*$");
            IO.Require(match.Success,"配置格式变化");
            string other=match.Groups[1].Value,hash=match.Groups[2].Value;
            if(other.Equals(name,StringComparison.OrdinalIgnoreCase)){
                IO.Require(!found&&IO.Hash(data)==hash,"已有其他版本的骨架"); found=true;
            }else{
                var b=plan.Get(P+other);
                IO.Require(IO.Hash(b)==hash,"已有骨架校验失败 "+other);
                IO.Require(!IO.Json(b).GetProperty("skinIds").EnumerateArray().Any(x=>ids.Contains(x.GetInt32())),"槽位已被占用 "+other);
            }
        }
        plan.Put(P+name,data);
        if(!found)plan.Put(cfg,IO.Bytes(raw+"\n[[profiles]]\nfile = \""+name+"\"\nsha256 = \""+IO.Hash(data)+"\"\n"));
    }
    static void Faces(Plan plan,Package p,JsonElement m){
        const string path=P+"expressions/faces.tsv";
        IO.Require(IO.Hash(plan.Get(P+"expressions/events.tsv"))==m.Str("events"),"表情事件不同");
        var raw=IO.Text(plan.Get(path));
        var lines=raw.Replace("\r","").TrimEnd('\n').Split('\n').ToList();
        var rules=IO.Text(p.Files["Maple.faces.tsv"]).Replace("\r","").Split('\n');
        Func<string,bool> gesture=l=>l.StartsWith("gesture\t");
        Func<string,bool> own=l=>l.StartsWith("maple-dim-2\t");
        var groups=rules.Where(gesture).ToArray();
        var existing=lines.Where(gesture).ToArray();
        if(lines.Any(own)){
            IO.Require(existing.SequenceEqual(groups)&&lines.Where(own).SequenceEqual(rules.Where(own)),"表情规则冲突");return;
        }
        IO.Require(existing.Length>0&&(existing.SequenceEqual(groups)||existing.SequenceEqual(m.GetProperty("baseGroups").EnumerateArray().Select(g=>g.GetString()))),"手势分组变化");
        int index=lines.IndexOf(existing.First());
        lines.RemoveAll(l=>gesture(l));
        var extra=new List<string>();
        foreach(var pair in m.GetProperty("splits").EnumerateArray()){
            string src="\t11:"+pair.Str("from")+"\t",dst="\t11:"+pair.Str("to")+"\t";
            foreach(var line in lines.Where(l=>l.Contains(src))){
                string derived=line.Replace(src,dst);
                if(!lines.Contains(derived))extra.Add(derived);
            }
        }
        lines.InsertRange(index,groups);lines.Add("");
        lines.AddRange(rules.Where(own));lines.AddRange(extra);
        var keys=new HashSet<string>();
        foreach(var line in lines.Where(l=>l.Trim()!=""&&!gesture(l)&&!l.StartsWith("#"))){
            var a=line.Split('\t');
            IO.Require(a.Length>=3,"表情字段不足");
            foreach(string asset in a[0].Split(','))IO.Require(keys.Add(asset+"|"+a[1])&&keys.Count<=2048,"表情冲突或超限");
        }
        string nl=raw.Contains("\r\n")?"\r\n":"\n";
        plan.Put(path,IO.Bytes(string.Join(nl,lines)+nl));
    }
    static byte[] Audio(byte[] src,int id){
        var b=(byte[])src.Clone();
        foreach(int i in new[]{8,16})BitConverter.GetBytes(id).CopyTo(b,i);
        var buf=new byte[b.Length-32];
        Array.Copy(b,buf,224);Array.Copy(b,256,buf,224,b.Length-256);
        using(var h=System.Security.Cryptography.SHA256.Create())h.ComputeHash(buf).CopyTo(b,224);
        return b;
    }
    static void Voice(Plan plan,Package p){
        byte[] src=p.Files["Maple.voice"],icon=p.Files["Maple.png"];
        IO.Require(Encoding.ASCII.GetString(src,0,8)=="NRVOICE1"&&BitConverter.ToInt32(src,24)==src.Length&&
            BitConverter.ToUInt32(icon,0)==0x474e5089,"语音或头像格式异常");
        const string panel="Runtime/Native/WardrobePanel/";
        var used=new HashSet<int>();
        int choice=0,count=0;
        foreach(string sub in new[]{panel+"voice-packs/",Plan.Voices}){
            var dir=IO.Safe(Path.Combine(plan.Root,sub));
            if(!Directory.Exists(dir))continue;
            foreach(var f in Directory.GetFiles(dir,"*.nrvoice")){
                var header=new byte[256];
                using(var s=File.OpenRead(IO.Safe(f)))IO.Require(s.Read(header,0,256)==256&&Encoding.ASCII.GetString(header,0,8)=="NRVOICE1"&&BitConverter.ToInt32(header,24)==s.Length,"已有语音格式变化");
                int id=BitConverter.ToInt32(header,8),pic=BitConverter.ToInt32(header,16);
                used.Add(id);used.Add(pic);
                if(BitConverter.ToInt32(header,12)!=0)continue;
                count++;
                if(sub==Plan.Voices&&id==pic&&Path.GetFileName(f)==id+"-1.0.0-full.nrvoice"&&plan.Get(sub+Path.GetFileName(f)).SequenceEqual(Audio(src,id))){
                    IO.Require(choice==0,"重复语音");choice=id;
                }
            }
        }
        IO.Require(count>0&&count<=512,"语音库异常");
        if(choice==0){
            IO.Require(count<512,"语音库已满");
            string prefs=panel+"WardrobePanel/";
            int selected;
            if(int.TryParse(IO.Text(plan.Get(prefs+"voice-selected.txt")??new byte[0]),out selected))used.Add(selected);
            foreach(string line in IO.Text(plan.Get(prefs+"selections.txt")??new byte[0]).Split('\n')){
                var fields=Regex.Split(line.Trim(),@"\s+");
                if(fields.Length>=10&&int.TryParse(fields[0],out selected)&&int.TryParse(fields[9],out selected))used.Add(selected-10);
            }
            choice=Enumerable.Range(27902,10000).First(i=>!used.Contains(i)&&plan.Get(Plan.Icons+i+".png")==null);
        }
        plan.Put(Plan.Icons+choice+".png",icon);
        plan.Put(Plan.Voices+choice+"-1.0.0-full.nrvoice",Audio(src,choice));
    }
}
}
