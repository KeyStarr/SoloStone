using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

// ---- the engine's own override: printed values, tags, clamping, weapons -------------------------------------------
var yeti = Cards.FromId("CS2_182");
Check(yeti.Cost == 4 && yeti.ATK == 4 && yeti.Health == 5, "shipped Yeti is 4/4/5");

yeti.ApplyUserOverride(1, 7, 9);
Check(yeti.Cost == 1 && yeti.ATK == 7 && yeti.Health == 9, "override reaches the properties");
Check(yeti.Tags[GameTag.COST] == 1 && yeti.Tags[GameTag.ATK] == 7 && yeti.Tags[GameTag.HEALTH] == 9,
    "override reaches the tags an entity copies");
Check(yeti.HasUserOverride && yeti.PrintedCost == 4 && yeti.PrintedAttack == 4 && yeti.PrintedHealth == 5,
    "the shipped values stay readable while an edit is applied");

yeti.ApplyUserOverride(-5, -5, 0);
Check(yeti.Cost == 0 && yeti.ATK == 0 && yeti.Health == 1, "values are clamped to the editor's range");

yeti.ClearUserOverride();
Check(yeti.Cost == 4 && yeti.ATK == 4 && yeti.Health == 5 && !yeti.HasUserOverride, "clear restores the shipped card");
Check(yeti.Tags[GameTag.COST] == 4 && yeti.Tags[GameTag.ATK] == 4 && yeti.Tags[GameTag.HEALTH] == 5,
    "clear restores the tags too");

var axe = Cards.FromId("CS2_106");
Check(axe.Type == CardType.WEAPON, "fixture is a weapon");
int shippedDurability = axe.Tags[GameTag.DURABILITY];
axe.ApplyUserOverride(null, 5, 4);
Check(axe.ATK == 5 && axe.Tags[GameTag.DURABILITY] == 4, "a weapon's health member is its durability");
Check(!axe.Tags.ContainsKey(GameTag.HEALTH), "a weapon's health tag is not rewritten with durability");
axe.ClearUserOverride();
Check(axe.ATK == 3 && axe.Tags[GameTag.DURABILITY] == shippedDurability, "weapon clear restores attack and durability");

var hero = Cards.FromId("HERO_08");
Check(hero.Type == CardType.HERO, "fixture is a hero");
int heroAttack = hero.ATK;
hero.ApplyUserOverride(2, 50, 50);
Check(hero.Cost == 2 && hero.ATK == heroAttack, "a hero's cost can change; its printed stats cannot");
hero.ClearUserOverride();

// ---- the plugin store: rows, equality with the shipped value, load and reset --------------------------------------
CardOverrides.ResetAll();
Check(!CardOverrides.Any, "an empty store has no rows");
Check(CardOverrides.Set("CS2_182", 1, null, null), "setting a cost");
Check(Cards.FromId("CS2_182").Cost == 1, "the store applies to the definition at once");
CardOverrides.Effective("CS2_182", out int effectiveCost, out int effectiveAttack, out int effectiveHealth, out bool edited);
Check(effectiveCost == 1 && effectiveAttack == 4 && effectiveHealth == 5 && edited, "Effective reports the played values");

var snapshot = CardOverrides.Snapshot();
Check(snapshot.Count == 1 && snapshot[0].Cost == 1 && snapshot[0].Attack == null && snapshot[0].Health == null,
    "a snapshot holds exactly the edited members");
snapshot[0].Cost = 50;
Check(CardOverrides.Snapshot()[0].Cost == 1, "a snapshot is a copy, not the live row");

CardOverrides.Set("CS2_182", 4, null, null);
Check(!CardOverrides.Any, "setting a value back to the shipped one removes the edit");
Check(Cards.FromId("CS2_182").Cost == 4 && !Cards.FromId("CS2_182").HasUserOverride, "and restores the definition");

CardOverrides.Load(new[]
{
    new LocalCardOverride { Id = "NOT_A_CARD", Cost = 1 },
    new LocalCardOverride { Id = "CS2_182", Attack = 6 },
});
Check(CardOverrides.Rows.Count == 1 && CardOverrides.Rows[0].Id == "CS2_182", "a row for an unknown card is dropped");
Check(Cards.FromId("CS2_182").ATK == 6, "a loaded row is applied");

CardOverrides.Load(null);
Check(!CardOverrides.Any && Cards.FromId("CS2_182").ATK == 4, "loading nothing clears every edit");

// ---- the description is generated from the actual effect values, never edited separately -------------------------
CardOverrides.Load(null);
const string bashText = "Deal $3 damage.\nGain 3 Armor.";
Check(CardEffectText.Apply("CORE_AT_064", "enUS", bashText) == bashText, "an unedited description is unchanged");
CardOverrides.SetEffect("CORE_AT_064", "damage:3", 5, 3);
Check(CardEffectText.Apply("CORE_AT_064", "enUS", bashText) == "Deal $5 damage.\nGain 3 Armor.",
    "the damage edit updates only the damage number in the English template");
CardOverrides.SetEffect("CORE_AT_064", "armor:3", 7, 3);
Check(CardEffectText.Apply("CORE_AT_064", "enUS", bashText) == "Deal $5 damage.\nGain 7 Armor.",
    "editing both same-valued numbers keeps their roles: damage 5 and Armor 7");
