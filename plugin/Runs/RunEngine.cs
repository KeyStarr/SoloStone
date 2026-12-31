using System;
using System.Collections.Generic;
using System.Linq;

// What the next boss fight needs, read from a run between fights.
public sealed class RunEncounter
{
    public RunBoss Boss;
    public RunEncounterKind Kind;
    public RunDifficulty Difficulty;
    public int Mission, BossHealth, PlayerStartingMana, PlayerExtraDraws;
    public string PlayerHeroPower, Twist;
    public IReadOnlyList<RunDeckSlot> DeckSlots;
    public int LastDeckSlot;
    public int Round, PlayerHealth, BossStartingMana;
#if ENGINE_SOURCE
    internal Action<EncounterSpec> PrepareSpec;
#endif
    public string Class, Hero, ChapterId;
    public IReadOnlyList<string> Deck, Passives;
    public IReadOnlyList<string> PlayerBoard = Array.Empty<string>();
}

// The rules of a run: pure transitions over RunState, driven by an admitted RunDefinition. Only admitted content is ever
// offered or fought. Every random choice draws from StableSeed over (run seed, step, purpose), so the same seed and the
// same choices give the same run.
public sealed class RunEngine
{
    private const long BossDraw = 0x424F5353, OfferDraw = 0x4F464652, BundleDraw = 0x42554E44, ShrineDraw = 0x5348524E;

    public RunDefinition Definition { get; private set; }
    public RunDifficulty Difficulty { get; }
    public RunAdmission Admission { get; private set; }
    private readonly Action<string> report;
    private readonly Func<RunState, IReadOnlyList<string>, int, Random, IReadOnlyList<string>> classPoolPicker;
    private readonly Func<RunState, RunBucket, int> bucketWeighter;
    // Developer builds only: a run starts before its content is complete, and a round without an admitted boss fights any
    // admitted boss. A full-catalog run can preview its final boss while that encounter is still under development.
    // Public builds never set it; there a run waits until every round and offer can be filled.
    public bool AllowIncomplete { get; private set; }

    public RunEngine(RunAdmission admission, bool allowIncomplete = false, Action<string> report = null, RunDifficulty difficulty = RunDifficulty.Normal,
        Func<RunState, IReadOnlyList<string>, int, Random, IReadOnlyList<string>> classPoolPicker = null,
        Func<RunState, RunBucket, int> bucketWeighter = null)
    {
        Admission = admission ?? throw new ArgumentNullException(nameof(admission));
        this.report = report;
        this.classPoolPicker = classPoolPicker;
        this.bucketWeighter = bucketWeighter ?? admission.Definition.BucketWeighter;
        Definition = admission.Definition;
        AllowIncomplete = allowIncomplete;
        if (!Definition.Difficulties().Contains(difficulty)) throw new ArgumentOutOfRangeException(nameof(difficulty));
        Difficulty = difficulty;
    }

    // The Round 1 boss a new run with this seed will face (identical to Start(cls, hero, seed).NextBoss), so the run screen
    // can preview the actual first opponent and its Health before the player picks a class.
    public string PreviewFirstBoss(long seed, string cls = null, string chapterId = null, IReadOnlyCollection<string> cleared = null)
    {
        Definition.RequireEnabled();
        if (!Admission.IsReady && !AllowIncomplete) throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        return PickBoss(new RunState { Definition = Definition.Id, DefinitionVersion = Definition.Version, Class = cls, Seed = seed, Difficulty = Difficulty, ChapterId = chapterId ?? Definition.Chapters.FirstOrDefault()?.Id },
            preview: true, cleared: cleared);
    }

    // Rumble Run: offer 3 distinct-class Shrines before Round 1.
    // After a loss, always include the last-played Shrine and the Shrine of the boss lost to, plus 1 random 3rd Shrine.
    public IReadOnlyList<string> OfferShrines(long seed, string lastPlayedShrine = null, string lastLostToShrine = null)
    {
        Definition.RequireEnabled();
        if (!Admission.IsReady && !AllowIncomplete)
            throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        var admitted = Definition.Shrines.Where(s => Admission.Shrines.Contains(s.Id)).ToList();
        if (admitted.Count == 0) throw new InvalidOperationException(Definition.Id + " has no admitted Shrines.");

        var random = new Random(StableSeed.Derive(seed, 0, ShrineDraw));
        var picked = new List<RunShrine>();
        var usedClasses = new HashSet<string>(StringComparer.Ordinal);

        void TryAdd(string id)
        {
            if (string.IsNullOrEmpty(id) || picked.Count >= RunAdmission.OfferSize) return;
            var shrine = admitted.FirstOrDefault(s => s.Id == id);
            if (shrine == null || picked.Any(p => p.Id == shrine.Id)) return;
            picked.Add(shrine);
            usedClasses.Add(shrine.Class);
        }

        // Previous-loss guarantee: include both last-played Shrine and lost-to boss Shrine when both exist.
        if (!string.IsNullOrEmpty(lastLostToShrine))
        {
            TryAdd(lastPlayedShrine);
            TryAdd(lastLostToShrine);
        }

        // Fill remaining slots from distinct classes first, then any remaining Shrine if fewer than 3 classes are admitted.
        while (picked.Count < RunAdmission.OfferSize)
        {
            var distinctClassPool = admitted.Where(s => !usedClasses.Contains(s.Class) && picked.All(p => p.Id != s.Id)).ToList();
            var pool = distinctClassPool.Count > 0 ? distinctClassPool : admitted.Where(s => picked.All(p => p.Id != s.Id)).ToList();
            if (pool.Count == 0) break;
            var chosen = pool[random.Next(pool.Count)];
            picked.Add(chosen);
            usedClasses.Add(chosen.Class);
        }

        // Shuffle display order deterministically so guaranteed Shrines aren't stuck in fixed slots.
        for (int i = picked.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            var tmp = picked[i]; picked[i] = picked[j]; picked[j] = tmp;
        }
        return picked.Select(s => s.Id).ToList();
    }

