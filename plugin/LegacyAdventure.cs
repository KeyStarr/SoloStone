using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// A classic linear adventure (One Night in Karazhan first) as authored data: data/legacy/<id>-v1.json. Each fight is one of the
// client's own missions: the client shows its map, boss art and voice, and the engine plays the boss's hero and deck. The player
// brings a deck of their own unless the fight hands them a hero and deck. Pure model and strict parser, no client or engine types.
public enum LegacyMode { Normal, Heroic, Challenge }

public sealed class LegacyFight
{
    public string Boss, Name, Hero, PlayerHero;
    // What the boss starts with: a weapon equipped, its first Hero Power when it is not the hero card's own, a board of the fight's
    // own (0 keeps the adventure's), and who goes first (0 leaves it to chance, 1 the player, 2 the boss).
    public string NpcWeapon, NpcHeroPower;
    // NpcMana: the Mana Crystals the boss has on its first turn (0: one, as usual).
    public int Board, FirstPlayer, NpcMana;
    // The client's own mission opens without a mulligan (Mine Cart Rush), and would wait for ever on one.
    public bool SkipMulligan;
    public LegacyMode Mode;
    public int Scenario;
    // PlayerDeck is null when the player brings their own deck.
    // PlayerHand: cards the player gets beside the opening hand.
    public IReadOnlyList<string> Deck, PlayerDeck, NpcBoard, PlayerBoard, PlayerHand;
    public bool BringsDeck => PlayerDeck == null;
}

public sealed class LegacyAdventure
{
    public const string Schema = "solostone.legacy/1";
    public string Id, Name, Source;
    public int Version, Adventure, Board;
    public IReadOnlyList<int> Wings;
    public IReadOnlyList<LegacyFight> Fights;
    public string ResourceName => "SoloStone.Legacy." + Id + "-v" + Version + ".json";

    public LegacyFight Find(int scenario) => Fights.FirstOrDefault(fight => fight.Scenario == scenario);

