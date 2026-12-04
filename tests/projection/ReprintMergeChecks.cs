#if ENGINE_SOURCE
using System.Xml.Linq;

// #184 / #272 collection checks: Classic/Core reprint merging and the persisted remove-card tip flag.
internal static class ReprintMergeChecks
{
    internal static void Run()
    {
        void Check(bool value, string label) { if (!value) throw new Exception("ReprintMerge: " + label); }

        // The reported pair: Classic Frostbolt reprints as the Core unlock CORE_CS2_024 (#184's exact cards).
        Check(LocalProfile.ClassicReprints.TryGetValue("CS2_024", out string frostboltCore) && frostboltCore == "CORE_CS2_024",
            "Classic Frostbolt maps to its Core reprint");

        // A save that owns the Classic playset always owns the Core reprint at full playset (#87 grant): one entry.
        Check(NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, (id, premium) => id == "CORE_CS2_024" ? 2 : 0),
            "fully owned Core reprint folds the Classic printing away");
        // Below the playset the Classic tile stays: it still completes the copy-group playset for deck building,
        // exactly as retail's FilterOutCardWithCoreOrWondersCounterparts keeps it.
        Check(!NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, (id, premium) => id == "CORE_CS2_024" ? 1 : 0),
            "partial Core reprint keeps the Classic tile");
        Check(!NativeUIProjection.MergesIntoCoreReprint("CS2_024", 0, (id, premium) => 0),
            "unowned Core reprint keeps the Classic tile");
        // Versions merge per version, as the native counterpart filter compares the same premium type.
        Check(!NativeUIProjection.MergesIntoCoreReprint("CS2_024", 1, (id, premium) => id == "CORE_CS2_024" && premium == 1 ? 1 : 0)
            && NativeUIProjection.MergesIntoCoreReprint("CS2_024", 1, (id, premium) => id == "CORE_CS2_024" && premium == 1 ? 2 : 0),
            "golden printings fold only at their own playset");
        // A legendary pair folds at one copy.
        string legendaryClassic = LocalProfile.ClassicReprints.First(pair =>
            LocalCrafting.Playset(pair.Value) == 1 && LocalCrafting.Playset(pair.Key) == 1).Key;
        Check(NativeUIProjection.MergesIntoCoreReprint(legendaryClassic, 0,
            (id, premium) => id == LocalProfile.ClassicReprints[legendaryClassic] ? 1 : 0),
            "legendary reprint folds at its single-copy playset");
        // Cards without a Core reprint, the reprint itself, and unknown ids never merge.
        Check(!NativeUIProjection.MergesIntoCoreReprint("CORE_CS2_024", 0, (id, premium) => int.MaxValue)
            && !NativeUIProjection.MergesIntoCoreReprint("EX1_277", 0, (id, premium) => int.MaxValue)
            && !NativeUIProjection.MergesIntoCoreReprint(null, 0, (id, premium) => int.MaxValue)
            && !NativeUIProjection.MergesIntoCoreReprint("CORE_DRG_107", 0, (id, premium) => int.MaxValue),
            "Core printings, reprint-less cards and unknown ids never merge");

        // #184's second half: the collection explains an earn-only Core card instead of a disenchant button.
        Check(LocalCrafting.GetIneligibility("CORE_CS2_024") == CraftIneligibility.CoreCard
            && !LocalCrafting.TryGetPrice("CORE_CS2_024", out _, out _),
            "Core Frostbolt is earn-only: no craft or disenchant price, so the card view shows the soulbound notice");
        Check(LocalCrafting.GetIneligibility("CS2_024") == CraftIneligibility.FreeCard
            && !LocalCrafting.TryGetPrice("CS2_024", out _, out _),
            "Classic Frostbolt is a free starter card with no craft or disenchant price either");

        // #272: the flag persists per save, commits once, survives reload, and stays absent on fresh and older saves.
        string root = Path.Combine(Path.GetTempPath(), "reprint-merge-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "remove-card-tip.xml");
            using (var profile = new LocalProfile(path))
            {
                profile.SelectCardBack(0);
                Check(!profile.SeenRemoveCardTip
                    && NativeUIProjection.TryGetOnboardingOption(true, profile.SeenRemoveCardTip, "HAS_REMOVED_CARD_FROM_DECK", out bool freshRead)
                    && !freshRead,
                    "fresh save has not seen the remove-card tip");
                Check(!File.ReadAllText(path).Contains("SeenRemoveCardTip"),
                    "new save writes no remove-card tip element");
                byte[] before = File.ReadAllBytes(path);
                profile.CommitFailure = phase => { if (phase == "replace") throw new IOException("remove-card tip fault"); };
                bool failed = false;
                try { profile.MarkRemoveCardTipSeen(); }
                catch (IOException) { failed = true; }
                finally { profile.CommitFailure = null; }
                Check(failed && !profile.SeenRemoveCardTip && File.ReadAllBytes(path).SequenceEqual(before),
                    "failed remove-card tip commit changes neither memory nor file");
                int commits = 0;
                profile.CommitFailure = phase => { if (phase == "replace") commits++; };
                try
                {
                    Check(profile.MarkRemoveCardTipSeen() && !profile.MarkRemoveCardTipSeen() && commits == 1,
                        "remove-card tip mark commits once");
                }
                finally { profile.CommitFailure = null; }
                var after = XDocument.Load(path);
                after.Root!.Element("SeenRemoveCardTip")!.Remove();
                var prior = XDocument.Parse(System.Text.Encoding.UTF8.GetString(before).TrimStart('﻿'));
                Check(XNode.DeepEquals(prior, after), "remove-card tip commit preserves other profile data");
            }
            using (var reopened = new LocalProfile(path))
                Check(reopened.SeenRemoveCardTip && !reopened.MarkRemoveCardTipSeen()
                    && NativeUIProjection.TryGetOnboardingOption(true, reopened.SeenRemoveCardTip, "HAS_REMOVED_CARD_FROM_DECK", out bool seenAgain)
                    && seenAgain,
                    "remove-card tip survives restart and never re-teaches");
            var legacy = XDocument.Load(path);
            legacy.Root!.Element("SeenRemoveCardTip")!.Remove();
            legacy.Save(path);
            byte[] legacyBytes = File.ReadAllBytes(path);
            using (var older = new LocalProfile(path))
                Check(!older.SeenRemoveCardTip && File.ReadAllBytes(path).SequenceEqual(legacyBytes)
                    && older.MarkRemoveCardTipSeen(),
                    "older save without the element reads unseen, keeps its bytes, and can mark it");
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine("PASS reprint merge and remove-card tip persistence");
    }
}
#endif
