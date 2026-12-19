using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.12: the three bugs of the user's 2026-11-14 client session: Nature's Gifts clicks refused by SoloStone's option
/// matcher, Connections handing out Wild minions, and Connections still firing after its Hero Power was replaced.</summary>
public static partial class DuelsTests
{
    static void RunV012BugTests()
    {
        Run("fix 0.12: Nature's Gifts clicks resolve through SoloStone's real option matcher (each choice once, closes, nothing pending)", ChooseOneThroughMatcher, null);
        Run("fix 0.12: the matcher still refuses illegal choices and leaves Choose One cards and normal powers to SoloStone", ChooseOneMatcherRejects, null);
        Run("fix 0.12: random card effects use the Duels Standard generation pool (no Wild, implemented, deny list, empty pool)", GenerationPool, null);
        Run("fix 0.12: Connections gives only Standard 1-Cost minions, once per turn, hand limit, both seats", ConnectionsStandardOnly, null);
        Run("fix 0.12: passive Hero Powers stop when replaced (active, passive, several times, back again, AI, toolkit-style, new hero)", PassivePowerLifecycle, null);
        Run("fix 0.12: passive Hero Powers never leak between matches", PassiveNoLeak, null);
    }

    // ---- SoloStone's option matcher ------------------------------------------------------------------------------------

    static object matcher;
    static MethodInfo resolveTask;

