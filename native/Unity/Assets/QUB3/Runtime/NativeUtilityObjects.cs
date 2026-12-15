using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // The four *received* server ob kinds. No local object spawning, collision or visibility oracle.
    // Standalone root: every draw subtracts WorldView's CURRENT floating origin.
    public sealed class NativeUtilityObjects : IDisposable
    {
        const int FlashCapacity = UtilityObjectPresentation.BirthCapacity;
        readonly GameObject root;
        readonly Mesh wallPlane, wallWire, mineOcta, beaconOcta, quad;
        readonly Material additive, radial, transparent;
        readonly Slot[] pool = new Slot[UtilityObjectPresentation.Capacity];
        readonly Dictionary<string,Slot> active = new Dictionary<string,Slot>(StringComparer.Ordinal);
        readonly FlashSlot[] flash = new FlashSlot[FlashCapacity];
        int flashNext;
        double visualSeconds; // browser G.t advances by the clamped visual dt
        bool disposed;
        public int UnrenderedDueToCapacity { get; private set; }
        sealed class Slot
        {
            public string Key;
            public UtilityObjectPresentation.Kind Kind;
            public GameObject Object;
            public MeshRenderer Body, Wire;
            public Mesh Line;
            public readonly Vector3[] Ends = new Vector3[2];
            public readonly MaterialPropertyBlock BodyBlock = new MaterialPropertyBlock();
            public readonly MaterialPropertyBlock WireBlock = new MaterialPropertyBlock();
            public bool Seen;
        }
        sealed class FlashSlot
        {
            public GameObject Object;
            public MeshRenderer Renderer;
            public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            public V3 Position;
            public double Life, Size;
            public int Color;
        }
        static Color ColorOf(int hex, double opacity=1) =>
            new Color(((hex>>16)&255)/255f,((hex>>8)&255)/255f,(hex&255)/255f,(float)opacity);
        static Mesh Plane(out Mesh wire)
        {
            const int xCount=8,yCount=5;
            var vertices=new Vector3[(xCount+1)*(yCount+1)];
            var colors=new Color[vertices.Length];
            for (int y=0;y<=yCount;y++) for(int x=0;x<=xCount;x++)
            {
                int i=y*(xCount+1)+x;
                vertices[i]=new Vector3((float)((x/(double)xCount-.5)*UtilityObjectPresentation.WallWidth),
                    (float)((y/(double)yCount-.5)*UtilityObjectPresentation.WallHeight),0);
                colors[i]=Color.white;
            }
            var triangles=new int[xCount*yCount*6];
            int n=0;
            for(int y=0;y<yCount;y++) for(int x=0;x<xCount;x++)
            {
                int a=y*(xCount+1)+x,b=a+xCount+1;
                triangles[n++]=a; triangles[n++]=a+1; triangles[n++]=b;
                triangles[n++]=a+1; triangles[n++]=b+1; triangles[n++]=b;
            }
            var mesh=new Mesh {name="Original barrier plane 40 × 25 (8 × 5)"};
            mesh.vertices=vertices; mesh.colors=colors; mesh.triangles=triangles;
            var edges=new HashSet<long>(); var line=new List<int>();
            for(int i=0;i<triangles.Length;i+=3)
            {
                Edge(triangles[i],triangles[i+1],edges,line);
                Edge(triangles[i+1],triangles[i+2],edges,line);
                Edge(triangles[i+2],triangles[i],edges,line);
            }
            wire=new Mesh {name="Original barrier WireframeGeometry (unique triangle edges)"};
            wire.vertices=vertices; wire.colors=colors;
            wire.SetIndices(line.ToArray(),MeshTopology.Lines,0);
            mesh.RecalculateBounds(); wire.RecalculateBounds();
            return mesh;
        }
        static void Edge(int a,int b,HashSet<long> seen,List<int> pairs)
        {
            int lo=Math.Min(a,b),hi=Math.Max(a,b);
            long key=((long)lo<<32)|(uint)hi;
            if (!seen.Add(key)) return;
            pairs.Add(a); pairs.Add(b);
        }
        static Mesh Octa(double radius)
        {
            float r=(float)radius;
            var vertices=new[]{new Vector3(r,0,0),new Vector3(-r,0,0),new Vector3(0,r,0),
                new Vector3(0,-r,0),new Vector3(0,0,r),new Vector3(0,0,-r)};
            var mesh=new Mesh {name="Original utility octa radius "+radius};
            mesh.vertices=vertices;
            mesh.triangles=new[]{2,0,4, 2,4,1, 2,1,5, 2,5,0,
                3,4,0, 3,1,4, 3,5,1, 3,0,5};
            mesh.RecalculateBounds(); return mesh;
        }
        static Mesh Quad()
        {
            var mesh=new Mesh {name="Source utility arrival flash quad"};
            mesh.vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(.5f,-.5f),
                new Vector3(.5f,.5f),new Vector3(-.5f,.5f)};
            mesh.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
            mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            mesh.triangles=new[]{0,1,2,0,2,3};
            return mesh;
        }
        public NativeUtilityObjects()
        {
            var fx=Resources.Load<Shader>("ShipFxAdditive");
            var alpha=Resources.Load<Shader>("Shaders/FishingLine");
            if (!fx || !fx.isSupported || !alpha || !alpha.isSupported)
                throw new InvalidOperationException("Missing source additive/transparent utility shaders");
            root=new GameObject("Original received utility object pool");
            try
            {
                wallPlane=Plane(out wallWire);
                mineOcta=Octa(1.6); beaconOcta=Octa(2.4); quad=Quad();
                additive=new Material(fx){name="Received barrier plane and wire (additive)"};
                additive.SetFloat("_Radial",0);
                radial=new Material(fx){name="Received source radial arrival flash"};
                radial.SetFloat("_Radial",1);
                transparent=new Material(alpha){name="Received utility octa and tether (transparent)"};
            }
            catch { Dispose(); throw; }
        }
        MeshRenderer Part(GameObject parent,string name,Mesh mesh,Material material)
        {
            var go=new GameObject(name);
            go.transform.SetParent(parent.transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return renderer;
        }
        Slot Make(int index, UtilityObjectPresentation.Kind kind)
        {
            var slot=new Slot {Kind=kind, Object=new GameObject("Received "+kind+" "+index)};
            slot.Object.transform.SetParent(root.transform,false);
            try
            {
                if (kind==UtilityObjectPresentation.Kind.Wall)
                {
                    slot.Body=Part(slot.Object,"Additive plane",wallPlane,additive);
                    slot.Wire=Part(slot.Object,"Wireframe",wallWire,additive);
                }
                else if (kind==UtilityObjectPresentation.Kind.Mine || kind==UtilityObjectPresentation.Kind.Beacon)
                    slot.Body=Part(slot.Object,"Source octa",kind==UtilityObjectPresentation.Kind.Mine?mineOcta:beaconOcta,transparent);
                else
                {
                    slot.Line=new Mesh{name="Source tether endpoints"}; slot.Line.MarkDynamic();
                    slot.Line.vertices=slot.Ends;
                    slot.Line.SetIndices(new[]{0,1},MeshTopology.Lines,0);
                    slot.Body=Part(slot.Object,"Alive endpoint line",slot.Line,transparent);
                }
                slot.Object.SetActive(false);
                return slot;
            }
            catch { Release(slot); throw; }
        }
        static void Release(Slot slot)
        {
            if (slot==null) return;
            if (slot.Object) { slot.Object.SetActive(false); OwnedUnityResources.Release(slot.Object); }
            if (slot.Line) OwnedUnityResources.Release(slot.Line);
            slot.Object=null; slot.Line=null; slot.Key=null;
        }
        Slot Acquire(string key,UtilityObjectPresentation.Kind kind)
        {
            if (active.TryGetValue(key,out var current)) return current;
            for(int i=0;i<pool.Length;i++)
            {
                if (pool[i]!=null && pool[i].Key!=null) continue;
                var slot=pool[i];
                if (slot!=null && slot.Kind!=kind) { Release(slot); slot=null; }
                slot=slot??(pool[i]=Make(i,kind));
                slot.Key=key; slot.Seen=true;
                // obNew allocates a fresh identity: pooled octahedra must not inherit
                // the previous actor/object rotation after full-snapshot retirement.
                slot.Object.transform.rotation=Quaternion.identity;
                slot.Object.transform.localScale=Vector3.one;
                active.Add(key,slot);
                return slot;
            }
            UnrenderedDueToCapacity++;
            return null;
        }
        void DrawSlot(Slot slot,UtilityObjectPresentation.Row row,WorldView view,
            IReadOnlyDictionary<int,UtilityObjectPresentation.Endpoint> endpoints,
            UtilityObjectPresentation model,double time,double dt)
        {
            if (row.Type==UtilityObjectPresentation.Kind.Tether)
            {
                if (!model.TryTether(row,endpoints,out V3 a,out V3 b))
                { slot.Object.SetActive(false); return; }
                slot.Ends[0]=view.Relative(a); slot.Ends[1]=view.Relative(b);
                slot.Line.SetVertices(slot.Ends,0,2);
                slot.Line.RecalculateBounds();
                slot.BodyBlock.SetColor("_Color",ColorOf(row.Color,.9));
                slot.Body.SetPropertyBlock(slot.BodyBlock);
                slot.Object.SetActive(true);
                return;
            }
            var transform=slot.Object.transform;
            transform.position=view.Relative(row.Position);
            if (row.Type==UtilityObjectPresentation.Kind.Wall)
            {
                var n=new Vector3((float)row.Normal.X,(float)row.Normal.Y,(float)-row.Normal.Z);
                var up=new Vector3((float)row.Up.X,(float)row.Up.Y,(float)-row.Up.Z);
                transform.rotation=Quaternion.LookRotation(n,up);
                SetAdditive(slot.Body,slot.BodyBlock,row.Color,row.WallFillOpacity);
                SetAdditive(slot.Wire,slot.WireBlock,row.Color,row.WallWireOpacity);
            }
            else
            {
                transform.Rotate(0,(float)(dt*(row.Type==UtilityObjectPresentation.Kind.Mine?2:1.2)
                    *Mathf.Rad2Deg),0,Space.World);
                double opacity=row.Type==UtilityObjectPresentation.Kind.Mine
                    ?row.MineOpacity(time):row.BeaconOpacity;
                slot.BodyBlock.SetColor("_Color",ColorOf(row.Color,opacity));
                slot.Body.SetPropertyBlock(slot.BodyBlock);
            }
            slot.Object.SetActive(true);
        }
        static void SetAdditive(MeshRenderer renderer,MaterialPropertyBlock block,int color,double opacity)
        {
            // ShipFxAdditive uses Blend One One: bake Three.js additive material opacity into RGB.
            var c=ColorOf(color); block.SetColor("_Tint",new Color(c.r*(float)opacity,c.g*(float)opacity,c.b*(float)opacity,1));
            renderer.SetPropertyBlock(block);
        }
        void Birth(UtilityObjectPresentation.Birth birth,bool lowQuality)
        {
            var slot=flash[flashNext];
            if (slot==null)
            {
                slot=new FlashSlot {Object=new GameObject("Received wall/beacon arrival flash")};
                slot.Object.transform.SetParent(root.transform,false);
                slot.Renderer=Part(slot.Object,"Source additive radial flash",quad,radial);
                flash[flashNext]=slot;
            }
            slot.Position=birth.Position;
            slot.Size=UtilityObjectPresentation.Birth.Size*(lowQuality?.75:1);
            slot.Life=UtilityObjectPresentation.Birth.Life;
            slot.Color=birth.Color;
            flashNext=(flashNext+1)%FlashCapacity;
            slot.Object.SetActive(true);
        }
        // Call only after host published a COMPLETE accepted snapshot; the caller supplies
        // current typed visible ship endpoint poses. Missing/hidden/dead endpoints hide tethers.
        public void Draw(UtilityObjectPresentation model,WorldView view,
            IReadOnlyDictionary<int,UtilityObjectPresentation.Endpoint> endpoints,
            double dt,bool lowQuality=false)
        {
            if (disposed || !root || model==null || view==null) return;
            if (double.IsNaN(dt) || double.IsInfinity(dt) || dt<0) return;
            dt=Math.Min(.05,dt); // public/_partC.js frame clamps the source visual dt.
            visualSeconds+=dt;
            foreach(var pair in active) pair.Value.Seen=false;
            foreach(var row in model.Objects)
            {
                var slot=Acquire(row.Key,row.Type);
                if (slot==null) continue;
                slot.Seen=true;
                DrawSlot(slot,row,view,endpoints,model,visualSeconds,dt);
            }
            var retired=new List<string>();
            foreach(var pair in active) if (!pair.Value.Seen)
            { pair.Value.Object.SetActive(false); pair.Value.Key=null; retired.Add(pair.Key); }
            foreach(var key in retired) active.Remove(key);
            while(model.TryDequeueBirth(out var newObject)) Birth(newObject,lowQuality);
            foreach(var slot in flash)
            {
                if (slot==null || slot.Life<=0) continue;
                slot.Life-=dt;
                if (slot.Life<=0) {slot.Life=0;slot.Object.SetActive(false);continue;}
                double k=slot.Life/UtilityObjectPresentation.Birth.Life;
                slot.Object.transform.position=view.Relative(slot.Position);
                if (view.FlightCamera) slot.Object.transform.rotation=view.FlightCamera.transform.rotation;
                slot.Object.transform.localScale=Vector3.one*(float)(slot.Size*(1.3-k*.3));
                SetAdditive(slot.Renderer,slot.Block,slot.Color,k);
            }
        }
        public void Clear()
        {
            foreach(var pair in active) {pair.Value.Object.SetActive(false);pair.Value.Key=null;}
            active.Clear(); flashNext=0; visualSeconds=0; UnrenderedDueToCapacity=0;
            foreach(var item in flash) if(item!=null)
            {item.Life=0;if(item.Object)item.Object.SetActive(false);}
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed=true; Clear();
            foreach(var slot in pool) Release(slot);
            if(root) OwnedUnityResources.Release(root);
            foreach(var mesh in new[]{wallPlane,wallWire,mineOcta,beaconOcta,quad})
                if(mesh) OwnedUnityResources.Release(mesh);
            if(additive) OwnedUnityResources.Release(additive);
            if(radial) OwnedUnityResources.Release(radial);
            if(transparent) OwnedUnityResources.Release(transparent);
        }
    }
}
