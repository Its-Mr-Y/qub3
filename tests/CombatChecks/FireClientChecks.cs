using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

class ClientChecks
{
    static int count;

    static void Check(bool condition, string label)
    {
        if (!condition)
            throw new Exception(label);
        count++;
    }

    static void Fire(Game game, FireIntent intent)
    {
        var c = new Command
        {
            Throttle = .5,
            FirePrimary = intent.Primary,
            FireSecondary = intent.Secondary,
            FireTimeMs = intent.ClientMilliseconds,
            FireAimPrimary = intent.AimPrimary,
            FireAimSecondary = intent.AimSecondary,
        };
        game.Step(c);
        game.Step(c);
    }

    static JObject Sent(Session s)
    {
        var field = typeof(Session).GetField(
            "outgoing",
            BindingFlags.NonPublic | BindingFlags.Instance
        );
        var q = (ConcurrentQueue<string>)field.GetValue(s);
        Check(q.TryDequeue(out var raw), "two inputs queued");
        return JObject.Parse(raw);
    }

    static void Enable(Game game, bool combat)
    {
        game.Playing = true;
        typeof(Game)
            .GetProperty("LocalAlive")
            .GetSetMethod(true)
            .Invoke(game, new object[] { true });
        typeof(Game)
            .GetProperty("CombatFireSupported")
            .GetSetMethod(true)
            .Invoke(game, new object[] { combat });
        game.Session.Connected = true;
    }

