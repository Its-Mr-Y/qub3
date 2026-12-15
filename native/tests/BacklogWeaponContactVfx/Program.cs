using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Qub3.Native;
class Test
{
    static int checks;
    static void Yes(bool b, string message){checks++;if(!b)throw new Exception(message);}
    static void Near(double a,double b,string context){Yes(Math.Abs(a-b)<1e-9,context+": "+a+" != "+b);}
    static void Compare(JsonElement expected, WeaponContactPresentation model, string name)
    {
        var flashes=expected.GetProperty("flashes");var sparks=expected.GetProperty("sparks");
        Yes(model.FlashCount==flashes.GetArrayLength(),name+" flash count");
        Yes(model.SparkCount==sparks.GetArrayLength(),name+" spark count");
        for(int i=0;i<flashes.GetArrayLength();i++){
            var e=flashes[i]; var f=model.GetFlash(i);
            Near(f.Size,e.GetProperty("size").GetDouble(),name+" flash size");
            Near(f.Life,e.GetProperty("life").GetDouble(),name+" flash life");
            Yes(f.Color==e.GetProperty("col").GetInt32(),name+" flash color");
        }
        for(int i=0;i<sparks.GetArrayLength();i++){
            var e=sparks[i];var s=model.GetSpark(i);var v=e.GetProperty("velocity");
            Near(s.Velocity.X,v[0].GetDouble(),name+" vx");Near(s.Velocity.Y,v[1].GetDouble(),name+" vy");Near(s.Velocity.Z,v[2].GetDouble(),name+" vz");
            Near(s.Life,e.GetProperty("life").GetDouble(),name+" life");Near(s.Size,e.GetProperty("size").GetDouble(),name+" size");Near(s.Drag,e.GetProperty("drag").GetDouble(),name+" drag");
            Yes(s.Color==e.GetProperty("col").GetInt32(),name+" color");
        }
    }
    static void Main()
    {
        using var doc=JsonDocument.Parse(File.ReadAllText("oracle.json"));var a=doc.RootElement;
        var m=new WeaponContactPresentation(()=>.25);
        Yes(m.Beam(new V3(3,4,5),99,100,true,0x9ff4ff,1,ContactQuality.High),"hit admitted");Compare(a[0],m,"hit");m.Clear();
        Yes(m.Beam(new V3(3,4,5),98.999,100,false,0x9ff4ff,1,ContactQuality.High),"short admitted");Compare(a[1],m,"short");m.Clear();
        Yes(!m.Beam(new V3(3,4,5),99,100,false,0x9ff4ff,1,ContactQuality.High),"edge suppressed");Compare(a[2],m,"edge");
        Yes(m.Blast(new V3(3,4,5),7,1,ContactQuality.High),"blast admitted");Compare(a[3],m,"blast");
        int count=m.SparkCount;Yes(!m.Blast(new V3(3,4,5),double.NaN,2,ContactQuality.High)&&m.SparkCount==count,"no invented radius");
        Yes(!m.Beam(new V3(double.NaN,0,0),1,4,true,1,2,ContactQuality.High),"no nonfinite endpoint");
        Yes(!m.Muzzle(new V3(1,2,3),double.PositiveInfinity,1,2,ContactQuality.High),"no nonfinite muzzle");
        m.Clear();Yes(m.SparkCount==0&&m.FlashCount==0,"scope clear");
        for(int i=0;i<20;i++)m.Blast(new V3(1,2,3),7,3,ContactQuality.High);
        Yes(m.SparkCount==WeaponContactPresentation.SparkCapacity&&m.FlashCount==20,"pool bounded");
        m.Clear();m.Beam(new V3(1,2,3),1,5,true,1,3,ContactQuality.Low);
        Yes(m.FlashCount==0&&m.SparkCount==2,"quality suppresses only flash");
        m.Clear();Yes(m.Muzzle(new V3(1,2,3),.9,0xffb060,3,ContactQuality.High),"accepted muzzle");
        Near(m.GetFlash(0).Size,4.5,"muzzle size");Near(m.GetFlash(0).Life,.08,"muzzle life");
        Console.WriteLine("PASS original source-executed beam/blast parameters, guards, pool, clear, quality, muzzle: "+checks+" assertions");
    }
}
