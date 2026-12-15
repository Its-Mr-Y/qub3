using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // A host constructs these only AFTER NativeFishingState.State/Catch succeeds
    // inside Game.Pump for an accepted private fs/fcatch in the current life.
    // No event here reads raw wire, predicts a bite, invents physics or grants loot.
    public enum FishingAudioPhase { Ended, Wait, Bite, Reel, Retrieve }

    public readonly struct FishingAudioScope : IEquatable<FishingAudioScope>
    {
        public readonly int Generation, MatchMid, Spawn;
        public readonly long WorldEpoch;
        public FishingAudioScope(int generation, long epoch, int mid, int spawn)
        {
            Generation = generation; WorldEpoch = epoch; MatchMid = mid; Spawn = spawn;
        }
        public bool Valid => Generation > 0 && WorldEpoch >= 0 && MatchMid >= 0 && Spawn >= 0;
        public bool Equals(FishingAudioScope other) => Generation == other.Generation
            && WorldEpoch == other.WorldEpoch && MatchMid == other.MatchMid && Spawn == other.Spawn;
        public override bool Equals(object obj) => obj is FishingAudioScope other && Equals(other);
        public override int GetHashCode() => (Generation * 397) ^ WorldEpoch.GetHashCode()
            ^ (MatchMid * 31) ^ Spawn;
    }

    public readonly struct FishingAudioStateFact
    {
        public readonly FishingAudioScope Issued;
        public readonly bool BeforeKnown, AfterKnown;
        public readonly FishingAudioPhase? Before, After;
        public readonly string Reason;
        public FishingAudioStateFact(FishingAudioScope issued, bool beforeKnown,
            FishingAudioPhase? before, bool afterKnown, FishingAudioPhase? after, string reason)
        {
            Issued = issued; BeforeKnown = beforeKnown; Before = before;
            AfterKnown = afterKnown; After = after; Reason = reason;
        }
    }

    public readonly struct FishingAudioCatchFact
    {
        public readonly FishingAudioScope Issued;
        public readonly string SpeciesId, Rarity;
        public readonly int PerSpeciesCount;
        public readonly bool Junk;
        public FishingAudioCatchFact(FishingAudioScope issued, string speciesId,
            int perSpeciesCount, string rarity, bool junk)
        {
            Issued = issued; SpeciesId = speciesId; PerSpeciesCount = perSpeciesCount;
            Rarity = rarity; Junk = junk;
        }
    }

    public sealed class SourceFishingAudioEdges
    {
        readonly Dictionary<string, int> catchCounts = new Dictionary<string, int>();
        FishingAudioScope scope;
        bool hasScope;

        public void Retire()
        {
            hasScope = false;
            catchCounts.Clear();
        }

        public void SetCurrent(FishingAudioScope current)
        {
            if (!current.Valid) { Retire(); return; }
            if (hasScope && scope.Equals(current)) return;
            Retire(); scope = current; hasScope = true;
        }

        static bool ValidPhase(FishingAudioPhase? phase) => !phase.HasValue
            || Enum.IsDefined(typeof(FishingAudioPhase), phase.Value);

        public bool TryPhase(FishingAudioStateFact fact, FishingAudioScope current, out FishingAudioCue cue)
        {
            cue = default;
            SetCurrent(current);
            if (!hasScope || !scope.Equals(fact.Issued)
                || !fact.BeforeKnown || !fact.AfterKnown
                || !ValidPhase(fact.Before) || !ValidPhase(fact.After)) return false;
            // Null when Known=true is the accepted ended state, NOT a guessed bite.
            FishingAudioPhase before = fact.Before ?? FishingAudioPhase.Ended;
            FishingAudioPhase after = fact.After ?? FishingAudioPhase.Ended;
            if (after == FishingAudioPhase.Ended)
            {
                // Original fishMsg executes the ended branch on every received fs,
                // even a repeated ended/snap. Voice debounce, not invented phase suppression,
                // bounds repeated packets (see original-browser proof and host receipt).
                switch (fact.Reason)
                {
                    case "snag": case "snap": case "hit": case "far":
                    case "late": case "gun": cue = FishingAudioCue.Snap; return true;
                    default: return false; // reel/unknown are silent
                }
            }
            if (after == before) return false; // idempotent packet or gauge refresh
            if (after == FishingAudioPhase.Bite) { cue = FishingAudioCue.Bite; return true; }
            if (after == FishingAudioPhase.Reel) { cue = FishingAudioCue.Locked; return true; }
            if (after == FishingAudioPhase.Wait && before == FishingAudioPhase.Ended
                && fact.Reason != "miss") { cue = FishingAudioCue.Cast; return true; }
            return false;
        }

        public bool TryCatch(FishingAudioCatchFact fact, FishingAudioScope current, out FishingAudioCue cue)
        {
            cue = default;
            SetCurrent(current);
            if (!hasScope || !scope.Equals(fact.Issued)
                || string.IsNullOrEmpty(fact.SpeciesId) || fact.PerSpeciesCount <= 0
                || (fact.Rarity != "junk" && fact.Rarity != "common"
                    && fact.Rarity != "uncommon" && fact.Rarity != "rare"
                    && fact.Rarity != "legendary")) return false;
            // Node increments flog[id] per accepted catch. Replayed or older receipts
            // cannot speak, even if a host accidentally delivers the same fact twice.
            if (catchCounts.TryGetValue(fact.SpeciesId, out int last)
                && fact.PerSpeciesCount <= last) return false;
            catchCounts[fact.SpeciesId] = fact.PerSpeciesCount;
            cue = fact.Junk ? FishingAudioCue.Ui
                : fact.Rarity == "rare" || fact.Rarity == "legendary"
                    ? FishingAudioCue.Cap : FishingAudioCue.Kill;
            return true;
        }
    }
}