    public static void Run()
    {
        var nose = CombatAim.Nose(Q4.Identity);
        Check(nose.Z == -1 && nose.X == 0 && nose.Y == 0, "nose -Z");
        var y = CombatAim.Nose(Q4.EulerXYZ(new V3(0, Math.PI / 2, 0)));
        Check(
            Math.Abs(y.X + 1) < 1e-12 && Math.Abs(y.Length - 1) < 1e-12,
            "quaternion aim world coordinates"
        );
        Check(
            FireInput
                .Sample(new FireButtons { MouseSecondary = true }, true, Q4.Identity, 1)
                .Secondary,
            "right mouse source secondary"
        );
        Check(
            !FireInput.Sample(new FireButtons { PadPrimary = true }, false, Q4.Identity, 1).Primary,
            "pad trigger blocked when not ready"
        );
        var full = new Command
        {
            FirePrimary = true,
            FireSecondary = true,
            Brake = true,
            EngineOff = true,
            GearDown = true,
            Stop = true,
        };
        Check(
            full.Flags == (1 | 2 | 64 | 128 | 256 | 512) && (full.Flags & (4 | 8 | 16 | 32)) == 0,
            "command bits do not overlap skills or tool"
        );
        var b = new FireButtons { MousePrimary = true, PadSecondary = true };
        var intent = FireInput.Sample(b, true, Q4.Identity, 1234567);
        Check(
            intent.Primary && intent.Secondary && intent.ClientMilliseconds == 1234567,
            "both source defaults"
        );
        Check(!FireInput.Sample(b, false, Q4.Identity, 1).Primary, "overlay/focus/dead gating");
        Check(CombatAim.NoSelectedTarget == 0, "no guessed target");
        using (var s = new Session("http://127.0.0.1:18092", 4))
        {
            var g = new Game(s);
            Enable(g, true);
            g.SectorTravelSupported = true;
            Fire(g, intent);
            var packet = Sent(s);
            Check(
                (string)packet["t"] == "in" && (int)packet["tg"] == 0 && (int)packet["mid"] == -1,
                "combat input request shape and clear target"
            );
            var rows = (JArray)packet["c"];
            Check(
                rows.Count == 2 && (long)rows[0][0] == 1 && (long)rows[1][0] == 2,
                "two monotonic commands"
            );
            foreach (JArray row in rows)
            {
                Check(
                    row.Count == 16 && ((int)row[8] & 3) == 3 && (int)row[8] == 3,
                    "only two fire bits in command domain"
                );
                Check(
                    (double)row[9] == 1234567 && (double)row[12] == -1 && (double)row[15] == -1,
                    "timestamp and independent aim slots"
                );
            }
        }
        using (var s = new Session("http://127.0.0.1:18092", 3))
        {
            var g = new Game(s);
            Enable(g, false);
            g.SectorTravelSupported = true;
            Fire(g, intent);
            var packet = Sent(s);
            Check(packet["tg"] == null && (int)packet["mid"] == -1, "sector-only negative control");
            foreach (JArray row in (JArray)packet["c"])
                Check(row.Count == 9 && ((int)row[8] & 3) == 0, "no fire or extra aim for 1.3");
        }
        using (var s = new Session("http://127.0.0.1:18092", 2))
        {
            var g = new Game(s);
            Enable(g, false);
            Fire(g, intent);
            var packet = Sent(s);
            Check(
                packet["mid"] == null
                    && packet["tg"] == null
                    && ((JArray)((JArray)packet["c"])[0]).Count == 9,
                "default 1.2 negative control"
            );
        }
        // The real welcome guard must not authorize 1.4 merely from a requested minor.
        using (var s = new Session("http://127.0.0.1:18092", 4))
        {
            var g = new Game(s);
            var downgraded = new JObject
            {
                ["t"] = "welcome",
                ["pid"] = "p",
                ["protocol"] = new JObject
                {
                    ["name"] = "qub3-native",
                    ["major"] = 1,
                    ["minor"] = 3,
                    ["features"] = new JArray("hub-docking", "sector-travel"),
                },
            };
            bool refused = false;
            try
            {
                g.Accept(downgraded, 1);
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }
            Check(refused && !g.CombatFireSupported, "requested 1.4 downgrade denied");
            ((JObject)downgraded["protocol"])["minor"] = 4;
            refused = false;
            try
            {
                g.Accept(downgraded, 1);
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }
            Check(refused && !g.CombatFireSupported, "unadvertised 1.4 denied");
        }
        using (var s = new Session("http://127.0.0.1:18092", 2))
        {
            var g = new Game(s);
            g.Accept(
                new JObject
                {
                    ["t"] = "welcome",
                    ["pid"] = "p",
                    ["protocol"] = new JObject
                    {
                        ["name"] = "qub3-native",
                        ["major"] = 1,
                        ["minor"] = 4,
                        ["features"] = new JArray("combat-fire", "sector-travel"),
                    },
                },
                1
            );
            Check(g.Fatal && !g.CombatFireSupported, "default 1.2 rejects unsolicited 1.4");
        }
        using (var s = new Session("http://127.0.0.1:18092", 4))
        {
            s.Connected = true;
            var g = new Game(s);
            g.Accept(
                new JObject
                {
                    ["t"] = "welcome",
                    ["pid"] = "p",
                    // Advertising hub-services requires the real pubProf inventory/sequence shape,
                    // even though this scenario exercises combat capability admission.
                    ["prof"] = new JObject { ["callsign"] = "fixture", ["cargo"] = new JObject(),
                        ["vault"] = new JObject(), ["credits"] = 0, ["tradeSeq"] = 0 },
                    ["protocol"] = new JObject
                    {
                        ["name"] = "qub3-native",
                        ["major"] = 1,
                        ["minor"] = 4,
                        ["features"] = new JArray(
                            "hub-docking",
                            "hub-services",
                            "sector-travel",
                            "combat-fire"
                        ),
                    },
                },
                1
            );
            Check(
                g.Welcomed && g.CombatFireSupported && g.SectorTravelSupported,
                "explicit 1.4 welcome capability accepted"
            );
            Check((string)Sent(s)["t"] == "sector", "sector entry unchanged");
        }
        var neutral = FireInput.Sample(b, false, Q4.Identity, 30);
        Check(!neutral.Primary && !neutral.Secondary, "menu/focus release");
        Check(
            !FireInput.Sample(new FireButtons(), true, Q4.Identity, double.NaN).Primary,
            "no pressed button"
        );
        Console.WriteLine("PASS " + count + " actual-source C# checks");
    }
}
