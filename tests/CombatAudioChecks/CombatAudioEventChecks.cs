// Actual current Core CombatPresentation + surgical staged hook; no Core mocks.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

var ships = new Dictionary<int, RemoteShip>
{
    [7] = new RemoteShip
    {
        Id = 7,
        Loadout = JObject.Parse("{\"wep\":\"kinetic\",\"wep2\":\"laser\"}"),
    },
    [8] = new RemoteShip
    {
        Id = 8,
        Loadout = JObject.Parse("{\"wep\":\"mag\",\"wep2\":\"laser\"}"),
    },
};

// NativeApp maps an already validated weapon key to the sound enum without a table allocation.
foreach (CombatWeapon weapon in Enum.GetValues(typeof(CombatWeapon)))
    if (weapon.ToString() != ((Qub3.Native.AudioPreview.CombatSound)(int)weapon).ToString())
        throw new Exception("weapon/sound key mapping drift");
var v = new CombatPresentation();
void Check(bool ok, string label)
{
    if (!ok)
        throw new Exception(label);
}
void Accept(string json) => v.Accept(JArray.Parse(json), 2, ships, 8, Q4.Identity);
Accept("[\"f\",7,[1,2,3],[[0,0,-1],[0,1,0]],0,0]");
Check(
    v.AcceptedSoundEvents == 1
        && v.BoltCount == 2
        && v.GetBolt(0).Weapon == CombatWeapon.Kinetic
        && v.OwnBoltEvents == 0,
    "one remote sound per salvo"
);
Accept("[\"f\",8,[0,0,0],[[0,0,-1]],0,0]");
Check(
    v.AcceptedSoundEvents == 2 && v.OwnBoltEvents == 1 && v.GetBolt(2).Weapon == CombatWeapon.Mag,
    "own mag"
);
Accept("[\"bz\",7,1,0,0,-1,55,0]");
Accept("[\"bz\",7,1,0,0,-1,60,0]");
Accept("[\"bz\",8,1,0,0,-1,60,0]");
Check(
    v.AcceptedSoundEvents == 5
        && v.BeamCount == 2
        && v.OwnBeamEvents == 1
        && v.GetBeam(0).Length == 60,
    "beam replacement / own / remote"
);
foreach (
    var json in new[]
    {
        "[\"f\",7,[1,2,3],[[0,0,0]],0,0]",
        "[\"f\",7,[1,2,3],[[0,0,-1]],1,0]",
        "[\"f\",42,[1,2,3],[[0,0,-1]],0,0]",
        "[\"f\",7,[1e300,2,3],[[0,0,-1]],0,0]",
        "[\"bz\",7,0,0,0,-1,60,0]",
        "[\"bz\",7,1,0,0,0,60,0]",
        "[\"bz\",7,1,0,0,-1,-1,0]",
        "[\"f\",7,[1,2,3],[[0,0,-1]],-1,0]",
        "[\"f\",7,[1,2,3],[[0,0,-1]],0,-1]",
        "[\"f\",7,[1,2,3],[[0,0,-1]],0,0,4]",
        "[\"bz\",7,1,0,0,-1,60,-1]",
        "[\"sp\",7,1,2,3]",
    }
)
    Accept(json);
Check(
    v.AcceptedSoundEvents == 5 && v.BoltCount == 3 && v.BeamCount == 2,
    "invalid events stay silent"
);

// Fill fixed-capacity arrays; overflowing newest must not sound, but a valid
// same-slot beam replacement is still admitted at capacity.
v.Clear();
for (int i = 0; i < CombatPresentation.ProjectileCapacity; i++)
    Accept("[\"f\",7,[1,2,3],[[0,0,-1]],0,0]");
Check(
    v.AcceptedSoundEvents == CombatPresentation.ProjectileCapacity
        && v.BoltCount == CombatPresentation.ProjectileCapacity,
    "bolt fill"
);
Accept("[\"f\",7,[1,2,3],[[0,0,-1]],0,0]");
Check(
    v.DroppedBolts == 1 && v.AcceptedSoundEvents == CombatPresentation.ProjectileCapacity,
    "overflow bolt silent"
);
v.Clear();
for (int i = 1; i <= CombatPresentation.BeamCapacity; i++)
{
    ships[i + 100] = new RemoteShip
    {
        Id = i + 100,
        Loadout = JObject.Parse("{\"wep\":\"laser\"}"),
    };
    Accept("[\"bz\"," + (i + 100) + ",0,0,0,-1,60,0]");
}
Check(
    v.AcceptedSoundEvents == CombatPresentation.BeamCapacity
        && v.BeamCount == CombatPresentation.BeamCapacity,
    "beam fill"
);
ships[900] = new RemoteShip { Id = 900, Loadout = JObject.Parse("{\"wep\":\"laser\"}") };
Accept("[\"bz\",900,0,0,0,-1,60,0]");
Check(
    v.DroppedBeams == 1 && v.AcceptedSoundEvents == CombatPresentation.BeamCapacity,
    "overflow beam silent"
);
Accept("[\"bz\",101,0,0,0,-1,67,0]");
Check(
    v.AcceptedSoundEvents == CombatPresentation.BeamCapacity + 1 && v.GetBeam(0).Length == 67,
    "replacement at full capacity sounds"
);
v.Clear();
Check(
    v.AcceptedSoundEvents == 0
        && v.DroppedBolts == 0
        && v.DroppedBeams == 0
        && v.BoltCount == 0
        && v.BeamCount == 0,
    "reset"
);

