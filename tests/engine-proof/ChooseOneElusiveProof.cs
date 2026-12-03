using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Issue #361: a Choose One MINION's options resolve as battlecries, so Elusive (CANT_BE_TARGETED_BY_SPELLS) must not
// block targeting them (retail: ordinary battlecries target Faerie Dragon fine). Choose One SPELL options stay
// spell-targeted and Elusive keeps blocking them. The option entity's PARENT_CARD points at a MINION parent.
internal static class ChooseOneElusiveProof
{
    private static Game NewGame() => new Game(new GameConfig { RandomSeed = 7, StartPlayer = 1, Shuffle = false,
        SkipMulligan = true, History = true, Logging = false,
        Player1HeroClass = CardClass.DRUID, Player2HeroClass = CardClass.WARRIOR });

    [GroupProof("choose-one-elusive")]
    internal static void Run()
    {
        int minionParents = 0, spellParents = 0, minionOptions = 0, spellOptions = 0;
        foreach (var card in Cards.All)
        {
            if (!card.ChooseOne || !card.Implemented) continue;
            var game = NewGame(); game.StartGame();
            var control = (Minion)Entity.FromCard(game.Player2, Cards.FromId("CS2_182"), zone: game.Player2.BoardZone);
            var faerie = (Minion)Entity.FromCard(game.Player2, Cards.FromId("NEW1_023"), zone: game.Player2.BoardZone);
            game.DeathProcessingAndAuraUpdate();
            Core2026Proof.Check(faerie.Card.CantBeTargetedBySpells && !control.Card.CantBeTargetedBySpells, "Elusive fixture pair");
            var parent = Entity.FromCard(game.Player1, card, zone: game.Player1.SetasideZone);
            Core2026Proof.Check(parent.ChooseOnePlayables != null && parent.ChooseOnePlayables.Length >= 2,
                "choose one options materialized: " + card.Id);
            foreach (var option in parent.ChooseOnePlayables)
            {
                if (option == null) continue;
                bool controlValid = option.IsValidPlayTarget(control);
                bool faerieValid = option.IsValidPlayTarget(faerie);
                if (card.Type == CardType.MINION)
                {
                    minionOptions++;
                    // A battlecry option that could target a plain minion must also target the Elusive one.
                    Core2026Proof.Check(!controlValid || faerieValid, "Choose One minion option blocked by Elusive: " + card.Id + "/" + option.Card.Id);
                }
                else
                {
                    spellOptions++;
                    // Spell options keep the Elusive gate.
                    Core2026Proof.Check(!controlValid || !faerieValid, "Choose One spell option bypassed Elusive: " + card.Id + "/" + option.Card.Id);
                }
            }
            if (card.Type == CardType.MINION) minionParents++; else spellParents++;
        }
        Core2026Proof.Check(minionParents >= 20 && spellParents >= 10,
            $"Choose One corpus swept (minion parents {minionParents}, spell parents {spellParents})");
        Core2026Proof.Check(minionOptions > minionParents * 2 - 1 && spellOptions > 0, "options inspected on both sides");
        PlayedKeeper();
        Console.WriteLine($"PASS choose one elusive: {minionParents} minion parents ({minionOptions} options) target NEW1_023; " +
            $"{spellParents} spell parents ({spellOptions} options) stay Elusive-blocked; Keeper Moonfire plays through");
    }

    // End to end: Keeper of the Grove picking Moonfire deals 2 to Faerie Dragon (#361's report).
    private static void PlayedKeeper()
    {
        var game = NewGame(); game.StartGame();
        var p = game.Player1;
        p.BaseMana = 10; p.UsedMana = 0;
        var faerie = (Minion)Entity.FromCard(game.Player2, Cards.FromId("NEW1_023"), zone: game.Player2.BoardZone);
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(faerie.Untouchable == false && faerie.Card.CantBeTargetedBySpells, "Faerie Dragon is Elusive, not Untouchable");
        var keeper = Add(p, "EX1_166");
        // Base bug: the option validation rejected the Elusive target before the play could start.
        Core2026Proof.Check(game.Process(PlayCardTask.Any(p, keeper, faerie, chooseOne: 1)), "Keeper play with Moonfire option on Faerie Dragon accepted");
        Core2026Proof.Check(faerie.Damage == 2, "Moonfire option dealt 2 to Faerie Dragon");
        // Use a fresh target so failure specifically tests Elusive.
        var elusive = Summon(p.Opponent, "NEW1_023");
        var bolt = Add(p, "CS2_029");
        Core2026Proof.Check(!game.Process(PlayCardTask.SpellTarget(p, bolt, elusive)), "Fireball still cannot target Faerie Dragon");
    }
}
