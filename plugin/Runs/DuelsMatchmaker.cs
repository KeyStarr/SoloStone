using System;
using System.Collections.Generic;
using System.Linq;

// One simulated Duels opponent advanced through the exact same RunEngine reward schedule as the player.
public sealed class DuelsOpponent
{
    public string PersonaId, Name, PersonalityId, ArchetypeId, ArchetypeName, Class, Style, Hero, HeroPower, SignatureTreasure;
    public int Wins, Losses, Health;
    public IReadOnlyList<string> Deck, Passives;

    public EncounterSpec ToSpec(RunDefinition definition, RunState playerState, RunEngine engine,
        IReadOnlyDictionary<string, int> playerScriptData = null,
        IReadOnlyDictionary<string, int> npcScriptData = null,
        int? playerDuelsRating = null)
    {
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        if (playerState == null) throw new ArgumentNullException(nameof(playerState));
        if (engine == null) throw new ArgumentNullException(nameof(engine));

        var playerDeckSlots = playerState.DeckSlots.Where(slot => !slot.IsPassive).ToList();
        IReadOnlyList<int> playerDeckPremiums = playerDeckSlots.Any(slot => slot.Premium != 0)
            ? playerDeckSlots.Select(slot => slot.Premium).ToList()
            : null;
        return new EncounterSpec {
            PlayerHero = playerState.Hero,
            PlayerHeroPower = playerState.HeroPower,
            PlayerDeck = playerDeckSlots.Select(slot => RunEncounterSpec.CurrentPrinting(slot.CardId)).ToList(),
            PlayerDeckPremiums = playerDeckPremiums,
            PlayerDeckName = playerState.Heroic ? "Heroic Duels" : "Duels",
            PlayerStartingHealth = engine.PlayerHealth(playerState),
            PlayerBossesDefeated = playerState.BossesDefeated,
            PlayerLosses = playerState.Losses,
            PlayerDuelsRating = playerDuelsRating,
            IsDuels = true,
            DuelsHeroic = playerState.Heroic,
            PlayerLoadout = playerState.Passives.Count == 0 ? null : playerState.Passives.Select(RunEncounterSpec.CurrentPrinting).ToList(),
            PlayerScriptDataNum1 = playerScriptData ?? BuildScriptDataNum1(playerState.Deck, playerState.BossesDefeated, playerState.CompletedMatches),
            NpcHero = Hero,
            NpcHeroPower = HeroPower,
            NpcName = Name,
            NpcDeck = Deck.Select(RunEncounterSpec.CurrentPrinting).ToList(),
            NpcStartingHealth = Health,
            NpcLoadout = Passives.Count == 0 ? null : Passives.Select(RunEncounterSpec.CurrentPrinting).ToList(),
            NpcScriptDataNum1 = npcScriptData ?? BuildScriptDataNum1(Deck, Wins, Wins + Losses),
            NpcArchetype = Style,
            NpcPersonalityId = PersonalityId,
            NpcCoin = definition.BossCoin,
            FirstPlayer = definition.PlayerFirst ? 1 : (int?)null,
            MissionId = definition.Client.Scenario,
            BoardId = definition.Client.Board,
            NpcCardBack = definition.Client.BossCardBack,
            MaxWins = definition.MaxWins,
        };
    }

    // All 10 Season 1 "(Improves during run)" Signature Treasures plus Loyal Sidekick read TAG_SCRIPT_DATA_NUM_1.
    private static readonly HashSet<string> CountScalingSignatures = new HashSet<string>(StringComparer.Ordinal) {
        "PVPDR_SCH_Warlockt5",
        "PVPDR_YOP_DemonHuntert2",
        "PVPDR_YOP_DruidT1",
        "PVPDR_YOP_HunterT1",
        "PVPDR_YOP_PaladinT1",
        "PVPDR_YOP_PriestT2",
        "PVPDR_YOP_RogueT1",
        "PVPDR_YOP_ShamanT1",
        "PVPDR_YOP_WarriorT1",
    };

