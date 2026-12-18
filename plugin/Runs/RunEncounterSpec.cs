using System.Linq;

// A run's next boss fight as the match to build: the player's run deck and hero at the run's Health with its passive
// treasures, the boss with its own hero and deck on the run mode's mission and board, under the mode's fight rules.
public static class RunEncounterSpec
{
    public static EncounterSpec ToSpec(this RunEncounter encounter, RunDefinition definition) => new EncounterSpec {
        PlayerHero = encounter.Hero,
        PlayerDeck = encounter.Deck.ToList(),
        PlayerStartingHealth = encounter.PlayerHealth,
        PlayerBossesDefeated = encounter.Round - 1,
        PlayerLoadout = encounter.Passives.Count == 0 ? null : encounter.Passives.ToList(),
        PlayerBoard = encounter.PlayerBoard.Count == 0 ? null : encounter.PlayerBoard.ToList(),
        PlayerHand = encounter.Boss.PlayerHand.Count == 0 ? null : encounter.Boss.PlayerHand.ToList(),
        NpcHero = encounter.Boss.Hero,
        NpcHeroSkin = encounter.Boss.HeroSkin,
        NpcDeck = encounter.Boss.Deck.ToList(),
        NpcHasNoDeck = encounter.Boss.Deck.Count == 0,
        NpcBoard = encounter.Boss.Board.Count == 0 ? null : encounter.Boss.Board.ToList(),
        NpcStartingWeapon = encounter.Boss.StartingWeapon,
        NpcStartingHealth = encounter.Boss.Health,
        NpcStartingMana = encounter.BossStartingMana,
        NpcCoin = definition.BossCoin,
        FirstPlayer = definition.PlayerFirst ? 1 : (int?)null,
        MissionId = definition.Client.Scenario,
        BoardId = encounter.Boss.BoardId > 0 ? encounter.Boss.BoardId : definition.Client.Board,
        NpcCardBack = definition.Client.BossCardBack,
        Coop = encounter.Boss.Coop,
    };

    public static EncounterSpec ToBonusSpec(this RunBonusChallenge bonus, RunDefinition definition) => new EncounterSpec {
        PlayerHero = bonus.Hero,
        PlayerDeck = bonus.PlayerDeck.ToList(),
        PlayerStartingHealth = bonus.PlayerStartingHealth,
        PlayerBoard = bonus.PlayerBoard.Count == 0 ? null : bonus.PlayerBoard.ToList(),
        PlayerHand = bonus.PlayerHand.Count == 0 ? null : bonus.PlayerHand.ToList(),
        NpcHero = bonus.BossHero,
        NpcDeck = bonus.BossDeck.ToList(),
        NpcHasNoDeck = bonus.BossDeck.Count == 0,
        NpcStartingHealth = bonus.BossHealth,
        NpcStartingMana = bonus.BossStartingMana,
        NpcBoard = bonus.BossBoard.Count == 0 ? null : bonus.BossBoard.ToList(),
        NpcStartingWeapon = bonus.BossWeapon,
        NpcCoin = bonus.BossCoin,
        FirstPlayer = bonus.PlayerFirst ? 1 : (int?)null,
        MissionId = bonus.Scenario,
        BoardId = bonus.Board > 0 ? bonus.Board : definition.Client.Board,
        NpcCardBack = bonus.BossCardBack > 0 ? bonus.BossCardBack : definition.Client.BossCardBack,
    };
}
