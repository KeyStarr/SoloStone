using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class DuelsEnginePrimitivesProof
{
    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "DuelsPrimitives: " + message);

    internal static void Run()
    {
        AnyEdgeAndOutcastTurnTracking();
        EntityChooseBothSequentialFlush();
        SchoolSpellDamageBonus();
        RunScriptDataNum1AndClone();
        Console.WriteLine("PASS Duels engine primitives proofs");
    }

    private static void AnyEdgeAndOutcastTurnTracking()
    {
        var game = BlackTempleProof.NewGame(CardClass.DEMONHUNTER);
        var p = game.Player1;
        // Clear opening hand so positions are deterministic: [left, middle, right].
        foreach (var existing in p.HandZone.ToList()) p.HandZone.Remove(existing);

        // Observe PlayedFromAnyEdge inside an AFTER_PLAY_CARD trigger (the real Mo'arg Outcast timing).
        var observedEdges = new List<(int id, bool fromEdge)>();
        var observer = BlackTempleProof.Summon(p, "CS2_182");
        var trigger = new SabberStoneCore.Triggers.Trigger(TriggerType.AFTER_PLAY_CARD)
        {
            TriggerSource = TriggerSource.FRIENDLY,
            SingleTask = new SabberStoneCore.Tasks.SimpleTasks.CustomTask((g, c, s, t, stack) =>
            {
                var played = g.CurrentEventData?.EventSource;
                if (played != null) observedEdges.Add((played.Id, OutcastRules.PlayedFromAnyEdge(played)));
            })
        };
        trigger.Activate(observer);

        var left = BlackTempleProof.AddToHand(p, "CS2_189");   // Elven Archer (non-Outcast)
        var middle = BlackTempleProof.AddToHand(p, "CS2_120"); // River Crocolisk (non-Outcast)
        var right = BlackTempleProof.AddToHand(p, "BT_480");   // Crimson Sigil Runner (Outcast)

        Check(!OutcastRules.PlayedOutcastThisTurn(p), "Outcast not yet played this turn");

        // Playing middle non-Outcast card: not from edge, not Outcast.
        BlackTempleProof.Play(game, middle);
        Check(observedEdges.Last() == (middle.Id, false), "middle non-Outcast card is not from hand edge");
        Check(!OutcastRules.PlayedOutcastThisTurn(p), "non-Outcast card does not mark Outcast played");

        // Playing left non-Outcast card: IS from hand edge, still not Outcast; tag clears after play.
        BlackTempleProof.Play(game, left, game.Player2.Hero);
        Check(observedEdges.Last() == (left.Id, true), "leftmost non-Outcast card fires AFTER_PLAY_CARD with PlayedFromAnyEdge");
        Check(!OutcastRules.PlayedFromAnyEdge(left), "AnyEdgePlayTag clears cleanly after FinishCardPlay");
        Check(!OutcastRules.PlayedOutcastThisTurn(p), "leftmost non-Outcast card does not mark Outcast played");

        // Playing Outcast card: marks Outcast played this turn, fires AFTER_PLAY_CARD with PlayedFromAnyEdge, carries into clones.
        BlackTempleProof.Play(game, right);
        Check(observedEdges.Last() == (right.Id, true), "rightmost Outcast card fires AFTER_PLAY_CARD with PlayedFromAnyEdge");
        Check(OutcastRules.PlayedOutcastThisTurn(p), "Outcast card marks PlayedOutcastThisTurn");

        var clone = game.CloneExact();
        Check(OutcastRules.PlayedOutcastThisTurn(clone.Player1), "PlayedOutcastThisTurn survives CloneExact");

        // Next turn clears PlayedOutcastThisTurn automatically (turn-stamped).
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        Check(!OutcastRules.PlayedOutcastThisTurn(p), "PlayedOutcastThisTurn resets on the next turn");
    }

    private static void EntityChooseBothSequentialFlush()
    {
        // Power of the Wild (EX1_160): option 0 summons a 3/2 Panther, option 1 gives all friendly minions +1/+1.
        // With entity-level CHOOSE_BOTH, option 0 must flush so the summoned Panther receives option 1's +1/+1.
        var game = BlackTempleProof.NewGame(CardClass.DRUID);
        var spell = BlackTempleProof.AddToHand(game.Player1, "EX1_160");
        spell[GameTag.CHOOSE_BOTH] = 1;
        spell[Playable.SequentialChooseBothTag] = 1;
        BlackTempleProof.Play(game, spell);

        var panther = game.Player1.BoardZone.Interactable.SingleOrDefault(m => m.Card.Id == "EX1_160t");
        Check(panther != null, "entity CHOOSE_BOTH summons Panther from option 0");
        Check(panther.AttackDamage == 4 && panther.Health == 3,
            "entity CHOOSE_BOTH flushes option 0 before option 1 so Panther gets +1/+1 (got "
            + panther.AttackDamage + "/" + panther.Health + ")");
    }

    private static void SchoolSpellDamageBonus()
    {
        var game = BlackTempleProof.NewGame(CardClass.MAGE);
        var p = game.Player1;
        var target = BlackTempleProof.Summon(game.Player2, "CS2_182");
        target.Health = 12;

        const int fireSchool = 2;
        const int frostSchool = 3;
        SpellDamageRules.AddSchoolBonus(p, fireSchool, 2);
        Check(SpellDamageRules.SchoolBonus(p, fireSchool) == 2, "Fire Spell Damage bonus recorded");
        Check(SpellDamageRules.SchoolBonus(p, frostSchool) == 0, "Frost Spell Damage unaffected");

        // Fireball (CS2_029, Fire school, base 6) -> 8 damage with +2 Fire Spell Damage.
        BlackTempleProof.Play(game, BlackTempleProof.AddToHand(p, "CS2_029"), target);
        Check(target.Damage == 8, "Fireball gains +2 from Fire Spell Damage (got " + target.Damage + ")");

        // Frostbolt (CS2_024, Frost school, base 3) -> still 3 damage (total 11).
        BlackTempleProof.Play(game, BlackTempleProof.AddToHand(p, "CS2_024"), target);
        Check(target.Damage == 11, "Frostbolt does not gain Fire Spell Damage (got " + target.Damage + ")");

        // Survives CloneExact.
        var clone = game.CloneExact();
        Check(SpellDamageRules.SchoolBonus(clone.Player1, fireSchool) == 2, "School Spell Damage survives CloneExact");
    }

    private static void RunScriptDataNum1AndClone()
    {
        var config = new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1ScriptDataNum1 = new Dictionary<string, int> { ["CS2_182"] = 5 },
            Player2ScriptDataNum1 = new Dictionary<string, int> { ["CS2_182"] = 2 },
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            History = true,
            RandomSeed = 42
        };
        var game = new Game(config);
        game.StartGame();

        // Existing deck/hand entities stamped on creation.
        var p1Yeti = game.Player1.DeckZone.First();
        var p2Yeti = game.Player2.DeckZone.First();
        Check(p1Yeti[GameTag.TAG_SCRIPT_DATA_NUM_1] == 5, "P1 entity stamped with Player1ScriptDataNum1 = 5");
        Check(p2Yeti[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2, "P2 entity stamped with Player2ScriptDataNum1 = 2");
        Check(p1Yeti.Controller == game.Player1 && p1Yeti[GameTag.CONTROLLER] == 1,
            "EntityData controller tag preserved when stamping TAG_SCRIPT_DATA_NUM_1");

        // Newly created entity mid-match AND inside a CloneExact both inherit the override.
        var midMatch = Entity.FromCard(game.Player1, Cards.FromId("CS2_182"), null, game.Player1.HandZone);
        Check(midMatch[GameTag.TAG_SCRIPT_DATA_NUM_1] == 5, "mid-match Entity.FromCard inherits run script data");

        var clone = game.CloneExact();
        var inClone = Entity.FromCard(clone.Player1, Cards.FromId("CS2_182"), null, clone.Player1.HandZone);
        Check(inClone[GameTag.TAG_SCRIPT_DATA_NUM_1] == 5, "Entity.FromCard in CloneExact inherits run script data");

        // Explicit preset tag is never overwritten.
        var explicitPreset = Entity.FromCard(game.Player1, Cards.FromId("CS2_182"),
            new Dictionary<GameTag, int> { [GameTag.TAG_SCRIPT_DATA_NUM_1] = 9 }, game.Player1.HandZone);
        Check(explicitPreset[GameTag.TAG_SCRIPT_DATA_NUM_1] == 9, "explicit TAG_SCRIPT_DATA_NUM_1 is preserved");
    }
}
