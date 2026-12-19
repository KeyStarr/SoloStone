using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;
using SoloStoneMods.Duels.Engine.Ai;
using SoloStoneMods.Duels.Core.Opponents;

/// <summary>0.30: player Rewind beside Duels treasures, treasure playability with a full hand, Signature Treasure
/// presentation, Assemble treasures, build-aware virtual opponents.</summary>
public static partial class DuelsTests
{
    static readonly StringBuilder v030Report = new StringBuilder();

    static void RunV030Tests()
    {
        Run("0.30 rewind: every passive treasure's start-of-game state can be snapshotted and restored (Rewind is not skipped)", RewindSnapshotAllPassives, null);
        Run("0.30 rewind: player Rewind minion beside cost and trigger treasures - offer, rewind, replay; treasures still work after the restore", RewindPlayerWithTreasures, null);
        Run("0.30 rewind: Keep Timeline beside treasures keeps the result, no stuck choice", RewindKeep, null);
        Run("0.30 rewind: Power History - both timeline cards are shown to the player with card id and owner", RewindHistory, null);
        Run("0.30 rewind: targeted Rewind spell, generated copy, cost-modified copy, full hand", RewindVariants, null);
        Run("0.30 rewind: Rewind card with a Discover follow-up", RewindDiscover, null);
        Run("0.30 rewind: Chromie's Rewind Lens grant, then the native Rewind offer beside treasures", RewindLensGrant, null);
        Run("0.30 rewind: AI-side Rewind beside treasures still resolves", RewindAi, null);
        Run("0.30 actives: every active treasure is playable from a full hand (10 cards incl. itself)", ActiveFullHand, null);
        Run("0.30 actives: drawn from the deck, at cost 0, refused without mana", ActivePlayabilityPaths, null);
        Run("0.30 actives: every active resolves through the engine and the game stays snapshottable (Rewind after actives)", ActiveResolveThenSnapshot, null);
        Run("0.30 actives: Elise's Field Workshop after save/load is in the match deck and playable", ActiveAfterSaveLoad, null);
        Run("0.30 signature: every Signature Treasure's entity and history rows name its owner (deck, hand, draw)", SignatureOwnerTags, null);
        Run("0.30 signature: Embercaster and Droplet of Insanity in a real opening hand - mulligan offer, kept, turns", SignatureOpeningHandAndTurns, null);
        Run("0.30 signature: improving cards generated mid-match keep their owner", ImprovingGeneratedOwner, null);
        Run("0.30 signature: a Rewind GAME_RESET re-sends Signature Treasures in hand with their owner", SignatureRewindReset, null);
        Run("0.30 assemble: Titanforge Blueprint - native Assemble, chosen halves, +2/+2 Taunt once, snapshot, played", AssembleTitanforgePlayed, null);
        Run("0.30 assemble: Forbidden Splicing - two different Assembled cards, both played", AssembleSplicingPlayed, null);
        Run("0.30 assemble: Perfect Mutation bonus survives the play", AssemblePerfectMutationPlayed, null);
        Run("0.30 assemble: Flesh Architect repeated turn starts, full hand, snapshot, played", AssembleFleshArchitectRepeated, null);
        Run("0.30 assemble: copies, Rush, Whispers x4, full board", AssembleInteractions, null);
        Run("0.30 assemble: AI-controlled Assemble (opponent's Flesh Architect)", AssembleAiSide, null);
        AssembleReport();
        Run("0.30 builds: compatibility profiles for every Hero Power and Signature Treasure (Magnetic Mines needs Armor)", BuildProfiles, null);
        Run("0.30 builds: Warrior - joint Hero Power/Signature/archetype choice, Bomb builds have an Armor engine, variety kept", BuildsWarrior, null);
        Run("0.30 builds: incompatible combinations rejected (Magnetic Mines in Pirate Warrior), forced weapon build", BuildsForcedWarrior, null);
        Run("0.30 builds: every class - no LOW build when a viable one exists, average compatibility not lower", BuildsOtherClasses, null);
        Run("0.30 builds: identity kept through simulated rewards (Bomb Warrior at 7-2)", BuildIdentityThroughRewards, null);
        Run("0.30 builds: matchmaking stays an independent draw, every opponent has a build report", BuildMatchmakingStillRandom, null);
        Run("0.30 builds: two targeted AI matches with a Bomb Warrior build", BuildAiMatches, null);
        WriteV030Report();
    }

    /// <summary>Each scripted passive treasure alone, applied at Start of Game the way MatchBridge does it, then the engine's
    /// own Game.SaveSnapshot (what RewindRules.TryBegin calls). Any failure means Rewind cards cannot rewind in that run.</summary>
    static void RewindSnapshotAllPassives()
    {
        var blocked = new List<string>();
        int ok = 0;
        foreach (var e in registry.Entries.Where(x => x.Kind == "Passive" && x.GameStart != null).OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            Game g;
            try
            {
                g = OpeningGame(1);
                registry.AddPassiveSources(g.Player1, new[] { e.Id }, false);
                AnswerMulligans(g);
            }
            catch (Exception x) { blocked.Add(e.Id + " setup: " + x.GetBaseException().ToString()); continue; }
            try
            {
                var bytes = g.SaveSnapshot();
                var copy = Game.LoadSnapshot(bytes);   // detached decode + validation, as RewindRules.Validate does
                Check(copy.Player1.HandZone.Count == g.Player1.HandZone.Count && copy.Turn == g.Turn, "restored copy differs");
                ok++;
            }
            catch (Exception x) { blocked.Add(e.Id + " (" + Name(e.Id) + "): " + x.GetBaseException().Message); }
        }
        v030Report.AppendLine("## Rewind snapshot per passive treasure").AppendLine().AppendLine("ok " + ok + ", blocked " + blocked.Count).AppendLine();
        foreach (var b in blocked) v030Report.AppendLine("- " + b);
        Console.WriteLine("  rewind probe: ok " + ok + ", blocked " + blocked.Count);
        foreach (var b in blocked) Console.WriteLine("    " + b);
        Check(blocked.Count == 0, blocked.Count + " passive treasures block the Rewind snapshot: " + string.Join(" | ", blocked.Take(5).ToArray()));
    }
    // ---- Rewind helpers ------------------------------------------------------------------------------------------------

    static readonly string[] RewindTreasures = { FinalTreasures2.DragonAffinity, FinalTreasures2.StickyFingers, "PVPDR_BAR_Passive05", "PVPDR_SCH_Passive16", "PVPDR_SW_Passive20" };

