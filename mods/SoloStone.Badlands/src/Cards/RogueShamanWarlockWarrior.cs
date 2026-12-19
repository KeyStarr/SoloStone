using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.Badlands
{
    internal static partial class CardScripts
    {
        internal static readonly GameTag CactusLink = (GameTag)39446, FlintMark = (GameTag)39447;

        private static void Location(string id, LocationTargetKind kind, Func<Controller, IPlayable, bool> condition, Fx fx, bool freeSlot = false)
        {
            var card = X.Card(id);
            if (card.Power == null) card.Power = new Power();
            card.Power.LocationActivation = new LocationActivation { Task = T(fx), Target = kind, TargetCondition = condition, RequiresFreeSlot = freeSlot };
            card.Implemented = true;
        }

        internal static bool IsCoin(Card card) { return card.Name == "The Coin" && card.Type == CardType.SPELL; }

        private static void Rogue()
        {
            X.Script("DEEP_014", new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.HERO,
                SingleTask = T((g, c, s, t) => Engine.Draw(c)) } });
            Play("DEEP_022", (g, c, s, t) =>
            {
                foreach (var race in new[] { Race.PIRATE, Race.ELEMENTAL })
                {
                    var r = race;
                    var card = Engine.Pick(g, Engine.Pool(g, x => IsA(x, r) && Engine.OtherClass(x, c)));
                    var given = Engine.Hand(c, card, s, true);
                    Diag.Log("Fool's Gold #" + s.Id + ": " + (card == null ? "no " + r : card.Id + " golden=" + (given == null ? "hand full" : given[GameTag.PREMIUM].ToString())));
                }
            });
            Play("WW_006", (g, c, s, t) =>
            {
                Minion first = null; bool same = true;
                for (int i = 0; i < 2; i++)
                {
                    var target = RandomEnemyMinion(c);
                    if (target == null) { same = false; break; }
                    if (i == 0) first = target; else same = target == first;
                    Engine.Damage(s, target, 2, true);
                }
                if (first != null && same) Engine.Hand(c, "GAME_005", s);
            });
            // Quickdraw OR Combo: the engine runs ComboTask INSTEAD of PowerTask when Combo is active (0.1.0 left ComboTask empty,
            // so Combo gave nothing). One Coin either way, never two.
            X.Script("WW_363", new Power
            {
                PowerTask = T((g, c, s, t) => { if (Quickdraw.Played(s)) Engine.Hand(c, "GAME_005", s); }),
                ComboTask = T((g, c, s, t) => Engine.Hand(c, "GAME_005", s))
            });
            X.Keyword("WW_364"); // reveal in Hooks.AfterPlay
            // After this attacks: queued through the engine's AfterAttackRules and run with ResolutionScheduler.RunEffect once the
            // attack has resolved, so the human gets a real Discover (a trigger-time DecisionSpellTask resolves automatically).
            var velarok = X.Card("WW_364t");
            X.RegisterAfterAttack(velarok.AssetId);
            X.Script("WW_364t", new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.SELF,
                SingleTask = AfterAttackRules.Register(velarok.AssetId,
                    Offer((g, c, s) =>
                    {
                        if (c.HandZone.IsFull) { Diag.Log("Velarok #" + s.Id + ": hand full, no Discover"); return new Card[0]; }
                        var offers = AnyClassOffers(g, x => Engine.OtherClass(x, c));
                        Diag.Log("Velarok #" + s.Id + " Discover for P" + c.PlayerId + ": " + string.Join(",", offers.Select(o => o.Id).ToArray()));
                        return offers;
                    }),
                    Picked((g, c, s, p) =>
                    {
                        var h = Take(c, p);
                        if (h != null) { Engine.Enchant(s, h, "WW_364te"); Engine.Cost(h, -3); }
                    })) } });
            X.Keyword("WW_364te");
            Play("WW_410", (g, c, s, t) => { Engine.Damage(s, Ch(t), 7, true); Engine.Draw(c, 7); }, Target, MinionTarget);
            Discover("WW_411", (g, c, s) => AnyClassOffers(g, x => x[Quickdraw.Keyword] != 0 && Engine.OtherClass(x, c)), (g, c, s, p) => Take(c, p), false);
            Death("WW_412", (g, c, s, t) => Excavate.Dig(c, s));
            Play("WW_413", (g, c, s, t) => { var m = M(t); if (m != null && Excavate.Twice(c)) m.Destroy(); }, IfAvailable, MinionTarget, Enemy);
            X.Keyword("WW_415"); // Hooks.AfterPlay (Coin)
            Play("WW_416", (g, c, s, t) =>
            {
                foreach (var rarity in new[] { Rarity.EPIC, Rarity.RARE, Rarity.COMMON })
                {
                    var r = rarity;
                    Engine.GiveRandom(c, x => x.Rarity == r && Engine.OtherClass(x, c), 1, s);
                }
            });
            PlayAndDeath("WW_417", (g, c, s, t) =>
            {
                Excavate.Dig(c, s);
                if (Quickdraw.Played(s)) Excavate.Dig(c, s);
            }, (g, c, s, t) => Excavate.Dig(c, s));
        }

        private static void Shaman()
        {
            Watch("DEEP_008", On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => { Engine.Armor(s, c, 2); Engine.Draw(c); }));
            Play("DEEP_009", (g, c, s, t) => { Engine.Damage(s, Ch(t), 8, true); Excavate.Dig(c, s); }, Target, MinionTarget);
            Play("WW_010", (g, c, s, t) =>
            {
                if (!Highlander.StartedWithoutDuplicates(c)) return;
                Engine.Run(new WeaponTask("WW_010t"), g, c, s);
            });
            X.Script("WW_010t", new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) { TriggerSource = TriggerSource.HERO,
                SingleTask = T((g, c, s, t) =>
                {
                    int n = s[Tags.StaffFrogs] + 1;
                    s[Tags.StaffFrogs] = n;
                    s[GameTag.TAG_SCRIPT_DATA_NUM_1] = n + 1; s[GameTag.TAG_SCRIPT_DATA_NUM_2] = n + 1;
                    var frog = Engine.Summon(c, "WW_010hexfrog", s);
                    if (frog != null) Engine.SetStats(frog, n, n);
                }) } });
            X.Keyword("WW_010hexfrog");
            Play("WW_024", (g, c, s, t) => { if (History.PlayedElementalLastTurn(c)) Engine.Summon(c, "WW_024t", s, 2); });
            X.Keyword("WW_024t");
            Play("WW_026", (g, c, s, t) =>
            {
                int amount = SkarrBase + History.ElementalStreak(c, s.Id);
                Diag.Log("Skarr #" + s.Id + " P" + c.PlayerId + " turn " + g.Turn + ": streak " + (amount - SkarrBase) + ", " + amount + " damage to all enemies");
                foreach (var e in Engine.Characters(c.Opponent)) Engine.Damage(s, e, amount);
            });
            Play("WW_027", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                Engine.Enchant(s, m, "WW_027e");
                var races = m.Card.Races.Where(r => r != Race.INVALID && r != Race.BLANK).ToArray();
                if (races.Length == 0) return;
                Engine.DrawWhere(c, p => p is Minion && races.Any(r => p.Card.IsRace(r) || p.Card.IsRace(Race.ALL)));
            }, Target, MinionTarget);
            P("WW_027e").Enchant = new Enchant(Engine.Fx("Attack_N", 2), Engine.Fx("Health_N", 3));
            X.Script("WW_080", new Power { PowerTask = Chain("WW_080", false,
                Step((g, c, s, t) => Engine.Heal(s, Ch(t), 5)),
                Offer((g, c, s) => PoolOffers(g, c, Spell)), Picked((g, c, s, p) => Take(c, p))) }, Target);
            Play("WW_090", (g, c, s, t) =>
            {
                foreach (var m in Engine.Board(c).Concat(Engine.Board(c.Opponent)).ToArray()) Engine.Damage(s, m, 6, true);
                Engine.Settle(g);
                Engine.Summon(c, "WW_090t", s);
            });
            X.Keyword("WW_090t");
            Play("WW_325", (g, c, s, t) => Engine.Damage(s, Ch(t), 4, true), Target, MinionTarget);
            Adaptive("WW_325", p => Quickdraw.Active(p) ? Math.Max(0, p.Card.Cost - 1) : 0);
            Engine.SetOverload(X.Card("WW_326"), 2);
            Play("WW_326", (g, c, s, t) =>
            {
                if (!History.PlayedElementalLastTurn(c)) return;
                c.OverloadOwed = Math.Max(0, c.OverloadOwed - 2);
            });
            Play("WW_327", (g, c, s, t) =>
            {
                var spell = Engine.DrawWhere(c, p => Spell(p.Card));
                if (spell == null || spell.Zone != c.HandZone) return;
                spell[CactusLink] = s.Id; spell[Tags.CastTurn] = g.Turn + 1;
                Engine.Enchant(s, spell, "WW_327e");
            });
            P("WW_327e2").Enchant = new Enchant(Engine.Fx("Attack_N", 1), Engine.Fx("Health_N", 2), new Effect(GameTag.TAUNT, EffectOperator.SET, 1));
            X.Keyword("WW_327e");
            Engine.SetOverload(X.Card("WW_382"), 2);
            X.Card("WW_382").Tags[GameTag.WINDFURY] = 1;
            X.Keyword("WW_382");
        }

        /// <summary>Skarr's printed base: client DB TAG_SCRIPT_DATA_NUM_1 = 1 ("Deal 1 damage" in the client with no streak).</summary>
        internal const int SkarrBase = 1;

        internal static bool PopgarActive(Controller c)
        {
            return c.BoardZone.Any(m => m.Card.Id == "WW_091" && !m.IsSilenced && Engine.Live(m));
        }

        private static void Barrel(IPlayable s)
        {
            var c = s.Controller;
            // Pop'gar: "Your Fel spells ... have Lifesteal" also when the Barrel is discarded or destroyed (retail fix, Nov 2023).
            if (PopgarActive(c) && s[GameTag.LIFESTEAL] == 0) s[GameTag.LIFESTEAL] = 1;
            var enemies = Engine.Characters(c.Opponent);
            if (enemies.Length == 0) return;
            int low = enemies.Min(e => e.Health);
            Engine.Damage(s, Engine.Pick(c.Game, enemies.Where(e => e.Health == low)), 4, true);
        }

        /// <summary>A Barrel/Furnace Fuel destroyed from deck or hand by a Badlands effect: resolves inside its own TRIGGER block
        /// (effect index 0, the block the client uses for the card's trigger effect), like the discard path the engine emits.</summary>
        internal static void OnDestroyedCard(IPlayable card)
        {
            if (card.Card.Id != "WW_044t" && card.Card.Id != "WW_441") return;
            var g = card.Game;
            if (g.History) g.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, card.Id, "", -1, 0, 0));
            if (card.Card.Id == "WW_044t") Barrel(card); else Engine.Draw(card.Controller, 2);
            if (g.History) g.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockEnd());
        }

        private static void Warlock()
        {
            Fx geode = (g, c, s, t) => { Engine.Draw(c); Engine.Damage(s, c.Hero, 2); };
            PlayAndDeath("DEEP_030", geode, geode);
            Play("DEEP_031", (g, c, s, t) =>
            {
                Engine.Damage(s, Ch(t), 6, true);
                Engine.Summon(c, Engine.Pick(g, Engine.Pool(g, x => Minion(x) && x.Cost == 6)), s);
                foreach (var p in Engine.BottomCards(c, 6)) Engine.Destroy(p);
            }, Target);
            Play("DEEP_032", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                var frozen = new[] { m }.Concat(Engine.Neighbors(m)).ToArray();
                foreach (var x in frozen) Engine.Freeze(x);
                Engine.Damage(s, c.Hero, frozen.Length);
            }, Target, MinionTarget);
            Fx bottom = (g, c, s, t) => Engine.Bottom(c, Cards.FromId("WW_044t"), s);
            PlayAndDeath("WW_041", bottom, bottom);
            Watch("WW_042", On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => { foreach (var p in Engine.BottomCards(c, 3)) Engine.Destroy(p); }));
            Watch("WW_043", new Trigger(TriggerType.TAKE_DAMAGE) { TriggerSource = TriggerSource.SELF, SingleTask = T((g, c, s, t) =>
            {
                Engine.Hand(c, "WW_044t", s);
                Engine.Bottom(c, Cards.FromId("WW_044t"), s);
            }) });
            Death("WW_044", (g, c, s, t) => Engine.Hand(c, "WW_044t", s));
            X.Script("WW_044t", new Power
            {
                PowerTask = T((g, c, s, t) => Barrel(s)),
                Trigger = new Trigger(TriggerType.DISCARD) { TriggerActivation = TriggerActivation.HAND, TriggerSource = TriggerSource.SELF,
                    SingleTask = T((g, c, s, t) => Barrel(s)) }
            });
            Play("WW_091", (g, c, s, t) => { Engine.Hand(c, "WW_044t", s); Engine.Hand(c, "WW_044t", s); });
            Discover("WW_092", (g, c, s) => Remember(s, Engine.BottomCards(c, 3).Select(p => p.Card).ToArray()), (g, c, s, p) =>
            {
                var bottomThree = Engine.BottomCards(c, 3);
                var drawn = bottomThree.FirstOrDefault(x => x.Card.Id == p.Card.Id);
                if (drawn != null) Generic.Draw(c, drawn);
                foreach (var other in bottomThree.Where(x => x != drawn).ToArray()) Engine.Destroy(other);
            }, false);
            Play("WW_378", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                Engine.Damage(s, m, 1, true);
                Engine.Settle(g);
                if (m.IsDead || m.ToBeDestroyed || m.Zone != m.Controller.BoardZone) Excavate.Dig(c, s);
            }, Target, MinionTarget);
            Play("WW_436", (g, c, s, t) =>
            {
                if (!Quickdraw.Played(s))
                {
                    var spells = c.HandZone.Where(p => Spell(p.Card) && p != s).ToArray();
                    if (spells.Length > 0)
                    {
                        int low = spells.Min(p => p.Cost);
                        Generic.DiscardBlock(c, Engine.Pick(g, spells.Where(p => p.Cost == low)));
                    }
                }
                Engine.Summon(c, "WW_437t", s, 2);
            });
            Play("WW_437", (g, c, s, t) => { if (Excavate.Twice(c)) Engine.Summon(c, "WW_437t", s, 6); });
            X.Keyword("WW_437t");
            X.Script("WW_441", new Power
            {
                PowerTask = T((g, c, s, t) => Engine.Draw(c, 2)),
                Trigger = new Trigger(TriggerType.DISCARD) { TriggerActivation = TriggerActivation.HAND, TriggerSource = TriggerSource.SELF,
                    SingleTask = T((g, c, s, t) => Engine.Draw(c, 2)) }
            });
            Death("WW_442", (g, c, s, t) => Excavate.Dig(c, s));
        }

        private static void Warrior()
        {
            Play("DEEP_010", (g, c, s, t) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    foreach (var m in Engine.Board(c).Concat(Engine.Board(c.Opponent)).ToArray()) Engine.Damage(s, m, 1, true);
                    Engine.Settle(g);
                }
            });
            Adaptive("DEEP_010", p => History.CastSpellLastTurn(p.Controller) ? 2 : 0);
            Play("DEEP_011", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                Engine.Damage(s, m, 2, true);
                Engine.Settle(g);
                if (Engine.Live(m)) Engine.Enchant(s, c.Hero, "DEEP_011e");
            }, Target, MinionTarget);
            P("DEEP_011e").Enchant = new Enchant(Engine.Fx("Attack_N", 3)) { IsOneTurnEffect = true };
            Location("DEEP_019", LocationTargetKind.Minion, (c, p) => p is Minion && ((Minion)p).Damage > 0, (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null || c.BoardZone.IsFull) return;
                var copy = Engine.CopyTo(c, s, m, Zone.PLAY) as Minion;
                if (copy != null && Engine.OnBoard(copy)) DormantRules.Make(copy, 1, "DEEP_019e", s);
            }, true);
            X.Keyword("DEEP_019e");
            Play("DEEP_020", (g, c, s, t) => { if (Highlander.StartedWithoutDuplicates(c)) c[Tags.DeepminerBrann] = 1; });
            X.Keyword("DEEP_020e");
            CopyNative("WW_329", "CORE_WW_329");
            Death("WW_367", (g, c, s, t) =>
            {
                foreach (var m in c.HandZone.Concat(c.DeckZone).OfType<Minion>().Where(m => m.Card[GameTag.TAUNT] != 0).ToArray())
                    Engine.Enchant(s, m, "WW_367e");
            });
            P("WW_367e").Enchant = new Enchant(Engine.Fx("Attack_N", 1), Engine.Fx("Health_N", 1));
            Play("WW_334", (g, c, s, t) => { Engine.Armor(s, c, 6); Excavate.Dig(c, s); });
            Play("WW_346", (g, c, s, t) =>
            {
                int atk = s is Minion ? ((Minion)s).AttackDamage : 0;
                foreach (var m in Engine.Board(c.Opponent).ToArray()) Engine.Damage(s, m, atk);
            });
            X.Keyword("WW_347", "WW_347e"); // Hooks.AfterPlay (Taunt minion)
            Play("WW_348", (g, c, s, t) =>
            {
                int[] hits = { 3, 2, 1 };
                bool chosen = t != null && Quickdraw.Played(s);
                for (int i = 0; i < hits.Length && g.State != State.COMPLETE; i++)
                {
                    var target = i == 0 && chosen ? M(t) : Engine.Pick(g, Engine.Board(c).Concat(Engine.Board(c.Opponent)));
                    if (target == null) break;
                    Engine.Damage(s, target, hits[i], true);
                    Engine.Settle(g);
                }
            }, IfAvailable, MinionTarget);
            Play("WW_349", (g, c, s, t) =>
            {
                var all = Engine.Board(c).Concat(Engine.Board(c.Opponent)).ToArray();
                if (all.Length < 2) return;
                var me = s as Minion;
                var winner = Excavate.Twice(c) && Engine.Live(me) ? me : Engine.Pick(g, all);
                foreach (var m in all) if (m != winner) m.Destroy();
            });
            Play("WW_372", (g, c, s, t) => { for (int i = 0; i < 3; i++) Engine.Shuffle(c.Opponent, s, Cards.FromId("WW_372t")); });
            // T.N.T. (Casts When Drawn): the drawn copy resolves from set-aside, goes to the graveyard, and its owner draws again.
            Fx tnt = (g, c, s, t) =>
            {
                // Gameplay targets: the drawer's (= T.N.T.'s controller's) hand, deck and board. The TARGET meta row lists the
                // same entities so a client spell aims where the destruction happens.
                Func<IPlayable, bool> notTnt = p => p.Card.Id != "WW_372t";
                var victims = new[] { Engine.Pick(g, c.HandZone.Where(notTnt)), Engine.Pick(g, c.DeckZone.Where(notTnt)),
                    Engine.Pick(g, Engine.Board(c).Cast<IPlayable>()) }.Where(v => v != null).ToArray();
                if (g.History && victims.Length > 0)
                    g.PowerHistory.Add(new SabberStoneCore.Kettle.PowerHistoryMetaData { Type = MetaDataType.TARGET, Data = victims.Length,
                        Info = victims.Select(v => v.Id).ToList() });
                Diag.Log("T.N.T. #" + s.Id + " drawn by P" + c.PlayerId + " (creator " + s[GameTag.CREATOR] + "): gameplay targets "
                    + string.Join(",", victims.Select(v => v.Card.Id + "#" + v.Id + "@" + v.Zone).ToArray()) + "; visual targets = same ids, owner P" + c.PlayerId);
                foreach (var v in victims) Engine.Destroy(v);
                Engine.Settle(g);
            };
            X.Script("WW_372t", new Power
            {
                PowerTask = T(tnt),
                TopdeckTask = T((g, c, s, t) =>
                {
                    tnt(g, c, s, t);
                    if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove(s));
                    if (g.State != State.COMPLETE) Engine.Draw(c);
                })
            });
            var slagmaw = X.Card("WW_375");
            slagmaw.Dormant = new DormantDefinition(6, "WW_375e");
            slagmaw.Implemented = true;
            if (slagmaw.Power == null) slagmaw.Power = new Power();
            X.Keyword("WW_375e", "WW_375e2");
            Play("WW_380", (g, c, s, t) => { var m = M(t); if (m != null) m.Destroy(); Excavate.Dig(c, s); }, Target, MinionTarget, Enemy, Damaged);
        }
    }
}
