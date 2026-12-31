using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

// A boss brawl (the Dark Wanderer first) as authored data: data/boss-brawls/<id>-v1.json. A variant is one run of the
// brawl against a boss, in one or two phases, with its own deck, starting secrets and client ids. Retail served these
// from its servers; they are authored from the public source the file names. Pure model and strict parser, no client
// or engine types.
public sealed class BossBrawlPhase
{
    // The boss hero and hero power for this phase, the boss health, and the boss deck. The deck may be empty or hold
    // any positive count; every entry must be a card id.
    public string Hero, HeroPower;
    public int Health;
    public IReadOnlyList<string> Deck;
    // Secrets the boss may start with. StartingSecretCount 0 uses all of them; a positive count picks that many
    // distinct random secrets from this list.
    public IReadOnlyList<string> StartingSecrets = Array.Empty<string>();
    public int StartingSecretCount;
}

public sealed class BossBrawlVariant
{
    public string Id, Name, Description, CompleteBanner, Source;
    public int Mode, Scenario, Wing, Board, BossCardBack, RewardCardBack;
    // Optional card ids: a hero skin for the reward, and a hero skin for the secret level (phase 2).
    public string RewardHeroSkin, SecretLevelHeroSkin;
    // Non-negative; 2 means the first turn starts at 3 mana.
    public int PlayerStartingMana, BossStartingMana;
    public bool PlayerFirst = true, BossCoin, PersistentBossHealth;
    public IReadOnlyList<string> BannedCards = Array.Empty<string>();
    // Phase2 is optional: a single-phase variant leaves it null.
    public BossBrawlPhase Phase1, Phase2;

    // Every card a variant can name, in phase order: hero, hero power, deck, then starting secrets, for phase 1 and
    // then phase 2. Distinct and non-null.
    public IEnumerable<string> AllCards()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (BossBrawlPhase phase in new[] { Phase1, Phase2 })
        {
            if (phase == null) continue;
            if (phase.Hero != null && seen.Add(phase.Hero)) yield return phase.Hero;
            if (phase.HeroPower != null && seen.Add(phase.HeroPower)) yield return phase.HeroPower;
            if (phase.Deck != null)
                foreach (string card in phase.Deck)
                    if (card != null && seen.Add(card)) yield return card;
            if (phase.StartingSecrets != null)
                foreach (string card in phase.StartingSecrets)
                    if (card != null && seen.Add(card)) yield return card;
        }
    }
}

public sealed class BossBrawlDefinition
{
    public const string Schema = "solostone.boss-brawl/1";
    public string Id, Name, Description, Source, ChooserArtCard;
    public int Version, Adventure, ChooserSortOrder, ChooserTemplateAdventure, ChooserTemplateMode;
    public IReadOnlyList<BossBrawlVariant> Variants;
    public string ResourceName => "SoloStone.BossBrawls." + Id + "-v" + Version + ".json";

    public BossBrawlVariant VariantForMode(int mode) =>
        Variants?.FirstOrDefault(variant => variant != null && variant.Mode == mode);

    public BossBrawlVariant VariantForScenario(int scenario) =>
        Variants?.FirstOrDefault(variant => variant != null && variant.Scenario == scenario);

    public IEnumerable<int> AllWings()
    {
        if (Variants != null)
            foreach (BossBrawlVariant variant in Variants)
                if (variant != null) yield return variant.Wing;
    }

    // NpcWorldJson.Parser must be installed (plugin: EmbeddedJson.Parse; tests: MiniJSON).
    public static BossBrawlDefinition Parse(string text)
    {
        var root = NpcWorldJson.Object(NpcWorldJson.Parse(text));
        if (NpcWorldJson.Text(root, "schema") != Schema) throw new InvalidDataException("Boss brawl definition schema must be " + Schema);
        var client = NpcWorldJson.Object(root.TryGetValue("client", out object clientValue) ? clientValue : null);
        var definition = new BossBrawlDefinition {
            Id = Required(NpcWorldJson.Text(root, "id"), "id"),
            Version = Positive(NpcWorldJson.Integer(root, "version"), "version"),
            Name = Required(NpcWorldJson.Text(root, "name"), "name"),
            Description = Required(NpcWorldJson.Text(root, "description"), "description"),
            Source = Required(NpcWorldJson.Text(root, "source"), "source"),
            Adventure = Positive(NpcWorldJson.Integer(client, "adventure"), "client.adventure"),
            ChooserSortOrder = NonNegative(NpcWorldJson.Integer(client, "chooserSortOrder"), "client.chooserSortOrder"),
            ChooserTemplateAdventure = Positive(NpcWorldJson.Integer(client, "chooserTemplateAdventure"), "client.chooserTemplateAdventure"),
            ChooserTemplateMode = Positive(NpcWorldJson.Integer(client, "chooserTemplateMode"), "client.chooserTemplateMode"),
            ChooserArtCard = CardId(NpcWorldJson.Text(client, "chooserArtCard"), "client.chooserArtCard"),
        };
        var variants = new List<BossBrawlVariant>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var modes = new HashSet<int>();
        var scenarios = new HashSet<int>();
        var wings = new HashSet<int>();
        foreach (object item in NpcWorldJson.List(root, "variants"))
        {
            var variant = ParseVariant(item, "variants");
            if (!ids.Add(variant.Id)) throw new InvalidDataException("variants: duplicate id " + variant.Id);
            if (!modes.Add(variant.Mode)) throw new InvalidDataException("variants: duplicate mode " + variant.Mode);
            if (!scenarios.Add(variant.Scenario)) throw new InvalidDataException("variants: duplicate scenario " + variant.Scenario);
            if (!wings.Add(variant.Wing)) throw new InvalidDataException("variants: duplicate wing " + variant.Wing);
            variants.Add(variant);
        }
        if (variants.Count == 0) throw new InvalidDataException("A boss brawl needs at least one variant.");
        definition.Variants = variants;
        return definition;
    }