Check(CardEffectText.Apply("CORE_AT_064", "zhCN", "造成$3点伤害。获得3点护甲值。") == "造成$5点伤害。获得7点护甲值。",
    "the Chinese description follows the same actual effect values");
CardOverrides.ResetAll();
Check(CardEffectText.Apply("CORE_AT_064", "enUS", bashText) == bashText, "removing the edits restores the shipped description");

CardOverrides.SetEffect("FIR_939", "damage:2", 4, 2);
Check(CardEffectText.Apply("FIR_939", "zhCN", "造成$2点伤害。") == "造成$4点伤害。",
    "a Chinese damage number is rewritten without translating the description");
CardOverrides.ResetAll();

CardOverrides.SetEffect("EDR_459", "damage:3", 4, 3);
Check(CardEffectText.Apply("EDR_459", "enUS", "Deal 3 damage to all other friendly minions. Deathrattle: Deal 3 damage to all enemy minions.") ==
    "Deal 4 damage to all other friendly minions. Deathrattle: Deal 4 damage to all enemy minions.",
    "both damage clauses of the card follow its one damage slot");
CardOverrides.ResetAll();

CardOverrides.SetEffect("EDR_471", "armor:1", 2, 1);
Check(CardEffectText.Apply("EDR_471", "frFR", "il gagne +1 ATQ et vous gagnez 1 point d’armure.") ==
    "il gagne +1 ATQ et vous gagnez 2 point d’armure.",
    "French EDR_471 has Attack before Armor: only the second 1 is the Armor slot");
Check(CardEffectText.Apply("EDR_471", "enUS", "gain 1 Armor and give this minion +1 Attack.") ==
    "gain 2 Armor and give this minion +1 Attack.", "English EDR_471 maps the Armor slot to its first 1");
CardOverrides.ResetAll();

CardOverrides.SetEffect("JAIL_386", "armor:2", 3, 2);
CardOverrides.SetEffect("JAIL_386", "add:JAIL_386t:5", 7, 5);
CardOverrides.SetEffect("JAIL_386", "gear.armor:2", 4, 2);
Check(CardEffectText.Apply("JAIL_386", "zhCN",
    "获得2点护甲值。将五张夺得装备洗入你的牌库。当抽到夺得装备时，获得2点护甲值。") ==
    "获得3点护甲值。将7张夺得装备洗入你的牌库。当抽到夺得装备时，获得4点护甲值。",
    "JAIL_386 syncs its first Armor, its worded count and its Gear Armor independently");
Check(CardEffectText.Apply("JAIL_386", "enUS",
    "Gain 2 Armor. Shuffle five Gear spells into your deck that give 2 Armor when drawn.") ==
    "Gain 3 Armor. Shuffle 7 Gear spells into your deck that give 4 Armor when drawn.",
    "English JAIL_386 rewrites the word five to the edited count and each 2 by its rank");
Check(CardEffectText.Apply("JAIL_386", "deDE",
    "Erhaltet 2_Rüstung. Mischt 5_Ausrüstungszauber in Euer Deck, die 2_Rüstung gewähren, wenn sie gezogen werden.") ==
    "Erhaltet 3_Rüstung. Mischt 7_Ausrüstungszauber in Euer Deck, die 4_Rüstung gewähren, wenn sie gezogen werden.",
    "German JAIL_386 already writes the count as a digit and still targets only that middle 5");
CardOverrides.ResetAll();

CardOverrides.SetEffect("END_021", "buff:END_021e:ATK:2", 4, 2);
Check(CardEffectText.Apply("END_021", "zhCN", "<b>战吼：</b>&使你手牌中所有随从牌和武器牌获得+2攻击力。") ==
    "<b>战吼：</b>&使你手牌中所有随从牌和武器牌获得+4攻击力。",
    "the hand-buff Attack number follows the enchantment edit");
CardOverrides.ResetAll();

CardOverrides.SetEffect("JAIL_387", "buff:JAIL_387e:ATK:1", 3, 1);
CardOverrides.SetEffect("JAIL_387", "buff:JAIL_387e:HEALTH:1", 2, 1);
CardOverrides.SetEffect("JAIL_387", "buff:JAIL_387e2:ATK:2", 4, 2);
CardOverrides.SetEffect("JAIL_387", "buff:JAIL_387e2:HEALTH:1", 2, 1);
Check(CardEffectText.Apply("JAIL_387", "zhCN", "使你手牌中的随从牌获得+1/+1。<b>传说</b>随从牌额外获得+2/+1。") ==
    "使你手牌中的随从牌获得+3/+2。<b>传说</b>随从牌额外获得+4/+2。",
    "JAIL_387 maps every +1/+1 and legendary +2/+1 number to its own buff slot");
Check(CardEffectText.Apply("JAIL_387", "enUS",
    "Give minions in your hand +1/+1. Legendary minions get an extra +2/+1.") ==
    "Give minions in your hand +3/+2. Legendary minions get an extra +4/+2.",
    "the English JAIL_387 template follows the same four independent buffs");
CardOverrides.ResetAll();