    /// <summary>The real NativeMatch.ResolveTask of SoloStone.Plugin.dll (with the Duels prefix, as in the client), on an
    /// instance whose Game is this game. The client sends (option index, target, sub, position); this is the method that
    /// turns them into an engine task.</summary>
    static PlayerTask Resolve(Game g, PowerAllOptions options, int index, int target, int sub, int position)
    {
        var type = System.Type.GetType("NativeMatch, SoloStone.Plugin", true);
        if (resolveTask == null) resolveTask = type.GetMethod("ResolveTask", BindingFlags.Instance | BindingFlags.NonPublic);
        matcher = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
        type.GetProperty("Game", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetSetMethod(true).Invoke(matcher, new object[] { g });
        try { return (PlayerTask)resolveTask.Invoke(matcher, new object[] { options, index, target, sub, position }); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }

    static int OptionIndex(PowerAllOptions all, int entityId)
    {
        for (int i = 0; i < all.PowerOptionList.Count; i++)
            if (all.PowerOptionList[i].MainOption != null && all.PowerOptionList[i].MainOption.EntityId == entityId) return i;
        return -1;
    }

    static void ChooseOneThroughMatcher()
    {
        Check(DuelsEngineHooks.MatcherInstalled, "matcher hook not installed: " + DuelsEngineHooks.MatcherError);
        foreach (bool ai in new[] { false, true })
        {
            for (int sub = 0; sub < 2; sub++)
            {
                string what = (ai ? "AI seat " : "player ") + (sub == 0 ? "Razor Claws" : "Starlight");
                var g = PowerGame(OmuContent.Hero, OmuContent.NaturesGifts, CardClass.DRUID, ai, true);
                var p = g.CurrentPlayer;
                var power = p.Hero.HeroPower;
                var all = PowerOptionsBuilder.AllOptions(g, p.Options());
                int index = OptionIndex(all, power.Id);
                Check(index >= 0 && all.PowerOptionList[index].SubOptions.Count == 2, what + ": no two-card option");
                // why the click did nothing in 0.11: two HeroPowerTasks share the power's id and target
                Check(all.PlayerTaskList.Count(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER) == 2, what + ": expected one task per branch");
                int before = DuelsEngineHooks.HeroPowerChoicesResolved;
                var task = Resolve(g, all, index, 0, sub, 0);
                Check(task is HeroPowerTask && task.ChooseOne == sub + 1 && DuelsEngineHooks.HeroPowerChoicesResolved == before + 1, what + ": resolved to " + task);
                Process(g, task);
                bool claws = p.Hero.AttackDamage == 2 && p.CurrentSpellPower == 0;
                bool star = p.CurrentSpellPower == 2 && p.Hero.AttackDamage == 0;
                Check(sub == 0 ? claws : star, what + ": attack " + p.Hero.AttackDamage + ", spell damage " + p.CurrentSpellPower);
                Check(power.IsExhausted && p.Choice == null && !g.GetPendingDecisions().Any(d => d.ControllerId == p.Id && d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options),
                    what + ": the choice did not close (exhausted " + power.IsExhausted + ")");
                var after = PowerOptionsBuilder.AllOptions(g, p.Options());
                Check(OptionIndex(after, power.Id) < 0, what + ": the power is offered again");
                // the unchosen effect never runs, and nothing is applied twice
                Check(p.Hero.AttackDamage + p.CurrentSpellPower == 2, what + ": duplicate or both effects");
                // the next turn the power is usable again and a second choice works too
                NextOwnTurn(g);
                Mana(p, 10);
                var all2 = PowerOptionsBuilder.AllOptions(g, p.Options());
                var task2 = Resolve(g, all2, OptionIndex(all2, power.Id), 0, 1 - sub, 0);
                Check(task2 is HeroPowerTask && task2.ChooseOne == 2 - sub, what + ": second turn resolved to " + task2);
                Process(g, task2);
                Check(power.IsExhausted && p.Choice == null, what + ": second choice did not close");
            }
        }
    }

    static void ChooseOneMatcherRejects()
    {
        var g = PowerGame(OmuContent.Hero, OmuContent.NaturesGifts, CardClass.DRUID, false, true);
        var p = g.Player1;
        var all = PowerOptionsBuilder.AllOptions(g, p.Options());
        int index = OptionIndex(all, p.Hero.HeroPower.Id);
        // a sub-option number the client was never offered
        bool refused = false;
        try { Resolve(g, all, index, 0, 2, 0); } catch (ArgumentException) { refused = true; }
        Check(refused, "sub=2 was accepted");
        // a sub-option entity that is not one of the power's choices (forged id)
        var forged = all.PowerOptionList[index].SubOptions[0].EntityId;
        all.PowerOptionList[index].SubOptions[0].EntityId = p.Hero.Id;
        refused = false;
        try { Resolve(g, all, index, 0, 0, 0); } catch (ArgumentException) { refused = true; }
        Check(refused, "a forged sub-option entity was accepted");
        all.PowerOptionList[index].SubOptions[0].EntityId = forged;
        // a target on an untargeted power
        refused = false;
        try { Resolve(g, all, index, g.Player2.Hero.Id, 0, 0); } catch (ArgumentException) { refused = true; }
        Check(refused, "a target was accepted");
        Check(!p.Hero.HeroPower.IsExhausted && p.Hero.AttackDamage == 0 && p.CurrentSpellPower == 0, "a refused click changed the game");
        // a Choose One CARD keeps SoloStone's own path (the Duels prefix returns nothing for it)
        var card = ToHand(p, OmuContent.WardensInsight);
        Mana(p, 10);
        var all2 = PowerOptionsBuilder.AllOptions(g, p.Options());
        int ci = OptionIndex(all2, card.Id);
        Check(ci >= 0 && all2.PowerOptionList[ci].SubOptions.Count == 2, "Warden's Insight sub-options");
        Check(DuelsEngineHooks.ResolveHeroPowerChoice(all2, ci, 0, 1, 0) == null, "the Duels matcher touched a Choose One card");
        var cardTask = Resolve(g, all2, ci, 0, 1, 0);
        Check(cardTask is PlayCardTask && cardTask.ChooseOne == 2, "Warden's Insight sub 1 -> " + cardTask);
        // an ordinary Hero Power (no Choose One) keeps SoloStone's path: sub -1
        var g2 = PowerGame(SlateContent.Hero, SlateContent.SurvivalTraining, CardClass.HUNTER, false, true);
        var all3 = PowerOptionsBuilder.AllOptions(g2, g2.Player1.Options());
        int pi = OptionIndex(all3, g2.Player1.Hero.HeroPower.Id);
        Check(DuelsEngineHooks.ResolveHeroPowerChoice(all3, pi, 0, -1, 0) == null, "the Duels matcher touched a normal Hero Power");
        Check(Resolve(g2, all3, pi, 0, -1, 0) is HeroPowerTask, "Survival Training via the matcher");
    }

    // ---- generation pool -------------------------------------------------------------------------------------------------

    static void GenerationPool()
    {
        var standard = new HashSet<string>(SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds, StringComparer.Ordinal);
        var all = DuelsGenerationPool.All();
        Check(all.Count > 100, "pool size " + all.Count);
        Check(all.All(c => standard.Contains(c.Id) && c.Collectible && c.Implemented && !c.Id.StartsWith("PVPDR")), "a pool card outside Standard / not collectible / not implemented");
        var wildOneDrops = Cards.All.Count(c => c != null && c.Collectible && c.Implemented && c.Type == CardType.MINION && c.Cost == 1 && !standard.Contains(c.Id));
        Check(wildOneDrops > 0, "no Wild 1-Cost minion exists, the test proves nothing");
        Check(DuelsGenerationPool.Minions(1).Count > 0 && DuelsGenerationPool.Minions(1).All(c => c.Type == CardType.MINION && c.Cost == 1), "1-Cost minions");
        Check(DuelsGenerationPool.Beasts(2).Count > 0 && DuelsGenerationPool.Beasts(2).All(c => c.IsRace(Race.BEAST) && c.Cost == 2), "2-Cost Beasts");
        Console.WriteLine("     pool: " + all.Count + " cards; 1-Cost minions " + DuelsGenerationPool.Minions(1).Count + " (Wild ones excluded: " + wildOneDrops + "); Beasts "
            + DuelsGenerationPool.Beasts().Count + ", 2-Cost Beasts " + DuelsGenerationPool.Beasts(2).Count + "; Elementals " + MozakiContent.Elementals(null).Count
            + "; Blessings " + TuralyonContent.Blessings().Count + "; Fel spells " + DuelsGenerationPool.Spells(k => k[GameTag.SPELL_SCHOOL] == 7).Count);
        // the deny list applies
        var first = DuelsGenerationPool.Minions(1)[0];
        DuelsGenerationPool.Configure(new[] { first.Id });
        Check(!DuelsGenerationPool.Minions(1).Contains(first) && DuelsGenerationPool.Ineligible(first) == "Duels deny list", "deny list ignored");
        DuelsGenerationPool.Configure(null);
        Check(DuelsGenerationPool.Minions(1).Contains(first), "deny list not cleared");
        // every effect that draws from it: nothing outside the pool
        Check(MozakiContent.RandomMinions(null, -1).All(c => DuelsGenerationPool.Ineligible(c) == null), "Mozaki minions");
        Check(MozakiContent.RandomSpells(null).All(c => DuelsGenerationPool.Ineligible(c) == null), "Mozaki spells");
        Check(TuralyonContent.Blessings().Count > 0, "Favored Racer's Blessings (documented exception: Standard has none)");
        // an empty pool: the effect does nothing (no crash, no card)
        DuelsGenerationPool.Override = new List<Card>();
        try
        {
            var g = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, false, true);
            var p = g.Player1;
            int hand = p.HandZone.Count;
            NextOwnTurn(g);
            Check(p.HandZone.Count == hand + 1, "empty pool: hand " + hand + " -> " + p.HandZone.Count + " (only the draw expected)");
        }
        finally { DuelsGenerationPool.Override = null; }
    }

    static void ConnectionsStandardOnly()
    {
        var standard = new HashSet<string>(SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds, StringComparer.Ordinal);
        foreach (bool ai in new[] { false, true })
        {
            var g = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, ai, true);
            var p = g.CurrentPlayer;
            var seen = new List<string>();
            for (int turn = 0; turn < 8; turn++)
            {
                var before = new HashSet<int>(p.HandZone.Select(c => c.Id));
                NextOwnTurn(g);
                var added = p.HandZone.Where(c => !before.Contains(c.Id)).ToList();
                Check(added.Count == 2, (ai ? "AI " : "") + "turn " + turn + ": " + added.Count + " cards (draw + 1 expected)");
                foreach (var c in added.Where(c => c.Card.Id != filler))
                {
                    Check(c.Card.Type == CardType.MINION && c.Card.Cost == 1 && standard.Contains(c.Card.Id) && c.Card.Implemented && c.Card.AssetId > 0 && c.Controller == p,
                        (ai ? "AI " : "") + "generated " + c.Card.Id + " (cost " + c.Card.Cost + ", Standard " + standard.Contains(c.Card.Id) + ")");
                    seen.Add(c.Card.Id);
                }
                // generated cards are playable
                foreach (var c in added.Where(c => c.Card.Id != filler)) Check(p.Options().OfType<PlayCardTask>().Any(o => o.Source == c) || p.BoardZone.IsFull, c.Card.Id + " cannot be played");
                if (p.HandZone.Count > 7) foreach (var c in p.HandZone.Where(c => c.Card.Id == filler).Take(3).ToList()) p.HandZone.Remove(c);
            }
            Check(seen.Count >= 8, "generated " + seen.Count);
        }
    }