// Exercise the delivered Game.Pump notification with a real Session queue and
// real Core validator, offline only: explicitly seeded presentation state is not
// a claimed accepted welcome/match/socket or a Unity player test.
using (var session = new Session("http://127.0.0.1:18080", 5))
{
    session.Connected = true;
    session.Generation = 1;
    var game = new Game(session);
    game.Pump(1); // install real generation; no synthetic wire frame yet
    game.Playing = true;
    game.World.Ready = true;
    game.You = 8;
    game.Ships[7] = ships[7];
    game.Ships[8] = ships[8];
    int callbacks = 0;
    game.CombatSoundAccepted += e =>
    {
        callbacks++;
        Check(e != null && (string)e[0] != null, "non-null accepted event");
    };
    void PumpEvent(string json)
    {
        var e = JArray.Parse(json);
        session.Incoming.Enqueue(
            new InboundFrame(
                1,
                new JObject
                {
                    ["t"] = "e",
                    ["e"] = new JArray { e },
                }
            )
        );
        game.Pump(2);
    }
    PumpEvent("[\"f\",7,[1,2,3],[[0,0,-1],[0,1,0]],0,0]");
    Check(
        callbacks == 1 && game.Combat.AcceptedSoundEvents == 1 && game.Combat.BoltCount == 2,
        "real Pump remote salvo notification"
    );
    PumpEvent("[\"f\",7,[1,2,3],[[0,0,0]],0,0]");
    PumpEvent("[\"bz\",7,0,0,0,-1,60,0]");
    Check(callbacks == 1, "real Pump invalid notifications silent");
    PumpEvent("[\"bz\",8,1,0,0,-1,60,0]");
    PumpEvent("[\"bz\",8,1,0,0,-1,61,0]");
    Check(
        callbacks == 3 && game.Combat.AcceptedSoundEvents == 3 && game.Combat.BeamCount == 1,
        "real Pump beam replacement"
    );
    // Fills capacity through real received events; newest overflow remains silent.
    for (int j = game.Combat.BoltCount; j < CombatPresentation.ProjectileCapacity; j++)
        PumpEvent("[\"f\",7,[1,2,3],[[0,0,-1]],0,0]");
    Check(callbacks == CombatPresentation.ProjectileCapacity + 1, "real Pump bolt fill count");
    PumpEvent("[\"f\",7,[1,2,3],[[0,0,-1]],0,0]");
    Check(
        callbacks == CombatPresentation.ProjectileCapacity + 1 && game.Combat.DroppedBolts == 1,
        "real Pump overflow silent"
    );
    game.Combat.Clear();
    Check(game.Combat.AcceptedSoundEvents == 0, "real Core visual reset");
    PumpEvent("[\"f\",8,[1,2,3],[[0,0,-1]],0,0]");
    Check(
        callbacks == CombatPresentation.ProjectileCapacity + 2 && game.Combat.OwnBoltEvents == 1,
        "real Pump own shot after reset"
    );
    session.Generation = 2;
    game.Pump(3); // real generation invalidation, resets counters and remote identities
    Check(
        game.Combat.AcceptedSoundEvents == 0 && game.Ships.Count == 0 && !game.Playing,
        "real generation reset"
    );
    session.Incoming.Enqueue(
        new InboundFrame(
            1,
            new JObject
            {
                ["t"] = "e",
                ["e"] = new JArray { JArray.Parse("[\"f\",7,[1,2,3],[[0,0,-1]],0,0]") },
            }
        )
    );
    game.Pump(4);
    Check(callbacks == CombatPresentation.ProjectileCapacity + 2, "stale generation ignored");
}
Console.WriteLine(
    "PASS: current Core own/remote/salvo/beam replace, 12 rejected, both full-capacity drops, replacement at capacity, reset"
);
