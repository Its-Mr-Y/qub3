using System;
using Qub3.UnityClient;

sealed class FakeRenderer { public bool Enabled = true, Exists = true, GlowMaterial = true; }

static class Test
{
    static int checks;
    static void Equal<T>(T actual, T expected, string reason)
    {
        checks++;
        if (!Equals(actual, expected)) throw new Exception($"{reason}: {actual} != {expected}");
    }
    static void Main()
    {
        for (int flags = 0; flags < 8; flags++)
            Equal(SelectiveBloomPolicy.Active((flags & 1) != 0, (flags & 2) != 0,
                (flags & 4) != 0), flags == 7, "enhanced/feature/support gate");
        Check(1920, 1080, 960, 540);
        Check(3840, 2160, 960, 540);
        Check(1000, 2000, 300, 600);
        Check(1, 1, 1, 1);
        Check(0, 1080, 0, 0);
        // Video quality and dynamic resolution change the input drawing-buffer size;
        // no sticky low-resolution mask may survive a restore to the original size.
        Check(700, 400, 350, 200);
        Check(1920, 1080, 960, 540);
        Equal(SelectiveBloomPolicy.Active(true, false, true), false, "feature off at high quality");
        Equal(SelectiveBloomPolicy.Active(true, true, true), true, "feature restored at low quality");
        Equal(SelectiveBloomPolicy.Active(false, true, true), false, "enhanced off keeps feature intent");
        Equal(SelectiveBloomPolicy.Active(true, true, true), true, "enhanced restored");
        // Opaque depth is requested before rendering, not inside OnRenderImage.
        // Another component's depth bit is never cleared when the effect toggles.
        for (int flags = 0; flags < 8; flags++)
        {
            bool enhanced = (flags & 1) != 0, feature = (flags & 2) != 0,
                depthSupported = (flags & 4) != 0;
            Equal(SelectiveBloomPolicy.NeedsSceneDepth(enhanced, feature, depthSupported, 0),
                false, "empty mask requests no depth");
            Equal(SelectiveBloomPolicy.NeedsSceneDepth(enhanced, feature, depthSupported, 1),
                flags == 7, "source needs prepass only with all gates");
        }
        Equal(SelectiveBloomPolicy.NeedsSceneDepth(true, true, true, 257), true, "all admitted sources need depth");
        Equal(SelectiveBloomPolicy.NeedsSceneDepth(true, true, true, 0), false, "sector clear");
        Equal(SelectiveBloomPolicy.NeedsSceneDepth(false, true, true, 1), false, "disabled after toggle");
        Equal(SelectiveBloomPolicy.NeedsSceneDepth(true, true, true, 1), true, "reenabled with source");
        RegistryLifecycle();
        RegistryCloakLifecycle();
        Equal(SelectiveBloomPolicy.Strength, .32f, "composite strength");
        // Two separable passes with the exact five original taps; no bright threshold.
        Equal(SelectiveBloomPolicy.Center + 2 * SelectiveBloomPolicy.Near + 2 * SelectiveBloomPolicy.Far,
            .227027f + 2 * .316216f + 2 * .070270f, "kernel weights");
        Equal(SelectiveBloomPolicy.NearOffset, 1.384615f, "near offset");
        Equal(SelectiveBloomPolicy.FarOffset, 3.230769f, "far offset");
        Console.WriteLine($"PASS installed selective bloom policy: {checks} assertions");
    }
    static void RegistryLifecycle()
    {
        // Execute the SAME installed generic registry used by the Unity candidate.
        // Each original eligible renderer can retain its own exact tint past 128.
        var index = new SelectiveBloomRegistry<FakeRenderer, string>();
        var renderers = new FakeRenderer[257];
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i] = new FakeRenderer();
            Equal(index.Register(renderers[i], "original-tint-" + i, 0), true, "admit distinct source");
        }
        Equal(index.Count, 257, "129+ sources are not silently capped");
        Equal(index.ActiveTints().Count, 257, "129+ unique tints retained");
        int observed = 0;
        foreach (var item in index.Entries)
        {
            Equal(item.Tint, "original-tint-" + System.Array.IndexOf(renderers, item.Renderer),
                "shader mask must receive source's own tint");
            observed++;
        }
        Equal(observed, 257, "every registered source offered to mask");
        Equal(index.Register(renderers[128], "new-original-tint", 0), true, "idempotent replace");
        Equal(index.Count, 257, "repeated root scan must not add duplicates");
        Equal(index.ActiveTints().Contains("original-tint-128"), false, "retired tint can be pruned");
        Equal(index.ActiveTints().Contains("new-original-tint"), true, "replacement tint stays live");
        Equal(index.Register(renderers[128], "second-submesh-tint", 1), true, "separate valid submesh");
        Equal(index.Count, 258, "submesh index not silently lost");
        Equal(index.Register(renderers[128], "invalid", -1), false, "invalid submesh refused");
        Equal(index.Count, 258, "invalid submesh changes no source");
        for (int i = 0; i < 65; i++) renderers[i].Enabled = false;
        for (int i = 65; i < 129; i++) renderers[i].Exists = false;
        index.Prune(renderer => renderer.Exists && renderer.Enabled);
        Equal(index.Count, 128, "disabled or destroyed renderer retired");
        Equal(index.ActiveTints().Contains("new-original-tint"), false, "pruned tint no longer retained");
        index.Unregister(renderers[129]);
        Equal(index.Count, 127, "explicit renderer retirement");
        index.Clear();
        Equal(index.Count, 0, "sector teardown removes all entries");
        Equal(index.ActiveTints().Count, 0, "sector teardown clears tint cache eligibility");
        renderers[128].Exists = true;
        Equal(index.Register(renderers[128], "restored-tint", 0), true, "later original renderer reregister");
        Equal(index.ActiveTints().Contains("restored-tint"), true, "reacquired exact tint");
        index.Clear();
    }

    static void RegistryCloakLifecycle()
    {
        var index = new SelectiveBloomRegistry<FakeRenderer, string>();
        var glow = new FakeRenderer();
        if (glow.GlowMaterial) Equal(index.Register(glow, "original-glow-tint", 0), true, "original kind1 admitted");
        Equal(index.Count, 1, "initial material registered");
        glow.GlowMaterial = false; // ShipSurfaceView swaps sharedMaterial, not Renderer.enabled.
        Equal(glow.Enabled && glow.Exists, true, "cloak keeps renderer alive and enabled");
        if (glow.GlowMaterial) index.Register(glow, "cloak-is-not-glow", 0);
        index.Prune(r => r.Enabled && r.Exists && r.GlowMaterial);
        Equal(index.Count, 0, "cloaked source removed despite enabled renderer");
        Equal(index.ActiveTints().Contains("original-glow-tint"), false, "old tint not retained while cloaked");
        glow.GlowMaterial = true; // original glow restored and WorldView rescans the root.
        if (glow.GlowMaterial) Equal(index.Register(glow, "restored-glow-tint", 0), true, "restored material readmitted");
        Equal(index.Count, 1, "restored source redrawn");
        Equal(index.ActiveTints().Contains("restored-glow-tint"), true, "restored exact tint");
        glow.Enabled = false;
        index.Prune(r => r.Enabled && r.Exists && r.GlowMaterial);
        Equal(index.Count, 0, "disabled after restore retired");
        glow.Enabled = true;
        glow.Exists = false;
        index.Prune(r => r.Enabled && r.Exists && r.GlowMaterial);
        Equal(index.Count, 0, "destroyed after cloak retired");
    }

    static void Check(int w, int h, int wantW, int wantH)
    {
        SelectiveBloomPolicy.MaskSize(w, h, out int mw, out int mh);
        Equal(mw, wantW, "mask width"); Equal(mh, wantH, "mask height");
    }
}