    private static BossBrawlVariant ParseVariant(object value, string field)
    {
        var row = NpcWorldJson.Object(value);
        string rewardHeroSkin = NpcWorldJson.Text(row, "rewardHeroSkin", false);
        string secretLevelHeroSkin = NpcWorldJson.Text(row, "secretLevelHeroSkin", false);
        var bannedCards = NpcWorldJson.Strings(row, "bannedCards", false)
            .Select(id => CardId(id, field + ".bannedCards")).ToList();
        if (bannedCards.Distinct(StringComparer.Ordinal).Count() != bannedCards.Count)
            throw new InvalidDataException(field + ".bannedCards: duplicate card id.");
        return new BossBrawlVariant {
            Id = Required(NpcWorldJson.Text(row, "id"), field + ".id"),
            Name = Required(NpcWorldJson.Text(row, "name"), field + ".name"),
            Description = Required(NpcWorldJson.Text(row, "description"), field + ".description"),
            CompleteBanner = Required(NpcWorldJson.Text(row, "completeBanner"), field + ".completeBanner"),
            Source = Required(NpcWorldJson.Text(row, "source"), field + ".source"),
            Mode = Positive(NpcWorldJson.Integer(row, "mode"), field + ".mode"),
            Scenario = Positive(NpcWorldJson.Integer(row, "scenario"), field + ".scenario"),
            Wing = Positive(NpcWorldJson.Integer(row, "wing"), field + ".wing"),
            Board = Positive(NpcWorldJson.Integer(row, "board"), field + ".board"),
            BossCardBack = Positive(NpcWorldJson.Integer(row, "bossCardBack"), field + ".bossCardBack"),
            RewardCardBack = Positive(NpcWorldJson.Integer(row, "rewardCardBack"), field + ".rewardCardBack"),
            RewardHeroSkin = rewardHeroSkin == null ? null : CardId(rewardHeroSkin, field + ".rewardHeroSkin"),
            SecretLevelHeroSkin = secretLevelHeroSkin == null ? null : CardId(secretLevelHeroSkin, field + ".secretLevelHeroSkin"),
            PlayerStartingMana = NonNegative(NpcWorldJson.Integer(row, "playerStartingMana"), field + ".playerStartingMana"),
            BossStartingMana = NonNegative(NpcWorldJson.Integer(row, "bossStartingMana"), field + ".bossStartingMana"),
            PlayerFirst = NpcWorldJson.Boolean(row, "playerFirst", true),
            BossCoin = NpcWorldJson.Boolean(row, "bossCoin", false),
            PersistentBossHealth = NpcWorldJson.Boolean(row, "persistentBossHealth", false),
            BannedCards = bannedCards,
            Phase1 = ParsePhase(row.TryGetValue("phase1", out object phase1Value) ? phase1Value : null, field + ".phase1"),
            Phase2 = row.TryGetValue("phase2", out object phase2Value) && phase2Value != null
                ? ParsePhase(phase2Value, field + ".phase2") : null,
        };
    }

    private static BossBrawlPhase ParsePhase(object value, string field)
    {
        var row = NpcWorldJson.Object(value);
        var deck = NpcWorldJson.Strings(row, "deck", true).Select(id => CardId(id, field + ".deck")).ToList();
        var startingSecrets = NpcWorldJson.Strings(row, "startingSecrets", false)
            .Select(id => CardId(id, field + ".startingSecrets")).ToList();
        if (startingSecrets.Distinct(StringComparer.Ordinal).Count() != startingSecrets.Count)
            throw new InvalidDataException(field + ".startingSecrets: duplicate card id.");
        int startingSecretCount = NonNegative(NpcWorldJson.Integer(row, "startingSecretCount", 0), field + ".startingSecretCount");
        if (startingSecretCount > startingSecrets.Count)
            throw new InvalidDataException(field + ".startingSecretCount: " + startingSecretCount + " exceeds the " + startingSecrets.Count + " starting secrets.");
        return new BossBrawlPhase {
            Hero = CardId(NpcWorldJson.Text(row, "hero"), field + ".hero"),
            HeroPower = CardId(NpcWorldJson.Text(row, "heroPower"), field + ".heroPower"),
            Health = Positive(NpcWorldJson.Integer(row, "health"), field + ".health"),
            Deck = deck,
            StartingSecrets = startingSecrets,
            StartingSecretCount = startingSecretCount,
        };
    }

