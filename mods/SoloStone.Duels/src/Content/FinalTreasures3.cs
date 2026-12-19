using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using SoloStoneMods.Duels.Engine;

namespace SoloStoneMods.Duels.Content
{
    using Card = SabberStoneCore.Model.Card;
    using Game = SabberStoneCore.Model.Game;
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using Effect = SabberStoneCore.Enchants.Effect;
    using EffectOperator = SabberStoneCore.Enchants.EffectOperator;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using MultiTrigger = SabberStoneCore.Triggers.MultiTrigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;
    using Rarity = SabberStoneCore.Enums.Rarity;
    using Race = SabberStoneCore.Enums.Race;

    /// <summary>0.22: the last final-season treasures that the engine can carry (recasts through the engine's AutoPlayRules -
    /// the Mo'arg Outcast path: copies cast with random targets -, Start of Game deck/board changes, Bubba's forced attacks).</summary>
    internal static class FinalTreasures3
    {
        internal const string DoubleTime = "GILA_913", IdolsOfElune = "PVPDR_AV_Passive31", IdolsE = "PVPDR_AV_Passive31e1";
        internal const string Overpowered = "PVPDR_SCH_Active05", OverpoweredE = "PVPDR_SCH_Active05e1", ChaosTheory = "PVPDR_SCH_Active49";
        internal const string LegendaryLoot = "PVPDR_SW_Passive_06", DraconicDream = "PVPDR_AV_Passive21", DraconicDreamE = "PVPDR_AV_Passive21e1", DreamPortal = "DRG_320t";
        internal const string ImpCredibleTrousers = "PVPDR_AV_Passive17", TrousersE = "PVPDR_AV_Passive17e1", FelRift = "AV_316t4", DreadImp = "AV_316t";
        internal const string ForgottenDepths = "PVPDR_TSC_Passive6", MysteriousTome = "PVPDR_SCH_Passive06", LocationPassive = "PVPDR_REV_Passive1";
        internal const string EdgeOfDredge = "PVPDR_TSC_Passive1", MantleOfIgnition = "PVPDR_AV_Passive07";
        internal const string DragonboneRitual = "PVPDR_SCH_Passive22", DragonboneE = "PVPDR_SCH_Passive22e", DragonGraveyard = "PVPDR_SCH_Passive22e2", DragonboneBuff = "PVPDR_SCH_Passive22e3";
        internal const string Bubba = "PVPDR_SCH_Active47", Bloodhound = "PVPDR_SCH_Active47t", DreamgroveRing = "DALA_711";

        private static CustomTask Do(Action<Game, Controller, IEntity, IPlayable> body) { return new CustomTask((g, c, s, t, stack) => body(g, c, s, t)); }
        private static Trigger After(TriggerType type, TriggerSource src, Action<Game, Controller, IEntity, IPlayable> body) { return new Trigger(type) { TriggerSource = src, SingleTask = Do(body) }; }

        /// <summary>Casts a copy of a card with random targets (engine AutoPlayRules), never over a pending decision.</summary>
        internal static bool CastCopy(Game g, Controller c, string cardId, IEntity source)
        {
            if (g.State == State.COMPLETE || g.Resolution.HasSuspendedEffect || c.Choice != null) return false;
            var copy = TaskRunner.Create(c, cardId);
            if (copy == null) return false;
            copy[GameTag.TAG_SCRIPT_DATA_ENT_2] = -1;   // marks a treasure recast (no chain of recasts)
            return AutoPlayRules.Play(copy, source, false, false, true);
        }

        private static bool IsRecast(IPlayable p) { return p != null && p[GameTag.TAG_SCRIPT_DATA_ENT_2] == -1; }