    public RunState StartWithShrine(string shrineId, long seed, IReadOnlyList<string> unlockedTreasures = null)
    {
        Definition.RequireEnabled();
        if (!Admission.IsReady && !AllowIncomplete)
            throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        RunShrine shrine = Definition.Shrine(shrineId) ?? throw new ArgumentException(Definition.Id + " has no Shrine " + shrineId);
        if (!Admission.Shrines.Contains(shrine.Id) && !AllowIncomplete)
            throw new InvalidOperationException("Shrine is not available: " + shrineId);
        RunClassStart start = Definition.ClassStart(shrine.Class) ?? throw new ArgumentException(Definition.Id + " has no class " + shrine.Class);
        string resolvedHero = shrine.Hero ?? start.Hero ?? throw new ArgumentException("Shrine " + shrineId + " has no hero card.");
        var state = new RunState {
            Definition = Definition.Id, DefinitionVersion = Definition.Version, Class = shrine.Class, Hero = resolvedHero,
            SelectedShrineId = shrine.Id, Seed = seed, Status = RunStatus.Active, Difficulty = Difficulty,
            UnlockedTreasures = unlockedTreasures?.ToList() ?? new List<string>(),
        };
        foreach (string id in shrine.StarterDeck.Count > 0 ? shrine.StarterDeck : start.Deck) state.AddCard(id);
        foreach (string id in start.StartingPassives ?? Array.Empty<string>()) state.AddCard(id, passive: true);
        state.NextBoss = PickBoss(state);
        state.BossesFought.Add(state.NextBoss);
        return state;
    }

    public RunState Start(string cls, string hero, long seed, IReadOnlyList<string> unlockedTreasures = null, string chapterId = null, RunLoadout loadout = null,
        LocalRunChapterProgress progress = null, IReadOnlyCollection<string> cleared = null,
        Func<string, string, long> unlockProgress = null, IReadOnlyList<string> starterDeck = null)
    {
        Definition.RequireEnabled();
        if (!Admission.IsReady && !AllowIncomplete) throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        Definition.ScenarioFor(chapterId, Difficulty);
        RunClassStart start = Definition.ClassStart(cls) ?? throw new ArgumentException(Definition.Id + " has no class " + cls);
        string resolvedHero = Definition.UseExplicitStartHero ? hero : loadout?.HeroId ?? start.Hero ?? hero;
        if (string.IsNullOrEmpty(resolvedHero)) throw new ArgumentException("A run needs a hero card.");
        var chapter = Definition.Chapter(chapterId);
        if (Definition.ResolveStartingDeck != null)
            starterDeck = Definition.ResolveStartingDeck(chapter, start, resolvedHero, loadout, unlockProgress, starterDeck, Admission, seed, Difficulty);
        else
        if (loadout == null ? chapter?.Loadouts.Count > 0
            : (!Definition.UsesClientLoadouts && chapter?.Loadouts.Contains(loadout) != true) || loadout.HeroId != hero || (loadout.Difficulty.HasValue && loadout.Difficulty != Difficulty)
                || !Admission.CanUse(loadout))
            throw new InvalidOperationException("The selected run loadout is unavailable.");
        var state = new RunState {
            Definition = Definition.Id, DefinitionVersion = Definition.Version, ChapterId = chapterId, Class = cls, Hero = resolvedHero, Seed = seed,
            Status = RunStatus.Active, Difficulty = Difficulty, StarterDeckId = loadout?.StarterDeckId,
            SelectedHeroPowerId = loadout?.HeroPowerId, CurrentHeroPowerId = loadout?.HeroPowerId,
            SignatureTreasureId = loadout?.SignatureTreasureId,
            CheckpointBossId = progress?.CheckpointBossId, RemainingBossHealth = progress?.RemainingBossHealth,
            UnlockedTreasures = unlockedTreasures?.ToList() ?? new List<string>(),
        };
        foreach (string id in starterDeck ?? loadout?.Deck ?? start.Deck) state.AddCard(id);
        foreach (string id in start.StartingPassives ?? Array.Empty<string>()) state.AddCard(id, passive: true);
        if (state.SignatureTreasureId != null) state.AddCard(state.SignatureTreasureId);
        state.NextBoss = PickBoss(state, cleared: cleared);
        state.BossesFought.Add(state.NextBoss);
        return state;
    }

    // Validates a custom starting deck for Duels runs (size, singleton, denylist, playability, class/collectibility, and legal set filter).
    public IReadOnlyList<string> ValidateStartingDeck(string cls, IReadOnlyList<string> startingDeck, Func<string, int> cardSetOf = null,
        Func<string, string, bool> cardAllowedForClass = null)
    {
        var errors = new List<string>();
        if (Definition.ClassStart(cls) == null)
        {
            errors.Add("Unknown class: " + cls);
            return errors;
        }
        if (startingDeck == null)
        {
            errors.Add("Starting deck is required.");
            return errors;
        }
        if (Definition.StartingDeckSize > 0 && startingDeck.Count != Definition.StartingDeckSize)
            errors.Add("Starting deck must contain exactly " + Definition.StartingDeckSize + " cards (got " + startingDeck.Count + ").");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var denylist = new HashSet<string>(Definition.Denylist ?? Array.Empty<string>(), StringComparer.Ordinal);
        var legalSets = Definition.LegalSets != null && Definition.LegalSets.Count > 0
            ? new HashSet<int>(Definition.LegalSets) : null;
        foreach (string id in startingDeck)
        {
            if (string.IsNullOrEmpty(id)) { errors.Add("Empty card id in deck."); continue; }
            if (Definition.SingletonStartingDeck && !seen.Add(id))
                errors.Add("Duplicate card in singleton deck: " + id);
            if (denylist.Contains(id))
                errors.Add("Card is banned in this mode: " + id);
            if (!Admission.CanPlay(id))
                errors.Add("Card is not playable: " + id);
            if (legalSets != null && cardSetOf != null && !legalSets.Contains(cardSetOf(id)))
                errors.Add("Card is outside the season's legal sets: " + id);
            if (cardAllowedForClass != null)
            {
                if (!cardAllowedForClass(cls, id))
                    errors.Add("Card is not collectible or legal for " + cls + ": " + id);
            }
#if ENGINE_SOURCE
            else
            {
                var def = SabberStoneCore.Model.Cards.All.FirstOrDefault(c => c.Id == id);
                if (def != null && (!def.Collectible
                    || !Enum.TryParse<SabberStoneCore.Enums.CardClass>(cls, ignoreCase: true, out var heroClass)
                    || !SabberStoneCore.Actions.CardClassRules.IsAllowedInDeck(def, heroClass)))
                    errors.Add("Card is not collectible or legal for " + cls + ": " + id);
            }
#endif
        }
        return errors;
    }