CardOverrides.SetEffect("FIR_928", "buff:FIR_928e:ATK:3", 5, 3);
CardOverrides.SetEffect("FIR_928", "buff:FIR_928e:HEALTH:3", 7, 3);
Check(CardEffectText.Apply("FIR_928", "zhCN", "<b>战吼：</b>使你手牌中的所有随从牌获得+3/+3，这些牌会在3回合后摧毁。") ==
    "<b>战吼：</b>使你手牌中的所有随从牌获得+5/+7，这些牌会在3回合后摧毁。",
    "FIR_928 buffers its two buff numbers separately and leaves the three-turn timer alone");
CardOverrides.ResetAll();

CardOverrides.SetEffect("JAIL_307", "deck:25", 20, 25);
CardOverrides.SetEffect("JAIL_307", "cost:2", 5, 2);
Check(CardEffectText.Apply("JAIL_307", "enUS",
    "Deal $2 damage to all minions, twice. If your deck has 25 or more cards, this costs (2) less.") ==
    "Deal $2 damage to all minions, twice. If your deck has 20 or more cards, this costs (5) less.",
    "Crowd Control updates its deck threshold and discount without touching the damage number");
Check(CardEffectText.Apply("JAIL_307", "zhCN",
    "对所有随从造成$2点伤害，触发两次。如果你的牌库中有25张或以上的牌，本牌的法力值消耗减少（2）点。") ==
    "对所有随从造成$2点伤害，触发两次。如果你的牌库中有20张或以上的牌，本牌的法力值消耗减少（5）点。",
    "the Chinese Crowd Control description follows both cost slots");
CardOverrides.ResetAll();

CardOverrides.SetEffect("JAIL_311", "deck:25", 20, 25);
CardOverrides.SetEffect("JAIL_311", "buff:5", 7, 5);
Check(CardEffectText.Apply("JAIL_311", "enUS",
    "Taunt Has +5 Attack if your deck has 25 or more cards.") ==
    "Taunt Has +7 Attack if your deck has 20 or more cards.",
    "Scrappy Defender syncs the deck threshold and conditional Attack buff");
CardOverrides.ResetAll();

CardOverrides.SetEffect("TIME_750", "minioncost:5", 7, 5);
Check(CardEffectText.Apply("TIME_750", "zhCN",
    "造成$3点伤害。如果你的手牌中有法力值消耗大于或等于（5）点的随从牌，抽一张随从牌。") ==
    "造成$3点伤害。如果你的手牌中有法力值消耗大于或等于（7）点的随从牌，抽一张随从牌。",
    "Precursory Strike's held-minion threshold follows its slot");
CardOverrides.ResetAll();

CardOverrides.SetEffect("TIME_716", "cost:1", 2, 1);
Check(CardEffectText.Apply("TIME_716", "zhCN", "下个回合，你的对手卡牌的法力值消耗增加（1）点。") ==
    "下个回合，你的对手卡牌的法力值消耗增加（2）点。",
    "Slow Motion's cost increase follows its aura effect value");
Check(Cards.FromId("TIME_716e3").Power.Aura is SabberStoneCore.Auras.Aura, "the cost tax is an aura definition");
CardOverrides.ResetAll();

CardOverrides.SetEffect("CATA_591", "cost:3", 4, 3);
Check(CardEffectText.Apply("CATA_591", "enUS", "It costs (3) less. Destroy the others.") ==
    "It costs (4) less. Destroy the others.",
    "Commander Geddon's discovered-card discount follows its enchantment definition");
Check(Cards.FromId("CATA_591e2").Power.Enchant.Effects[0].Value == 4,
    "the discount enchantment carries the edited cost reduction");
CardOverrides.ResetAll();
Check(Cards.FromId("CATA_591e2").Power.Enchant.Effects[0].Value == 3,
    "resetting Commander Geddon restores the enchantment definition's three-cost discount");

CardOverrides.SetEffect("TLC_600", "cost:2", 4, 2);
Check(CardEffectText.Apply("TLC_600", "enUS",
    "Battlecry: Deal 5 damage and gain 5 Armor. Kindred: Costs (2) less.") ==
    "Battlecry: Deal 5 damage and gain 5 Armor. Kindred: Costs (4) less.",
    "Windpeak Wyrm's Kindred discount follows its separate cost slot");
CardOverrides.ResetAll();

var numbers = CardEditorModel.Numbers("Deal $6 damage to 2 minions.");
Check(numbers.Count == 2 && numbers[0].Value == 6 && numbers[1].Value == 2, "every number in the text is found");
Check(CardEditorModel.Replace("Deal $6 damage to 2 minions.", 0, 11) == "Deal $11 damage to 2 minions.",
    "replacing a number keeps every mark around it");
Check(CardEditorModel.Replace("Deal $6 damage.", 9, 1) == "Deal $6 damage.", "an out-of-range index changes nothing");
Check(CardEditorModel.Cost(150) == 99 && CardEditorModel.Cost(-1) == 0, "cost clamp");
Check(CardEditorModel.Attack(-3) == 0 && CardEditorModel.Attack(5000) == 999, "attack clamp");
Check(CardEditorModel.Health(0) == 1 && CardEditorModel.Health(5000) == 999, "health clamp");
Check(CardEditorModel.CleanText("a\u0007b") == "ab", "control characters are stripped");
Check(CardEditorModel.CleanText("   ") == null, "blank text is no text");