        internal static void Add(ContentRegistry r)
        {
            // Edge of Dredge: After the first time you Dredge each turn, draw a card.
            DuelsTreasureHooks.OnDredge[EdgeOfDredge] = (c, p, chosen) => { if (FinalTreasures.FirstThisTurn(p)) TaskRunner.Run(new DrawTask(1), c.Game, c, p, null); };
            r.Add(new ContentEntry { Id = EdgeOfDredge, Kind = "Passive", MatchLong = true, GameStart = (c, src) => { },
                Notes = "The draw follows the Dredge pick (shared choice hook; a Dredge source = card text with the Dredge keyword). Drawn before the chosen card is put on top." });

            // Mantle of Ignition: Whenever you target a minion with a spell, cast it again on its neighbors.
            FinalTreasures.Passive(r, MantleOfIgnition, "PVPDR_AV_Passive07e1", new Trigger(TriggerType.AFTER_CAST) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = Do((g, c, s, t) =>
            {
                var spell = t as Spell;
                if (spell == null || IsRecast(spell) || spell.CardTarget <= 0 || g.State == State.COMPLETE) return;
                IPlayable target; if (!g.IdEntityDic.TryGetValue(spell.CardTarget, out target) || !(target is Minion)) return;
                var m = (Minion)target; var board = m.Controller.BoardZone;
                int pos = m.Zone == board ? m.ZonePosition : m.LastBoardPosition;
                var neighbours = new List<Minion>();
                if (m.Zone == board) { if (pos - 1 >= 0) neighbours.Add(board[pos - 1]); if (pos + 1 < board.Count) neighbours.Add(board[pos + 1]); }
                else { if (pos - 1 >= 0 && pos - 1 < board.Count) neighbours.Add(board[pos - 1]); if (pos >= 0 && pos < board.Count) neighbours.Add(board[pos]); }
                foreach (var n in neighbours.Where(x => !x.IsDead && !x.ToBeDestroyed).ToList())
                {
                    if (g.State == State.COMPLETE || g.Resolution.HasSuspendedEffect) break;
                    var copy = TaskRunner.Create(c, spell.Card.Id);
                    if (copy == null) break;
                    copy[GameTag.TAG_SCRIPT_DATA_ENT_2] = -1;
                    TaskRunner.Run(new PlayTask(PlayType.SPELL, EntityType.TARGET), g, c, copy, n, new TaskStack { Playables = new List<IPlayable> { copy } });
                }
            }) }, "Copies cast through the engine's targeted auto-cast on each living neighbour of the targeted minion (either side); copies do not repeat it.");

