using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.17: Willow stability update - the Forbidden Bargain / Escape the Underfel softlock (a game copy crashed while
/// SoloStone refreshed the options), Quest completion and the Underfel Rift, Quests in random generation.</summary>
public static partial class DuelsTests
{
    const string Underfel = "TLC_446", UnderfelRift = "TLC_446t", RiftMinion = "TLC_446t1";

    static void RunV017BugTests()
    {
        Run("0.17 root cause: a Temporary card listed in SETASIDE crashed every game copy (the softlock); the copy guard keeps copies exact", SoftlockRootCause, null);
        Run("0.17 Forbidden Bargain: its card is created outside SETASIDE; copies, pending decisions and option refresh work (Rift on board)", BargainCleanCreation, WillowContent.ForbiddenBargain);
        Run("0.17 Forbidden Bargain: once per turn, 2 Mana, one card, no double spend; repeated requests refused; low mana; full hand; empty pool", BargainActivationRules, WillowContent.ForbiddenBargain);
        Run("0.17 failed Duels actions: diagnostics name the request, hero, power, choice and quests; recovery hook installed on SoloStone's SendOption", FailedActionDiagnostics, null);
        Run("0.17 generation: Quests, Questlines and engine-excluded cards are never random results; Bargain's pool keeps normal Warlock cards", QuestsNotGenerated, null);
        Run("0.17 generation: Quests stay legal in Duels decks, can be drawn and explicitly created", QuestsStillUsable, null);
        foreach (bool ai in new[] { false, true })
        {
            bool seat = ai;
            Run("0.17 Escape the Underfel" + (seat ? " (AI seat)" : "") + ": 6 PLAYED Temporary cards (not generated, expired or plain 0-cost), one completion, one Underfel Rift, quest leaves the Quest zone",
                () => UnderfelQuest(seat), null);
        }
        Run("0.17 Underfel Rift: 5-Mana spell opens the Rift; throw a hand card in = 2 Fel Beasts, once per turn; board limits; option refresh", UnderfelRiftFlow, null);
    }

    static List<IPlayable> StaleSetaside(Controller p) { return p.SetasideZone.Where(e => e.Zone != p.SetasideZone).ToList(); }

    /// <summary>The way 0.16 created Forbidden Bargain's card: in SETASIDE's list, then Temporary, then into the hand.</summary>
    static IPlayable OldStyleTemporary(Game g, Controller p, string id)
    {
        var card = TaskRunner.Create(p, id);
        TemporaryRules.Make(card);
        Generic.AddHandPhase(p, card);
        return card;
    }

    static void SoftlockRootCause()
    {
        var g = PowerGame(WillowContent.Hero, WillowContent.ForbiddenBargain, CardClass.WARLOCK, false, true);
        var me = g.CurrentPlayer;
        var card = OldStyleTemporary(g, me, filler);
        Check(card.Zone == me.HandZone && StaleSetaside(me).Contains(card), "reproduction: the 0.16 creation leaves the hand card listed in SETASIDE");
        // without the guard: the copy crashes exactly like the client log (Enchantment.Remove <- TemporaryRules.OnHandExit <- Entity.set_Zone <- SetasideZone.Clone)
        var harmony = new HarmonyLib.Harmony("duels-tests");
        var exit = HarmonyLib.AccessTools.Method(typeof(TemporaryRules), "OnHandExit", new[] { typeof(IPlayable) });
        harmony.Unpatch(exit, HarmonyLib.HarmonyPatchType.Prefix, "duels-tests");
        string crash = null;
        try { g.GetPendingDecisions(); }
        catch (Exception e) { crash = e.GetBaseException().GetType().Name + " " + e.GetBaseException().StackTrace; }
        harmony.Patch(exit, prefix: new HarmonyLib.HarmonyMethod(typeof(DuelsStability), "BeforeHandExit"));
        // (the frames below the patched Game copy constructor are inlined into Harmony's replacement method here)
        Check(crash != null && crash.StartsWith("NullReferenceException"), "the unguarded copy did not crash as in the client: " + (crash ?? "no exception"));
        Console.WriteLine("     reproduced without the guard: " + crash.Split('\n')[0] + " ...");
        // with the guard: copies work and stay exact (the original still holds a Temporary card in hand)
        int skips = DuelsStability.CopyGuardSkips;
        var copy = g.CloneExact(false);
        Check(DuelsStability.CopyGuardSkips > skips, "guard not used");
        var mine = copy.Player1.HandZone.FirstOrDefault(h => h.Id == card.Id);
        Check(mine != null && TemporaryRules.IsTemporary(mine) && mine.Cost == card.Cost, "the copy lost the Temporary card or its state");
        Check(TemporaryRules.IsTemporary(card) && card.Zone == me.HandZone, "the original changed while copying");
        g.GetPendingDecisions();
        // real games are unchanged: the card still expires at the end of the turn
        EndTurn(g);
        Check(card.Zone != me.HandZone, "the Temporary card did not expire");
    }

    static void BargainCleanCreation()
    {
        foreach (bool ai in new[] { false, true })
        {
            var g = PowerGame(WillowContent.Hero, WillowContent.ForbiddenBargain, CardClass.WARLOCK, ai, true);
            var me = g.CurrentPlayer;
            UsePower(g, me, null);
            var card = Temporaries(me).Single();
            Check(!me.SetasideZone.Contains(card) && StaleSetaside(me).Count == 0, "Bargain's card is listed in SETASIDE: " + string.Join(",", StaleSetaside(me).Select(e => e.Card.Id).ToArray()));
            Check(card[GameTag.CREATOR] == me.Hero.HeroPower.Id && card.Cost == 0, "creator / cost");
            // a Rift on the board makes SoloStone ask for pending decisions on every option refresh (the client crash path)
            Create(me, RiftMinion, me.BoardZone);
            Check(me.Options().OfType<ActivateLocationTask>().Any(), "no Rift option");
            g.GetPendingDecisions();
            var copy = g.CloneExact(false);
            Check(copy.CurrentPlayer.HandZone.Any(h => h.Id == card.Id && TemporaryRules.IsTemporary(h)), "copy");
            // the Bargain card can be thrown into the Rift (an ordinary hand card) and still nothing is left behind
            var throwIn = me.Options().OfType<ActivateLocationTask>().First(o => o.ActionTarget == card);
            Process(g, throwIn);
            Check(card.Zone != me.HandZone && StaleSetaside(me).Count == 0, "after the Rift");
            g.GetPendingDecisions();
        }
    }

    static void BargainActivationRules()
    {
        var g = PowerGame(WillowContent.Hero, WillowContent.ForbiddenBargain, CardClass.WARLOCK, false, true);
        var me = g.CurrentPlayer;
        Mana(me, 10);
        var power = me.Hero.HeroPower;
        var first = me.Options().OfType<HeroPowerTask>().Single();
        Process(g, first);
        Check(me.RemainingMana == 8 && Temporaries(me).Count == 1 && power.IsExhausted, "one activation: mana " + me.RemainingMana + ", cards " + Temporaries(me).Count);
        // the same request again (a repeated click that reached the engine) is refused; nothing changes
        Check(!me.Options().OfType<HeroPowerTask>().Any(), "Bargain still offered after use");
        int refused = DuelsStability.RefusedHeroPowers;
        bool again = g.Process(first), second = g.Process(HeroPowerTask.Any(me));
        Check(!again && !second && DuelsStability.RefusedHeroPowers > refused, "a repeated activation was accepted (same task " + again + ", new task " + second + ")");
        Check(me.RemainingMana == 8 && Temporaries(me).Count == 1, "repeat changed the game: mana " + me.RemainingMana + ", cards " + Temporaries(me).Count);
        Check(me.Choice == null, "a pending decision was left");
        // next turn: usable again
        NextOwnTurn(g);
        Mana(me, 1);
        Check(!me.Options().OfType<HeroPowerTask>().Any(), "usable with 1 Mana");
        Mana(me, 10);
        Check(me.Options().OfType<HeroPowerTask>().Count() == 1, "not usable on the next turn");
        // empty pool: the power resolves, adds nothing, leaves nothing pending, the match goes on
        DuelsGenerationPool.Override = new List<Card>();
        try
        {
            int before = me.HandZone.Count;
            UsePower(g, me, null);
            Check(me.HandZone.Count == before && me.Choice == null && power.IsExhausted, "empty pool");
            EndTurn(g);
            Check(g.State == State.RUNNING, "match stopped");
        }
        finally { DuelsGenerationPool.Override = null; }
        // full hand: not offered (play requirement), so no request can create an 11th card
        var gh = WillowGame(WillowContent.ForbiddenBargain);
        while (gh.Player1.HandZone.Count < 10) ToHand(gh.Player1, filler);
        Check(!gh.Player1.Options().OfType<HeroPowerTask>().Any() && !gh.Process(HeroPowerTask.Any(gh.Player1)) && gh.Player1.HandZone.Count == 10, "full hand");
    }

    static void FailedActionDiagnostics()
    {
        Check(DuelsStability.CopyGuardInstalled, "copy guard: " + DuelsStability.InstallError);
        Check(DuelsStability.RecoveryInstalled, "recovery hook on NativeMatch.SendOption: " + DuelsStability.RecoveryError);
        var g = WillowGame(WillowContent.ForbiddenBargain);
        var me = g.Player1;
        PlayFromHand(g, me, ToHand(me, Underfel), null);
        OldStyleTemporary(g, me, filler);
        string text = DuelsStability.Describe(g, 7, 3, 0, -1, 0);
        foreach (var part in new[] { "option set 7", "index 3", "PVPDR_Hero_Willow", WillowContent.ForbiddenBargain, "choice none", Underfel + " 0/6", "Temporary 1", "setaside entries not in SETASIDE " + filler })
            Check(text.Contains(part), "diagnostics lack '" + part + "': " + text);
        Check(g.Player2.HandZone.All(h => !text.Contains("#" + h.Id + ",") && !text.EndsWith("#" + h.Id)), "opponent hand cards named");
        Console.WriteLine("     " + text);
    }

    static void QuestsNotGenerated()
    {
        var all = DuelsGenerationPool.All();
        var quests = Cards.All.Where(k => k != null && k.Collectible && k.IsQuest).ToList();
        var questlines = Cards.All.Where(k => k != null && k.Collectible && (k[(GameTag)DuelsGenerationPool.QuestlineTag] != 0 || k[(GameTag)DuelsGenerationPool.QuestlinePartTag] != 0)).ToList();
        Check(quests.Any(q => q.Id == Underfel), "Escape the Underfel is not an engine Quest");
        Check(all.All(k => !k.IsQuest && k[(GameTag)DuelsGenerationPool.QuestTag] == 0 && k[(GameTag)DuelsGenerationPool.QuestlineTag] == 0 && k[(GameTag)DuelsGenerationPool.QuestlinePartTag] == 0),
            "a Quest/Questline is in the generation pool");
        foreach (var id in new[] { Underfel, UnderfelRift, RiftMinion })
            Check(DuelsGenerationPool.Ineligible(Cards.FromId(id)) != null, id + " is generatable");
        Check(DuelsGenerationPool.NotGeneratable(Cards.FromId(Underfel)) != null, "Escape the Underfel is not flagged as a Quest");
        var bargain = WillowContent.BargainPool();
        Check(bargain.Count > 10 && !bargain.Any(k => k.IsQuest) && bargain.All(k => k.Class == CardClass.WARLOCK && k.Cost <= 3), "Bargain pool " + bargain.Count);
        Check(bargain.Any(k => k.Type == CardType.SPELL) && bargain.Any(k => k.Type == CardType.MINION), "Bargain lost its normal spells/minions");
        // seeded: 300 Bargains never produce a Quest
        var g = WillowGame(WillowContent.ForbiddenBargain);
        var me = g.Player1;
        for (int i = 0; i < 300; i++)
        {
            var pick = DuelsGenerationPool.Pick(g, bargain);
            Check(pick != null && !pick.IsQuest, "Bargain picked " + (pick == null ? "nothing" : pick.Id));
        }
        // the shared pool helpers used by other Duels generators (random spells/minions/class cards) follow the same rule
        Check(DuelsGenerationPool.Spells().All(k => !k.IsQuest) && DuelsGenerationPool.Query(CardType.SPELL, 1).All(k => !k.IsQuest), "spell queries");
        // what the rule removed (versus 0.16), by reason
        var standard = new HashSet<string>(SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds, StringComparer.Ordinal);
        var removed = Cards.All.Where(k => k != null && k.Collectible && standard.Contains(k.Id) && k.Implemented && DuelsGenerationPool.NotGeneratable(k) != null).ToList();
        Console.WriteLine("     generation pool " + all.Count + " cards; newly excluded Standard cards " + removed.Count + ": "
            + string.Join("; ", removed.GroupBy(k => DuelsGenerationPool.NotGeneratable(k)).Select(x => x.Key + " " + x.Count() + " (" + string.Join(",", x.Select(k => k.Id).Take(12).ToArray()) + (x.Count() > 12 ? ",..." : "") + ")").ToArray()));
        Console.WriteLine("     engine collectible Quests " + quests.Count + ", Questline cards " + questlines.Count);
        Check(removed.Count < 120, "the rule removed too much: " + removed.Count);
    }

    static void QuestsStillUsable()
    {
        var questCard = pool.Get(Underfel);
        Check(questCard != null, "Escape the Underfel not in the Duels deck pool data");
        string deckRule = pool.Ineligible(Underfel, new[] { "WARLOCK" });
        Check(deckRule == null || deckRule.Contains("Standard"), "a Quest is refused for a Warlock Duels deck by a new rule: " + deckRule);
        Console.WriteLine("     Escape the Underfel in a Warlock Duels deck: " + (deckRule ?? "allowed"));
        // drawn from the deck and played normally
        var g = WillowGame(WillowContent.ForbiddenBargain, new List<string> { filler, filler, Underfel, filler, filler });
        var me = g.Player1;
        var drawn = me.HandZone.FirstOrDefault(h => h.Card.Id == Underfel);
        Check(drawn != null, "the Quest was not drawn");
        PlayFromHand(g, me, drawn, null);
        Check(me.SecretZone.ModernQuests.Contains(drawn), "the drawn Quest did not start");
        // explicit creation (an effect that names the card) still works
        var named = ToHand(me, Underfel);
        Check(named.Card.Id == Underfel && named.Zone == me.HandZone, "explicit creation");
    }

    /// <summary>One Temporary card through the Duels Forbidden Bargain helper (the real path), played.</summary>
    static void PlayTemporary(Game g, Controller me, string id)
    {
        foreach (var m in me.BoardZone.ToList()) { me.BoardZone.Remove(m); me.GraveyardZone.Add(m); }   // room on the board
        var card = WillowContent.AddTemporaryFree(g, me, me.Hero.HeroPower, id);
        Check(card != null && TemporaryRules.IsTemporary(card), "no Temporary card");
        PlayFromHand(g, me, card, null);
        if (me.Choice != null) AnswerAnyChoice(g);
    }

    static void UnderfelQuest(bool ai)
    {
        var g = PowerGame(WillowContent.Hero, WillowContent.ForbiddenBargain, CardClass.WARLOCK, ai, true);
        var me = g.CurrentPlayer;
        var quest = (Spell)ToHand(me, Underfel);
        PlayFromHand(g, me, quest, null);
        Check(me.SecretZone.ModernQuests.Contains(quest) && quest[GameTag.QUEST_PROGRESS_TOTAL] == 6, "quest not active / total " + quest[GameTag.QUEST_PROGRESS_TOTAL]);
        // not counted: generated but not played, expired, a 0-cost card that is not Temporary
        var unplayed = WillowContent.AddTemporaryFree(g, me, me.Hero.HeroPower, filler);
        Check(quest[GameTag.QUEST_PROGRESS] == 0, "a generated card counted");
        var free = ToHand(me, filler);
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.AddEnchantmentTask(WillowContent.CostZero, SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g, me, me.Hero, free);
        foreach (var m in me.BoardZone.ToList()) { me.BoardZone.Remove(m); me.GraveyardZone.Add(m); }
        PlayFromHand(g, me, free, null);
        Check(quest[GameTag.QUEST_PROGRESS] == 0, "a plain 0-cost card counted");
        NextOwnTurn(g);
        Check(unplayed.Zone != me.HandZone && quest[GameTag.QUEST_PROGRESS] == 0, "expiry counted / did not expire");
        // a Forbidden Bargain card (the real Hero Power) counts when played
        DuelsGenerationPool.Override = new List<Card> { Cards.FromId(WarlockFiller()) };
        try
        {
            UsePower(g, me, null);
            var bargained = Temporaries(me).Single();
            PlayFromHand(g, me, bargained, null);
            if (me.Choice != null) AnswerAnyChoice(g);
        }
        finally { DuelsGenerationPool.Override = null; }
        Check(quest[GameTag.QUEST_PROGRESS] == 1, "the Bargain card did not count: " + quest[GameTag.QUEST_PROGRESS]);
        // four more in one turn (several Temporary cards per turn), then the sixth
        for (int i = 0; i < 4; i++) { Mana(me, 10); PlayTemporary(g, me, filler); }
        Check(quest[GameTag.QUEST_PROGRESS] == 5 && me.SecretZone.ModernQuests.Contains(quest), "5/6: " + quest[GameTag.QUEST_PROGRESS]);
        while (me.HandZone.Count < 8) ToHand(me, filler);   // a nearly full hand: the sixth play frees its own slot
        int mark = g.PowerHistory.Full.Count;
        Mana(me, 10);
        PlayTemporary(g, me, filler);
        var rewards = me.HandZone.Where(h => h.Card.Id == UnderfelRift).ToList();
        Check(rewards.Count == 1, "rewards in hand: " + rewards.Count);
        Check(!me.SecretZone.ModernQuests.Contains(quest) && quest.Zone == me.GraveyardZone, "the quest is still in the Quest zone: " + quest.Zone);
        Check(DuelsStability.PendingQuestRewards(me) == 0 && me.Choice == null && StaleSetaside(me).Count == 0, "something left pending");
        var reward = rewards[0];
        Check(reward.Card.Cost == 5 && reward.Card.Type == CardType.SPELL && reward[GameTag.DISPLAYED_CREATOR] == quest.Id, "reward card: cost " + reward.Card.Cost + " creator " + reward[GameTag.DISPLAYED_CREATOR]);
        var rows = Rows(g, mark);
        Check(rows.OfType<PowerHistoryTagChange>().Any(t => t.EntityId == quest.Id && t.Tag == GameTag.QUEST_PROGRESS && t.Value == 6), "no 6/6 row for the client");
        Check(rows.OfType<PowerHistoryFullEntity>().Any(f => f.Entity.Id == reward.Id) || rows.OfType<PowerHistoryShowEntity>().Any(f => f.Entity.Id == reward.Id), "no reward entity row");
        // more Temporary plays after completion: no second reward
        Mana(me, 10);
        PlayTemporary(g, me, filler);
        Check(me.HandZone.Count(h => h.Card.Id == UnderfelRift) == 1 && g.CloneExact(false) != null, "a second reward");
        g.GetPendingDecisions();
        Check(g.State == State.RUNNING, "match");
    }

    static string WarlockFiller()
    {
        var k = DuelsGenerationPool.Query(CardType.MINION).Where(c => c.Class == CardClass.WARLOCK && c.Cost <= 3
                && (c.PlayRequirements == null || c.PlayRequirements.Count == 0) && !c.ChooseOne && c[GameTag.DISCOVER] == 0 && c[GameTag.BATTLECRY] == 0)
            .OrderBy(c => c.Cost).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(k != null, "no plain Warlock minion");
        return k.Id;
    }

    static void UnderfelRiftFlow()
    {
        var g = PowerGame(WillowContent.Hero, WillowContent.ForbiddenBargain, CardClass.WARLOCK, false, true);
        var me = g.CurrentPlayer;
        var card = ToHand(me, UnderfelRift);
        Check(card.Card.Cost == 5, "Underfel Rift cost " + card.Card.Cost);
        Mana(me, 5);
        Check(me.Options().OfType<PlayCardTask>().Any(o => o.Source == card), "not playable with 5 Mana");
        PlayFromHand(g, me, card, null);
        var rift = me.BoardZone.SingleOrDefault(m => m.Card.Id == RiftMinion);
        Check(rift != null && me.FelBeasts().Count == 0, "the Rift did not open / beasts summoned at once");
        // a Temporary card in hand while the Rift is up: option refresh must survive copies
        UsePower(g, me, null);
        g.GetPendingDecisions();
        var thrown = me.HandZone.First();
        var options = me.Options().OfType<ActivateLocationTask>().Where(o => o.Source == rift).ToList();
        Check(options.Count == me.HandZone.Count, "one Rift option per hand card: " + options.Count + " vs " + me.HandZone.Count);
        int hand = me.HandZone.Count, mark = g.PowerHistory.Full.Count;
        Process(g, options.First(o => o.ActionTarget == thrown));
        Check(thrown.Zone != me.HandZone && me.HandZone.Count == hand - 1, "the card was not thrown in");
        Check(me.FelBeasts().Count == 2 && me.FelBeasts().All(b => b.Controller == me), "Fel Beasts: " + me.FelBeasts().Count);
        Check(!me.Options().OfType<ActivateLocationTask>().Any(o => o.Source == rift), "Rift usable twice in a turn");
        Check(Rows(g, mark).OfType<PowerHistoryBlockStart>().Any(b => b.Source == rift.Id), "no Rift block for the client");
        g.GetPendingDecisions();
        NextOwnTurn(g);
        Check(me.Options().OfType<ActivateLocationTask>().Any(o => o.Source == rift), "Rift not usable next turn");
        // board limit: 6 minions + Rift = full -> not usable
        while (me.BoardZone.Count < 7) Create(me, filler, me.BoardZone);
        Check(!me.Options().OfType<ActivateLocationTask>().Any(o => o.Source == rift), "usable with a full board");
        // the opponent's Rift belongs to the opponent
        Check(!g.Player2.Options().OfType<ActivateLocationTask>().Any(o => o.Source == rift), "opponent can use my Rift");
    }

    static List<Minion> FelBeasts(this Controller p) { return p.BoardZone.Where(m => WillowContent.FelBeasts.Contains(m.Card.Id)).ToList(); }
}