    private static string Required(string value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidDataException(field + " is required") : value;

    private static string CardId(string value, string field)
    {
        Required(value, field);
        if (value.Any(c => !(char.IsLetterOrDigit(c) || c == '_'))) throw new InvalidDataException(field + ": invalid card id " + value);
        return value;
    }

    private static int Positive(int value, string field) =>
        value <= 0 ? throw new InvalidDataException(field + " must be positive") : value;

    private static int NonNegative(int value, string field) =>
        value < 0 ? throw new InvalidDataException(field + " must be non-negative") : value;
}

// Plugin-only: the boss brawls this build ships, embedded as SoloStone.BossBrawls.<id>-v<n>.json and parsed once, on first use.
internal static class BossBrawlCatalog
{
    private const string Prefix = "SoloStone.BossBrawls.";
    private static readonly Lazy<IReadOnlyList<BossBrawlDefinition>> all = new Lazy<IReadOnlyList<BossBrawlDefinition>>(Load);

    // Test seam (CI suites only): stands in for the shipped catalog. Null restores the embedded catalog.
    internal static IReadOnlyList<BossBrawlDefinition> TestOverride;

    internal static IReadOnlyList<BossBrawlDefinition> All => TestOverride ?? all.Value;

    internal static BossBrawlDefinition ForAdventure(int adventure) =>
        adventure == 0 ? null : All.FirstOrDefault(definition => definition.Adventure == adventure);

    internal static (BossBrawlDefinition Definition, BossBrawlVariant Variant)? ForSelection(int adventure, int mode) =>
        ForAdventure(adventure) is { } definition && definition.VariantForMode(mode) is { } variant
            ? (definition, variant) : null;

    internal static (BossBrawlDefinition Definition, BossBrawlVariant Variant)? ForScenario(int scenario)
    {
        if (scenario == 0) return null;
        foreach (BossBrawlDefinition definition in All)
            if (definition.VariantForScenario(scenario) is { } variant) return (definition, variant);
        return null;
    }

    internal static bool OwnsWing(int wing) =>
        wing != 0 && All.Any(definition => definition.AllWings().Contains(wing));

    private static IReadOnlyList<BossBrawlDefinition> Load()
    {
        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = EmbeddedJson.Parse;
        var assembly = Assembly.GetExecutingAssembly();
        var entries = new List<(string Name, BossBrawlDefinition Definition)>();
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal))
            using (Stream stream = assembly.GetManifestResourceStream(name))
            using (var reader = new StreamReader(stream))
                entries.Add((name, BossBrawlDefinition.Parse(reader.ReadToEnd())));
        return CheckDefinitions(entries);
    }

    // The checks between a catalog's definitions, apart from where they are read (Load: the embedded resources; the
    // suites: definitions of their own). Each resource must hold the definition it is named for, and no two
    // definitions may share a boss brawl id, an adventure, a scenario or a wing: the client asks about wings one at
    // a time (OwnsWing), so a shared wing would answer for both brawls.
    internal static IReadOnlyList<BossBrawlDefinition> CheckDefinitions(IEnumerable<(string Name, BossBrawlDefinition Definition)> entries)
    {
        var definitions = new List<BossBrawlDefinition>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var adventures = new HashSet<int>();
        var scenarios = new HashSet<int>();
        var wings = new HashSet<int>();
        foreach ((string name, BossBrawlDefinition definition) in entries)
        {
            if (definition == null) throw new InvalidDataException(name + ": missing boss brawl definition.");
            if (definition.ResourceName != name) throw new InvalidDataException(name + " holds " + definition.ResourceName);
            if (!ids.Add(definition.Id)) throw new InvalidDataException(name + ": duplicate boss brawl id " + definition.Id);
            if (!adventures.Add(definition.Adventure)) throw new InvalidDataException(name + ": duplicate adventure " + definition.Adventure);
            if (definition.Variants != null)
                foreach (BossBrawlVariant variant in definition.Variants)
                {
                    if (variant == null) throw new InvalidDataException(name + ": missing boss brawl variant.");
                    if (!scenarios.Add(variant.Scenario)) throw new InvalidDataException(name + ": scenario " + variant.Scenario + " belongs to two boss brawls");
                    if (!wings.Add(variant.Wing)) throw new InvalidDataException(name + ": wing " + variant.Wing + " belongs to two boss brawls");
                }
            definitions.Add(definition);
        }
        return definitions;
    }
}
