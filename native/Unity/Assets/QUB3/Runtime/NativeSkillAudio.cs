using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Game-thread-only, receive-only skillFx audio pool. It never observes raw wire
    // packets or creates an ability activation; the host must supply proven facts.
    public sealed class NativeSkillAudio : MonoBehaviour
    {
        const int Pool=12;
        const string Pref="qub3.native.soundtrack.";
        readonly SourceSkillAudioGate gate=new SourceSkillAudioGate();
        readonly AudioClip[] clips=new AudioClip[SourceSkillAudioCatalog.Parts.Length];
        readonly AudioSource[] voices=new AudioSource[Pool];
        readonly SkillAudioActor[] voiceActors=new SkillAudioActor[Pool];
        readonly float[] proximity=new float[Pool];
        SkillAudioWorld world;
        int cursor;
        bool hasWorld,ready,muted;
        volatile bool rebuildPending;
        float master=.8f,effects=1;

        void Awake()
        {
            for(int i=0;i<Pool;i++)
            {
                var child=new GameObject("QUB3 skill voice");
                child.transform.SetParent(transform,false);
                var voice=child.AddComponent<AudioSource>();
                voice.playOnAwake=false;
                NativeAudioReverb.Add(child);voice.spatialBlend=0; // source attenuation is manual, not panned.
                voices[i]=voice;
            }
            SafeRebuild();
            AudioSettings.OnAudioConfigurationChanged+=Changed;
        }
        void Changed(bool _) { ready=false;rebuildPending=true; }
        void Update() { if(rebuildPending) { rebuildPending=false;SafeRebuild(); } }
        void SafeRebuild()
        {
            try { Rebuild(); }
            catch (System.Exception e) when (!(e is System.OutOfMemoryException))
            { ready = false; Retire(); }
        }
        void Rebuild()
        {
            ready=false;Retire();
            int rate=AudioSettings.outputSampleRate;
            if(rate<8000||rate>384000)rate=48000;
            for(int i=0;i<clips.Length;i++)
            {
                if(clips[i]!=null)Destroy(clips[i]);
                var pcm=CombatSfxDsp.RenderParts(SourceSkillAudioCatalog.Parts[i],rate);
                var clip=AudioClip.Create("QUB3 skill "+(SkillSound)i,pcm.Length,1,rate,false);
                clip.SetData(pcm,0);clips[i]=clip;
            }
            ready=true;
        }
        public void Retire()
        {
            gate.Retire();hasWorld=false;cursor=0;
            for(int i=0;i<Pool;i++) if(voices[i]!=null)
            { voices[i].Stop();voices[i].clip=null;voiceActors[i]=default;proximity[i]=0; }
        }
        public void SetWorld(SkillAudioWorld current)
        {
            if(!current.Valid) { if(hasWorld)Retire();return; }
            if(hasWorld&&world.Equals(current))return;
            Retire();world=current;hasWorld=true;gate.SetWorld(current);
        }
        public void RetireActor(int actorId)
        {
            for(int i=0;i<Pool;i++) if(voiceActors[i].ActorId==actorId&&actorId>0)
            { voices[i].Stop();voices[i].clip=null;voiceActors[i]=default;proximity[i]=0; }
        }
        public void SetBus(bool busMuted)
        {
            float m=PlayerPrefs.GetFloat(Pref+"master",.8f),fx=PlayerPrefs.GetFloat(Pref+"sfx",1f);
            m=float.IsNaN(m)||float.IsInfinity(m)?.8f:Mathf.Clamp01(m);
            fx=float.IsNaN(fx)||float.IsInfinity(fx)?1:Mathf.Clamp01(fx);
            if(m==master&&fx==effects&&busMuted==muted)return;
            master=m;effects=fx;muted=busMuted;
            for(int i=0;i<Pool;i++) if(voices[i]!=null)
                voices[i].volume=muted?0:master*effects*proximity[i];
        }
        // issued and currentActor are separate witnesses: comparing a stale cue to
        // itself is never sufficient. The actor must still exist in current world.
        public bool Play(string skill,SkillAudioActor issued,SkillAudioActor currentActor,
            SkillAudioWorld currentWorld,bool own,Vector3? remotePosition,Vector3 camera,
            double seconds,bool busMuted)
        {
            busMuted|=NativeAudioBus.BackgroundMuted;
            SetWorld(currentWorld);
            if(!ready||busMuted||!hasWorld||!own&&!remotePosition.HasValue
                ||!issued.Valid||!issued.Equals(currentActor)||!issued.World.Equals(world))return false;
            float near=own?1:Mathf.Clamp01(1-Vector3.Distance(remotePosition.Value,camera)/700f);
            if(float.IsNaN(near)||float.IsInfinity(near)||near<=.02f)return false;
            if(!gate.TryPlay(skill,issued,currentActor,seconds,out var sound))return false;
            int idx=(int)sound;
            var source=voices[cursor];
            if(source==null||idx<0||idx>=clips.Length||clips[idx]==null)return false;
            for(int j=0;j<Pool;j++)
                if(voiceActors[j].ActorId==issued.ActorId&&!voiceActors[j].Equals(issued)&&voices[j]!=null)
                { voices[j].Stop();voices[j].clip=null;voiceActors[j]=default;proximity[j]=0; }
            SetBus(busMuted);
            int i=cursor;cursor=(cursor+1)%Pool;
            source.Stop();source.clip=clips[idx];
            voiceActors[i]=issued;proximity[i]=near;
            source.volume=master*effects*near;source.Play();
            return true; // Unity source started; physical audibility unmeasured.
        }
        void OnDisable() => Retire();
        void OnDestroy()
        {
            AudioSettings.OnAudioConfigurationChanged-=Changed;
            Retire();foreach(var clip in clips)if(clip!=null)Destroy(clip);
        }
    }
}
