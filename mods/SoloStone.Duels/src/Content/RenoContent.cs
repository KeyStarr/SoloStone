using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    using Zone = SabberStoneCore.Enums.Zone;
    using Game = SabberStoneCore.Model.Game;
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using Enchant = SabberStoneCore.Enchants.Enchant;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using Power = SabberStoneCore.Enchants.Power;
    using GameTag = SabberStoneCore.Enums.GameTag;
    using PlayReq = SabberStoneCore.Enums.PlayReq;

    /// <summary>
    /// 0.35: Reno Jackson (guest hero 348), the League of Explorers dual-class Duels hero (Mage + Rogue: client MULTIPLE_CLASSES
    /// 476 = 72). Card ids, costs, stats and texts are the installed client's own (data\duels-catalog.json = the FINAL Duels
    /// versions: Arcane Craftiness 3 mana since 25.4.3, The Gatling Wand 3 mana since 26.0, Crafty Lasso 2/3 "copy"), not the
    /// Patch 23.0 launch values. Enchantments are the client's Tombs of Terror cards the Duels cards were built from: ULDA_203e
    /// (Reno's Lucky Hat, +2/+2 and Spell Damage +2) and ULDA_Reno_HP2e (Relic Power). The Reno-only Imbue choice (Blessing of
    /// the Wisp EDR_851p / Blessing of the Bronze END_000p) is Engine\RenoImbue.cs.
    /// </summary>
    internal static class RenoContent
    {
        internal const string Hero = "PVPDR_Hero_Reno";
        internal const string AmateurMage = "PVPDR_Reno_HP1", Relicologist = "PVPDR_Reno_HP2", ArcaneCraftiness = "PVPDR_Reno_HP3";
        internal const string RelicPower = "ULDA_Reno_HP2e";
        internal const string LuckyHat = "PVPDR_Reno_T1", LuckyHatBuff = "ULDA_203e";
        internal const string CraftyLasso = "PVPDR_Reno_T2", MagicalTorch = "PVPDR_Reno_T3";
        internal const string SrTombDiver = "PVPDR_Reno_T4_2", TreasureCache = "PVPDR_Reno_T4_2hp";
        internal const string LeiFlamepaw = "PVPDR_Reno_T5", GatlingWand = "PVPDR_Reno_T6";

        internal static readonly string[] Powers = { AmateurMage, Relicologist, ArcaneCraftiness };
        internal static readonly string[] Treasures = { LuckyHat, CraftyLasso, MagicalTorch, SrTombDiver, LeiFlamepaw, GatlingWand };

        /// <summary>Arcane Craftiness stops after this many volleys (2 missiles each) even if minions keep dying (Reborn/Deathrattle chains).</summary>
        internal const int MaxCraftinessVolleys = 30;
        /// <summary>Sr. Tomb Diver: Secrets PLAYED this game (engine NUM_SECRETS_PLAYED_THIS_GAME, counted when a Secret is played from hand).</summary>
        internal const int TombDiverSecrets = 5;
        /// <summary>The Gatling Wand: the client's base value (TAG_SCRIPT_DATA_NUM_1 = 3) + this much per spell you've cast this game.
        /// ASSUMPTION: +1 per spell (the card says only "improves"; no source gives the Duels step).</summary>
        internal const int GatlingBase = 3, GatlingPerSpell = 1;
        /// <summary>Reno's Magical Torch: the shuffled copy deals this much more (client text "1 more damage").</summary>
        internal const int TorchStep = 1;
        internal const string TorchMissile = SoloStoneMods.Duels.LocalClientBindings.RenoContent_TorchMissile;

        private static CustomTask Do(Action<Game, Controller, IEntity, IPlayable> body) { return new CustomTask((g, c, s, t, stack) => body(g, c, s, t)); }

        internal static void Add(ContentRegistry r)
        {
            r.Add(new ContentEntry { Id = Hero, Kind = "Hero", Configure = card => { card.Implemented = true; },
                Notes = "Dual-class Mage + Rogue (client MULTIPLE_CLASSES 72); the engine hero class is the card's CLASS (Mage)." });

            // ---- Amateur Mage (2): Deal $1 damage. Combo: Deal $2 damage instead. -----------------------------------------
            r.Add(new ContentEntry
            {
                Id = AmateurMage, Kind = "HeroPower",
                Notes = "Any character. Combo = a card was played this turn (engine COMBO_ACTIVE). Hero Power damage bonuses apply (engine DamageCharFunc). Client play effect Arcane_Blast_FX.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        if (!(t is ICharacter)) return;
                        TaskRunner.Run(new DamageTask(c.IsComboActive ? 2 : 1, EntityType.TARGET), g, c, s, t);
                    }) };
                }
            });

            // ---- "Relicologist" (1): Your next spell this turn has Spell Damage +2. ------------------------------------------
            FinalTreasures.Support(r, RelicPower, card =>
            {
                card.Power = new Power
                {
                    Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)) { IsOneTurnEffect = true },
                    // the next spell takes the +2 for its own resolution (spell SPELLPOWER counts in SpellDamageRules.Bonus) and the
                    // enchantment leaves; copies cast afterwards (Lei Flamepaw, Double Time) do not get it.
                    Trigger = new Trigger(TriggerType.CAST_SPELL)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = Do((g, c, s, t) =>
                        {
                            var spell = t as Spell;
                            if (spell == null) return;
                            spell[GameTag.SPELLPOWER] = spell[GameTag.SPELLPOWER] + 2;
                            TaskRunner.Run(RemoveEnchantmentTask.Task, g, c, s, t);
                        })
                    }
                };
            });
            r.Add(new ContentEntry
            {
                Id = Relicologist, Kind = "HeroPower", Requires = new[] { RelicPower },
                Notes = "Client enchantment ULDA_Reno_HP2e on the hero (Spell Damage +2 this turn, shown on the spells in hand); the next spell played consumes it (+2 on that spell only). Ends with the turn.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = new AddEnchantmentTask(RelicPower, EntityType.HERO) };
                }
            });

            // ---- Arcane Craftiness (3): two 1-damage missiles at random enemy minions; if any minion dies, repeat. ----------
            r.Add(new ContentEntry
            {
                Id = ArcaneCraftiness, Kind = "HeroPower",
                Notes = "Each volley = 2 missiles of $1 (Hero Power damage bonuses apply per missile) at random living enemy minions, then deaths resolve; repeats while a minion (either side) died in that volley and an enemy minion is left; at most " + MaxCraftinessVolleys + " volleys. Needs an enemy minion. Client play effect Arcane_Missiles_FX_NoIdle_Quick.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_MINIMUM_ENEMY_MINIONS, 1 } });
                    card.Power = new Power { PowerTask = Do((g, c, s, t) => Craftiness(g, c, s)) };
                }
            });

            // ---- Reno's Lucky Hat (2): Give a minion +2/+2 and Spell Damage +2. ------------------------------------------------
            FinalTreasures.Support(r, LuckyHatBuff, card =>
            {
                card.Power = new Power { Enchant = new Enchant(EngineCards.Effect("Attack_N", 2), EngineCards.Effect("Health_N", 2),
                    new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)) };
            });
            r.Add(new ContentEntry
            {
                Id = LuckyHat, Kind = "Signature", Requires = new[] { LuckyHatBuff },
                Notes = "Client enchantment ULDA_203e (+2/+2 and Spell Damage +2) on the target minion (either side). Client play effect ExplorersHat_FX.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                    card.Power = new Power { PowerTask = new AddEnchantmentTask(LuckyHatBuff, EntityType.TARGET) };
                }
            });

            // ---- Reno's Crafty Lasso (2, 2/3 weapon): After your hero attacks, copy a card from your opponent's hand. ----------
            r.Add(new ContentEntry
            {
                Id = CraftyLasso, Kind = "Signature",
                Notes = "A random card of the opponent's hand is copied into yours (a new entity; the original stays). In the AI's FairBotState view the human's hand is masked, so a simulated attack copies nothing it could not know (an unknown card has no id: nothing is added). Full hand: nothing.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = Do((g, c, s, t) => Lasso(g, c, s))
                    } };
                }
            });

            // ---- Reno's Magical Torch (2): Deal $@ damage. Combo: Shuffle a copy of this card into your deck that deals 1 more damage.
            r.Add(new ContentEntry
            {
                Id = MagicalTorch, Kind = "Signature",
                Notes = "@ = TAG_SCRIPT_DATA_NUM_1 (client base 4); Spell Damage applies ($). Combo shuffles a new Torch whose @ is this one's + " + TorchStep + " (the client text of that copy shows the new value). No client play effect: a retail Fireball missile sub-spell.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                    card.Power = new Power
                    {
                        PowerTask = Do((g, c, s, t) => Torch(g, c, s, t, false)),
                        ComboTask = Do((g, c, s, t) => Torch(g, c, s, t, true))
                    };
                }
            });

            // ---- Sr. Tomb Diver (4, 5/5): Battlecry: If you played 5 Secrets this game, your Hero Power becomes 'Discover a Treasure'.
            r.Add(new ContentEntry
            {
                Id = TreasureCache, Kind = "Support",
                Notes = "Uldum Treasure Cache (2): Discover a Treasure. ASSUMPTION: the offers are Duels Active Treasures (final-season Active pools, scripted and tested, Black Soulstone never); no source names the Duels pool.",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) => DiscoverTreasure(g, c, s)) };
                }
            });
            r.Add(new ContentEntry
            {
                Id = SrTombDiver, Kind = "Signature", Requires = new[] { TreasureCache },
                Notes = "Secrets played this game = engine NUM_SECRETS_PLAYED_THIS_GAME (played from hand; generated-and-cast Secrets do not count). The power is replaced through the engine's ReplaceHeroPower (passive powers stop, Imbue keeps its level).",
                Configure = card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        if (c.NumSecretsPlayedThisGame < TombDiverSecrets) return;
                        TaskRunner.Run(new ReplaceHeroPower(SabberStoneCore.Model.Cards.FromId(TreasureCache)), g, c, s, null);
                    }) };
                }
            });

            // ---- Lei Flamepaw (4, 2/6): After your first spell each turn, cast it again (on the same target). ----------------------
            r.Add(new ContentEntry
            {
                Id = LeiFlamepaw, Kind = "Signature",
                Notes = "First spell = the first spell PLAYED from hand this turn (engine CardsPlayedThisTurn), also when Lei arrived later that turn it does not count earlier spells as hers to repeat. The copy is a new entity cast on the same target (engine PlayTask); a target that is gone or no longer valid: no copy. Untargeted spells: the copy is auto-cast (random choices). Copies never trigger Lei again; two Leis each repeat once.",
                Configure = card =>
                {
                    card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = Do((g, c, s, t) => Lei(g, c, s, t))
                    } };
                }
            });

            // ---- The Gatling Wand (3): Deal $@ damage split randomly among all enemy minions (improves for each spell you've cast).
            r.Add(new ContentEntry
            {
                Id = GatlingWand, Kind = "Signature",
                Notes = "@ = " + GatlingBase + " + " + GatlingPerSpell + " x spells you've played this game (engine NUM_SPELLS_PLAYED_THIS_GAME), refreshed on every Gatling Wand you own (hand, deck) after each spell (RenoImbue.AfterSpellPlay), so the client text updates. The client card is ImmuneToSpellpower (349): Spell Damage does not add. Needs an enemy minion.",
                Configure = card =>
                {
                    EngineCards.SetPlayRequirements(card, new Dictionary<PlayReq, int> { { PlayReq.REQ_MINIMUM_ENEMY_MINIONS, 1 } });
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        int n = GatlingValue(c);
                        SplitHits.Inline(g, c, s, n, Missile, false);
                    }) };
                }
            });
        }

        // ---------------------------------------------------------------------------------------------------------------------

        internal static int GatlingValue(Controller c) { return GatlingBase + GatlingPerSpell * c.NumSpellsPlayedThisGame; }

        /// <summary>Sets the current @ on every Gatling Wand the controller owns outside the board (text in hand, deck).</summary>
        internal static int RefreshGatling(Controller c)
        {
            if (c == null) return 0;
            int v = GatlingValue(c), n = 0;
            foreach (var e in c.HandZone.Cast<IPlayable>().Concat(c.DeckZone).Concat(c.SetasideZone).ToList())
                if (e != null && e.Card.Id == GatlingWand)
                {
                    if (e[GameTag.TAG_SCRIPT_DATA_NUM_1] != v) e[GameTag.TAG_SCRIPT_DATA_NUM_1] = v;
                    n++;
                }
            return n;
        }

        /// <summary>One missile: 1 damage to a random living enemy minion (the source's damage rules: Hero Power bonuses for a power;
        /// none for The Gatling Wand, whose client card is ImmuneToSpellpower).</summary>
        internal static readonly CustomTask Missile = new CustomTask((g, c, s, t, stack) =>
        {
            var targets = c.Opponent.BoardZone.Where(m => !m.IsDead && !m.ToBeDestroyed && m.Health > 0).ToList();
            if (targets.Count == 0) return;
            var target = targets[TaskRunner.Next(g, targets.Count)];
            Generic.DamageCharFunc(s as IPlayable, target, 1, false);
        });

        private static int DeadMinions(Game g)
        {
            return g.Player1.GraveyardZone.Count(x => x is Minion) + g.Player2.GraveyardZone.Count(x => x is Minion);
        }

        internal static int LastCraftinessVolleys;

        private static void Craftiness(Game g, Controller c, IEntity s)
        {
            int volleys = 0;
            for (; volleys < MaxCraftinessVolleys; volleys++)
            {
                if (g.State == State.COMPLETE || !c.Opponent.BoardZone.Any(m => !m.IsDead && !m.ToBeDestroyed)) break;
                int before = DeadMinions(g);
                SplitHits.Inline(g, c, s, 2, Missile, false);
                g.DeathProcessingAndAuraUpdate();
                if (DeadMinions(g) == before) { volleys++; break; }
            }
            LastCraftinessVolleys = volleys;
        }

        private static void Lasso(Game g, Controller c, IEntity s)
        {
            var hand = c.Opponent.HandZone.Cast<IPlayable>().Where(x => x != null && x.Card != null && !string.IsNullOrEmpty(x.Card.Id)).ToList();
            if (hand.Count == 0 || c.HandZone.IsFull) return;
            var pick = hand[TaskRunner.Next(g, hand.Count)];
            DuelsFx.SubSpell(g, s, DuelsFx.SneakySpawnToHand, null, () =>
            {
                Controller owner = c; IEntity creator = s; IPlayable original = pick;
                var copy = Generic.Copy(ref owner, ref creator, ref original, Zone.HAND);
                if (copy != null) copy[GameTag.CREATOR] = s.Id;
            });
        }

        private static void Torch(Game g, Controller c, IEntity s, IPlayable t, bool combo)
        {
            int n = s[GameTag.TAG_SCRIPT_DATA_NUM_1];
            if (n <= 0) n = ((IPlayable)s).Card[GameTag.TAG_SCRIPT_DATA_NUM_1];
            if (t is ICharacter)
                DuelsFx.SubSpell(g, c.Hero, TorchMissile, new IEntity[] { t }, () => TaskRunner.Run(new DamageTask(n, EntityType.TARGET, true), g, c, s, t));
            if (!combo) return;
            DuelsFx.SubSpell(g, s, DuelsFx.SpawnToDeck, null, () =>
            {
                var copy = TaskRunner.CreateLoose(c, MagicalTorch);
                copy[GameTag.TAG_SCRIPT_DATA_NUM_1] = n + TorchStep;
                copy[GameTag.CREATOR] = s.Id;
                Generic.ShuffleIntoDeck(c, (IPlayable)s, copy, true);
            });
        }

        private static bool IsRecast(IPlayable p) { return p != null && p[GameTag.TAG_SCRIPT_DATA_ENT_2] == -1; }

        internal static int LeiRecasts;

        private static void Lei(Game g, Controller c, IEntity s, IPlayable t)
        {
            var spell = t as Spell;
            if (spell == null || IsRecast(spell) || g.State == State.COMPLETE) return;
            var lei = s as Minion;
            if (lei == null || lei.Zone != c.BoardZone || lei.IsSilenced) return;
            // the first spell PLAYED this turn (the one that just resolved is in the list already)
            var played = c.CardsPlayedThisTurn.Where(x => x != null && x.Type == CardType.SPELL).ToList();
            if (played.Count != 1 || played[0].Id != spell.Card.Id) return;
            if (spell.Card.IsSecret || spell.Card.IsQuest) return;   // a second copy of the same Secret/Quest cannot be in play
            if (g.Resolution.HasSuspendedEffect || c.Choice != null) return;
            if (spell.CardTarget > 0)
            {
                IPlayable target;
                if (!g.IdEntityDic.TryGetValue(spell.CardTarget, out target)) return;
                var ch = target as ICharacter;
                if (ch == null || ch.IsDead || ch.ToBeDestroyed || (ch.Zone != ch.Controller.BoardZone && !(ch is Hero))) return;
                var copy = TaskRunner.Create(c, spell.Card.Id);
                if (copy == null) return;
                copy[GameTag.TAG_SCRIPT_DATA_ENT_2] = -1;
                if (!((Spell)copy).IsValidPlayTarget(ch)) { Generic.RemoveFromZone(c, copy); return; }
                LeiRecasts++;
                TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.PlayTask(PlayType.SPELL, EntityType.TARGET), g, c, copy, target, new TaskStack { Playables = new List<IPlayable> { copy } });
            }
            else
            {
                LeiRecasts++;
                FinalTreasures3.CastCopy(g, c, spell.Card.Id, s);
            }
        }

        /// <summary>Uldum Treasure Cache: three different Duels Active Treasures (see the entry's ASSUMPTION note).</summary>
        internal static Func<string, bool> TreasureCacheFilter;   // tests only (null: playable = scripted and tested)
        internal static List<string> TreasureCachePool(Func<string, bool> playable = null)
        {
            var reg = ContentRegistry.Active;
            if (reg == null) return new List<string>();
            var ok = playable ?? TreasureCacheFilter ?? reg.IsPlayable;
            return new[] { "Active1", "Active2", "Active2UltraRare" }.SelectMany(p => reg.TreasurePool(p))
                .Where(id => ok(id) && !SoloStoneMods.Duels.Core.TreasureEligibility.AlwaysBlocked.Contains(id))
                .Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
        }

        private static void DiscoverTreasure(Game g, Controller c, IEntity s)
        {
            var pool = TreasureCachePool().Select(id => { try { return SabberStoneCore.Model.Cards.FromId(id); } catch (Exception) { return null; } })
                .Where(x => x != null && x.Implemented).ToList();
            var offers = CustomActiveTreasures.Sample(g, pool, 3);
            if (offers.Count == 0) return;
            CustomActiveTreasures.Discover(g, c, s, offers, ChoiceAction.HAND, null);
        }
    }
}