// ---- the point of the feature: a match built from the edited definition plays the edited numbers ------------------
CardOverrides.Load(null);
CardOverrides.Set("CS2_182", 1, 7, 9);
var game = new Game(new GameConfig
{
    Player1HeroClass = CardClass.MAGE,
    Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    StartPlayer = 1,
    Shuffle = false,
    SkipMulligan = true,
    RandomSeed = 7,
    History = false,
    Logging = false,
});
var minion = (Minion)game.Player1.DeckZone.First();
Check(minion.Card.Id == "CS2_182", "fixture deck holds the edited card");
Check(minion.Cost == 1 && minion.AttackDamage == 7 && minion.Health == 9, "an entity made from the edited definition plays it");
CardOverrides.ResetAll();
Check(Cards.FromId("CS2_182").Cost == 4 && Cards.FromId("CS2_182").ATK == 4 && Cards.FromId("CS2_182").Health == 5,
    "clearing the editor puts every definition back");

// ---- actual effect numbers: a changed damage/armor value reaches the match, not only the description ---------------
CardOverrides.Load(null);
Check(CardOverrides.Effect("CORE_AT_064", "damage:3", 3) == 3, "an unedited effect number is the script's shipped value");
Check(CardOverrides.SetEffect("CORE_AT_064", "damage:3", 5, 3), "changing Bash's damage slot");
Check(CardOverrides.SetEffect("CORE_AT_064", "armor:3", 7, 3), "changing Bash's armor slot");
Check(Cards.FromId("CORE_AT_064").EffectValue("damage:3", 3) == 5 && CardOverrides.Effect("CORE_AT_064", "armor:3", 3) == 7,
    "both edited slot values are live on the shared card definition");
Check(CardOverrides.Snapshot()[0].Effects.Any(row => row.Key == "damage:3" && row.Value == 5)
    && CardOverrides.Snapshot()[0].Effects.Any(row => row.Key == "armor:3" && row.Value == 7), "both slots are in the saved row");

var bashGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 11, History = false, Logging = false
});
bashGame.StartGame();
var bashPlayer = bashGame.Player1;
bashPlayer.BaseMana = 10; bashPlayer.UsedMana = 0;
var bash = (IPlayable)Entity.FromCard(bashPlayer, Cards.FromId("CORE_AT_064"), zone: bashPlayer.HandZone);
var bashTarget = (Minion)Entity.FromCard(bashGame.Player2, Cards.FromId("CS2_168"), zone: bashGame.Player2.BoardZone);
int armorBefore = bashPlayer.Hero.Armor, targetHealthBefore = bashTarget.Health;
Check(bashGame.Process(new PlayCardTask(bashPlayer, bash, bashTarget)), "edited Bash is playable");
Check(bashTarget.Health == targetHealthBefore - 5 && bashTarget.Damage == 5,
    "Bash deals the edited 5 damage to its target, not the script's 3");
Check(bashPlayer.Hero.Armor - armorBefore == 7, "Bash gains the edited 7 Armor, not the script's 3");

CardOverrides.SetEffect("CORE_AT_064", "damage:3", 3, 3);
Check(CardOverrides.Effect("CORE_AT_064", "damage:3", 3) == 3 && CardOverrides.Snapshot()[0].Effects.Count == 1,
    "setting a slot back to its shipped value removes only that slot");
CardOverrides.ResetAll();
Check(!Cards.FromId("CORE_AT_064").HasEffectOverride && CardOverrides.Effect("CORE_AT_064", "armor:3", 3) == 3,
    "reset removes the effect override and restores the script's default");

// A card with two independently editable effects reads both: battlecry damage 2 -> 5 and conditional armor 5 -> 4.
CardOverrides.SetEffect("TLC_606", "damage:2", 5, 2);
CardOverrides.SetEffect("TLC_606", "armor:5", 4, 5);
var latorvianGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 13, History = false, Logging = false
});
latorvianGame.StartGame();
var latorvianPlayer = latorvianGame.Player1;
latorvianPlayer.BaseMana = 10; latorvianPlayer.UsedMana = 0;
var latorvian = (IPlayable)Entity.FromCard(latorvianPlayer, Cards.FromId("TLC_606"), zone: latorvianPlayer.HandZone);
var latorvianTarget = (Minion)Entity.FromCard(latorvianGame.Player2, Cards.FromId("CS2_182"), zone: latorvianGame.Player2.BoardZone);
int latorvianArmor = latorvianPlayer.Hero.Armor;
Check(latorvianGame.Process(new PlayCardTask(latorvianPlayer, latorvian, latorvianTarget)), "edited Latorvian Armorer is playable");
Check(latorvianTarget.Damage == 5 && latorvianPlayer.Hero.Armor - latorvianArmor == 4,
    "Latorvian Armorer deals the edited 5 damage and, because the target dies, gains the edited 4 Armor");

