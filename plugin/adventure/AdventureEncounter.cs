#if ENGINE_SOURCE
using System;
using SabberStoneCore.Adventure;

// Both chapter books use the same mission transport as Dungeon Run. With a mission ID the
// client resolves the AI's HERO_ENTITY to its own boss script, voice lines and music.
internal static class AdventureEncounter
{
    internal static EncounterSpec For(MatchSetup setup, string bossName)
    {
        if (setup == null) throw new ArgumentNullException(nameof(setup));
        return new EncounterSpec {
            MissionId = setup.ScenarioId,
            PlayerHero = setup.PlayerHeroCardId,
            PlayerDeck = setup.PlayerDeck ?? Array.Empty<string>(),
            PlayerHasNoDeck = setup.IsTombsFinale,
            FirstPlayer = setup.PlayerGoesFirst ? 1 : 2,
            NpcHero = setup.BossHeroCardId,
            NpcName = bossName,
            NpcDeck = setup.BossDeck ?? Array.Empty<string>(),
            NpcHasNoDeck = setup.IsTavern || setup.BossDeck?.Count == 0,
            NpcCoin = false,
            PlayerBossesDefeated = setup.BossesDefeated
        };
    }
}
#endif