    // NpcWorldJson.Parser must be installed (plugin: EmbeddedJson.Parse; tests: MiniJSON).
    public static LegacyAdventure Parse(string text)
    {
        var root = NpcWorldJson.Object(NpcWorldJson.Parse(text));
        if (NpcWorldJson.Text(root, "schema") != Schema) throw new InvalidDataException("Legacy adventure schema must be " + Schema);
        var client = NpcWorldJson.Object(root.TryGetValue("client", out object clientValue) ? clientValue : null);
        var adventure = new LegacyAdventure {
            Id = Required(NpcWorldJson.Text(root, "id"), "id"),
            Version = NpcWorldJson.Integer(root, "version"),
            Name = Required(NpcWorldJson.Text(root, "name"), "name"),
            Source = Required(NpcWorldJson.Text(root, "source"), "source"),
            Adventure = NpcWorldJson.Integer(client, "adventure"),
            Board = NpcWorldJson.Integer(client, "board"),
            Wings = NpcWorldJson.List(client, "wings").Cast<object>().Select(wing => Convert.ToInt32(wing, CultureInfo.InvariantCulture)).ToList(),
        };
        if (adventure.Version <= 0 || adventure.Adventure <= 0 || adventure.Board <= 0 || adventure.Wings.Count == 0 || adventure.Wings.Any(wing => wing <= 0))
            throw new InvalidDataException("version, client.adventure, client.board and client.wings must be positive");
        var fights = new List<LegacyFight>();
        foreach (object item in NpcWorldJson.List(root, "fights"))
        {
            var row = NpcWorldJson.Object(item);
            var fight = new LegacyFight {
                Boss = Required(NpcWorldJson.Text(row, "boss"), "fights.boss"),
                Name = Required(NpcWorldJson.Text(row, "name"), "fights.name"),
                Mode = ModeOf(NpcWorldJson.Text(row, "mode")),
                Scenario = NpcWorldJson.Integer(row, "scenario"),
                Hero = CardId(NpcWorldJson.Text(row, "hero"), "fights.hero"),
                Deck = Cards(row, "deck", empty: true),
                PlayerDeck = row.ContainsKey("playerDeck") ? Cards(row, "playerDeck") : null,
                NpcBoard = row.ContainsKey("npcBoard") ? Cards(row, "npcBoard") : null,
                PlayerBoard = row.ContainsKey("playerBoard") ? Cards(row, "playerBoard") : null,
                PlayerHand = row.ContainsKey("playerHand") ? Cards(row, "playerHand") : null,
                NpcWeapon = row.ContainsKey("npcWeapon") ? CardId(NpcWorldJson.Text(row, "npcWeapon"), "fights.npcWeapon") : null,
                NpcHeroPower = row.ContainsKey("npcHeroPower") ? CardId(NpcWorldJson.Text(row, "npcHeroPower"), "fights.npcHeroPower") : null,
                Board = row.ContainsKey("board") ? NpcWorldJson.Integer(row, "board") : 0,
                NpcMana = row.ContainsKey("npcMana") ? NpcWorldJson.Integer(row, "npcMana") : 0,
                FirstPlayer = row.ContainsKey("firstPlayer") ? NpcWorldJson.Integer(row, "firstPlayer") : 0,
                SkipMulligan = NpcWorldJson.Boolean(row, "skipMulligan", false),
            };
            if (fight.NpcMana < 0 || fight.NpcMana > 10) throw new InvalidDataException("fights.npcMana must be 1 to 10");
            if (fight.FirstPlayer < 0 || fight.FirstPlayer > 2) throw new InvalidDataException("fights.firstPlayer must be 1 (the player) or 2 (the boss)");
            string hero = NpcWorldJson.Text(row, "playerHero", false);
            fight.PlayerHero = hero == null ? null : CardId(hero, "fights.playerHero");
            if (fight.Scenario <= 0) throw new InvalidDataException("fights.scenario must be positive");
            if ((fight.PlayerHero == null) != (fight.PlayerDeck == null)) throw new InvalidDataException(fight.Scenario + ": a given deck and a given hero come together");
            if (fights.Any(other => other.Scenario == fight.Scenario)) throw new InvalidDataException("Scenario listed twice: " + fight.Scenario);
            fights.Add(fight);
        }
        if (fights.Count == 0) throw new InvalidDataException("A legacy adventure has fights");
        adventure.Fights = fights;
        return adventure;
    }

    // "EX1_277" is one copy, "EX1_277*2" two.
    private static IReadOnlyList<string> Cards(IDictionary<string, object> row, string field, bool empty = false)
    {
        var cards = new List<string>();
        foreach (string entry in NpcWorldJson.Strings(row, field, true))
        {
            int star = entry.IndexOf('*'), copies = 1;
            if (star >= 0 && (!int.TryParse(entry.Substring(star + 1), NumberStyles.None, CultureInfo.InvariantCulture, out copies) || copies < 2))
                throw new InvalidDataException(field + ": invalid count " + entry);
            string id = CardId(star < 0 ? entry : entry.Substring(0, star), field);
            for (int i = 0; i < copies; i++) cards.Add(id);
        }
        // A boss may have no deck at all (Patchwerk, Temple Escape); every other list is left out instead.
        if (cards.Count == 0 && !empty) throw new InvalidDataException(field + " is empty");
        return cards;
    }

    private static LegacyMode ModeOf(string value)
    {
        switch (value)
        {
            case "normal": return LegacyMode.Normal;
            case "heroic": return LegacyMode.Heroic;
            case "challenge": return LegacyMode.Challenge;
            default: throw new InvalidDataException("fights.mode: unknown mode " + value);
        }
    }

    private static string Required(string value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidDataException(field + " is required") : value;

    private static string CardId(string value, string field)
    {
        Required(value, field);
        if (value.Any(c => !(char.IsLetterOrDigit(c) || c == '_'))) throw new InvalidDataException(field + ": invalid card id " + value);
        return value;
    }
}
