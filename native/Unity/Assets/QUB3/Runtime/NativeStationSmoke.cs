#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Development-only acceptance through the same semantic buttons used by controller UI.
    // Requires local-server.cjs --station-fixture, an explicitly offline-seeded disposable database.
    public sealed class NativeStationSmoke : MonoBehaviour
    {
        NativeApp app;
        int step,
            opened = -1;
        double since;
        bool activated,
            done;
        JObject before,
            final;
        string order;
        public bool Failed { get; private set; }
        public string Failure { get; private set; }
        readonly JArray results = new JArray();
        string Dir =>
            Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
            ?? Application.persistentDataPath;

        void Awake()
        {
            app = GetComponent<NativeApp>();
        }

        static long N(JToken t) => (long?)t ?? 0;

        static long V(JObject p, string key) => N(p["vault"]?[key]);

        void Assert(bool test, string name)
        {
            if (!test)
                throw new Exception(name);
            results.Add(
                new JObject
                {
                    ["step"] = step,
                    ["check"] = name,
                    ["passed"] = true,
                }
            );
        }

        void Capture(string name) =>
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "station-" + name + ".png"));

        public bool Tick()
        {
            if (done)
                return true;
            try
            {
                return Run();
            }
            catch (Exception e)
            {
                Failed = true;
                Failure = e.Message;
                Write(false);
                return false;
            }
        }

        bool Run()
        {
            var game = app.CurrentGame;
            var station = game.Station;
            var ui = app.Services;
            AssertOnceCapability(station);
            double now = Time.realtimeSinceStartupAsDouble;
            if (step >= 18)
            {
                final = station.Profile;
                ui.Close();
                done = true;
                Write(true);
                return true;
            }
            int page =
                step < 6 ? step
                : step <= 8 ? 2
                : step <= 12 ? 1
                : 4;
            if (opened != step)
            {
                if (station.PendingRequest || station.PendingTrade)
                    return false;
                before = station.Profile;
                if (step == 0)
                {
                    Assert(
                        station.Receipt != null,
                        "automatic unload receipt survived cg-before-m ordering"
                    );
                    Assert(
                        N(station.Receipt["items"]["ferrite"]) == 15
                            && N(station.Receipt["items"]["scrap"]) == 2,
                        "receipt matches synthetic cargo"
                    );
                    Assert(
                        N(before["cargo"]["ferrite"]) == 0 && N(before["cargo"]["scrap"]) == 0,
                        "server unloaded cargo"
                    );
                }
                if (step == 15 || step == 17)
                {
                    var book = station.Book;
                    var row = (book?["rows"] as JArray)
                        ?.OfType<JObject>()
                        .FirstOrDefault(r =>
                            (bool?)r["mine"] == true
                            && (string)r["side"] == (step == 15 ? "sell" : "buy")
                        );
                    if (row == null)
                    {
                        ui.ShowPage(4);
                        return false;
                    }
                    order = (string)row["id"];
                }
                ui.ShowPage(page);
                opened = step;
                since = now;
                activated = false;
                return false;
            }
            if (station.PendingRequest || station.PendingTrade)
                return false;
            if (!ui.Open && game.Docked && !app.StationInputBlocked)
            {
                ui.ShowPage(page);
                since = now;
                return false;
            }
            if (now - since < .5)
                return false;
            if (step < 6)
            {
                if (step == 5 && CollectionMode && !CollectionTick(ui, now))
                    return false;
                Capture(
                    new[] { "flight-deck", "hangar", "workshop", "vault", "exchange", "journey" }[
                        step
                    ]
                );
                step++;
                return false;
            }
            if (step == 13)
            {
                // Show post-edit manifest before Exchange tests; no fabricated transaction.
                Capture("equipped-interceptor");
                step++;
                return false;
            }
            if (step == 16 && !ui.BuySide)
            {
                if (ui.ActivateForSmoke("side"))
                    since = now;
                return false;
            }
            if (!activated)
            {
                string id =
                    step == 6 ? "refineplate"
                    : step == 7 ? "craftmlaser2"
                    : step == 8 ? "fittoolmlaser2"
                    : step == 9 ? "upengine"
                    : step == 10 ? "buyhull:interceptor"
                    : step == 11 ? "hull:interceptor"
                    : step == 12 ? "paint2"
                    : step == 14 ? "postsell"
                    : step == 16 ? "postbuy"
                    : "cancel" + order;
                if (!ui.ActivateForSmoke(id))
                    return false;
                activated = true;
                since = now;
                return false;
            }
            if (now - since < .5)
                return false;
            var p = station.Profile;
            switch (step)
            {
                case 6:
                    long refined = Math.Max(1, V(before, "ferrite") / 5);
                    Assert(
                        V(p, "plate") == V(before, "plate") + refined
                            && V(p, "ferrite") == V(before, "ferrite") - refined * 5,
                        "refine server material conversion"
                    );
                    Assert(
                        N(p["skills"]["engineering"]) == N(before["skills"]["engineering"]) + refined * 3,
                        "refine authoritative XP"
                    );
                    break;
                case 7:
                    Assert(
                        V(p, "mlaser2") == V(before, "mlaser2") + 1
                            && V(p, "plate") == V(before, "plate") - 12
                            && V(p, "lens") == V(before, "lens") - 4,
                        "craft server recipe costs and result"
                    );
                    break;
                case 8:
                    Assert(
                        (string)p["fit"]["tool"] == "mlaser2"
                            && V(p, "mlaser2") == V(before, "mlaser2") - 1,
                        "fit consumes vault module"
                    );
                    break;
                case 9:
                    Assert(
                        N(p["up"]["engine"]) == N(before["up"]["engine"]) + 1
                            && N(p["credits"]) == N(before["credits"]) - 350,
                        "upgrade server debit and level"
                    );
                    break;
                case 10:
                    Assert(
                        ((JArray)p["owned"]["hull"]).Values<string>().Contains("interceptor")
                            && N(p["credits"]) == N(before["credits"]) - 1650,
                        "hull purchase ownership and debit"
                    );
                    break;
                case 11:
                    Assert(
                        (string)p["lo"]["hull"] == "interceptor",
                        "hull equip confirmed in profile"
                    );
                    break;
                case 12:
                    Assert((int)p["lo"]["paint"] == 2, "paint equip confirmed in profile");
                    break;
                case 14:
                    Assert(
                        V(p, "scrap") == V(before, "scrap") - 1
                            && N(p["credits"]) == N(before["credits"]) - 1,
                        "sell listing escrow and listing tax"
                    );
                    break;
                case 15:
                    Assert(
                        V(p, "scrap") == V(before, "scrap") + 1
                            && N(p["credits"]) == N(before["credits"]),
                        "cancel returns item escrow, not listing tax"
                    );
                    break;
                case 16:
                    Assert(
                        N(p["credits"]) == N(before["credits"]) - 2,
                        "buy listing reserves funds plus tax"
                    );
                    break;
                case 17:
                    Assert(
                        N(p["credits"]) == N(before["credits"]) + 1
                            && V(p, "scrap") == V(before, "scrap"),
                        "cancel returns credit escrow, not listing tax"
                    );
                    break;
            }
            Capture("action-" + step);
            step++;
            return false;
        }

        bool CollectionMode =>
            Array.IndexOf(Environment.GetCommandLineArgs(), "--native-collection-smoke") >= 0;
        int collectionPhase;
        double collectionSince;

        void CaptureTexture(Texture texture, string name)
        {
            var previous = RenderTexture.active;
            var copy = RenderTexture.GetTemporary(
                texture.width,
                texture.height,
                0,
                RenderTextureFormat.ARGB32
            );
            var image = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, copy);
                RenderTexture.active = copy;
                image.ReadPixels(new Rect(0, 0, copy.width, copy.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(
                    Path.Combine(Dir, "collection-" + name + ".png"),
                    image.EncodeToPNG()
                );
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(copy);
                Destroy(image);
            }
        }

        bool CollectionTick(StationUI ui, double now)
        {
            var preview = ui.CollectionPreview;
            var keys = (JArray)StationUI.Catalog["FISH_KEYS"];
            string id = (string)keys[collectionPhase < 2 ? 0 : 1];
            if (collectionPhase == 0 || collectionPhase == 2)
            {
                if (!ui.ActivateForSmoke("collection:" + id))
                    return false;
                collectionSince = now;
                collectionPhase++;
                return false;
            }
            if (collectionPhase == 1 || collectionPhase == 3)
            {
                if (
                    preview.SelectedId != id
                    || !preview.HasSubject
                    || preview.PreviewTexture == null
                    || !ui.CollectionPreviewVisible
                    || now - collectionSince < .5
                )
                    return false;
                Assert(
                    ui.CollectionPreviewVisible,
                    "selected collection image is fully inside native scroll viewport"
                );
                bool known = collectionPhase == 1;
                Assert(
                    N(app.CurrentGame.Station.Profile["flog"]?[id]) == (known ? 1 : 0),
                    "collection uses explicit server fixture log"
                );
                Assert(
                    preview.IsSilhouette == !known,
                    known
                        ? "server-logged species reveals original colors"
                        : "unlogged species remains silhouette"
                );
                Assert(
                    CreatureArt.ActiveCount == 1
                        && CreatureArt.CachedCount <= CreatureArt.MaxTemplates,
                    "collection owns one bounded art lease"
                );
                CaptureTexture(preview.PreviewTexture, known ? "known" : "silhouette");
                Capture(known ? "collection-known" : "collection-silhouette");
                if (known)
                {
                    Assert(
                        ui.ActivateForSmoke("collection:orbitRight"),
                        "collection uses same rotation button path"
                    );
                    collectionPhase = 2;
                    return false;
                }
                // Hold this form through the deferred full-frame capture.
                collectionPhase = 4;
                collectionSince = now;
                return false;
            }
            if (now - collectionSince < .25)
                return false;
            if (collectionPhase == 4)
            {
                ui.ShowPage(0);
                collectionPhase = 5;
                collectionSince = now;
                return false;
            }
            Assert(
                preview.SelectedId == null
                    && preview.PreviewTexture == null
                    && CreatureArt.ActiveCount == 0,
                "leaving Journey releases preview texture and art instance"
            );
            ui.ShowPage(5); // Restore Journey for its correctly labelled screenshot.
            return true;
        }

        bool capabilityChecked;

        void AssertOnceCapability(Station station)
        {
            if (capabilityChecked)
                return;
            Assert(station.Supported, "protocol 1.2 and exact catalog capability");
            capabilityChecked = true;
        }

        public bool VerifyReconnect()
        {
            try
            {
                var p = app.CurrentGame.Station.Profile;
                Assert(done && final != null, "all service actions completed before reconnect");
                foreach (
                    string key in new[]
                    {
                        "vault",
                        "cargo",
                        "credits",
                        "up",
                        "owned",
                        "fit",
                        "lo",
                        "tradeSeq",
                        "skills",
                    }
                )
                    Assert(
                        JToken.DeepEquals(p[key], final[key]),
                        "same-pilot reconnect preserves " + key
                    );
                Write(true);
                return true;
            }
            catch (Exception e)
            {
                Failed = true;
                Failure = e.Message;
                Write(false);
                return false;
            }
        }

        void Write(bool ok)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(
                Path.Combine(Dir, "native-station-smoke.json"),
                new JObject
                {
                    ["passed"] = ok && !Failed,
                    ["step"] = step,
                    ["failure"] = Failure,
                    ["checks"] = results,
                    ["pilot"] = app.CurrentGame?.PilotId,
                    ["fixture"] =
                        "offline seeded disposable local-server --station-fixture; no live data",
                    ["input"] =
                        "native semantic controller button path; not physical device acceptance",
                    ["profile"] = final,
                }.ToString()
            );
        }
    }
}
#endif