// Draw count (DrawTask): CAP_102's "Draw 2 cards" draws the edited four cards.
CardOverrides.Load(null);
CardOverrides.SetEffect("CAP_102", "draw:2", 4, 2);
var drawGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 17, History = false, Logging = false
});
drawGame.StartGame();
var drawPlayer = drawGame.Player1;
drawPlayer.BaseMana = 10; drawPlayer.UsedMana = 0;
var landHo = (IPlayable)Entity.FromCard(drawPlayer, Cards.FromId("CAP_102"), zone: drawPlayer.HandZone);
int drawDeckBefore = drawPlayer.DeckZone.Count;
Check(drawGame.Process(new PlayCardTask(drawPlayer, landHo)), "Land Ho! is playable");
Check(drawDeckBefore - drawPlayer.DeckZone.Count == 4, "Land Ho! draws the edited four cards, not the script's two");
CardOverrides.ResetAll();

// AddCardTo count and a derived Gear card: all three values of JAIL_386 come from the same generic slot mechanism.
CardOverrides.SetEffect("JAIL_386", "armor:2", 3, 2);
CardOverrides.SetEffect("JAIL_386", "add:JAIL_386t:5", 2, 5);
CardOverrides.SetEffect("JAIL_386", "gear.armor:2", 4, 2);
Check(Cards.FromId("JAIL_386t").EffectValue("armor:2", 2) == 4, "the Gear token reads its edited Armor from the target card slot");
var gearGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 19, History = false, Logging = false
});
gearGame.StartGame();
var gearPlayer = gearGame.Player1;
gearPlayer.BaseMana = 10; gearPlayer.UsedMana = 0;
var scramble = (IPlayable)Entity.FromCard(gearPlayer, Cards.FromId("JAIL_386"), zone: gearPlayer.HandZone);
int gearArmorBefore = gearPlayer.Hero.Armor;
Check(gearGame.Process(new PlayCardTask(gearPlayer, scramble)), "edited Scramble for Gear is playable");
Check(gearPlayer.Hero.Armor - gearArmorBefore == 3, "Scramble for Gear gains the edited 3 Armor on play");
Check(gearPlayer.DeckZone.Count(card => card.Card.Id == "JAIL_386t") == 2, "Scramble for Gear shuffles the edited two Gear cards");
var gear = gearPlayer.DeckZone.First(card => card.Card.Id == "JAIL_386t");
int tokenArmorBefore = gearPlayer.Hero.Armor;
new ArmorTask(2).Process(gearGame, gearPlayer, gear, null, null);
Check(gearPlayer.Hero.Armor - tokenArmorBefore == 4, "the Gear token gains the edited 4 Armor when its ArmorTask runs");
CardOverrides.ResetAll();

// HealTask reads a generic heal slot; the standard catalog now discovers fixed heals automatically (tested below).
CardOverrides.Load(null);
var healCard = Cards.FromId("CS2_182");
healCard.ApplyEffectOverride("heal:3", 5);
var healGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 23, History = false, Logging = false
});
healGame.StartGame();
var healPlayer = healGame.Player1;
var healSource = (IPlayable)Entity.FromCard(healPlayer, Cards.FromId("CS2_182"), zone: healPlayer.BoardZone);
var healTarget = (Minion)Entity.FromCard(healPlayer, Cards.FromId("CS2_182"), zone: healPlayer.BoardZone);
healTarget.Damage = 4;
new HealTask(3, EntityType.TARGET).Process(healGame, healPlayer, healSource, healTarget, null);
Check(healTarget.Damage == 0, "HealTask heals the edited five instead of the script's three");
healCard.ClearEffectOverride("heal:3");

// AddEnchantment effects: editing the enchantment definition changes the real buff.
CardOverrides.Load(null);
CardOverrides.SetEffect("END_021", "buff:END_021e:ATK:2", 4, 2);
Check(Cards.FromId("END_021e").Power.Enchant.Effects[0].Value == 4,
    "the shared enchantment definition carries the edited Attack buff");
var buffGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 29, History = false, Logging = false
});
buffGame.StartGame();
var buffPlayer = buffGame.Player1;
buffPlayer.BaseMana = 10; buffPlayer.UsedMana = 0;
var weaponsmith = (IPlayable)Entity.FromCard(buffPlayer, Cards.FromId("END_021"), zone: buffPlayer.HandZone);
var handMinion = (Minion)Entity.FromCard(buffPlayer, Cards.FromId("CS2_182"), zone: buffPlayer.HandZone);
int handAttackBefore = handMinion.AttackDamage, handHealthBefore = handMinion.Health;
Check(buffGame.Process(new PlayCardTask(buffPlayer, weaponsmith)), "Dimensional Weaponsmith is playable");
Check(handMinion.AttackDamage - handAttackBefore == 4 && handMinion.Health == handHealthBefore,
    "the edited +4 Attack buff reaches a minion in hand, without changing its Health");
CardOverrides.ResetAll();
Check(Cards.FromId("END_021e").Power.Enchant.Effects[0].Value == 2,
    "resetting the card restores the enchantment definition's shipped Attack buff");

