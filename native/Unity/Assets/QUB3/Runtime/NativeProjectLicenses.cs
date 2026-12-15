using System;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // StationUI retains focus/navigation and the sole guarded request seam (Game.Service).
    // No delayed callbacks or local economy/progress changes live in this adapter.
    public static class NativeProjectLicenses
    {
        public delegate bool ProjectButton(string id, string caption, bool enabled);

        public static ProjectLicensePresentation Snapshot(JObject catalog, JObject profile) =>
            new ProjectLicensePresentation(catalog, profile);

        public static void Draw(ProjectLicensePresentation view, Action<string, bool> label,
            ProjectButton click, Action<JObject> request)
        {
            if (view == null || label == null || click == null || request == null)
                throw new ArgumentNullException("Project Journey callbacks");
            label("Projects", true);
            if (!view.Available) { label("Project status unavailable until a complete server profile arrives", false); return; }
            if (view.Done) { label(view.DoneMessage, false); return; }
            foreach (var card in view.Cards)
            {
                label(card.Name, true);
                label(card.Where + " · " + card.Risk, false);
                label(card.Text, false);
                foreach (var counter in card.Counters) label(counter.Caption, false);
                if (click("project" + card.Key, card.Caption, true)
                    && view.TryProjectIntent(card.Key, out var intent)) request(intent);
            }
            if (!view.HasCompleted) return;
            label("Choose your one permanent ship license:", false);
            foreach (var choice in view.Choices)
                if (click("license" + choice.Hull, choice.Caption, choice.Enabled)
                    && view.TryLicenseIntent(choice.Hull, out var intent)) request(intent);
            if (view.RewardsUnavailable)
                label("Rewards temporarily unavailable. Your progress is saved.", false);
        }
    }
}
