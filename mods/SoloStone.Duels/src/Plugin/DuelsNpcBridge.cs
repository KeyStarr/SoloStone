using System;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine.Ai;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// 0.25: gives the Duels opponent its own brain inside SoloStone's normal NPC pipeline, through SoloStone's public NPC
    /// World seams (NpcWorldHooks.ProfileForDeck / PlanForId / DecoratePilot / MulliganFor). Armed only from the moment a
    /// Duels match is launched until its result is recorded; every other match goes to the hooks that were installed before
    /// (SoloStone's world), unchanged. Inside a Duels match:
    ///   profile = the virtual player's name, personality and the difficulty's skill tier budget,
    ///   plan    = derived from the Duels deck the opponent really plays (DuelsNpcFactory),
    ///   pilot   = SoloStone's GoldenPilot with that plan, wrapped by SkilledPilot (the tier's human mistakes) unless perfect.
    /// SoloStone's NpcTurnRunner keeps its own turn deadline and fallback (it never leaves a turn hanging); decisions are logged
    /// by SoloStone as LOCAL_AI lines. Any failure here returns the previous hook's answer, i.e. the pre-0.25 behaviour.
    /// </summary>
    internal static class DuelsNpcBridge
    {
        private static Func<string, NpcProfile> prevProfile;
        private static Func<string, DeckPlan> prevPlan;
        private static Func<NpcProfile, IGoldenPilot, IGoldenPilot> prevDecorate;
        private static Func<NpcProfile, DeckPlan, MulliganPolicy> prevMulligan;
        private static bool installed;
        private static MatchSetup armed;
        private static DuelsBrain brain;
        internal static bool Enabled = true;
        internal static string LastDescription = "";

        internal static void Arm(MatchSetup setup)
        {
            brain = null;
            armed = Enabled && setup != null && setup.Opponent != null ? setup : null;
            if (armed == null) return;
            try { Install(); }
            catch (Exception e) { armed = null; DuelsPlugin.Warn("ai: Duels opponent brain unavailable (SoloStone's default NPC plays): " + e.GetBaseException().Message); }
        }

        internal static void Disarm() { armed = null; brain = null; }

        /// <summary>(Re)installs the wrappers; SoloStone may reinstall its world hooks later, so this runs at every launch.</summary>
        private static void Install()
        {
            if (installed && NpcWorldHooks.ProfileForDeck == (Func<string, NpcProfile>)ProfileForDeck) return;
            prevProfile = NpcWorldHooks.ProfileForDeck; prevPlan = NpcWorldHooks.PlanForId;
            prevDecorate = NpcWorldHooks.DecoratePilot; prevMulligan = NpcWorldHooks.MulliganFor;
            NpcWorldHooks.ProfileForDeck = ProfileForDeck;
            NpcWorldHooks.PlanForId = PlanForId;
            NpcWorldHooks.DecoratePilot = DecoratePilot;
            NpcWorldHooks.MulliganFor = MulliganFor;
            installed = true;
        }

        private static NpcProfile ProfileForDeck(string deckId)
        {
            var setup = armed;
            if (setup != null)
            {
                try
                {
                    if (brain == null || brain.Profile.DeckId != deckId)
                    {
                        brain = DuelsNpcFactory.Create(setup.Opponent, deckId, (int)(setup.Seed & int.MaxValue), null, false);
                        LastDescription = brain.Describe();
                        DuelsPlugin.Log("ai: match " + setup.MatchNumber + " opponent brain " + LastDescription
                            + (DuelsNpcFactory.LastError != null ? " (" + DuelsNpcFactory.LastError + ")" : ""));
                        if (setup.Opponent.VirtualPlayerId != null)
                            DuelsPlugin.Log("ai: virtual opponent " + setup.Opponent.Name + " " + setup.Opponent.SimWins + "-" + setup.Opponent.SimLosses + " "
                                + (setup.Opponent.ArchetypeName ?? setup.Opponent.Class) + " [" + setup.Opponent.ArchetypeCategory + ", " + setup.Opponent.Style + "] playstyle "
                                + setup.Opponent.Playstyle + ", " + setup.Opponent.PowerExplain + "; " + setup.Opponent.MatchExplain);
                    }
                    return brain.Profile;
                }
                catch (Exception e) { DuelsPlugin.Warn("ai: opponent brain failed, SoloStone's default NPC plays: " + e.GetBaseException().Message); armed = null; brain = null; }
            }
            return prevProfile == null ? null : prevProfile(deckId);
        }

        private static DeckPlan PlanForId(string planId)
        {
            var b = brain;
            if (b != null && planId == b.Plan.Id) return b.Plan;
            return prevPlan == null ? null : prevPlan(planId);
        }

        private static IGoldenPilot DecoratePilot(NpcProfile profile, IGoldenPilot pilot)
        {
            var b = brain;
            if (b == null || profile == null || profile.Id != b.Profile.Id) return prevDecorate == null ? pilot : prevDecorate(profile, pilot);
            var inner = pilot as IFrameSlicedGoldenPilot;
            if (inner == null || b.Skill.IsPerfect) return pilot;
            try { return new GuardedSkilledPilot(profile.Id, new SkilledPilot(inner, null, b.Skill, b.MatchSeed), inner, line => DuelsPlugin.Warn("ai: " + line)); }
            catch (Exception e) { DuelsPlugin.Warn("ai: skill decorator unavailable, plain pilot: " + e.GetBaseException().Message); return pilot; }
        }

        private static MulliganPolicy MulliganFor(NpcProfile profile, DeckPlan plan)
        {
            var b = brain;
            if (b == null || profile == null || profile.Id != b.Profile.Id) return prevMulligan == null ? null : prevMulligan(profile, plan);
            return b.Skill.Chance(MistakeKind.GreedyMulligan) > 0 ? new SkilledMulligan(plan, b.Skill, b.MatchSeed) : null;
        }
    }
}
