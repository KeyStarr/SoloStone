using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SoloStoneMods.Duels.Content;

namespace SoloStoneMods.Duels.Engine
{
    using Card = SabberStoneCore.Model.Card;
    using Game = SabberStoneCore.Model.Game;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using HeroPower = SabberStoneCore.Model.Entities.HeroPower;
    using GameTag = SabberStoneCore.Enums.GameTag;

    /// <summary>
    /// 0.35: Reno Jackson's Imbue (Reno-only rule; every other hero keeps the engine's ImbueRules unchanged).
    ///  - The FIRST Imbue of a match opens a choice of exactly two real client Hero Powers: Blessing of the Wisp (EDR_851p, Mage,
    ///    Into the Emerald Dream) and Blessing of the Bronze (END_000p, Rogue, Across the Timeways). The pick replaces his Hero
    ///    Power at the current Imbue level and is stored on the controller (engine-private tags, cloned with the game: AI copies,
    ///    Rewind snapshots); it is never shown again in that match and never switches.
    ///  - Later Imbues upgrade only that Blessing (TAG_SCRIPT_DATA_NUM_1/2 = Imbue count, the engine's own scaling and text), once
    ///    per Imbue. Imbues while the choice is open only raise the count; the pick installs at the count reached.
    ///  - After his Hero Power was replaced (Sr. Tomb Diver's Uldum Treasure Cache, a hero card, a temporary power): the stored
    ///    branch is kept, and the next Imbue installs that branch's Blessing again at the current level (the engine's rule for every
    ///    class: an Imbue whose Blessing is not the current power installs it). The replacement never erases the branch.
    ///  - AI-controlled Reno (Duels opponent seat) never opens a choice: the archetype's preference (RenoImbue.Preference,
    ///    from the opponent setup), else the deck's class majority (Rogue cards &gt; Mage cards: Bronze, otherwise Wisp).
    ///  - New match = new controller: nothing carries over. Deck eligibility, buckets and rewards never read the branch.
    /// </summary>
    public static class RenoImbue
    {
        public const string Wisp = "EDR_851p", Bronze = "END_000p";
        public const int WispBranch = 1, BronzeBranch = 2;
        /// <summary>Engine-private controller tags (never sent to the client; cloned with the game).</summary>
        public const GameTag Seat = (GameTag)34300, Branch = (GameTag)34301, Pending = (GameTag)34302, Ai = (GameTag)34303, Preference = (GameTag)34304;

        public static string InstallError;
        private static bool installed;
        public static int ChoicesOpened, AiPicks, Upgrades, Reinstalls, GatlingRefreshes;

        public static bool Install(Harmony harmony)
        {
            if (installed) return true;
            try
            {
                var imbue = AccessTools.Method(typeof(ImbueRules), "Imbue");
                if (imbue == null) throw new MissingMethodException("ImbueRules.Imbue");
                harmony.Patch(imbue, prefix: new HarmonyMethod(typeof(RenoImbue), "BeforeImbue"));
                var finish = AccessTools.Method(typeof(Generic), "FinishSpellPlay");
                if (finish == null) throw new MissingMethodException("Generic.FinishSpellPlay");
                harmony.Patch(finish, postfix: new HarmonyMethod(typeof(RenoImbue), "AfterSpellPlay"));
                installed = true;
                return true;
            }
            catch (Exception e) { InstallError = e.GetBaseException().Message; return false; }
        }

        public static bool Installed { get { return installed; } }

        public static string BlessingOf(int branch) { return branch == WispBranch ? Wisp : branch == BronzeBranch ? Bronze : null; }

        /// <summary>Marks the Reno seats of a new match: AI flag (2 = human) and the AI's preferred branch (null: from the deck).</summary>
        public static void MarkSeats(Game game, string opponentPreference)
        {
            if (game == null) return;
            foreach (var c in new[] { game.Player1, game.Player2 })
            {
                if (c == null || c.Hero == null || c.Hero.Card.Id != RenoContent.Hero) continue;
                c[Seat] = 1;
                c[Ai] = c.PlayerId == 2 ? 1 : 2;
                if (c.PlayerId == 2) c[Preference] = ParseBranch(opponentPreference);
            }
        }

        public static int ParseBranch(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            s = s.Trim().ToLowerInvariant();
            return s == "wisp" || s == "mage" || s == "edr_851p" ? WispBranch : s == "bronze" || s == "rogue" || s == "end_000p" ? BronzeBranch : 0;
        }

        public static bool IsReno(Controller c)
        {
            if (c == null) return false;
            if (c[Seat] == 1) return true;
            if (c.Hero != null && c.Hero.Card != null && c.Hero.Card.Id == RenoContent.Hero) { c[Seat] = 1; return true; }
            return false;
        }

        /// <summary>AI seat: marked at match start; unmarked games (headless tools) treat player 2 as the AI.</summary>
        public static bool IsAi(Controller c) { return c[Ai] == 1 || (c[Ai] == 0 && c.PlayerId == 2); }

        /// <summary>The branch an AI Reno takes: its archetype's preference, else the deck's class majority.</summary>
        public static int AiBranch(Controller c)
        {
            int pref = c[Preference];
            if (pref == WispBranch || pref == BronzeBranch) return pref;
            int mage = 0, rogue = 0;
            foreach (var p in c.DeckZone.Cast<IPlayable>().Concat(c.HandZone).Concat(c.BoardZone).Concat(c.GraveyardZone))
            {
                if (p == null || p.Card == null) continue;
                if (p.Card.Class == CardClass.MAGE) mage++; else if (p.Card.Class == CardClass.ROGUE) rogue++;
            }
            return rogue > mage ? BronzeBranch : WispBranch;
        }

