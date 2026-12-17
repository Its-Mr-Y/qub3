using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser updateHullMounts, shared by the menu preview and ships in flight: wing
    // cargo racks and the side winch socket, as children of the hull model.
    public static class NativeHullMounts
    {
        static Mesh cube; // shared by every ship and never released per ship

        // Returns null when there is nothing to show (no, unknown or all-center layout).
        public static GameObject Build(GameObject model, string hull, string skin,
            Newtonsoft.Json.Linq.JObject mount, Material metal, Material band, Material stripe)
        {
            if (!model || hull == null || mount == null) return null;
            string hold = mount["hold"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                ? (string)mount["hold"] : null;
            string winch = mount["winch"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                ? (string)mount["winch"] : null;
            if ((hold != "center" && hold != "racks")
                || (winch != "center" && winch != "port" && winch != "starboard"))
                return null; // unknown accepted mount is unknown, never a default rack.
            if (hold == "center" && winch == "center") return null;
            MeshFilter body = null;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh && (filter.name.EndsWith(" body", StringComparison.Ordinal)
                    || filter.name == "Original material 0")) { body = filter; break; }
            float scale = model.transform.localScale.x;
            if (!body || scale <= 0) return null;
            var bounds = body.sharedMesh.bounds;
            var parts = new GameObject("Hull mounts");
            parts.layer = model.layer;
            parts.transform.SetParent(model.transform, false);
            // The browser's mount group uses body-local coordinates and scales with the ship.
            if (hold == "racks")
            {
                float span = Mathf.Max(Mathf.Abs(bounds.min.x), Mathf.Abs(bounds.max.x));
                float length = (bounds.max.z - bounds.min.z) * .43f;
                foreach (int side in new[] {-1, 1})
                {
                    float x = side * span * .84f, y = -.35f;
                    Block(parts.transform, band, x*.55f,y,0,Mathf.Abs(x),.22f,.48f);
                    Block(parts.transform, metal, x,y-.28f,0,.82f,.86f,length);
                    foreach (float z in new[] {-length*.32f,length*.32f})
                        Block(parts.transform, stripe, x,y-.28f,z,.86f,.9f,.18f);
                }
            }
            if (winch != "center")
            {
                // shared.js fishAnchor, using the generated pinned depth/skin rules.
                var anchor = Qub3.Native.ProposedFishing.FishingMountCatalog.Anchor(hull,
                    skin, winch, new V3(0,0,0), Qub3.Native.Q4.Identity);
                // updateHullMounts divides by the ship scale before positioning parts.
                // Hull meshes mirror source Z (OriginalArt.Voxels).
                float x = (float)anchor.X/scale, y = (float)anchor.Y/scale,
                    z = -(float)anchor.Z/scale;
                Block(parts.transform, band, x*.5f,y+.26f,z,Mathf.Abs(x)+.32f,.22f,.42f);
                Block(parts.transform, metal, x,y+.1f,z,.57f,.32f,.55f);
            }
            return parts;
        }

        static void Block(Transform parent, Material material, float x, float y, float z,
            float width, float height, float length)
        {
            var block = new GameObject("Hull mount block");
            block.layer = parent.gameObject.layer;
            block.transform.SetParent(parent, false);
            block.transform.localPosition = new Vector3(x,y,z);
            block.transform.localScale = new Vector3(width,height,length);
            block.AddComponent<MeshFilter>().sharedMesh = Cube();
            block.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        // Unit cube with white vertex colors, which the original lit shader multiplies.
        static Mesh Cube()
        {
            if (cube) return cube;
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = UnityEngine.Object.Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);
            OwnedUnityResources.Release(primitive);
            var white = new Color[cube.vertexCount];
            for (int i = 0; i < white.Length; i++) white[i] = Color.white;
            cube.colors = white;
            return cube;
        }
    }

    // Private visual surface. No live ship cloned, no gameplay camera or Unity
    // AudioListener modified. An actually displayed main-menu Repaint may export
    // a scoped numeric source-space pose; in-match widget rendering never does.
    // Owns an isolated manual render to an offscreen texture; stage is inactive outside Render().
    // The host supplies ONLY a LobbyFleetPresentation built after NativeSocial admitted that party.
    public sealed class NativeLobbyFleetPreview : IDisposable
    {
        const int PrivateLayer = 31; // project TagManager has this layer unused at pinned source
        readonly List<(GameObject model,LobbyFleetPresentation.Ship ship)> ships =
            new List<(GameObject,LobbyFleetPresentation.Ship)>();
        GameObject stage;
        Camera camera;
        RenderTexture target;
        ShipLiveryView livery;
        LobbyFleetPresentation plan;
        string identity;
        GUIStyle tagStyle;
        double time;
        Material mountMetal, mountBand, mountStripe;
        bool disposed;
        long renderRevision, displayedRevision, completedSerial;
        int displayedFrame = -1, renderedCamera, renderedTexture;
        bool renderedMainMenu;
        V3 renderedSourcePosition;
        public readonly struct MenuDisplay
        {
            public readonly string PlanIdentity;
            public readonly LobbyFleetPresentation Plan;
            public readonly int CameraInstance, TextureInstance;
            public readonly long RenderRevision, FrameSerial;
            public readonly V3 SourcePosition;
            internal MenuDisplay(LobbyFleetPresentation plan, int camera, int texture,
                long revision, long serial, V3 position)
            { Plan=plan; PlanIdentity=plan.Identity; CameraInstance=camera; TextureInstance=texture;
              RenderRevision=revision; FrameSerial=serial; SourcePosition=position; }
        }
        public bool Ready => plan!=null && camera && stage;
        public bool CompletedThisFrame(int frame) => frame>0 && displayedFrame==frame;
        public void Present(LobbyFleetPresentation next)
        {
            if (disposed) throw new ObjectDisposedException(nameof(NativeLobbyFleetPreview));
            if (next!=null && stage && next.Identity==identity && next.PartyCode==plan?.PartyCode) return;
            Clear();
            if (next==null) return;
            plan=next; identity=next.Identity;
            stage=new GameObject("QUB3 menu fleet: private inactive stage");
            stage.transform.position=new Vector3(0,380,1250);
            // Suppress main/world camera visibility even when its cullingMask includes layer31.
            stage.SetActive(false);
            var cameraObject=new GameObject("QUB3 menu fleet: offscreen-only camera");
            camera=cameraObject.AddComponent<Camera>();
            camera.enabled=false; camera.cullingMask=1<<PrivateLayer;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(16f/255f,8f/255f,32f/255f,0);
            camera.nearClipPlane=.1f; camera.farClipPlane=10000;
            camera.allowHDR=false; camera.allowMSAA=false;
            // Stage-owned light: world lights are not preview facts and cannot be borrowed.
            var lamp = new GameObject("QUB3 menu fleet private key light");
            lamp.layer = PrivateLayer;
            lamp.transform.SetParent(stage.transform, false);
            var key = lamp.AddComponent<Light>();
            key.type = LightType.Directional; key.cullingMask = 1 << PrivateLayer;
            key.shadows = LightShadows.None; key.intensity = 1.35f;
            lamp.transform.localRotation = Quaternion.LookRotation(new Vector3(-.4f,-1f,-.6f));
            // Dedicated per-stage livery materials, not shared showroom/sector materials.
            try
            {
                livery=new ShipLiveryView();
                foreach(var ship in next.Ships)
                {
                    var mesh=OriginalArt.Ship(ship.Loadout,0,stage.transform,
                        new Color(62f/255f,232f/255f,210f/255f,1));
                    if (!mesh) throw new InvalidOperationException("Missing original fleet hull " + ship.Hull);
                    PilotArt.Apply(mesh,ship.PilotLook);
                    SetLayer(mesh.transform,PrivateLayer);
                    mesh.transform.localPosition=new Vector3((float)ship.X,0,(float)ship.Z);
                    mesh.transform.localRotation=Quaternion.Euler(0,(float)(ship.InitialYaw*Mathf.Rad2Deg),0);
                    if (!string.IsNullOrEmpty(ship.Livery) && !livery.Apply(mesh,ship.Loadout,ship.Livery))
                        throw new InvalidOperationException("Fleet livery unavailable: "+ship.Livery);
                    if (ship.Own && ship.Mount != null) AddOwnMount(mesh, ship);
                    ships.Add((mesh,ship));
                }
            }
            catch { Clear(); throw; } // Never silently show a default paint for an accepted peer finish.
        }
        // Original _mounts.js updateHullMounts: only accepted own hull mounts are
        // displayed; peers do not publish mount layouts in server.partyState.
        void AddOwnMount(GameObject mesh, LobbyFleetPresentation.Ship ship) =>
            NativeHullMounts.Build(mesh, ship.Hull, (string)ship.Loadout["skin"], ship.Mount,
                Metal(), Band(), Stripe());
        Material Material(ref Material value, string hex)
        {
            if (value) return value;
            var shader = Shader.Find("Unlit/Color");
            if (!shader) throw new InvalidOperationException("Private preview mount shader unavailable");
            return value = new Material(shader) { color = OriginalArt.ColorOf(hex) };
        }
        Material Metal() => Material(ref mountMetal, "#586574");
        Material Band() => Material(ref mountBand, "#a6b7c1");
        Material Stripe() => Material(ref mountStripe, "#e49c4e");
        static void SetLayer(Transform root,int layer)
        {
            root.gameObject.layer=layer;
            foreach(Transform child in root) SetLayer(child,layer);
        }
        public void Render(int width,int height,float fov,float deltaTime) =>
            RenderCore(width,height,fov,deltaTime,width,height,false);

        // The private RT may be cropped, but the actual owned camera's source-space
        // pose and projection use the FULL presentation viewport and browser menu FOV.
        public bool RenderMainMenu(int textureWidth,int textureHeight,int viewportWidth,
            int viewportHeight,float deltaTime) => RenderCore(textureWidth,textureHeight,50,
                deltaTime,viewportWidth,viewportHeight,true);

        bool RenderCore(int width,int height,float fov,float deltaTime,
            int fitWidth,int fitHeight,bool mainMenu)
        {
            renderedMainMenu=false;
            if (disposed || plan==null || !camera || !stage || width<=0 || height<=0
                || fitWidth<=0 || fitHeight<=0) return false;
            if (target==null || target.width!=width || target.height!=height)
            {
                ReleaseTarget();
                target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32)
                { name="QUB3 own/party menu fleet (private)", antiAliasing=1 };
                if (!target.Create()) { ReleaseTarget(); return false; }
                camera.targetTexture=target;
            }
            var fit=plan.Fit(fitWidth,fitHeight,fov);
            camera.fieldOfView=fov;camera.aspect=(float)fitWidth/fitHeight;
            // Source PREV=(0,380,1250) and +Z distance: this private stage uses
            // the source convention directly; WorldView.Position's -Z is flight-only.
            camera.transform.position=new Vector3(0,(float)fit.PositionY,(float)fit.PositionZ);
            camera.transform.LookAt(new Vector3((float)fit.TargetX,(float)fit.TargetY,(float)fit.TargetZ));
            time+=Math.Max(0,deltaTime);
            foreach(var item in ships)
            {
                item.model.transform.localRotation=Quaternion.Euler(
                    (float)(Math.Sin(time*.4)*.06*Mathf.Rad2Deg),
                    (float)((item.ship.InitialYaw+time*.35)*Mathf.Rad2Deg),0);
            }
            stage.SetActive(true);
            try {camera.Render();}
            finally {stage.SetActive(false);}
            if (!camera || !target || !target.IsCreated()) return false;
            ++renderRevision; // only a successful manual render mints a new revision
            if (mainMenu)
            {
                var actual=camera.transform.position; // read BACK the real rendered camera
                if (float.IsNaN(actual.x) || float.IsInfinity(actual.x)
                    || float.IsNaN(actual.y) || float.IsInfinity(actual.y)
                    || float.IsNaN(actual.z) || float.IsInfinity(actual.z)
                    || Mathf.Abs(camera.fieldOfView-50)>1e-4f
                    || Mathf.Abs(camera.aspect-(float)fitWidth/fitHeight)>1e-4f) return false;
                renderedCamera=camera.GetInstanceID(); renderedTexture=target.GetInstanceID();
                renderedSourcePosition=new V3(actual.x,actual.y,actual.z);
                renderedMainMenu=true;
            }
            return true;
        }

        // Call from a dedicated OUTSIDE-scroll main-menu surface after EndArea.
        // Bounds are completely in the real screen and do not overlap the menu
        // panel: there is no implicit GUILayout scroll clip or offscreen RT authority.
        public bool DrawMainMenu(Rect bounds, int viewportWidth, int viewportHeight,
            int frame, out MenuDisplay display)
        {
            display=default;
            if (!renderedMainMenu || !Ready || !target || !target.IsCreated()
                || Event.current == null || Event.current.type != EventType.Repaint
                || frame<=displayedFrame || renderRevision<=displayedRevision
                || renderedCamera!=camera.GetInstanceID() || renderedTexture!=target.GetInstanceID()
                || viewportWidth<=0 || viewportHeight<=0 || bounds.width<100 || bounds.height<100
                || bounds.xMin<0 || bounds.yMin<0 || bounds.xMax>viewportWidth || bounds.yMax>viewportHeight)
                return false;
            Draw(bounds); // GUI.DrawTexture and all labels must complete, not merely Layout.
            if (!camera || !target || renderedCamera!=camera.GetInstanceID()
                || renderedTexture!=target.GetInstanceID()) return false;
            displayedFrame=frame; displayedRevision=renderRevision;
            ++completedSerial;
            display=new MenuDisplay(plan,renderedCamera,renderedTexture,
                renderRevision,completedSerial,renderedSourcePosition);
            return true;
        }
        // Call BEFORE the main menu GUI panels. A private render target avoids collection28/cockpit29
        // masks and c243's listener/main-camera lifecycle; texture ownership remains in this stage.
        public void Draw(Rect bounds)
        {
            if (!Ready || !target || Event.current == null || Event.current.type!=EventType.Repaint) return;
            GUI.DrawTexture(bounds,target,ScaleMode.StretchToFill,true);
            if (tagStyle==null) tagStyle=NativeFonts.Apply(new GUIStyle(GUI.skin.label) {
                alignment=TextAnchor.MiddleCenter,fontSize=18,
                normal={ textColor=new Color(243f/255f,236f/255f,255f/255f) }
            },NativeFonts.Face.ChakraSemiBold);
            // Loaded once; preserve Chakra Petch 600 with per-callsign Unicode fallback.
            foreach(var item in ships)
            {
                if (item.ship.Own || string.IsNullOrEmpty(item.ship.Name)) continue;
                Vector3 world=stage.transform.TransformPoint(new Vector3(
                    (float)item.ship.X,(float)item.ship.TagY,(float)item.ship.Z));
                Vector3 pixel=camera.WorldToScreenPoint(world);
                if (pixel.z<=0) continue;
                float x=bounds.x+(pixel.x/target.width)*bounds.width;
                float y=bounds.y+(1-pixel.y/target.height)*bounds.height;
                float w=Mathf.Min(250f,Mathf.Max(88f,bounds.width*.16f)), h=30;
                var label=new Rect(x-w/2,y-h/2,w,h);
                Color saved=GUI.color;
                GUI.color=new Color(16f/255f,8f/255f,32f/255f,.78f);
                GUI.DrawTexture(label,Texture2D.whiteTexture);
                GUI.color=new Color(60f/255f,240f/255f,255f/255f,1);
                GUI.DrawTexture(new Rect(label.x,label.yMax-3,label.width,3),Texture2D.whiteTexture);
                GUI.color=saved;
                GUI.Label(label,item.ship.Name,NativeFonts.ForText(tagStyle,item.ship.Name));
            }
        }
        void ReleaseTarget()
        {
            if (!target) return;
            if (camera) camera.targetTexture=null;
            target.Release();OwnedUnityResources.Release(target);target=null;
        }
        public void Clear()
        {
            ReleaseTarget();
            if (stage) OwnedUnityResources.Release(stage);
            if (camera) OwnedUnityResources.Release(camera.gameObject);
            stage=null;camera=null;ships.Clear();
            livery?.Dispose(); livery=null;
            if (mountMetal) OwnedUnityResources.Release(mountMetal);
            if (mountBand) OwnedUnityResources.Release(mountBand);
            if (mountStripe) OwnedUnityResources.Release(mountStripe);
            mountMetal=mountBand=mountStripe=null;
            plan=null; identity=null; time=0;
            renderedMainMenu=false; renderedCamera=renderedTexture=0;
            renderedSourcePosition=default;
            // Render revision/frame serial do NOT reset on stage replacement: an old
            // RT, camera or GUI pass cannot inherit fresh display authority.
        }
        public void Dispose() {if(disposed) return; disposed=true; Clear();}
    }
}
