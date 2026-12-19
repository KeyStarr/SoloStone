using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.Titans
{
    internal static class CardRules
    {
        internal const GameTag
            FruitSpent = (GameTag)33717, DiscipleEonar = (GameTag)33718, Hodir = (GameTag)33719,
            NextSpellPower = (GameTag)33720, NextElemental = (GameTag)33721, StudentLevel = (GameTag)33722,
            ConvertHeal = (GameTag)33723, TarSlick = (GameTag)33724, Coolant = (GameTag)33725,
            Reflexes = (GameTag)33726, FlashTurn = (GameTag)33727, FlashDiscount = (GameTag)33728,
            Conductivity = (GameTag)33729, ArmorTurn = (GameTag)33730, Odyn = (GameTag)33731,
            Jotun = (GameTag)33732, RunicCopy = (GameTag)33733,
            NextMech = (GameTag)33736, CurseOfFlesh = (GameTag)33737,
            StealthExpiry = (GameTag)33738, StatueDraws = (GameTag)33739, JotunLast = (GameTag)33740,
            Disguise = (GameTag)33741, Blossoms = (GameTag)33742, SecretCount = (GameTag)33743,
            EnteredReady = (GameTag)33744, HealingInProgress = (GameTag)33745,
            ConductedLeft = (GameTag)33746, ConductedRight = (GameTag)33747,
            PrimusFrost = (GameTag)33749;

        private const int KrakenPayload = 98680;
        private const GameTag KologarnCaptor = (GameTag)33750, KologarnOwner = (GameTag)33751;

        private static readonly MethodInfo Outgoing = AccessTools.Method(typeof(CombatRules), "Outgoing");
        private static readonly MethodInfo CheckDeadHeroes = AccessTools.Method(typeof(Game), "CheckDeadHeroes");
        private static readonly FieldInfo QuoteRules = AccessTools.Field(typeof(CostQuote), "Rules");
        private static readonly ConstructorInfo QuoteConstructor = typeof(CostQuote).GetConstructor(Expansion.Any, null,
            new[] { typeof(int), typeof(int), typeof(int), typeof(CostPaymentKind), typeof(long[]) }, null);

        internal static void Install(Harmony harmony)
        {
            Patch(harmony, AccessTools.Method(typeof(CostRules), "AdjustCost"), after: "Cost");
            Patch(harmony, AccessTools.Method(typeof(CostRules), "Quote"), after: "PaymentKind");
            Patch(harmony, AccessTools.Method(typeof(CostRules), "CommitPayment"), after: "Paid");
            Patch(harmony, AccessTools.Method(typeof(PlayCardTask), "Process"), "PlayPrefix", "Played");
            Patch(harmony, AccessTools.Method(typeof(Generic), "HeroPower"), "HeroPowerPrefix", "HeroPowerUsed");
            Patch(harmony, AccessTools.PropertyGetter(typeof(Controller), "ChooseBoth"), after: "ChooseBoth");
            Patch(harmony, AccessTools.PropertyGetter(typeof(Minion), "SpellPower"), after: "SpellPower");
            Patch(harmony, AccessTools.PropertyGetter(typeof(Minion), "HasLifeSteal"), after: "ArgusLifesteal");
            Patch(harmony, AccessTools.PropertyGetter(typeof(Minion), "IsRush"), after: "ArgusRush");
            Patch(harmony, AccessTools.PropertyGetter(typeof(Character), "AttackDamage"), after: "AttackDamage");
            Patch(harmony, AccessTools.PropertyGetter(typeof(Character), "BaseHealth"), after: "BaseHealth");
            Patch(harmony, AccessTools.PropertyGetter(typeof(Character), "IsImmune"), after: "HeroImmune");
            Patch(harmony, AccessTools.Method(typeof(Character), "TakeDamage"), "IncomingDamage");
            Patch(harmony, AccessTools.PropertySetter(typeof(Character), "Armor"), "ArmorBefore", "ArmorAfter");
            Patch(harmony, AccessTools.Method(typeof(HealingRules), "Heal"), "Heal");
            Patch(harmony, AccessTools.Method(typeof(Generic), "CompleteDraw"), "DrawBeginning", "Drew");
            Patch(harmony, AccessTools.Method(typeof(Game), "MainStartTriggers"), "StartTurn");
            Patch(harmony, AccessTools.Method(typeof(Game), "MainEnd"), "EndTurn");
            Patch(harmony, AccessTools.Method(typeof(TriggerManager), "OnSecretRevealedTrigger"), after: "SecretRevealed");
            Patch(harmony, AccessTools.Method(typeof(Generic), "FinishMinionPlay"), "Giantize");
            var modes = typeof(Card).Assembly.GetType("SabberStoneCore.Loader.ChooseOneOptions", true);
            Patch(harmony, AccessTools.Method(modes, "Resolve"), "ResolveMode");
            Patch(harmony, AccessTools.Method(typeof(HeroAttackTask), "Process"), "HeroAttackBegins", "HeroAttackEnds");
            Patch(harmony, AccessTools.PropertyGetter(typeof(Controller), "CurrentSpellPower"), after: "ShownSpellPower");
            Patch(harmony, AccessTools.Method(typeof(Game), "Process", new[] { typeof(PlayerTask) }), after: "AfterAction");
            Patch(harmony, AccessTools.Method(typeof(Game), "TryAnswer"), after: "AfterAction");
        }

        private static bool ResolveMode(Card parent, ref Card[] __result)
        {
            if (parent.Id != "TTN_955") return true;
            __result = new[] { Cards.FromId("TTN_955A"), Cards.FromId("TTN_955B") };
            return false;
        }

        private static void AfterAction(Game __instance, bool __result)
        {
            if (!__result || __instance.State != State.RUNNING) return;
            Plagues.Flush(__instance.Player1);
            Plagues.Flush(__instance.Player2);
            Settle(__instance.Player1);
            Settle(__instance.Player2);
        }

        internal static void Patch(Harmony harmony, MethodInfo original, string before = null, string after = null, System.Type handlers = null)
        {
            if (original == null) throw new MissingMethodException("TITANS engine binding: " + (before ?? after));
            var type = handlers ?? typeof(CardRules);
            harmony.Patch(original, before == null ? null : new HarmonyMethod(type, before),
                after == null ? null : new HarmonyMethod(type, after));
        }

        private static bool Active(Minion minion, string id)
        {
            return minion.Card.Id == id && !minion.IsSilenced && Engine.Live(minion);
        }

        private static int CastsThisTurn(Controller owner)
        {
            return owner.Game.HistoryFacts.Query.Casts().Count(fact => fact.ActiveControllerId == owner.Id &&
                fact.ControllerId == owner.Id && fact.Turn == owner.Game.Turn && fact.Outcome != HistoryCastOutcome.Started);
        }

        private static void Cost(Playable source, ref int __result)
        {
            var c = source.Controller;
            if (c == null || (source.Zone != c.HandZone && !(source is HeroPower))) return;
            var game = c.Game;
            int reduction = 0;
            switch (source.Card.Id)
            {
                case "TTN_459": reduction = c[Plagues.ShuffledCount]; break;
                case "TTN_085": reduction = CardEffects.CastSchools(c).Count; break;
                case "TTN_841": reduction = c.NumCardsDrawnThisTurn; break;
                case "TTN_831": reduction = CardEffects.PlayedSchoolThisTurn(c, 4); break;
                case "TTN_088": reduction = c[SecretCount]; break;
                case "TTN_954":
                    reduction = game.HistoryFacts.Query.Summons().Count(fact => fact.ControllerId == c.Id &&
                        fact.DefinitionKnown && Cards.FromAssetId(fact.DbfId).Name == "Treant");
                    break;
                case "TTN_462":
                    reduction = game.HistoryFacts.Query.Damage().Where(fact => fact.VictimId == c.Hero.Id &&
                        fact.ActiveControllerId == c.Id).Sum(fact => fact.Amount);
                    break;
            }
            if (source is Minion && source.Card.IsRace(Race.ELEMENTAL)) reduction += c[NextElemental];
            if (source is Minion && source.Card.IsRace(Race.MECHANICAL))
            {
                reduction += c[NextMech];
                reduction += c.SecretZone.Auras.Count(aura => aura.Card.Id == "TTN_854");
            }
            if (source is Spell)
            {
                if (c[FlashTurn] == game.Turn && source.Card[GameTag.SPELL_SCHOOL] == 4) reduction += c[FlashDiscount];
                if (c[PrimusFrost] > 0) reduction += 3;
                if (game.CurrentPlayer == c && c.BoardZone.Any(m => Active(m, "TTN_800")) && CastsThisTurn(c) == 0)
                    reduction += 3;
            }
            reduction += Anomalies.Discount(c, source);
            if (!(source is HeroPower))
            {
                reduction += c[Coolant];
                const GameTag freeze = (GameTag)33706;
                if (c[freeze] != 0 && __result - reduction < 10) reduction -= Math.Min(c[freeze], 10 - Math.Max(0, __result - reduction));
                if (c[(GameTag)33709] == game.Turn) reduction -= c[(GameTag)33710];
            }
            int cost = Math.Max(0, __result - reduction);
            if (!(source is HeroPower) && (c.BoardZone.Any(m => Active(m, "TTN_924")) || c.Opponent.BoardZone.Any(m => Active(m, "TTN_924"))))
                cost = Math.Max(2, cost);
            __result = cost;
        }

        private static void PaymentKind(Controller payer, IPlayable source, ref CostQuote __result)
        {
            if (!(source is Minion) || payer[CurseOfFlesh] != payer.Game.Turn + 1 || __result.Kind == CostPaymentKind.Health) return;
            __result = (CostQuote)QuoteConstructor.Invoke(new[] { (object)__result.SourceId, __result.ControllerId, __result.Amount,
                CostPaymentKind.Health, QuoteRules.GetValue(__result) });
        }

        private static void Paid(Controller payer, IPlayable source, bool __result)
        {
            if (!__result || source.Zone != payer.HandZone) return;
            if (source is Spell)
            {
                int power = payer[NextSpellPower];
                if (payer[PrimusFrost] > 0)
                {
                    power += 3;
                    payer[PrimusFrost]--;
                }
                if (power > 0)
                {
                    source[GameTag.SPELLPOWER] += power;
                    payer[NextSpellPower] = 0;
                }
            }
            else if (source is Minion)
            {
                if (source.Card.IsRace(Race.MECHANICAL) && payer[NextMech] > 0) payer[NextMech] = 0;
                if (source.Card.IsRace(Race.ELEMENTAL) && payer[NextElemental] > 0) payer[NextElemental] = 0;
                if (payer[Hodir] > 0)
                {
                    payer[Hodir]--;
                    source[EnteredReady] = 1;
                }
            }
            if (payer[Coolant] > 0) payer[Coolant] = 0;
            if (payer[(GameTag)33706] > 0) payer[(GameTag)33706] = 0;
            if (source.Card.Id == "YOG_529") source[FruitSpent] = 0;
        }

        private static void Giantize(Minion minion)
        {
            if (minion[EnteredReady] == 0) return;
            minion[EnteredReady] = 0;
            Engine.SetStats(minion, 8, 8);
        }

        private static void ChooseBoth(Controller __instance, ref bool __result)
        {
            if (__instance[DiscipleEonar] > 0) __result = true;
        }

        private static void PlayPrefix(PlayCardTask __instance, out int[] __state)
        {
            __state = null;
            var c = __instance.Controller;
            var source = __instance.Source;
            if (!(source is Spell) || c[Conductivity] != c.Game.Turn + 1 || source.Card.Id == "YOG_522") return;
            var minion = __instance.ActionTarget as Minion;
            __state = minion == null ? new int[0] : minion.GetAdjacentMinions().Select(adjacent => adjacent.Id).ToArray();
        }

        private static void Played(PlayCardTask __instance, int[] __state, bool __result)
        {
            if (!__result) return;
            var c = __instance.Controller;
            var source = __instance.Source;
            if (source.Card.ChooseOne && c[DiscipleEonar] > 0) c[DiscipleEonar]--;
            if (__state != null)
            {
                c[Conductivity] = 0;
                source[ConductedLeft] = __state.Length == 0 ? 0 : __state[0];
                source[ConductedRight] = __state.Length < 2 ? 0 : __state[1];
            }
            CardEffects.MechPlayed(c, source);
            Anomalies.Played(c, source);
        }

        private static void HeroPowerPrefix(Controller c, HeroPower power, out bool __state)
        {
            __state = c[DiscipleEonar] > 0 && (power ?? c.Hero.HeroPower).Card.ChooseOne;
        }

        private static void HeroPowerUsed(Controller c, bool __state, bool __result)
        {
            if (__state && __result && c[DiscipleEonar] > 0) c[DiscipleEonar]--;
        }

        private static void Settle(Controller owner)
        {
            var game = owner.Game;
            IPlayable card;
            if (game.State != State.RUNNING || game.Resolution.HasSuspendedEffect || owner.Choice != null || owner.Opponent.Choice != null ||
                owner.LastCardPlayed == 0 || !game.IdEntityDic.TryGetValue(owner.LastCardPlayed, out card)) return;
            foreach (var tag in new[] { ConductedLeft, ConductedRight })
            {
                int id = card[tag];
                if (id == 0) continue;
                card[tag] = 0;
                var neighbor = game.IdEntityDic[id] as Minion;
                if (!Engine.Live(neighbor)) continue;
                TitanAbilities.Cast(owner, card.Card, neighbor, true);
                game.DeathProcessingAndAuraUpdate();
                CheckDeadHeroes.Invoke(game, null);
                if (game.State != State.RUNNING) return;
            }
            if (card[Reflexes] != game.Turn + 1) return;
            card[Reflexes] = 0;
            // The original spell is kept as the native choice source after it leaves hand.
            Engine.Run(Cards.FromId("TTN_317e").Power.PowerTask, game, owner, card);
        }

        private static void SpellPower(Minion __instance, ref int __result)
        {
            if (Active(__instance, "TTN_071")) __result += CardEffects.CastSchools(__instance.Controller).Count;
        }

        private static void ArgusLifesteal(Minion __instance, ref bool __result)
        {
            if (__result || __instance.Zone != __instance.Controller.BoardZone) return;
            __result = __instance.Controller.BoardZone.Any(m => Active(m, "TTN_862") && m.ZonePosition < __instance.ZonePosition);
        }

        private static void ArgusRush(Minion __instance, ref bool __result)
        {
            if (__result || __instance.Zone != __instance.Controller.BoardZone) return;
            __result = __instance.Controller.BoardZone.Any(m => Active(m, "TTN_862") && m.ZonePosition > __instance.ZonePosition);
        }

        private static void AttackDamage(Character __instance, ref int __result)
        {
            var c = __instance.Controller;
            if (__instance is Hero)
            {
                __result += Anomalies.HeroAttack(c);
                return;
            }
            var minion = __instance as Minion;
            if (minion == null || minion.IsSilenced) return;
            if (minion.Card.Id == "TTN_713" && c.Game.CurrentPlayer == c) __result += 4;
            if (minion.Card.Id == "TTN_844") __result += c.NumCardsDrawnThisTurn;
            if (minion.Card.Id == "TTN_401") __result += Automata(minion);
        }

        private static int Automata(Minion minion)
        {
            return Math.Max(0, minion.Game.HistoryFacts.Query.Summons().Count(fact =>
                fact.ControllerId == minion.Controller.Id && fact.DefinitionKnown && fact.DbfId == minion.Card.AssetId) -
                (minion.Zone == minion.Controller.BoardZone ? 1 : 0));
        }

        private static void BaseHealth(Character __instance, ref int __result)
        {
            var minion = __instance as Minion;
            if (minion != null && minion.Card.Id == "TTN_401" && !minion.IsSilenced)
                __result += Automata(minion);
        }

        private static void HeroImmune(Character __instance, ref bool __result)
        {
            var hero = __instance as Hero;
            if (hero == null || __result) return;
            var weapon = hero.Weapon;
            if (hero.IsAttacking && weapon != null &&
                (weapon[(GameTag)33713] != 0 || weapon[Ignis.ImmuneAttack] != 0)) __result = true;
        }

        private static void IncomingDamage(Character __instance, IPlayable source, ref int damage, ref bool outgoingApplied)
        {
            var target = __instance as Minion;
            if (target == null || damage <= 0) return;
            var game = __instance.Game;
            bool doubled = game[TarSlick] == game.Turn + 1;
            bool capped = target.Controller.BoardZone.Any(m => Active(m, "TTN_858"));
            if (!doubled && !capped) return;
            if (!outgoingApplied)
                damage = (int)Outgoing.Invoke(null, new object[] { source, damage });
            outgoingApplied = true;
            if (doubled) damage = (int)Math.Min(int.MaxValue, damage * 2L);
            if (capped) damage = Math.Min(2, damage);
        }

        private static void ArmorBefore(Character __instance, out int __state) { __state = __instance.Armor; }

        private static void ArmorAfter(Character __instance, int __state)
        {
            var hero = __instance as Hero;
            if (hero == null || hero.Armor == __state || hero.Controller == null || hero.Controller.Hero != hero) return;
            var c = hero.Controller;
            // Remembered for every player: Stoneskin Armorer can be created or drawn after the Armor changed.
            c[ArmorTurn] = c.Game.Turn + 1;
            int gained = hero.Armor - __state;
            if (gained > 0 && c[Odyn] > 0) Engine.Fx("Attack_N", gained * c[Odyn]).ApplyTo(hero, true);
        }

        private static bool Heal(IPlayable source, IEnumerable<ICharacter> targets, int amount, bool full,
            Controller modifiers, bool alreadyScaled)
        {
            var owner = modifiers ?? source.Controller;
            if (owner[ConvertHeal] == 0) return true;
            if (source[HealingInProgress] != 0) return false;
            var ordered = targets.Where(target => target != null).ToArray();
            if (ordered.Length == 0) return false;
            owner[ConvertHeal] = 0;
            source[HealingInProgress] = 1;
            bool lifeSteal = source.HasLifeSteal;
            try
            {
                if (lifeSteal) source.HasLifeSteal = false;
                foreach (var target in ordered)
                    target.TakeDamage(source, alreadyScaled ? amount : HealingRules.Amount(source, full ? target.Damage : amount, owner));
            }
            finally
            {
                if (lifeSteal) source.HasLifeSteal = true;
                source[HealingInProgress] = 0;
            }
            return false;
        }

        private const string ProgressCounter = LocalEffects.ProgressCounter;
        private const GameTag DormantHelper = (GameTag)32003, DormantProgress = (GameTag)453;

        private static void DrawBeginning(Controller controller, IPlayable playable)
        {
            foreach (var statue in controller.BoardZone.Where(m => m.Card.Id == "TTN_840" && m.IsDormant && !m.IsSilenced).ToArray())
            {
                statue[StatueDraws]++;
                statue[GameTag.TAG_SCRIPT_DATA_NUM_1] = Math.Max(0, 4 - statue[StatueDraws]);
                // The client's counter (SCORE_VALUE_COUNT_DOWN) is SCORE_VALUE_1 (4) minus SCORE_VALUE_2 on the Dormant
                // enchantment. Same rows as every retail countdown: the enchantment's own TRIGGER block and counter sub-spell.
                var game = controller.Game;
                IPlayable helper;
                game.IdEntityDic.TryGetValue(statue[DormantHelper], out helper);
                if (helper != null && game.History)
                {
                    game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, helper.Id, "", -1, 0, 0));
                    game.PowerHistory.Add(new PowerHistorySubSpellStart { Source = helper.Id, SpellPrefabGuid = ProgressCounter });
                    game.PowerHistory.Add(new PowerHistoryMetaData { Type = MetaDataType.EFFECT_TIMING, Data = 0, Info = new List<int> { helper.Id } });
                    game.PowerHistory.Add(PowerHistoryBuilder.TagChange(helper.Id, DormantProgress, Math.Min(4, statue[StatueDraws])));
                }
                if (helper != null) helper.NativeTags[DormantProgress] = Math.Min(4, statue[StatueDraws]);
                if (statue[StatueDraws] >= 4) DormantRules.Awaken(statue);
                if (helper != null && game.History)
                {
                    game.PowerHistory.Add(new PowerHistorySubSpellEnd());
                    game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
                }
            }
        }

        private static void Drew(Controller controller, IPlayable playable)
        {
            Displays.Refresh(controller);
            if (playable.Card.Id == "TTN_715")
                Engine.GiveRandom(controller, card => card.Type == CardType.MINION && card.IsRace(Race.DRAGON));
            if (!(playable is Spell) || playable.Zone != controller.HandZone) return;
            if (controller[Jotun] != 0 && controller[JotunLast] != controller.Game.Turn + 1)
            {
                controller[JotunLast] = controller.Game.Turn + 1;
                TitanAbilities.CastAtEnemies(controller, playable.Card);
            }
            if (playable[RunicCopy] == 0 || playable.Zone != controller.HandZone) return;
            playable[RunicCopy] = 0;
            var game = controller.Game;
            // Same shape as the engine's Casts When Drawn block, with Runic Adornment's own hold effect.
            Visuals.HoldDraw(playable);
            if (game.History)
                game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, playable.Id, "", 0, 0,
                    effectIndex: -1, triggerKeyword: (int)GameTag.TOPDECK));
            Visuals.SubSpell(game, playable, Visuals.RunicDrawAndHold, new IEntity[] { playable }, null);
            TitanAbilities.CastExisting(controller, (Spell)playable, null);
            game.DeathProcessingAndAuraUpdate();
            Engine.Draw(controller);
            if (game.History) game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        }

        // ---------- Spell Damage that only the next spell gets ----------
        [ThreadStatic] private static bool summarizing;

        private static void SummaryBegins() { summarizing = true; }

        private static void SummaryEnds() { summarizing = false; }

        /// <summary>
        /// The client adds the player's Spell Damage to the numbers on hand spells. "Your next spell has Spell Damage +2" must show
        /// there too; the engine itself hands the bonus to the spell when it is paid for, so rules never read it twice.
        /// </summary>
        private static void ShownSpellPower(Controller __instance, ref int __result)
        {
            if (summarizing) __result += __instance[NextSpellPower] + (__instance[PrimusFrost] > 0 ? 3 : 0);
        }

        // ---------- Immune while attacking ----------
        private static void HeroAttackBegins(HeroAttackTask __instance, out Hero __state)
        {
            __state = null;
            var hero = __instance.Controller.Hero;
            var weapon = hero.Weapon;
            if (weapon == null || hero.IsImmune || weapon[(GameTag)33713] == 0 && weapon[Ignis.ImmuneAttack] == 0) return;
            __state = hero;
            Engine.Immune(hero, true);
        }

        private static void HeroAttackEnds(Hero __state)
        {
            if (__state != null) Engine.Immune(__state, false);
        }

        internal static Power Shifting()
        {
            return new Power { Enchant = new Enchant(GameTag.SHIFTING, EffectOperator.SET, 1) };
        }

        internal static void SetDormant(Card statue)
        {
            var dormant = new DormantDefinition(null, "TTN_840e1",
                awakenCondition: new SabberStoneCore.Conditions.SelfCondition(card => card[StatueDraws] >= 4));
            typeof(Card).GetProperty("Dormant", Expansion.Any).SetValue(statue, dormant, null);
        }

        private static void StartTurn(Game __instance)
        {
            var c = __instance.CurrentPlayer;
            foreach (var minion in __instance.Player1.BoardZone.Concat(__instance.Player2.BoardZone).ToArray())
            {
                if (minion[StealthExpiry] > 0 && minion.Controller == c)
                {
                    minion[StealthExpiry] = 0;
                    minion.HasStealth = false;
                }
                if (minion[(GameTag)33714] != 0)
                {
                    minion[(GameTag)33714] = 0;
                    Engine.Immune(minion, false);
                }
                if (minion.Card.Id == "TTN_923" && minion[MagneticRules.SpyTurn] != 0 && minion.Controller == c)
                {
                    minion[MagneticRules.SpyTurn] = 0;
                    minion.HasStealth = false;
                }
            }
            foreach (var card in c.HandZone.ToArray())
            {
                switch (card.Card.Id)
                {
                    case "TTN_930": Blossom(card, 3, "TTN_930t"); break;
                    case "TTN_950": Blossom(card, 2, "TTN_950t3"); break;
                    case "TTN_741": card[Disguise] = 1; break;
                }
                if (card[Disguise] == 0) continue;
                var chosen = Engine.Pick(__instance, c.Opponent.DeckZone.Where(held => held.Card.Implemented));
                if (chosen == null) continue;
                var transformed = Generic.ChangeEntityBlock(c, card, chosen.Card, true);
                if (transformed == null) continue;
                transformed[Disguise] = 1;
                // The hand's "shifting" look belongs to the enchantment, which a transformation removes.
                Engine.Enchant(transformed, transformed, "TTN_741e");
            }
            Anomalies.StartTurn(c);
        }

        private static void Blossom(IPlayable card, int turns, string bloomed)
        {
            int passed = ++card[Blossoms];
            card[GameTag.TAG_SCRIPT_DATA_NUM_1] = Math.Max(0, turns - passed);
            if (passed == turns) Engine.ReplaceHandIdentity(card, Cards.FromId(bloomed));
        }

        private static void EndTurn(Game __instance)
        {
            var c = __instance.CurrentPlayer;
            if (c[Coolant] > 0) c[Coolant] = 0;
            if (c[FlashTurn] == __instance.Turn)
            {
                c[FlashTurn] = 0;
                c[FlashDiscount] = 0;
            }
            if (c[CurseOfFlesh] == __instance.Turn + 1) c[CurseOfFlesh] = 0;
            if (c[(GameTag)33709] == __instance.Turn)
            {
                c[(GameTag)33709] = 0;
                c[(GameTag)33710] = 0;
            }
            Anomalies.EndTurn(c);
        }

        private static void SecretRevealed(IEntity sender)
        {
            if (sender is Spell && sender.Card.IsSecret) sender.Controller[SecretCount]++;
        }

        internal static void StealthUntilNextTurn(Minion target)
        {
            if (target.HasStealth) return;
            target.HasStealth = true;
            target[StealthExpiry] = 1;
        }

        internal static void Monstrosity(Controller owner, IPlayable source, Minion target)
        {
            var enchantment = Cards.FromId("TTN_486e");
            var game = owner.Game;
            Generic.AddEnchantmentBlock(ref game, ref enchantment, ref source, target);
        }

        internal static Power UntilNextTurn(Enchant enchantment)
        {
            return new Power { Enchant = enchantment, Trigger = new SabberStoneCore.Triggers.Trigger(TriggerType.TURN_START)
            {
                TriggerSource = TriggerSource.FRIENDLY, RemoveAfterTriggered = true, SingleTask = RemoveEnchantmentTask.Task
            } };
        }

        internal static bool WasAddedToDeck(Controller owner, IPlayable card)
        {
            return owner.Game.HistoryFacts.Query.KnownOrigin(card.Id, owner.Id) == false;
        }

        internal static void KologarnCapture(IPlayable source, Minion defender)
        {
            var holder = source.Controller;
            if (holder.HandZone.IsFull)
            {
                defender.Destroy();
                return;
            }
            var previous = defender.Controller;
            var moved = previous.BoardZone.Remove(defender);
            defender.Reset();
            moved.Controller = holder;
            moved[GameTag.CONTROLLER] = holder.PlayerId;
            moved[KologarnCaptor] = source.Id;
            moved[KologarnOwner] = previous.Id;
            Generic.AddHandPhase(holder, moved);
        }

        internal static void KologarnRelease(IPlayable source)
        {
            var game = source.Game;
            var holder = source.Controller;
            foreach (var card in holder.HandZone.Where(card => card[KologarnCaptor] == source.Id).ToArray())
            {
                var previous = game.ControllerById(card[KologarnOwner]);
                holder.HandZone.Remove(card);
                card[KologarnCaptor] = 0;
                card[KologarnOwner] = 0;
                card.Controller = previous;
                card[GameTag.CONTROLLER] = previous.PlayerId;
                if (previous.HandZone.IsFull) previous.GraveyardZone.Add(card);
                else Generic.AddHandPhase(previous, card);
            }
        }

        internal static IPlayable StoreMinion(IPlayable source, Minion target)
        {
            const PayloadPolicy policy = PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowAll;
            // A redirected battlecry can aim at the Kraken itself, and an entity cannot hold itself: keep its card instead.
            if (target.Id == source.Id) return PayloadRules.StoreCard(source, KrakenPayload, target.Card, policy);
            return PayloadRules.Store(source, KrakenPayload, target, policy);
        }

        internal static void ReleaseMinion(IPlayable source)
        {
            foreach (var captured in PayloadRules.Entries(source, KrakenPayload))
            {
                if (source.Controller.BoardZone.IsFull) break;
                var c = source.Controller;
                IEntity creator = source;
                var original = captured;
                Generic.Copy(ref c, ref creator, ref original, Zone.PLAY, false, null, -1, false, true);
                PayloadRules.Remove(captured);
            }
        }
    }
}
