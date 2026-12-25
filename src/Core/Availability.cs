using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SkinAdapter {

public static class Availability {
    internal const string Shelf="SkinAdapterDisabled/skins.json";
    const string Active="Skins/_user/content/parts/";
    const string Inactive="SkinAdapterDisabled/parts/";
    public static JsonElement[] Disabled(this Plan plan){
        var data=plan.Get(Shelf);
        return data==null?new JsonElement[0]:IO.Json(data).EnumerateArray().ToArray();
    }
    internal static byte[] WithRows(byte[] data,IEnumerable<JsonElement> rows){
        var obj=System.Text.Json.Nodes.JsonNode.Parse(IO.Text(data));
        obj["skins"]=System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(rows.OrderBy(r=>r.Num("slot")).ToArray()));
        return IO.Bytes(obj.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
    }
    public static void Toggle(this Plan plan,JsonElement expected,bool enable){
        var active=plan.Installed().ToList();
        var parked=plan.Disabled().ToList();
        var from=enable?parked:active;
        var to=enable?active:parked;
        int slot=expected.Num("slot");
        var matches=from.Where(r=>r.Num("slot")==slot&&r.Str("print")==expected.Str("print")).ToArray();
        IO.Require(matches.Length==1&&slot>=0&&slot<10,"状态已变化，请刷新");
        var row=matches[0];
        IO.Require(row.Num("model")==7900+slot&&to.All(r=>r.Num("slot")!=slot&&r.Num("model")!=7900+slot&&r.Str("print")!=row.Str("print")),"原槽位已占用，未覆盖任何文件");
        var files=row.GetProperty("files").EnumerateArray().ToArray();
        IO.Require(files.Length>0,"缺少部件登记");
        foreach(var f in files){
            string name=f.Str("name");
            IO.Require(Package.Part.Match(name).Groups[2].Value==(7900+slot).ToString(),"登记部件异常");
            string src=(enable?Inactive:Active)+name,dest=(enable?Active:Inactive)+name;
            byte[] b=plan.Get(src);
            IO.Require(b!=null&&IO.Hash(b)==f.Str("sha256").ToLowerInvariant(),"部件校验失败 "+name);
            IO.Require(plan.Get(dest)==null,"目标已有文件 "+name);
            plan.Put(dest,b);
            plan.Put(src,null,true);
        }
        from.Remove(row);to.Add(row);
        var reg=plan.Get(Plan.Registry);
        IO.Require(reg!=null,"找不到启动器登记表");
        plan.Put(Shelf,parked.Count==0?null:IO.Bytes(JsonSerializer.Serialize(parked)),true);
        plan.Put(Plan.Registry,WithRows(reg,active));
    }
}
}
