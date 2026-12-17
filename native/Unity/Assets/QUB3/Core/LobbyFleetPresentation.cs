using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Pure, immutable admitted-party projection. NativeSocial deliberately does not keep lo/livery:
    // the host must call this only AFTER Social.Accept on the exact same received party frame.
    // Neither names nor a locally guessed loadout confer party identity.
    public sealed class LobbyFleetPresentation
    {
        public sealed class Ship
        {
            public readonly string Pid, Name, Hull, Livery, PilotLook;
            public readonly bool Own;
            public readonly double Radius, X, Z, InitialYaw, TagY;
            readonly JObject loadout, mount;
            public JObject Loadout => (JObject)loadout.DeepClone();
            public JObject Mount => mount == null ? null : (JObject)mount.DeepClone();
            internal Ship(string pid, string name, JObject lo, string livery, string pilotLook, JObject ownMount,
                double radius, double x, double z, double yaw, bool own)
            {
                Pid = pid; Name = name; Hull = (string)lo["hull"]; loadout = (JObject)lo.DeepClone();
                Livery = livery; PilotLook = pilotLook; mount = ownMount == null ? null : (JObject)ownMount.DeepClone();
                Radius = radius; X = x; Z = z; InitialYaw = yaw; Own = own; TagY = radius + 2;
            }
        }
        public sealed class CameraFit
        {
            public readonly double Distance, PositionY, PositionZ, TargetX, TargetY, TargetZ;
            internal CameraFit(double d,double y,double z,double tx,double ty,double tz)
            { Distance=d; PositionY=y; PositionZ=z; TargetX=tx; TargetY=ty; TargetZ=tz; }
        }
        public ReadOnlyCollection<Ship> Ships { get; }
        public double Gap { get; }
        public double Span { get; }
        public string Identity { get; }
        public string PartyCode { get; }
        LobbyFleetPresentation(List<Ship> ships, double gap, double span, string identity, string partyCode)
        { Ships=ships.AsReadOnly(); Gap=gap; Span=span; Identity=identity; PartyCode=partyCode; }
        static string Text(JToken t, int max, bool empty = false)
        {
            if (t?.Type != JTokenType.String) return null;
            string s=(string)t;
            return s!=null && s.Length<=max && (empty||s.Length>0) ? s : null;
        }
        static bool ValidLoadout(JObject lo, JObject catalog)
        {
            string hull=Text(lo?["hull"],64), wep=Text(lo?["wep"],64),
                wep2=Text(lo?["wep2"],64), shd=Text(lo?["shd"],64),
                skin=Text(lo?["skin"],64,true), trail=Text(lo?["trail"],64,true);
            if (hull==null || wep==null || wep2==null || shd==null || skin==null || trail==null
                || !(catalog?["HULLS"]?[hull] is JObject)
                || catalog["WEAPONS"]?[wep]==null || catalog["WEAPONS"]?[wep2]==null
                || catalog["SHIELDS"]?[shd]==null || !(catalog["PAINTS"] is JArray paints)
                || !(catalog["ENGINES"] is JArray engines)) return false;
            if (skin.Length>0)
            {
                if (!(catalog["SKINS"] is JArray skins)) return false;
                bool found=false; foreach (var candidate in skins) if ((string)candidate==skin) found=true;
                if (!found) return false;
            }
            if (trail.Length>0 && catalog["TRAILS"]?[trail]==null) return false;
            foreach (string key in new[] {"paint","trim","gearPaint","eng"})
                if (lo[key]?.Type != JTokenType.Integer || !int.TryParse(lo[key].ToString(),
                    NumberStyles.Integer,CultureInfo.InvariantCulture,out _)) return false;
            int paint=(int)lo["paint"],trim=(int)lo["trim"],gear=(int)lo["gearPaint"],eng=(int)lo["eng"];
            return paint>=0 && paint<paints.Count && trim>=0 && trim<paints.Count
                && gear>=-1 && gear<paints.Count && eng>=0 && eng<engines.Count;
        }
        static double Radius(JObject lo, JObject catalog)
        {
            var h=catalog?["HULLS"]?[(string)lo["hull"]];
            if ((h?["r"]?.Type != JTokenType.Float && h?["r"]?.Type != JTokenType.Integer)
                || (h["size"]?.Type != JTokenType.Float && h["size"]?.Type != JTokenType.Integer)) return 0;
            double radius=(double)h["r"]*(double)h["size"];
            return double.IsNaN(radius)||double.IsInfinity(radius)||radius<=0||radius>1000 ? 0 : radius;
        }
        public CameraFit Fit(double width, double height, double fieldOfViewDegrees)
        {
            if (width<=0||height<=0||fieldOfViewDegrees<=1||fieldOfViewDegrees>=179)
                throw new ArgumentOutOfRangeException(nameof(width),"Invalid preview viewport or FOV.");
            double r=Ships.FindOwn().Radius, d=r*4.2+7;
            double tv=Math.Tan(fieldOfViewDegrees*Math.PI/360), aspect=width/height;
            bool narrow=width<=760;
            double free=narrow?.9:Math.Max(.35,(width-500)/width)*.72;
            double distance=Math.Max(d,Span/(free*2*tv*aspect));
            return new CameraFit(distance,380+distance*.28,1250+distance,
                narrow?0:-distance*.4*tv*aspect,
                380+distance*.2+(narrow?-distance*.45*tv:0),1250);
        }
        public static bool TryCreate(JObject acceptedProfile, string ownPid, string ownLivery,
            string acceptedPartyCode, IReadOnlyList<NativeSocial.Member> acceptedMembers,
            JObject exactAcceptedPartyFrame, bool admittedByNativeSocial, JObject catalog,
            out LobbyFleetPresentation result)
        {
            result=null;
            if (string.IsNullOrEmpty(ownPid) || !(acceptedProfile?["lo"] is JObject ownLo)
                || !ValidLoadout(ownLo,catalog) || Radius(ownLo,catalog)<=0) return false;
            if (ownLivery!=null && ownLivery.Length>128) return false;
            var raw=new List<(string pid,string name,JObject lo,string livery,string look,JObject mount,double radius)>();
            string ownHull=(string)ownLo["hull"];
            var ownMount=acceptedProfile["mounts"] is JObject mounts ? mounts[ownHull] as JObject : null;
            raw.Add((ownPid,"",ownLo,ownLivery,PilotStyle.Look(acceptedProfile),ownMount,Radius(ownLo,catalog)));
            if (acceptedPartyCode!=null)
            {
                if (!admittedByNativeSocial || acceptedMembers==null
                    || exactAcceptedPartyFrame?["t"]?.Type!=JTokenType.String
                    || (string)exactAcceptedPartyFrame["t"]!="party"
                    || (string)exactAcceptedPartyFrame["code"]!=acceptedPartyCode
                    || !(exactAcceptedPartyFrame["members"] is JArray members)
                    || members.Count!=acceptedMembers.Count || members.Count>10) return false;
                int ownCount=0; var seen=new HashSet<string>(StringComparer.Ordinal);
                for (int i=0;i<members.Count;i++)
                {
                    if (!(members[i] is JObject m) || acceptedMembers[i]==null) return false;
                    string pid=Text(m["pid"],128), name=Text(m["name"],64);
                    if (pid==null || name==null || !seen.Add(pid) || pid!=acceptedMembers[i].Pid
                        || name!=acceptedMembers[i].Name || (string)m["hull"]!=acceptedMembers[i].Hull
                        || m["leader"]?.Type!=JTokenType.Boolean
                        || (bool)m["leader"]!=acceptedMembers[i].Leader) return false;
                    if (pid==ownPid) { ownCount++; continue; }
                    // Browser skips a missing peer lo rather than inventing a fighter.
                    if (m["lo"]==null || m["lo"].Type==JTokenType.Null) continue;
                    if (!(m["lo"] is JObject lo) || !ValidLoadout(lo,catalog)
                        || (string)lo["hull"]!=(string)m["hull"]) return false;
                    double radius=Radius(lo,catalog); if(radius<=0) return false;
                    if (m["livery"]!=null && m["livery"].Type!=JTokenType.Null
                        && m["livery"].Type!=JTokenType.String) return false;
                    string livery=(string)m["livery"];
                    if (livery!=null && livery.Length>128) return false;
                    raw.Add((pid,name,lo,livery,PilotStyle.Look(m),null,radius));
                }
                if (ownCount!=1) return false;
            }
            else if (exactAcceptedPartyFrame!=null || (acceptedMembers!=null && acceptedMembers.Count!=0))
                return false; // removal/rejoin must not display a stale crew.
            int n=raw.Count;
            double maxRadius=0;foreach(var item in raw) maxRadius=Math.Max(maxRadius,item.radius);
            double gap=maxRadius*2.9+4, span=(n-1)*gap+maxRadius*3;
            var row=new List<int>();for(int i=n-1;i>=1;i--) if(i%2==1) row.Add(i);
            row.Add(0);for(int i=2;i<n;i+=2) row.Add(i);
            var ships=new List<Ship>();
            for(int k=0;k<n;k++)
            {
                int index=row[k]; var item=raw[index];
                ships.Add(new Ship(item.pid,item.name,item.lo,item.livery,item.look,item.mount,item.radius,
                    (k-(n-1)/2.0)*gap,index==0?0:-3,index*.9,index==0));
            }
            // Stable identity contains source facts including loadout/livery, not display name only.
            var signature=new JArray();
            foreach(var s in ships) signature.Add(new JObject { ["pid"]=s.Pid,["name"]=s.Name,["lo"]=s.Loadout,
                ["livery"]=s.Livery,["pilotLook"]=s.PilotLook,["mount"]=s.Mount });
            result=new LobbyFleetPresentation(ships,gap,span,signature.ToString(Formatting.None),acceptedPartyCode);
            return true;
        }
    }
    static class LobbyOwnShip
    {
        public static LobbyFleetPresentation.Ship FindOwn(this ReadOnlyCollection<LobbyFleetPresentation.Ship> ships)
        { foreach(var ship in ships) if(ship.Own) return ship; throw new InvalidOperationException("Missing accepted own ship."); }
    }
}
