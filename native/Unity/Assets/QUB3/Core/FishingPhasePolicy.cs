// PROPOSED NOT INSTALLED. Presentation policy only; no authority, parser, renderer or input path.
#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Qub3.Native.FishingPolicy
{
    public enum FishingPhase { Ended, Wait, Bite, Reel, Retrieve }

    // An adapter supplies only already-accepted local fs data. Null Phase is UNKNOWN, not ended.
    // Nullable numbers preserve absence. Booleans intentionally match original !!m.flag semantics.
    public sealed class FishingPhasePacket
    {
        public FishingPhase? Phase;
        public string? Id, Rarity, Reason;
        public double? Tension, Progress, Pull, WindowSeconds, Length;
        public V3? Hook;
        public bool FirstCatchHelp, Gas, Drag, Snag, Tracked;
    }

    public sealed class FishingPhaseState
    {
        public FishingPhase Phase { get; internal set; }
        public string? Id { get; internal set; }
        public string? Rarity { get; internal set; }
        public double? Tension { get; internal set; }
        public double? Progress { get; internal set; }
        public double? Pull { get; internal set; }
        public double? Length { get; internal set; }
        public double DisplayTension { get; internal set; }
        public double DisplayProgress { get; internal set; }
        public double? BiteWindowEndMs { get; internal set; }
        public double? BiteWindowSeconds { get; internal set; }
        public V3 Hook { get; internal set; }
        public bool FirstCatchHelp { get; internal set; }
        public bool Gas { get; internal set; }
        public bool Drag { get; internal set; }
        public bool Snag { get; internal set; }
        public bool Tracked { get; internal set; }
        internal FishingPhaseState Copy() => (FishingPhaseState)MemberwiseClone();
    }

    public sealed class FishingNotice
    {
        public string Title { get; }
        public string Detail { get; }
        public double Seconds { get; }
        public FishingNotice(string title, string detail, double seconds) { Title=title; Detail=detail; Seconds=seconds; }
    }
    public sealed class FishingTransition
    {
        public bool NewState { get; internal set; }
        public bool ClearPeachOffer { get; internal set; }
        public bool ClearLocalLine { get; internal set; }
        // Descriptive source cue labels only. This package does not implement/play any sound or shake.
        public string? Cue { get; internal set; }
        public double? MinimumShake { get; internal set; }
        public FishingNotice? Notice { get; internal set; }
    }

    public sealed class FishingHudContext
    {
        // Source drawHUD gates. These are accepted local presentation observations, not a new world gate.
        public bool Freecam, HasPlayer, Overlay, Tool;
        // Coordinator review: existing admitted local-alive observation only.
        // Original drawHUD returns on !P.alive before fishHUD; null is unknown, not alive.
        public bool? PlayerAlive;
        public string? State, Sector;
        public bool FitKnown;
        // Known null means no fitted tool; unknown fit must use FitKnown=false.
        public string? FitToolId;
        public bool Offer, Pocket, Trail;
        public V3? PeachPuff, PlayerVisualPosition;
        public double? FishingXp;
        public bool WhalePhaseKnown;
        public string? WhalePhase;
        public bool BaitKnown;
        public string? BaitItem;
        public int? BaitCount;
        public double? AnimationSeconds;
        public double ReticleX, ReticleY, ViewWidth;
    }

    // Plain policy descriptors, not draw calls. Values are source canvas-space positions/sizes.
    // A renderer may consume them later, but is deliberately absent from this package.
    public sealed class HudDatum
    {
        public string Kind { get; }
        public IReadOnlyList<double> Values { get; }
        public string? Text { get; }
        public string? Color { get; }
        public string? Font { get; }
        public string? Align { get; }
        public double? ShadowBlur { get; }
        public string? ShadowColor { get; }
        public IReadOnlyList<GradientStop>? Stops { get; }
        internal HudDatum(string kind, double[] values, string? text=null, string? color=null, string? font=null,
            string? align=null, double? shadowBlur=null, string? shadowColor=null, GradientStop[]? stops=null)
        {
            Kind=kind;Values=Array.AsReadOnly(values);Text=text;Color=color;Font=font;Align=align;
            ShadowBlur=shadowBlur;ShadowColor=shadowColor;Stops=stops==null?null:Array.AsReadOnly(stops);
        }
    }
    public sealed class GradientStop
    {
        public double Offset { get; }
        public string Color { get; }
        internal GradientStop(double offset,string color) { Offset=offset;Color=color; }
    }
    public sealed class FishingHudFrame
    {
        public bool Admitted { get; internal set; }
        public double? Strain { get; internal set; }
        public double? Progress { get; internal set; }
        public double? BiteFraction { get; internal set; }
        public bool? PullingHard { get; internal set; }
        public IReadOnlyList<HudDatum> Data { get; internal set; } = Array.Empty<HudDatum>();
    }

    public sealed class FishingPhasePolicy
    {
        FishingPhaseState? state;
        double? lastNow;
        // Copies prevent a caller from changing easing history. Null means explicitly ended/reset, not bad data.
        public FishingPhaseState? Snapshot => state?.Copy();
        public bool Known { get; private set; }
        public void Reset() { state=null;Known=false;lastNow=null; }
        public void BeginKnownEnded() { state=null;Known=true;lastNow=null; }
        public void Invalidate() { state=null;Known=false;lastNow=null; }
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static bool Valid(double? x) => !x.HasValue || Finite(x.Value);
        static bool VectorFinite(V3 x) => Finite(x.X)&&Finite(x.Y)&&Finite(x.Z);
        static double Clamp(double x) => x<0?0:x>1?1:x;
        bool Clock(double? now) => now.HasValue&&Finite(now.Value)&&now>=0&&(!lastNow.HasValue||now>=lastNow);
        static bool Fail(string message,out string error) { error=message;return false; }

        // Call once per accepted packet. Does NOT ease gauges or advance phase with time.
        // False is an explicit unknown/unusable observation: callers must not display an old snapshot as current.
        // It is transactional (no state/clock change); caller can Invalidate on transport/generation failure.
        public bool TryAccept(FishingPhasePacket p, double? localNowMs, out FishingTransition transition, out string error)
        {
            transition=new FishingTransition();error="";
            if(p==null||!p.Phase.HasValue||!Enum.IsDefined(typeof(FishingPhase),p.Phase.Value))return Fail("known phase required",out error);
            if(!Clock(localNowMs))return Fail("known nondecreasing local monotonic milliseconds required",out error);
            var phase=p.Phase.Value;
            if(phase==FishingPhase.Ended)
            {
                transition.ClearLocalLine=true;
                transition.Notice=EndNotice(p.Reason);
                if(transition.Notice!=null&&p.Reason!="reel")transition.Cue="snap";
                state=null;Known=true;lastNow=localNowMs;return true;
            }
            if(!p.Hook.HasValue||!VectorFinite(p.Hook.Value))return Fail("known finite hook required",out error);
            if(!Valid(p.Tension)||!Valid(p.Progress)||!Valid(p.Pull)||!Valid(p.Length))return Fail("nonfinite observation",out error);
            bool entry=state==null||state.Phase!=phase;
            if(phase==FishingPhase.Reel&&(!p.Tension.HasValue||!p.Progress.HasValue||!p.Pull.HasValue))return Fail("reel requires known tn, pg and pull",out error);
            if(phase==FishingPhase.Bite&&entry&&(!p.WindowSeconds.HasValue||!Finite(p.WindowSeconds.Value)))return Fail("bite entry requires known window",out error);
            var f=entry?new FishingPhaseState():state!.Copy();
            f.Phase=phase;f.Id=p.Id;f.Rarity=p.Rarity;f.Tension=p.Tension;f.Progress=p.Progress;f.Pull=p.Pull;
            f.Length=p.Length;f.Hook=p.Hook.Value;f.FirstCatchHelp=p.FirstCatchHelp;f.Gas=p.Gas;f.Drag=p.Drag;f.Snag=p.Snag;f.Tracked=p.Tracked;
            if(phase!=FishingPhase.Reel) { f.DisplayTension=0;f.DisplayProgress=0; }
            transition.NewState=entry;
            transition.ClearPeachOffer=phase==FishingPhase.Wait&&state==null;
            if(phase==FishingPhase.Bite&&entry)
            {
                f.BiteWindowSeconds=Math.Max(.2,p.WindowSeconds!.Value);
                f.BiteWindowEndMs=localNowMs!.Value+f.BiteWindowSeconds.Value*1000;
                if(!Finite(f.BiteWindowEndMs.Value))return Fail("bite window arithmetic is nonfinite",out error);
                transition.Cue="bite";transition.MinimumShake=.15;
            }
            if(phase==FishingPhase.Reel&&entry)
            {f.DisplayTension=p.Tension!.Value;f.DisplayProgress=p.Progress!.Value;transition.Cue="locked";}
            if(phase==FishingPhase.Wait&&entry)
            {
                if(p.Reason=="miss")transition.Notice=new FishingNotice("","Too slow. It swam off. Keep towing through gas.",2);
                else if(state==null)transition.Cue="cast";
            }
            state=f;Known=true;lastNow=localNowMs;return true;
        }
        static FishingNotice? EndNotice(string? why)
        {
            switch(why)
            {
                case "snag":return new FishingNotice("Line snapped","The chain snagged or ran out of reach. Reverse around the obstacle before pulling harder.",2.2);
                case "snap":return new FishingNotice("Line snapped","It got away. Ease off when the line turns red.",2.2);
                case "hit":return new FishingNotice("Line cut","You took a hit.",2.2);
                case "far":return new FishingNotice("Line snapped","You flew too far from your line.",2.2);
                case "late":return new FishingNotice("It got away","It wore you out. Reel in while the line is slack.",2.2);
                case "gun":return new FishingNotice("Line dropped","You opened fire.",2.2);
                case "reel":return new FishingNotice("","Line reeled in.",2.2);
                default:return null;
            }
        }

        // Call exactly ONCE for each admitted source-equivalent HUD draw, never on packet receipt or fixed dt.
        // Suppressed and unknown draws do not change easing. No elapsed time can hook, retrieve or end a line.
        public bool TryDraw(FishingHudContext c, double? localNowMs, out FishingHudFrame frame, out string error)
        {
            frame=new FishingHudFrame();error="";
            if(c==null)return Fail("context required",out error);
            // Exact enclosing source gates, including overlay allowed in PvE and the later local-alive gate.
            if(c.Freecam||!c.HasPlayer||c.State!="match")return true;
            if(c.Overlay)
            {
                if(c.Sector==null||!FishingCatalog.SectorPve.TryGetValue(c.Sector,out var pve))return Fail("known sector required for overlay guard",out error);
                if(!pve)return true;
            }
            if(string.IsNullOrEmpty(c.Sector))return true;
            if(!c.PlayerAlive.HasValue)return Fail("local alive observation unknown",out error);
            if(!c.PlayerAlive.Value)return true;
            if(!Known)return Fail("fishing state unknown",out error);
            bool rig=false;
            if(c.Tool)
            {
                if(!c.FitKnown)return Fail("fit unknown",out error);
                if(c.FitToolId!=null&&!FishingCatalog.RigByCraftId.TryGetValue(c.FitToolId,out rig))return Fail("fit catalog id unknown",out error);
            }
            if(!rig&&state==null)return true;
            if(!Finite(c.ReticleX)||!Finite(c.ReticleY)||!Finite(c.ViewWidth)||c.ViewWidth<=32)return Fail("finite layout required",out error);
            var data=new List<HudDatum>();double rx=c.ReticleX,ry=c.ReticleY;
            const string normal="12px \"Chakra Petch\",sans-serif", small="11px \"Chakra Petch\",sans-serif";
            void Text(string s,double x,double y,string color,string font=normal,string align="center",double blur=0,double? max=null)
            {data.Add(new HudDatum("text",max.HasValue?new[]{x,y,max.Value}:new[]{x,y},s,color,font,align,blur,blur>0?"#000":null));}
            void Rect(double x,double y,double w,double h,string color) => data.Add(new HudDatum("rect",new[]{x,y,w,h},color:color));
            var f=state;
            if(f==null)
            {
                if(!c.Offer&&!c.Pocket&&!c.Trail)
                {
                    bool near=false;
                    if(c.PeachPuff.HasValue)
                    {
                        if(!c.PlayerVisualPosition.HasValue||!VectorFinite(c.PlayerVisualPosition.Value)||!VectorFinite(c.PeachPuff.Value))return Fail("known finite Peachskip distance required",out error);
                        var d=c.PlayerVisualPosition.Value-c.PeachPuff.Value;near=d.Dot(d)<=120*120;
                    }
                    string hint;
                    if(near)
                    {
                        if(!c.FishingXp.HasValue||!Finite(c.FishingXp.Value)||c.FishingXp.Value<0)return Fail("Fishing XP unknown",out error);
                        var level=FishingCatalog.FishById["haven_peachskip"].Level;
                        hint=FishingCatalog.LevelOf(c.FishingXp.Value)<level?"Peachskip dust · Fishing "+level+" to hook":"Cast ahead of the sideways dust";
                    }
                    else if(c.Sector=="hub")
                    {
                        if(!c.WhalePhaseKnown)return Fail("Hub whale phase unknown",out error);
                        hint=c.WhalePhase=="cruise"||c.WhalePhase=="chase"||c.WhalePhase=="cloud"?"Fire to cast your line":"Line stowed in the Hub · Take a gate out to cast";
                    }
                    else hint="Fire to cast anywhere · tow through gas clouds for bites";
                    if(!c.BaitKnown)return Fail("bait observation unknown",out error);
                    string? bait=null;
                    if(c.BaitItem!=null)
                    {
                        if(!FishingCatalog.BaitNames.TryGetValue(c.BaitItem,out var name)||!c.BaitCount.HasValue||c.BaitCount<0)return Fail("bait id/count unknown",out error);
                        bait=name+" · "+c.BaitCount.Value+"/50";
                    }
                    string col=near?"#ffcb9c":"#bff6ff";
                    Text(hint,rx,ry+46,col,max:c.ViewWidth-32);
                    if(bait!=null)Text(bait,rx,ry+64,col,max:c.ViewWidth-32);
                }
            }
            else if(f.Phase==FishingPhase.Retrieve)
            {
                Text(f.Snag?"Chain snagged · reverse to free it":"Reeling in the line",rx,ry+46,"#bff6ff");
                Text("Fire again to release the line",rx,ry+64,"#bff6ff");
            }
            else if(f.Phase==FishingPhase.Wait)
            {
                Text(f.Tracked?"Hook in the Peachskip’s path · watch for the bite":f.Snag?"Chain snagged · reverse around the obstacle":f.Gas?f.Drag?"Towing through gas · watch for a bite":"Line slack · reverse or strafe to tow the hook":"No bites in clear space · tow the hook through a gas cloud",rx,ry+46,"#bff6ff");
                Text("Fire to reel in the empty line",rx,ry+64,"#bff6ff");
            }
            else if(f.Phase==FishingPhase.Bite)
            {
                if(!Clock(localNowMs)||!c.AnimationSeconds.HasValue||!Finite(c.AnimationSeconds.Value)||!f.BiteWindowEndMs.HasValue||!f.BiteWindowSeconds.HasValue)return Fail("known bite window/local clock/animation time required",out error);
                double left=Clamp((f.BiteWindowEndMs.Value-localNowMs!.Value)/1000/f.BiteWindowSeconds.Value);
                string col=Math.Sin(c.AnimationSeconds.Value*30)>0?"#ffd23d":"#fff";
                Text("BITE! HOOK!",rx,ry+82,col,"800 30px Oxanium,sans-serif",blur:8);
                if(f.FirstCatchHelp)Text("FIRST CATCH · EXTRA HOOK TIME",rx,ry+116,col,blur:8);
                Rect(rx-80,ry+94,160,4,"rgba(255,255,255,.2)");Rect(rx-80,ry+94,160*left,4,"#ffd23d");
                frame.BiteFraction=left;lastNow=localNowMs;
            }
            else if(f.Phase==FishingPhase.Reel)
            {
                if(!f.Tension.HasValue||!f.Progress.HasValue||!f.Pull.HasValue||!c.AnimationSeconds.HasValue||!Finite(c.AnimationSeconds.Value))return Fail("known reel targets/pull/animation time required",out error);
                // Mutate only after all guards succeed. This is per draw, not per second and not per packet.
                var next=f.Copy();
                next.DisplayTension+=(f.Tension.Value-next.DisplayTension)*.35;
                next.DisplayProgress+=(f.Progress.Value-next.DisplayProgress)*.35;
                if(!Finite(next.DisplayTension)||!Finite(next.DisplayProgress))return Fail("reel easing arithmetic is nonfinite",out error);
                double t=Clamp(next.DisplayTension),x=rx-140,y=ry+60;
                string rarity=f.Rarity??"";
                Text(FishingCatalog.RarityHints.TryGetValue(rarity,out var hint)?hint:"Something is on the line",rx,y-8,FishingCatalog.RarityColors.TryGetValue(rarity,out var col)?col:"#fff","600 13px \"Chakra Petch\",sans-serif");
                Rect(x-2,y-2,284,16,"rgba(6,9,15,.75)");
                data.Add(new HudDatum("gradient",new[]{x,0,x+280,0},stops:new[]{new GradientStop(0,"rgba(95,247,166,.25)"),new GradientStop(.62,"rgba(95,247,166,.25)"),new GradientStop(.72,"rgba(255,156,62,.3)"),new GradientStop(.88,"rgba(255,56,56,.4)")}));
                Rect(x,y,280,12,"@gradient0");
                string strain=t>.85?"#ff3838":t>.62?"#ff9c3e":"#5ff7a6";
                if(t>.85&&Math.Sin(c.AnimationSeconds.Value*24)<0)strain="#fff";
                Rect(x,y,280*t,12,strain);
                Text("LINE STRAIN",x,y+26,"rgba(255,255,255,.8)",small,"left");
                Text(f.Pull.Value>.55?"IT IS PULLING HARD":"",x+280,y+26,"rgba(255,255,255,.8)",small,"right");
                Rect(x-2,y+32,284,10,"rgba(6,9,15,.75)");Rect(x,y+34,280*Clamp(next.DisplayProgress),6,"#5fd5ff");
                Text(f.Snag?"Chain snagged · release fire and reverse to free it":"Hold fire to reel · let go before the line goes red",rx,y+56,"rgba(255,255,255,.75)",small);
                frame.Strain=t;frame.Progress=Clamp(next.DisplayProgress);frame.PullingHard=f.Pull.Value>.55;
                state=next;
            }
            frame.Admitted=true;frame.Data=new ReadOnlyCollection<HudDatum>(data);return true;
        }
    }
}
