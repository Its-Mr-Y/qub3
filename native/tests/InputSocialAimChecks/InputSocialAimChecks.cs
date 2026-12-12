using System;
using System.Collections.Generic;
using System.Globalization;
using Qub3.Native;
internal static class InputSocialAimChecks
{
    static void Ok(bool b, string msg) { if (!b) throw new Exception(msg); }
    static double N(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    static int Main(string[] args)
    {
        // Every row's expected winner comes from the executed original invitePilot.
        Ok(args.Length > 0, "actual original JS rows required");
        int count=0;
        foreach (string row in args)
        {
            string[] cells=row.Split(';'); int expected=int.Parse(cells[0], CultureInfo.InvariantCulture);
            var pilots=new List<SocialAimPilot>();
            for (int i=1;i<cells.Length;i++)
            {
                var parts=cells[i].Split(',');
                pilots.Add(new SocialAimPilot { Id=int.Parse(parts[0], CultureInfo.InvariantCulture),
                    Human=parts[1]=="1", Alive=parts[2]=="1", Present=true, Scoped=true,
                    Position=new V3(N(parts[3]),N(parts[4]),N(parts[5])) });
            }
            int actual=NativeSocialAim.Pick(new V3(),new V3(0,0,-1),pilots);
            Ok(actual==expected,"source invite row "+count+" actual="+actual+" expected="+expected);
            count++;
        }
        var near=new SocialAimPilot { Id=7, Position=new V3(0,0,-50),Human=true,Alive=true,Present=true,Scoped=true };
        var available=new SocialAimPilot { Id=9, Position=new V3(0,0,-60),Human=true,Alive=true,Present=true,Scoped=true };
        var list=new[]{near,available};
        near.Present=false; Ok(NativeSocialAim.Pick(new V3(),new V3(0,0,-1),list)==9,"unavailable server presence cannot win");
        near.Present=true; near.Scoped=false; Ok(NativeSocialAim.Pick(new V3(),new V3(0,0,-1),list)==9,"stale actor scope cannot win");
        near.Scoped=true; near.Human=false; Ok(NativeSocialAim.Pick(new V3(),new V3(0,0,-1),list)==9,"NPC cannot win");
        near.Human=true; near.Alive=false; Ok(NativeSocialAim.Pick(new V3(),new V3(0,0,-1),list)==9,"dead pilot cannot win");
        near.Alive=true; near.Position=new V3(double.NaN,0,-50);
        Ok(NativeSocialAim.Pick(new V3(),new V3(0,0,-1),list)==9,"nonfinite position cannot win");
        Ok(NativeSocialAim.Pick(new V3(),new V3(),list)==0,"unknown forward cannot invite");
        var input=new NativeInputOptions();
        foreach(string action in new[]{"chat","invite","accept","board"})
            Ok(input.Index(action)>=0,"actual source action "+action);
        input.SetKey(input.Index("chat"),"KeyJ");input.SetPad(input.Index("board"),"2");
        Ok(input.Key(input.Index("chat"))=="KeyJ"&&input.Pad(input.Index("board"))=="2","custom social binding retained");
        Console.WriteLine("PASS "+count+" original invite rows, scoped/presence negatives, actual mapped social options");
        return 0;
    }
}
