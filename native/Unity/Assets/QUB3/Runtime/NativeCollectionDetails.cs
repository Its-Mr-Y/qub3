using System;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // Journey IMGUI adapter; StationUI owns navigation, responsive preview rectangle and input.
    // No profile mutation, local discovery, reward or duplicate creature mesh is made here.
    public static class NativeCollectionDetails
    {
        public delegate bool CollectionButton(string id, string caption, bool allowed, float width);

        public static CollectionEntryPresentation Snapshot(JObject catalog, JObject profile) =>
            new CollectionEntryPresentation(catalog, profile);

        public static void Header(CollectionEntryPresentation log, Action<string, bool> label)
        {
            label("Creature collection", true);
            label(log.Heading, false);
            label(CollectionEntryPresentation.Instructions, false);
            label(CollectionEntryPresentation.PeachskipHint, false);
            label("Only server-logged catches reveal their colors. Select a species to inspect its original voxel art.", false);
        }

        public static void Selected(CollectionEntryPresentation log, CreatureCollectionPreview preview,
            Action<string, bool> label)
        {
            if (preview.SelectedId == null) return;
            var entry = log.Find(preview.SelectedId);
            if (entry == null) { preview.Hide(); return; }
            preview.Show(entry.Id, entry.Discovered); // New server revision can reveal a catch.
            label(entry.Details, false);
        }

        public static void Groups(CollectionEntryPresentation log, CreatureCollectionPreview preview,
            Action<string, bool> label, CollectionButton click, Action onSelect)
        {
            foreach (var group in log.Sectors)
            {
                label(group.Heading, true);
                foreach (var entry in group.Entries)
                    if (click("collection:" + entry.Id, entry.Caption, true, 285))
                    {
                        preview.Show(entry.Id, entry.Discovered);
                        onSelect();
                    }
            }
        }
    }
}