        // ---- the hook ----------------------------------------------------------------------------------------------------------

        private static bool BeforeImbue(Controller controller, IEntity source, int times)
        {
            try
            {
                if (times <= 0 || !IsReno(controller)) return true;   // every other hero: the engine's own rule
                Imbue(controller, source, times);
                return false;
            }
            catch (Exception e) { InstallError = "Reno Imbue: " + e.GetBaseException().Message; return false; }
        }

        public static void Imbue(Controller c, IEntity source, int times)
        {
            for (int i = 0; i < times; i++)
            {
                int count = checked(c[GameTag.IMBUE] + 1);
                int branch = c[Branch];
                if (branch == 0)
                {
                    c[GameTag.IMBUE] = count;
                    if (c[Pending] == 1) continue;                                     // the open choice installs at the reached level
                    if (IsAi(c) || !OpenChoice(c, source, count))
                    {
                        branch = AiBranch(c);
                        c[Branch] = branch;
                        if (IsAi(c)) AiPicks++;
                        InstallBlessing(c, source, branch, count);
                    }
                    continue;
                }
                string id = BlessingOf(branch);
                var power = c.Hero.HeroPower;
                if (power != null && power.Card.Id == id)
                {
                    Upgrades++;
                    DuelsFx.SubSpell(c.Game, power, SabberStoneCore.Presentation.ImbueHistory.Upgrade, new IEntity[] { power }, () =>
                    {
                        c[GameTag.IMBUE] = count;
                        power[GameTag.TAG_SCRIPT_DATA_NUM_1] = count;
                        if (power.Card.Tags.ContainsKey(GameTag.TAG_SCRIPT_DATA_NUM_2)) power[GameTag.TAG_SCRIPT_DATA_NUM_2] = count;
                    });
                }
                else
                {
                    // the current power is not his Blessing (Treasure Cache, a hero card's power ...): the stored branch comes back
                    c[GameTag.IMBUE] = count;
                    Reinstalls++;
                    InstallBlessing(c, source, branch, count);
                }
            }
        }

        private static bool OpenChoice(Controller c, IEntity source, int count)
        {
            var cards = new[] { SabberStoneCore.Model.Cards.FromId(Wisp), SabberStoneCore.Model.Cards.FromId(Bronze) };
            if (cards.Any(x => x == null)) return false;
            var task = new CustomTask((g, cc, ss, chosen, stack) => Picked(cc, ss, chosen));
            if (!Generic.CreateChoiceCards(c, source ?? c.Hero, null, ChoiceType.GENERAL, ChoiceAction.STACK, cards, task)) return false;
            var choice = c.Choice;
            while (choice != null && choice.NextChoice != null) choice = choice.NextChoice;
            if (choice != null && choice.Choices != null)
                foreach (var id in choice.Choices)
                {
                    IPlayable offer;
                    if (!c.Game.IdEntityDic.TryGetValue(id, out offer)) continue;
                    // each option shows the level it would start at
                    offer[GameTag.TAG_SCRIPT_DATA_NUM_1] = count;
                    if (offer.Card.Tags.ContainsKey(GameTag.TAG_SCRIPT_DATA_NUM_2)) offer[GameTag.TAG_SCRIPT_DATA_NUM_2] = count;
                }
            c[Pending] = 1;
            ChoicesOpened++;
            return true;
        }

        private static void Picked(Controller c, IEntity source, IPlayable chosen)
        {
            c[Pending] = 0;
            if (c[Branch] != 0) return;   // never switch
            int branch = chosen != null && chosen.Card.Id == Bronze ? BronzeBranch : WispBranch;
            c[Branch] = branch;
            InstallBlessing(c, source, branch, Math.Max(1, c[GameTag.IMBUE]));
        }

        private static System.Reflection.MethodInfo fromCard;

        /// <summary>The Blessing as a new Hero Power at this level, through the engine's ReplaceHeroPower (as ImbueRules does).</summary>
        public static HeroPower InstallBlessing(Controller c, IEntity source, int branch, int count)
        {
            var card = SabberStoneCore.Model.Cards.FromId(BlessingOf(branch));
            var tags = DuelsUpgradeHooks.NewEntityTags();
            tags[GameTag.CREATOR] = c.Hero.Id;
            tags[GameTag.TAG_SCRIPT_DATA_NUM_1] = count;
            if (card.Tags.ContainsKey(GameTag.TAG_SCRIPT_DATA_NUM_2)) tags[GameTag.TAG_SCRIPT_DATA_NUM_2] = count;
            if (fromCard == null) fromCard = typeof(SabberStoneCore.Model.Entities.Entity).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
                .Where(m => m.Name == "FromCard" && m.GetParameters().Length >= 3 && m.GetParameters()[2].ParameterType == typeof(IDictionary<GameTag, int>)).First();
            var ps = fromCard.GetParameters();
            var args = new object[ps.Length];
            args[0] = c; args[1] = card; args[2] = tags;
            for (int i = 3; i < ps.Length; i++) args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
            var replacement = (HeroPower)fromCard.Invoke(null, args);
            TaskRunner.Run(new ReplaceHeroPower(), c.Game, c, source ?? c.Hero, null, new TaskStack { Playables = new List<IPlayable> { replacement } });
            return replacement;
        }

        // ---- The Gatling Wand: the @ follows the spells cast ------------------------------------------------------------------

        private static void AfterSpellPlay(Controller c)
        {
            try { if (c != null && RenoContent.RefreshGatling(c) > 0) GatlingRefreshes++; } catch (Exception) { }
        }
    }
}
