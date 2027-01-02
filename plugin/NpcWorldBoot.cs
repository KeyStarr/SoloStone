using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;

// Plugin-only (not linked into tests/harness). Loads data/npc/*.json from embedded resources with the strict
// Unity-Mono-safe EmbeddedJson parser and installs NpcWorldRuntime. Called once from ClientBridge.Initialize (seam S11).
internal static class NpcWorldBoot
{
    internal static string Read(string resourceName)
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException("Missing embedded resource: " + resourceName))
        using (var reader = new StreamReader(stream))
            return reader.ReadToEnd();
    }

    internal static NpcWorldCatalogs LoadCatalogs() => LoadCatalogs(null, null);

    // casual: its decks join the ranked library (admission "casual": never generated, matched or inferred on the ladder).
    // arena (#6): its drafted decks join the library too (admission "arena": likewise never served by the ladder or Casual).
    internal static NpcWorldCatalogs LoadCatalogs(CasualDeckCatalog casual, ArenaDeckCatalog arena)
    {
        NpcWorldJson.Parser = EmbeddedJson.Parse;
        var ranked = NpcDeckLibrary.Parse(Read(NpcDeckLibrary.ResourceName));
        var withCasual = casual == null ? ranked : casual.MergeInto(ranked);
        return new NpcWorldCatalogs(arena == null ? withCasual : arena.MergeInto(withCasual),
            SkillCatalog.Parse(Read(SkillCatalog.ResourceName)), PersonalityCatalog.Parse(Read(PersonalityCatalog.ResourceName)),
            NpcNotables.Parse(Read(NpcNotables.ResourceName)), NpcNameTables.Parse(Read(NpcNameTables.ResourceName)),
            NpcCosmeticPool.Parse(Read(NpcCosmeticPool.ResourceName)));
    }

    // Seam S11 startup entry (ClientBridge.Initialize, after SelectedProfile.Initialize). Points every world diagnostics sink
    // at the plugin log (rate limited), then generates and installs the world with its client seams. A failed boot logs
    // once and leaves every hook null, so ladder play keeps today's opponents (LocalDecks.NextOpponent).
    internal static bool TryInstall(Action<string> log)
    {
        var limited = NpcWorldRuntime.RateLimited(log);
        NpcCatalog.ProfileHookFailed = error => limited?.Invoke("NpcCatalog.ForDeck hook failed: " + error.GetType().Name + ": " + error.Message);
        NpcPopulationRules.Log = limited;
        DeckPlans.SeamLog = limited;
#if ENGINE_SOURCE
        FairBotState.HistoryLimitLog = limited;
#endif
        LocalDecks.ExternalDecksLog = limited;
        CasualDeckCatalog casual = null;
        try { NpcWorldJson.Parser = EmbeddedJson.Parse; casual = CasualDeckCatalog.Parse(Read(CasualDeckCatalog.ResourceName)); }
        catch (Exception failure) { limited?.Invoke("npc-world casual catalog unavailable: " + failure.Message); }
        ArenaDeckCatalog arena = null;
        try { NpcWorldJson.Parser = EmbeddedJson.Parse; arena = ArenaDeckCatalog.Parse(Read(ArenaDeckCatalog.ResourceName)); }
        catch (Exception failure) { limited?.Invoke("npc-world arena catalog unavailable: " + failure.Message); }
        bool installed = NpcWorldRuntime.TryInstallClient(() => NpcWorld.Generate(LoadCatalogs(casual, arena)), PendingNpcForDeck, log, casual, arena);
        if (installed && ClassicCompatibility.Enabled && LocalDecks.ClassicStarters.Count != 0)
        {
            try { InstallClassic(limited); }
            catch (Exception failure) when (!(failure is OutOfMemoryException)) {
                limited?.Invoke("npc-world Classic catalog unavailable: " + failure.Message);
            }
        }
        if (installed && LocalDecks.WildEnabled)
        {
            try { InstallWild(); }
            catch (Exception failure) when (!(failure is OutOfMemoryException)) {
                limited?.Invoke("npc-world Wild catalog unavailable: " + failure.Message);
            }
        }
        return installed;
    }

    private static void InstallWild() => InstallWild(new WildField(LocalDecks.Era, Brew()));

    private static void InstallWild(WildField field)
    {
        var ready = prepared;
        prepared = default;
        NpcWorldRuntime.InstallWild(ready.Library != null && ready.Field.Equals(field) ? ready.Library.GetAwaiter().GetResult() : WildLibrary(field));
        installed = field;
    }

    // Who the Wild queue holds: an era (null = all Wild) and, for an era, which round of home-made decks.
    private readonly struct WildField : IEquatable<WildField>
    {
        internal readonly string Era;
        internal readonly int Brew;
        internal WildField(string era, int brew) { Era = era; Brew = era == null ? 0 : brew; }
        public bool Equals(WildField other) => Era == other.Era && Brew == other.Brew;
    }

    private static WildField installed;
    private static (WildField Field, System.Threading.Tasks.Task<NpcDeckLibrary> Library) prepared;

    private static int Brew()
    {
        var profile = LocalLadder.Profile;
        return profile == null ? 0 : (profile.WildRankedHistory.Count + profile.WildCasualHistory.Count) / EraDecks.MatchesPerBrew;
    }

    private static NpcDeckLibrary WildLibrary(WildField field) => field.Era == null
        ? NpcDeckLibrary.Parse(Read("SoloStone.Npc.wild-decks-v1.json"))
        : EraDecks.Library(Read(EraDecks.ResourceName), field.Era, StableSeed.Derive(NpcWorldRuntime.World.WorldSeed, field.Brew));

    // The option was changed, or a finished match made new home-made decks due: build the era's opponents on a worker, so the
    // next Wild match does not wait for them.
    internal static void PrepareWildEra()
    {
        var field = new WildField(LocalDecks.Era, Brew());
        if (!NpcWorldRuntime.Installed || field.Equals(installed) || prepared.Library != null && prepared.Field.Equals(field)) return;
        prepared = (field, System.Threading.Tasks.Task.Run(() => WildLibrary(field)));
    }

    // Before a Wild match: the opponents of the selected era. A rematch keeps its opponent's round of decks. Throws when they
    // cannot be built, so a match never starts against decks of another era.
    internal static void UseWildEra(bool rematch)
    {
        if (!NpcWorldRuntime.Installed) return;
        var field = new WildField(LocalDecks.Era, rematch && installed.Era == LocalDecks.Era ? installed.Brew : Brew());
        if (!field.Equals(installed)) InstallWild(field);
    }

    // Arena opponents of an era. The Arena screen prepares them on a worker while the player drafts.
    private static string eraArena;
    private static (string Era, System.Threading.Tasks.Task<ArenaDeckCatalog> Catalog) preparedArena;

    internal static void PrepareEraArena(string era)
    {
        if (!NpcWorldRuntime.Installed || era == eraArena && NpcWorldRuntime.EraArena != null || preparedArena.Era == era) return;
        long seed = NpcWorldRuntime.World.WorldSeed;
        preparedArena = (era, System.Threading.Tasks.Task.Run(() => EraArenaDecks.Catalog(era, seed)));
    }

    internal static ArenaMatchmaker EraArena(string era)
    {
        if (!NpcWorldRuntime.Installed) return null;
        if (era == eraArena && NpcWorldRuntime.EraArena != null) return NpcWorldRuntime.EraArena;
        PrepareEraArena(era);
        var ready = preparedArena;
        preparedArena = default;
        NpcWorldRuntime.InstallEraArena(ready.Catalog.GetAwaiter().GetResult());
        eraArena = era;
        return NpcWorldRuntime.EraArena;
    }

    private static void InstallClassic(Action<string> log)
    {
        var library = NpcDeckLibrary.Parse(Read("SoloStone.Npc.classic-decks-v1.json"));
        // Classic Arena drafts (npc-arena-classic-*) join the Classic library; a catalog that cannot be read only costs
        // Classic Arena opponents, never the Classic ladder.
        ArenaDeckCatalog arenaClassic = null;
        try { NpcWorldJson.Parser = EmbeddedJson.Parse; arenaClassic = ArenaDeckCatalog.Parse(Read(ArenaDeckCatalog.ClassicResourceName)); }
        catch (Exception failure) when (!(failure is OutOfMemoryException)) {
            log?.Invoke("npc-world Classic arena catalog unavailable: " + failure.Message);
        }
        try { NpcWorldRuntime.InstallClassic(WithClassicRecipes(library), arenaClassic); return; }
        catch (Exception failure) when (!(failure is OutOfMemoryException)) {
            log?.Invoke("npc-world Classic recipe adaptation unavailable: " + failure.Message);
        }
        NpcWorldRuntime.InstallClassic(library, arenaClassic);
    }

    private static NpcDeckLibrary WithClassicRecipes(NpcDeckLibrary library)
    {
        var adapted = library.Decks.Where(d => d.Id == "npc-classic-beast-tracker" || d.Id == "npc-classic-apprentice-burn"
            || d.Id == "npc-classic-recruit-captain").Select(budget => {
                var templates = NativeClassicRecipes.ForClass((TAG_CLASS)LocalDecks.HeroClass(budget.Hero));
                // Pick the closest native theme to the budget list; stable template IDs break ties in every language.
                var ids = new HashSet<string>(budget.Cards.Select(c => c.Id));
                var template = templates.OrderByDescending(t => t.m_cardIds.Where(p => ids.Contains(p.Key)).Sum(p => p.Value))
                    .ThenBy(t => t.m_deckTemplateId).FirstOrDefault();
                if (template == null) return null;
                return NpcDeckLibrary.BudgetRecipe(budget, template.m_cardIds.OrderBy(p => p.Key, StringComparer.Ordinal)
                    .SelectMany(p => Enumerable.Repeat(p.Key, p.Value)));
            });
        return new NpcDeckLibrary(library.Schema, library.LibraryVersion, library.ActiveMeta, library.Decks.Concat(adapted.Where(d => d != null)));
    }

    // The saved, unsettled match's NPC when it plays this deck (pins and names the deck while NpcWorldRuntime.Active is
    // unset). Normal builds settle an interrupted pending match as Abandoned at profile open, before this boot runs.
    private static string PendingNpcForDeck(string deckId)
    {
        var pending = LocalLadder.Profile?.Pending;
        return pending != null && pending.NpcId != null && (pending.NpcDeckId ?? pending.Opponent) == deckId ? pending.NpcId : null;
    }
}