    public RunState StartDuels(string cls, string heroPower, string signatureTreasure, IReadOnlyList<string> startingDeck,
        long seed, Func<string, int> cardSetOf = null, bool heroic = false, IReadOnlyList<int> startingPremiums = null)
    {
        if (!Admission.IsReady && !AllowIncomplete)
            throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        RunClassStart start = Definition.ClassStart(cls) ?? throw new ArgumentException(Definition.Id + " has no class " + cls);
        if (string.IsNullOrEmpty(start.Hero)) throw new ArgumentException("Duels class " + cls + " has no hero card.");
        if (start.HeroPowers.Count > 0 && !start.HeroPowers.Contains(heroPower))
            throw new ArgumentException("Hero power " + heroPower + " is not valid for " + cls);
        if (start.SignatureTreasures.Count > 0 && !start.SignatureTreasures.Contains(signatureTreasure))
            throw new ArgumentException("Signature treasure " + signatureTreasure + " is not valid for " + cls);
        var deckErrors = ValidateStartingDeck(cls, startingDeck, cardSetOf);
        if (deckErrors.Count > 0)
            throw new ArgumentException("Invalid Duels starting deck: " + string.Join("; ", deckErrors));

        var state = new RunState {
            Definition = Definition.Id, DefinitionVersion = Definition.Version, Class = cls, Hero = start.Hero,
            HeroPower = heroPower, SignatureTreasure = signatureTreasure, Seed = seed,
            Status = RunStatus.Active, Difficulty = Difficulty, Heroic = heroic,
        };
        for (int i = 0; i < startingDeck.Count; i++)
        {
            int p = startingPremiums != null && i < startingPremiums.Count && startingPremiums[i] >= 0 && startingPremiums[i] <= 3
                ? startingPremiums[i] : 0;
            state.AddCard(startingDeck[i], false, p);
        }
        if (!string.IsNullOrEmpty(signatureTreasure)) state.AddCard(signatureTreasure);
        return state;
    }

    // The player's Health for the next fight; an ended run keeps the Health of its last fight (a won run's final boss).
    public int PlayerHealth(RunState state)
    {
        if (Definition.HealthScalesWithMatches)
        {
            int hp = Definition.BaseHealth + Definition.HealthPerWin * state.CompletedMatches;
            if (Definition.MaxStartingHealth > 0 && hp > Definition.MaxStartingHealth) hp = Definition.MaxStartingHealth;
            return checked(hp + state.StartingHealthBonus);
        }
        var rounds = Definition.RoundsFor(state.ChapterId);
        int roundIndex = Math.Min(state.BossesDefeated, rounds.Count - 1);
        int explicitHealth = rounds[roundIndex].PlayerHealth;
        return checked((explicitHealth > 0 ? explicitHealth : Definition.BaseHealth + Definition.HealthPerWin * roundIndex)
            + state.StartingHealthBonus);
    }

    // The Health the next fight starts with once Start of Game has run (a doubling treasure applies), for the run screen.
    public int FightStartHealth(RunState state) =>
        PlayerHealth(state) << state.Passives.Count(Definition.DoubleStartingHealth.Contains);

#if !SOLOSTONE_RELEASE
    internal void AdvanceForTest(RunState state, int round, string bossId, IReadOnlyCollection<string> cleared)
    {
        var rounds = Definition.RoundsFor(state.ChapterId);
        if (round < 1 || round > rounds.Count)
            throw new InvalidOperationException("Round is outside this chapter's encounters.");
        if (round < state.Round)
            throw new InvalidOperationException("Cannot stage a previous round.");
        while (state.Round < round)
        {
            state.Defeated.Add(state.NextBoss);
            foreach (string card in rounds[state.Round - 1].DeckGrants)
                if (Admission.CanPlay(card) && (!Definition.SingletonBundles || !state.Deck.Contains(card)))
                    state.AddCard(card);
            state.BossesDefeated++;
            state.Step++;
            state.NextBoss = PickBoss(state, cleared: cleared);
            state.BossesFought.Add(state.NextBoss);
        }
        if (bossId != null)
        {
            var admitted = EligibleBosses(state, state.Round, BossRoster(state, state.Round, cleared))
                .Select(boss => boss.Id).ToList();
            // The current draw is being replaced. Only earlier encounters constrain its replacement.
            var earlier = state.BossesFought.Take(state.BossesFought.Count - 1).ToList();
            if (!BossCandidates(state, admitted, earlier, earlier.LastOrDefault()).Contains(bossId))
                throw new InvalidOperationException("Boss is unavailable for this chapter, round, class or run history: " + bossId);
            state.NextBoss = bossId;
            state.BossesFought[state.BossesFought.Count - 1] = bossId;
        }
    }
#endif