    static Card RewindCard(Func<Card, bool> extra)
    {
        return Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c[GameTag.REWIND] == 1 && c.Cost <= 8 && extra(c))
            .OrderBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
    }

    static Card PlainRewindMinion()
    {
        return RewindCard(c => c.Type == CardType.MINION && !c.RequiresTarget && !c.RequiresTargetIfAvailable && c[GameTag.DISCOVER] == 0 && c[GameTag.CHOOSE_ONE] == 0);
    }

    static Game RewindGame(string[] passives, out List<IPlayable> sources)
    {
        var g = OpeningGame(1);
        sources = registry.AddPassiveSources(g.Player1, passives, false);
        AnswerMulligans(g);
        Mana(g.Player1, 10);
        return g;
    }

    static SabberStoneCore.Model.Decisions.PendingDecision RewindOffer(Game g, Controller p)
    {
        Check(p.Choice != null && p.Choice.ChoiceAction == ChoiceAction.REWIND, "no Rewind offer (choice " + (p.Choice == null ? "none" : p.Choice.ChoiceAction.ToString()) + ", guard skips " + DuelsRewindGuard.Skipped + ")");
        var d = g.GetPendingDecisions().FirstOrDefault(x => x.ControllerId == p.Id);
        Check(d != null, "no pending Rewind decision");
        return d;
    }

    static void AnswerRewind(Game g, Controller p, string pickCardId)
    {
        var d = RewindOffer(g, p);
        var opt = d.Options.FirstOrDefault(o => g.IdEntityDic.ContainsKey(o.EntityId) && g.IdEntityDic[o.EntityId].Card.Id == pickCardId);
        Check(opt != null, "Rewind offer has no " + pickCardId + ": " + string.Join(",", d.Options.Select(o => o.EntityId + "").ToArray()));
        string error;
        Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, new[] { opt.OptionId }), out error), "Rewind answer refused: " + error);
    }

    static void AnswerFirst(Game g, Controller p, string what)
    {
        var d = g.GetPendingDecisions().First(x => x.ControllerId == p.Id);
        string error;
        Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, new[] { d.Options[0].OptionId }), out error), what + ": " + error);
    }

    static PlayCardTask PlayTask(Controller p, IPlayable card, ICharacter target)
    {
        var t = p.Options().OfType<PlayCardTask>().FirstOrDefault(x => x.Source == card && (target == null || x.ActionTarget == target));
        Check(t != null, card.Card.Id + " not playable" + (target == null ? "" : " on " + target.Card.Id));
        return t;
    }

    static int Snapshotted(Game g) { try { g.SaveSnapshot(); return 1; } catch (Exception) { return 0; } }

    // ---- Rewind tests --------------------------------------------------------------------------------------------------

    static void RewindPlayerWithTreasures()
    {
        Check(DuelsSnapshotContinuations.Installed, "snapshot bridge not installed: " + DuelsSnapshotContinuations.InstallError);
        var rewind = PlainRewindMinion();
        Check(rewind != null, "no Rewind minion");
        List<IPlayable> src;
        var g = RewindGame(RewindTreasures, out src);
        Check(src.Count == RewindTreasures.Length, "sources " + src.Count);
        int skips = DuelsRewindGuard.Skipped;
        var card = ToHand(g.Player1, rewind.Id);
        var dragonCard = Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Type == CardType.MINION && c.IsRace(Race.DRAGON) && c.Cost >= 4 && c.Cost <= 8
            && c[GameTag.TAUNT] == 0 && c[GameTag.BATTLECRY] == 0 && c.Class == CardClass.NEUTRAL).OrderBy(c => c.Id, StringComparer.Ordinal).First();
        var dragon = ToHand(g.Player1, dragonCard.Id);
        g.AuraUpdate();
        Check(dragon.Cost == dragonCard.Cost - 1, "Dragon Affinity before: " + dragon.Cost + " of " + dragonCard.Cost);
        int mana = g.Player1.RemainingMana, boardBefore = g.Player1.BoardZone.Count;
        int cost = card.Cost;
        Process(g, PlayTask(g.Player1, card, null));
        Check(DuelsRewindGuard.Skipped == skips, "the guard skipped the Rewind (snapshot still blocked)");
        AnswerRewind(g, g.Player1, "TIME_000tb");   // Rewind Timeline: restore, replay
        Check(g.Player1.Choice == null || g.Player1.Choice.ChoiceAction != ChoiceAction.REWIND, "a second Rewind offer after the budget");
        var onBoard = g.Player1.BoardZone.Where(m => m.Card.Id == rewind.Id).ToList();
        Check(onBoard.Count == 1 && g.Player1.BoardZone.Count == boardBefore + 1, "after Rewind the board has " + onBoard.Count + " copies, " + g.Player1.BoardZone.Count + " minions");
        Check(g.Player1.RemainingMana == mana - cost, "mana after replay " + g.Player1.RemainingMana + " (before " + mana + ", cost " + cost + ")");
        Check(onBoard[0].Controller == g.Player1, "controller lost");
        // treasures restored with the game: their auras act on the RESTORED entities
        var dragonNow = g.Player1.HandZone.FirstOrDefault(x => x.Id == dragon.Id);
        Check(dragonNow != null && !ReferenceEquals(dragonNow, dragon), "the Dragon was not restored as a new entity");
        g.AuraUpdate();
        Check(dragonNow.Cost == dragonCard.Cost - 1, "Dragon Affinity after the restore: " + dragonNow.Cost);
        var genCard = Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Type == CardType.SPELL && c.Cost == 4 && c.Class == CardClass.NEUTRAL).OrderBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault()
            ?? Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Type == CardType.SPELL && c.Cost == 4 && c.Class == CardClass.PALADIN).OrderBy(c => c.Id, StringComparer.Ordinal).First();
        var gen = ToHand(g.Player1, genCard.Id);
        gen[GameTag.CREATOR] = g.Player1.Hero.Id;
        g.AuraUpdate();
        Check(gen.Cost == genCard.Cost - 1, "Sticky Fingers after the restore: generated " + genCard.Id + " costs " + gen.Cost);
        Check(Snapshotted(g) == 1, "the restored game cannot be snapshotted again");
        v030Report.AppendLine("- player Rewind: " + rewind.Id + " (" + rewind.Name + ") beside " + string.Join(", ", RewindTreasures.Select(Name).ToArray())
            + ": offered, rewound, replayed (paid once); Dragon Affinity and Sticky Fingers act on the restored entities. Bridge so far: encoded " + DuelsSnapshotContinuations.Encoded + ", rebuilt " + DuelsSnapshotContinuations.Rebuilt);
    }

    static void RewindKeep()
    {
        var rewind = PlainRewindMinion();
        List<IPlayable> src;
        var g = RewindGame(RewindTreasures, out src);
        var card = ToHand(g.Player1, rewind.Id);
        Process(g, PlayTask(g.Player1, card, null));
        AnswerRewind(g, g.Player1, "TIME_000ta");
        Check(g.Player1.Choice == null && g.Rewind == null, "a choice or transaction is left open");
        Check(card.Zone == g.Player1.BoardZone, "Keep: the minion is not on the board: " + card.Zone);
        Process(g, EndTurnTask.Any(g.Player1));
        Check(g.CurrentPlayer == g.Player2, "turn did not pass");
    }

    static void RewindHistory()
    {
        var rewind = PlainRewindMinion();
        List<IPlayable> src;
        var g = RewindGame(RewindTreasures, out src);
        Check(g.History, "history off");
        var card = ToHand(g.Player1, rewind.Id);
        int mark = g.PowerHistory.Full.Count;
        Process(g, PlayTask(g.Player1, card, null));
        var d = RewindOffer(g, g.Player1);
        var fulls = g.PowerHistory.Full.Skip(mark).OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>().ToList();
        foreach (var o in d.Options)
        {
            var f = fulls.LastOrDefault(x => x.Entity.Id == o.EntityId);
            Check(f != null, "no FULL_ENTITY for timeline card #" + o.EntityId);
            Check(!string.IsNullOrEmpty(f.Entity.Name) && f.Entity.Name.StartsWith("TIME_000t", StringComparison.Ordinal), "timeline card #" + o.EntityId + " has card id '" + f.Entity.Name + "'");
            int ctl; Check(f.Entity.Tags.TryGetValue(GameTag.CONTROLLER, out ctl) && ctl == g.Player1.PlayerId, "timeline card #" + o.EntityId + " controller");
        }
        AnswerRewind(g, g.Player1, "TIME_000tb");
        var resets = g.PowerHistory.Full.Skip(mark).OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>().Count(b => b.BlockType == BlockType.GAME_RESET);
        Check(resets == 1, "GAME_RESET blocks " + resets);
        v030Report.AppendLine("- Power History: both timeline cards are FULL_ENTITY with their card id and the player as CONTROLLER; one GAME_RESET block after Rewind (level 2).");
    }

    static void RewindVariants()
    {
        var lines = new List<string>();
        var spell = RewindCard(c => c.Type == CardType.SPELL && c.RequiresTarget && c[GameTag.DISCOVER] == 0);
        if (spell != null)
        {
            List<IPlayable> src; var g = RewindGame(RewindTreasures, out src);
            ToBoard(g.Player2, filler);
            var card = ToHand(g.Player1, spell.Id);
            var t = g.Player1.Options().OfType<PlayCardTask>().FirstOrDefault(x => x.Source == card && x.ActionTarget != null);
            Check(t != null, spell.Id + " has no target option");
            Process(g, t);
            AnswerRewind(g, g.Player1, "TIME_000tb");
            Check(g.IdEntityDic[card.Id].Zone != g.Player1.HandZone && g.Player1.Choice == null, "targeted spell was not replayed: " + g.IdEntityDic[card.Id].Zone);
            lines.Add("targeted spell " + spell.Id + " (" + spell.Name + ") rewound and replayed on its target");
        }
        else lines.Add("no targeted Rewind spell in the pool");
        var minion = PlainRewindMinion();
        foreach (var mode in new[] { "generated", "cost-modified" })
        {
            List<IPlayable> src; var g = RewindGame(RewindTreasures, out src);
            var card = ToHand(g.Player1, minion.Id);
            if (mode == "generated") card[GameTag.CREATOR] = g.Player1.Hero.Id; else card[GameTag.COST] = Math.Max(0, minion.Cost - 2);
            g.AuraUpdate();
            int cost = card.Cost, mana = g.Player1.RemainingMana;
            Process(g, PlayTask(g.Player1, card, null));
            AnswerRewind(g, g.Player1, "TIME_000tb");
            Check(g.Player1.BoardZone.Count(m => m.Card.Id == minion.Id) == 1, mode + ": board after Rewind");
            Check(g.Player1.RemainingMana == mana - cost, mode + ": paid " + (mana - g.Player1.RemainingMana) + ", expected " + cost);
            lines.Add(mode + " " + minion.Id + " at cost " + cost + " rewound (paid once)");
        }
        {
            List<IPlayable> src; var g = RewindGame(RewindTreasures, out src);
            while (g.Player1.HandZone.Count < 9) ToHand(g.Player1, filler);
            var card = ToHand(g.Player1, minion.Id);
            Check(g.Player1.HandZone.IsFull, "hand not full");
            Process(g, PlayTask(g.Player1, card, null));
            AnswerRewind(g, g.Player1, "TIME_000tb");
            Check(g.Player1.BoardZone.Count(m => m.Card.Id == minion.Id) == 1 && g.IdEntityDic[card.Id].Zone == g.Player1.BoardZone && g.Player1.Choice == null, "full hand: card " + g.IdEntityDic[card.Id].Zone + ", board " + g.Player1.BoardZone.Count(m => m.Card.Id == minion.Id) + ", hand " + g.Player1.HandZone.Count + " [" + string.Join(",", g.Player1.HandZone.Select(x => x.Card.Id).ToArray()) + "]");
            lines.Add("full hand (10 incl. the Rewind card): rewound and replayed, hand " + g.Player1.HandZone.Count);
        }
        v030Report.AppendLine("- variants: " + string.Join("; ", lines.ToArray()));
    }

    static void RewindDiscover()
    {
        var card0 = RewindCard(c => c[GameTag.DISCOVER] == 1 && !c.RequiresTarget && !c.RequiresTargetIfAvailable && c[GameTag.CHOOSE_ONE] == 0);
        if (card0 == null) { v030Report.AppendLine("- Discover Rewind: no such card in the pool"); return; }
        List<IPlayable> src; var g = RewindGame(RewindTreasures, out src);
        var card = ToHand(g.Player1, card0.Id);
        Process(g, PlayTask(g.Player1, card, null));
        for (int i = 0; i < 6 && g.Player1.Choice != null && g.Player1.Choice.ChoiceAction != ChoiceAction.REWIND; i++) AnswerFirst(g, g.Player1, "discover");
        int hand = g.Player1.HandZone.Count;
        AnswerRewind(g, g.Player1, "TIME_000tb");
        int again = 0;
        for (int i = 0; i < 6 && g.Player1.Choice != null && g.Player1.Choice.ChoiceAction != ChoiceAction.REWIND; i++) { AnswerFirst(g, g.Player1, "discover after Rewind"); again++; }
        Check(again > 0, "the replay did not offer its Discover again");
        Check(g.Player1.Choice == null && g.Rewind == null, "a choice is left open after the replay");
        Check(g.Player1.HandZone.Count == hand, "hand after the replay " + g.Player1.HandZone.Count + " vs " + hand);
        v030Report.AppendLine("- Discover Rewind " + card0.Id + " (" + card0.Name + "): Discover, Rewind, Discover again on the new timeline, no open choice.");
    }

    static void RewindLensGrant()
    {
        var random = Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Type == CardType.MINION && c[GameTag.REWIND] == 0 && !c.RequiresTarget
            && !c.RequiresTargetIfAvailable && c[GameTag.DISCOVER] == 0 && c[GameTag.CHOOSE_ONE] == 0 && c.Cost <= 5 && (c.Text ?? "").IndexOf("random", StringComparison.OrdinalIgnoreCase) >= 0
            && c[GameTag.BATTLECRY] == 1).OrderBy(c => c.Id, StringComparer.Ordinal).First();
        List<IPlayable> src; var g = RewindGame(RewindTreasures, out src);
        var card = ToHand(g.Player1, random.Id);
        ((Entity)card).NativeTags[GameTag.REWIND] = 1;
        Process(g, PlayTask(g.Player1, card, null));
        for (int i = 0; i < 4 && g.Player1.Choice != null && g.Player1.Choice.ChoiceAction != ChoiceAction.REWIND; i++) AnswerFirst(g, g.Player1, "answer");
        AnswerRewind(g, g.Player1, "TIME_000tb");
        for (int i = 0; i < 4 && g.Player1.Choice != null; i++) AnswerFirst(g, g.Player1, "answer after Rewind");
        Check(g.Player1.BoardZone.Count(m => m.Card.Id == random.Id) == 1, "granted Rewind: board");
        v030Report.AppendLine("- Chromie's Rewind Lens grant on " + random.Id + " (" + random.Name + "): native Rewind offered and replayed beside treasures.");
    }

    static void RewindAi()
    {
        var rewind = PlainRewindMinion();
        var g = OpeningGame(1);
        registry.AddPassiveSources(g.Player2, RewindTreasures, false);
        AnswerMulligans(g);
        Process(g, EndTurnTask.Any(g.Player1));
        Mana(g.Player2, 10);
        var card = ToHand(g.Player2, rewind.Id);
        Process(g, PlayTask(g.Player2, card, null));
        AnswerRewind(g, g.Player2, "TIME_000ta");
        Check(g.IdEntityDic[card.Id].Zone == g.Player2.BoardZone && g.Player2.Choice == null, "AI Rewind did not resolve");
    }

    // ---- 0.30 active treasure playability ------------------------------------------------------------------------------

    /// <summary>A board where every active treasure has what it may legitimately need: 10 mana, two enemy and two friendly
    /// minions, a weapon-free hero, cards in deck. The treasure comes into a hand that is otherwise full (10 cards with it).</summary>
    static Game ActiveTable(out Controller me)
    {
        var g = OpeningGame(1);
        AnswerMulligans(g);
        me = g.Player1;
        Mana(me, 10);
        ToBoard(g.Player2, filler); ToBoard(g.Player2, filler);
        ToBoard(me, filler); ToBoard(me, filler);
        return g;
    }

    static List<ContentEntry> PlayableActives()
    {
        return registry.Entries.Where(e => e.Kind == "Active" && registry.IsPlayable(e.Id)).OrderBy(e => e.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>A treasure whose cost exceeds 10 by its own rule (Book of the Dead: (14), (1) less per minion that died this
    /// game) is made affordable through that rule: dead minions in the graveyard. False when nothing applies.</summary>
    static bool Affordable(Controller me, IPlayable card)
    {
        if (card.Cost <= me.RemainingMana) return true;
        if (!(card.Card.Power != null && card.Card.Power.Aura is SabberStoneCore.Auras.AdaptiveCostEffect)) return false;
        for (int i = 0; i < 14 && card.Cost > me.RemainingMana; i++) { Create(me.Opponent, filler, me.Opponent.GraveyardZone); me.Game.AuraUpdate(); }
        return card.Cost <= me.RemainingMana;
    }

    static bool Offered(Controller me, IPlayable card) { return me.Options().OfType<PlayCardTask>().Any(t => t.Source == card); }

    static void ActiveFullHand()
    {
        var refused = new List<string>();
        int ok = 0;
        foreach (var e in PlayableActives())
        {
            Controller me; var g = ActiveTable(out me);
            while (me.HandZone.Count < 9) ToHand(me, filler);
            var card = ToHand(me, e.Id);
            Check(me.HandZone.IsFull, "hand not full");
            if (Offered(me, card)) ok++;
            else if (Affordable(me, card) && Offered(me, card)) ok++;
            else refused.Add(e.Id + " (" + Name(e.Id) + ") cost " + card.Cost);
        }
        v030Report.AppendLine("## Active treasures with a full hand (10 cards incl. the treasure)").AppendLine().AppendLine("playable " + ok + ", refused " + refused.Count + (refused.Count == 0 ? "" : ": " + string.Join("; ", refused.ToArray()))).AppendLine();
        Check(refused.Count == 0, refused.Count + " active treasures cannot be played from a full hand: " + string.Join("; ", refused.Take(8).ToArray()));
    }

    static void ActivePlayabilityPaths()
    {
        var problems = new List<string>();
        int checkedCount = 0;
        foreach (var e in PlayableActives())
        {
            // drawn naturally from the deck
            Controller me; var g = ActiveTable(out me);
            var inDeck = Create(me, e.Id, me.DeckZone);
            Generic.Draw(me, inDeck);
            if (inDeck.Zone != me.HandZone) { problems.Add(e.Id + " draw: zone " + inDeck.Zone); continue; }
            Affordable(me, inDeck);   // e.g. Book of the Dead (14): its own rule
            if (!Offered(me, inDeck)) problems.Add(e.Id + " (" + Name(e.Id) + ") drawn from the deck: not playable");
            // cost reduced to 0 (an aura / discount): still playable, the engine charges the reduced cost
            g = ActiveTable(out me);
            var cheap = ToHand(me, e.Id);
            cheap[GameTag.COST] = 0;
            Mana(me, 0);
            if (!Offered(me, cheap)) problems.Add(e.Id + " at cost 0 with 0 mana: not playable");
            // not enough mana: correctly refused (the state the client shows without glow)
            g = ActiveTable(out me);
            var dear = ToHand(me, e.Id);
            Mana(me, 0);
            if (dear.Cost > 0 && Offered(me, dear)) problems.Add(e.Id + " offered without mana");
            checkedCount++;
        }
        v030Report.AppendLine("- playability paths (drawn from deck, cost 0, no mana): " + checkedCount + " actives, problems " + problems.Count + (problems.Count == 0 ? "" : ": " + string.Join("; ", problems.ToArray())));
        Check(problems.Count == 0, string.Join("; ", problems.Take(8).ToArray()));
    }

    /// <summary>Every active treasure resolves through the engine's own play and choice flow (choices answered with their first
    /// option, targets: the first legal one). Afterwards the game must still be snapshottable and restorable: an active that
    /// leaves a match-long trigger behind would otherwise block every later Rewind of the match.</summary>
    static void ActiveResolveThenSnapshot()
    {
        var problems = new List<string>();
        int resolved = 0;
        foreach (var e in PlayableActives())
        {
            Controller me; var g = ActiveTable(out me);
            for (int i = 0; i < 3; i++) Create(me, filler, me.DeckZone);
            var card = ToHand(me, e.Id);
            Affordable(me, card);
            var task = me.Options().OfType<PlayCardTask>().FirstOrDefault(t => t.Source == card);
            if (task == null) { problems.Add(e.Id + " not playable on the test table"); continue; }
            try
            {
                if (!g.Process(task)) { problems.Add(e.Id + " refused by the engine"); continue; }
                for (int i = 0; i < 8 && g.State == State.RUNNING; i++)
                {
                    var d = g.GetPendingDecisions().FirstOrDefault(x => x.ControllerId == me.Id && x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
                    if (d == null || d.Options.Count == 0) break;
                    string error;
                    if (!g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, d.Options.Take(Math.Max(1, d.MinSelections)).Select(o => o.OptionId).ToArray()), out error))
                    { problems.Add(e.Id + " choice: " + error); break; }
                }
                if (card.Zone == me.HandZone) { problems.Add(e.Id + " still in hand after play"); continue; }
                resolved++;
                var bytes = g.SaveSnapshot();
                Game.LoadSnapshot(bytes);
            }
            catch (Exception x) { problems.Add(e.Id + " (" + Name(e.Id) + "): " + x.GetBaseException().Message); }
        }
        v030Report.AppendLine("- every active resolved then snapshotted + restored: resolved " + resolved + ", problems " + problems.Count + (problems.Count == 0 ? "" : ": " + string.Join("; ", problems.ToArray())));
        Console.WriteLine("  actives: resolved " + resolved + ", problems " + problems.Count);
        foreach (var p in problems) Console.WriteLine("    " + p);
        Check(problems.Count == 0, problems.Count + " problems: " + string.Join("; ", problems.Take(6).ToArray()));
    }

    /// <summary>Save/load: a run whose deck holds an active treasure, saved, reloaded, prepared: the engine card is in the
    /// match deck and playable once drawn (full hand included).</summary>
    static void ActiveAfterSaveLoad()
    {
        string folder = Work("v030-active-save");
        var m = ReadyRun(folder, 3030);
        string active = "PVPDR_Brann_T3";   // Elise's Field Workshop, the reported card
        m.Current.ActiveTreasures.Add(active);
        new SaveStore(folder).Save(m.Current);
        var again = Reopen(folder);
        again.LoadCurrent();
        Check(again.Current != null && again.Current.ActiveTreasures.Contains(active), "the reloaded run lost the treasure");
        var setup = again.PrepareMatch();
        Check(setup.PlayerDeck.Contains(active), "match deck has no " + active);
        var g = GameFor(setup);
        var me = g.Player1;
        var e = me.DeckZone.Concat(me.HandZone).First(x => x.Card.Id == active);
        if (e.Zone != me.HandZone) Generic.Draw(me, e);
        while (me.HandZone.Count < 10) ToHand(me, filler);
        Mana(me, 10);
        Check(Offered(me, e), active + " not playable after save/load (full hand)");
        v030Report.AppendLine("- save/load: " + active + " (" + Name(active) + ") reloaded with the run, in the match deck, playable from a full hand.");
    }

    // ---- 0.30 Signature Treasure presentation ----------------------------------------------------------------------------

    /// <summary>History on (as in the client): each entity's own CONTROLLER tag must be its owner, and every SHOW/FULL row the
    /// engine writes for it must say so. Before 0.30, DuelsUpgradeHooks.BeforeFromCard gave Spellburst cards and improving
    /// cards a plain tag dictionary and those entities kept CONTROLLER 0 (client: card never placed in the hand).</summary>
    static int OwnerInRows(Game g, int mark, int id)
    {
        foreach (var e in g.PowerHistory.Full.Skip(mark))
        {
            SabberStoneCore.Kettle.PowerHistoryEntity ent = null;
            var full = e as SabberStoneCore.Kettle.PowerHistoryFullEntity; if (full != null) ent = full.Entity;
            var show = e as SabberStoneCore.Kettle.PowerHistoryShowEntity; if (show != null) ent = show.Entity;
            if (ent == null || ent.Id != id) continue;
            int c; if (!ent.Tags.TryGetValue(GameTag.CONTROLLER, out c) || c <= 0) return c;
        }
        return -1;   // every row correct (or none)
    }

    static void SignatureOwnerTags()
    {
        var ids = registry.Entries.Where(e => e.Kind == "Signature").Select(e => e.Id)
            .Concat(new[] { "PVPDR_YOP_MageT3", "PVPDR_DMF_Priestt2" }).Distinct().Where(id => { try { return Cards.FromId(id) != null; } catch (Exception) { return false; } })
            .OrderBy(x => x, StringComparer.Ordinal).ToList();
        var bad = new List<string>();
        foreach (var id in ids)
        {
            var g = OpeningGame(1);
            AnswerMulligans(g);
            int mark = g.PowerHistory.Full.Count;
            var inDeck = Create(g.Player1, id, g.Player1.DeckZone);
            var inHand = ToHand(g.Player1, id);
            Generic.Draw(g.Player1, inDeck);
            foreach (var e in new[] { inDeck, inHand })
            {
                if (e[GameTag.CONTROLLER] != g.Player1.PlayerId) bad.Add(id + " #" + e.Id + " entity CONTROLLER " + e[GameTag.CONTROLLER]);
                int row = OwnerInRows(g, mark, e.Id);
                if (row != -1) bad.Add(id + " #" + e.Id + " history row CONTROLLER " + row);
            }
        }
        v030Report.AppendLine("## Signature Treasure presentation").AppendLine().AppendLine("- " + ids.Count + " Signature Treasures created in deck and hand and drawn (History on): owner tag and every SHOW/FULL row correct; problems " + bad.Count + (bad.Count == 0 ? "" : ": " + string.Join("; ", bad.ToArray())));
        Check(bad.Count == 0, bad.Count + " wrong owners: " + string.Join("; ", bad.Take(6).ToArray()));
    }

    /// <summary>The faithful start: Embercaster and Droplet of Insanity in the real opening hand of a Duels match configured by
    /// MatchConfigurator (History on, mulligan on), then the mulligan keeps it, turns pass, and it is drawn later.</summary>
    static void SignatureOpeningHandAndTurns()
    {
        foreach (var hero in new[] { new { Hero = "PVPDR_Hero_Mozaki", Power = "PVPDR_SCH_Magep3", Treasure = "PVPDR_YOP_MageT3" }, new { Hero = "PVPDR_Hero_Illucia", Power = (string)null, Treasure = "PVPDR_DMF_Priestt2" } })
        {
            string power = hero.Power ?? catalog.Heroes.First(h => h.HeroCardId == hero.Hero).Powers.First();
            bool seen = false;
            for (int seed = 1; seed < 300 && !seen; seed++)
            {
                var setup = new MatchSetup { RunId = "v030", MatchNumber = 1, Seed = seed, PlayerHeroCardId = hero.Hero, PlayerHeroPowerId = power, PlayerHealth = 30,
                    PlayerDeck = Enumerable.Repeat(filler, 15).Concat(new[] { hero.Treasure }).ToList(), PlayerPassives = new List<string>(), PlayerWins = 4,
                    Opponent = new OpponentSetup { HeroCardId = "PVPDR_Hero_Sai", Class = "DEATHKNIGHT", Name = "t", Health = 30, Deck = Enumerable.Repeat(filler, 15).ToList() } };
                var config = new GameConfig { FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = true, SkipMulligan = false, History = true, Logging = false };
                MatchConfigurator.Apply(config, setup, catalog);
                config.RandomSeed = seed;
                var g = new Game(config);
                g.StartGame();
                var t = g.Player1.HandZone.FirstOrDefault(x => x.Card.Id == hero.Treasure);
                if (t == null) continue;
                seen = true;
                Check(t[GameTag.CONTROLLER] == g.Player1.PlayerId, hero.Treasure + " in the opening hand: CONTROLLER " + t[GameTag.CONTROLLER]);
                Check(OwnerInRows(g, 0, t.Id) == -1, hero.Treasure + " opening SHOW/FULL row without owner");
                Check(g.Player1.Choice != null && g.Player1.Choice.Choices.Contains(t.Id), hero.Treasure + " not offered in the mulligan");
                foreach (var p in new[] { g.Player1, g.Player2 })   // keep every offered card (the engine's list = cards kept)
                    if (p.MulliganState == Mulligan.INPUT) Process(g, ChooseTask.Mulligan(p, p.Choice.Choices.ToList()));
                if (g.Step == Step.BEGIN_MULLIGAN) g.MainBegin();
                Check(t.Zone == g.Player1.HandZone, hero.Treasure + " left the hand at the mulligan (kept)");
                for (int i = 0; i < 4; i++) Process(g, EndTurnTask.Any(g.CurrentPlayer));
                Check(t.Zone == g.Player1.HandZone && t[GameTag.CONTROLLER] == g.Player1.PlayerId, hero.Treasure + " after 4 turns: " + t.Zone + " controller " + t[GameTag.CONTROLLER]);
                v030Report.AppendLine("- " + hero.Treasure + " (" + Name(hero.Treasure) + "): opening hand seed " + seed + ", offered and kept in the mulligan, owner correct in every row, still in hand after 4 turns.");
            }
            Check(seen, hero.Treasure + " never reached an opening hand");
        }
    }

    /// <summary>An "(Improves during run)" card generated mid-match (the TryValue path of BeforeFromCard).</summary>
    static void ImprovingGeneratedOwner()
    {
        var improving = registry.Entries.Where(e => e.ImprovesDuringRun).Select(e => e.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Check(improving.Count > 0, "no improving cards");
        var g = OpeningGame(1);
        AnswerMulligans(g);
        DuelsUpgradeHooks.Apply(g, registry.Upgrades, 8, 8);
        int mark = g.PowerHistory.Full.Count, stamped = 0;
        var bad = new List<string>();
        foreach (var id in improving)
        {
            var e = ToHand(g.Player1, id);
            if (e[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0) stamped++;
            if (e[GameTag.CONTROLLER] != g.Player1.PlayerId) bad.Add(id + " CONTROLLER " + e[GameTag.CONTROLLER]);
            if (OwnerInRows(g, mark, e.Id) != -1) bad.Add(id + " history row without owner");
        }
        v030Report.AppendLine("- improving cards generated after the run values were set: " + improving.Count + " (stamped " + stamped + "), wrong owners " + bad.Count);
        Check(stamped > 0, "no improving card was stamped (the hook path was not exercised)");
        Check(bad.Count == 0, string.Join("; ", bad.Take(6).ToArray()));
    }

    static void SignatureRewindReset()
    {
        List<IPlayable> src; var g = RewindGame(RewindTreasures, out src);
        var a = ToHand(g.Player1, "PVPDR_YOP_MageT3");
        var b = ToHand(g.Player1, "PVPDR_DMF_Priestt2");
        var card = ToHand(g.Player1, PlainRewindMinion().Id);
        int mark = g.PowerHistory.Full.Count;
        Process(g, PlayTask(g.Player1, card, null));
        AnswerRewind(g, g.Player1, "TIME_000tb");
        int resets = 0;
        foreach (var e in g.PowerHistory.Full.Skip(mark).OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>())
        {
            if (e.Entity.Id != a.Id && e.Entity.Id != b.Id) continue;
            int c; Check(e.Entity.Tags.TryGetValue(GameTag.CONTROLLER, out c) && c == g.Player1.PlayerId, "reset FULL of #" + e.Entity.Id + " CONTROLLER " + c);
            resets++;
        }
        Check(resets >= 2, "the reset re-sent " + resets + " of the 2 treasures");
        Check(g.Player1.HandZone.Any(x => x.Id == a.Id) && g.Player1.HandZone.Any(x => x.Id == b.Id), "treasures not in hand after the Rewind");
        v030Report.AppendLine("- Rewind GAME_RESET: Embercaster and Droplet of Insanity re-sent with the player as CONTROLLER (0.29.3 sent 0: the cards vanished after a Rewind).");
    }

    // ---- 0.30 Assemble treasures: the whole flow, played ---------------------------------------------------------------

    static readonly List<string> assembleLines = new List<string>();

    /// <summary>A treasure game with Power History on (as in the client).</summary>
    static Game HG() { bool was = HistoryGames; HistoryGames = true; try { return TG(); } finally { HistoryGames = was; } }

    static List<IPlayable> AssembledIn(Controller p) { return p.HandZone.Where(x => x[AssembleRules.FirstHalf] != 0).ToList(); }

    /// <summary>Plays an Assembled hand card (first legal play), answers every choice; returns the board minion.</summary>
    static Minion PlayBuilt(Game g, IPlayable built)
    {
        var p = built.Controller; Mana(p, 10);
        var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == built);
        Check(option != null, "the Assembled " + built.Card.Id + " cannot be played (cost " + built.Cost + ", board " + p.BoardZone.Count + ")");
        Process(g, option);
        AnswerAll(g);
        var m = p.BoardZone.FirstOrDefault(x => x.Id == built.Id);
        Check(m != null, "the Assembled " + built.Card.Id + " is not on the board after its play: " + built.Zone);
        return m;
    }

    static string Halves(IPlayable e) { return e.Card.Id + "[" + e.Card[AssembleRules.FirstHalf] + "/" + e.Card[AssembleRules.SecondHalf] + "]"; }

    static void RestoreKeepsAssembled(Game g, Controller p)
    {
        var before = AssembledIn(p).Select(x => x.Id + ":" + x.Card.Text + ":" + x.Cost).OrderBy(x => x).ToList();
        var copy = Game.LoadSnapshot(g.SaveSnapshot());
        var cp = copy.Player1.Id == p.Id ? copy.Player1 : copy.Player2;
        var after = AssembledIn(cp).Select(x => x.Id + ":" + x.Card.Text + ":" + x.Cost).OrderBy(x => x).ToList();
        Check(before.SequenceEqual(after), "a snapshot/restore changed the Assembled hand cards: " + string.Join("|", before.ToArray()) + " -> " + string.Join("|", after.ToArray()));
    }

    static void AssembleTitanforgePlayed()
    {
        var g = HG(); var p = g.Player1; Mana(p, 10);
        var t = ToHand(p, AHost("TLV-DUELS-ACTIVE-V2-21"));
        APlay(g, t);
        var built = AssembledIn(p);
        Check(built.Count == 1, "Assembled cards " + built.Count);
        var b = built[0];
        Check(b.Card[AssembleRules.FirstHalf] != 0 && b.Card[AssembleRules.SecondHalf] != 0, "no chosen halves on " + b.Card.Id);
        Check(b[GameTag.CONTROLLER] == p.PlayerId, "owner tag " + b[GameTag.CONTROLLER]);
        Check(b.Cost == b.Card.Cost, "cost " + b.Cost + " / " + b.Card.Cost);
        RestoreKeepsAssembled(g, p);
        int enchants = b.AppliedEnchantments == null ? 0 : b.AppliedEnchantments.Count(e => e.Card.Id == CustomActiveTreasures.TitanforgeEnchant);
        Check(enchants == 1, "Titanforge enchantments " + enchants);
        var m = PlayBuilt(g, b);
        Check(m.AttackDamage == m.Card.ATK + 2 && m.Health == m.Card.Health + 2 && m.HasTaunt, "on the board " + m.AttackDamage + "/" + m.Health + " taunt " + m.HasTaunt + " (card " + m.Card.ATK + "/" + m.Card.Health + ")");
        Check(m.Card[AssembleRules.FirstHalf] == b.Card[AssembleRules.FirstHalf] && m.Card[AssembleRules.SecondHalf] == b.Card[AssembleRules.SecondHalf], "halves changed on the board");
        Check(m.AppliedEnchantments.Count(e => e.Card.Id == CustomActiveTreasures.TitanforgeEnchant) == 1, "Titanforge enchantment doubled or lost on the board");
        Check(!g.GetPendingDecisions().Any(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options), "a decision is left open");
        assembleLines.Add("Titanforge Blueprint: native Assemble choice -> " + Halves(m) + " \"" + (m.Card.Text ?? "").Replace("\n", " ") + "\", in hand at its own cost with one +2/+2 Taunt enchantment, unchanged by snapshot/restore, played: " + m.AttackDamage + "/" + m.Health + " Taunt, halves kept");
    }

    static void AssembleSplicingPlayed()
    {
        var g = HG(); var p = g.Player1; Mana(p, 10);
        var t = ToHand(p, AHost("TLV-DUELS-ACTIVE-V2-23"));
        APlay(g, t);
        var built = AssembledIn(p);
        Check(built.Count == 2, "Assembled cards " + built.Count);
        Check(built[0].Card.Text != built[1].Card.Text, "same ability twice");
        Check(built.All(x => x[GameTag.CONTROLLER] == p.PlayerId), "owner tag");
        RestoreKeepsAssembled(g, p);
        var a = PlayBuilt(g, built[0]); var b = PlayBuilt(g, built[1]);
        Check(a.Card[AssembleRules.FirstHalf] != 0 && b.Card[AssembleRules.FirstHalf] != 0, "a played copy lost its Assembled halves");
        assembleLines.Add("Forbidden Splicing: " + Halves(a) + " and " + Halves(b) + " (different abilities), both (2) less, both played as Assembled minions");
    }

    static void AssemblePerfectMutationPlayed()
    {
        var g = HG(); var p = g.Player1;
        ApplyPassive(g, Host("TLV-DUELS-PASSIVE-40"));
        Mana(p, 10);
        var t = ToHand(p, AHost("TLV-DUELS-ACTIVE-V2-21"));   // an active treasure's Assemble also counts
        APlay(g, t);
        var b = AssembledIn(p).Single();
        var bonus = new[] { GameTag.RUSH, GameTag.LIFESTEAL, GameTag.DIVINE_SHIELD }.Where(k => b[k] > 0 && b.Card[k] == 0).ToList();
        Check(bonus.Count == 1, "Perfect Mutation bonuses on the hand card: " + bonus.Count);
        var m = PlayBuilt(g, b);
        bool kept = bonus[0] == GameTag.DIVINE_SHIELD ? m.HasDivineShield : m[bonus[0]] > 0;
        Check(kept, "the " + bonus[0] + " bonus was lost when the minion was played");
        assembleLines.Add("Perfect Mutation + Titanforge: one bonus (" + bonus[0] + ") on the Assembled hand card, still on the minion after it is played");
    }

    static void AssembleFleshArchitectRepeated()
    {
        var g = HG(); var p = g.Player1;
        ApplyPassive(g, Host("TLV-DUELS-PASSIVE-41"));
        int made = 0;
        for (int turn = 0; turn < 3; turn++)
        {
            int before = AssembledIn(p).Count;
            EndTurn(g); EndTurn(g); AnswerAll(g);
            var now = AssembledIn(p);
            Check(now.Count == before + 1, "turn " + turn + ": Assembled in hand " + before + " -> " + now.Count + " (exactly one per turn start)");
            var fresh = now.Last();
            Check(fresh.Cost == Math.Max(0, fresh.Card.Cost - 2), "turn " + turn + ": not (2) less");
            made++;
        }
        // full hand: no Assemble, no open decision
        while (p.HandZone.Count < 10) ToHand(p, filler);
        EndTurn(g); EndTurn(g);
        Check(!g.GetPendingDecisions().Any(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options), "full hand: an Assemble decision is left open");
        Check(p.HandZone.Count == 10, "full hand: " + p.HandZone.Count);
        var any = AssembledIn(p).First();
        RestoreKeepsAssembled(g, p);
        var m = PlayBuilt(g, any);
        assembleLines.Add("Flesh Architect: one Assembled minion at each of 3 turn starts, each (2) less; full hand: none and no open choice; one played as " + Halves(m));
    }

    static void AssembleInteractions()
    {
        // Double Incarnation copy, Sculptor's Mark Rush, Whispers Beneath x4 on an Assembled minion, full board
        var g = HG(); var p = g.Player1;
        ApplyPassive(g, Host("TLV-DUELS-PASSIVE-38"));
        ApplyPassive(g, "PVPDR_Toki_T2");   // Sculptor's Mark
        Mana(p, 10);
        APlay(g, ToHand(p, AHost("TLV-DUELS-ACTIVE-V2-21")));
        var b = AssembledIn(p).Single();
        var m = PlayBuilt(g, b);
        Check(m[GameTag.RUSH] > 0, "Sculptor's Mark: no Rush");
        var copies = p.BoardZone.Where(x => x != m && x.Card.Id == m.Card.Id).ToList();
        Check(copies.Count == 1, "Double Incarnation copies " + copies.Count);
        Check(copies[0].Card[AssembleRules.FirstHalf] == m.Card[AssembleRules.FirstHalf] && copies[0].Card[AssembleRules.SecondHalf] == m.Card[AssembleRules.SecondHalf], "the copy lost the Assembled halves");
        Check(copies[0].AttackDamage == m.AttackDamage && copies[0].Health == m.Health, "the copy has other stats");
        var w = ToHand(p, AHost("TLV-DUELS-ACTIVE-V2-22"));
        APlay(g, w, m);
        m.Destroy(); g.DeathProcessingAndAuraUpdate();
        int tentacles = p.BoardZone.Count(x => x.Card.Id == CustomActiveTreasures.Tentacle);
        Check(tentacles == 4, "Whispers Beneath on an Assembled minion: " + tentacles + " Tentacles");
        // full board: an Assembled hand card waits (not playable), plays after a slot frees
        Mana(p, 10);
        APlay(g, ToHand(p, AHost("TLV-DUELS-ACTIVE-V2-21")));
        var waiting = AssembledIn(p).Single();
        while (p.BoardZone.Count < 7) ToBoard(p, filler);
        Check(!p.Options().OfType<PlayCardTask>().Any(o => o.Source == waiting), "playable on a full board");
        p.BoardZone.First(x => x.Card.Id == filler).Destroy(); g.DeathProcessingAndAuraUpdate();
        PlayBuilt(g, waiting);
        assembleLines.Add("interactions: Sculptor's Mark Rush, Double Incarnation copy keeps the halves and stats, Whispers Beneath summons 4 for an Assembled minion, full board waits then plays");
    }

    static void AssembleAiSide()
    {
        var g = HG(); var p = g.Player1; var o = g.Player2;
        registry.ApplyPassivesNow(o, new[] { Host("TLV-DUELS-PASSIVE-41") }, false);
        int before = AssembledIn(o).Count;
        EndTurn(g);   // the opponent's turn starts: its Flesh Architect Assembles
        Check(g.CurrentPlayer == o, "not the opponent's turn");
        bool decided = g.GetPendingDecisions().Any(x => x.ControllerId == o.Id && x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
        AnswerAll(g);
        var built = AssembledIn(o);
        Check(built.Count == before + 1 && built.All(x => x.Controller == o && x[GameTag.CONTROLLER] == o.PlayerId), "opponent Assembled cards " + built.Count + " (before " + before + ")");
        var m = PlayBuilt(g, built.Last());
        assembleLines.Add("AI side: the opponent's Flesh Architect Assembles at its turn start (" + (decided ? "decision answered" : "the engine resolved the opponent's pick itself") + "), the card is the opponent's, played as " + Halves(m));
    }

    static void AssembleReport()
    {
        v030Report.AppendLine("## Assemble treasures (played end to end, History on)").AppendLine();
        foreach (var l in assembleLines) v030Report.AppendLine("- " + l);
        v030Report.AppendLine();
    }

    // ---- 0.30 build-aware virtual opponents ---------------------------------------------------------------------------

    const string MagneticMines = "PVPDR_YOP_WarriorP1", NoGuts = "PVPDR_SCH_Warriorp1", Scrapmetal = "PVPDR_YOP_WarriorT1";

    static VirtualRun BuildFor(string cls, string arch, int seed, bool synergy)
    {
        var b = oppMm.Builder;
        var saved = b.Synergy;
        if (!synergy) b.Synergy = null;
        try
        {
            var player = oppMm.Population.Players[seed % oppMm.Population.Players.Count];
            return b.Build(player, oppMm.Settings.Mode, DuelsRandom.For(30300 + seed, "v030-build", seed), cls, arch);
        }
        finally { b.Synergy = saved; }
    }

    static BuildCombo ScoreOf(VirtualRun r)
    {
        return oppGen.BuildModel.Score(r.HeroPowerId, r.SignatureTreasure, r.Archetype, r.Archetype == null ? new List<string>() : r.Archetype.KeyCards.Where(k => pool.Get(k) != null).ToList());
    }

    static double BestPossible(VirtualRun r)
    {
        var hero = catalog.Heroes.FirstOrDefault(h => h.HeroCardId == r.HeroCardId);
        if (hero == null) return 0;
        var eligible = new HashSet<string>(pool.EligibleSingles(new[] { r.Class }).Select(c => c.Id), StringComparer.Ordinal);
        var archs = oppMm.Builder.Archetypes.Where(a => a.Class == r.Class && a.KeyCards.Count(eligible.Contains) >= 3).ToList();
        double best = 0;
        foreach (var a in archs)
            foreach (var hp in hero.Powers.Where(registry.IsPlayable))
                foreach (var sig in hero.Treasures.Where(registry.IsPlayable))
                    best = Math.Max(best, oppGen.BuildModel.Score(hp, sig, a, a.KeyCards.Where(eligible.Contains).ToList()).Score);
        return best;
    }

    static int Count(VirtualRun r, string tag) { return r.Deck.Count(id => oppGen.BuildModel.Enables(id, tag)); }

    static string Brief(VirtualRun r, BuildCombo c)
    {
        return (r.Archetype == null ? "-" : r.Archetype.Name) + " | HP " + Name(r.HeroPowerId) + " | SIG " + Name(r.SignatureTreasure) + " | " + c.Level + " " + c.Score.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
            + " | armor " + Count(r, "armor") + ", bomb " + Count(r, "bomb") + ", weapon " + Count(r, "weapon") + (c.Warnings.Count > 0 ? " | ! " + string.Join("; ", c.Warnings.ToArray()) : "");
    }

    static void BuildProfiles()
    {
        OppSetup("Standard");
        try
        {
            Check(oppGen.BuildModel != null, "no build model (Hybrid Buckets unavailable?)");
            var m = oppGen.BuildModel;
            var heroes = catalog.Heroes.Where(h => registry.IsPlayable(h.HeroCardId)).ToList();
            int hp = 0, sig = 0;
            var doc = new StringBuilder();
            doc.AppendLine("# Build compatibility profiles (Duels 0.30)").AppendLine()
               .AppendLine("Generated by the headless suite (tests\\V030Tests.cs) from the installed data. Tags are Hybrid Bucket archetype ids;")
               .AppendLine("the source of each tag is given: engine (task tree, keyword tags, engine mechanics) > curated signal (archetypes.json) > text.")
               .AppendLine("'needs' = activator read from the effect's condition. 'script effect' = a Duels script callback the engine walk cannot read.").AppendLine();
            foreach (var h in heroes.OrderBy(h => h.Name, StringComparer.Ordinal))
            {
                doc.AppendLine("## " + h.Name + " (" + string.Join("/", EnginePool.HeroClasses(catalog.Card(h.HeroCardId)).ToArray()) + ")").AppendLine();
                foreach (var id in h.Powers.Where(registry.IsPlayable)) { doc.AppendLine("- Hero Power " + BuildInspector.Line(m.Profile(id, "HeroPower"))); hp++; }
                foreach (var id in h.Treasures.Where(registry.IsPlayable)) { doc.AppendLine("- Signature " + BuildInspector.Line(m.Profile(id, "Signature"))); sig++; }
                doc.AppendLine();
            }
            var arch = oppMm.Builder.Archetypes;
            foreach (var a in arch) m.Archetype(a, a.KeyCards.Where(k => pool.Get(k) != null).ToList());
            doc.AppendLine("## Archetype profiles: " + m.ArchetypeProfileCount + " of " + arch.Count + " research archetypes (tags from their Duels-legal key cards)");
            File.WriteAllText(Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "build-synergy-profiles.md"), doc.ToString());
            var mines = m.Profile(MagneticMines, "HeroPower");
            Check(mines.Requires.Contains("armor") && mines.Of("bomb") >= 0.9, "Magnetic Mines profile: " + BuildInspector.Line(mines));
            var scrap = m.Profile(Scrapmetal, "Signature");
            Check(scrap.Of("armor") >= 0.9 && scrap.Of("bomb") >= 0.9, "Scrapmetal Demolitionist profile: " + BuildInspector.Line(scrap));
            v030Report.AppendLine("## Build compatibility model").AppendLine().AppendLine("- profiles: " + hp + " Hero Powers, " + sig + " Signature Treasures (playable heroes), " + m.ArchetypeProfileCount + " archetypes; full list docs\\build-synergy-profiles.md")
                .AppendLine("- " + BuildInspector.Line(mines)).AppendLine("- " + BuildInspector.Line(scrap)).AppendLine();
            buildCounts = new[] { hp, sig, m.ArchetypeProfileCount };
        }
        finally { OppTeardown(); }
    }
    static int[] buildCounts;

    static void BuildsWarrior()
    {
        OppSetup("Standard");
        try
        {
            var before = new List<string>(); var after = new List<string>();
            int lowBefore = 0, lowAfter = 0, minesBefore = 0, minesAfter = 0, minesNoArmorBefore = 0;
            var hps = new HashSet<string>(); var archs = new HashSet<string>();
            string bombBefore = null, bombAfter = null, armorBefore = null, armorAfter = null;
            for (int seed = 0; seed < 24; seed++)
            {
                var b0 = BuildFor("WARRIOR", null, seed, false); var c0 = ScoreOf(b0);
                var b1 = BuildFor("WARRIOR", null, seed, true); var c1 = b1.Build.Chosen;
                if (c0.Level == "LOW") lowBefore++;
                if (c1.Level == "LOW") lowAfter++;
                if (b0.HeroPowerId == MagneticMines) { minesBefore++; if (Count(b0, "armor") < 3) minesNoArmorBefore++; if (bombBefore == null || Count(b0, "armor") < 3) bombBefore = Brief(b0, c0); }
                if (b1.HeroPowerId == MagneticMines)
                {
                    minesAfter++;
                    Check(Count(b1, "armor") >= 3, "Bomb build without an Armor engine: " + Brief(b1, c1));
                    Check(c1.Level != "LOW", "Bomb build rated LOW: " + Brief(b1, c1));
                    if (bombAfter == null) bombAfter = Brief(b1, c1) + "\n" + b1.Build.Considered.FirstOrDefault();
                }
                if (b0.Archetype != null && b0.Archetype.Name.Contains("Armor") && armorBefore == null) armorBefore = Brief(b0, c0);
                if (b1.Archetype != null && (b1.Archetype.Name.Contains("Armor") || b1.Build.MainPackage.Contains("armor")) && armorAfter == null) armorAfter = Brief(b1, c1);
                Check(b1.StartingDeck.Count == DuelsRules.Default().StartingDeckSize && b1.StartingDeck.Distinct().Count() == b1.StartingDeck.Count, "illegal deck size/duplicates");
                var legal = new HashSet<string>(pool.EligibleSingles(b1.HeroClasses).Select(c => c.Id), StringComparer.Ordinal);
                Check(b1.StartingDeck.All(legal.Contains), "deck has cards outside the Duels pool: " + string.Join(",", b1.StartingDeck.Where(id => !legal.Contains(id)).ToArray()));
                hps.Add(b1.HeroPowerId); archs.Add(b1.Archetype == null ? "-" : b1.Archetype.Id);
                before.Add(Brief(b0, c0)); after.Add(Brief(b1, c1));
            }
            Check(lowAfter <= lowBefore, "more LOW builds after (" + lowAfter + ") than before (" + lowBefore + ")");
            Check(hps.Count >= 2 && archs.Count >= 3, "too little variety: " + hps.Count + " Hero Powers, " + archs.Count + " archetypes");
            v030Report.AppendLine("## Warrior (Rattlegore), 24 seeded builds, before (0.29) vs after (0.30)").AppendLine()
                .AppendLine("- LOW compatibility: before " + lowBefore + ", after " + lowAfter + "; Magnetic Mines builds: before " + minesBefore + " (" + minesNoArmorBefore + " with fewer than 3 Armor cards), after " + minesAfter + " (all with an Armor engine)")
                .AppendLine("- variety after: " + hps.Count + " Hero Powers, " + archs.Count + " archetypes")
                .AppendLine("- Bomb Warrior before: " + (bombBefore ?? "(none in these seeds)"))
                .AppendLine("- Bomb Warrior after: " + (bombAfter ?? "(none in these seeds)"))
                .AppendLine("- Armor Warrior before: " + (armorBefore ?? "-"))
                .AppendLine("- Armor Warrior after: " + (armorAfter ?? "-")).AppendLine();
            v030Report.AppendLine("<details><summary>all 24 Warrior builds</summary>").AppendLine();
            for (int i = 0; i < before.Count; i++) v030Report.AppendLine("- " + i + " before: " + before[i]).AppendLine("  after: " + after[i]);
            v030Report.AppendLine().AppendLine("</details>").AppendLine();
        }
        finally { OppTeardown(); }
    }

    static void BuildsForcedWarrior()
    {
        OppSetup("Standard");
        try
        {
            var m = oppGen.BuildModel;
            var armorQuest = oppMm.Builder.Archetypes.First(a => a.Id == "ARC-WARRIOR_ARMOR_QUEST");
            var pirate = oppMm.Builder.Archetypes.First(a => a.Id == "ARC-WARRIOR_PIRATE");
            Func<OpponentArchetype, List<string>> keys = a => a.KeyCards.Where(k => pool.Get(k) != null).ToList();
            var bombArmor = m.Score(MagneticMines, Scrapmetal, armorQuest, keys(armorQuest));
            var bombPirate = m.Score(MagneticMines, Scrapmetal, pirate, keys(pirate));
            Check(bombArmor.Score > bombPirate.Score, "Magnetic Mines + Scrapmetal: Armor Quest " + bombArmor.Short() + " should beat Pirate " + bombPirate.Short());
            Check(bombPirate.Warnings.Any(w => w.Contains("needs armor")), "no activator warning for Magnetic Mines in Pirate Warrior: " + bombPirate.Short());
            // the forced Pirate (weapon) archetype: the generator picks the power/treasure that fit it
            var weapon = BuildFor("WARRIOR", "ARC-WARRIOR_PIRATE", 5, true);
            Check(weapon.HeroPowerId != MagneticMines || Count(weapon, "armor") >= 3, "Pirate Warrior got Magnetic Mines without Armor: " + Brief(weapon, weapon.Build.Chosen));
            Check(Count(weapon, "weapon") >= 2, "Pirate (weapon) Warrior has " + Count(weapon, "weapon") + " weapon cards");
            v030Report.AppendLine("## Rejected incompatible combinations (examples)").AppendLine()
                .AppendLine("- " + bombPirate.Short())
                .AppendLine("- vs the compatible " + bombArmor.Short())
                .AppendLine("- forced Pirate (weapon) Warrior: " + Brief(weapon, weapon.Build.Chosen));
            foreach (var r in weapon.Build.Rejected) v030Report.AppendLine("- rejected while building it: " + r);
            v030Report.AppendLine();
        }
        finally { OppTeardown(); }
    }

    static void BuildsOtherClasses()
    {
        OppSetup("Standard");
        try
        {
            var lines = new List<string>();
            foreach (var cls in new[] { "HUNTER", "MAGE", "DEATHKNIGHT", "PRIEST", "DRUID", "ROGUE", "PALADIN", "WARLOCK", "SHAMAN", "DEMONHUNTER" })
            {
                int lowB = 0, lowA = 0, n = 10, highOk = 0, high = 0, lowWithViable = 0; double sumB = 0, sumA = 0;
                var highMiss = new List<string>();
                for (int seed = 0; seed < n; seed++)
                {
                    var b0 = BuildFor(cls, null, 100 + seed, false); var c0 = ScoreOf(b0);
                    var b1 = BuildFor(cls, null, 100 + seed, true);
                    if (b1.Build == null) continue;   // a class without a playable Duels hero: base hero, nothing to choose
                    var c1 = b1.Build.Chosen;
                    sumB += c0.Score; sumA += c1.Score;
                    if (c0.Level == "LOW") lowB++;
                    if (c1.Level == "LOW") { lowA++; if (BestPossible(b1) >= 0.45) lowWithViable++; }
                    if (c1.Level == "HIGH")
                    {
                        high++;
                        string primary = b1.Build.MainPackage.FirstOrDefault();
                        if (primary == null || b1.Build.Enablers[primary] + b1.Build.Payoffs[primary] >= 4) highOk++;
                        else highMiss.Add(cls + " " + Brief(b1, c1) + " package " + string.Join("+", b1.Build.MainPackage.ToArray()) + " support " + (b1.Build.Enablers[primary] + b1.Build.Payoffs[primary]));
                    }
                }
                Check(lowWithViable == 0, cls + ": " + lowWithViable + " LOW builds although a MEDIUM/HIGH combination existed");
                Check(sumA >= sumB - 0.03 * n, cls + ": average compatibility fell " + (sumB / n).ToString("0.00") + " -> " + (sumA / n).ToString("0.00"));
                Check(high == 0 || highOk >= high * 0.7, cls + ": only " + highOk + " of " + high + " HIGH builds have 4+ cards of their primary package: " + string.Join(" || ", highMiss.ToArray()));
                lines.Add(cls + ": avg " + (sumB / n).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " -> " + (sumA / n).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + ", LOW " + lowB + " -> " + lowA + ", HIGH with a supported package " + highOk + "/" + high);
            }
            // representative archetypes (forced): quest Hunter, imbue Mage/Hunter/Druid, discover Hunter, control Priest, DK
            foreach (var a in new[] { "ARC-HUNTER_ESHO_QUEST", "ARC-HUNTER_DISCOVER", "ARC-HUNTER_IMBUE", "ARC-MAGE_CONTROL_IMBUE", "ARC-DRUID_IMBUE", "ARC-DEATHKNIGHT_PLAGUE_IMBUE" })
            {
                var arch = oppMm.Builder.Archetypes.FirstOrDefault(x => x.Id == a);
                if (arch == null) { lines.Add(a + ": not in the data"); continue; }
                var r = BuildFor(arch.Class, a, 7, true);
                if (r.Build == null) { lines.Add(a + ": no Duels hero for the class"); continue; }
                lines.Add(arch.Name + ": " + Brief(r, r.Build.Chosen) + " | package " + string.Join("+", r.Build.MainPackage.ToArray()) + " | missing " + (r.Build.Missing.Count == 0 ? "none" : string.Join("; ", r.Build.Missing.ToArray())));
            }
            foreach (var cls in new[] { "PRIEST", "MAGE" })
            {
                var r = BuildFor(cls, null, 3, true);
                lines.Add(cls + " (free pick): " + Brief(r, r.Build.Chosen) + " | package " + string.Join("+", r.Build.MainPackage.ToArray()));
            }
            v030Report.AppendLine("## Other classes (10 seeded builds each, before -> after) and representative archetypes").AppendLine();
            foreach (var l in lines) v030Report.AppendLine("- " + l);
            v030Report.AppendLine();
        }
        finally { OppTeardown(); }
    }

    static void BuildIdentityThroughRewards()
    {
        OppSetup("Standard");
        try
        {
            VirtualRun run = null;
            for (int seed = 0; seed < 60 && run == null; seed++)
            {
                var r = BuildFor("WARRIOR", null, 500 + seed, true);
                if (r.HeroPowerId == MagneticMines) run = r;
            }
            Check(run != null, "no Bomb (Magnetic Mines) build in 60 seeds");
            var arch = run.Archetype; var main = new List<string>(run.Build.MainPackage); int armor0 = Count(run, "armor");
            oppMm.Simulator.Advance(run, 7, 2, oppMm.Settings.Mode);
            Check(run.Archetype == arch, "the primary archetype changed");
            Check(run.Build.MainPackage.Contains(main[0]), "main package " + string.Join("+", main.ToArray()) + " -> " + string.Join("+", run.Build.MainPackage.ToArray()));
            Check(Count(run, "armor") >= armor0, "armor support shrank " + armor0 + " -> " + Count(run, "armor"));
            v030Report.AppendLine("## Identity through a simulated 7-2 run").AppendLine().AppendLine("- Bomb Warrior " + (arch == null ? "-" : arch.Name) + ": main package " + string.Join("+", main.ToArray())
                + " kept (" + string.Join("+", run.Build.MainPackage.ToArray()) + "), Armor cards " + armor0 + " -> " + Count(run, "armor") + ", deck " + run.Deck.Count + " cards, passives " + string.Join(",", run.Passives.ToArray())
                + ", secondary " + (run.SecondaryPackage ?? "none") + "; missing now: " + (run.Build.Missing.Count == 0 ? "none" : string.Join("; ", run.Build.Missing.ToArray()))).AppendLine();
            v030Report.AppendLine("```").AppendLine(BuildSynergy.Render(run, run.Build).TrimEnd()).AppendLine("```").AppendLine();
        }
        finally { OppTeardown(); }
    }

    static void BuildMatchmakingStillRandom()
    {
        OppSetup("Standard");
        try
        {
            string last = null; int repeats = 0, total = 0, withReport = 0;
            var classes = new HashSet<string>();
            for (int i = 0; i < 16; i++)
            {
                var o = oppGen.Generate(OppPlayerRun(90000 + i, i % 6, i % 3), 1 + i);
                if (o.Class == last) repeats++;
                last = o.Class; classes.Add(o.Class); total++;
                if (!string.IsNullOrEmpty(o.BuildSynergy) && o.Compatibility != null) withReport++;
            }
            Check(withReport == total, "opponents without a build report: " + (total - withReport));
            Check(classes.Count >= 4, "only " + classes.Count + " classes in 16 opponents");
            v030Report.AppendLine("## Matchmaking").AppendLine().AppendLine("- 16 consecutive opponents: " + classes.Count + " classes, " + repeats + " back-to-back repeats of a class (allowed, independent draw), every one with a build report.").AppendLine();
        }
        finally { OppTeardown(); }
    }

    static void BuildAiMatches()
    {
        OppSetup("Standard");
        try
        {
            VirtualRun bomb = null;
            for (int seed = 0; seed < 60 && bomb == null; seed++) { var r = BuildFor("WARRIOR", null, 700 + seed, true); if (r.HeroPowerId == MagneticMines) bomb = r; }
            Check(bomb != null, "no Bomb build");
            var lines = new List<string>();
            for (int i = 0; i < 2; i++)
            {
                var a = oppGen.Generate(OppPlayerRun(95000 + i, 2, 1), 4);
                // seat A: the Bomb Warrior build (as an opponent setup); seat B: a generated opponent
                var bombSetup = new OpponentSetup { Class = bomb.Class, HeroCardId = bomb.HeroCardId, HeroPowerId = bomb.HeroPowerId, SignatureTreasure = bomb.SignatureTreasure, Name = "BombWarrior",
                    Health = a.Health, Style = bomb.PrimaryStyle, Deck = new List<string>(bomb.Deck) };
                bombSetup.Deck.Add(bomb.SignatureTreasure);
                var setup = AiMatch(bombSetup, a, 300 + i);
                var g = AiGame(setup, 300 + i);
                var ba = DuelsNpcFactory.Create(bombSetup, "v030-a" + i, 300 + i, FastBudget, true);
                var bb = DuelsNpcFactory.Create(a, "v030-b" + i, 400 + i, FastBudget, true);
                var st = new DuelsTurnController { MaxMatchSeconds = 240 }.Play(g, ba, bb);
                Check(st.Error.Length == 0, "AI match error: " + st.Error);
                Check(st.Completed || st.TurnCap, "match did not finish");
                int bombs = g.Player2.DeckZone.Concat(g.Player2.GraveyardZone).Concat(g.Player2.SetasideZone).Count(x => x.Card.Name == "Bomb");
                lines.Add("Bomb Warrior vs " + (a.ArchetypeName ?? a.Class) + ": " + st.Result + " in " + st.Turns + " turns, hero powers " + st.HeroPowers + ", Bombs shuffled into the opponent's deck " + bombs + ", armor at the end " + g.Player1.Hero.Armor);
            }
            v030Report.AppendLine("## Targeted AI matches (FastBudget)").AppendLine();
            foreach (var l in lines) v030Report.AppendLine("- " + l);
            v030Report.AppendLine();
        }
        finally { OppTeardown(); }
    }

    static void WriteV030Report()
    {
        try
        {
            var path = Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "v030-headless-report.md");
            File.WriteAllText(path, "# Duels 0.30 headless report\n\nGenerated by tests\\V030Tests.cs. Engine state and Power History only; nothing here is client-verified.\n\n" + v030Report.ToString());
        }
        catch (Exception e) { Console.WriteLine("v030 report not written: " + e.Message); }
    }
}