            // Dragonbone Ritual: After you play a Dragon, give it "Deathrattle: Go dormant. Revive in two turns. When this awakens, give it +1 Attack."
            FinalTreasures.Buff(r, DragonboneBuff, EngineCards.Effect("Attack_N", 1));
            FinalTreasures.Support(r, DragonGraveyard, card =>
            {
                card.Power = new Power { DeathrattleTask = Do((g, c, s, t) =>
                {
                    var e = s as SabberStoneCore.Model.Entities.Enchantment;
                    var dead = (s as Minion) ?? (e != null ? e.Target as Minion : null) ?? (t as Minion);   // the engine may run an enchantment's Deathrattle from the minion
                    if (dead == null || c.BoardZone.IsFull) return;
                    var revived = DuelsRevive.ReviveNow(g, c, dead.Card, Math.Min(Math.Max(0, dead.LastBoardPosition), c.BoardZone.Count), dead, 2);
                    if (revived != null) FinalTreasures.Enchant(g, c, s, DragonboneBuff, revived);
                }) };
            });
            FinalTreasures.Passive(r, DragonboneRitual, DragonboneE, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t is Minion && t.Card.IsRace(Race.DRAGON) && t.Zone == c.BoardZone) FinalTreasures.Enchant(g, c, s, DragonGraveyard, t);
            }), "Client 'Dragon Graveyard' Deathrattle: a new entity of the Dragon is resummoned Dormant for 2 turns (Duels Revive: engine Dormant + client 'Reviving' countdown) with +1 Attack (given at once, it shows when it awakens). Once per played Dragon.",
                DragonGraveyard, DragonboneBuff, DuelsRevive.RevivingEnchantment);

            // Double Time: After you cast your first spell in a turn, cast a copy of it (targets chosen randomly).
            FinalTreasures.Passive(r, DoubleTime, null, After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!(t is Spell) || IsRecast(t) || !FinalTreasures.FirstThisTurn(s)) return;
                CastCopy(g, c, t.Card.Id, s);
            }), "The copy is cast through the engine's auto-play (random targets); copies never trigger it again.");

            // Idols of Elune: At the end of your turn, cast a spell you've cast this turn (targets are random).
            FinalTreasures.Passive(r, IdolsOfElune, IdolsE, new Trigger(TriggerType.TURN_END) { SingleTask = Do((g, c, s, t) =>
            {
                var spells = FinalTreasures.CastThisTurn(c);
                if (spells.Count == 0) return;
                CastCopy(g, c, spells[TaskRunner.Next(g, spells.Count)], s);
            }) }, "A random spell PLAYED from hand this turn (engine CardsPlayedThisTurn), cast as a copy with random targets.");

            // Overpowered (3): After you play a card this turn, replay it (targets chosen randomly).
            FinalTreasures.Support(r, OverpoweredE, card =>
            {
                card.Power = new Power { Trigger = new MultiTrigger(
                    After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                    {
                        if (t == null || IsRecast(t) || t.Card.Id == Overpowered) return;
                        CastCopy(g, c, t.Card.Id, s);
                    }),
                    new Trigger(TriggerType.TURN_END) { SingleTask = RemoveEnchantmentTask.Task }) };
            });
            FinalTreasures.Active(r, Overpowered, card => { card.Power = new Power { PowerTask = new AddEnchantmentTask(OverpoweredE, EntityType.CONTROLLER) }; },
                "Player enchantment for the rest of the turn: every card you play is replayed once as a copy (random targets; minions with their Battlecry).", OverpoweredE);

            // Chaos Theory (3): Both players cast all spells in their hand (targets chosen randomly).
            FinalTreasures.Active(r, ChaosTheory, card =>
            {
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    foreach (var p in new[] { c, c.Opponent })
                        foreach (var spell in p.HandZone.Where(x => x is Spell && x != s).ToList())
                        {
                            if (g.State == State.COMPLETE) return;
                            Generic.RemoveFromZone(p, spell);
                            p.SetasideZone.Add(spell);
                            if (!AutoPlayRules.Play(spell, s, false, false, true) && spell.Zone == p.SetasideZone) { Generic.RemoveFromZone(p, spell); p.GraveyardZone.Add(spell); }
                        }
                }) };
            }, "Caster first, then the opponent; each real hand spell leaves the hand and is cast (random targets).");

            // Legendary Loot: On your first turn, Discover a Legendary weapon. It costs (3) less.
            // SoloStone 0.3.0: the engine's Discover draws from the match's Standard pool, where a class can have no Legendary
            // weapon at all (nothing was offered). The offers now come from the Duels generation pool (your class or neutral;
            // any class when that has none), through the legacy choice (shown in the client from a start-of-turn trigger), and
            // the (3) discount is given once the weapon is in hand.
            FinalTreasures.Passive(r, LegendaryLoot, null, new Trigger(TriggerType.TURN_START) { SingleTask = Do((g, c, s, t) =>
            {
                if (s[GameTag.TAG_SCRIPT_DATA_ENT_2] != 0 || c.HandZone.IsFull) return;
                s[GameTag.TAG_SCRIPT_DATA_ENT_2] = 2;
                var all = DuelsGenerationPool.Query(CardType.WEAPON, -1, Race.INVALID, x => x.Rarity == Rarity.LEGENDARY);
                var cards = all.Where(x => DuelsClasses.Has(c, x.Class) || x.Class == CardClass.NEUTRAL).ToList();
                if (cards.Count == 0) cards = all;
                var offers = new List<Card>();
                while (offers.Count < 3 && cards.Count > 0) { int i = TaskRunner.Next(g, cards.Count); offers.Add(cards[i]); cards.RemoveAt(i); }
                if (offers.Count == 0) return;
                var after = new CustomTask((g2, c2, s2, chosen, st) =>
                {
                    if (chosen != null && chosen.Card.Type == CardType.WEAPON)
                        DuelsTreasureHooks.WhenInHand(c2, chosen, w => { var pc = w as SabberStoneCore.Model.Entities.Playable; if (pc != null && pc.Cost > 0) CostRules.AddModifier(pc, EffectOperator.SUB, Math.Min(3, pc.Cost)); });
                });
                Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, offers.ToArray(), after);
            }) }, "Discover a Legendary weapon from the Duels generation pool (your class or neutral; any class if none); it costs (3) less once in hand.");

            // Draconic Dream: After you play a Dragon, shuffle a Dream Portal into your deck that summons a Dragon when drawn.
            // "Casts When Drawn" is the engine's TopdeckTask (Actions\Draw.cs); the same task is its PowerTask when cast otherwise.
            FinalTreasures.Support(r, DreamPortal, card =>
            {
                var summon = Do((g, c, s, t) =>
                {
                    var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Query(CardType.MINION, -1, Race.DRAGON));
                    if (pick != null) FinalTreasures.Summon(c, pick.Id, s);
                });
                card.Power = new Power { PowerTask = summon, TopdeckTask = summon };
            });
            FinalTreasures.Passive(r, DraconicDream, DraconicDreamE, After(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (t != null && t.Card.IsRace(Race.DRAGON)) FinalTreasures.ShuffleIn(c, s, DreamPortal);
            }), "Dream Portal (DRG_320t, Casts When Drawn) summons a random Dragon from the Duels generation pool.", DreamPortal);

            // Imp-credible Trousers: After you cast your first Fel spell in a turn, shuffle 2 Fel Rifts into your deck. Draw a card.
            FinalTreasures.Token(r, DreadImp);
            FinalTreasures.Support(r, FelRift, card => { card.Power = new Power { PowerTask = new SummonTask(DreadImp), TopdeckTask = new SummonTask(DreadImp) }; });
            FinalTreasures.Passive(r, ImpCredibleTrousers, TrousersE, After(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (!FinalTreasures.IsSpellOf(t, FinalTreasures.Fel) || !FinalTreasures.FirstThisTurn(s)) return;
                FinalTreasures.ShuffleIn(c, s, FelRift); FinalTreasures.ShuffleIn(c, s, FelRift);
                TaskRunner.Run(new DrawTask(1), g, c, s, null);
            }), "Fel Rift (AV_316t4, Casts When Drawn): summon a 3/3 Dread Imp (AV_316t).", FelRift, DreadImp);

            // Forgotten Depths: At the start of game, put 2 Colossal minions on the bottom of your deck. They cost (3) less.
            r.Add(new ContentEntry
            {
                Id = ForgottenDepths, Kind = "Passive", MatchLong = false,
                Notes = "Two different random Colossal minions (card text \"Colossal +N\"; the engine has no Colossal tag) from the Duels generation pool (any class), at the bottom of the deck, -3 Cost.",
                GameStart = (c, src) =>
                {
                    var list = DuelsGenerationPool.Query(CardType.MINION, -1, Race.INVALID, x => (x.Text ?? "").Contains("Colossal +"));
                    for (int i = 0; i < 2 && list.Count > 0; i++)
                    {
                        var pick = list[TaskRunner.Next(c.Game, list.Count)]; list.Remove(pick);
                        var e = TaskRunner.CreateLoose(c, pick.Id) as SabberStoneCore.Model.Entities.Playable;
                        if (e == null || c.DeckZone.IsFull) break;
                        e[GameTag.CREATOR] = src.Id;
                        c.DeckZone.Add(e, 0);
                        CostRules.AddModifier(e, EffectOperator.SUB, 3);
                    }
                }
            });

            // Mysterious Tome: At the start of the game, play 2 random Secrets.
            r.Add(new ContentEntry
            {
                Id = MysteriousTome, Kind = "Passive", MatchLong = false,
                Notes = "Two different random Secrets of the hero's class from the Duels generation pool, put into play by the engine's auto-play (no Mana, no card played). Classes without Secrets get none.",
                GameStart = (c, src) =>
                {
                    var secrets = DuelsGenerationPool.Spells(x => x.IsSecret && DuelsClasses.Has(c, x.Class));
                    for (int i = 0; i < 2 && secrets.Count > 0; i++)
                    {
                        var pick = secrets[TaskRunner.Next(c.Game, secrets.Count)]; secrets.Remove(pick);
                        CastCopy(c.Game, c, pick.Id, src);
                    }
                }
            });

            // Location, Location, Location!: Start the game with a location from your class in play.
            r.Add(new ContentEntry
            {
                Id = LocationPassive, Kind = "Passive", MatchLong = false,
                Notes = "A random location of the hero's class from the Duels generation pool, summoned to the board at the Start of Game.",
                GameStart = (c, src) =>
                {
                    var locs = DuelsGenerationPool.Query(CardType.LOCATION, -1, Race.INVALID, x => DuelsClasses.Has(c, x.Class));
                    var pick = DuelsGenerationPool.Pick(c.Game, locs);
                    if (pick == null || c.BoardZone.IsFull) return;
                    var loc = TaskRunner.Create(c, pick.Id) as SabberStoneCore.Model.Entities.BoardObject;
                    if (loc != null) Generic.PlayLocation(c, c.Game, loc, c.BoardZone.Count, true);   // engine location entry, no "on play" effects
                }
            });

            // Bubba (6) 6/6: Battlecry: Summon six 1/1 Bloodhounds to attack an enemy minion.
            FinalTreasures.Token(r, Bloodhound);
            FinalTreasures.Active(r, Bubba, card =>
            {
                EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    var target = t as Minion;
                    for (int i = 0; i < 6 && !c.BoardZone.IsFull; i++)
                    {
                        var hound = FinalTreasures.Summon(c, Bloodhound, s);
                        if (hound == null) break;
                        if (target != null && !target.IsDead && !target.ToBeDestroyed && target.Zone == c.Opponent.BoardZone && g.State != State.COMPLETE)
                            TaskRunner.Run(new AttackTask(EntityType.SOURCE, EntityType.TARGET), g, c, hound, target);
                    }
                }) };
            }, "Each Bloodhound (Rush) is summoned and makes a forced attack on the chosen enemy minion while it lives (engine AttackTask, as Bruising); summons stop at a full board.", Bloodhound);

            // Dreamgrove Ring (9): Discover a Legendary minion. Summon five copies of it.
            DuelsTreasureHooks.OnDiscoverAny[DreamgroveRing] = (c, source, chosen) =>
            {
                // the engine summons the chosen card itself (ChoiceAction.SUMMON); four copies make five
                if (chosen == null || chosen.Card.Type != CardType.MINION) return;
                for (int i = 0; i < 4 && c.BoardZone.Count < 6; i++) FinalTreasures.Summon(c, chosen.Card.Id, source);
            };
            FinalTreasures.Active(r, DreamgroveRing, card =>
            {
                card.Power = new Power { PowerTask = new DiscoverTask(CardType.MINION, CardClass.INVALID, System.ValueTuple.Create(GameTag.RARITY, RelaSign.EQ, (int)Rarity.LEGENDARY), ChoiceAction.SUMMON) };
            }, "Discover (engine Legendary minion pool); the engine summons the chosen minion and four copies follow (board limit).");
        }
    }
}