    public RunEncounter NextEncounter(RunState state, Func<string, string, long> unlockProgress = null)
    {
        RequireBetweenFights(state);
        if (state.Offer != null) throw new InvalidOperationException("Choose the pending reward before the next fight.");
        RunTavern tavern = Definition.Tavern(state.ChapterId, state.PendingTavernId);
        if (state.PendingTavernId != null && tavern == null)
            throw new InvalidOperationException("The pending tavern is unavailable.");
        RunBoss boss = Definition.Boss(TavernHost(state, tavern) ?? state.NextBoss);
        if (boss == null || !Admission.Bosses.Contains(boss.Id)
            || tavern == null && IsFullCatalogFinal(state) && !boss.Rounds.Contains(state.Round))
            throw new InvalidOperationException(Definition.Name + ": the Round " + state.Round + " encounter is not available in this build.");
        if (boss.MirrorsPlayerDeck) boss = boss.WithDeck(state.Deck);
#if ENGINE_SOURCE
        if (boss.HeistDeck) boss = boss.WithDeck(HeistCatalog.Deck(boss, state, Definition, Admission));
#endif
        if (Definition.DynamicBossDeck != null)
            boss = boss.WithDeck(Definition.DynamicBossDeck(boss, state, Definition, Admission));
        IReadOnlyList<string> playerBoard = !string.IsNullOrEmpty(state.SelectedShrineId)
            ? new[] { state.SelectedShrineId }
            : (Definition.ClassStart(state.Class)?.StartingBoard ?? Array.Empty<string>());
        var encounter = new RunEncounter {
            Boss = boss, Round = state.Round, PlayerHealth = PlayerHealth(state), Difficulty = Difficulty,
            Kind = tavern == null ? RunEncounterKind.Boss : RunEncounterKind.Tavern,
            Mission = tavern?.Mission(Difficulty) ?? Definition.ScenarioFor(state.ChapterId, Difficulty),
            BossHealth = tavern == null ? EffectiveBossHealth(Definition, state, boss) : boss.Health,
            BossStartingMana = tavern == null ? Definition.RoundsFor(state.ChapterId)[state.Round - 1].BossStartingMana : 0,
            PlayerStartingMana = tavern == null ? state.NextBossBonusMana : 0,
            PlayerExtraDraws = tavern == null ? state.NextBossExtraDraws : 0,
            PlayerHeroPower = state.CurrentHeroPowerId,
            Twist = tavern == null ? Definition.Chapter(state.ChapterId)?.Twist : null,
            LastDeckSlot = state.NextDeckSlotId - 1,
            DeckSlots = state.VisibleSlots.Select(slot => slot.Copy()).ToList(),
            Class = state.Class, Hero = state.Hero, ChapterId = state.ChapterId, Deck = state.Deck,
            Passives = tavern == null ? state.Passives : Array.Empty<string>(),
            PlayerBoard = playerBoard,
        };
        Definition.PrepareEncounter?.Invoke(encounter, state, Admission, unlockProgress);
        return encounter;
    }

    internal static string TavernHost(RunState state, RunTavern tavern)
    {
        if (tavern?.AlternateHostBossId != null
            && new Random(StableSeed.Derive(state.Seed, state.Round, 0x54415645)).Next(20) == 0
#if ENGINE_SOURCE
            && state.Deck.Count(id => SabberStoneCore.Model.Cards.FromId(id).IsRace(SabberStoneCore.Enums.Race.MECHANICAL)) >= 4
#endif
            ) return tavern.AlternateHostBossId;
        return tavern?.HostBossId;
    }

    internal static int EffectiveBossHealth(RunDefinition definition, RunState state, RunBoss boss, int defaultHealth = 0)
    {
        int health = state.CheckpointBossId == boss.Id && state.RemainingBossHealth.HasValue
            ? state.RemainingBossHealth.Value : BossHealth(definition, state.ChapterId, state.Round, boss, defaultHealth);
        return health > 0 ? Math.Max(1, health - state.PendingBossDamage) : 0;
    }

    internal static int BossHealth(RunDefinition definition, string chapterId, int round, RunBoss boss, int defaultHealth)
    {
        int roundHealth = definition.RoundsFor(chapterId)[round - 1].BossHealth;
        return boss.Health > 0 ? boss.Health : roundHealth > 0 ? roundHealth : defaultHealth;
    }

    private void ApplyEdits(RunState state, IReadOnlyList<RunDeckEdit> edits, bool consumeBossBonuses = false, bool keepBossDamage = false)
    {
        if (edits?.Count > 0)
        {
            var edited = state.Clone();
            if (consumeBossBonuses) ConsumeBossBonuses(edited, keepBossDamage);
            foreach (var edit in edits) ApplyEdit(edited, edit);
            state.DeckSlots = edited.DeckSlots;
            state.NextDeckSlotId = edited.NextDeckSlotId;
            state.CurrentHeroPowerId = edited.CurrentHeroPowerId;
            state.StartingHealthBonus = edited.StartingHealthBonus;
            state.NextBossBonusMana = edited.NextBossBonusMana;
            state.NextBossExtraDraws = edited.NextBossExtraDraws;
            state.PendingBossDamage = edited.PendingBossDamage;
        }
        else if (consumeBossBonuses) ConsumeBossBonuses(state, keepBossDamage);
    }

    private static void ConsumeBossBonuses(RunState state, bool keepBossDamage)
    {
        state.NextBossBonusMana = state.NextBossExtraDraws = 0;
        if (!keepBossDamage) state.PendingBossDamage = 0;
    }