// A card can own two enchantments (base and legendary) with four independently editable stat values.
CardOverrides.Load(null);
CardOverrides.SetEffect("JAIL_387", "buff:JAIL_387e:ATK:1", 3, 1);
CardOverrides.SetEffect("JAIL_387", "buff:JAIL_387e:HEALTH:1", 2, 1);
CardOverrides.SetEffect("JAIL_387", "buff:JAIL_387e2:ATK:2", 4, 2);
CardOverrides.SetEffect("JAIL_387", "buff:JAIL_387e2:HEALTH:1", 2, 1);
var beastsGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 31, History = false, Logging = false
});
beastsGame.StartGame();
var beastsPlayer = beastsGame.Player1;
beastsPlayer.BaseMana = 10; beastsPlayer.UsedMana = 0;
var releaseBeasts = (IPlayable)Entity.FromCard(beastsPlayer, Cards.FromId("JAIL_387"), zone: beastsPlayer.HandZone);
var handMinion2 = (Minion)Entity.FromCard(beastsPlayer, Cards.FromId("CS2_182"), zone: beastsPlayer.HandZone);
var legendaryMinion = (Minion)Entity.FromCard(beastsPlayer, Cards.FromId("CORE_EX1_414"), zone: beastsPlayer.HandZone);
int attack2 = handMinion2.AttackDamage, health2 = handMinion2.Health;
int legendaryAttack = legendaryMinion.AttackDamage, legendaryHealth = legendaryMinion.Health;
Check(beastsGame.Process(new PlayCardTask(beastsPlayer, releaseBeasts)), "Release the Beasts is playable");
Check(handMinion2.AttackDamage - attack2 == 3 && handMinion2.Health - health2 == 2,
    "a normal hand minion gets the edited +3/+2 base buff");
Check(legendaryMinion.AttackDamage - legendaryAttack == 7 && legendaryMinion.Health - legendaryHealth == 4,
    "a Legendary hand minion gets the edited base + legendary buffs on top of each other");
CardOverrides.ResetAll();

// Adaptive cost effects read the edited amount from the card definition: a discount and its deck threshold.
CardOverrides.Load(null);
CardOverrides.SetEffect("JAIL_307", "deck:25", 20, 25);
CardOverrides.SetEffect("JAIL_307", "cost:2", 3, 2);
int crowdPrintedCost = Cards.FromId("JAIL_307").Cost;
var crowdGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 37, History = false, Logging = false
});
crowdGame.StartGame();
var crowd = (IPlayable)Entity.FromCard(crowdGame.Player1, Cards.FromId("JAIL_307"), zone: crowdGame.Player1.HandZone);
Check(crowd.Cost == crowdPrintedCost - 3,
    "Crowd Control costs the edited three less while the deck has the edited twenty cards");
CardOverrides.SetEffect("JAIL_307", "deck:25", 31, 25);
var crowdedGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 37, History = false, Logging = false
});
crowdedGame.StartGame();
var crowded = (IPlayable)Entity.FromCard(crowdedGame.Player1, Cards.FromId("JAIL_307"),
    zone: crowdedGame.Player1.HandZone);
Check(crowded.Cost == crowdPrintedCost,
    "raising Crowd Control's threshold above the deck size removes its discount");
CardOverrides.ResetAll();

// A cost aura on an enchantment definition (TIME_716's opponent tax) is changed before it is ever applied.
CardOverrides.Load(null);
CardOverrides.SetEffect("TIME_716", "cost:1", 2, 1);
var taxGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 41, History = false, Logging = false
});
taxGame.StartGame();
var taxPlayer = taxGame.Player1;
taxPlayer.BaseMana = 10; taxPlayer.UsedMana = 0;
var opponentCard = (Minion)Entity.FromCard(taxGame.Player2, Cards.FromId("CS2_182"),
    zone: taxGame.Player2.HandZone);
var slowMotion = (IPlayable)Entity.FromCard(taxPlayer, Cards.FromId("TIME_716"), zone: taxPlayer.HandZone);
int opponentCostBefore = opponentCard.Cost;
Check(taxGame.Process(new PlayCardTask(taxPlayer, slowMotion)), "Slow Motion is playable");
Check(opponentCard.Cost - opponentCostBefore == 2,
    "the edited Slow Motion tax raises the opponent's hand card by two, not one");
CardOverrides.ResetAll();

// A conditional Attack aura and a per-minion discount use their edited threshold and amount at resolution.
CardOverrides.Load(null);
CardOverrides.SetEffect("JAIL_311", "deck:25", 20, 25);
CardOverrides.SetEffect("JAIL_311", "buff:5", 7, 5);
var defenderGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 43, History = false, Logging = false
});
defenderGame.StartGame();
var defender = (Minion)Entity.FromCard(defenderGame.Player1, Cards.FromId("JAIL_311"),
    zone: defenderGame.Player1.BoardZone);
defenderGame.AuraUpdate();
Check(defender.AttackDamage == Cards.FromId("JAIL_311").ATK + 7,
    "Scrappy Defender has the edited +7 Attack while the 30-card deck meets its edited 20-card threshold");
CardOverrides.ResetAll();

CardOverrides.Load(null);
CardOverrides.SetEffect("TIME_715", "costper:1", 2, 1);
var gloryGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 47, History = false, Logging = false
});
gloryGame.StartGame();
Entity.FromCard(gloryGame.Player2, Cards.FromId("CS2_168"), zone: gloryGame.Player2.BoardZone);
Entity.FromCard(gloryGame.Player2, Cards.FromId("CS2_168"), zone: gloryGame.Player2.BoardZone);
var forGlory = (IPlayable)Entity.FromCard(gloryGame.Player1, Cards.FromId("TIME_715"),
    zone: gloryGame.Player1.HandZone);
