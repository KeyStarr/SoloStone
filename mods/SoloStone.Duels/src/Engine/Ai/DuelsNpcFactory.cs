using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Engine.Ai
{
    /// <summary>
    /// 0.25: the in-match brain of a virtual Duels opponent, built from SoloStone's own NPC brain (GoldenPilot: beam search,
    /// LethalSolver, reply model, FairBotState public-information view) instead of a second AI:
    ///  * the deck plan is DERIVED FROM THE DUELS DECK it really plays (AutoDeckPlan.Derive: card roles, mulligan keeps,
    ///    holds, removal thresholds, aggression curve and evaluator weights of the archetype's style). Before 0.25 the pilot
    ///    used the plan of the ladder deck the match slot came from, which did not match the Duels cards;
    ///  * skill = one of SoloStone's calibrated tiers (skills-v1.json: budget, softmax noise, human mistakes; lethal lines
    ///    shorter than a tier's MinLethalActions are always taken), chosen by the difficulty and the virtual player's rating;
    ///  * personality = a SoloStone personality archetype for the playstyle (timing, emotes, tie-break biases) with the reply
    ///    caution taken from the player's risk tolerance.
    /// Fairness is SoloStone's: the pilot only ever sees FairBotState (no hidden hand, no deck order, no future randomness).
    /// </summary>
    public static class DuelsNpcFactory
    {
        public const string PlanPrefix = "duels:";
        private static SkillCatalog skills;
        private static PersonalityCatalog personalities;
        public static string LastError;

        public static SkillCatalog Skills
        {
            get
            {
                if (skills != null) return skills;
                var world = NpcWorldRuntime.World;
                if (world != null && world.Catalogs != null && world.Catalogs.Skills != null) return skills = world.Catalogs.Skills;
                return skills = SkillCatalog.Parse(Resource(SkillCatalog.ResourceName));
            }
        }

        public static PersonalityCatalog Personalities
        {
            get
            {
                if (personalities != null) return personalities;
                var world = NpcWorldRuntime.World;
                if (world != null && world.Catalogs != null && world.Catalogs.Personalities != null) return personalities = world.Catalogs.Personalities;
                return personalities = PersonalityCatalog.Parse(Resource(PersonalityCatalog.ResourceName));
            }
        }

        private static string Resource(string name)
        {
            // SoloStone's world boot installs its JSON parser; without a world (headless tests, or a failed world boot) install
            // the same internal parser SoloStone uses (EmbeddedJson.Parse), never replacing one that is already set.
            if (NpcWorldJson.Parser == null)
            {
                var m = typeof(SkillCatalog).Assembly.GetType("EmbeddedJson", true).GetMethod("Parse",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(string) }, null);
                NpcWorldJson.Parser = (Func<string, object>)Delegate.CreateDelegate(typeof(Func<string, object>), m);
            }
            using (var s = typeof(SkillCatalog).Assembly.GetManifestResourceStream(name))
            {
                if (s == null) throw new InvalidDataException("SoloStone resource missing: " + name);
                using (var r = new StreamReader(s)) return r.ReadToEnd();
            }
        }

        /// <summary>SoloStone personality archetype per playstyle (personalities-v1.json ids).</summary>
        public static string PersonalityFor(string playstyle)
        {
            switch (playstyle)
            {
                case "AGGRESSIVE": return "showboat";
                case "TEMPO": return "speedster";
                case "CONTROL": return "grinder";
                case "COMBO": return "professor";
                case "VALUE": return "veteran";
                case "RISK_TAKER": return "gambler";
                case "CONSERVATIVE": return "silent";
                case "EXPERIMENTAL": return "chaotic";
                default: return "pro";
            }
        }

        public static DeckArchetype ArchetypeFor(string style)
        {
            switch (style)
            {
                case "AGGRO": return DeckArchetype.Aggro;
                case "TEMPO": return DeckArchetype.Tempo;
                case "CONTROL": return DeckArchetype.Control;
                case "COMBO": return DeckArchetype.Combo;
                default: return DeckArchetype.Midrange;
            }
        }

        public static DeckStyle DeckStyleFor(string style)
        {
            switch (style)
            {
                case "AGGRO": case "TEMPO": return DeckStyle.Tempo;
                case "CONTROL": return DeckStyle.Control;
                case "COMBO": return DeckStyle.Combo;
                default: return DeckStyle.Value;
            }
        }

        /// <summary>The Duels deck as a SoloStone deck entry (only cards the engine knows; Duels treasures are registered cards).</summary>
        public static NpcDeckEntry DeckEntry(string deckId, OpponentSetup o)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var id in o.Deck)
            {
                bool known;
                try { known = Cards.FromId(id) != null; } catch (Exception) { known = false; }
                if (!known) continue;
                int n; counts.TryGetValue(id, out n); counts[id] = n + 1;
            }
            var tags = new NpcDeckTags(ArchetypeFor(o.Style), 3, 3, 0, 3, LadderBand.Bronze, LadderBand.Legend);
            return new NpcDeckEntry(deckId, 1, o.ArchetypeName ?? (o.Class + " Duels deck"), o.Class, o.HeroCardId, "duels", "admitted", null, tags, null,
                counts.Select(kv => new NpcDeckCard(kv.Key, kv.Value)).ToList(), new NpcDeckSideboard[0]);
        }

        /// <summary>The derived plan; cards the classifier cannot read are left out of the plan (they are still played).</summary>
        public static DeckPlan Plan(NpcDeckEntry entry)
        {
            try { return AutoDeckPlan.Derive(entry); }
            catch (Exception first)
            {
                var safe = entry.Cards.Where(c => { try { CardRoleClassifier.Classify(c.Id); return true; } catch (Exception) { return false; } }).ToList();
                LastError = "plan: some cards unreadable (" + first.GetBaseException().Message + "); " + safe.Count + "/" + entry.Cards.Count + " kept";
                return AutoDeckPlan.Derive(new NpcDeckEntry(entry.Id, entry.Version, entry.Name, entry.Class, entry.Hero, entry.Origin, entry.Admission,
                    entry.PlanId, entry.Tags, entry.Source, safe, entry.Sideboards));
            }
        }

        /// <summary>0.35: the derived plan plus "always keep" rules for the profile's mulligan cards that the deck holds and the plan does
        /// not keep yet. Everything else of the plan stays as derived.</summary>
        public static DeckPlan WithMulligan(DeckPlan plan, IList<string> keeps)
        {
            if (plan == null || keeps == null || keeps.Count == 0) return plan;
            var have = new HashSet<string>(plan.MulliganRules.Select(r => r.CardId), StringComparer.Ordinal);
            var extra = keeps.Where(id => !string.IsNullOrEmpty(id) && have.Add(id)).Select(id => new MulliganRule(id)).ToList();
            if (extra.Count == 0) return plan;
            try
            {
                return new DeckPlan(plan.Id, plan.DeckId, plan.MatchupClasses, plan.MulliganRules.Concat(extra), plan.CardRoles, plan.Holds,
                    plan.RemovalThresholds, plan.AggressionCurve, plan.Hints, plan.DiscoverPreferences, plan.RewindPreferences, plan.Weights);
            }
            catch (Exception e) { LastError = "mulligan: " + e.GetBaseException().Message; return plan; }
        }

        public static SkillProfile SkillFor(OpponentSetup o)
        {
            var cat = Skills;
            var s = o.AiSkillTier == null ? null : cat.Find(o.AiSkillTier);
            return s ?? cat.Find("regular") ?? cat.Tiers[cat.Tiers.Count / 2];
        }

        public static NpcProfile Profile(OpponentSetup o, string deckId, string planId, SkillProfile skill, Budget budgetOverride)
        {
            var arch = Personalities.Find(PersonalityFor(o.Playstyle)) ?? Personalities.Find("pro") ?? Personalities.Archetypes[0];
            double beta = Math.Max(0, Math.Min(1, ((1 - o.RiskTolerance) * 0.8 + 0.1) * skill.ReplyBlendScale));
            var personality = new Personality(arch.PreTurnMinSeconds, arch.PreTurnMaxSeconds, arch.ActionMinSeconds, arch.ActionMaxSeconds, arch.Emotes,
                beta, arch.ConcessionWillingness, arch.ConcedeFromTurn);
            var budget = budgetOverride ?? NpcEncounterProfiles.StyledBudget(skill, arch);
            return new NpcProfile("duels." + (o.VirtualPlayerId ?? "legacy"), 1, string.IsNullOrEmpty(o.Name) ? "Duelist" : o.Name, deckId, null, 0,
                personality, budget, planId, null, new AiFixes().ForSoftmax(skill.Temperature));
        }

        /// <summary>Everything one opponent seat needs. budgetOverride: tests/stress runs only (null = the tier's own budget).</summary>
        public static DuelsBrain Create(OpponentSetup o, string deckId, int matchSeed, Budget budgetOverride, bool withMistakes)
        {
            var entry = DeckEntry(deckId, o);
            var plan = WithMulligan(Plan(entry), o.Mulligan);   // 0.35: a hero-bound profile's keep cards join the derived mulligan rules
            var skill = SkillFor(o);
            var profile = Profile(o, deckId, plan.Id, skill, budgetOverride);
            var golden = new GoldenPilot(profile, plan);
            IGoldenPilot pilot = golden;
            if (withMistakes && !skill.IsPerfect)
            {
                try { pilot = new GuardedSkilledPilot(profile.Id, new SkilledPilot(golden, null, skill, matchSeed), golden, null); }
                catch (Exception e) { LastError = "skill decorator: " + e.GetBaseException().Message; pilot = golden; }
            }
            return new DuelsBrain { Setup = o, Entry = entry, Plan = plan, Skill = skill, Profile = profile, Pilot = pilot, MatchSeed = matchSeed,
                Style = DeckStyleFor(o.Style) };
        }
    }

    /// <summary>One seat's brain (profile, plan, skill, pilot).</summary>
    public sealed class DuelsBrain
    {
        public OpponentSetup Setup;
        public NpcDeckEntry Entry;
        public DeckPlan Plan;
        public SkillProfile Skill;
        public NpcProfile Profile;
        public IGoldenPilot Pilot;   // GoldenPilot (or SkilledPilot around it); tests may inject any pilot
        public int MatchSeed;
        public DeckStyle Style;

        public string Describe()
        {
            return Profile.DisplayName + " plan " + Plan.Id + " (" + Entry.Tags.Archetype + ", " + Plan.CardRoles.Count + " card roles, " + Plan.MulliganRules.Count
                + " mulligan rules, " + Plan.Holds.Count + " holds) skill " + Skill.Id + " (tier " + Skill.Tier + ", temp " + Skill.Temperature + ", "
                + Skill.Mistakes.Count + " mistake kinds) budget nodes " + Profile.Budget.TurnNodes + " personality beta " + Profile.Personality.ReplyBlendBeta.ToString("0.00");
        }
    }
}