    public static IReadOnlyDictionary<string, int> BuildScriptDataNum1(IEnumerable<string> deck, int wins, int completedMatches)
    {
        if (deck == null) return null;
        int safeWins = Math.Max(0, wins);
        int safeMatches = Math.Max(0, completedMatches);
        int countTier = Math.Min(10, 1 + safeMatches / 2);
        Dictionary<string, int> values = null;
        foreach (string id in deck)
        {
            if (string.IsNullOrEmpty(id)) continue;
            int value;
            if (id == "PVPDR_SCH_Active26") value = safeWins;
            else if (id == "PVPDR_YOP_MageT1") value = Math.Min(10, safeMatches);
            else if (CountScalingSignatures.Contains(id)) value = countTier;
            else continue;
            if (values == null) values = new Dictionary<string, int>(StringComparer.Ordinal);
            values[id] = value;
        }
        return values;
    }

    public static (int ScriptDataNum1, int Cost, int Atk, int Health)? PreviewAdjustments(
        string cardId, int wins, int completedMatches, int baseCost, int baseAtk, int baseHealth)
    {
        if (string.IsNullOrEmpty(cardId)) return null;
        var map = BuildScriptDataNum1(new[] { cardId }, wins, completedMatches);
        if (map == null || !map.TryGetValue(cardId, out int value)) return null;
        int cost = baseCost;
        int atk = baseAtk;
        int health = baseHealth;
        if (cardId == "PVPDR_YOP_MageT1") cost = Math.Max(0, baseCost - value);
        else if (cardId == "PVPDR_SCH_Active26") { atk = baseAtk + value; health = baseHealth + value; }
        return (value, cost, atk, health);
    }
}

// Deterministic offline Duels matchmaker: generates virtual opponents using ONLY the player's public (wins, losses)
// record and (runSeed, matchNumber) — never reading the player's class, deck, or treasures (zero counter-picking).
// Each virtual candidate advances through RunEngine with the same Season 1 treasure and bucket schedule as a human run.
public sealed class DuelsMatchmaker
{
    private const long CandidateDraw = 0x444D4D4B; // DMMK
    private const long RecordDraw = 0x52454344;    // RECD
    private const long ChoiceDraw = 0x43484F53;    // CHOS
    private const int CandidatesPerMatch = 6;

    private readonly RunEngine engine;
    private readonly DuelsOpponentCatalog catalog;
    private readonly IReadOnlyList<DuelsOpponentArchetype> admittedArchetypes;

    public DuelsMatchmaker(RunEngine engine, DuelsOpponentCatalog catalog, Func<string, int> cardSetOf = null)
    {
        this.engine = engine ?? throw new ArgumentNullException(nameof(engine));
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        if (!engine.Definition.SimulatedOpponents)
            throw new ArgumentException(engine.Definition.Id + " does not use simulated opponents.");
        admittedArchetypes = catalog.Archetypes
            .Where(a => IsAdmitted(engine, a, cardSetOf))
            .ToList();
        if (admittedArchetypes.Count == 0)
            throw new InvalidOperationException("No admitted Duels opponent archetypes available for " + engine.Definition.Id);
    }

    public IReadOnlyList<DuelsOpponentArchetype> AdmittedArchetypes => admittedArchetypes;

    public DuelsOpponent Choose(long runSeed, int playerWins, int playerLosses, int matchNumber,
        bool heroic = false, string difficultyId = null)
    {
        if (playerWins < 0 || playerLosses < 0 || matchNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(matchNumber));

        RunDefinition def = engine.Definition;
        int maxOppWins = Math.Max(0, def.MaxWins - 1);
        int maxOppLosses = Math.Max(0, def.MaxLosses - 1);

        DuelsOpponent best = null;
        int bestDistance = int.MaxValue;

        for (int i = 0; i < CandidatesPerMatch; i++)
        {
            int cSeed = StableSeed.Derive(runSeed, CandidateDraw, matchNumber, i);
            DuelsVirtualPersona persona = catalog.Personas[StableSeed.Index(cSeed, catalog.Personas.Count)];
            DuelsOpponentArchetype arch = PickArchetype(persona, StableSeed.Derive(cSeed, 1));

            int oppWins = NearRecord(playerWins, maxOppWins, StableSeed.Derive(cSeed, RecordDraw, 0));
            int oppLosses = NearRecord(playerLosses, maxOppLosses, StableSeed.Derive(cSeed, RecordDraw, 1));
            int dist = Math.Abs(playerWins - oppWins) * 3 + Math.Abs(playerLosses - oppLosses) * 2;

            if (dist < bestDistance)
            {
                bestDistance = dist;
                best = Simulate(persona, arch, oppWins, oppLosses, StableSeed.Derive(cSeed, 2), heroic, difficultyId);
                if (bestDistance == 0) break;
            }
        }
        return best;
    }