    private void ApplyEdit(RunState edited, RunDeckEdit edit)
    {
        if (edit == null) throw new ArgumentException("Missing run deck edit.");
        var slot = edit.SlotId == 0 ? null : edited.DeckSlots.FirstOrDefault(card => card.SlotId == edit.SlotId);
        switch (edit.Kind)
        {
            case RunDeckEditKind.Add when edit.SlotId == 0 || edit.SlotId >= edited.NextDeckSlotId:
                if (edit.SlotId != 0) edited.NextDeckSlotId = edit.SlotId;
                if (Admission.CanPlay(edit.CardId)) edited.AddCard(edit.CardId, edit.IsPassive);
                else
                {
                    if (edit.SlotId == 0) throw new ArgumentException("Invalid run deck addition.");
                    edited.NextDeckSlotId = checked(edit.SlotId + 1);
                    report?.Invoke("Run deck addition refused: " + edit.CardId);
                }
                break;
            case RunDeckEditKind.Remove when slot != null:
                edited.DeckSlots.Remove(slot);
                break;
            case RunDeckEditKind.Enchant when slot != null && !slot.IsPassive && Admission.CanPlay(edit.CardId):
                slot.EnchantmentIds.Add(edit.CardId);
                break;
            case RunDeckEditKind.HeroPower when Admission.CanPlay(edit.CardId):
                edited.CurrentHeroPowerId = edit.CardId;
                break;
            case RunDeckEditKind.StartingHealth when edit.Amount > 0:
                edited.StartingHealthBonus = checked(edited.StartingHealthBonus + edit.Amount);
                break;
            case RunDeckEditKind.NextBossMana when edit.Amount > 0:
                edited.NextBossBonusMana = Math.Min(10, checked(edited.NextBossBonusMana + edit.Amount));
                break;
            case RunDeckEditKind.NextBossDraws when edit.Amount > 0:
                edited.NextBossExtraDraws = Math.Min(10, checked(edited.NextBossExtraDraws + edit.Amount));
                break;
            case RunDeckEditKind.BossDamage when edit.Amount > 0:
                edited.PendingBossDamage = checked(edited.PendingBossDamage + edit.Amount);
                break;
            default:
                throw new ArgumentException("Invalid run deck edit: " + edit.Kind);
        }
    }

