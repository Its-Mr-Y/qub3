using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Qub3.Native;
using Qub3.Native.AudioPreview;
class BacklogNoticeAudio
{
    static void Ok(bool b,string name) { if(!b) throw new Exception(name); }
    static bool Close(double a, double b) => Math.Abs(a-b)<1e-9;
    static void Main(string[] args)
    {
        Ok(args.Length==2,"original SFX and race source oracles required");using var doc=JsonDocument.Parse(File.ReadAllText(args[0]));
        var rows=doc.RootElement.GetProperty("rows").EnumerateArray().ToArray();
        Ok(rows.Length==10&&SourceNoticeAudioCatalog.Parts.Length>=10,"10 original sound keys");
        int parts=0;
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];var list=row.GetProperty("parts").EnumerateArray().ToArray();var native=SourceNoticeAudioCatalog.Parts[i];
            Ok(row.GetProperty("name").GetString()==(i==9?"lockw":((NoticeSound)i).ToString().ToLowerInvariant()),"sound order "+i);
            Ok(list.Length==native.Length,"part count "+i);
            for(int j=0;j<list.Length;j++)
            {
                var p=list[j];var n=native[j];string at=i+"/"+j;
                Ok(n.Wave.ToString().ToLowerInvariant()==p.GetProperty("wave").GetString(),"wave "+at);
                Ok(n.Filter.ToString().ToLowerInvariant()==p.GetProperty("filter").GetString(),"filter "+at);
                foreach(var field in new[]{"from","to","seconds","volume","delay","cutoff","q","send"})
                {
                    double v=field switch {"from"=>n.From,"to"=>n.To,"seconds"=>n.Seconds,"volume"=>n.Volume,
                      "delay"=>n.Delay,"cutoff"=>n.Cutoff,"q"=>n.Q,_=>n.Send};
                    Ok(Close(v,p.GetProperty(field).GetDouble()),at+" "+field+": "+v);
                }
                parts++;
            }
        }
        foreach(NoticeSound sound in Enum.GetValues(typeof(NoticeSound)))
        {
            var pcm=CombatSfxDsp.RenderParts(SourceNoticeAudioCatalog.Parts[(int)sound],8000);
            Ok(pcm.Length>0&&pcm.All(x=>!float.IsNaN(x)&&!float.IsInfinity(x)),"finite dry PCM "+sound);
        }
        Ok(SourceNoticeAudioCatalog.TrySound(NoticeCue.RaceGate,out var gateSound) && gateSound==NoticeSound.Ui,"accepted race gate");
        Ok(SourceNoticeAudioCatalog.TrySound(NoticeCue.BeaconLost,out var lossSound) && lossSound==NoticeSound.Lost,"accepted beacon loss");
        Ok(SourceNoticeAudioCatalog.TrySound(NoticeCue.CooldownBecameReady,out var readySound) && readySound==NoticeSound.Ready,"ready transition");
        Ok(!SourceNoticeAudioCatalog.TrySound((NoticeCue)999,out _),"unknown cue refused");
        using var race=JsonDocument.Parse(File.ReadAllText(args[1]));
        var raceKinds=new[]{ NoticeCue.RaceGo, NoticeCue.RaceGate, NoticeCue.RaceEnd, NoticeCue.RaceGo, NoticeCue.RaceOff };
        var soundKeys=race.RootElement.GetProperty("originalRaceMessageSoundKeys").EnumerateArray().ToArray();
        Ok(soundKeys.Length==raceKinds.Length,"source race call count");
        for(int i=0;i<raceKinds.Length;i++)
        {
            Ok(SourceNoticeAudioCatalog.TrySound(raceKinds[i],out var mapped),"source race cue "+i);
            Ok((mapped==NoticeSound.LockWarning?"lockw":mapped.ToString().ToLowerInvariant())==soundKeys[i].GetString(),"source race sound "+i);
        }
        var gate=new SourceNoticeAudioGate();var one=new NoticeScope(4,17,22,1);var next=new NoticeScope(4,17,22,2);
        gate.SetCurrent(one);
        Ok(gate.TryPlay(NoticeCue.IncomingLockWarning,one,0,out var warningSound)&&warningSound==NoticeSound.LockWarning,"warning admitted");
        Ok(!gate.TryPlay(NoticeCue.IncomingLockWarning,one,.54,out _),"warning cadence");
        Ok(gate.TryPlay(NoticeCue.IncomingLockWarning,one,.55,out _),"warning boundary");
        Ok(gate.TryPlay(NoticeCue.RaceGo,one,.56,out _),"distinct sound independent");
        Ok(!gate.TryPlay(NoticeCue.LocalViewChanged,one,.57,out _),"same source step debounced");
        Ok(!gate.TryPlay(NoticeCue.RaceGate,next,1,out _),"future spawn denied");
        Ok(!gate.TryPlay(NoticeCue.RaceGate,one,double.NaN,out _),"nonfinite denied");
        gate.SetCurrent(next);
        Ok(!gate.TryPlay(NoticeCue.RaceGate,one,1,out _),"stale spawn denied");
        Ok(gate.TryPlay(NoticeCue.RaceGate,next,1,out _),"new spawn admitted");
        gate.Retire();Ok(!gate.TryPlay(NoticeCue.RaceGate,next,2,out _),"retired denied");
        gate.SetCurrent(new NoticeScope(0,0,0,0));Ok(!gate.TryPlay(NoticeCue.RaceGate,next,2,out _),"invalid scope denied");
        Console.WriteLine("notice source spectra/scoped gate PASS sounds=10 parts="+parts);
    }
}
