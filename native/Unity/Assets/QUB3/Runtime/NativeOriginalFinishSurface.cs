// Per-clone derived voxel faces. Never writes OriginalArt templates, shared shaders,
// livery meshes, or cloak materials. Host owns visibility/accepted identity gates.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    public sealed class OwnedOriginalFinishMesh : MonoBehaviour
    {
        public Mesh Mesh;
        void OnDestroy(){ OwnedUnityResources.Release(Mesh); Mesh=null; }
    }
    public sealed class NativeOriginalFinishSurface : IDisposable
    {
        sealed class Binding
        {
            public GameObject Model;
            public bool Detail;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Mesh OldMesh, DerivedMesh;
            public Material[] OldMaterials, NewMaterials;
            public OwnedOriginalFinishMesh Owner;
        }
        readonly Dictionary<int,Binding> bindings=new Dictionary<int,Binding>();
        readonly Dictionary<string,Material> materials=new Dictionary<string,Material>(StringComparer.Ordinal);
        readonly Shader shader;
        readonly NativeFinishEnvironment environment;
        bool disposed;
        public NativeOriginalFinishSurface(NativeFinishEnvironment environment)
        {
            this.environment=environment ?? throw new ArgumentNullException(nameof(environment));
            shader=Resources.Load<Shader>("Shaders/OriginalEnhancedFinish");
            if(!shader || !shader.isSupported)
                throw new InvalidOperationException("Original enhanced finish shader unavailable");
        }
        static V3 Source(Vector3 v)=>new V3(v.x,v.y,-v.z);
        static V3 SourceNormal(Vector3 v)=>new V3(v.x,v.y,-v.z);
        static bool Part(GameObject model,out MeshFilter filter,out MeshRenderer renderer)
        {
            filter=null;renderer=null;
            if(!model)return false;
            foreach(Transform child in model.transform)
                if(child.name.EndsWith(" body",StringComparison.Ordinal))
                {
                    filter=child.GetComponent<MeshFilter>();renderer=child.GetComponent<MeshRenderer>();
                    return filter && renderer && filter.sharedMesh;
                }
            return false;
        }
        static bool Build(Mesh original,JObject catalog,JObject loadout,int stage,
            bool custom,bool trimPaint,out Mesh copy,out int groups)
        {
            copy=null;groups=0;
            string hull=(string)loadout?["hull"];
            if(string.IsNullOrEmpty(hull) || !OriginalVoxelCavity.TryCells(catalog,hull,stage,out var cells))return false;
            var vertices=original.vertices;
            var normals=original.normals;
            var colors=original.colors;
            if(vertices.Length==0 || vertices.Length%6!=0 || normals.Length!=vertices.Length
                || colors.Length!=vertices.Length || original.subMeshCount!=1)return false;
            groups=custom?4:3;
            var triangles=new List<int>[groups];
            for(int i=0;i<groups;i++)triangles[i]=new List<int>();
            var cavity=new Vector2[vertices.Length];
            var steelColors=(Color[])colors.Clone();
            double voxel=(double?)catalog?["voxelSize"] ?? 0;
            if(double.IsNaN(voxel)||voxel<=0||voxel>100)return false;
            int[] originalTriangles=original.triangles;
            if(originalTriangles.Length!=vertices.Length)return false;
            for(int f=0;f<vertices.Length;f+=6)
            {
                V3 n=SourceNormal(normals[f]);
                int nx=(int)Math.Round(n.X),ny=(int)Math.Round(n.Y),nz=(int)Math.Round(n.Z);
                if(Math.Abs(nx)+Math.Abs(ny)+Math.Abs(nz)!=1)return false;
                V3 center=new V3();
                for(int j=0;j<6;j++)center+=Source(vertices[f+j]);
                center=center/6;
                int x=(int)Math.Round(center.X/voxel+.5-nx*.5),
                    y=(int)Math.Round(center.Y/voxel+.5-ny*.5),
                    z=(int)Math.Round(center.Z/voxel+.5-nz*.5);
                if(!cells.TryGetValue((x,y,z),out var cell)
                    || cells.ContainsKey((x+nx,y+ny,z+nz)))return false;
                int group=OriginalFinishSurfacePolicy.Group(cell.Shade,custom,trimPaint);
                if(group<0 || group>=groups)return false;
                int ux=nx!=0?0:1,uy=nx!=0?1:0,uz=0;
                int wx=ny*uz-nz*uy,wy=nz*ux-nx*uz,wz=nx*uy-ny*ux;
                for(int j=0;j<6;j++)
                {
                    V3 v=Source(vertices[f+j]);
                    double dx=v.X/voxel+.5-x-nx*.5,dy=v.Y/voxel+.5-y-ny*.5,
                        dz=v.Z/voxel+.5-z-nz*.5;
                    int a=dx*ux+dy*uy+dz*uz>=0?1:-1,
                        b=dx*wx+dy*wy+dz*wz>=0?1:-1;
                    double ao=OriginalVoxelCavity.Corner(cells,x,y,z,nx,ny,nz,ux,uy,uz,wx,wy,wz,a,b);
                    if(double.IsNaN(ao))return false;
                    cavity[f+j]=new Vector2((float)ao,0);
                    if(group==1)
                    {
                        Color c=steelColors[f+j];
                        steelColors[f+j]=new Color(c.r*.6f+.52f*.4f,c.g*.6f+.58f*.4f,
                            c.b*.6f+.64f*.4f,c.a);
                    }
                }
                for(int j=0;j<6;j++)
                    if(originalTriangles[f+j]>=f && originalTriangles[f+j]<f+6)
                        triangles[group].Add(originalTriangles[f+j]);
                    else return false;
            }
            var mesh=UnityEngine.Object.Instantiate(original);
            try
            {
                mesh.name="Original enhanced finish (private derived)";
                mesh.SetColors(steelColors);
                mesh.SetUVs(1,cavity);
                mesh.subMeshCount=groups;
                for(int i=0;i<groups;i++)mesh.SetTriangles(triangles[i],i,false);
                mesh.RecalculateBounds();copy=mesh;return true;
            }
            catch {OwnedUnityResources.Release(mesh);throw;}
        }
        Material Style(string key,OriginalFinishSurfacePolicy.Surface p,bool detail)
        {
            string cache=key+"/"+detail;
            if(materials.TryGetValue(cache,out var item))return item;
            var m=new Material(shader){name="QUB3 source finish "+cache};
            try
            {
                m.SetFloat("_Metalness",(float)p.Metalness);
                m.SetFloat("_Roughness",(float)p.Roughness);
                m.SetFloat("_Clearcoat",(float)p.Clearcoat);
                m.SetFloat("_CoatRoughness",(float)p.CoatRoughness);
                m.SetFloat("_EnvIntensity",(float)(p.Environment*OriginalFinishSurfacePolicy.SceneEnvironmentIntensity));
                m.SetFloat("_GrainScale",(float)p.Grain);
                m.SetFloat("_Detail",detail?1:0);
                m.SetTexture("_Environment",environment.Current);
                materials.Add(cache,m);return m;
            }
            catch {OwnedUnityResources.Release(m);throw;}
        }
        // Host must call on the already accepted and visible actor model, after the
        // source geometry stage is known; skip livery or cloak owners entirely.
        public bool Apply(int actorId,GameObject model,JObject loadout,int stage,bool active,bool detail)
        {
            if(disposed || actorId<=0)return false;
            if(bindings.TryGetValue(actorId,out var prior))
            {
                if(!active || prior.Model!=model || prior.Detail!=detail || !prior.Filter
                    || prior.Filter.sharedMesh!=prior.DerivedMesh)Retire(actorId);
                else return true;
            }
            if(!active || !model || bindings.Count>=64)return false;
            var cat=OriginalArt.Catalog;
            if(!Part(model,out var filter,out var renderer) || !renderer.sharedMaterial
                || renderer.sharedMaterial.shader!=OriginalArt.Lit.shader || !environment.Current)return false;
            int paint=(int?)loadout?["paint"]??0;
            int trim=(int?)loadout?["trim"]??6;
            if(!OriginalFinishSurfacePolicy.TryPaint(cat,paint,out var hullPaint)
                || !OriginalFinishSurfacePolicy.TryPaint(cat,trim,out var trimSurface))return false;
            bool custom=cat["paints"]?[paint] is JArray a && a.Count>2 && a[2]?.Type==JTokenType.String
                || cat["paints"]?[trim] is JArray b && b.Count>2 && b[2]?.Type==JTokenType.String;
            bool trimCustom=cat["paints"]?[trim] is JArray t && t.Count>2 && t[2]?.Type==JTokenType.String;
            if(!Build(filter.sharedMesh,cat,loadout,stage,custom,trimCustom,out var derived,out int count))return false;
            // Material/mesh setup is optional. A failed property, shader or renderer
            // assignment must leave the accepted original hull visible and release
            // only this actor's private derived mesh (never its cached template).
            OwnedOriginalFinishMesh owner=null;
            bool registered=false;
            Mesh oldMesh=filter.sharedMesh;
            Material[] oldMaterials=renderer.sharedMaterials;
            try
            {
                var style=new Material[count];
                style[0]=custom?Style("hull-"+paint,hullPaint,detail):Style("body",OriginalFinishSurfacePolicy.Body,detail);
                style[1]=Style("steel",OriginalFinishSurfacePolicy.Steel,detail);
                style[2]=Style("recess",OriginalFinishSurfacePolicy.Recess,detail);
                if(count==4)style[3]=Style("trim-"+trim,trimSurface,detail);
                owner=model.AddComponent<OwnedOriginalFinishMesh>();
                owner.Mesh=derived;
                var binding=new Binding { Model=model,Detail=detail,Filter=filter,Renderer=renderer,OldMesh=oldMesh,
                    DerivedMesh=derived,OldMaterials=oldMaterials,NewMaterials=style,Owner=owner };
                bindings.Add(actorId,binding);
                registered=true;
                filter.sharedMesh=derived;
                renderer.sharedMaterials=style;
                return true;
            }
            catch
            {
                if(registered)Retire(actorId);
                else
                {
                    if(filter && filter.sharedMesh==derived)filter.sharedMesh=oldMesh;
                    if(owner)owner.Mesh=null;
                    OwnedUnityResources.Release(derived);
                }
                throw;
            }
        }
        public void UpdateEnvironment()
        {
            if(disposed)return;
            foreach(var item in materials.Values)item.SetTexture("_Environment",environment.Current);
        }
        public void Retire(int actorId)
        {
            if(!bindings.TryGetValue(actorId,out var binding))return;
            bindings.Remove(actorId);
            if(binding.Filter && binding.Filter.sharedMesh==binding.DerivedMesh)
                binding.Filter.sharedMesh=binding.OldMesh;
            if(binding.Renderer && binding.Renderer.sharedMaterials.Length==binding.NewMaterials.Length
                && binding.Renderer.sharedMaterial==binding.NewMaterials[0])
                binding.Renderer.sharedMaterials=binding.OldMaterials;
            if(binding.Owner)binding.Owner.Mesh=null;
            OwnedUnityResources.Release(binding.DerivedMesh);
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;
            foreach(var item in bindings)
            {
                var b=item.Value;
                if(b.Filter && b.Filter.sharedMesh==b.DerivedMesh)b.Filter.sharedMesh=b.OldMesh;
                if(b.Renderer && b.Renderer.sharedMaterial==b.NewMaterials[0])b.Renderer.sharedMaterials=b.OldMaterials;
                if(b.Owner)b.Owner.Mesh=null;
                OwnedUnityResources.Release(b.DerivedMesh);
            }
            bindings.Clear();
            foreach(var mat in materials.Values)OwnedUnityResources.Release(mat);
            materials.Clear();
        }
    }
}