    // deckAdditions: cards the fight added to the run deck ("Add it to your Dungeon Deck"), kept only with a win.
    // passiveRemovals: passive treasures consumed during the fight (kept removed only with a win).
    public void ResolveFight(RunState state, RunFightResult result, IReadOnlyList<string> deckAdditions = null,
        IReadOnlyList<string> passiveRemovals = null, IReadOnlyList<RunDeckEdit> edits = null, IReadOnlyCollection<string> cleared = null)
    {
        RequireBetweenFights(state);
        if (state.Offer != null) throw new InvalidOperationException("No fight is pending while a reward is offered.");
        if (result == RunFightResult.Interrupted) return;
        if (!Enum.IsDefined(typeof(RunFightResult), result)) throw new ArgumentOutOfRangeException(nameof(result));
        RunChapter chapter = Definition.Chapter(state.ChapterId);
        if (state.PendingTavernId != null)
        {
            RunTavern tavern = Definition.Tavern(state.ChapterId, state.PendingTavernId)
                ?? throw new InvalidOperationException("Unknown pending tavern.");
            ApplyEdits(state, edits);
            if ((!tavern.OnEscape || !Definition.AllowRepeatEscapeTaverns) && !state.CompletedTavernIds.Contains(tavern.Id))
                state.CompletedTavernIds.Add(tavern.Id);
            if (state.TavernFromEscape && tavern.ReplaceBossOnEscape
                && (!Definition.PreserveCheckpointBossOnEscape || chapter?.Checkpoints(state.NextBoss) != true))
                ReplaceBoss(state, cleared, preserveCheckpoint: false);
            state.PendingTavernId = null;
            state.TavernFromEscape = false;
            return;
        }

        RunTavern escape = result == RunFightResult.Escaped
            ? chapter?.Taverns.FirstOrDefault(t => t.OnEscape && (Definition.AllowRepeatEscapeTaverns || !state.CompletedTavernIds.Contains(t.Id))) : null;
        if (result == RunFightResult.Escaped && escape == null && Definition.LoseOnEscapeWithoutTavern)
        {
            // Escaping a chapter with no escape tavern ends the attempt without a win, tavern, or fight XP.
            state.Status = RunStatus.Lost;
            state.LostTo = state.NextBoss;
            state.NextBoss = null;
            return;
        }
        if (result == RunFightResult.Escaped && escape == null)
            throw new InvalidOperationException("No escape tavern is available.");
        bool keepBossDamage = Definition.RetainBossDamageUntilPersistent
            && chapter?.PersistentBossId != null && !chapter.Checkpoints(state.NextBoss);
        ApplyEdits(state, result == RunFightResult.Won || result == RunFightResult.Escaped ? edits : null,
            consumeBossBonuses: true, keepBossDamage: keepBossDamage);
        switch (result)
        {
            case RunFightResult.Escaped:
                state.PendingTavernId = escape.Id;
                state.TavernFromEscape = true;
                return;
            case RunFightResult.Tied:
                state.HadTie = true;
                // A tie is fought again against another boss of the same round, when there is one.
                if (!Definition.SimulatedOpponents && chapter?.Checkpoints(state.NextBoss) != true) ReplaceBoss(state, cleared);
                return;
            case RunFightResult.Lost:
                state.Losses++;
                if (state.Losses >= Definition.MaxLosses)
                {
                    state.Status = RunStatus.Lost;
                    state.LostTo = state.NextBoss;
                    state.NextBoss = null;
                    return;
                }
                state.NextBoss = null;
                if (Definition.RewardOnLoss)
                {
                    int rewardRound = Math.Min(state.CompletedMatches, Definition.Rounds.Count);
                    state.PendingRewards = Definition.Round(rewardRound).Rewards.ToList();
                }
                Advance(state);
                return;
            case RunFightResult.Won:
                string defeatedId = state.NextBoss;
                state.BossesDefeated++;
                if (defeatedId != null) state.Defeated.Add(defeatedId);
                if (defeatedId != null && state.CheckpointBossId == defeatedId)
                {
                    state.CheckpointBossId = null;
                    state.RemainingBossHealth = null;
                }
                if (deckAdditions != null)
                    foreach (string id in deckAdditions)
                    {
                        if (Admission.CanPlay(id)) state.AddCard(id);
                        else report?.Invoke("Run deck addition refused: " + id);
                    }
                if (passiveRemovals != null)
                    foreach (string id in passiveRemovals)
                    {
                        var slot = state.DeckSlots.FirstOrDefault(card => card.IsPassive && card.CardId == id);
                        if (slot != null) state.DeckSlots.Remove(slot);
                    }
                RunBoss defeated = defeatedId == null ? null : Definition.Boss(defeatedId);
                if (defeated?.TreasureDrop != null && !state.UnlockedTreasures.Contains(defeated.TreasureDrop))
                    state.UnlockedTreasures.Add(defeated.TreasureDrop);
                var rounds = Definition.RoundsFor(state.ChapterId);
                RunRound clearedRound = rounds[state.BossesDefeated - 1];
                if (clearedRound.DeckGrants != null)
                    foreach (string granted in clearedRound.DeckGrants)
                    {
                        if (!Admission.CanPlay(granted)) { report?.Invoke("Run deck grant refused: " + granted); continue; }
                        if (!Definition.SingletonBundles || !state.Deck.Contains(granted)) state.AddCard(granted);
                    }
                state.NextBoss = null;
                if (state.BossesDefeated >= Definition.WinTargetFor(state.ChapterId))
                {
                    state.Status = RunStatus.Won;
                    return;
                }
                if (!Definition.SimulatedOpponents)
                {
                    // The next boss is chosen with the win, so the client has it while the rewards are chosen and reveals it after.
                    state.NextBoss = PickBoss(state, cleared: cleared);
                    state.BossesFought.Add(state.NextBoss);
                }
                state.PendingRewards = Definition.HealthScalesWithMatches
                    ? Definition.Round(Math.Min(state.CompletedMatches, Definition.Rounds.Count)).Rewards.ToList()
                    : clearedRound.Rewards.ToList();
                Advance(state);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(result));
        }
    }

    // index is 0-based (the client's PLAYER_CHOSEN_* values are 1-based; the save-data bridge converts).
    public void Choose(RunState state, int index)
    {
        RequireBetweenFights(state);
        RunOffer offer = state.Offer ?? throw new InvalidOperationException("No reward is offered.");
        if (index < 0 || index >= offer.Options.Count) throw new ArgumentOutOfRangeException(nameof(index));
        RunOption option = offer.Options[index];
        if (offer.Kind == RunRewardKind.PassiveTreasure)
            foreach (string id in option.Cards) state.AddCard(id, passive: true);
        else
        {
            if (offer.Kind == RunRewardKind.Loot)
            {
                string bucketId = option.BucketId;
                if (bucketId == null)
                {
                    // Pending offers from older saves have the title, but no bucket ID.
                    var matches = Definition.Buckets.Where(b => b.Class == state.Class && b.Title == option.Title).Take(2).ToList();
                    if (matches.Count == 1) bucketId = matches[0].Id;
                }
                if (bucketId != null && !state.ChosenBuckets.Contains(bucketId)) state.ChosenBuckets.Add(bucketId);
            }
            foreach (string id in option.Cards) state.AddCard(id);
            if (Definition.ForgedTreasures.Contains(QuelDelarDuels)
                && state.Deck.Contains(QuelDelarBlade) && state.Deck.Contains(QuelDelarHilt))
            {
                var bladeSlot = state.DeckSlots.FirstOrDefault(s => !s.IsPassive && s.CardId == QuelDelarBlade);
                if (bladeSlot != null) state.DeckSlots.Remove(bladeSlot);
                var hiltSlot = state.DeckSlots.FirstOrDefault(s => !s.IsPassive && s.CardId == QuelDelarHilt);
                if (hiltSlot != null) state.DeckSlots.Remove(hiltSlot);
                state.AddCard(QuelDelarDuels);
            }
        }
        state.Offer = null;
        Advance(state);
    }

    public void Retire(RunState state)
    {
        RequireBetweenFights(state);
        state.Status = RunStatus.Retired;
        state.Offer = null;
        state.PendingRewards.Clear();
        state.PendingTavernId = null;
        state.TavernFromEscape = false;
        state.NextBoss = null;
    }

    public void MarkRunEndSeen(RunState state)
    {
        Definition.RequireEnabled();
        if (state.Status == RunStatus.Active) throw new InvalidOperationException("The run has not ended.");
        state.RunEndSeen = true;
    }

    private void RequireBetweenFights(RunState state)
    {
        Definition.RequireEnabled();
        if (state == null) throw new ArgumentNullException(nameof(state));
        if (state.Definition != Definition.Id || state.DefinitionVersion != Definition.Version)
            throw new InvalidOperationException("Run " + state.Definition + " v" + state.DefinitionVersion + " is not " + Definition.Id + " v" + Definition.Version);
        if (state.Difficulty != Difficulty) throw new InvalidOperationException("Run difficulty changed.");
        Definition.ScenarioFor(state.ChapterId, Difficulty);
        if (state.Status != RunStatus.Active) throw new InvalidOperationException("The run is over (" + state.Status + ").");
    }

    // Offers the next pending reward that has options; when none is left and no boss is chosen yet, picks the next boss.
    private void Advance(RunState state)
    {
        while (state.PendingRewards.Count > 0)
        {
            RunRewardKind kind = state.PendingRewards[0];
            state.PendingRewards.RemoveAt(0);
            RunOffer offer = BuildOffer(state, kind);
            if (offer.Options.Count == 0) continue;
            state.Offer = offer;
            return;
        }
        state.PendingTavernId = Definition.Chapter(state.ChapterId)?.Taverns
            .FirstOrDefault(t => !t.OnEscape && t.AfterRound == state.BossesDefeated && !state.CompletedTavernIds.Contains(t.Id))?.Id;
        if (state.NextBoss != null || Definition.SimulatedOpponents) return;
        state.NextBoss = PickBoss(state);
        state.BossesFought.Add(state.NextBoss);
    }

    private RunOffer BuildOffer(RunState state, RunRewardKind kind)
    {
        var offer = new RunOffer { Kind = kind };
        Random random = Draw(state, OfferDraw);
        if (kind == RunRewardKind.Loot)
        {
            var buckets = Definition.Buckets.Where(b => b.Class == state.Class && Admission.Buckets.Contains(b.Id)).ToList();
            foreach (RunBucket bucket in TakeBuckets(buckets, state, random))
            {
                Random cards = Draw(state, BundleDraw);
                var option = new RunOption { BucketId = bucket.Id, Title = bucket.Title };
                IReadOnlyList<string> bundlePool = Admission.Pool(bucket);
                if (bucket.GuaranteedCard != null && !state.Deck.Contains(bucket.GuaranteedCard))
                {
                    option.Cards.Add(bucket.GuaranteedCard);
                    bundlePool = bundlePool.Where(id => id != bucket.GuaranteedCard).ToList();
                }
                int needed = RunAdmission.OfferSize - option.Cards.Count;
                IReadOnlyList<string> smart = bucket.ClassPool && classPoolPicker != null && needed > 0
                    ? classPoolPicker(state, bundlePool, needed, cards) : null;
                if (smart != null && smart.Count == needed)
                    option.Cards.AddRange(smart);
                else
                {
                    var fresh = (bucket.ClassPool || Definition.SingletonBundles)
                        ? bundlePool.Where(id => !state.Deck.Contains(id) && !option.Cards.Contains(id)).Distinct(StringComparer.Ordinal).ToList()
                        : null;
                    if (fresh != null && fresh.Count >= needed)
                        // A class-pool or singleton bundle: distinct cards the deck does not hold.
                        option.Cards.AddRange(Take(fresh, needed, cards));
                    else if (Definition.SingletonBundles)
                    {
                        if (fresh != null) option.Cards.AddRange(Take(fresh, fresh.Count, cards));
                        var remaining = bundlePool.Where(id => !option.Cards.Contains(id)).Distinct(StringComparer.Ordinal).ToList();
                        if (remaining.Count > 0) option.Cards.AddRange(Take(remaining, RunAdmission.OfferSize - option.Cards.Count, cards));
                        while (option.Cards.Count < RunAdmission.OfferSize) option.Cards.Add(bundlePool[cards.Next(bundlePool.Count)]);
                    }
                    else if (bucket.SampleDistinct || Definition.DistinctLootCards) option.Cards.AddRange(Take(bundlePool.ToList(), needed, cards));
                    else
                        // A bundle draws with replacement: the same card can appear more than once.
                        while (option.Cards.Count < RunAdmission.OfferSize) option.Cards.Add(bundlePool[cards.Next(bundlePool.Count)]);
                }
                offer.Options.Add(option);
            }
            return offer;
        }
        List<string> pool;
        if (kind == RunRewardKind.PassiveTreasure)
        {
            pool = Definition.PassiveTreasuresFor(state.Class).Where(t => Admission.PassiveTreasures.Contains(t) && IsTreasureUnlocked(state, t)
                && (Definition.RepeatablePassives.Contains(t) || !state.Passives.Contains(t))).ToList();
            if (Definition.PassivePool2.Count > 0)
            {
                bool usePool2 = state.Passives.Count >= 1;
                var tiered = pool.Where(t => usePool2 ? Definition.PassivePool2.Contains(t) : !Definition.PassivePool2.Contains(t)).ToList();
                if (tiered.Count >= RunAdmission.OfferSize) pool = tiered;
            }
        }
        else
        {
            bool hasQuelDelar = state.Deck.Contains(QuelDelarDuels);
            pool = Definition.ActiveTreasuresFor(state.Class).Where(t => Admission.ActiveTreasures.Contains(t) && IsTreasureUnlocked(state, t)
                && !Definition.ForgedTreasures.Contains(t) && !state.Deck.Contains(t)
                && (!hasQuelDelar || (t != QuelDelarBlade && t != QuelDelarHilt))).ToList();
            if (Definition.ActivePool2.Count > 0)
            {
                bool usePool2 = state.CompletedMatches >= 7;
                var tiered = pool.Where(t => t == QuelDelarBlade || t == QuelDelarHilt
                    || (usePool2 ? Definition.ActivePool2.Contains(t) : !Definition.ActivePool2.Contains(t))).ToList();
                if (tiered.Count >= RunAdmission.OfferSize) pool = tiered;
                if (usePool2)
                {
                    string missingPiece = state.Deck.Contains(QuelDelarBlade) ? QuelDelarHilt
                        : state.Deck.Contains(QuelDelarHilt) ? QuelDelarBlade : null;
                    if (missingPiece != null && pool.Contains(missingPiece) && random.Next(2) == 0)
                    {
                        var rest = pool.Where(t => t != missingPiece).ToList();
                        var picked = Take(rest, RunAdmission.OfferSize - 1, random);
                        picked.Insert(random.Next(picked.Count + 1), missingPiece);
                        foreach (string treasure in picked)
                            offer.Options.Add(new RunOption { Cards = { treasure } });
                        return offer;
                    }
                }
            }
        }
        foreach (string treasure in Take(pool, RunAdmission.OfferSize, random))
            offer.Options.Add(new RunOption { Cards = { treasure } });
        return offer;
    }

    private const string QuelDelarBlade = "LOOTA_842a";
    private const string QuelDelarHilt = "LOOTA_842b";
    private const string QuelDelarDuels = "PVPDR_SCH_Active25";

    private List<RunBucket> TakeBuckets(List<RunBucket> buckets, RunState state, Random random)
    {
        var weights = buckets.Select(b => bucketWeighter != null
            ? Math.Max(1, bucketWeighter(state, b))
            : state.ChosenBuckets.Contains(b.Id) ? b.ChosenWeight : RunDefinition.DefaultWeight).ToList();
        if (weights.Distinct().Count() <= 1) return Take(buckets, RunAdmission.OfferSize, random);

        var picked = new List<RunBucket>();
        while (picked.Count < RunAdmission.OfferSize && buckets.Count > 0)
        {
            int roll = random.Next(weights.Sum());
            int index = 0;
            while (roll >= weights[index]) roll -= weights[index++];
            picked.Add(buckets[index]);
            buckets.RemoveAt(index);
            weights.RemoveAt(index);
        }
        return picked;
    }

    private bool IsTreasureUnlocked(RunState state, string id) =>
        !Definition.LockedTreasures.Contains(id) || state.UnlockedTreasures.Contains(id);

    private IReadOnlyList<string> BossRoster(RunState state, int round, IReadOnlyCollection<string> cleared)
    {
        RunChapter chapter = Definition.Chapter(state.ChapterId);
        var roster = chapter?.BossIds;
        if (chapter?.BossesByRound != null)
        {
            roster = chapter.BossesByRound[round - 1];
            if (round < chapter.BossesByRound.Count && cleared != null)
                roster = roster.Concat(Definition.Chapters.Where(c => c != chapter && c.BossesByRound != null && cleared.Contains(c.Id))
                    .SelectMany(c => c.BossesByRound[round - 1])).Distinct(StringComparer.Ordinal).ToArray();
        }
        return roster;
    }

    private IEnumerable<RunBoss> EligibleBosses(RunState state, int round, IReadOnlyList<string> roster) =>
        Definition.BossesFor(state.ChapterId, round, roster).Where(b => b.MatchesClass(state.Class) && Admission.Bosses.Contains(b.Id));

    // A boss of the current round whose family was not fought yet this run; if every family was, any boss of the round
    // but the one just faced (a tie in a round with one boss faces it again).
    private string PickBoss(RunState state, bool preview = false, bool preserveCheckpoint = true, IReadOnlyCollection<string> cleared = null)
    {
        var roster = BossRoster(state, state.Round, cleared);
        var bosses = Definition.Bosses.Where(b => !b.TavernHost && (roster == null || roster.Contains(b.Id)));
        var round = EligibleBosses(state, state.Round, roster).Select(b => b.Id).ToList();
        if (preserveCheckpoint && round.Contains(state.CheckpointBossId) && !state.Defeated.Contains(state.CheckpointBossId))
            return state.CheckpointBossId;
        if (round.Count == 0 && AllowIncomplete)
            round = bosses.Where(b => b.MatchesClass(state.Class)
                && (IsFullCatalogFinal(state) ? b.Rounds.Contains(state.Round) : Admission.Bosses.Contains(b.Id)))
                .Select(b => b.Id).ToList();
        var candidates = BossCandidates(state, round, state.BossesFought, state.NextBoss);
        if (candidates.Count == 0)
        {
            if (preview) return null;
            throw new InvalidOperationException(Definition.Id + ": round " + state.Round + " has no admitted boss.");
        }
        var random = Draw(state, BossDraw);
        // Equal weights keep the plain uniform draw (the same picks as before weights existed).
        var weights = candidates.Select(id => Definition.Boss(id).Weight).ToList();
        if (weights.Distinct().Count() == 1) return candidates[random.Next(candidates.Count)];
        int roll = random.Next(weights.Sum());
        for (int i = 0; i < candidates.Count; i++)
        {
            if (roll < weights[i]) return candidates[i];
            roll -= weights[i];
        }
        return candidates[candidates.Count - 1];
    }

    private List<string> BossCandidates(RunState state, List<string> round, IEnumerable<string> fought, string previousBoss)
    {
        var foughtFamilies = new HashSet<string>(fought.Select(id => Definition.Boss(id)?.Family ?? id), StringComparer.Ordinal);
        var fresh = round.Where(id => !foughtFamilies.Contains(Definition.Boss(id).Family)).ToList();
        // A stage-specific roster may share bosses with later stages. Keep a complete distinct
        // assignment available, including mandatory slots, as each next boss is drawn.
        if (Definition.RoundsFor(state.ChapterId)[state.Round - 1].BossIds != null)
            fresh = fresh.Where(id => CanFillLaterRounds(state, foughtFamilies, id)).ToList();
        var candidates = fresh.Count > 0 ? fresh : round.Where(id => id != previousBoss).ToList();
        return candidates.Count > 0 ? candidates : round;
    }

    private bool CanFillLaterRounds(RunState state, HashSet<string> fought, string candidate)
    {
        var assigned = new Dictionary<string, int>(StringComparer.Ordinal);
        var future = Definition.RoundsFor(state.ChapterId).Skip(state.Round).ToArray();
        var rosters = future.Select(round => Definition.BossesFor(state.ChapterId, round.Number)
            .Where(b => Admission.Bosses.Contains(b.Id) && (state.Class == null || b.MatchesClass(state.Class))
                && b.Family != Definition.Boss(candidate).Family && !fought.Contains(b.Family))
            .Select(b => b.Family).Distinct().ToArray()).ToArray();

        bool Assign(int index, HashSet<string> visited)
        {
            foreach (string family in rosters[index])
            {
                if (!visited.Add(family)) continue;
                if (assigned.TryGetValue(family, out int previous) && !Assign(previous, visited)) continue;
                assigned[family] = index;
                return true;
            }
            return false;
        }
        return Enumerable.Range(0, rosters.Length).All(index => Assign(index, new HashSet<string>(StringComparer.Ordinal)));
    }

    private void ReplaceBoss(RunState state, IReadOnlyCollection<string> cleared, bool preserveCheckpoint = true)
    {
        state.NextBoss = PickBoss(state, preserveCheckpoint: preserveCheckpoint, cleared: cleared);
        state.BossesFought.Add(state.NextBoss);
    }

    private bool IsFullCatalogFinal(RunState state) => Definition.RequiresFullAdmission && state.Round == Definition.RoundsFor(state.ChapterId).Count;

    private static Random Draw(RunState state, long purpose) => new Random(StableSeed.Derive(state.Seed, state.Step++, purpose));

    // Up to count distinct items in a random order (partial Fisher-Yates over a copy).
    internal static List<T> Take<T>(List<T> items, int count, Random random)
    {
        var copy = items.ToList();
        int take = Math.Min(count, copy.Count);
        for (int i = 0; i < take; i++)
        {
            int j = i + random.Next(copy.Count - i);
            T swap = copy[i]; copy[i] = copy[j]; copy[j] = swap;
        }
        return copy.Take(take).ToList();
    }
}
