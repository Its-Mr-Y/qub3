using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Private bounded renderer, never borrows a shared ship/material or mutates
    // game poses. WorldView.Relative reprojects retained world-space effects after rebase.
    public sealed class NativeSkillBursts : IDisposable
    {
        readonly SkillBurstPresentation model;
        readonly Matrix4x4[][] transforms = { new Matrix4x4[1023], new Matrix4x4[1023], new Matrix4x4[1023] };
        readonly Vector4[][] colors = { new Vector4[1023], new Vector4[1023], new Vector4[1023] };
        readonly MaterialPropertyBlock[] blocks = { new MaterialPropertyBlock(), new MaterialPropertyBlock(), new MaterialPropertyBlock() };
        readonly MaterialPropertyBlock flashBlock = new MaterialPropertyBlock();
        readonly int[] counts = new int[3];
        Mesh cube, quad, rings;
        Material additive, flashAdditive;
        bool disposed;
        public SkillBurstPresentation Model => model;
        public NativeSkillBursts(Func<double> unitRandom)
        {
            model=new SkillBurstPresentation(unitRandom);
            Shader shader=Resources.Load<Shader>("CombatAdditive");
            if (!shader) throw new InvalidOperationException("Missing skill burst additive shader");
            Shader flashShader=Resources.Load<Shader>("ShipFxAdditive");
            if (!flashShader) throw new InvalidOperationException("Missing skill burst radial shader");
            try
            {
                additive=new Material(shader) { name="QUB3 skill burst private additive", enableInstancing=true };
                flashAdditive=new Material(flashShader) { name="QUB3 skill burst radial additive" };
                flashAdditive.SetFloat("_Radial",1f);
                cube=MakeCube();quad=MakeQuad();rings=MakeWireSphere();
            }
            catch { Dispose(); throw; }
        }
        static Mesh MakeCube()
        {
            var mesh=new Mesh {name="Skill burst private particle cube"};
            mesh.vertices=new[] {new Vector3(-.5f,-.5f,-.5f),new Vector3(.5f,-.5f,-.5f),
                new Vector3(.5f,.5f,-.5f),new Vector3(-.5f,.5f,-.5f),new Vector3(-.5f,-.5f,.5f),
                new Vector3(.5f,-.5f,.5f),new Vector3(.5f,.5f,.5f),new Vector3(-.5f,.5f,.5f)};
            mesh.triangles=new[]{0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,
                3,7,6,3,6,2,1,2,6,1,6,5,0,4,7,0,7,3};
            mesh.RecalculateNormals();return mesh;
        }
        static Mesh MakeQuad()
        {
            var mesh=new Mesh {name="Skill burst private flash quad"};
            mesh.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),
                new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
            mesh.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
            mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateNormals();return mesh;
        }
        static Mesh MakeWireSphere()
        {
            // Three's source SPH uses additive wireframe. Three orthogonal 32-edge
            // great circles form one reusable line mesh; no per-event allocations.
            const int seg=32;
            var verts=new List<Vector3>(3*seg);var edges=new List<int>(3*seg*2);
            for (int axis=0;axis<3;axis++)for (int j=0;j<seg;j++)
            {
                float a=(float)(Math.PI*2*j/seg),c=Mathf.Cos(a),s=Mathf.Sin(a);
                verts.Add(axis==0?new Vector3(c,s,0):axis==1?new Vector3(c,0,s):new Vector3(0,c,s));
                int start=axis*seg;edges.Add(start+j);edges.Add(start+(j+1)%seg);
            }
            var mesh=new Mesh {name="Skill burst private three-plane wire sphere"};
            mesh.SetVertices(verts);mesh.SetIndices(edges.ToArray(),MeshTopology.Lines,0);
            mesh.bounds=new Bounds(Vector3.zero,Vector3.one*2);return mesh;
        }
        static Vector4 Tint(int color,double opacity)
        {
            float a=(float)Math.Max(0,Math.Min(1,opacity));
            return new Vector4(((color>>16)&255)/255f*a,((color>>8)&255)/255f*a,(color&255)/255f*a,1);
        }
        void Add(int group,Vector3 center,Quaternion rotation,Vector3 scale,int color,double opacity)
        {
            if (counts[group]>=1023 || scale.x<=0 || scale.y<=0) return;
            int n=counts[group]++;
            transforms[group][n]=Matrix4x4.TRS(center,rotation,scale);
            colors[group][n]=Tint(color,opacity);
        }
        public void BeginScope(int generation,long worldEpoch,int matchId,int ownSpawn,SkillBurstPresentation.Quality quality)
        {
            if (disposed) return;
            model.BeginScope(generation,worldEpoch,matchId,ownSpawn,quality);
        }
        public bool Accept(SkillBurstPresentation.AcceptedEvent e) => !disposed && model.Accept(e);
        public bool AcceptOwn(Game game,Game.OwnSkillActivation fact) => !disposed && model.AcceptOwn(game,fact);
        public void Clear() { model.Clear();Array.Clear(counts,0,counts.Length); }
        public void Draw(WorldView view,double dt)
        {
            if (disposed) return;
            model.Tick(dt);
            Array.Clear(counts,0,counts.Length);
            if (view==null || !view.VisualReady || !view.FlightCamera) return;
            var camera=view.FlightCamera.transform.rotation;
            for (int i=0;i<model.ParticleCount;i++)
            {
                var p=model.GetParticle(i);float s=(float)p.VisualSize;
                var rotation=Quaternion.Euler((float)(p.Age*p.Ax*Mathf.Rad2Deg),(float)(p.Age*p.Ay*Mathf.Rad2Deg),0);
                Add(0,view.Relative(p.Position),rotation,new Vector3(s,s,s),p.Color,1);
            }
            for (int i=0;i<model.FlashCount;i++)
            {
                var f=model.GetFlash(i);float s=(float)f.VisualSize;
                if (s<=0 || f.Opacity<=0) continue;
                flashBlock.SetVector("_Tint",Tint(f.Color,f.Opacity));
                Graphics.DrawMesh(quad,Matrix4x4.TRS(view.Relative(f.Position),camera,new Vector3(s,s,1)),
                    flashAdditive,0,null,0,flashBlock,ShadowCastingMode.Off,false);
            }
            for (int i=0;i<model.RingCount;i++)
            {
                var r=model.GetRing(i);float s=(float)r.VisualRadius;
                Add(2,view.Relative(r.Position),Quaternion.identity,new Vector3(s,s,s),r.Color,r.Opacity);
            }
            for (int i=0;i<3;i++)if(i!=1 && counts[i]>0)
            {
                blocks[i].SetVectorArray("_Tint",colors[i]);
                Mesh mesh=i==0?cube:rings;
                Graphics.DrawMeshInstanced(mesh,0,additive,transforms[i],counts[i],blocks[i],
                    ShadowCastingMode.Off,false,0,null,LightProbeUsage.Off);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed=true;model.Clear();
            OwnedUnityResources.Release(additive);OwnedUnityResources.Release(flashAdditive);
            OwnedUnityResources.Release(cube);OwnedUnityResources.Release(quad);OwnedUnityResources.Release(rings);
            additive=null;flashAdditive=null;cube=quad=rings=null;
        }
    }
}
