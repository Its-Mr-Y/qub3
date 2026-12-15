using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Qub3.Native;
class BacklogContextControls
{
    static JsonElement? Get(JsonElement source,string name) => source.TryGetProperty(name,out var v) ? v : (JsonElement?)null;
    static bool Flag(JsonElement s,string field,bool fallback=false) => Get(s,field)?.GetBoolean() ?? fallback;
    static double Number(JsonElement s,string field) => Get(s,field)?.GetDouble() ?? 0;
    static void Check(bool value,string label) { if(!value)throw new Exception(label); }
    static void Main(string[] args)
    {
        Check(args.Length==1,"original source oracle path required");
        using var doc=JsonDocument.Parse(File.ReadAllText(args[0]));
        int count=0;
        foreach(var s in doc.RootElement.GetProperty("scenarios").EnumerateArray())
        {
            var id=s.GetProperty("id").GetString();
            var opts=new NativeInputOptions { PadSwap=Flag(s,"padSwap"),ShowControls=Flag(s,"showControls",true) };
            if(Get(s,"binds") is JsonElement binds)
                foreach(var action in binds.EnumerateObject())
                    if(action.Value.TryGetProperty("k",out var value))opts.SetKey(opts.Index(action.Name),value.GetString());
            var keys = new HashSet<string>((Get(s,"keys") is JsonElement keyArray ? keyArray.EnumerateArray().Select(v=>v.GetString()) : Enumerable.Empty<string>()));
            var padButtons=new bool[17];
            if(Get(s,"padButtons") is JsonElement padArray)
                foreach(var button in padArray.EnumerateArray())padButtons[button.GetInt32()]=true;
            opts.UpdatePadButtons(padButtons);
            var state=new ContextControlLegend.State {
                Alive=Flag(s,"alive",true),Released=Flag(s,"released"),Overlay=Flag(s,"overlay"),
                Sector=Get(s,"sector") is JsonElement sector && sector.ValueKind==JsonValueKind.String,
                TutorialActive=Get(s,"tutorial") is JsonElement t && t.ValueKind==JsonValueKind.Number,
                TutorialStep=Get(s,"tutorial") is JsonElement step && step.ValueKind==JsonValueKind.Number ? step.GetInt32():0,
                PadActive=Flag(s,"pad"),KeyDown=keys.Contains,
                PadDown=action=>opts.PadHeld(opts.Index(action),padButtons),
                MoveX=Number(s,"lx"),MoveY=Number(s,"ly"),AimX=Number(s,"rx"),AimY=Number(s,"ry")
            };
            var actual=ContextControlLegend.Build(opts,state);
            var expected=s.GetProperty("rows").EnumerateArray().ToArray();
            Check(actual.Length==expected.Length,id+" rows: got "+actual.Length+" wanted "+expected.Length);
            for(int i=0;i<expected.Length;i++)
            {
                Check(actual[i].Label==expected[i].GetProperty("label").GetString(),id+" label "+i);
                var buttons=expected[i].GetProperty("buttons").EnumerateArray().ToArray();
                Check(actual[i].Actions.Length==buttons.Length,id+" button count "+i);
                for(int j=0;j<buttons.Length;j++)
                {
                    var e=buttons[j];var name=id+" "+i+"/"+j;
                    Check(actual[i].Actions[j]==e.GetProperty("action").GetString(),name+" action");
                    Check(actual[i].ShortNames[j]==e.GetProperty("short").GetString(),name+" short: got "+actual[i].ShortNames[j]);
                    Check(actual[i].FullNames[j]==e.GetProperty("full").GetString(),name+" full: got "+actual[i].FullNames[j]);
                    Check(actual[i].Held[j]==e.GetProperty("held").GetBoolean(),name+" held");
                    count++;
                }
            }
            Check((actual.Length>0)==s.GetProperty("visible").GetBoolean(),id+" visible policy");
        }
        var unsupported = ContextControlLegend.Build(null,new ContextControlLegend.State { Alive=true });
        Check(unsupported.Length==0,"invalid settings are hidden");
        Console.WriteLine("ContextControlLegend original-source rows/labels/held PASS scenarios="+doc.RootElement.GetProperty("scenarios").GetArrayLength()+" buttons="+count);
    }
}