gloryGame.AuraUpdate();
Check(forGlory.Cost == Cards.FromId("TIME_715").Cost - 4,
    "For Glory! costs two less per enemy minion with two enemy minions, after the edited per-minion value");
CardOverrides.ResetAll();

// The shared task discovery reaches Standard cards of every class, not only the curated Warrior entries.
CardOverrides.Load(null);
CardOverrides.SetEffect("CORE_CS2_024", "damage:3", 5, 3);
Check(CardEffectText.Apply("CORE_CS2_024", "zhCN", "对一个角色造成$3点伤害，并使其<b>冻结</b>。") ==
    "对一个角色造成$5点伤害，并使其<b>冻结</b>。",
    "the automatically discovered Frostbolt damage slot also rewrites its Chinese description");
var frostGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 53, History = false, Logging = false
});
frostGame.StartGame();
var frostPlayer = frostGame.Player1;
frostPlayer.BaseMana = 10; frostPlayer.UsedMana = 0;
var frostbolt = (IPlayable)Entity.FromCard(frostPlayer, Cards.FromId("CORE_CS2_024"), zone: frostPlayer.HandZone);
int frostHeroHealth = frostPlayer.Opponent.Hero.Health;
Check(frostGame.Process(new PlayCardTask(frostPlayer, frostbolt, frostPlayer.Opponent.Hero)), "Frostbolt is playable");
Check(frostHeroHealth - frostPlayer.Opponent.Hero.Health == 5,
    "an automatically discovered Mage slot deals the edited Frostbolt damage in a match");
CardOverrides.ResetAll();

CardOverrides.Load(null);
CardOverrides.SetEffect("CORE_EX1_011", "heal:2", 4, 2);
var doctorGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 59, History = false, Logging = false
});
doctorGame.StartGame();
var doctorPlayer = doctorGame.Player1;
doctorPlayer.BaseMana = 10; doctorPlayer.UsedMana = 0;
var patient = (Minion)Entity.FromCard(doctorPlayer, Cards.FromId("CS2_182"), zone: doctorPlayer.BoardZone);
patient.Damage = 4;
var doctor = (IPlayable)Entity.FromCard(doctorPlayer, Cards.FromId("CORE_EX1_011"), zone: doctorPlayer.HandZone);
Check(doctorGame.Process(new PlayCardTask(doctorPlayer, doctor, patient)), "Voodoo Doctor is playable");
Check(patient.Damage == 0, "the auto-discovered neutral Battlecry heals the edited four instead of two");
CardOverrides.ResetAll();

CardOverrides.Load(null);
CardOverrides.SetEffect("CORE_CS2_023", "draw:2", 4, 2);
var arcaneGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 61, History = false, Logging = false
});
arcaneGame.StartGame();
var arcanePlayer = arcaneGame.Player1;
arcanePlayer.BaseMana = 10; arcanePlayer.UsedMana = 0;
var arcaneIntellect = (IPlayable)Entity.FromCard(arcanePlayer, Cards.FromId("CORE_CS2_023"),
    zone: arcanePlayer.HandZone);
int arcaneDeckBefore = arcanePlayer.DeckZone.Count;
Check(arcaneGame.Process(new PlayCardTask(arcanePlayer, arcaneIntellect)), "Arcane Intellect is playable");
Check(arcaneDeckBefore - arcanePlayer.DeckZone.Count == 4,
    "the auto-discovered Mage draw slot draws the edited four cards");
CardOverrides.ResetAll();

CardOverrides.Load(null);
CardOverrides.SetEffect("CORE_CS2_004", "buff:CS2_004e:HEALTH:2", 4, 2);
Check(CardEffectText.Apply("CORE_CS2_004", "enUS", "Give a minion +2_Health.\nDraw a card.") ==
    "Give a minion +4_Health.\nDraw a card.",
    "Power Word: Shield's automatically discovered Health buff updates its description");
var shieldGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.PRIEST, Player2HeroClass = CardClass.WARRIOR,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 67, History = false, Logging = false
});
shieldGame.StartGame();
var shieldPlayer = shieldGame.Player1;
shieldPlayer.BaseMana = 10; shieldPlayer.UsedMana = 0;
var shieldTarget = (Minion)Entity.FromCard(shieldPlayer, Cards.FromId("CS2_182"), zone: shieldPlayer.BoardZone);
var powerWordShield = (IPlayable)Entity.FromCard(shieldPlayer, Cards.FromId("CORE_CS2_004"),
    zone: shieldPlayer.HandZone);
int shieldTargetHealth = shieldTarget.Health;
Check(shieldGame.Process(new PlayCardTask(shieldPlayer, powerWordShield, shieldTarget)),
    "Power Word: Shield is playable");
Check(shieldTarget.Health - shieldTargetHealth == 4,
    "the automatically discovered Priest enchantment gives the edited four Health");
CardOverrides.ResetAll();

// A generated-card shuffle uses its own shared task; its count follows the same add:<cardId>:<count> convention.
CardOverrides.Load(null);
Check(CardOverrides.SetEffect("JAIL_442", "add:JAIL_443t:4", 2, 4),
    "Disguised Doctor's automatically discovered shuffle count");
