using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SkinAdapter {

class Smoke {
    static int Probe(string folder){
        var host=new NativeImport.Launcher(Path.GetFullPath(folder));
        try{
            host.Open(folder);
            return host.Inspect("","").Num("version");
        }finally{host.Unload();}
    }
    static void Reject(Action action){
        try{action();}catch(InvalidDataException){return;}
        throw new Exception("Expected rejection");
    }
    static void Main(string[] args){
        IO.Require(Probe("bin/v1")==1&&Probe("bin/v2")==2,"compatible launcher update");
        Reject(()=>Probe("bin/missing"));
        Console.WriteLine("PASS compatible updates / missing API");
        string dir=Path.Combine(Environment.CurrentDirectory,"test-"+Guid.NewGuid().ToString("N"));
        string data=Path.Combine(dir,"Game","Launcher","App","Data");
        Directory.CreateDirectory(data);
        string version=Path.Combine(data,"Runtime","release-version.json");
        Directory.CreateDirectory(Path.GetDirectoryName(version));
        File.WriteAllText(version,"{\"releaseId\":\"test\"}");
        string cfg=Plan.Pose+"config.toml";
        string path=Path.Combine(data,cfg);
        var p=new Plan(data);
        Reject(()=>p.RestoreLast());
        Reject(()=>p.Put("../bad",new byte[1]));
        Reject(()=>p.Put("Runtime/test.dll",new byte[1]));
        p.Put(cfg,new byte[]{1});p.WritePlan();
        var q=new Plan(data);
        q.Put(cfg,new byte[]{2});q.WritePlan();
        new Plan(data).RestoreLast().WritePlan();
        IO.Require(File.ReadAllBytes(path)[0]==1,"undo");
        File.WriteAllBytes(path,new byte[]{4});
        Reject(()=>new Plan(data).RestoreLast());
        var conflict=new Plan(data);
        conflict.Put(cfg,new byte[]{3});
        File.WriteAllBytes(path,new byte[]{2});
        Reject(()=>conflict.WritePlan());
        var rollback=new Plan(data);
        rollback.Put(cfg,new byte[]{8});
        Directory.CreateDirectory(Path.Combine(data,Plan.Icons,"20.png"));
        rollback.Put(Plan.Icons+"20.png",new byte[]{3});
        try{rollback.WritePlan();throw new Exception("expected rollback");}
        catch(IOException){}catch(UnauthorizedAccessException){}
        IO.Require(File.ReadAllBytes(path)[0]==2,"rollback");
        Console.WriteLine("PASS restore / conflict / rollback / path");
        var part="Skins/_user/content/parts/bd_m_7900.partsbnd.dcx";
        var model=new byte[]{1,2,3};
        var reg=new {schema="EldenNR.UserSkins.v1",skins=new[]{new {slot=0,model=7900,print="sample",files=new[]{new {name=Path.GetFileName(part),sha256=IO.Hash(model)}}}}};
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(data,part)));
        File.WriteAllBytes(Path.Combine(data,part),model);
        File.WriteAllText(Path.Combine(data,Plan.Registry),JsonSerializer.Serialize(reg));
        var toggle=new Plan(data);
        var skin=toggle.Installed().Single();
        toggle.Toggle(skin,false);toggle.WritePlan();
        var restore=new Plan(data);
        IO.Require(!restore.Installed().Any()&&restore.Disabled().Length==1,"disable");
        restore.Toggle(skin,true);restore.WritePlan();
        IO.Require(new Plan(data).Installed().Length==1&&File.ReadAllBytes(Path.Combine(data,part)).SequenceEqual(model),"enable");
        File.WriteAllBytes(Path.Combine(data,part),new byte[]{4});
        Reject(()=>new Plan(data).Toggle(skin,false));
        IO.Require(new Plan(data).Installed().Length==1,"damaged model must remain registered");
        Console.WriteLine("PASS disable / enable");
        foreach(var file in args){
            var pkg=Package.Inspect(file);
            var zip=Path.Combine(dir,Guid.NewGuid().ToString()+".zip");
            pkg.ExportModels(zip);
            var other=Package.Inspect(zip);
            IO.Require(other.Identity==pkg.Identity&&other.Files.Count==pkg.Parts.Count(),"parts");
            Console.WriteLine("PASS "+pkg.Name);
        }
        Directory.Delete(dir,true);
    }
}
}