    private DuelsOpponentArchetype PickArchetype(DuelsVirtualPersona persona, int seed)
    {
        if (persona.PreferredStyles != null && persona.PreferredStyles.Count > 0)
        {
            var preferred = admittedArchetypes.Where(a => persona.PreferredStyles.Contains(a.Style)).ToList();
            if (preferred.Count > 0 && StableSeed.Index(seed, 10) < 7)
                return preferred[StableSeed.Index(StableSeed.Derive(seed, 1), preferred.Count)];
        }
        return admittedArchetypes[StableSeed.Index(StableSeed.Derive(seed, 2), admittedArchetypes.Count)];
    }

    private static int NearRecord(int target, int max, int seed)
    {
        int roll = StableSeed.Index(seed, 10);
        int value = roll < 6 ? target : roll < 8 ? target - 1 : target + 1;
        return Math.Max(0, Math.Min(max, value));
    }

    private DuelsOpponent Simulate(DuelsVirtualPersona persona, DuelsOpponentArchetype arch, int wins, int losses, long oppSeed,
        bool heroic = false, string difficultyId = null)
    {
        RunState state = engine.StartDuels(arch.Class, arch.HeroPower, arch.SignatureTreasure, arch.Deck, oppSeed);
        int totalMatches = wins + losses;
        int winsLeft = wins, lossesLeft = losses, choiceStep = 0;

        for (int m = 0; m < totalMatches && state.Status == RunStatus.Active; m++)
        {
            bool winMatch;
            if (winsLeft == 0) winMatch = false;
            else if (lossesLeft == 0) winMatch = true;
            else
            {
                int roll = StableSeed.Index(StableSeed.Derive(oppSeed, RecordDraw, m), winsLeft + lossesLeft);
                winMatch = roll < winsLeft;
            }
            if (winMatch) winsLeft--; else lossesLeft--;

            engine.ResolveFight(state, winMatch ? RunFightResult.Won : RunFightResult.Lost);
            while (state.Offer != null && state.Status == RunStatus.Active)
            {
                int pick = DuelsBotDrafter.ChooseOptionIndex(
                    catalog, arch, state, state.Offer, wins, heroic, difficultyId,
                    StableSeed.Derive(oppSeed, ChoiceDraw, choiceStep++));
                engine.Choose(state, pick);
            }
        }

        return new DuelsOpponent {
            PersonaId = persona.Id,
            Name = persona.Name,
            PersonalityId = persona.PersonalityId,
            ArchetypeId = arch.Id,
            ArchetypeName = arch.Name,
            Class = arch.Class,
            Style = arch.Style,
            Hero = state.Hero,
            HeroPower = state.HeroPower,
            SignatureTreasure = state.SignatureTreasure,
            Wins = state.BossesDefeated,
            Losses = state.Losses,
            Health = engine.PlayerHealth(state),
            Deck = state.Deck.ToList(),
            Passives = state.Passives.ToList(),
        };
    }

    private static bool IsAdmitted(RunEngine engine, DuelsOpponentArchetype arch, Func<string, int> cardSetOf)
    {
        RunClassStart cls = engine.Definition.ClassStart(arch.Class);
        if (cls == null || string.IsNullOrEmpty(cls.Hero)) return false;
        if (cls.HeroPowers.Count > 0 && !cls.HeroPowers.Contains(arch.HeroPower)) return false;
        if (cls.SignatureTreasures.Count > 0 && !cls.SignatureTreasures.Contains(arch.SignatureTreasure)) return false;
        return engine.ValidateStartingDeck(arch.Class, arch.Deck, cardSetOf).Count == 0;
    }
}
