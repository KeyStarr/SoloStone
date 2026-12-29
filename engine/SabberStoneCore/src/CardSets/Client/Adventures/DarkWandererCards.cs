using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    public static class DarkWandererCards
    {
        private const string Bovine = "TB_SPT_DPromoMinion";
        private const string Guardian = "TB_SPT_DPromoMinion2";
        private static readonly string[] Imps = { "CS2_059", "EX1_319", "EX1_598", "EX1_317t", "BRM_006t" };
        private static readonly string[] Crates =
        {
            "TB_SPT_DPromoCrate1", "TB_SPT_DPromoCrate2", "TB_SPT_DPromoCrate3"
        };

        // The 2017 phase-two recipe in data/boss-brawls/dark-wanderer-v1.json.
        public static readonly IReadOnlyList<string> CowKingDeck = Array.AsReadOnly(
            Enumerable.Repeat(Bovine, 14)
                .Concat(Enumerable.Repeat("TB_SPT_DPromoMinionChamp", 6))
                .Concat(Enumerable.Repeat("TB_SPT_DPromoSpellBovine1", 4))
                .Concat(Enumerable.Repeat("TB_SPT_DPromoSpellPortal2", 4))
                .Concat(Enumerable.Repeat("TB_SPT_DPromoSpell2", 3))
                .Concat(Enumerable.Repeat("TB_SPT_DPromoSpell1", 2))
                .Concat(Enumerable.Repeat("TB_SPT_DPromoCrate1", 2))
                .Concat(Enumerable.Repeat("TB_SPT_DPromoCrate2", 2))
                .Concat(Enumerable.Repeat("TB_SPT_DPromoCrate3", 2))
                .Concat(Enumerable.Repeat("CS2_106", 2))
                .Concat(new[] { "AT_093", "EX1_391", "CS2_077", "EX1_317" }).ToArray());

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            register(42157, "TB_SPT_DPromo_Hero", BlackrockCrashCards.Plain);
            register(42165, "TB_SPT_DPromo_Hero2", card =>
            {
                // Both heroes point to Diabolical Powers in the facts.
                card.Tags[GameTag.HERO_POWER] = 42166;
                BlackrockCrashCards.Plain(card);
            });
            register(42156, "TB_SPT_DPromoHP", card =>
            {
                RequireSpace(card);
                PowerTask(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (!c.BoardZone.IsFull)
                        new SummonTask(Imps[Pick(g, Imps.Length)]).Process(g, c, s, null);
                }));
            });
            register(42166, "TB_SPT_DPromoHP2", card =>
            {
                BossRules.MarkStandingTrigger(card);
                PassiveHeroPowerRules.Mark(card);
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.DEATH)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.ALL_MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (c.Hero.Card.Id != "TB_SPT_DPromo_Hero2" || Crates.Contains(t.Card.Id)) return;
                            if (IsBovine(t)) Generic.Draw(c);
                            var side = t.Controller;
                            if (!side.BoardZone.IsFull && Pick(g, 4) == 0)
                                new SummonTask(Crates[Pick(g, Crates.Length)]).Process(g, side, s, null);
                        })
                    }
                };
                BlackrockCrashCards.Plain(card);
            });

            register(42159, "TB_SPT_DPromoSecret1", card =>
                Vision(card, Played(m => m.HasCharge, new DamageTask(3, EntityType.ALLMINIONS))));
            register(42162, "TB_SPT_DPromoSecret2", card =>
                Vision(card, Played(m => m.HasTaunt, new AddEnchantmentTask("TB_SPT_DPromoEnch3", EntityType.ALLMINIONS))));
            register(42163, "TB_SPT_DPromoSecret3", card =>
                Vision(card, Played(m => m.Card.Rarity == Rarity.LEGENDARY,
                    new ApplyEffectTask(EntityType.ALLMINIONS, Effects.Windfury))));
            register(42164, "TB_SPT_DPromoSecret4", card =>
                Vision(card, new FateTrigger
                {
                    SingleTask = ResolveVision(new AddEnchantmentTask("EX1_295o", EntityType.OP_HERO))
                }));
            register(42171, "TB_SPT_DPromoSecret5", card =>
                Vision(card, Played(m => m.HasBattleCry, new CustomTask((g, c, s, t, stack) =>
                {
                    new SummonTask("CS2_mirror").Process(g, c, s, null);
                    new SummonOpTask("CS2_mirror").Process(g, c, s, null);
                }))));
            register(42173, "TB_SPT_DPromoSecret6", card =>
                Vision(card, Played(m => m.SpellPower > 0, new SummonTask(Guardian, 2))));
            register(42174, "TB_SPT_DPromoSecret7", card =>
                Vision(card, Played(m => m.HasDeathrattle, new DestroyTask(EntityType.TARGET))));
            register(42176, "TB_SPT_DPromoSecre8", card =>
                Vision(card, Played(m => m.HasStealth, new AddEnchantmentTask("TB_SPT_DPromoSecre8e", EntityType.ALLMINIONS))));
            register(42178, "TB_SPT_DPromoSecret9", card =>
                Vision(card, new Trigger(TriggerType.ZONE)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    FastExecution = true,
                    Condition = new SelfCondition(p => p.Zone == p.Controller.HandZone && p.Controller.HandZone.Count >= 9),
                    SingleTask = ResolveVision(ComplexTask.Create(
                        new AddEnchantmentTask("TB_SPT_DPromoSecret9e", EntityType.HAND),
                        new AddEnchantmentTask("TB_SPT_DPromoSecret9e", EntityType.OP_HAND)))
                }));
            register(42181, "TB_SPT_DPromoSecret10", card =>
                Vision(card, new MultiTrigger(Hate(TriggerType.TAKE_DAMAGE), Hate(TriggerType.TURN_START))));

            register(42182, "TB_SPT_DPromoEnch3", card =>
                Enchantment(card, new Enchant(Effects.SetAttack(1))));
            register(42175, "TB_SPT_DPromoSecre8e", card =>
                Enchantment(card, new Enchant(Effects.StealthEff, Effects.Attack_N(1))));
            register(42366, "TB_SPT_DPromoSecret9e", card =>
                Enchantment(card, new Enchant(Effects.SetCost(1))));
            register(42257, "TB_SPT_DPromoSpellBovine1e", card =>
                Enchantment(card, new Enchant(Effects.TauntEff)));

            register(42333, "TB_SPT_DpromoPortal", card =>
            {
                card.SetPrintedCantAttack();
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.SELF, Effects.Immune),
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        Condition = new SelfCondition(p => p is Minion m && !m.IsDead && m.BoardEntryTurn < m.Game.Turn),
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            Cast(c, s, "TB_SPT_DpromoEX1_312");
                            g.DeathProcessingAndAuraUpdate();
                            if (g.State != State.COMPLETE) Cast(c, s, "TB_SPT_DPromo_EnterPortal");
                        })
                    }
                };
                BlackrockCrashCards.Plain(card);
            });
            register(42479, "TB_SPT_DpromoEX1_312", card =>
                PowerTask(card, new DestroyTask(EntityType.ALLMINIONS)));
            register(42234, "TB_SPT_DPromo_EnterPortal", EnterPortal);
            register(42231, "TB_SPT_DPromoSpellPortal", EnterPortal);

            register(42158, "TB_SPT_DPromoMinion", ShuffleBovine);
            register(42512, "TB_SPT_DPromoMinionInit", ShuffleBovine);
            register(42225, "TB_SPT_DPromoMinionChamp", card =>
                Deathrattle(card, EquipWeapon()));
            register(42169, "TB_SPT_DPromoMinion2", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            // Center the two rows in half-slot units, as in CannonRules.
                            int center = 2 * ((Minion)s).ZonePosition - c.BoardZone.SlotCount;
                            var enemy = c.Opponent;
                            var targets = enemy.BoardZone.Interactable.Where(m => !m.IsDead &&
                                Math.Abs(2 * m.ZonePosition - enemy.BoardZone.SlotCount - center) <= 1).ToArray();
                            var damage = new DamageTask(2, EntityType.TARGET);
                            if (targets.Length == 0) damage.Process(g, c, s, enemy.Hero);
                            foreach (var target in targets) damage.Process(g, c, s, target);
                        })
                    }
                };
                BlackrockCrashCards.Plain(card);
            });
            register(42168, "TB_SPT_DPromoSpell1", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                PowerTask(card, new DamageTask(3, EntityType.TARGET, spellDmg: true));
            });
            register(42170, "TB_SPT_DPromoSpell2", card =>
            {
                RequireSpace(card);
                PowerTask(card, new SummonTask(Guardian, 2));
            });
            register(42233, "TB_SPT_DPromoSpellBovine1", card =>
                Herd(card, 3, true));
            register(42232, "TB_SPT_DPromoSpellPortal2", card =>
                Herd(card, 2, false));
            register(42372, "TB_SPT_DPromoCrate1", card =>
                Deathrattle(card, EquipWeapon()));
            register(42373, "TB_SPT_DPromoCrate2", card =>
                Deathrattle(card, new CustomTask((g, c, s, t, stack) =>
                new ArmorTask(5).Process(g, g.CurrentPlayer, s, null))));
            register(42377, "TB_SPT_DPromoCrate3", card =>
                Deathrattle(card, new CustomTask((g, c, s, t, stack) =>
                new AddCardTo("GAME_005", EntityType.HAND, Math.Min(2, g.CurrentPlayer.HandZone.FreeSpace))
                    .Process(g, g.CurrentPlayer, s, null))));
        }

        internal static int Pick(Game game, int count)
        {
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }

        private static void RequireSpace(Card card) =>
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });

        private static void PowerTask(Card card, ISimpleTask effect)
        {
            card.Power = new Power { PowerTask = effect };
            BlackrockCrashCards.Plain(card);
        }

        private static void Deathrattle(Card card, ISimpleTask effect)
        {
            card.Power = new Power { DeathrattleTask = effect };
            BlackrockCrashCards.Plain(card);
        }

        private static void Enchantment(Card card, Enchant enchant)
        {
            card.Power = new Power { Enchant = enchant };
            BlackrockCrashCards.Plain(card);
        }

        private static void Vision(Card card, Trigger trigger)
        {
            card.Tags[GameTag.SECRET] = 1;
            card.Tags[GameTag.CLASS] = (int)CardClass.WARRIOR;
            card.Power = new Power { Trigger = trigger };
            BlackrockCrashCards.Plain(card);
        }

        private static Trigger Played(Func<Minion, bool> matches, ISimpleTask effect) =>
            new Trigger(TriggerType.AFTER_PLAY_MINION)
            {
                TriggerSource = TriggerSource.OP_MINIONS,
                Condition = new SelfCondition(p => p is Minion m && matches(m)),
                SingleTask = ResolveVision(effect)
            };

        private static Trigger Hate(TriggerType type) => new Trigger(type)
        {
            EitherTurn = true,
            OwnerCondition = new SelfCondition(p => p.Controller.Hero.Health <= 15 && p.Controller.Opponent.Hero.Health <= 15),
            SingleTask = ResolveVision(new CustomTask((g, c, s, t, stack) =>
                Cards.FromId("EX1_407").Power.PowerTask.Process(g, c, s, null, stack)))
        };

        private static ISimpleTask ResolveVision(ISimpleTask effect)
        {
            // A full board may stop a summon, but the Secret still resolves.
            var reveal = ComplexTask.Secret(new CustomTask((g, c, s, t, stack) =>
                effect.Process(g, c, s, t, stack)));
            return new CustomTask((g, c, s, t, stack) =>
            {
                bool armed = s.Zone == c.SecretZone;
                reveal.Process(g, c, s, t, stack);
                if (armed && s.Zone == c.GraveyardZone && s[GameTag.REVEALED] == 1)
                    DarkWandererRules.OnVisionTriggered(g, c);
            });
        }

        // Trigger's PREDAMAGE switch only wires HERO, SELF and ENCHANTMENT_TARGET.
        // Bind the opponent's event directly and let Game restore subscriptions on cloning.
        private sealed class FateTrigger : Trigger
        {
            internal FateTrigger() : base(TriggerType.PREDAMAGE)
            {
                TriggerSource = TriggerSource.OP_HERO;
                EitherTurn = true;
                FastExecution = true;
                Condition = SelfCondition.IsHeroLethalPreDamaged;
            }

            private FateTrigger(FateTrigger prototype, IEntity owner) : base(prototype, owner) { }
            protected override Trigger CreateInstance(IEntity owner) => new FateTrigger(this, owner);

            public override Trigger Activate(IPlayable source, TriggerActivation activation = TriggerActivation.PLAY,
                bool cloning = false, bool asAncillary = false)
            {
                var instance = (FateTrigger)base.Activate(source, activation, cloning, asAncillary);
                if (instance != null && !cloning)
                    source.Controller.Opponent.Hero.PreDamageTrigger += instance.PreventLethal;
                return instance;
            }

            private void PreventLethal(IEntity source)
            {
                if (source is Hero hero && !hero.IsImmune && _owner.Zone == _owner.Controller.SecretZone &&
                    !SecretRules.Suppressed(Game) && !SecretRules.Firing(_owner) && Condition.Eval(hero))
                    Game.TaskQueue.Execute(ComplexTask.SecretResolution(SingleTask), _owner.Controller, _owner, hero,
                        historyTrigger: true, triggerKeyword: (int)GameTag.SECRET);
            }

            public override void Remove()
            {
                _owner.Controller.Opponent.Hero.PreDamageTrigger -= PreventLethal;
                _owner.ActivatedTrigger = null;
            }
        }

        private static bool IsBovine(IPlayable p) =>
            p.Card.Id is Bovine or "TB_SPT_DPromoMinionInit" or "TB_SPT_DPromoMinionChamp";

        private static void ShuffleBovine(Card card) => Deathrattle(card, new AddCardTo(Bovine, EntityType.DECK));

        private static void Herd(Card card, int count, bool taunt)
        {
            RequireSpace(card);
            PowerTask(card, new CustomTask((g, c, s, t, stack) =>
            {
                new SummonTask(Bovine, count).Process(g, c, s, null);
                foreach (var m in c.BoardZone.Interactable.Where(m => IsBovine(m)))
                {
                    if (taunt) new AddEnchantmentTask("TB_SPT_DPromoSpellBovine1e", EntityType.TARGET).Process(g, c, s, m);
                    else m.HasCharge = true;
                }
            }));
        }

        private static ISimpleTask EquipWeapon() => new CustomTask((g, c, s, t, stack) =>
        {
            var manifest = g.OfflinePools;
            var weapons = manifest.Standard.Concat(WildCatalog.PoolMembers(manifest))
                .Where(m => m.Type == "WEAPON").Select(OfflinePoolManifest.Definition)
                .Where(w => w.Collectible && w.Implemented)
                .OrderBy(w => w.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToArray();
            if (weapons.Length != 0)
                new WeaponTask(weapons[Pick(g, weapons.Length)].Id).Process(g, g.CurrentPlayer, s, null);
        });

        private static void Cast(Controller c, IEntity source, string id)
        {
            var spell = (Spell)Entity.FromCard(c, Cards.FromId(id), new EntityData { [GameTag.CREATOR] = source.Id });
            Generic.CastAutomaticSpell(c, c.Game, spell, null, 0, caster: source);
        }

        private static void EnterPortal(Card card) => PowerTask(card,
            new CustomTask((g, c, s, t, stack) => DarkWandererRules.EnterCowLevel(g, c, s)));
    }

    public static class DarkWandererRules
    {
        public static readonly IReadOnlyList<string> Visions2017Pool = Array.AsReadOnly(new[]
        {
            "TB_SPT_DPromoSecret1", "TB_SPT_DPromoSecret2", "TB_SPT_DPromoSecret3", "TB_SPT_DPromoSecret4",
            "TB_SPT_DPromoSecret5", "TB_SPT_DPromoSecret6", "TB_SPT_DPromoSecret7", "TB_SPT_DPromoSecre8",
            "TB_SPT_DPromoSecret9", "TB_SPT_DPromoSecret10"
        });

        // Controller tags travel with game clones. The optional deck occupies 35210..35308.
        private const GameTag VisionCount = (GameTag)35200;
        private const GameTag PendingPortal = (GameTag)35201;
        private const GameTag Entered = (GameTag)35202;
        private const GameTag DeckSize = (GameTag)35203;
        private const int DeckStart = 35210;
        private const string Portal = "TB_SPT_DpromoPortal";

        public static bool IsInternalTag(GameTag tag) => (int)tag >= 35200 && (int)tag <= 35308;

        public static bool EnteredSecretCowLevel(Game game) => game.Player2[Entered] != 0;

        public static void Setup2017Encounter(Game game, IReadOnlyList<string> cowKingDeck = null,
            IReadOnlyList<string> forcedSecrets = null)
        {
            var boss = game.Player2;
            if (boss[DeckSize] != 0 || boss.SecretZone.FreeSpace < 3)
                throw new InvalidOperationException("The encounter needs three available Secret slots and a fresh setup.");
            if (forcedSecrets != null && (forcedSecrets.Count != 3 || forcedSecrets.Distinct().Count() != 3 ||
                forcedSecrets.Any(id => !Visions2017Pool.Contains(id) || boss.SecretZone.Any(s => s.Card.Id == id))))
                throw new ArgumentException("Choose three distinct, inactive Visions.", nameof(forcedSecrets));

            var deck = cowKingDeck ?? DarkWandererCards.CowKingDeck;
            if (deck.Count == 0 || deck.Count > DeckZone.DeckMaximumCapcity)
                throw new ArgumentException("The Cow King deck must fit the deck zone.", nameof(cowKingDeck));
            var definitions = deck.Select(Cards.FromId).ToArray();
            var available = Visions2017Pool.Where(id => !boss.SecretZone.Any(s => s.Card.Id == id)).ToList();
            var chosen = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                string id = forcedSecrets?[i] ?? available[DarkWandererCards.Pick(game, available.Count)];
                available.Remove(id);
                chosen.Add(id);
            }

            boss[DeckSize] = definitions.Length;
            for (int i = 0; i < definitions.Length; i++)
                boss[(GameTag)(DeckStart + i)] = definitions[i].AssetId;

            // Death listeners execute after the dying minion has left its slot.
            var retry = new CustomTask((g, c, s, t, stack) => TrySummonPortal(g));
            new MultiTrigger(
                new Trigger(TriggerType.DEATH) { TriggerSource = TriggerSource.ALL_MINIONS, SingleTask = retry },
                new Trigger(TriggerType.TURN_START) { EitherTurn = true, SingleTask = retry }).Activate(boss.Hero);

            foreach (string id in chosen)
            {
                var secret = (Spell)Entity.FromCard(boss, Cards.FromId(id), new EntityData
                {
                    [GameTag.ZONE] = (int)Zone.SECRET,
                    [GameTag.SECRET] = 1,
                    [GameTag.CLASS] = (int)CardClass.WARRIOR
                }, zone: boss.SecretZone);
                secret.Power.Trigger?.Activate(secret);
            }
        }

        internal static void OnVisionTriggered(Game game, Controller controller)
        {
            var boss = game.Player2;
            if (boss[DeckSize] == 0 || boss[VisionCount] >= 3 || EnteredSecretCowLevel(game)) return;
            if (++boss[VisionCount] != 3) return;
            boss[PendingPortal] = controller.PlayerId;
            TrySummonPortal(game);
        }

        private static void TrySummonPortal(Game game)
        {
            var boss = game.Player2;
            if (boss[PendingPortal] == 0 || EnteredSecretCowLevel(game)) return;
            var owner = boss[PendingPortal] == game.Player1.PlayerId ? game.Player1 : boss;
            if (game.Player1.BoardZone.AnyInteractable(m => m.Card.Id == Portal) ||
                boss.BoardZone.AnyInteractable(m => m.Card.Id == Portal))
            {
                boss[PendingPortal] = 0;
                return;
            }
            if (owner.BoardZone.IsFull) return;
            boss[PendingPortal] = 0;
            new SummonTask(Portal).Process(game, owner, owner.Hero, null);
        }

        internal static void EnterCowLevel(Game game, Controller owner, IEntity source)
        {
            if (EnteredSecretCowLevel(game)) return;
            var boss = game.Player2;
            boss[Entered] = 1;
            boss[PendingPortal] = 0;
            var hero = HeroSwapRules.ReplacePhaseHero(owner, Cards.FromId("TB_SPT_DPromo_Hero2"),
                Cards.FromId("TB_SPT_DPromoHP2"), 30);
            hero.Damage = 0;
            var power = hero.HeroPower;
            if (power.ActivatedTrigger == null) power.Power.Trigger.Activate(power);

            var deck = owner.DeckZone;
            while (!deck.IsEmpty)
                owner.SetasideZone.MoveTo(deck.Remove(deck.Count - 1));
            if (boss[DeckSize] == 0)
            {
                foreach (string id in DarkWandererCards.CowKingDeck)
                    AddDeckCardSilent(owner, Cards.FromId(id), source);
            }
            else
            {
                for (int i = 0; i < boss[DeckSize]; i++)
                    AddDeckCardSilent(owner, Cards.FromAssetId(boss[(GameTag)(DeckStart + i)]), source);
            }
            deck.Shuffle();
            new SummonTask("TB_SPT_DPromoMinionInit").Process(game, owner, source, null);
            game[GameTag.MISSION_EVENT] = owner == game.Player2 ? 10 : 11;
        }

        // Bulk phase-two deck replacement (45 cards) adds directly to Zone.DECK without emitting 45 individual
        // GeneratedShuffle reveal animations that would overflow the client's deck-shuffle actor pool.
        private static void AddDeckCardSilent(Controller owner, Card card, IEntity source)
        {
            if (card == null || owner.DeckZone.IsFull) return;
            var entity = Entity.FromCard(owner, card, new EntityData
            {
                [GameTag.ZONE] = (int)Zone.DECK,
                [GameTag.DISPLAYED_CREATOR] = source.Id
            });
            owner.DeckZone.Add(entity);
        }
    }
}
