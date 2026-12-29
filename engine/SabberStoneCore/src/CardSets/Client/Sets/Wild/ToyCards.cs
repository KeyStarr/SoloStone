using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// TOY_ (Whizbang's Workshop, set 1897) Wild collectible cards. The 149 collectible cards listed by wave 11 are
    /// scripted here as Wild effect modules so they never enter the Standard corpus. Several composition / deckbuilding
    /// riders (Zilliax's deck customization, Whizbang's experimental decks, Aura duration, "Your Hero Power triggers
    /// twice") have no engine hook; those cards keep their body and drop the rider, noted per card. Delayed, "while
    /// holding" and "next card this turn" riders are modelled closest-correct from PlayHistory / controller tags.
    /// </summary>
    internal static class ToyCards
    {
        // Controller-private tags (>= 1000 never reach the client). Keep disjoint from other Wild modules
        // (WwCards 31300+, EtcCards 31400+, VacCards 31500+, GdbCards 31601+).
        private const GameTag SpellWhileHolding = (GameTag)31701;
        private const GameTag ZarimiUsed = (GameTag)31702;
        private const GameTag JadeBonus = (GameTag)31703;
        private const GameTag CoveArmed = (GameTag)31704;

        private const string Coin = "GAME_005";
        private const string Frog = "hexfrog";
        private const string AnnoyOTron = "GVG_085";
        private const string BoomBot = "GVG_110t";
        private const string WaterElemental = "CS2_033";

        /// <summary>The 149 collectible TOY_ cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "TOY_000", "TOY_006", "TOY_028", "TOY_037", "TOY_046", "TOY_054", "TOY_100", "TOY_101",
            "TOY_102", "TOY_103", "TOY_307", "TOY_312", "TOY_330", "TOY_340", "TOY_341", "TOY_350",
            "TOY_351", "TOY_352", "TOY_353", "TOY_354", "TOY_355", "TOY_356", "TOY_357", "TOY_358",
            "TOY_359", "TOY_370", "TOY_371", "TOY_372", "TOY_373", "TOY_374", "TOY_375", "TOY_376",
            "TOY_377", "TOY_378", "TOY_380", "TOY_381", "TOY_382", "TOY_383", "TOY_384", "TOY_385",
            "TOY_386", "TOY_387", "TOY_388", "TOY_390", "TOY_391", "TOY_500", "TOY_501", "TOY_503",
            "TOY_504", "TOY_505", "TOY_506", "TOY_507", "TOY_508", "TOY_509", "TOY_510", "TOY_511",
            "TOY_512", "TOY_513", "TOY_514", "TOY_515", "TOY_516", "TOY_517", "TOY_518", "TOY_519",
            "TOY_520", "TOY_521", "TOY_522", "TOY_524", "TOY_526", "TOY_527", "TOY_528", "TOY_529",
            "TOY_530", "TOY_531", "TOY_601", "TOY_602", "TOY_603", "TOY_604", "TOY_605", "TOY_606",
            "TOY_607", "TOY_640", "TOY_641", "TOY_642", "TOY_643", "TOY_644", "TOY_645", "TOY_646",
            "TOY_647", "TOY_651", "TOY_652", "TOY_670", "TOY_700", "TOY_703", "TOY_714", "TOY_716",
            "TOY_800", "TOY_801", "TOY_802", "TOY_803", "TOY_804", "TOY_805", "TOY_806", "TOY_807",
            "TOY_808", "TOY_809", "TOY_810", "TOY_811", "TOY_812", "TOY_813", "TOY_814", "TOY_820",
            "TOY_821", "TOY_822", "TOY_823", "TOY_824", "TOY_825", "TOY_826", "TOY_827", "TOY_828",
            "TOY_829", "TOY_830", "TOY_850", "TOY_851", "TOY_866", "TOY_877", "TOY_878", "TOY_879",
            "TOY_880", "TOY_881", "TOY_882", "TOY_883", "TOY_884", "TOY_886", "TOY_891", "TOY_893",
            "TOY_894", "TOY_895", "TOY_896", "TOY_897", "TOY_906", "TOY_907", "TOY_908", "TOY_913",
            "TOY_914", "TOY_915", "TOY_916", "TOY_943", "TOY_960"
        };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Reg(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            void P(int dbfId, string id, ISimpleTask task) =>
                Reg(dbfId, id, card => card.Power = new Power { PowerTask = task });

            void Plain(int dbfId, string id) => Reg(dbfId, id, card => card.Power = new Power());

            void TE(int dbfId, string id, ISimpleTask task, params PlayReq[] reqs) =>
                Reg(dbfId, id, card =>
                {
                    if (reqs.Length > 0) card.SetPlayRequirements(reqs.ToDictionary(r => r, _ => 0));
                    card.Power = new Power { PowerTask = task };
                });

            void E(int dbfId, string id, params IEffect[] effects) =>
                Reg(dbfId, id, card => card.Power = new Power { Enchant = new Enchant(effects) });

            void OneTurn(int dbfId, string id, params IEffect[] effects) =>
                Reg(dbfId, id, card => card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } });

            // ==================== Tokens / enchantments ====================

            // Miniaturize minis (1/1 bodies; the meaningful ones carry the parent's effect).
            Reg(102785, "TOY_307t", card => card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, st) => GetTwoTemporaryFrost(g, c, s)) });
            Plain(102800, "TOY_312t");
            Reg(103329, "TOY_340t1", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    RemoveAfterTriggered = true,
                    SingleTask = new AddEnchantmentTask("TOY_340t", EntityType.SOURCE)
                }
            });
            Reg(103334, "TOY_341t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => { if (HigherCostPlayed(c, 5)) DamageRandomEnemy(g, c, s, 4); })
            });
            Reg(103163, "TOY_351t", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => MysteryEggDeathrattle(g, c, s)) });
            Plain(103168, "TOY_358t");       // R.C. Hound 1/1 Beast
            Reg(103349, "TOY_375t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => SleetSkaterBattlecry(g, c, s, t))
            });
            Reg(104572, "TOY_380t", card => card.Power = new Power { DeathrattleTask = new SummonTask("TOY_380t2") });
            Plain(107774, "TOY_380t2");      // Clay Whelp 4/4 Elusive
            Reg(104566, "TOY_382t", card => card.Power = new Power { PowerTask = new HealTask(3, EntityType.TARGET) });
            Plain(108516, "TOY_501t");
            Reg(103380, "TOY_513t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => SandArtBattlecry(g, c, s))
            });
            Reg(104975, "TOY_521t1", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => CostRules.AddNextCardRule(c, reduction: 2))
            });
            Plain(107773, "TOY_522t");       // Waterslider 1/1 Pirate
            Reg(103432, "TOY_601t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) => AssemblybotEndTurn(g, c, s))
                }
            });
            Plain(105497, "TOY_601t2");      // Copybot 6/7
            Reg(105916, "TOY_604t", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => BoomWrenchDeathrattle(g, c, s)) });
            P(104966, "TOY_645t", new DrawTask());
            P(104967, "TOY_645t1", new CustomTask((g, c, s, t, st) => { Generic.Draw(c); Generic.Draw(c); }));
            Reg(104654, "TOY_652t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => WindowShopperBattlecry(g, c, s))
            });
            P(104585, "TOY_801a", new CustomTask((g, c, s, t, st) => Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_801e"), (IPlayable)s, c.Hero)));
            P(104586, "TOY_801b", new DrawTask());
            Plain(104590, "TOY_801t");
            Plain(104616, "TOY_804t");       // Grove Beetle 2/5 Taunt Beast
            Plain(103637, "TOY_811t");
            Reg(104642, "TOY_813t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => ToyCaptainBattlecry(g, c, s, t))
            });
            Plain(106281, "TOY_914t");       // Ignoble Knight 4/6 Taunt
            Reg(104857, "TOY_915t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => TabletopBattlecry(g, c, s, t))
            });
            Reg(105360, "TOY_828t", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => BuffUndeadInHand(g, c, s, "TOY_828e4")) });
            Plain(108611, "TOY_879t");       // Repackaged Box
            Plain(103125, "TOY_504t");       // Fairy Tale Slime
            foreach (var toySoldier in new[] { (103641, "TOY_814t"), (105465, "TOY_814t2"), (105466, "TOY_814t3"),
                (105467, "TOY_814t4"), (105468, "TOY_814t5"), (105469, "TOY_814t6"), (105470, "TOY_814t7"), (105471, "TOY_814t8") })
                Plain(toySoldier.Item1, toySoldier.Item2);

            // Headless Horseman's Head: Casts When Drawn, imbue the upgraded hero power.
            Reg(104638, "TOY_829t", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => ReplacePower(g, c, s, "TOY_829hp3")),
                TopdeckTask = new CustomTask((g, c, s, t, st) =>
                {
                    ReplacePower(g, c, s, "TOY_829hp3");
                    if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove((IPlayable)s));
                    if (g.State == State.RUNNING && c.Hero.Health > 0) Generic.Draw(c);
                })
            });

            // Magic Wisdomball (weapon): after your hero attacks, cast a random helpful Mage spell.
            Reg(103271, "TOY_373t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CastRandomSpellTask(x => x.Type == CardType.SPELL && x.Class == CardClass.MAGE)
                }
            });

            // Pulsing Pumpkins hero powers: Deal 3 damage, Discover an Undead.
            Reg(104639, "TOY_829hp", card =>
            {
                card.SetPlayRequirements(Req(PlayReq.REQ_TARGET_TO_PLAY));
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, st) => PulsingPumpkins(g, c, s, t)) };
            });
            Reg(109196, "TOY_829hp3", card =>
            {
                card.SetPlayRequirements(Req(PlayReq.REQ_TARGET_TO_PLAY));
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, st) => PulsingPumpkins(g, c, s, t)) };
            });
            Plain(111901, "TOY_829t2");

            // Enchantments.
            E(103328, "TOY_340t", Effects.Attack_N(2), Effects.Health_N(2));
            E(113215, "TOY_354e", Effects.Attack_N(1), Effects.Health_N(1));
            E(106075, "TOY_376e", Effects.ReduceCost(1));
            E(106076, "TOY_376e1", Effects.ReduceCost(1));
            E(107717, "TOY_386e", Effects.Attack_N(1), Effects.Health_N(1));
            E(103510, "TOY_390e", Effects.ReduceCost(1));
            E(103626, "TOY_512e", Effects.SetAttackHealth(4));
            OneTurn(105506, "TOY_513e", Effects.Attack_N(1), Effects.Windfury);
            E(107190, "TOY_518e", Effects.Attack_N(1));
            Reg(109227, "TOY_527e", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => SummonTwoDormantCopies(g, c, s)) });
            Reg(109228, "TOY_527e1", card => card.Power = new Power());
            Reg(109229, "TOY_529e1", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) => WheelTick(g, c, s))
                }
            });
            E(113316, "TOY_652e", Effects.SetAttack(0), Effects.SetMaxHealth(0)); // placeholder; stats applied in task
            E(113319, "TOY_652e2", Effects.SetAttack(0), Effects.SetMaxHealth(0));
            E(105824, "TOY_716e", Effects.Attack_N(1), Effects.Health_N(2));
            E(105312, "TOY_801e", new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1));
            E(113320, "TOY_805e", Effects.ReduceCost(1));
            E(107081, "TOY_805e2", Effects.Attack_N(-1));
            E(105096, "TOY_810e", Effects.Attack_N(1), Effects.Health_N(1));
            E(104695, "TOY_825e", Effects.Attack_N(1), Effects.Health_N(1));
            Reg(104644, "TOY_826e", card => card.Power = new Power
            { DeathrattleTask = new DamageTask(1, EntityType.ALLMINIONS, true) });
            E(106221, "TOY_828e4", Effects.Attack_N(2), Effects.Health_N(2));
            OneTurn(105197, "TOY_850e", new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1));
            E(106703, "TOY_877e1", Effects.Attack_N(2), Effects.Health_N(3));
            E(112466, "TOY_881e", Effects.Attack_N(2), Effects.Health_N(3));
            Reg(106495, "TOY_822e", card => card.Power = new Power
            { DeathrattleTask = new CastRandomSpellTask(x => x.Type == CardType.SPELL && x.Cost <= 4) });
            OneTurn(104856, "TOY_915e", Effects.Attack_N(2), new Effect(GameTag.IMMUNE, EffectOperator.SET, 1));

            // ==================== Neutral ====================

            // Tar Slime: Taunt (data). Has +2 Attack during your opponent's turn.
            Reg(102337, "TOY_000", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD,
                    p => p.Game.CurrentPlayer != p.Controller ? 2 : 0)
            });
            // Scarab Keychain: Battlecry: Discover a 2-Cost card.
            P(102347, "TOY_006", new DiscoverTask(tagValueCriteria: (GameTag.COST, RelaSign.EQ, 2)));
            // Card Grader: Battlecry: If you've cast a spell while holding this, Discover a card from your deck (draw proxy).
            Reg(102472, "TOY_054", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new SetControllerGameTagTask(SpellWhileHolding, 1)
                },
                PowerTask = new CustomTask((g, c, s, t, st) => { if (c[SpellWhileHolding] != 0) Generic.Draw(c); })
            });
            // Gnomelia, S.A.F.E. Pilot: Rush (data). Deathrattle: Deal 2 damage to all enemies. (Cleave dropped.)
            Reg(109169, "TOY_100", card => card.Power = new Power
            { DeathrattleTask = new DamageTask(2, EntityType.ENEMIES, false) });
            // Night Elf Huntress: Battlecry: Deal 3 damage to three different enemies (random here).
            P(109165, "TOY_101", new CustomTask((g, c, s, t, st) => HuntressVolley(g, c, s)));
            // Footman: Taunt (data). Adjacent-Immune-while-attacking rider dropped.
            Plain(109166, "TOY_102");
            // Warsong Grunt: Rush (data). After this attacks and kills a minion, it may attack again.
            Reg(109168, "TOY_103", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (s is Minion self && !self.IsDead
                            && g.CurrentEventData?.EventTarget is Minion victim && victim.IsDead)
                            self.IsExhausted = false;
                    })
                }
            });
            // Sweetened Snowflurry: Miniaturize. Battlecry: Get 2 random Temporary Frost spells.
            Reg(102784, "TOY_307", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, st) => { Miniaturize(g, c, s, "TOY_307t"); GetTwoTemporaryFrost(g, c, s); }) });
            // Nostalgic Gnome: Miniaturize. Rush (data). After this deals exact lethal on your turn, draw a card (kill proxy).
            Reg(102799, "TOY_312", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_312t")),
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion victim && victim.IsDead) Generic.Draw(c);
                    })
                }
            });
            // Zilliax Deluxe 3000: deck-customization card; no in-game body effect (inert).
            Plain(102983, "TOY_330");
            // Nostalgic Initiate: Miniaturize. The first time you cast a spell, gain +2/+2.
            Reg(103327, "TOY_340", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_340t1")),
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    RemoveAfterTriggered = true,
                    SingleTask = new AddEnchantmentTask("TOY_340t", EntityType.SOURCE)
                }
            });
            // Nostalgic Clown: Miniaturize. Battlecry: If you've played a higher Cost card while holding this, deal 4 damage.
            Reg(103333, "TOY_341", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    Miniaturize(g, c, s, "TOY_341t");
                    if (HigherCostPlayed(c, 5)) DamageRandomEnemy(g, c, s, 4);
                })
            });
            // Giftwrapped Whelp: Battlecry: If you're holding a Dragon, give it and this minion +1/+1.
            P(103530, "TOY_386", new CustomTask((g, c, s, t, st) => GiftwrappedWhelp(g, c, s)));
            // Clearance Promoter: Deathrattle: Reduce the Cost of two spells in your hand by (1).
            Reg(103509, "TOY_390", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => DiscountSpellsInHand(g, c, s, 2)) });
            // Caricature Artist: Battlecry: Draw a minion that costs (5) or more. (Mustache cosmetic.)
            P(103520, "TOY_391", new CustomTask((g, c, s, t, st) => DrawMinionWhere(g, c, x => x.Cost >= 5)));
            // Wind-Up Musician: Tradeable (data). Battlecry: Deal 1 damage to all enemy minions (Trade upgrade not tracked).
            P(103340, "TOY_509", new DamageTask(1, EntityType.OP_MINIONS, true));
            // Plucky Paintfin: Poisonous (data). Battlecry: Draw a Rush minion.
            P(103547, "TOY_517", new CustomTask((g, c, s, t, st) => DrawMinionWhere(g, c, x => x.Rush)));
            // Treasure Distributor: After you summon a Pirate, give it +1 Attack.
            Reg(103548, "TOY_518", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Minion m && m.IsRace(Race.PIRATE)),
                    SingleTask = new AddEnchantmentTask("TOY_518e", EntityType.TARGET)
                }
            });
            // Observer of Mysteries: Battlecry: Cast 2 random Secrets. (Start-of-turn destroy rider dropped.)
            P(103549, "TOY_520", new CustomTask((g, c, s, t, st) =>
            {
                if (c.SecretZone.IsFull) return;
                new CastRandomSpellTask(x => x.Type == CardType.SPELL && x.IsSecret).Process(g, c, s, null, new TaskStack());
                new CastRandomSpellTask(x => x.Type == CardType.SPELL && x.IsSecret).Process(g, c, s, null, new TaskStack());
            }));
            // Sing-Along Buddy: body only ("Your Hero Power triggers twice" has no engine hook).
            Plain(104866, "TOY_528");
            // Playhouse Giant: Costs (1) less for each card you've drawn this game.
            Reg(104976, "TOY_530", card => card.Power = new Power
            { Aura = new AdaptiveCostEffect(p => -CardsDrawnThisGame(p.Controller)) });
            // Li'Na, Shop Manager: Whenever you cast a spell, fill your board with random minions of that Cost.
            Reg(104977, "TOY_531", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        int cost = g.CurrentEventData?.EventSource?.Card?.Cost ?? -1;
                        if (cost < 0) return;
                        while (!c.BoardZone.IsFull)
                        {
                            var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c).Where(x => x.Cost == cost).ToArray();
                            if (pool.Length == 0) break;
                            new SummonTask(Pick(g, pool).Id).Process(g, c, s, null, new TaskStack());
                        }
                    })
                }
            });
            // Messmaker: Lifesteal, Taunt (data). Deathrattle: Deal 1 damage to all enemies.
            Reg(104519, "TOY_646", card => card.Power = new Power
            { DeathrattleTask = new DamageTask(1, EntityType.ENEMIES, false) });
            // Giggling Toymaker: Deathrattle: Summon two 1/2 Mechs with Taunt and Divine Shield.
            Reg(105112, "TOY_670", card => card.Power = new Power
            { DeathrattleTask = new SummonTask(AnnoyOTron, 2) });
            // Splendiferous Whizbang: experimental-deck start rider not modelled (body only).
            Plain(104819, "TOY_700");
            // Colifero the Artist: Battlecry: Draw a minion. Transform all other friendly minions into copies of it.
            P(105522, "TOY_703", new CustomTask((g, c, s, t, st) => Colifero(g, c, s)));
            // Bucket of Soldiers: Deathrattle: Summon five 1/1 Soldiers with random Bonus Effects.
            Reg(103631, "TOY_814", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => BucketOfSoldiers(g, c, s)) });
            // Forgotten Animatronic: At the end of your turn, destroy a minion with less Attack than this.
            Reg(103628, "TOY_820", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        var victims = c.Opponent.BoardZone.Interactable
                            .Where(m => !m.IsDead && m.AttackDamage < self.AttackDamage).ToArray();
                        if (victims.Length == 0) return;
                        Pick(g, victims).Destroy();
                        g.DeathProcessingAndAuraUpdate();
                    })
                }
            });
            // Corridor Sleeper: Starts Dormant. After 7 minions die, awaken.
            Reg(105100, "TOY_866", card =>
            {
                card.Dormant = new DormantDefinition(new SelfCondition(SevenMinionsDied));
                card.Power = new Power();
            });
            // Cosplay Contestant: After your opponent plays a minion, transform into a 3/4 copy of it.
            Reg(105481, "TOY_878", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new CustomTask((g, c, s, t, st) => CosplayTransform(g, c, s))
                }
            });
            // Workshop Janitor: Battlecry: If you control a location, draw 2 cards.
            P(105489, "TOY_891", new CustomTask((g, c, s, t, st) =>
            {
                if (!c.BoardZone.Any(m => m.Card.Type == CardType.LOCATION && !m.IsDead)) return;
                Generic.Draw(c);
                Generic.Draw(c);
            }));
            // Nesting Golem: Deathrattle: Resummon this with -1/-1.
            Reg(105490, "TOY_893", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => NestingGolem(g, c, s)) });
            // Origami Frog: Rush (data). Battlecry: Swap Attack with another minion.
            TE(105491, "TOY_894", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is Minion target) || target.IsDead || !(s is Minion self)) return;
                int a = self.AttackDamage, b = target.AttackDamage;
                self.AttackDamage = b; target.AttackDamage = a;
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_NONSELF_TARGET);
            // Origami Crane: Taunt (data). Battlecry: Swap Health with another minion.
            TE(105493, "TOY_895", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is Minion target) || target.IsDead || !(s is Minion self)) return;
                int a = self.Health, b = target.Health;
                self.Health = b; target.Health = a;
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_NONSELF_TARGET);
            // Origami Dragon: Divine Shield, Lifesteal (data). Battlecry: Swap stats with another minion.
            TE(105494, "TOY_896", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is Minion target) || target.IsDead || !(s is Minion self)) return;
                int a = self.AttackDamage, ah = self.Health, b = target.AttackDamage, bh = target.Health;
                self.AttackDamage = b; self.Health = bh; target.AttackDamage = a; target.Health = ah;
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_NONSELF_TARGET);
            // Floppy Hydra: Deathrattle: Shuffle a copy of this into your deck with permanently doubled Attack and Health.
            Reg(105495, "TOY_897", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => FloppyHydra(g, c, s)) });
            // Botface: Taunt (data). After this takes damage, get two random Minis (approx: two random 1-Cost minions).
            Reg(102405, "TOY_906", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p is Minion m && !m.IsDead),
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.Cost == 1);
                        GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.Cost == 1);
                    })
                }
            });
            // Safety Goggles: Gain 6 Armor. Costs (0) if you don't have any Armor.
            Reg(102407, "TOY_907", card =>
            {
                card.Power = new Power { PowerTask = new ArmorTask(6) };
                card.Power.Aura = new AdaptiveCostEffect(p => p.Controller.Hero.Armor == 0 ? -(p.Card.Cost) : 0);
            });
            // Fireworker: Deathrattle: Summon two 1/1 Boom Bots.
            Reg(102408, "TOY_908", card => card.Power = new Power
            { DeathrattleTask = new SummonTask(BoomBot, 2) });
            // Rumble Enthusiast: After you play the left- or right-most card in hand, deal 1 damage to a random enemy.
            Reg(106092, "TOY_943", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) => RumbleEnthusiast(g, c, s))
                }
            });
            // Joymancer Jepetto: Battlecry: Get copies of every 1-Attack or 1-Health minion you've played this game.
            P(106697, "TOY_960", new CustomTask((g, c, s, t, st) => JoymancerJepetto(g, c, s)));

            // ==================== Mage ====================

            // Hidden Objects: Discover a Secret. Set its Cost to (1).
            P(102449, "TOY_037", new DiscoverTask(DiscoverType.SECRET, afterDiscoverTask:
                new CustomTask((g, c, s, t, st) => { if (t is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SET, 1); })));
            // Triplewick Trickster: Battlecry: Deal 2 damage to a random enemy, three times.
            P(103266, "TOY_370", new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < 3; i++) DamageRandomEnemy(g, c, s, 2);
            }));
            // Manufacturing Error: Draw 3 cards. If your deck has no minions, they cost (3) less.
            P(103269, "TOY_371", new CustomTask((g, c, s, t, st) =>
            {
                bool noMinions = !c.DeckZone.OfType<Minion>().Any();
                for (int i = 0; i < 3; i++)
                {
                    var drawn = Generic.Draw(c);
                    if (noMinions && drawn != null && drawn.Zone == c.HandZone)
                        CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, 3);
                }
            }));
            // Yogg in the Box: Cast 5 random spells. If your deck has no minions, the spells cast cost (5) or more.
            P(103270, "TOY_372", new CustomTask((g, c, s, t, st) =>
            {
                bool noMinions = !c.DeckZone.OfType<Minion>().Any();
                Func<Card, bool> cond = noMinions
                    ? (x => x.Type == CardType.SPELL && x.Cost >= 5)
                    : (x => x.Type == CardType.SPELL);
                for (int i = 0; i < 5; i++)
                    new CastRandomSpellTask(cond).Process(g, c, s, null, new TaskStack());
            }));
            // Puzzlemaster Khadgar: Battlecry: Equip a 0/6 Wisdomball that casts helpful Mage spells.
            P(108515, "TOY_373", new WeaponTask("TOY_373t"));
            // Spot the Difference: Discover a 3-Cost minion to summon. If your deck has no minions, repeat this.
            P(103347, "TOY_374", new CustomTask((g, c, s, t, st) =>
            {
                int repeat = c.DeckZone.OfType<Minion>().Any() ? 1 : 2;
                new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.COST, RelaSign.EQ, 3),
                    choiceAction: ChoiceAction.SUMMON, repeat: repeat).Process(g, c, s, null, new TaskStack());
            }));
            // Sleet Skater: Miniaturize. Battlecry: Freeze an enemy minion. Gain Armor equal to its Attack.
            Reg(103348, "TOY_375", card =>
            {
                card.SetPlayRequirements(Req(PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET));
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, st) =>
                    {
                        Miniaturize(g, c, s, "TOY_375t");
                        SleetSkaterBattlecry(g, c, s, t);
                    })
                };
            });
            // Watercolor Artist: Battlecry: Draw a Frost spell. At the start of your turns, reduce its Cost by (1).
            Reg(103350, "TOY_376", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => DrawFirst(g, c, x => x.Type == CardType.SPELL && x[GameTag.SPELL_SCHOOL] == 3)),
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        var pick = c.HandZone.OfType<IPlayable>().FirstOrDefault(x => x.Card.Type == CardType.SPELL && x.Card[GameTag.SPELL_SCHOOL] == 3);
                        if (pick != null) CostRules.AddModifier((Playable)pick, EffectOperator.SUB, 1);
                    })
                }
            });
            // Frost Lich Cross-Stitch: Deal $3 damage to a character. If it dies, summon a 3/6 Water Elemental that Freezes.
            TE(103352, "TOY_377", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is ICharacter ch) || ch.IsDead) return;
                Generic.DamageCharFunc((IPlayable)s, ch, 3, true);
                g.DeathProcessingAndAuraUpdate();
                if (ch.IsDead) new SummonTask(WaterElemental).Process(g, c, s, null, new TaskStack());
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // The Galactic Projection Orb: Recast a random spell of each Cost you've cast this game (targets random here).
            P(103354, "TOY_378", new CustomTask((g, c, s, t, st) =>
            {
                var costs = c.PlayHistory.Where(e => e.SourceCard != null && e.SourceCard.Type == CardType.SPELL)
                    .Select(e => e.SourceCard.Cost).Distinct().ToArray();
                foreach (int cost in costs)
                {
                    int cc = cost;
                    new CastRandomSpellTask(x => x.Type == CardType.SPELL && x.Cost == cc)
                        .Process(g, c, s, null, new TaskStack());
                }
            }));

            // ==================== Hunter ====================

            // Painted Canvasaur: Battlecry: Give each other friendly Beast a random Bonus Effect.
            P(103143, "TOY_350", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m != s && m.Card.IsRace(Race.BEAST)).ToArray())
                    ApplyRandomBonusEffect(g, m);
            }));
            // Mystery Egg: Miniaturize. Deathrattle: Get a copy of a random Beast in your deck. It costs (3) less.
            Reg(103144, "TOY_351", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_351t")),
                DeathrattleTask = new CustomTask((g, c, s, t, st) => MysteryEggDeathrattle(g, c, s))
            });
            // Fetch!: Draw a minion. If it's a Beast, draw a spell.
            P(103146, "TOY_352", new CustomTask((g, c, s, t, st) =>
            {
                var minion = c.DeckZone.OfType<Minion>().FirstOrDefault();
                if (minion == null) return;
                bool beast = minion.Card.IsRace(Race.BEAST);
                Generic.DrawBlock(c, minion);
                if (beast) DrawFirst(g, c, x => x.Type == CardType.SPELL);
            }));
            // Patchwork Pals: Get all 3 Animal Companions. They cost (1) less.
            P(103153, "TOY_353", new CustomTask((g, c, s, t, st) =>
            {
                foreach (string id in new[] { "NEW1_032", "NEW1_033", "NEW1_034" })
                {
                    var e = GiveCard(g, c, s, Cards.FromId(id));
                    if (e != null) Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_353e"), (IPlayable)s, e);
                }
            }));
            // R.C. Rampage: Summon six 1/1 Hounds. Any that can't fit give the others +1/+1.
            P(103154, "TOY_354", new CustomTask((g, c, s, t, st) => RcRampage(g, c, s)));
            // Hemet, Foam Marksman: After a friendly Beast dies, get a random Legendary Beast from the past. It costs (2) less.
            Reg(103156, "TOY_355", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.MINIONS,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.BEAST)),
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        var e = GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.IsRace(Race.BEAST) && x.Rarity == Rarity.LEGENDARY);
                        if (e != null) CostRules.AddModifier((Playable)e, EffectOperator.SUB, 2);
                    })
                }
            });
            // Toyrannosaurus: Rush, Deathrattle: Deal 7 damage to a random enemy.
            Reg(103162, "TOY_356", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => DamageRandomEnemy(g, c, s, 7)) });
            // King Plush: Charge, Battlecry: Return all minions with less Attack than this to their owner's decks.
            P(103166, "TOY_357", new CustomTask((g, c, s, t, st) =>
            {
                int atk = (s as Minion)?.AttackDamage ?? 0;
                foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).Where(m => !m.IsDead && m.Id != s.Id && m.AttackDamage < atk).ToArray())
                    Generic.ShuffleIntoDeck(m.Controller, s, m);
            }));
            // Remote Control (weapon): After your hero attacks, summon a 1/1 Hound.
            Reg(103167, "TOY_358", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new SummonTask("TOY_358t")
                }
            });
            // Jungle Gym (location): Deal 1 damage to a random enemy. Repeat for each friendly Beast.
            Reg(103186, "TOY_359", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, st) =>
                    {
                        int hits = 1 + c.BoardZone.Count(m => !m.IsDead && m.Card.IsRace(Race.BEAST));
                        for (int i = 0; i < hits; i++) DamageRandomEnemy(g, c, s, 1);
                    })
                }
            });

            // ==================== Priest ====================

            // Clay Matriarch: Miniaturize. Taunt. Deathrattle: Summon a 4/4 Whelp with Elusive.
            Reg(103491, "TOY_380", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_380t")),
                DeathrattleTask = new SummonTask("TOY_380t2")
            });
            // Papercraft Angel: Your Hero Power costs (0).
            Reg(103492, "TOY_381", card => card.Power = new Power
            { Aura = new ConditionalHeroPowerCostAura(maxHandCount: 10, cost: 0) });
            // Careless Crafter: Deathrattle: Get two 0-Cost Bandages that restore 3 Health.
            Reg(103493, "TOY_382", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var e = GiveCard(g, c, s, Cards.FromId("TOY_382t"));
                        if (e != null) CostRules.AddModifier((Playable)e, EffectOperator.SET, 0);
                    }
                })
            });
            // Raza the Resealed: Battlecry: Shuffle copies of 5 random friendly minions that died this game into your deck. They cost (0).
            P(103494, "TOY_383", new CustomTask((g, c, s, t, st) =>
            {
                var dead = c.GraveyardZone.OfType<Minion>().GroupBy(m => m.Card.Id).Select(grp => grp.First()).ToArray();
                if (dead.Length == 0) return;
                var picks = dead.OrderBy(_ => g.Random.Next()).Take(5).ToArray();
                foreach (var m in picks)
                {
                    if (c.DeckZone.IsFull) break;
                    var e = Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    c.DeckZone.Add(e);
                    CostRules.AddModifier((Playable)e, EffectOperator.SET, 0);
                }
                if (picks.Length > 1) g.OnRandomHappened(true);
            }));
            // Purifying Power: Silence all friendly minions, then give them +1/+2.
            P(108518, "TOY_384", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                {
                    m.IsSilenced = true;
                    new Effect(GameTag.ATK, EffectOperator.ADD, 1).ApplyTo(m);
                    new Effect(GameTag.HEALTH, EffectOperator.ADD, 2).ApplyTo(m);
                }
                g.DeathProcessingAndAuraUpdate();
            }));
            // Timewinder Zarimi: Battlecry: Once per game, if you've played 8 other Dragons, take an extra turn.
            P(103529, "TOY_385", new CustomTask((g, c, s, t, st) =>
            {
                if (c[ZarimiUsed] != 0) return;
                int dragons = c.PlayHistory.Count(e => e.SourceCard != null && e.SourceCard.IsRace(Race.DRAGON));
                if (dragons < 8) return;
                c[ZarimiUsed] = 1;
                new ExtraTurnEffectTask().Process(g, c, s, null, new TaskStack());
            }));
            // Scale Replica: Draw your lowest and highest Cost Dragon.
            P(103531, "TOY_387", new CustomTask((g, c, s, t, st) => ScaleReplica(g, c)));
            // Chalk Artist: Battlecry: Draw a minion. Transform it into a random Legendary one (keeping its original stats and Cost here: same-Cost Legendary).
            P(103566, "TOY_388", new CustomTask((g, c, s, t, st) => ChalkArtist(g, c, s)));
            // Fly Off the Shelves: Deal $1 damage to all enemy minions. Repeat for each Dragon you're holding.
            P(109662, "TOY_714", new CustomTask((g, c, s, t, st) =>
            {
                int hits = 1 + c.HandZone.Count(p => p.Card.IsRace(Race.DRAGON));
                for (int i = 0; i < hits; i++)
                {
                    foreach (var m in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                        Generic.DamageCharFunc((IPlayable)s, m, 1, true);
                    g.DeathProcessingAndAuraUpdate();
                }
            }));
            // Repackage: Stuff all minions into a 2-Cost Box, then shuffle it into the opponent's deck.
            P(105472, "TOY_879", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).ToArray())
                    if (!m.IsDead) m.Destroy();
                g.DeathProcessingAndAuraUpdate();
                if (!c.Opponent.DeckZone.IsFull)
                {
                    var box = Entity.FromCard(c.Opponent, Cards.FromId("TOY_879t"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    c.Opponent.DeckZone.Add(box);
                }
            }));

            // ==================== Shaman ====================

            // Incredible Value: Discover a 4-Cost minion. Set its Attack and Health to 7.
            P(102463, "TOY_046", new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.COST, RelaSign.EQ, 4),
                afterDiscoverTask: new CustomTask((g, c, s, t, st) =>
                { if (t is IPlayable pl) Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_046e"), (IPlayable)s, pl); })));
            // Baking Soda Volcano: Lifesteal. Deal $10 damage randomly split among all minions. Overload: (1).
            P(103079, "TOY_500", new CustomTask((g, c, s, t, st) =>
                SplitHits.Inline(g, c, s, 10, new DamageTask(1, EntityType.ALLMINIONS, true), deathProcessing: true)));
            // Shudderblock: Miniaturize. Battlecry: next Battlecry triggers 3 times, can't damage the enemy hero (rider not modelled).
            Reg(103080, "TOY_501", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_501t")) });
            // Shining Sentinel: Taunt, Elusive (data). Battlecry: Summon a copy of this.
            P(103119, "TOY_503", new SummonTask("TOY_503"));
            // Hagatha the Fabled: Battlecry: Draw 2 spells that cost (5) or more (Slime transformation dropped).
            P(103124, "TOY_504", new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var pick = c.DeckZone.OfType<Spell>().FirstOrDefault(x => x.Cost >= 5);
                    if (pick != null) Generic.DrawBlock(c, pick);
                }
            }));
            // Once Upon a Time...: Summon a random 3-Cost Beast, Dragon, Elemental, and Murloc.
            P(103330, "TOY_506", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var race in new[] { Race.BEAST, Race.DRAGON, Race.ELEMENTAL, Race.MURLOC })
                    SummonRandomRaceCost(g, c, s, 3, race);
            }));
            // Fairy Tale Forest (location): Draw a Battlecry minion. It costs (1) less.
            Reg(103332, "TOY_507", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, st) =>
                    {
                        var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card[GameTag.BATTLECRY] == 1);
                        if (pick != null)
                        {
                            var drawn = Generic.DrawBlock(c, pick);
                            if (drawn != null) CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, 1);
                        }
                    })
                }
            });
            // Pop-Up Book: Deal $2 damage. Summon two 0/1 Frogs with Taunt.
            TE(103336, "TOY_508", new CustomTask((g, c, s, t, st) =>
            {
                if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 2, true);
                g.DeathProcessingAndAuraUpdate();
                new SummonTask(Frog, 2).Process(g, c, s, null, new TaskStack());
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Sand Art Elemental: Miniaturize. Battlecry: Give your hero +1 Attack and Windfury this turn.
            Reg(103379, "TOY_513", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => { Miniaturize(g, c, s, "TOY_513t"); SandArtBattlecry(g, c, s); })
            });
            // Wish Upon a Star: Give +2/+3 to all minions in your hand, deck, and battlefield.
            P(105473, "TOY_877", new CustomTask((g, c, s, t, st) =>
            {
                var all = c.HandZone.OfType<Minion>().Concat(c.DeckZone.OfType<Minion>()).Concat(c.BoardZone.Interactable)
                    .Where(m => !m.IsDead).ToArray();
                foreach (var m in all) Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_877e1"), (IPlayable)s, m);
            }));

            // ==================== Rogue ====================

            // Toy Boat: After you summon a Pirate, draw a card.
            Reg(103164, "TOY_505", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Minion m && m.IsRace(Race.PIRATE) && m != p),
                    SingleTask = new DrawTask()
                }
            });
            // Dig for Treasure: Draw a minion. If it's a Pirate, get a Coin.
            P(103341, "TOY_510", new CustomTask((g, c, s, t, st) =>
            {
                var minion = c.DeckZone.OfType<Minion>().FirstOrDefault();
                if (minion == null) return;
                bool pirate = minion.Card.IsRace(Race.PIRATE);
                Generic.DrawBlock(c, minion);
                if (pirate) AddToHand(g, c, s, Coin);
            }));
            // Shoplifter Goldbeard: After you summon a Pirate, summon a copy of it that attacks a random enemy, then dies.
            Reg(103343, "TOY_511", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Minion m
                        && m.IsRace(Race.PIRATE) && m.Id != p.Id && m[GameTag.DISPLAYED_CREATOR] != p.Id),
                    SingleTask = new CustomTask((g, c, s, t, st) => ShoplifterCopy(g, c, s))
                }
            });
            // The Crystal Cove (location): The next minion you summon this turn has its stats set to 4/4.
            Reg(103346, "TOY_512", card =>
            {
                card.Power = new Power
                {
                    LocationActivation = new LocationActivation
                    {
                        Target = LocationTargetKind.None,
                        Task = new CustomTask((g, c, s, t, st) => c[CoveArmed] = 1)
                    },
                    Trigger = new Trigger(TriggerType.SUMMON)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, st) =>
                        {
                            if (c[CoveArmed] == 0) return;
                            if (g.CurrentEventData?.EventSource is Minion m && !m.IsDead && m.Id != s.Id)
                            {
                                Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_512e"), (IPlayable)s, m);
                                c[CoveArmed] = 0;
                            }
                        })
                    }
                };
            });
            // Thistle Tea Set: Discover a spell from another class. Get a copy of it.
            P(103433, "TOY_514", new DiscoverTask(CardType.SPELL, CardClass.ANOTHER_CLASS,
                afterDiscoverTask: new CustomTask((g, c, s, t, st) =>
                {
                    if (t is IPlayable pl && !c.HandZone.IsFull)
                        Generic.Copy(c, s, pl, Zone.HAND);
                })));
            // Sonya Waterdancer: After you play a 1-Cost minion, get a copy of it that costs (0).
            Reg(103434, "TOY_515", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (g.CurrentEventData?.EventSource is Minion m && m.Card.Cost == 1 && !c.HandZone.IsFull)
                        {
                            var copy = Generic.Copy(c, s, m, Zone.HAND);
                            if (copy != null) CostRules.AddModifier((Playable)copy, EffectOperator.SET, 0);
                        }
                    })
                }
            });
            // Bargain Bin Buccaneer: Rush (data). Combo: Summon a copy of this.
            Reg(103488, "TOY_516", card => card.Power = new Power
            { ComboTask = new SummonTask("TOY_516") });
            // Everything Must Go!: Summon two random 4-Cost minions. Costs (1) less for each card you've drawn this turn.
            Reg(104864, "TOY_519", card =>
            {
                card.Power = new Power
                { PowerTask = new CustomTask((g, c, s, t, st) => SummonRandomCost(g, c, s, 4, 2)) };
                card.Power.Aura = new AdaptiveCostEffect(p => -p.Controller.NumCardsDrawnThisTurn);
            });
            // Sandbox Scoundrel: Miniaturize. Battlecry: Your next card this turn costs (2) less.
            Reg(103603, "TOY_521", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    Miniaturize(g, c, s, "TOY_521t1");
                    CostRules.AddNextCardRule(c, reduction: 2);
                })
            });
            // Watercannon (weapon): After your hero attacks, summon a 1/1 Pirate that attacks a random enemy.
            Reg(103627, "TOY_522", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, st) => WatercannonSummon(g, c, s))
                }
            });

            // ==================== Warlock ====================

            // Game Master Nemsy: Battlecry: Draw a Demon. (Swap-places deathrattle dropped.)
            P(104852, "TOY_524", new CustomTask((g, c, s, t, st) => DrawFirst(g, c, x => x.Type == CardType.MINION && x.IsRace(Race.DEMON))));
            // Malefic Rook: Battlecry: Attack YOUR hero.
            P(104860, "TOY_526", new CustomTask((g, c, s, t, st) =>
            {
                if (!(s is Minion self) || self.IsDead) return;
                Generic.DamageCharFunc((IPlayable)s, c.Hero, self.AttackDamage, false);
            }));
            // Cursed Campaign: Give a friendly minion "Deathrattle: Summon two copies of this minion that are Dormant for 2 turns."
            TE(104862, "TOY_527", new AddEnchantmentTask("TOY_527e", EntityType.TARGET),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);
            // Wheel of DEATH!!!: Destroy your deck. In 5 turns, destroy the enemy hero.
            P(104938, "TOY_529", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var card in c.DeckZone.ToArray()) c.GraveyardZone.Add(c.DeckZone.Remove(card));
                Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_529e1"), (IPlayable)s, c.Hero);
                c.Hero[(GameTag)31710] = 5;
            }));
            // Table Flip: Deal $3 damage to all enemy minions. Costs (1) less for each other card in your hand.
            Reg(105097, "TOY_883", card =>
            {
                card.Power = new Power { PowerTask = new DamageTask(3, EntityType.OP_MINIONS, true) };
                card.Power.Aura = new AdaptiveCostEffect(p => -Math.Max(0, p.Controller.HandZone.Count - 1));
            });
            // Crane Game: Summon copies of two Demons in your deck.
            P(105098, "TOY_884", new CustomTask((g, c, s, t, st) =>
            {
                var demons = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DEMON)).ToArray();
                if (demons.Length > 1) g.OnRandomHappened(true);
                foreach (var demon in demons.OrderBy(_ => g.Random.Next()).Take(2).ToArray())
                {
                    if (c.BoardZone.IsFull) break;
                    var copy = (Minion)Entity.FromCard(c, demon.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                }
            }));
            // Endgame: Resurrect your last Demon that died.
            P(106652, "TOY_886", new CustomTask((g, c, s, t, st) =>
            {
                var demon = c.GraveyardZone.OfType<Minion>().LastOrDefault(m => m.Card.IsRace(Race.DEMON));
                if (demon == null || c.BoardZone.IsFull) return;
                var copy = (Minion)Entity.FromCard(c, demon.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
            }));
            // Wretched Queen: Taunt. Deathrattle: Summon two 4/6 Knights with Taunt.
            Reg(104854, "TOY_914", card => card.Power = new Power { DeathrattleTask = new SummonTask("TOY_914t", 2) });
            // Tabletop Roleplayer: Miniaturize. Battlecry: Give a friendly Demon +2 Attack and Immune this turn.
            Reg(104855, "TOY_915", card =>
            {
                card.SetPlayRequirements(Req(PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET));
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, st) => { Miniaturize(g, c, s, "TOY_915t"); TabletopBattlecry(g, c, s, t); })
                };
            });
            // Sketch Artist: Battlecry: Draw a Shadow spell. Get a Temporary copy of it.
            P(104858, "TOY_916", new CustomTask((g, c, s, t, st) =>
            {
                var pick = c.DeckZone.OfType<Spell>().FirstOrDefault(x => x.Card[GameTag.SPELL_SCHOOL] == 6);
                if (pick == null) return;
                var drawn = Generic.DrawBlock(c, pick);
                if (drawn != null && drawn.Zone == c.HandZone && !c.HandZone.IsFull)
                {
                    var copy = GiveCard(g, c, s, drawn.Card);
                    if (copy != null) TemporaryRules.Make(copy);
                }
            }));

            // ==================== Demon Hunter ====================

            // Spirit of the Team: Stealth for 1 turn (data stealth removed at your next turn start). Your hero has +2 Attack on your turn.
            Reg(102381, "TOY_028", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HERO, Effects.Attack_N(2))
                { Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller) },
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    RemoveAfterTriggered = true,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (s is Minion self) new Effect(GameTag.STEALTH, EffectOperator.SET, 0).ApplyTo(self);
                    })
                }
            });
            // Workshop Mishap: Deal $5 damage to a minion. Excess damages both neighbors. Outcast: Gain Lifesteal.
            TE(104507, "TOY_640", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                int health = m.Health;
                int dealt = Generic.DamageCharFunc((IPlayable)s, m, 5, true);
                int excess = 5 - health;
                if (excess > 0)
                    foreach (var n in m.GetAdjacentMinions().Where(x => !x.IsDead).ToArray())
                        Generic.DamageCharFunc((IPlayable)s, n, excess, true);
                g.DeathProcessingAndAuraUpdate();
                if (Outcast((IPlayable)s) && c.Hero.Damage > 0)
                    c.Hero.Health = Math.Min(c.Hero.BaseHealth, c.Hero.Health + dealt);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Umpire's Grasp (weapon): Deathrattle: Draw a Demon and reduce its Cost by (2).
            Reg(104510, "TOY_641", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    var demon = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.DEMON));
                    if (demon == null) return;
                    var drawn = Generic.DrawBlock(c, demon);
                    if (drawn != null) CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, 2);
                })
            });
            // Ball Hog: Lifesteal. Battlecry and Deathrattle: Deal 3 damage to the lowest Health enemy.
            Reg(104511, "TOY_642", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => DamageLowestHealthEnemy(g, c, s, 3)),
                DeathrattleTask = new CustomTask((g, c, s, t, st) => DamageLowestHealthEnemy(g, c, s, 3))
            });
            // Blind Box: Get 2 random Demons. Outcast: Discover them instead.
            P(104514, "TOY_643", new CustomTask((g, c, s, t, st) =>
            {
                if (Outcast((IPlayable)s))
                    new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.DEMON), repeat: 2)
                        .Process(g, c, s, null, new TaskStack());
                else
                {
                    GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.IsRace(Race.DEMON));
                    GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.IsRace(Race.DEMON));
                }
            }));
            // Red Card: Make a minion go Dormant for 2 turns.
            TE(104515, "TOY_644", new CustomTask((g, c, s, t, st) =>
            {
                if (t is Minion m && !m.IsDead) DormantRules.Make(m, 2, null, (IEntity)s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Lesser Opal Spellstone: Draw 1 card.
            P(104518, "TOY_645", new DrawTask());
            // Magtheridon, Unreleased: Dormant for 2 turns. While Dormant, deal 3 damage to all enemies at the end of your turn.
            Reg(104521, "TOY_647", card =>
            {
                card.Dormant = new DormantDefinition(2, null);
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = new SelfCondition(p => p is Minion m && m.IsDormant),
                        SingleTask = new DamageTask(3, EntityType.ENEMIES, false)
                    }
                };
            });
            // Window Shopper: Miniaturize. Battlecry: Discover a Demon. Set its stats and Cost to this minion's (Cost set here).
            Reg(104652, "TOY_652", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => { Miniaturize(g, c, s, "TOY_652t"); WindowShopperBattlecry(g, c, s); })
            });
            // Ci'Cigi: Battlecry, Outcast, and Deathrattle: Get a random first-edition Demon Hunter card.
            Reg(103169, "TOY_913", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    GiveRandom(g, c, s, x => x.Class == CardClass.DEMONHUNTER);
                    if (Outcast((IPlayable)s)) GiveRandom(g, c, s, x => x.Class == CardClass.DEMONHUNTER);
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, st) => GiveRandom(g, c, s, x => x.Class == CardClass.DEMONHUNTER))
            });

            // ==================== Warrior ====================

            // Chemical Spill: Summon the highest Cost minion from your hand, then deal $5 damage to it.
            P(103439, "TOY_602", new CustomTask((g, c, s, t, st) =>
            {
                var pick = c.HandZone.OfType<Minion>().OrderByDescending(m => m.Card.Cost).FirstOrDefault();
                if (pick == null || c.BoardZone.IsFull) return;
                c.HandZone.Remove(pick);
                Generic.SummonBlock(g, pick, -1, s);
                if (!pick.IsDead) Generic.DamageCharFunc((IPlayable)s, pick, 5, false);
                g.DeathProcessingAndAuraUpdate();
            }));
            // Wreck'em and Deck'em: Choose a friendly Mech. Summon a copy of it that attacks a random enemy, then dies.
            TE(103440, "TOY_603", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is Minion mech) || mech.IsDead || c.BoardZone.IsFull) return;
                var copy = (Minion)Entity.FromCard(c, mech.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
                if (copy.IsDead || copy.Zone != c.BoardZone) return;
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                    .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                if (enemies.Length > 0) BlackTemple.BlackTempleCards.ForceAttack(g, copy, Pick(g, enemies));
                g.DeathProcessingAndAuraUpdate();
                if (!copy.IsDead) copy.Destroy();
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);
            // Boom Wrench (weapon): Miniaturize. Deathrattle: Trigger the Deathrattle of a random friendly Mech.
            Reg(103444, "TOY_604", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_604t")),
                DeathrattleTask = new CustomTask((g, c, s, t, st) => BoomWrenchDeathrattle(g, c, s))
            });
            // Quality Assurance: Draw 2 Taunt minions.
            P(103441, "TOY_605", new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.Tags.ContainsKey(GameTag.TAUNT));
                    if (pick == null) break;
                    Generic.DrawBlock(c, pick);
                }
            }));
            // Testing Dummy: Taunt. Deathrattle: Deal 8 damage randomly split among all enemy minions.
            Reg(103442, "TOY_606", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                    SplitHits.Inline(g, c, s, 8, new DamageTask(1, EntityType.OP_MINIONS, false), deathProcessing: true))
            });
            // Inventor Boom: Battlecry: Resurrect two different friendly Mechs that cost (5) or more. They attack random enemies.
            P(103443, "TOY_607", new CustomTask((g, c, s, t, st) =>
            {
                var mechs = c.GraveyardZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.MECHANICAL) && m.Card.Cost >= 5)
                    .GroupBy(m => m.Card.Id).Select(grp => grp.First()).ToArray();
                if (mechs.Length > 1) g.OnRandomHappened(true);
                foreach (var mech in mechs.OrderBy(_ => g.Random.Next()).Take(2).ToArray())
                {
                    if (c.BoardZone.IsFull) break;
                    var copy = (Minion)Entity.FromCard(c, mech.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                    if (copy.IsDead || copy.Zone != c.BoardZone) continue;
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                    if (enemies.Length > 0) BlackTemple.BlackTempleCards.ForceAttack(g, copy, Pick(g, enemies));
                    g.DeathProcessingAndAuraUpdate();
                }
            }));
            // Lab Patron: Whenever you gain Armor, summon another Lab Patron (once per turn).
            Reg(103448, "TOY_651", card =>
            {
                card.Power = new Power
                {
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.ARMOR)
                        {
                            TriggerSource = TriggerSource.FRIENDLY,
                            Condition = new SelfCondition(p => p[(GameTag)31711] == 0),
                            SingleTask = new CustomTask((g, c, s, t, st) =>
                            {
                                if (!(s is Minion self) || self.IsDead) return;
                                self[(GameTag)31711] = 1;
                                new SummonTask("TOY_651").Process(g, c, s, null, new TaskStack());
                            })
                        },
                        new Trigger(TriggerType.TURN_START)
                        {
                            TriggerSource = TriggerSource.FRIENDLY,
                            SingleTask = new CustomTask((g, c, s, t, st) => { if (s is Playable pl) pl[(GameTag)31711] = 0; })
                        })
                };
            });

            // ==================== Death Knight ====================

            // Rambunctious Stuffy: Rush (data). After you cast a Frost spell, gain Reborn.
            Reg(104987, "TOY_821", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (g.CurrentEventData?.EventSource?.Card?[GameTag.SPELL_SCHOOL] == 3 && s is Minion m && !m.IsDead)
                            new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(m);
                    })
                }
            });
            // Silk Stitching: Choose a friendly minion. Discover a spell that costs (4) or less for it to cast when it dies.
            TE(104632, "TOY_822", new CustomTask((g, c, s, t, st) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_822e"), (IPlayable)s, m);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);
            // Rainbow Seamstress: Battlecry: If your deck started with a Blood, Frost, or Unholy card, gain Lifesteal, Reborn, or Rush.
            P(104633, "TOY_823", new CustomTask((g, c, s, t, st) => RainbowSeamstress(g, c, s)));
            // Darkthorn Quilter: At the end of your turn, deal this minion's Attack damage randomly split among enemies.
            Reg(104634, "TOY_824", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        SplitHits.Inline(g, c, s, self.AttackDamage, new DamageTask(1, EntityType.ENEMIES, false), deathProcessing: true);
                    })
                }
            });
            // Lesser Spinel Spellstone: Give Undead in your hand +1/+1.
            P(105355, "TOY_825", new CustomTask((g, c, s, t, st) => BuffUndeadInHand(g, c, s, "TOY_825e")));
            // Threads of Despair: Give all minions "Deathrattle: Deal 1 damage to all minions."
            P(104635, "TOY_826", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).Where(m => !m.IsDead).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_826e"), (IPlayable)s, m);
            }));
            // Shambling Zombietank: Taunt. Battlecry: Spend 5 Corpses to summon a copy of this.
            P(104636, "TOY_827", new CustomTask((g, c, s, t, st) =>
            {
                if (CorpseRules.Available(c) < 5 || !CorpseRules.TrySpend(c, 5, s)) return;
                new SummonTask("TOY_827").Process(g, c, s, null, new TaskStack());
            }));
            // Amateur Puppeteer: Miniaturize, Taunt. Deathrattle: Give Undead in your hand +2/+2.
            Reg(104694, "TOY_828", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_828t")),
                DeathrattleTask = new CustomTask((g, c, s, t, st) => BuffUndeadInHand(g, c, s, "TOY_828e4"))
            });
            // The Headless Horseman (hero): Battlecry: Destroy the enemy minion with the most Attack. Shuffle my Head into your deck.
            Reg(104637, "TOY_829", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    var victim = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead)
                        .OrderByDescending(m => m.AttackDamage).FirstOrDefault();
                    if (victim != null) { victim.Destroy(); g.DeathProcessingAndAuraUpdate(); }
                    new AddCardTo("TOY_829t", EntityType.DECK).Process(g, c, s, null, new TaskStack());
                })
            });
            // Dr. Stitchensew: Battlecry: Discover a 5, 3, and 1-Cost minion to stitch to this. Deathrattle: Summon the 5-Cost minion.
            Reg(104641, "TOY_830", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    // Stitch a random 5-Cost minion (the one the Deathrattle will summon).
                    new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.COST, RelaSign.EQ, 5)).Process(g, c, s, null, new TaskStack());
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, st) => SummonRandomCost(g, c, s, 5, 1))
            });

            // ==================== Druid ====================

            // Sparkling Phial: Deal $2 damage. Your next card this turn costs that much less.
            TE(104575, "TOY_800", new CustomTask((g, c, s, t, st) =>
            {
                if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 2, true);
                g.DeathProcessingAndAuraUpdate();
                CostRules.AddNextCardRule(c, reduction: 2);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Chia Drake: Miniaturize. Choose One - Gain Spell Damage +1; or Draw a spell.
            ChooseOneOptions.Overrides["TOY_801"] = new[] { "TOY_801a", "TOY_801b" };
            Reg(104583, "TOY_801", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_801t"))
            });
            // Wind-Up Sapling: Tradeable. Battlecry: Refresh 1 Mana Crystal.
            P(104594, "TOY_802", new CustomTask((g, c, s, t, st) => c.UsedMana = Math.Max(0, c.UsedMana - 1)));
            // Jade Display: Deathrattle: Your Jade Displays have +1/+1 this game. Shuffle 2 of them into your deck.
            Reg(104598, "TOY_803", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    foreach (var jade in c.HandZone.Concat(c.DeckZone).OfType<Minion>()
                        .Concat(c.BoardZone.Interactable).Where(m => m.Card.Id == "TOY_803" && !m.IsDead).ToArray())
                    {
                        new Effect(GameTag.ATK, EffectOperator.ADD, 1).ApplyTo(jade);
                        new Effect(GameTag.HEALTH, EffectOperator.ADD, 1).ApplyTo(jade);
                    }
                    for (int i = 0; i < 2; i++)
                    {
                        if (c.DeckZone.IsFull) break;
                        c.DeckZone.Add(Entity.FromCard(c, Cards.FromId("TOY_803"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                    }
                })
            });
            // Woodland Wonders: Summon two 2/5 Beetles with Taunt. Costs (3) less if you have Spell Damage.
            Reg(104615, "TOY_804", card =>
            {
                card.Power = new Power { PowerTask = new SummonTask("TOY_804t", 2) };
                card.Power.Aura = new AdaptiveCostEffect(p => HasSpellDamage(p.Controller) ? -3 : 0);
            });
            // Ensmallen: Reduce the Cost and Attack of minions in your deck by (1).
            P(104617, "TOY_805", new CustomTask((g, c, s, t, st) =>
            {
                foreach (var m in c.DeckZone.OfType<Minion>().ToArray())
                {
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_805e"), (IPlayable)s, m);
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_805e2"), (IPlayable)s, m);
                }
            }));
            // Sky Mother Aviana: Battlecry: Shuffle 10 random Legendary minions into your deck. They cost (1).
            P(104618, "TOY_806", new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < 10; i++)
                {
                    if (c.DeckZone.IsFull) break;
                    var pool = RandomCardTask.GetCardList(s, CardType.MINION, rarity: Rarity.LEGENDARY, controller: c).ToArray();
                    if (pool.Length == 0) break;
                    var e = Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    c.DeckZone.Add(e);
                    CostRules.AddModifier((Playable)e, EffectOperator.SET, 1);
                }
            }));
            // Owlonius: Spell Damage +1. (Double-bonus rider dropped.)
            Plain(104619, "TOY_807");
            // Magical Dollhouse (location): Gain Spell Damage +1 this turn only.
            Reg(104596, "TOY_850", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, st) =>
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_850e"), (IPlayable)s, c.Hero))
                }
            });
            // Bottomless Toy Chest: Discover a card from your deck (draw proxy). If you have Spell Damage, copy it.
            P(104665, "TOY_851", new CustomTask((g, c, s, t, st) =>
            {
                var pick = c.DeckZone.OfType<IPlayable>().OrderBy(_ => g.Random.Next()).FirstOrDefault();
                if (pick == null) return;
                bool copy = HasSpellDamage(c);
                var drawn = Generic.DrawBlock(c, pick);
                if (copy && drawn != null && drawn.Zone == c.HandZone && !c.HandZone.IsFull)
                    GiveCard(g, c, s, drawn.Card);
            }));

            // ==================== Paladin ====================

            // Flash Sale: Summon a 1/2 Mech with Divine Shield and Taunt. Give your minions +1/+2.
            P(105822, "TOY_716", new CustomTask((g, c, s, t, st) =>
            {
                new SummonTask(AnnoyOTron).Process(g, c, s, null, new TaskStack());
                foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_716e"), (IPlayable)s, m);
            }));
            // Crafter's Aura: At the end of your turn, summon a random 6-Cost minion. (Duration approximated: permanent while hero lives.)
            Reg(103629, "TOY_808", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) => SummonRandomCost(g, c, s, 6, 1))
                }
            });
            // Cardboard Golem: Battlecry: Increase the duration of Auras in your hand, deck, and battlefield by 1. (Auras not modelled.)
            Plain(103630, "TOY_809");
            // Painter's Virtue (weapon): Lifesteal. After your hero attacks, give minions in your hand +1/+1.
            Reg(103632, "TOY_810", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        foreach (var m in c.HandZone.OfType<Minion>().ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_810e"), (IPlayable)s, m);
                    })
                }
            });
            // Tigress Plushy: Miniaturize. Rush, Lifesteal, Divine Shield (data).
            Reg(103633, "TOY_811", card => card.Power = new Power
            { PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_811t")) });
            // Pipsi Painthoof: Deathrattle: Summon a random Divine Shield, Rush, and Taunt minion from your deck.
            Reg(103634, "TOY_812", card => card.Power = new Power
            { DeathrattleTask = new CustomTask((g, c, s, t, st) => PipsiPainthoof(g, c, s)) });
            // Toy Captain Tarim: Miniaturize. Taunt. Battlecry: Set a minion's Attack and Health to this minion's.
            Reg(103635, "TOY_813", card =>
            {
                card.SetPlayRequirements(Req(PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, st) => { Miniaturize(g, c, s, "TOY_813t"); ToyCaptainBattlecry(g, c, s, t); })
                };
            });
            // Wind-Up Enforcer: Tradeable. Battlecry: Summon 1 copy of this minion. (Trade upgrade not tracked.)
            P(104796, "TOY_880", new SummonTask("TOY_880"));
            // Fancy Packaging: Give a minion with Divine Shield +2/+3.
            TE(104869, "TOY_881", new CustomTask((g, c, s, t, st) =>
            {
                if (t is Minion m && !m.IsDead && m.HasDivineShield)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_881e"), (IPlayable)s, m);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Trinket Artist: Battlecry: Draw a Divine Shield minion and an Aura (drawn as a spell here).
            P(104870, "TOY_882", new CustomTask((g, c, s, t, st) =>
            {
                var ds = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.Tags.ContainsKey(GameTag.DIVINE_SHIELD));
                if (ds != null) Generic.DrawBlock(c, ds);
                DrawFirst(g, c, x => x.Type == CardType.SPELL);
            }));

            // Factory Assemblybot: Miniaturize. At the end of your turn, summon a 6/7 Bot that attacks a random enemy.
            Reg(103431, "TOY_601", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => Miniaturize(g, c, s, "TOY_601t")),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) => AssemblybotEndTurn(g, c, s))
                }
            });
            // Flame Wreathed: the stat enchant for Incredible Value.
            Reg(111669, "TOY_046e", card => card.Power = new Power { Enchant = new Enchant(Effects.SetAttackHealth(7)) });

        }

        // ===================== shared helpers =====================

        private static void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static T Pick<T>(Game g, IReadOnlyList<T> options)
        {
            if (options.Count > 1) g.OnRandomHappened(true);
            return options.Count == 1 ? options[0] : options[g.Random.Next(options.Count)];
        }

        private static IPlayable GiveCard(Game g, Controller c, IEntity source, Card card)
        {
            if (card == null || c.HandZone.IsFull) return null;
            var e = Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.AddHandPhase(c, e);
            return e;
        }

        private static void AddToHand(Game g, Controller c, IEntity source, string id) => GiveCard(g, c, source, Cards.FromId(id));

        private static IPlayable GiveRandom(Game g, Controller c, IEntity source, Func<Card, bool> predicate)
        {
            if (c.HandZone.IsFull) return null;
            var pool = RandomCardTask.GetCardList(source, controller: c).Where(predicate).ToArray();
            if (pool.Length == 0) return null;
            return GiveCard(g, c, source, Pick(g, pool));
        }

        private static void Miniaturize(Game g, Controller c, IEntity source, string tokenId)
        {
            if (c.HandZone.IsFull) return;
            var e = Entity.FromCard(c, Cards.FromId(tokenId), new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.AddHandPhase(c, e);
        }

        private static void SummonRandomCost(Game g, Controller c, IEntity source, int cost, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (c.BoardZone.IsFull) break;
                var pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c).Where(x => x.Cost == cost).ToArray();
                if (pool.Length == 0) break;
                new SummonTask(Pick(g, pool).Id).Process(g, c, source, null, new TaskStack());
            }
        }

        private static void SummonRandomRaceCost(Game g, Controller c, IEntity source, int cost, Race race)
        {
            if (c.BoardZone.IsFull) return;
            var pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c)
                .Where(x => x.Cost == cost && x.IsRace(race)).ToArray();
            if (pool.Length == 0) return;
            new SummonTask(Pick(g, pool).Id).Process(g, c, source, null, new TaskStack());
        }

        private static void DamageRandomEnemy(Game g, Controller c, IEntity source, int amount)
        {
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
            if (targets.Length == 0) return;
            Generic.DamageCharFunc((IPlayable)source, Pick(g, targets), amount, false);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void DamageLowestHealthEnemy(Game g, Controller c, IEntity source, int amount)
        {
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead)
                .OrderBy(x => x.Health).ToArray();
            if (targets.Length == 0) return;
            Generic.DamageCharFunc((IPlayable)source, targets[0], amount, false);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void ApplyRandomBonusEffect(Game g, Minion target)
        {
            if (target == null || target.IsDead) return;
            g.OnRandomHappened(true);
            var tag = new[] { GameTag.DIVINE_SHIELD, GameTag.TAUNT, GameTag.RUSH, GameTag.WINDFURY,
                GameTag.POISONOUS, GameTag.LIFESTEAL, GameTag.REBORN }[g.Random.Next(7)];
            new Effect(tag, EffectOperator.SET, 1).ApplyTo(target);
        }

        private static Dictionary<PlayReq, int> Req(params PlayReq[] reqs) => reqs.ToDictionary(r => r, _ => 0);

        /// <summary>Number of cards this controller has drawn this game (from the HistoryFacts hand ledger).</summary>
        private static int CardsDrawnThisGame(Controller c) =>
            c.Game.HistoryFacts.Query.HandEntries().Count(f =>
                f.ControllerId == c.Id && f.EntryKind == HistoryHandEntryKind.Draw);

        private static bool Outcast(IPlayable s) => OutcastRules.PlayedFromEdge(s);

        private static void GetTwoTemporaryFrost(Game g, Controller c, IEntity s)
        {
            for (int i = 0; i < 2; i++)
            {
                var e = GiveRandom(g, c, s, x => x.Type == CardType.SPELL && x[GameTag.SPELL_SCHOOL] == 3);
                if (e != null) TemporaryRules.Make(e);
            }
        }

        private static bool HigherCostPlayed(Controller c, int cost) =>
            c.PlayHistory.Any(e => e.SourceCard != null && e.SourceCard.Cost > cost);

        private static void MysteryEggDeathrattle(Game g, Controller c, IEntity s)
        {
            var beasts = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST)).ToArray();
            if (beasts.Length == 0) return;
            var e = GiveCard(g, c, s, Pick(g, beasts).Card);
            if (e != null) CostRules.AddModifier((Playable)e, EffectOperator.SUB, 3);
        }

        private static void SleetSkaterBattlecry(Game g, Controller c, IEntity s, IPlayable t)
        {
            if (!(t is Minion m) || m.IsDead) return;
            m.IsFrozen = true;
            new ArmorTask(m.AttackDamage).Process(g, c, s, null, new TaskStack());
        }

        private static void SandArtBattlecry(Game g, Controller c, IEntity s) =>
            Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_513e"), (IPlayable)s, c.Hero);

        private static void AssemblybotEndTurn(Game g, Controller c, IEntity s)
        {
            if (c.BoardZone.IsFull) return;
            var bot = (Minion)Entity.FromCard(c, Cards.FromId("TOY_601t2"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, bot, -1, s);
            if (bot.IsDead || bot.Zone != c.BoardZone) return;
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
            if (enemies.Length > 0) BlackTemple.BlackTempleCards.ForceAttack(g, bot, Pick(g, enemies));
            g.DeathProcessingAndAuraUpdate();
        }

        private static void BoomWrenchDeathrattle(Game g, Controller c, IEntity s)
        {
            var mechs = c.BoardZone.Interactable
                .Where(m => !m.IsDead && m.Card.IsRace(Race.MECHANICAL) && m.Card[GameTag.DEATHRATTLE] == 1).ToArray();
            if (mechs.Length == 0) return;
            new ActivateDeathrattleTask(EntityType.TARGET).Process(g, c, s, Pick(g, mechs), new TaskStack());
        }

        private static void WindowShopperBattlecry(Game g, Controller c, IEntity s)
        {
            var task = new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.DEMON),
                afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st2) =>
                {
                    if (t2 is IPlayable pl && s2 is Minion self) CostRules.AddModifier((Playable)pl, EffectOperator.SET, self.Cost);
                }));
            task.Process(g, c, s, null, new TaskStack());
        }

        private static void ToyCaptainBattlecry(Game g, Controller c, IEntity s, IPlayable t)
        {
            if (!(t is Minion m) || m.IsDead || !(s is Minion self)) return;
            m.AttackDamage = self.AttackDamage;
            m.Health = self.Health;
        }

        private static void TabletopBattlecry(Game g, Controller c, IEntity s, IPlayable t)
        {
            if (t is Minion m && !m.IsDead && m.Card.IsRace(Race.DEMON))
                Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_915e"), (IPlayable)s, m);
        }

        private static void BuffUndeadInHand(Game g, Controller c, IEntity s, string enchantId)
        {
            foreach (var m in c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.UNDEAD)).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)s, m);
        }

        private static void ReplacePower(Game g, Controller c, IEntity s, string powerId) =>
            new ReplaceHeroPower(Cards.FromId(powerId)).Process(g, c, s, null, new TaskStack());

        private static void PulsingPumpkins(Game g, Controller c, IEntity s, IPlayable t)
        {
            if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 3, true);
            g.DeathProcessingAndAuraUpdate();
            new DiscoverTask(CardType.MINION, tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.UNDEAD))
                .Process(g, c, s, null, new TaskStack());
        }

        private static void SummonTwoDormantCopies(Game g, Controller c, IEntity s)
        {
            if (!(s is Minion body) || body.IsDead) return;
            for (int i = 0; i < 2; i++)
            {
                if (c.BoardZone.IsFull) break;
                var copy = (Minion)Entity.FromCard(c, body.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
                if (!copy.IsDead) DormantRules.Make(copy, 2, null, body);
            }
        }

        private static void WheelTick(Game g, Controller c, IEntity s)
        {
            int n = c.Hero[(GameTag)31710];
            if (n <= 0) return;
            n--;
            c.Hero[(GameTag)31710] = n;
            if (n == 0)
            {
                c.Opponent.Hero.Health = 0;
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static bool SevenMinionsDied(IPlayable source)
        {
            var c = source.Controller;
            return c.GraveyardZone.OfType<Minion>().Count() + c.Opponent.GraveyardZone.OfType<Minion>().Count() >= 7;
        }

        private static void HuntressVolley(Game g, Controller c, IEntity s)
        {
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead)
                .OrderBy(_ => g.Random.Next()).Take(3).ToArray();
            if (targets.Length > 1) g.OnRandomHappened(true);
            foreach (var t in targets) Generic.DamageCharFunc((IPlayable)s, t, 3, true);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void GiftwrappedWhelp(Game g, Controller c, IEntity s)
        {
            var dragon = c.HandZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.DRAGON));
            if (dragon == null) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_386e"), (IPlayable)s, dragon);
            if (s is Minion self && !self.IsDead)
                Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_386e"), (IPlayable)s, self);
        }

        private static void DiscountSpellsInHand(Game g, Controller c, IEntity s, int count)
        {
            var spells = c.HandZone.OfType<Spell>().OrderBy(_ => g.Random.Next()).Take(count).ToArray();
            if (spells.Length > 1) g.OnRandomHappened(true);
            foreach (var spell in spells) CostRules.AddModifier((Playable)spell, EffectOperator.SUB, 1);
        }

        private static void DrawMinionWhere(Game g, Controller c, Func<Card, bool> predicate)
        {
            var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => predicate(m.Card));
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void DrawFirst(Game g, Controller c, Func<Card, bool> predicate)
        {
            var pick = c.DeckZone.OfType<IPlayable>().FirstOrDefault(p => predicate(p.Card));
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void Colifero(Game g, Controller c, IEntity s)
        {
            var drawn = c.DeckZone.OfType<Minion>().FirstOrDefault();
            if (drawn == null) return;
            var card = drawn.Card;
            Generic.DrawBlock(c, drawn);
            foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m.Id != s.Id && m.Card.Id != card.Id).ToArray())
            {
                if (c.BoardZone.IsFull) break;
                var copy = (Minion)Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, copy, -1, s);
                m.Destroy();
            }
            g.DeathProcessingAndAuraUpdate();
        }

        private static void BucketOfSoldiers(Game g, Controller c, IEntity s)
        {
            string[] soldiers = { "TOY_814t", "TOY_814t2", "TOY_814t3", "TOY_814t4", "TOY_814t5", "TOY_814t6", "TOY_814t7", "TOY_814t8" };
            for (int i = 0; i < 5; i++)
            {
                if (c.BoardZone.IsFull) break;
                var id = soldiers[g.Random.Next(soldiers.Length)];
                var m = (Minion)Entity.FromCard(c, Cards.FromId(id), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, m, -1, s);
                if (!m.IsDead) ApplyRandomBonusEffect(g, m);
            }
        }

        private static void CosplayTransform(Game g, Controller c, IEntity s)
        {
            if (!(s is Minion self) || self.IsDead) return;
            if (!(g.CurrentEventData?.EventSource is Minion played) || played.IsDead || played.Zone != c.Opponent.BoardZone) return;
            var changed = Generic.ChangeEntityBlock(c, self, played.Card, false);
            if (changed is Minion nm && !nm.IsDead) { nm.AttackDamage = 3; nm.Health = 4; }
        }

        private static void NestingGolem(Game g, Controller c, IEntity s)
        {
            if (c.BoardZone.IsFull) return;
            int depth = s[(GameTag)31712];
            var baseCard = Cards.FromId("TOY_893");
            int atk = baseCard.ATK - (depth + 1);
            int hp = baseCard.Health - (depth + 1);
            if (hp <= 0) return;
            var copy = (Minion)Entity.FromCard(c, baseCard, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            copy[(GameTag)31712] = depth + 1;
            Generic.SummonBlock(g, copy, -1, s);
            if (!copy.IsDead) { copy.AttackDamage = atk; copy.Health = hp; }
        }

        private static void FloppyHydra(Game g, Controller c, IEntity s)
        {
            if (c.DeckZone.IsFull) return;
            var e = (Minion)Entity.FromCard(c, s.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            e.AttackDamage = s.Card.ATK * 2;
            e.Health = s.Card.Health * 2;
            c.DeckZone.Add(e);
        }

        private static void RumbleEnthusiast(Game g, Controller c, IEntity s)
        {
            var history = c.PlayHistory;
            if (history.Count == 0) return;
            var last = history[history.Count - 1];
            if (last.SourceId == s.Id || last.HandPosition < 0) return;
            if (last.HandPosition == 0 || last.HandPosition == last.HandCount - 1) DamageRandomEnemy(g, c, s, 1);
        }

        private static void JoymancerJepetto(Game g, Controller c, IEntity s)
        {
            var ids = c.PlayHistory.Where(e => e.SourceCard != null && e.SourceCard.Type == CardType.MINION
                    && (e.SourceCard.ATK == 1 || e.SourceCard.Health == 1))
                .Select(e => e.SourceCard.Id).Distinct().ToArray();
            foreach (string id in ids) GiveCard(g, c, s, Cards.FromId(id));
        }

        private static void RcRampage(Game g, Controller c, IEntity s)
        {
            int space = c.BoardZone.SlotCount - c.BoardZone.Count;
            int summon = Math.Min(6, Math.Max(0, space));
            for (int i = 0; i < summon; i++)
                new SummonTask("TOY_358t").Process(g, c, s, null, new TaskStack());
            int missed = 6 - summon;
            if (missed <= 0) return;
            var hounds = c.BoardZone.Interactable.Where(m => !m.IsDead && m.Card.Id == "TOY_358t").ToArray();
            foreach (var hound in hounds)
                for (int j = 0; j < missed; j++)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TOY_354e"), (IPlayable)s, hound);
        }

        private static void ScaleReplica(Game g, Controller c)
        {
            var dragons = c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DRAGON)).ToArray();
            if (dragons.Length == 0) return;
            var low = dragons.OrderBy(m => m.Card.Cost).First();
            var high = dragons.OrderByDescending(m => m.Card.Cost).First();
            Generic.DrawBlock(c, low);
            if (high.Id != low.Id) Generic.DrawBlock(c, high);
        }

        private static void ChalkArtist(Game g, Controller c, IEntity s)
        {
            var d = c.DeckZone.OfType<Minion>().FirstOrDefault();
            if (d == null) return;
            int cost = d.Card.Cost, atk = d.Card.ATK, hp = d.Card.Health;
            var drawn = Generic.DrawBlock(c, d);
            if (drawn == null || drawn.Zone != c.HandZone) return;
            var pool = RandomCardTask.GetCardList(s, CardType.MINION, rarity: Rarity.LEGENDARY, controller: c)
                .Where(x => x.Cost == cost).ToArray();
            if (pool.Length == 0) return;
            var changed = Generic.ChangeEntityBlock(c, drawn, Pick(g, pool), true);
            if (changed is Minion cm && !cm.IsDead) { cm.AttackDamage = atk; cm.Health = hp; }
            if (changed != null) CostRules.AddModifier((Playable)changed, EffectOperator.SET, cost);
        }

        private static void ShoplifterCopy(Game g, Controller c, IEntity s)
        {
            if (!(g.CurrentEventData?.EventSource is Minion pirate) || pirate.IsDead || c.BoardZone.IsFull) return;
            var copy = (Minion)Entity.FromCard(c, pirate.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, copy, -1, s);
            if (copy.IsDead || copy.Zone != c.BoardZone) return;
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
            if (enemies.Length > 0) BlackTemple.BlackTempleCards.ForceAttack(g, copy, Pick(g, enemies));
            g.DeathProcessingAndAuraUpdate();
            if (!copy.IsDead) copy.Destroy();
            g.DeathProcessingAndAuraUpdate();
        }

        private static void WatercannonSummon(Game g, Controller c, IEntity s)
        {
            if (c.BoardZone.IsFull) return;
            var m = (Minion)Entity.FromCard(c, Cards.FromId("TOY_522t"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.SummonBlock(g, m, -1, s);
            if (m.IsDead) return;
            var enemies = c.Opponent.BoardZone.Interactable.Where(x => !x.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
            if (enemies.Length > 0) BlackTemple.BlackTempleCards.ForceAttack(g, m, Pick(g, enemies));
            g.DeathProcessingAndAuraUpdate();
        }

        private static void RainbowSeamstress(Game g, Controller c, IEntity s)
        {
            bool blood = c.DeckZone.Any(p => p.Card.Tags.TryGetValue((GameTag)2196, out int v) && v > 0);
            bool frost = c.DeckZone.Any(p => p.Card.Tags.TryGetValue((GameTag)2197, out int v) && v > 0);
            bool unholy = c.DeckZone.Any(p => p.Card.Tags.TryGetValue((GameTag)2198, out int v) && v > 0);
            if (s is Minion self && !self.IsDead)
            {
                if (blood) new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1).ApplyTo(self);
                if (frost) new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(self);
                if (unholy) new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(self);
            }
        }

        private static void PipsiPainthoof(Game g, Controller c, IEntity s)
        {
            bool DivineShield(Card x) => x.Tags.ContainsKey(GameTag.DIVINE_SHIELD);
            bool Rush(Card x) => x.Tags.ContainsKey(GameTag.RUSH);
            bool Taunt(Card x) => x.Tags.ContainsKey(GameTag.TAUNT);
            foreach (var pred in new Func<Card, bool>[] { DivineShield, Rush, Taunt })
            {
                if (c.BoardZone.IsFull) break;
                var pool = c.DeckZone.OfType<Minion>().Where(m => pred(m.Card)).ToArray();
                if (pool.Length == 0) continue;
                var pick = Pick(g, pool);
                c.DeckZone.Remove(pick);
                Generic.SummonBlock(g, pick, -1, s);
            }
        }

        private static bool HasSpellDamage(Controller c) =>
            c.BoardZone.Any(m => !m.IsDead && m[GameTag.SPELLPOWER] > 0) || c.Hero[GameTag.SPELLPOWER] > 0;
    }
}