Check(CardEffectText.Apply("JAIL_442", "zhCN",
    "可以使用在对战面板的任意一侧。<b>亡语：</b>将4张疾疫牌洗入你的牌库。抽到疾疫牌时，造成2点伤害。") ==
    "可以使用在对战面板的任意一侧。<b>亡语：</b>将2张疾疫牌洗入你的牌库。抽到疾疫牌时，造成2点伤害。",
    "Disguised Doctor rewrites only the shuffle count, not the two damage dealt by the drawn Blights");
var disguisedGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.DEATHKNIGHT, Player2HeroClass = CardClass.MAGE,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 71, History = false, Logging = false
});
disguisedGame.StartGame();
var disguisedPlayer = disguisedGame.Player1;
var disguisedDoctor = (Minion)Entity.FromCard(disguisedPlayer, Cards.FromId("JAIL_442"),
    zone: disguisedPlayer.BoardZone);
int disguisedDeckBefore = disguisedPlayer.DeckZone.Count;
Check(disguisedDoctor.Power.DeathrattleTask != null, "Disguised Doctor declares its deathrattle");
disguisedDoctor.Power.DeathrattleTask.Process(disguisedGame, disguisedPlayer, disguisedDoctor, null, null);
Check(disguisedPlayer.DeckZone.Count - disguisedDeckBefore == 2
    && disguisedPlayer.DeckZone.Count(card => card.Card.Id == "JAIL_443t") == 2,
    "the edited Disguised Doctor deathrattle shuffles two Blights instead of four");
CardOverrides.ResetAll();

// The catalog no longer stops at Standard: Classic and Wild cards use the same task/enchantment discovery.
CardOverrides.Load(null);
Check(!OfflinePoolPolicy.Load().IsStandard(Cards.FromId("CS2_029")), "Classic Fireball is outside Standard");
Check(CardEffectCatalog.For("CS2_029").Any(slot => slot.Key == "damage:6"),
    "the non-Standard Classic Fireball has its discovered damage slot");
CardOverrides.SetEffect("CS2_029", "damage:6", 8, 6);
Check(CardEffectText.Apply("CS2_029", "enUS", "Deal $6 damage.") == "Deal $8 damage.",
    "the non-Standard Fireball description follows its edited damage");
var classicFireballGame = new Game(new GameConfig {
    Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
    Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
    Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_168"), 30).ToList(),
    StartPlayer = 1, Shuffle = false, SkipMulligan = true, RandomSeed = 73, History = false, Logging = false
});
classicFireballGame.StartGame();
var fireballPlayer = classicFireballGame.Player1;
fireballPlayer.BaseMana = 10; fireballPlayer.UsedMana = 0;
var fireball = (IPlayable)Entity.FromCard(fireballPlayer, Cards.FromId("CS2_029"), zone: fireballPlayer.HandZone);
int fireballHeroHealth = fireballPlayer.Opponent.Hero.Health;
Check(classicFireballGame.Process(new PlayCardTask(fireballPlayer, fireball, fireballPlayer.Opponent.Hero)),
    "Classic Fireball is playable");
Check(fireballHeroHealth - fireballPlayer.Opponent.Hero.Health == 8,
    "the edited non-Standard Fireball deals eight damage in a match");
CardOverrides.ResetAll();
Check(!OfflinePoolPolicy.Load().IsStandard(Cards.FromId("GVG_012")), "GVG Light of the Naaru is Wild");
Check(CardEffectCatalog.For("GVG_012").Any(slot => slot.Key == "heal:3"),
    "a Wild-set card also exposes its discovered heal slot");

// The catalog covers curated and automatic slots for every implemented collectible card, in every set and class.
Check(CardEffectCatalog.All.Count == 1010, "catalog count is " + CardEffectCatalog.All.Count);
var coveredClasses = new HashSet<CardClass>();
foreach (var pair in CardEffectCatalog.All) {
    var catalogCard = Cards.FromId(pair.Key);
    Check(catalogCard.Collectible && catalogCard.Implemented,
        "only implemented, collectible cards are in the effect catalog: " + pair.Key);
    coveredClasses.Add(catalogCard.Class);
    foreach (var slot in pair.Value) {
        Check(slot.Key.EndsWith(":" + slot.Shipped) || slot.Key == "gear.armor:" + slot.Shipped, "slot key names its shipped value: " + slot.Key);
        Check(slot.Min <= slot.Shipped && slot.Shipped <= slot.Max, "the shipped effect value is inside its editable range: " + slot.Key);
        if (slot.TargetCardId != null) Check(Cards.FromId(slot.TargetCardId) != null,
            "the slot's target card exists: " + slot.TargetCardId);
    }
}
foreach (var heroClass in new[] { CardClass.DEATHKNIGHT, CardClass.DEMONHUNTER, CardClass.DRUID,
             CardClass.HUNTER, CardClass.MAGE, CardClass.NEUTRAL, CardClass.PALADIN, CardClass.PRIEST,
             CardClass.ROGUE, CardClass.SHAMAN, CardClass.WARLOCK, CardClass.WARRIOR })
    Check(coveredClasses.Contains(heroClass), "the effect catalog covers every class: " + heroClass);

Console.WriteLine("card-overrides: all checks passed");