    // ---- passive Hero Power lifecycle ------------------------------------------------------------------------------------

    /// <summary>The way the DebugToolkit, cards and the AI replace a Hero Power: the engine's ReplaceHeroPower task.</summary>
    static void ReplacePower(Game g, Controller p, string powerId)
    {
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.ReplaceHeroPower(Cards.FromId(powerId)), g, p, p.Hero, null);
        Check(p.Hero.HeroPower.Card.Id == powerId, "power not replaced");
    }

    /// <summary>Cards generated by Connections over one of p's turns (hand growth minus the draw).</summary>
    static int ConnectionsCardsNextTurn(Game g, Controller p)
    {
        if (p.HandZone.Count > 6) foreach (var c in p.HandZone.Where(c => c.Card.Id == filler).Take(4).ToList()) p.HandZone.Remove(c);
        int hand = p.HandZone.Count, deck = p.DeckZone.Count;
        if (g.CurrentPlayer == p) EndTurn(g);
        EndTurn(g);
        int drawn = deck - p.DeckZone.Count;
        return p.HandZone.Count - hand - drawn;
    }

    static void PassivePowerLifecycle()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            var g = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, ai, true);
            var p = g.CurrentPlayer;
            var connections = p.Hero.HeroPower;
            Check(connections.ActivatedTrigger != null, seat + "Connections not active at the start");
            Check(ConnectionsCardsNextTurn(g, p) == 1, seat + "Connections before replacement");
            // replaced by an active power
            ReplacePower(g, p, OmuContent.NaturesGifts);
            Check(connections.ActivatedTrigger == null, seat + "the replaced Connections still has its trigger");
            Check(ConnectionsCardsNextTurn(g, p) == 0, seat + "Connections fired after being replaced by Nature's Gifts");
            // replaced by another passive: Mind Tether works, Connections stays silent
            ReplacePower(g, p, IlluciaContent.MindTether);
            Check(p.Hero.HeroPower.ActivatedTrigger != null, seat + "Mind Tether not switched on after replacement");
            if (g.CurrentPlayer != p) EndTurn(g);
            Mana(p, 10);
            int enemy = p.Opponent.Hero.Health;
            PlayFromHand(g, p, ToHand(p, CheapSpell(1)), null);
            Check(p.Opponent.Hero.Health == enemy - 1, seat + "Mind Tether after replacement: enemy " + enemy + " -> " + p.Opponent.Hero.Health);
            Check(ConnectionsCardsNextTurn(g, p) == 0, seat + "Connections fired while Mind Tether is the power");
            // back to Connections (a new entity): exactly one card per turn, no duplicate trigger
            var tether = p.Hero.HeroPower;
            ReplacePower(g, p, LilianContent.Connections);
            Check(tether.ActivatedTrigger == null, seat + "Mind Tether kept its trigger");
            if (g.CurrentPlayer != p) EndTurn(g);
            Mana(p, 10);
            enemy = p.Opponent.Hero.Health;
            PlayFromHand(g, p, ToHand(p, CheapSpell(1)), null);
            Check(p.Opponent.Hero.Health == enemy, seat + "the replaced Mind Tether still deals damage");
            Check(ConnectionsCardsNextTurn(g, p) == 1, seat + "Connections after switching back");
            Check(ConnectionsCardsNextTurn(g, p) == 1, seat + "Connections twice after switching back");
            // several replacements in one turn, ending on Connections: still exactly one
            for (int i = 0; i < 3; i++) { ReplacePower(g, p, LilianContent.Connections); ReplacePower(g, p, SlateContent.SavageInstincts); }
            ReplacePower(g, p, LilianContent.Connections);
            Check(ConnectionsCardsNextTurn(g, p) == 1, seat + "Connections after many replacements");
            // every passive Hero Power entity this player ever had: only the current one keeps a trigger
            var powers = g.IdEntityDic.Values.OfType<HeroPower>().Where(h => h.Controller == p && DuelsPassivePowers.Ids.Contains(h.Card.Id)).ToList();
            int live = powers.Count(h => h.ActivatedTrigger != null);
            Check(powers.Count >= 8 && live == 1 && p.Hero.HeroPower.ActivatedTrigger != null, seat + "passive powers " + powers.Count + ", with a trigger " + live);
        }
        // a new hero (hero card): the old hero's Connections stops
        var gh = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, false, true);
        var ph = gh.Player1;
        var old = ph.Hero.HeroPower;
        var heroCard = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.HERO && k.Cost > 0 && k.Cost <= 10
                && (k.PlayRequirements == null || k.PlayRequirements.Count == 0) && k[GameTag.DISCOVER] == 0 && !k.ChooseOne)
            .OrderBy(k => k.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(heroCard != null, "no hero card for the test");
        PlayFromHand(gh, ph, ToHand(ph, heroCard.Id), null);
        AnswerAnyChoice(gh);
        Check(ph.Hero.Card.Id == heroCard.Id || ph.Hero.HeroPower != old, "hero card " + heroCard.Id + " did not replace the hero");
        Check(ConnectionsCardsNextTurn(gh, ph) == 0, "Connections fired after a new hero (" + heroCard.Id + ")");
    }

    static FieldInfo ownerField;
    static IPlayable TriggerOwner(SabberStoneCore.Triggers.Trigger t)
    {
        if (ownerField == null) ownerField = typeof(SabberStoneCore.Triggers.Trigger).GetField("_owner", BindingFlags.Instance | BindingFlags.NonPublic);
        return ownerField.GetValue(t) as IPlayable;
    }

    static void PassiveNoLeak()
    {
        // match A: replace Connections; match B (new game): exactly one card per turn; match A's trigger never fires in B
        var a = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, false, true);
        ReplacePower(a, a.Player1, OmuContent.NaturesGifts);
        var b = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, false, true);
        Check(ConnectionsCardsNextTurn(b, b.Player1) == 1, "match B");
        Check(ConnectionsCardsNextTurn(a, a.Player1) == 0, "match A after B");
        // a match whose power is set again at setup (run resume rebuilds the hero): one trigger only
        var c = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, false, true);
        Check(registry.ActivatePassiveHeroPowers(c) == 0, "activated twice");
        Check(ConnectionsCardsNextTurn(c, c.Player1) == 1, "match C after a second activation call");
    }
}
