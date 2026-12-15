using System;
using System.Collections.Generic;

namespace Qub3.UnityClient
{
    // Actual native selective-bloom source index. The Unity renderer/color types
    // enter through this generic, so the installed registration/lifetime path can
    // also run under offline tests without inventing a GPU or a scene.
    public sealed class SelectiveBloomRegistry<TRenderer, TTint> where TRenderer : class
    {
        public readonly struct Source
        {
            public readonly TRenderer Renderer;
            public readonly TTint Tint;
            public readonly int Submesh;
            public Source(TRenderer renderer, TTint tint, int submesh)
            {
                Renderer = renderer;
                Tint = tint;
                Submesh = submesh;
            }
        }

        readonly Dictionary<(TRenderer, int), Source> sources =
            new Dictionary<(TRenderer, int), Source>();
        readonly List<(TRenderer, int)> retire = new List<(TRenderer, int)>();
        readonly HashSet<TTint> activeTints = new HashSet<TTint>();
        public int Count => sources.Count;
        public IEnumerable<Source> Entries => sources.Values;

        public bool Register(TRenderer renderer, TTint tint, int submesh)
        {
            if (renderer == null || submesh < 0) return false;
            sources[(renderer, submesh)] = new Source(renderer, tint, submesh);
            return true;
        }

        public void Unregister(TRenderer renderer)
        {
            if (renderer == null) return;
            retire.Clear();
            foreach (var item in sources)
                if (EqualityComparer<TRenderer>.Default.Equals(item.Key.Item1, renderer))
                    retire.Add(item.Key);
            foreach (var key in retire) sources.Remove(key);
            retire.Clear();
        }

        public void Prune(Func<TRenderer, bool> stillVisible)
        {
            if (stillVisible == null) throw new ArgumentNullException(nameof(stillVisible));
            retire.Clear();
            foreach (var item in sources)
                if (!stillVisible(item.Value.Renderer)) retire.Add(item.Key);
            foreach (var key in retire) sources.Remove(key);
            retire.Clear();
        }

        // Returns a reused set. Consume it synchronously before changing entries.
        public HashSet<TTint> ActiveTints()
        {
            activeTints.Clear();
            foreach (var source in sources.Values) activeTints.Add(source.Tint);
            return activeTints;
        }

        public void Clear()
        {
            sources.Clear();
            retire.Clear();
            activeTints.Clear();
        }
    }
}
