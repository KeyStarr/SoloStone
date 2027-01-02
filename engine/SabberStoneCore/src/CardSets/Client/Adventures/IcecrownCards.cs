using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // The Knights of the Frozen Throne missions (August 2017, adventure 402): the bosses' heroes, Hero Powers and own cards.
    // Written from the cards' own text and the public wiki. The player brings a deck of their own, except in the Prologue.
    // A boss's standing rules sit on its hero card (a trigger that is live from the start of the game), so that they stay when
    // its Hero Power is replaced. "DOUBT" marks a rule that neither the card text nor the wiki settles.
    public static class IcecrownCards
    {
        private const string PrologueKing = "ICCA01_001", Tirion = "ICCA01_013", LichKing = "ICCA08_001", Valithria = "ICCA10_001";
        private const string Bite = "ICCA05_002p", Bitten = "ICCA05_002e", Frostmourne = "ICCA08_020", Soul = "ICCA08_033";
        private const string Scourge = "ICCA08_002p", Harvest = "ICCA08_032p", Winter = "ICCA08_030p";

        // Private storage key for the minions Frostmourne took (PayloadRules).
        private const int TakenKey = 134201;

        internal static void Apply(Action<string, Action<Card>> register)
        {
            var cards = new Dictionary<string, CardDef>();
            foreach (string id in Plain) cards.Add(id, new CardDef(new Power()));
            Prologue(cards);
            LowerCitadel(cards);
            UpperReaches(cards);
            FrozenThrone(cards);
            foreach (var entry in cards) register(entry.Key, card => Configure(card, entry.Value));
        }

        // Heroes without a rule of their own, and minions and weapons whose whole text is in their tags.
        private static readonly string[] Plain = {
            "ICCA01_004t", "ICCA01_005", "ICCA04_001", "ICCA04_004", "ICCA05_003", "ICCA06_001", "ICCA06_003",
            "ICCA07_001h2", "ICCA07_001h3", "ICCA07_020", "ICCA08_002t", "ICCA08_022e2", "ICCA08_033", "ICCA09_002", Valithria,
        };

        // ================================================================ The Prologue: the Lich King, then Tirion Fordring
        // Jaina's deck after she rises. The wiki speaks of 25 cards but lists these 17 (its Death Knight cards are handed to her).
        // DOUBT: the missing 8 cards; only the listed ones are used.
        public static readonly IReadOnlyList<(string Card, int Count)> FrostJainaDeck = new[] {
            ("NEW1_012", 2), ("CS2_027", 2), ("CS2_024", 2), ("OG_081", 1), ("ICC_838", 1), ("EX1_066", 2), ("EX1_012", 1),
            ("ICC_853", 1), ("EX1_284", 2), ("OG_318", 1), ("ICC_705", 2)
        };

        // Tirion's deck under his five scripted cards.
        public static readonly IReadOnlyList<(string Card, int Count)> TirionDeck = new[] {
            ("UNG_960", 2), ("EX1_362", 2), ("CS2_093", 2), ("UNG_962", 2), ("GVG_061", 2), ("OG_222", 1), ("KAR_077", 2),
            ("CFM_815", 1), ("GVG_060", 2), ("UNG_950", 1), ("EX1_015", 2), ("EX1_556", 2), ("CS2_182", 2), ("CS2_222", 2)
        };

        // The Death Knight cards the Lich King hands Jaina on her 2nd, 4th, 6th, 8th and 10th turn after rising.
        // DOUBT: "every even turn" is read as Jaina's own turns.
        private static readonly string[] DeathKnightGifts = { "ICC_314t6", "ICC_314t5", "ICC_314t7", "ICC_314t1", "ICC_314t8" };

        private static void Prologue(IDictionary<string, CardDef> cards)
        {
            // The Lich King's three turns are a script, played as his turn ends: Blood Tap and Army of the Dead; Frostmourne and an
            // attack with everything; Bolster and the last attack. On Jaina's third turn her draw is a Magma Rager.
            cards.Add(PrologueKing, new CardDef(new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask((g, c, s, t, stack) => ScriptedTurn(g, c, (Hero)s)) },
                    new Trigger(TriggerType.TURN_START)
                    {
                        EitherTurn = true,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (g.CurrentPlayer == c || c.Hero != s) return;
                            var hero = (Hero)s;
                            hero[GameTag.TAG_SCRIPT_DATA_NUM_2] += 1;
                            if (hero[GameTag.TAG_SCRIPT_DATA_NUM_2] == 3 && !c.Opponent.DeckZone.IsFull)
                                Entity.FromCard(c.Opponent, Cards.FromId("CS2_118"), zone: c.Opponent.DeckZone);
                        })
                    })
            }) { Configure = card => { BossRules.MarkStandingTrigger(card); BossRules.MarkUnseenTrigger(card); BossRules.ReplaceOpponentDeath(card, Rise); } });

            // Blood Tap (1): The next spell you cast this turn costs (0).
            cards.Add("ICCA01_003", new CardDef(new Power { PowerTask = new AddEnchantmentTask("CFM_687e", EntityType.CONTROLLER) }));
            // Army of the Dead (10): Summon seven 3/3 Ghouls with Taunt.
            cards.Add("ICCA01_004", new CardDef(new Power { PowerTask = new SummonTask("ICCA01_004t", 7) }));

            // DOUBT: retail also scripts when Tirion plays his five cards; here they are only dealt to him, and the AI plays them.
            // Tirion: no trigger until he takes the Lich King's place (the hero swap turns it on). It counts Jaina's turns.
            cards.Add(Tirion, new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentPlayer == c || c.Hero != s) return;
                        var hero = (Hero)s;
                        int turn = hero[GameTag.TAG_SCRIPT_DATA_NUM_1] += 1;
                        if (turn % 2 == 0 && turn / 2 <= DeathKnightGifts.Length)
                            AddToHand(c.Opponent, Cards.FromId(DeathKnightGifts[turn / 2 - 1]));
                    })
                }
            }));
        }

        // The client mission script's events: the Lich King's line for Frostmourne, and Tirion's, which also renames the banner.
        private const int FrostmourneDrawn = 102, TirionArrives = 105;

        private static void ScriptedTurn(Game g, Controller c, Hero king)
        {
            if (c.Hero != king || g.State == State.COMPLETE) return;
            int turn = king[GameTag.TAG_SCRIPT_DATA_NUM_1] += 1;
            Hero jaina = c.Opponent.Hero;
            bool Over() => g.State == State.COMPLETE || c.Opponent.Hero != jaina || c.Hero != king;

            if (turn == 1)
            {
                CastCopy(g, c, king, Cards.FromId("ICCA01_003"));
                CastCopy(g, c, king, Cards.FromId("ICCA01_004"));
                return;
            }
            if (turn == 2)
            {
                g[GameTag.MISSION_EVENT] = FrostmourneDrawn;
                new WeaponTask("ICCA01_005").Process(g, c, king, null);
            }
            else CastCopy(g, c, king, Cards.FromId("AT_068"));
            g.AuraUpdate();

            var attackers = new List<ICharacter> { king };
            attackers.AddRange(c.BoardZone.Interactable);
            foreach (ICharacter attacker in attackers)
            {
                if (Over() || jaina.IsDead) break;
                if (attacker.IsDead || attacker.IsFrozen || attacker.AttackDamage == 0 || attacker.NumAttacksThisTurn > 0) continue;
                if (attacker is Minion m && (m.Zone?.Type != Zone.PLAY || turn == 1)) continue;
                // A hero stands in no zone, so AdventureEffects.EffectAttack would pass it by.
                Generic.ForcedAttack(c, attacker, jaina);
                g.DeathProcessingAndAuraUpdate();
            }
            // The script ends with Jaina's defeat, whatever she did to hold it off.
            if (turn >= 3 && !Over())
            {
                jaina.ToBeDestroyed = true;
                g.DeathProcessingAndAuraUpdate();
            }
        }

        // Jaina's defeat raises her as Frost Lich Jaina with a second deck, and Tirion Fordring takes the Lich King's place. Both
        // sides start from nothing, with no Mana Crystals, and Jaina moves first.
        // DOUBT: Jaina's opening hand after rising (3 cards), and that she rises without the hero card's 5 Armor.
        private static void Rise(Controller player)
        {
            Game g = player.Game;
            Controller boss = player.Opponent;
            // The Lich King's own trigger effect in the client is this moment: Jaina falls and rises, then Tirion enters. The client
            // finds Jaina by her new hero and Tirion by the LINKED_ENTITY he is given, in that order, and holds the End Turn
            // button until he has entered.
            int lichKing = boss.Hero.Id;
            if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, lichKing, "", -1, 0, effectIndex: 0));
            foreach (Controller side in new[] { boss, player }) ClearSide(side);
            NewHero(player, "ICC_833", null);
            NewHero(boss, Tirion, "AT_132_PALADIN");
            boss.Hero[GameTag.LINKED_ENTITY] = lichKing;
            if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            g[GameTag.MISSION_EVENT] = TirionArrives;
            foreach (Controller side in new[] { player, boss })
            {
                side.BaseMana = 0;
                side.UsedMana = 0;
                side.OverloadOwed = 0;
                side.OverloadLocked = 0;
                side.TemporaryMana = 0;
            }

            foreach (var (card, count) in FrostJainaDeck)
                for (int copy = 0; copy < count; copy++) Entity.FromCard(player, Cards.FromId(card), zone: player.DeckZone);
            player.DeckZone.Shuffle();
            for (int draw = 0; draw < 3; draw++) Generic.Draw(player);

            foreach (var (card, count) in TirionDeck)
                for (int copy = 0; copy < count; copy++) Entity.FromCard(boss, Cards.FromId(card), zone: boss.DeckZone);
            boss.DeckZone.Shuffle();
            // Warlock on Fire is his second draw and A. F. Kay his first: the deck's top is added last.
            Entity.FromCard(boss, Cards.FromId("ICCA01_011"), zone: boss.DeckZone);
            Entity.FromCard(boss, Cards.FromId("ICCA01_010"), zone: boss.DeckZone);
            foreach (string id in new[] { "ICCA01_007", "ICCA01_008", "ICCA01_009" }) AddToHand(boss, Cards.FromId(id));

            AutoPlayRules.RequestTurnEnd(boss);
        }

        // Everything a side has leaves play without Deathrattles.
        private static void ClearSide(Controller side)
        {
            if (side.Hero.Weapon != null)
            {
                side.Hero.Weapon.ActivatedTrigger?.Remove();
                side.Hero.RemoveWeapon();
            }
            // untouchable-ok: the whole side of the board leaves play with its hero.
            foreach (Minion m in side.BoardZone.ToArray()) side.SetasideZone.Add(side.BoardZone.Remove(m));
            foreach (var card in side.HandZone.ToArray()) side.SetasideZone.Add(side.HandZone.Remove(card));
            foreach (var card in side.DeckZone.ToArray()) side.SetasideZone.Add(side.DeckZone.Remove(card));
            foreach (var secret in side.SecretZone.ToArray())
            {
                secret.ActivatedTrigger?.Remove();
                side.SetasideZone.Add(side.SecretZone.Remove(secret));
            }
        }

        private static void NewHero(Controller c, string hero, string power)
        {
            Hero old = c.Hero;
            old.ActivatedTrigger?.Remove();
            Retire(old.HeroPower);
            c.AddHeroAndPower(Cards.FromId(hero), power == null ? null : Cards.FromId(power),
                new EntityData { [GameTag.ZONE] = (int)Zone.PLAY, [GameTag.ARMOR] = 0 });
            HeroSwapRules.RebindAuras(c, old, c.Hero);
            c.PlayState = PlayState.PLAYING;
        }

        // A Hero Power that is being replaced stops listening.
        private static void Retire(HeroPower power)
        {
            power.ActivatedTrigger?.Remove();
            power.OngoingEffect?.Remove();
        }

        private static void SetPower(Controller c, IEntity source, string id)
        {
            HeroPower old = c.Hero.HeroPower;
            if (old.Card.IsSameCardAs(Cards.FromId(id))) return;
            Retire(old);
            var power = (HeroPower)Entity.FromCard(c, Cards.FromId(id), new EntityData { [GameTag.CREATOR] = source.Id });
            c.SetasideZone.Add(old);
            c.Hero.HeroPower = power;
            BasicHeroPowerRules.EnrollPowerAuras(c, power);
        }

        // ================================================================ The Lower Citadel: Marrowgar, Saurfang, Deathwhisper
        private static void LowerCitadel(IDictionary<string, CardDef> cards)
        {
            // Skeletal Reconstruction (0): Restore your hero to full Health.
            cards.Add("ICCA06_002p", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => c.Hero.TakeFullHeal((IPlayable)s))
            }));
            // Bone Storm (2): Deal 1 damage to all enemies. Draw a card.
            cards.Add("ICCA06_004", new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(new DamageTask(1, EntityType.ENEMIES, true), new DrawTask())
            }));
            // Bone Spike: At the start of your turn, deal 15 damage to the enemy hero.
            cards.Add("ICCA06_005", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new DamageTask(15, EntityType.OP_HERO) }
            }));
            // Skeletal Knight: Deathrattle: Add a Knights of the Frozen Throne card to your opponent's hand.
            // DOUBT: any collectible card of that set, of any class.
            cards.Add("ICCA11_001", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = Cards.All.Where(x => x.Set == CardSet.ICECROWN && x.Collectible && x.Implemented)
                        .OrderBy(x => x.AssetId).ToList();
                    if (pool.Count == 0) return;
                    g.OnRandomHappened(true);
                    AddToHand(c.Opponent, pool[g.Random.Next(pool.Count)]);
                })
            }));

            // Blood Rune (Passive): Can only take damage from weapons. (PreventsDamage below, read as damage is dealt.)
            cards.Add("ICCA09_001p", Passive(new Power()));
            // Blood Beast: At the start of your turn, restore 3 Health to your hero.
            cards.Add("ICCA09_001t1", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new HealTask(3, EntityType.HERO) }
            }));

            // Lady Deathwhisper. Whisper of Death is cast by itself at the start of each of her turns, and once as the game starts,
            // so that Valithria begins damaged. DOUBT: when retail casts it.
            cards.Add("ICCA10_009", Standing(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero != s || c.Hero.HeroPower.Card.Id != "ICCA10_009p" || c.HeroPowerDisabled) return;
                        if (g.Turn != 1 && g.CurrentPlayer != c) return;
                        var hits = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && m.Health > 1)
                            .Select(m => (Minion: m, Damage: m.Health - 1)).ToList();
                        foreach (var hit in hits) hit.Minion.TakeDamage(c.Hero.HeroPower, hit.Damage);
                    })
                }
            }));
            // Whisper of Death (Hero Power): Damage all enemy minions until they have 1 Health. (Never used by hand.)
            cards.Add("ICCA10_009p", Passive(new Power()));
        }

        // Saurfang's Blood Rune: only a weapon hurts him, which is a hero attacking with one, or the weapon's own effect.
        // DOUBT: a hero attacking without a weapon (Claw, Shapeshift), and fatigue, do nothing to him.
        internal static bool PreventsDamage(Hero target, IPlayable source, bool fatigue)
        {
            if (target?.HeroPower?.Card.Id != "ICCA09_001p" || target.Controller.HeroPowerDisabled) return false;
            if (!fatigue && source is Weapon) return false;
            return fatigue || !(HeroSwapRules.ResolvePhaseHero(source) is Hero attacker && attacker.Weapon != null);
        }

        // Valithria Dreamwalker: Can't attack or be attacked while damaged.
        internal static bool Asleep(ICharacter character) =>
            character is Minion m && m.Card.IsSameCardAs(Cards.FromId(Valithria)) && m.Damage > 0 && !m.IsSilenced;

        // The client keeps its own copy of "can't attack", so it is told whenever her damage (or a Silence) changes the answer.
        internal static void PublishSleep(ICharacter character, bool before)
        {
            if (!character.Game.History || Asleep(character) == before) return;
            character.Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(character.Id, GameTag.CANT_ATTACK, Asleep(character) ? 1 : 0));
        }

        // ================================================================ The Upper Reaches: Lana'thel, Putricide, Sindragosa
        private static void UpperReaches(IDictionary<string, CardDef> cards)
        {
            // Blood-Queen Lana'thel casts Bite of the Blood-Queen on the player as the game starts, and again at the start of her turn
            // when the player's Hero Power has been replaced. DOUBT: that retail casts it on the first turn, not later.
            cards.Add("ICCA05_001", Standing(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero != s || c.Opponent.Hero.HeroPower.Card.IsSameCardAs(Cards.FromId(Bite)) || g.Turn != 1 && g.CurrentPlayer != c) return;
                        CastCopy(g, c, s, Cards.FromId("ICCA05_020"));
                    })
                }
            }));
            // Vampiric Leech (2): Lifesteal. Deal 3 damage.
            cards.Add("ICCA05_004p", new CardDef(TargetAny, new Power { PowerTask = new DamageTask(3, EntityType.TARGET, true) }));
            // Bite of the Blood-Queen (1): Turn a hero into a Vampire (it gets Vampiric Bite). The enemy hero: the card's own side
            // has no use for it.
            cards.Add("ICCA05_020", Spell((g, c, s) => SetPower(c.Opponent, s, Bite)));
            // Vampiric Bite (0): Give a non-Vampire +2/+2. You must use this. A turn ended without using it bites a random minion.
            // DOUBT: retail refuses the End Turn button instead; and only minions can be bitten.
            cards.Add(Bite, new CardDef(TargetMinion, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => { if (t is Minion m) Give(g, s, m, Bitten); }),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var power = (HeroPower)s;
                        if (c.Hero.HeroPower != power || power.IsExhausted || c.HeroPowerDisabled
                            || !CostRules.CanPay(c, CostRules.Quote(c, power))) return;
                        var food = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                            .Where(m => !m.IsDead && !IsBitten(m)).ToList();
                        if (food.Count == 0) return;
                        g.OnRandomHappened(true);
                        power.IsExhausted = true;
                        Give(g, power, food[g.Random.Next(food.Count)], Bitten);
                    })
                }
            }) { Configure = card => card.SourceTargetingPredicate = (_, target) => target is Minion m && !IsBitten(m) });
            cards.Add(Bitten, new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) }));
            // Blood Essence (1): Transform 2 random minions in your opponent's hand into spells. DOUBT: random collectible spells.
            cards.Add("ICCA05_021", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var minions = c.Opponent.HandZone.Where(p => p is Minion).ToList();
                    for (int i = 0; i < 2 && minions.Count > 0; i++)
                    {
                        g.OnRandomHappened(true);
                        var minion = minions[g.Random.Next(minions.Count)];
                        minions.Remove(minion);
                        Card spell = RandomCard(g, x => x.Type == CardType.SPELL && !x.IsQuest);
                        if (spell != null) Generic.ChangeEntityBlock(c.Opponent, minion, spell, true);
                    }
                })
            }));

            // Professor Putricide starts with 15 Armor. Each time the player breaks it, he moves to the next phase.
            cards.Add("ICCA07_001", Standing(new Power
            {
                Trigger = new Trigger(TriggerType.GAME_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) => { if (c.Hero == s) c.Hero.Armor = 15; })
                }
            }));
            // Mad Science: All Secrets cost (0). Madder Science: All weapons cost (1). Maddest Science: All cards cost (5).
            // DOUBT: "all" includes the player's cards.
            cards.Add("ICCA07_002p", Science(new Aura(AuraType.HANDS, Effects.SetCost(0)) { Condition = new SelfCondition(p => p is Spell spell && spell.IsSecret) }));
            cards.Add("ICCA07_003p", Science(new Aura(AuraType.HANDS, Effects.SetCost(1)) { Condition = new SelfCondition(p => p is Weapon) }));
            cards.Add("ICCA07_005p", Science(new Aura(AuraType.HANDS, Effects.SetCost(5))));
            // Festergut: At the end of your turn, deal 3 damage to all enemy minions.
            cards.Add("ICCA07_008", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new DamageTask(3, EntityType.OP_MINIONS) }
            }));

            // Unchained Magic (1): Deal 3 damage to the enemy hero for each spell in their hand. DOUBT: one hit, so Spell Damage once.
            cards.Add("ICCA04_002", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int spells = c.Opponent.HandZone.Count(p => p is Spell);
                    if (spells > 0) new DamageTask(3 * spells, EntityType.OP_HERO, true).Process(g, c, s, null);
                })
            }));
            // Frost Breath (Triggered): At 20 (then 10) Health, transforms all enemy minions into Blocks of Ice. It checks as the
            // hero takes damage; after the second the Hero Power is Ice Claw. DOUBT: one hit past both marks transforms once.
            cards.Add("ICCA04_009p", FrostBreath(20, "ICCA04_010p"));
            cards.Add("ICCA04_010p", FrostBreath(10, "ICCA04_011p"));
            // Ice Claw (2): Deal 2 damage.
            cards.Add("ICCA04_011p", new CardDef(TargetAny, new Power { PowerTask = new DamageTask(2, EntityType.TARGET, true) }));
        }

        private static bool IsBitten(Minion m) => m.AppliedEnchantments?.Any(e => e.Card.IsSameCardAs(Cards.FromId(Bitten))) == true;

        private static CardDef Science(Aura aura) => Passive(new Power
        {
            Aura = aura,
            Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
            {
                TriggerSource = TriggerSource.HERO,
                EitherTurn = true,
                SingleTask = new CustomTask((g, c, s, t, stack) => Evolve(g, c, (HeroPower)s))
            }
        });

        // Putricide's next phase: the same Health, a new Hero Power, and one of his creatures.
        private static void Evolve(Game g, Controller c, HeroPower power)
        {
            Hero old = c.Hero;
            if (old.HeroPower != power || old.Armor > 0 || old.Health <= 0 || old.ToBeDestroyed) return;
            (string hero, string next, string pet, int armor) = old.Card.Id switch
            {
                "ICCA07_001" => ("ICCA07_001h2", "ICCA07_003p", "ICCA07_008", 15),
                // DOUBT: the third phase has no Armor of its own.
                "ICCA07_001h2" => ("ICCA07_001h3", "ICCA07_005p", "ICC_405", 0),
                _ => (null, null, null, 0)
            };
            if (hero == null) return;
            Retire(power);
            var current = HeroSwapRules.ReplacePhaseHero(c, Cards.FromId(hero), Cards.FromId(next), old.BaseHealth);
            current.Armor = armor;
            Summon(g, c, Cards.FromId(pet), current);
        }

        private static CardDef FrostBreath(int health, string next) => Passive(new Power
        {
            Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
            {
                TriggerSource = TriggerSource.HERO,
                EitherTurn = true,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Hero.HeroPower != s || c.Hero.Health > health || c.Hero.Health <= 0) return;
                    SetPower(c, s, next);
                    foreach (Minion m in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToList())
                        Generic.TransformBlock(c.Opponent, Cards.FromId("ICCA04_004"), m);
                })
            }
        });

        // ================================================================ The Frozen Throne: the Lich King
        private static void FrozenThrone(IDictionary<string, CardDef> cards)
        {
            // His turns: the class's challenge card on the first; Frostmourne put on top of his deck on the seventh. With a full hand
            // his rightmost card becomes Frostmourne instead, and the next turn tries again. He plays no cards while he wields it.
            // DOUBT: "turn 7" is read as the Lich King's own seventh turn.
            cards.Add(LichKing, new CardDef(new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.TURN_START)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (c.Hero != s) return;
                            var hero = (Hero)s;
                            int turn = hero[GameTag.TAG_SCRIPT_DATA_NUM_1] += 1;
                            if (turn == 1) PlayChallenge(g, c, hero);
                            if (turn >= 7 && hero[GameTag.TAG_SCRIPT_DATA_NUM_2] == 0)
                            {
                                if (c.HandZone.IsFull) Generic.ChangeEntityBlock(c, c.HandZone[c.HandZone.Count - 1], Cards.FromId(Frostmourne), true);
                                else
                                {
                                    hero[GameTag.TAG_SCRIPT_DATA_NUM_2] = 1;
                                    if (!c.DeckZone.IsFull) Entity.FromCard(c, Cards.FromId(Frostmourne), zone: c.DeckZone);
                                }
                            }
                            CheckSouls(c);
                        })
                    },
                    new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask((g, c, s, t, stack) => { if (c.Hero == s) CheckSouls(c); }) },
                    new Trigger(TriggerType.DEATH)
                    {
                        TriggerSource = TriggerSource.MINIONS,
                        EitherTurn = true,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (c.Hero == s && t?.Card.IsSameCardAs(Cards.FromId(Soul)) == true) CheckSouls(c);
                        })
                    })
            })
            {
                Configure = card =>
                {
                    BossRules.MarkStandingTrigger(card);
                    BossRules.HoldCardsWhile(card, c => c.Hero.Weapon?.Card.IsSameCardAs(Cards.FromId(Frostmourne)) == true);
                }
            });
            // The Scourge (2): Summon a 2/2 Ghoul.
            cards.Add(Scourge, new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } },
                new Power { PowerTask = new SummonTask("ICCA08_002t") })
            { Configure = card => card.PlayAvailabilityPredicate = (c, _) => !c.Hero.Card.IsSameCardAs(Cards.FromId(PrologueKing)) });
            // Harvest of Souls (Passive): You are Immune if you control a Trapped Soul.
            cards.Add(Harvest, Passive(new Power
            {
                Aura = new Aura(AuraType.HERO, Effects.Immune)
                {
                    Condition = new SelfCondition(p => p.Controller.BoardZone.AnyInteractable(m => m.Card.IsSameCardAs(Cards.FromId(Soul)) && !m.IsDead)),
                    Restless = true
                }
            }));
            // Remorseless Winter (0): Deal damage to the enemy hero, 1 more each time. Cast by itself at the start of his turn.
            cards.Add(Winter, Passive(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var power = (HeroPower)s;
                        if (c.Hero.HeroPower != power || c.HeroPowerDisabled) return;
                        int damage = Math.Max(1, power[GameTag.TAG_SCRIPT_DATA_NUM_1]);
                        power[GameTag.TAG_SCRIPT_DATA_NUM_1] = damage + 1;
                        c.Opponent.Hero.TakeDamage(power, damage);
                    })
                }
            }));

            // Frostmourne: Battlecry: Remove all your minions. Deathrattle: Resummon them. "Your" is the player's: they are taken,
            // a Trapped Soul rises on the Lich King's side for each, and only the death of all the Souls breaks the blade.
            // DOUBT: one Soul per minion taken (as room allows); with none taken it breaks at the end of that turn.
            cards.Add(Frostmourne, new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var taken = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToList();
                    foreach (Minion m in taken)
                    {
                        PayloadRules.StoreCard(s, TakenKey, m.Card);
                        c.Opponent.SetasideZone.Add(c.Opponent.BoardZone.Remove(m));
                    }
                    g.AuraUpdate();
                    SetPower(c, c.Hero, Harvest);
                    for (int i = 0; i < taken.Count && !c.BoardZone.IsFull; i++) Summon(g, c, Cards.FromId(Soul), c.Hero);
                    g.AuraUpdate();
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (IPlayable entry in PayloadRules.Entries(s, TakenKey)) Summon(g, c.Opponent, entry.Card, s);
                })
            }));
            // Trapped Soul has no text. Val'kyr Shadowguard: At the start of your turn, destroy a random enemy minion and this one.
            // DOUBT: with no enemy minion it stays.
            cards.Add("ICCA08_017", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToList();
                        if (targets.Count == 0 || !(s is Minion valkyr) || valkyr.Zone?.Type != Zone.PLAY) return;
                        g.OnRandomHappened(true);
                        Destroy(targets[g.Random.Next(targets.Count)], s);
                        Destroy(valkyr, s);
                    })
                }
            }));
            ChallengeCards(cards);
        }

        // The Souls are gone: Frostmourne breaks, the taken minions return and Remorseless Winter begins.
        private static void CheckSouls(Controller c)
        {
            if (!c.Hero.HeroPower.Card.IsSameCardAs(Cards.FromId(Harvest)) || c.BoardZone.AnyInteractable(m => m.Card.IsSameCardAs(Cards.FromId(Soul)) && !m.IsDead && !m.ToBeDestroyed))
                return;
            SetPower(c, c.Hero, Winter);
            Weapon blade = c.Hero.Weapon;
            if (blade?.Card.IsSameCardAs(Cards.FromId(Frostmourne)) != true) return;
            blade[GameTag.TAG_SCRIPT_DATA_NUM_2] = 1;
            c.Hero.RemoveWeapon();
        }

        // Frostmourne can't be destroyed by anything but the death of the Trapped Souls.
        internal static bool Unbreakable(Weapon weapon) =>
            weapon.Card.IsSameCardAs(Cards.FromId(Frostmourne)) && weapon[GameTag.TAG_SCRIPT_DATA_NUM_2] == 0;

        private static void Destroy(Minion m, IEntity source)
        {
            DeathContextRules.RecordDestroy(m, source);
            m.Destroy();
        }

        private static string ChallengeFor(CardClass heroClass) => heroClass switch
        {
            CardClass.PALADIN => "ICCA08_022",
            CardClass.SHAMAN => "ICCA08_023",
            CardClass.DRUID => "ICCA08_025",
            CardClass.PRIEST => "ICCA08_029",
            CardClass.WARLOCK => "ICCA08_026",
            CardClass.HUNTER => "ICCA08_024",
            CardClass.WARRIOR => "ICCA08_027",
            CardClass.MAGE => "ICCA08_021",
            CardClass.ROGUE => "ICCA08_028",
            _ => null
        };

        // The wiki: the card for the player's class takes the place of one of his opening cards, and he always plays it on turn 1.
        // Both happen here at the start of his first turn. Demon Hunter and Death Knight have none.
        private static void PlayChallenge(Game g, Controller c, Hero king)
        {
            string id = ChallengeFor(c.Opponent.BaseClass);
            if (id == null) return;
            var opening = c.HandZone.Where(p => p.Card.Id != "GAME_005").ToList();
            if (opening.Count > 0 && !c.DeckZone.IsFull)
            {
                g.OnRandomHappened(true);
                var back = opening[g.Random.Next(opening.Count)];
                Generic.ShuffleIntoDeck(c, king, c.HandZone.Remove(back));
            }
            CastCopy(g, c, king, Cards.FromId(id));
        }

        private static void ChallengeCards(IDictionary<string, CardDef> cards)
        {
            // The True Lich (Mage): Set the enemy hero's remaining Health to 1. (Armor stays.)
            cards.Add("ICCA08_021", Spell((g, c, s) =>
            {
                Hero hero = c.Opponent.Hero;
                if (hero.Health > 1) hero.Damage = hero.BaseHealth - 1;
            }));
            // Fallen Champions (Paladin): Whenever an enemy dies this game, take control of it. (A fresh copy rises for him.)
            // DOUBT: the dead minion itself stays in its owner's graveyard, and Deathrattles still run.
            cards.Add("ICCA08_022", new CardDef(new Power { PowerTask = new AddEnchantmentTask("ICCA08_022e", EntityType.CONTROLLER) }));
            cards.Add("ICCA08_022e", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.OP_MINIONS,
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) => { if (t is Minion dead) Summon(g, c, dead.Card, s); })
                }
            }));
            // Necrotic Plague (Shaman): Set minions in your opponent's hand and deck to 1/1.
            cards.Add("ICCA08_023", Spell((g, c, s) =>
            {
                foreach (var m in c.Opponent.HandZone.Concat(c.Opponent.DeckZone).Where(p => p is Minion).ToList())
                    Give(g, s, m, "ICCA08_023e");
            }));
            cards.Add("ICCA08_023e", new CardDef(new Power { Enchant = new Enchant(Effects.SetAttackHealth(1)) }));
            // The Hunted (Hunter): Deal 2 damage to your opponent for each minion in their deck. (One hit.)
            cards.Add("ICCA08_024", Spell((g, c, s) =>
            {
                int minions = c.Opponent.DeckZone.Count(p => p is Minion);
                if (minions > 0) new DamageTask(2 * minions, EntityType.OP_HERO, true).Process(g, c, s, null);
            }));
            // Purge the Weak (Druid): Destroy all enemy minions that cost (3) or less, wherever they are.
            cards.Add("ICCA08_025", Spell((g, c, s) =>
            {
                foreach (Minion m in c.Opponent.BoardZone.Interactable.Where(m => m.Card.Cost <= 3).ToList()) Destroy(m, s);
                foreach (var p in c.Opponent.HandZone.Where(p => p is Minion && p.Card.Cost <= 3).ToList())
                    c.Opponent.GraveyardZone.Add(c.Opponent.HandZone.Remove(p));
                foreach (var p in c.Opponent.DeckZone.Where(p => p is Minion && p.Card.Cost <= 3).ToList())
                    c.Opponent.GraveyardZone.Add(c.Opponent.DeckZone.Remove(p));
            }));
            // Soul Reaper (Warlock): Deal 2 damage for each duplicate in the opponent's deck. DOUBT: every copy past the first.
            cards.Add("ICCA08_026", Spell((g, c, s) =>
            {
                int duplicates = c.Opponent.DeckZone.GroupBy(p => p.Card.Identity).Sum(group => group.Count() - 1);
                if (duplicates > 0) new DamageTask(2 * duplicates, EntityType.OP_HERO, true).Process(g, c, s, null);
            }));
            // The True King (Warrior): Gain 100 Armor.
            cards.Add("ICCA08_027", new CardDef(new Power { PowerTask = new ArmorTask(100) }));
            // The Price of Power (Rogue): Destroy every spell in your opponent's hand and deck.
            cards.Add("ICCA08_028", Spell((g, c, s) =>
            {
                foreach (var p in c.Opponent.HandZone.Where(p => p is Spell).ToList())
                    c.Opponent.GraveyardZone.Add(c.Opponent.HandZone.Remove(p));
                foreach (var p in c.Opponent.DeckZone.Where(p => p is Spell).ToList())
                    c.Opponent.GraveyardZone.Add(c.Opponent.DeckZone.Remove(p));
            }));
            // Shut up, Priest: Your opponent can't emote. Emotes belong to the client; the engine has nothing to do.
            cards.Add("ICCA08_029", new CardDef(new Power()));
        }

        private static CardDef Spell(Action<Game, Controller, IPlayable> effect) => new CardDef(new Power
        {
            PowerTask = new CustomTask((g, c, s, t, stack) => effect(g, c, (IPlayable)s))
        });

        private static CardDef Standing(Power power) => new CardDef(power) { Configure = BossRules.MarkStandingTrigger };

        private static CardDef Passive(Power power) => new CardDef(power)
        {
            Configure = card =>
            {
                PassiveHeroPowerRules.Mark(card);
                // An aura is installed too when the Hero Power arrives in the middle of a match.
                if (power.Aura != null) BasicHeroPowerRules.DeclareInstalledAura(card);
            }
        };
    }
}
