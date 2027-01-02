using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // One Night in Karazhan (August 2016, adventure 10): the thirteen bosses' heroes, Hero Powers and own cards, Normal and
    // Heroic. Written from the cards' own text and the public wiki (https://hearthstone.wiki.gg/wiki/One_Night_in_Karazhan).
    // The player brings a deck of their own, except in the Prologue (Medivh) and Chess.
    // "DOUBT" marks a rule the card text does not settle; docs/CLASSIC-ADVENTURES.md lists them for a check against a retail game.
    // Already defined by Dungeon Run: KARA_00_05, KARA_00_05e, KARA_00_07, KARA_00_08, LOEA_01, LOEA_01H.
    public static class KarazhanCards
    {
        private const string Dorothee = "KARA_04_01", BluePortal = "KARA_08_06", RedPortal = "KARA_08_08", Atiesh = "KARA_13_26";
        private const string Plate = "KAR_A02_01", PlateHeroic = "KAR_A02_01H";

        internal static void Apply(Action<string, Action<Card>> register)
        {
            var cards = new Dictionary<string, CardDef>();
            foreach (string id in Plain) cards.Add(id, new CardDef(new Power()));
            Prologue(cards);
            Parlor(cards);
            Chess(cards);
            Opera(cards);
            Menagerie(cards);
            Spire(cards);
            FreeMedivh(cards);
            foreach (var entry in cards) register(entry.Key, card => Configure(card, entry.Value));

            // Starting Armor, as published guides to the fights give it. In the Prologue, Medivh has as much as Malchezaar on Normal.
            BossRules.DeclareArmor(30, "KARA_00_01", "KARA_00_03");
            BossRules.DeclareArmor(60, "KARA_00_01H");
            BossRules.DeclareArmor(15, "KAR_A02_12H", "KAR_A01_01H", "KARA_06_02heroic", "KARA_05_01hheroic", "KARA_04_01heroic",
                "KARA_07_01heroic", "KARA_11_01heroic", "KARA_12_01H", "KARA_08_01H");
        }

        // Heroes without a rule of their own, and minions and weapons whose whole text is in their tags.
        private static readonly string[] Plain = {
            "KARA_00_01", "KARA_00_01H", "KARA_00_02a", "KARA_00_03", "KARA_00_03H", "KARA_00_03c",
            "KAR_A02_12", "KAR_A02_12H", "KAR_A02_01", "KAR_A02_01H", "KAR_A02_02", "KAR_A02_02H",
            "KAR_A01_01", "KAR_A01_01H", "KAR_a10_Boss1", "KAR_a10_Boss1H", "KAR_a10_Boss2", "KAR_a10_Boss2H",
            "KARA_06_02", "KARA_06_02heroic", "KARA_05_01b", "KARA_05_01h", "KARA_05_01hheroic", "KARA_05_02", "KARA_05_02heroic",
            "KARA_04_01h", "KARA_04_01heroic", "KARA_04_05", "KARA_04_05h",
            "KARA_07_01", "KARA_07_01heroic", "KARA_11_01", "KARA_11_01heroic", "KARA_09_01", "KARA_09_01heroic",
            "KARA_09_08", "KARA_09_08_heroic", "KARA_12_01", "KARA_12_01H",
            "KARA_13_03", "KARA_13_03H", "KARA_13_06", "KARA_13_06H",
        };

        // ================================================================ The Prologue: Prince Malchezaar (the player is Medivh)
        private static void Prologue(IDictionary<string, CardDef> cards)
        {
            // Legion (2): Summon a 6/6 Abyssal. (The finale's power has the same text; its heroic form summons two.)
            foreach (string id in new[] { "KARA_00_02", "KARA_00_02H", "KARA_13_13" }) cards.Add(id, SummonPower("KARA_00_02a", 1));
            cards.Add("KARA_13_13H", SummonPower("KARA_00_02a", 2));
            // Brilliance (2): Draw 3 cards.
            foreach (string id in new[] { "KARA_00_04", "KARA_00_04H" })
                cards.Add(id, new CardDef(new Power { PowerTask = new EnqueueTask(3, new DrawTask()) }));
            // Arcane Power (2): You have Spell Damage +5 this turn.
            cards.Add("KARA_00_06", new CardDef(new Power { PowerTask = new AddEnchantmentTask("KARA_00_06e", EntityType.CONTROLLER) }));
            cards.Add("KARA_00_06e", new CardDef(new Power
            {
                Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 5)) { RemoveTrigger = (TriggerType.TURN_END, null) }
            }));
            // Mage Armor (1): Gain 10 Armor.
            cards.Add("KARA_00_09", new CardDef(new Power { PowerTask = new ArmorTask(10) }));
            // Mysterious Rune (3): Put 5 random Mage Secrets into the battlefield.
            cards.Add("KARA_00_10", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 5; i++)
                    {
                        Card secret = RandomCard(g, x => x.Type == CardType.SPELL && x.IsSecret && x.Class == CardClass.MAGE && CanHoldSecret(c, x));
                        if (secret == null) return;
                        g.OnRandomHappened(true);
                        PutSecretIntoPlay(c, (Spell)Entity.FromCard(c, secret, new EntityData { [GameTag.CREATOR] = s.Id }));
                    }
                })
            }));
            // Guardian's Evocation (0): Gain 5 Mana Crystals this turn only.
            cards.Add("KARA_00_11", new CardDef(new Power { PowerTask = new TempManaTask(5) }));
        }

        // ================================================================ The Parlor: Silverware Golem, Magic Mirror
        private static void Parlor(IDictionary<string, CardDef> cards)
        {
            // Be Our Guest (0): Summon a 1/1 Plate. Heroic: Summon two 1/1 Plates. (The heroic Plate card is 2/2.) DOUBT: which Plate
            // the heroic power summons; its text says 1/1, so the Normal one.
            cards.Add("KAR_A02_13", SummonPower(Plate, 1));
            cards.Add("KAR_A02_13H", SummonPower(Plate, 2));
            // Tossing Plates (5): Summon five 1/1 Plates.
            cards.Add("KAR_A02_11", SummonPower(Plate, 5));
            // Fork: Plates have Charge. Knife: Plates have Taunt. Cup: Plates have +1 (heroic +3) Attack.
            foreach (string id in new[] { "KAR_A02_03", "KAR_A02_03H" }) cards.Add(id, PlateAura("KAR_A02_03e"));
            foreach (string id in new[] { "KAR_A02_04", "KAR_A02_04H" }) cards.Add(id, PlateAura("KAR_A02_04e"));
            cards.Add("KAR_A02_05", PlateAura("KAR_A02_05e"));
            cards.Add("KAR_A02_05H", PlateAura("KAR_A02_05e2"));
            cards.Add("KAR_A02_03e", Enchantment(Effects.Charge));
            cards.Add("KAR_A02_04e", Enchantment(Effects.TauntEff));
            cards.Add("KAR_A02_05e", Enchantment(Effects.Attack_N(1)));
            cards.Add("KAR_A02_05e2", Enchantment(Effects.Attack_N(3)));
            // Pitcher: Battlecry: Give a minion +2/+2 (heroic +3/+3).
            cards.Add("KAR_A02_06", new CardDef(BattlecryMinion, new Power { PowerTask = new AddEnchantmentTask("KAR_A02_06e2", EntityType.TARGET) }));
            cards.Add("KAR_A02_06H", new CardDef(BattlecryMinion, new Power { PowerTask = new AddEnchantmentTask("KAR_A02_06He", EntityType.TARGET) }));
            cards.Add("KAR_A02_06e2", Enchantment(Effects.AttackHealth_N(2)));
            cards.Add("KAR_A02_06He", Enchantment(Effects.AttackHealth_N(3)));
            // Set the Table (4): Give your Plates +1/+1 (heroic +2/+2).
            foreach ((string id, string buff) in new[] { ("KAR_A02_09", "KAR_A02_09e"), ("KAR_A02_09H", "KAR_A02_09eH") })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (Minion plate in Plates(c)) Give(g, s, plate, buff);
                    })
                }));
            cards.Add("KAR_A02_09e", Enchantment(Effects.AttackHealth_N(1)));
            cards.Add("KAR_A02_09eH", Enchantment(Effects.AttackHealth_N(2)));
            // Pour a Round (3): Draw a card for each of your Plates.
            cards.Add("KAR_A02_10", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = Plates(c).Count; i > 0; i--) Generic.Draw(c);
                })
            }));

            // Reflections (Passive): Whenever a minion is played, summon a 1/1 copy of it — for the player who played it. Heroic: Magic
            // Mirror summons it, whoever played the minion. It comes before the minion's Battlecry or Choose One.
            foreach ((string id, bool alwaysMirror) in new[] { ("KAR_A01_02", false), ("KAR_A01_02H", true) })
                cards.Add(id, new CardDef(new Power
                {
                    Trigger = new Trigger(TriggerType.PLAY_MINION)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.ALL_MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion played) || played.Zone?.Type != Zone.PLAY) return;
                            Controller owner = alwaysMirror ? c : played.Controller;
                            if (owner.BoardZone.IsFull) return;
                            // The copy keeps what the minion has (buffs, silence) and is then set to 1/1.
                            int position = owner == played.Controller ? played.ZonePosition + 1 : -1;
                            if (Generic.Copy(owner, s, played, Zone.PLAY, zonePosition: position) is Minion copy) Give(g, s, copy, "KAR_A01_02e");
                        })
                    }
                }) { Configure = PassiveHeroPowerRules.Mark });
            cards.Add("KAR_A01_02e", Enchantment(Effects.SetAttackHealth(1)));
        }

        private static List<Minion> Plates(Controller c) =>
            c.BoardZone.Interactable.Where(m => !m.IsDead && IsPlate(m)).ToList();

        private static CardDef PlateAura(string enchantment) => new CardDef(new Power
        {
            Aura = new Aura(AuraType.BOARD, enchantment) { Condition = new SelfCondition(p => IsPlate(p)) }
        });

        // ================================================================ The Parlor: Chess (the player is the White King)
        private static readonly string[] WhitePieces = { "KAR_A10_02", "KAR_A10_04", "KAR_A10_05", "KAR_A10_08", "KAR_A10_09" };

        private static void Chess(IDictionary<string, CardDef> cards)
        {
            // Auto-Attack: at the end of its owner's turn a piece hits the enemies opposite it. Auto-Attack pieces never attack
            // themselves. DOUBT: with nothing opposite it, a piece hits the enemy King.
            foreach ((string id, int damage) in new[] { ("KAR_A10_01", 1), ("KAR_A10_02", 1), ("KAR_A10_03", 2), ("KAR_A10_04", 2), ("KAR_A10_09", 4), ("KAR_A10_10", 4) })
                cards.Add(id, AutoAttack(new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion piece) || piece.Zone?.Type != Zone.PLAY) return;
                    var struck = Opposite(piece);
                    if (struck.Count == 0) new DamageTask(damage, EntityType.OP_HERO).Process(g, c, s, null);
                    else foreach (Minion m in struck) new DamageTask(damage, EntityType.TARGET).Process(g, c, s, m);
                })));
            // Bishops: Auto-Attack: Restore 2 Health to adjacent minions.
            foreach (string id in new[] { "KAR_A10_05", "KAR_A10_06" })
                cards.Add(id, AutoAttack(new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion bishop) || bishop.Zone?.Type != Zone.PLAY) return;
                    foreach (Minion m in c.BoardZone.Interactable.Where(m => !m.IsDead && Math.Abs(m.ZonePosition - bishop.ZonePosition) == 1).ToList())
                        new HealTask(2, EntityType.TARGET).Process(g, c, s, m);
                })));
            // Knights: Charge. Can't Attack Heroes.
            foreach (string id in new[] { "KAR_A10_07", "KAR_A10_08" })
                cards.Add(id, new CardDef(new Power
                {
                    Trigger = new Trigger(TriggerType.ZONE) { SingleTask = new SetGameTagTask(GameTag.CANNOT_ATTACK_HEROES, 1, EntityType.SOURCE), RemoveAfterTriggered = true }
                }));
            // Cheat (2): Destroy the left-most enemy minion. The heroic Black King also has 15 more Pawns at the bottom of his deck.
            cards.Add("KAR_A10_33", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_MINIMUM_ENEMY_MINIONS, 1 } }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(c.Opponent.BoardZone.FirstInteractable is Minion first)) return;
                    DeathContextRules.RecordDestroy(first, s);
                    first.Destroy();
                }),
                Trigger = new Trigger(TriggerType.GAME_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.Card.Id != "KAR_a10_Boss2H") return;
                        // Index 0 is the bottom of the deck.
                        for (int i = 0; i < 15; i++) c.DeckZone.Add(Entity.FromCard(c, Cards.FromId("KAR_A10_01")), 0);
                    })
                }
            }) { Configure = BossRules.MarkStandingTrigger });
            // Castle (2): Discover a chess piece. DOUBT: White pieces, as the player's own deck has.
            cards.Add("KAR_A10_22", new CardDef(new Power { PowerTask = StateTaskList.Suspendable("karazhan/KAR_A10_22/v1",
                DiscoverOffers((g, c) => WhitePieces.Select(Cards.FromId)),
                new CustomTask((g, c, s, t, stack) =>
                {
                    if (stack.Playables.FirstOrDefault() is IPlayable piece && piece.Zone == c.SetasideZone) Generic.AddHandPhase(c, c.SetasideZone.Remove(piece));
                })) }));
            // Castle, heroic (1): Move a friendly minion left. Repeatable.
            cards.Add("KAR_A10_22H", new CardDef(new Dictionary<PlayReq, int> {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    // untouchable-ok: the swap is by board position, whoever stands there.
                    if (t is Minion piece && piece.ZonePosition > 0) c.BoardZone.Swap(c.BoardZone[piece.ZonePosition - 1], piece);
                    if (s is HeroPower power) BasicHeroPowerRules.RequestRefresh(power);
                })
            }));
        }

        private static bool Is(IPlayable p, string id) => p.Card.IsSameCardAs(Cards.FromId(id));

        private static bool IsPlate(IPlayable p) => Is(p, Plate) || Is(p, PlateHeroic);

        private static CardDef AutoAttack(ISimpleTask task) => new CardDef(new Power
        {
            Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = task }
        }) { Configure = card => card.SetPrintedCantAttack() };

        // Both boards are centred, so a piece faces one enemy, or the two it stands between when one side has an odd and the
        // other an even number of minions.
        private static List<Minion> Opposite(Minion piece)
        {
            // untouchable-ok: positions on the whole board decide who stands opposite; the targets come from Interactable.
            var mine = piece.Controller.BoardZone;
            // untouchable-ok: as above, board positions.
            var theirs = piece.Controller.Opponent.BoardZone;
            int at = 2 * piece.ZonePosition - (mine.Count - 1);
            return theirs.Interactable.Where(m => !m.IsDead && Math.Abs(2 * m.ZonePosition - (theirs.Count - 1) - at) <= 1).ToList();
        }

        // ================================================================ The Opera: Julianne, Big Bad Wolf, The Crone
        private static void Opera(IDictionary<string, CardDef> cards)
        {
            // True Love (4, heroic 0): If you don't have Romulo, summon him.
            foreach ((string id, string romulo) in new[] { ("KARA_06_03hp", "KARA_06_01"), ("KARA_06_03hpheroic", "KARA_06_01heroic") })
            {
                cards.Add(id, new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!HasRomulo(c)) Summon(g, c, Cards.FromId(romulo), s);
                    })
                }) { Configure = card => card.PlayAvailabilityPredicate = (c, _) => !HasRomulo(c) });
                // Romulo: Julianne is Immune.
                cards.Add(romulo, new CardDef(new Power { Aura = new Aura(AuraType.HERO, "KARA_06_01e") }));
            }
            cards.Add("KARA_06_01e", Enchantment(Effects.Immune));

            // Trembling (Passive): Enemy minions are 1/1 and cost (1). Heroic: Minions cost (1). Enemy minions are 1/1. (The Cost is an
            // aura on the hand; a minion is shrunk as it comes into play, so later buffs count.)
            cards.Add("KARA_05_01hp", Trembling(new Aura(AuraType.OP_HAND, Effects.SetCost(1)) { Condition = SelfCondition.IsMinion }));
            cards.Add("KARA_05_01hpheroic", Trembling(new Aura(AuraType.HANDS, Effects.SetCost(1)) { Condition = SelfCondition.IsMinion }));
            cards.Add("KARA_05_01e", Enchantment(Effects.SetAttackHealth(1)));

            // Twister (0): Deal 100 damage. Can't be used if Dorothee is alive. (Always the enemy hero. Dorothee is on the player's side.)
            // Heroic: from her 8th turn on she always draws Twisting Nether. DOUBT: one is made when her deck has none left.
            cards.Add("KARA_04_02hp", new CardDef(new Power
            {
                PowerTask = new DamageTask(100, EntityType.OP_HERO),
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.Card.Id != "KARA_04_01heroic" || g.HistoryFacts.Query.TurnsTaken(c.Id) < 8) return;
                        IPlayable nether = c.DeckZone.FirstOrDefault(p => p.Card.Id == "EX1_312") ?? (c.DeckZone.IsFull ? null : Entity.FromCard(c, Cards.FromId("EX1_312")));
                        if (nether != null) c.DeckZone.PutOnTop(nether);
                    })
                }
            }) {
                Configure = card =>
                {
                    card.PlayAvailabilityPredicate = (c, _) => !DorotheeLives(c.Game);
                    BossRules.MarkStandingTrigger(card);
                    card.Tags[GameTag.AI_MUST_PLAY] = 1;
                }
            });
            // Dorothee: Minions to the left have Charge. Minions to the right have Taunt.
            cards.Add(Dorothee, new CardDef(new Power
            {
                Aura = new MultiAura(
                    new Aura(AuraType.BOARD_EXCEPT_SOURCE, Effects.Charge) { Condition = new SelfCondition(p => SideOfDorothee(p) < 0), Restless = true },
                    new Aura(AuraType.BOARD_EXCEPT_SOURCE, Effects.TauntEff) { Condition = new SelfCondition(p => SideOfDorothee(p) > 0), Restless = true })
            }) { Configure = card => { card.SetPrintedCharge(false); card.Tags.Remove(GameTag.TAUNT); } });
        }

        private static bool HasRomulo(Controller c) =>
            c.BoardZone.AnyInteractable(m => !m.IsDead && (m.Card.Id == "KARA_06_01" || m.Card.Id == "KARA_06_01heroic"));

        private static CardDef Trembling(Aura cost) => new CardDef(new Power
        {
            Aura = cost,
            Trigger = new Trigger(TriggerType.SUMMON)
            {
                EitherTurn = true,
                TriggerSource = TriggerSource.OP_MINIONS,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if ((t ?? g.CurrentEventData?.EventSource) is Minion m && !m.Untouchable) Give(g, s, m, "KARA_05_01e");
                })
            }
        });

        private static bool DorotheeLives(Game g) =>
            g.Player1.BoardZone.AnyInteractable(m => Is(m, Dorothee) && !m.IsDead) || g.Player2.BoardZone.AnyInteractable(m => Is(m, Dorothee) && !m.IsDead);

        private static int SideOfDorothee(IPlayable p)
        {
            var dorothee = p.Controller.BoardZone.Interactable.FirstOrDefault(m => Is(m, Dorothee));
            return p is Minion m && dorothee != null ? m.ZonePosition.CompareTo(dorothee.ZonePosition) : 0;
        }

        // ================================================================ The Menagerie: The Curator, Nightbane, Terestian Illhoof
        private static void Menagerie(IDictionary<string, CardDef> cards)
        {
            // Gallery Protection (Passive): Your hero has Taunt.
            cards.Add("KARA_07_02", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.GAME_START) { SingleTask = new AddEnchantmentTask("KARA_07_02e", EntityType.HERO) }
            }));
            cards.Add("KARA_07_02e", Enchantment(new Effect(GameTag.TAUNT, EffectOperator.SET, 1)));
            // The escaping menagerie: Summon a random minion of a type (heroic Murlocs Escaping!: two).
            foreach ((string id, Race race, int count) in new[] {
                ("KARA_07_03", Race.MURLOC, 1), ("KARA_07_03heroic", Race.MURLOC, 2), ("KARA_07_05", Race.BEAST, 1), ("KARA_07_05heroic", Race.BEAST, 1),
                ("KARA_07_06", Race.DEMON, 1), ("KARA_07_06heroic", Race.DEMON, 1), ("KARA_07_07", Race.MECHANICAL, 1), ("KARA_07_07heroic", Race.MECHANICAL, 1),
                ("KARA_07_08", Race.DRAGON, 1), ("KARA_07_08heroic", Race.DRAGON, 1) })
                cards.Add(id, new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
                        {
                            g.OnRandomHappened(true);
                            Summon(g, c, RandomBoardMinion(g, card => card.IsRace(race)), s);
                        }
                    })
                }));

            // Manastorm (Passive): Players start with 10 Mana Crystals.
            cards.Add("KARA_11_02", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.GAME_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (Controller player in new[] { g.Player1, g.Player2 })
                            Generic.ChangeManaCrystal(player, 10 - player.BaseMana, false);
                    })
                }
            }));

            // Dark Pact (Passive): Only Icky Imps can damage Illhoof!
            cards.Add("KARA_09_04", new CardDef(new Power { Aura = new Aura(AuraType.HERO, Effects.Immune) }));
            // Icky Imp: Deathrattle: Resummon this minion and Illhoof loses 2 Health. (Not damage: Immune does not stop it. A stolen Imp comes
            // back for the player who had it and still hurts Illhoof.)
            foreach (string id in new[] { "KARA_09_03a", "KARA_09_03a_heroic" })
                cards.Add(id, new CardDef(new Power
                {
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        // untouchable-ok: board insertion slot bound.
                        Summon(g, c, Cards.FromId(id), s, s is Minion imp && imp.LastBoardPosition >= 0 ? Math.Min(imp.LastBoardPosition, c.BoardZone.Count) : -1);
                        LoseHealth(Illhoof(g), 2);
                    })
                }));
            // Many Imps! (2): Summon 2 Icky Imps. Summon Kil'rek (4).
            cards.Add("KARA_09_03", SummonPower("KARA_09_03a", 2));
            cards.Add("KARA_09_03heroic", SummonPower("KARA_09_03a_heroic", 2));
            cards.Add("KARA_09_05", SummonPower("KARA_09_08", 1));
            cards.Add("KARA_09_05heroic", SummonPower("KARA_09_08_heroic", 1));
            // Shadow Volley (6, heroic 4): Deal 3 damage to all non-Demon minions.
            foreach (string id in new[] { "KARA_09_06", "KARA_09_06heroic" })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = ComplexTask.Create(
                        new IncludeTask(EntityType.ALLMINIONS),
                        new FilterStackTask(new SelfCondition(p => !p.Card.IsRace(Race.DEMON))),
                        new DamageTask(3, EntityType.STACK, true))
                }));
            // Steal Life (6, heroic 4): Deal 5 damage. Restore 5 Health to your hero.
            foreach (string id in new[] { "KARA_09_07", "KARA_09_07heroic" })
                cards.Add(id, new CardDef(TargetAny, new Power
                {
                    PowerTask = ComplexTask.Create(new DamageTask(5, EntityType.TARGET, true), new HealTask(5, EntityType.HERO))
                }));
        }

        private static Hero Illhoof(Game g) =>
            new[] { g.Player1.Hero, g.Player2.Hero }.FirstOrDefault(h => h.HeroPower?.Card.Id == "KARA_09_04");

        private static void LoseHealth(Hero hero, int amount)
        {
            if (hero == null || hero.ToBeDestroyed) return;
            hero.Damage += amount;
            if (hero.Health <= 0) hero.ToBeDestroyed = true;
        }

        // ================================================================ The Spire: Shade of Aran, Netherspite
        private static void Spire(IDictionary<string, CardDef> cards)
        {
            // Ley Lines (Passive): Both players have Spell Damage +3 (heroic +5).
            foreach ((string id, int bonus) in new[] { ("KARA_12_02", 3), ("KARA_12_02H", 5) })
                cards.Add(id, new CardDef(new Power { Aura = new Aura(AuraType.CONTROLLERS, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, bonus)) }));
            // Flame Wreath (3): Secret: When an enemy attacks, deal 5 (heroic 10) damage to all other enemies. (The attack goes on.)
            foreach ((string id, int damage) in new[] { ("KARA_12_03", 5), ("KARA_12_03H", 10) })
                cards.Add(id, new CardDef(new Power
                {
                    Trigger = new Trigger(TriggerType.ATTACK)
                    {
                        TriggerSource = TriggerSource.ENEMY,
                        SingleTask = ComplexTask.Secret(
                            new CustomTask((g, c, s, t, stack) =>
                            {
                                var attacker = g.CurrentEventData?.EventSource;
                                stack.Playables = new IPlayable[] { c.Opponent.Hero }.Concat(c.Opponent.BoardZone.Interactable)
                                    .Where(p => p != attacker && !((ICharacter)p).IsDead).ToList();
                            }),
                            new DamageTask(damage, EntityType.STACK, true))
                    }
                }));

            // Nether Rage (2, heroic 1): Give your hero +3 (heroic +8) Attack this turn.
            cards.Add("KARA_08_02", new CardDef(new Power { PowerTask = new AddEnchantmentTask("KARA_08_02e", EntityType.HERO), Aura = RedBeamOnHero() }) { Configure = BossRules.MarkStandingTrigger });
            cards.Add("KARA_08_02H", new CardDef(new Power { PowerTask = new AddEnchantmentTask("KARA_08_02eH", EntityType.HERO), Aura = RedBeamOnHero() }) { Configure = BossRules.MarkStandingTrigger });
            cards.Add("KARA_08_02e", OneTurn(Effects.Attack_N(3)));
            cards.Add("KARA_08_02eH", OneTurn(Effects.Attack_N(8)));
            // Nether Breath (4, heroic 3): Change the Health of all enemy minions to 1.
            foreach (string id in new[] { "KARA_08_03", "KARA_08_03H" })
                cards.Add(id, new CardDef(new Power { PowerTask = new AddEnchantmentTask("KARA_08_03e", EntityType.OP_MINIONS) }));
            cards.Add("KARA_08_03e", Enchantment(Effects.SetMaxHealth(1)));
            // Empowerment (2): Give your hero +8 Attack this turn.
            cards.Add("KARA_08_04", new CardDef(new Power { PowerTask = new AddEnchantmentTask("KARA_08_04e", EntityType.HERO) }));
            // Terrifying Roar (3, heroic 2): Return an enemy minion to your opponent's hand.
            foreach (string id in new[] { "KARA_08_05", "KARA_08_05H" })
                cards.Add(id, new CardDef(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } },
                    new Power { PowerTask = new ReturnHandTask(EntityType.TARGET) }));

            // The portals stand on the player's side, Red at the left end and Blue at the right, and can't be touched. A beam goes to the
            // minion next to its portal; with none there it goes to Netherspite.
            // Blue Portal: The character in the blue beam only takes 1 damage at a time. (CombatRules' damage caps read InBeam.)
            cards.Add(BluePortal, new CardDef(new Power()));
            // Red Portal: The character in the red beam has Windfury. (A minion through the board aura, Netherspite through his Hero Power's.)
            cards.Add(RedPortal, new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE, "KARA_08_08e2") { Condition = new SelfCondition(p => InBeam(p.Game, RedPortal) == p), Restless = true }
            }));
            cards.Add("KARA_08_08e2", Enchantment(Effects.Windfury));
            foreach (string id in new[] { "KARA_08_01", "KARA_08_01H" }) cards.Add(id, new CardDef(new Power()));
        }

        private static Aura RedBeamOnHero() => new Aura(AuraType.HERO, new Effect(GameTag.WINDFURY, EffectOperator.SET, 1))
        {
            Condition = new SelfCondition(p => InBeam(p.Game, RedPortal) == p),
            Restless = true
        };

        /// <summary>The Blue Portal's rule, for the damage caps: one damage at a time.</summary>
        internal static int CapDamage(ICharacter target, int damage) => damage > 1 && InBeam(target.Game, BluePortal) == target ? 1 : damage;

        /// <summary>The character a portal's beam rests on, or null when that portal is not in play.</summary>
        public static ICharacter InBeam(Game g, string portalId)
        {
            foreach (Controller side in new[] { g.Player1, g.Player2 })
            {
                // untouchable-ok: the portal itself is Untouchable, and the beam reads the board position next to it.
                var portal = side.BoardZone.FirstOrDefault(m => Is(m, portalId));
                if (portal == null) continue;
                int next = portal.ZonePosition + (portalId == RedPortal ? 1 : -1);
                // untouchable-ok: the beam reads the board position next to the portal and checks Untouchable itself.
                if (next >= 0 && next < side.BoardZone.Count && side.BoardZone[next] is Minion m && !m.Untouchable && !m.IsDead) return m;
                return new[] { g.Player1.Hero, g.Player2.Hero }.FirstOrDefault(h => h.Card.Id == "KARA_08_01" || h.Card.Id == "KARA_08_01H");
            }
            return null;
        }

        // ================================================================ The Spire: Free Medivh! (Nazra Wildaxe, then Prince Malchezaar)
        private static void FreeMedivh(IDictionary<string, CardDef> cards)
        {
            // The Horde (2): Summon a 3/2 Orc. Heroic: a 3/3 Orc with Charge.
            cards.Add("KARA_13_02", SummonPower("KARA_13_03", 1));
            cards.Add("KARA_13_02H", SummonPower("KARA_13_03H", 1));
            // Shadow Bolt Volley (3): Deal 4 damage to three random enemies.
            cards.Add("KARA_13_11", new CardDef(new Power { PowerTask = ComplexTask.DamageRandomTargets(3, EntityType.ENEMIES, 4, true) }));
            cards.Add("KARA_13_11e", Enchantment(Effects.SetMaxHealth(1)));
            // Demonic Presence (3): Draw 2 (heroic 3) cards. Gain 10 Armor.
            cards.Add("KARA_13_12", new CardDef(new Power { PowerTask = ComplexTask.Create(new EnqueueTask(2, new DrawTask()), new ArmorTask(10)) }));
            cards.Add("KARA_13_12H", new CardDef(new Power { PowerTask = ComplexTask.Create(new EnqueueTask(3, new DrawTask()), new ArmorTask(10)) }));
            // Atiesh: After you cast a spell, summon a random minion of that Cost. Lose 1 Durability.
            cards.Add(Atiesh, new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var spell = t ?? g.CurrentEventData?.EventSource as IPlayable;
                        if (spell == null || !(s is Weapon staff) || staff.ToBeDestroyed) return;
                        g.OnRandomHappened(true);
                        Summon(g, c, RandomMinionOfCost(g, spell.Cost), s);
                        staff.Damage += 1;
                    })
                }
            }));
            // Nazra's defeat brings Prince Malchezaar instead of ending the match.
            foreach ((string id, bool heroic) in new[] { ("KARA_13_01", false), ("KARA_13_01H", true) })
                cards.Add(id, new CardDef(new Power()) { Configure = card => BossRules.ReplaceDeath(card, owner => BringMalchezaar(owner, heroic)) });
        }

        // Nazra Wildaxe's weapon and minions go without their Deathrattles; Prince Malchezaar stands in her place with full Health, 8 Mana
        // Crystals (heroic 10) and a deck and hand of his own; Medivh hands the player Atiesh; and the player's turn ends.
        // Twisting Nether is on top of the deck: he draws it at the start of his first turn.
        // DOUBT: the size of his new hand (4). His heroic Armor (30) is from published guides to the fight.
        public static readonly IReadOnlyList<(string Card, int Count)> MalchezaarDeck = new[] {
            ("CS2_234", 2), ("CS2_063", 2), ("EX1_596", 2), ("EX1_316", 2), ("EX1_309", 2), ("CS2_065", 2), ("BRM_006", 2), ("EX1_312", 1), ("EX1_411", 1),
            ("EX1_319", 2), ("EX1_306", 2), ("KAR_089", 2), ("CS2_059", 2), ("KARA_13_11", 2), ("KARA_13_12", 2), ("EX1_301", 2)
        };

        private static void BringMalchezaar(Controller owner, bool heroic)
        {
            Game g = owner.Game;
            Hero nazra = owner.Hero;
            nazra.HeroPower.ActivatedTrigger?.Remove();
            if (nazra.Weapon != null) nazra.RemoveWeapon();
            // untouchable-ok: the whole side of the board leaves play with its hero.
            foreach (Minion m in owner.BoardZone.ToArray()) owner.SetasideZone.Add(owner.BoardZone.Remove(m));
            foreach (var card in owner.HandZone.ToArray()) owner.SetasideZone.Add(owner.HandZone.Remove(card));
            foreach (var card in owner.DeckZone.ToArray()) owner.SetasideZone.Add(owner.DeckZone.Remove(card));
            var tags = new EntityData { [GameTag.ZONE] = (int)Zone.PLAY };
            if (heroic) tags[GameTag.ARMOR] = 30;
            owner.AddHeroAndPower(Cards.FromId(heroic ? "KARA_13_06H" : "KARA_13_06"), null, tags);
            HeroSwapRules.RebindAuras(owner, nazra, owner.Hero);
            // The client's own scene for his arrival: his name on the plate, and what he and Moroes say.
            g[GameTag.MISSION_EVENT] = 9;
            owner.PlayState = PlayState.PLAYING;
            int crystals = heroic ? 10 : 8;
            if (owner.BaseMana < crystals) Generic.ChangeManaCrystal(owner, crystals - owner.BaseMana, false);

            foreach (var (card, count) in MalchezaarDeck)
                for (int copy = 0; copy < count; copy++)
                    if (card != "EX1_312") Entity.FromCard(owner, Cards.FromId(heroic && card == "KARA_13_12" ? "KARA_13_12H" : card), zone: owner.DeckZone);
            owner.DeckZone.Shuffle();
            for (int draw = 0; draw < 4; draw++) Generic.Draw(owner);
            owner.DeckZone.Add(Entity.FromCard(owner, Cards.FromId("EX1_312")));

            new WeaponTask(Atiesh).Process(g, owner.Opponent, owner.Opponent.Hero, null);
            AutoPlayRules.RequestTurnEnd(owner.Opponent);
        }

        private static CardDef SummonPower(string minion, int count) => new CardDef(
            new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power { PowerTask = new SummonTask(minion, count) });

        private static CardDef Enchantment(params IEffect[] effects) => new CardDef(new Power { Enchant = new Enchant(effects) });
    }
}
