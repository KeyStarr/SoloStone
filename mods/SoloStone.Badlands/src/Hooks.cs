using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SoloStone.Badlands
{
    /// <summary>
    /// Harmony hooks. Every hook is scoped: it only acts on Badlands/Deepholm definitions or on state those cards created,
    /// so disabling the plugin (no hooks) restores the previous behaviour.
    /// </summary>
    internal static class Hooks
    {
        private static Expansion X;
        private static readonly MethodInfo RevealedTrigger = AccessTools.Method(typeof(TriggerManager), "OnSecretRevealedTrigger");

        /// <summary>Cards whose target prompt only exists while a condition holds (engine has no Quickdraw/Excavate targeting req).</summary>
        internal static readonly Dictionary<string, Func<IPlayable, bool>> ConditionalTarget = new Dictionary<string, Func<IPlayable, bool>>(StringComparer.Ordinal)
        {
            { "DEEP_024", Quickdraw.Active },
            { "WW_434", Quickdraw.Active },
            { "WW_348", Quickdraw.Active },
            { "WW_413", p => Excavate.Twice(p.Controller) },
            { "WW_906", p => p.Controller.HandZone.Any(o => o != p && o.Cost == 4) },
        };

        internal static void Install(Expansion expansion)
        {
            X = expansion;
            InstallTargetPredicates(expansion);
            var h = expansion.Harmony;
            Post(h, AccessTools.PropertyGetter(typeof(Controller), "ExtraBattlecry"), "ExtraBattlecry");
            Post(h, AccessTools.Method(typeof(Controller), "Options", new[] { typeof(bool) }), "Options");
            Post(h, AccessTools.Method(typeof(PowerOptionsBuilder), "AllOptions"), "PowerOptions");
            Pre(h, typeof(Cards).Assembly.GetType("SabberStoneCore.Loader.ChooseOneOptions", true).GetMethod("Resolve", Expansion.Any), "ChooseOne");
            var heal = AccessTools.Method(typeof(Character), "ApplyHeal");
            h.Patch(heal, new HarmonyMethod(typeof(Hooks), "HealBefore"), new HarmonyMethod(typeof(Hooks), "HealAfter"));
            var play = AccessTools.Method(typeof(Generic), "PlayCard");
            h.Patch(play, new HarmonyMethod(typeof(Hooks), "PlayBefore"), new HarmonyMethod(typeof(Hooks), "PlayAfter"));
            Post(h, AccessTools.Method(typeof(DormantRules), "TickControllerStart"), "TurnStart");
            Post(h, AccessTools.Method(typeof(Game), "MainStart"), "MainStart");
            Post(h, AccessTools.Method(typeof(CostRules), "AdjustCost"), "Cost");
            Pre(h, AccessTools.Method(typeof(MinionAttackTask), "Process"), "Attack");
            Post(h, AccessTools.Method(typeof(Playable), "IsValidPlayTarget"), "ValidTarget");
            Post(h, AccessTools.PropertyGetter(typeof(Playable), "HasAnyValidPlayTargets"), "AnyTargets");

            var client = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "SoloStone.Plugin");
            if (client == null) return;
            AiHints.Install(h);
            var match = client.GetType("NativeMatch", false);
            if (match == null) return;
            var privateTag = AccessTools.Method(match, "IsDecisionInternalTag");
            if (privateTag != null) h.Patch(privateTag, postfix: new HarmonyMethod(typeof(Hooks), "PrivateTag"));
            // Indicators (POWERED_UP glow, "@" counters, Excavate tier tags) are recomputed right before every history flush,
            // so the client receives them with the action that changed them (Options-time changes arrived one flush late).
            var sendHistory = AccessTools.Method(match, "SendHistory");
            if (sendHistory != null) h.Patch(sendHistory, prefix: new HarmonyMethod(typeof(Hooks), "BeforeSend"));
            var resolve = AccessTools.Method(match, "ResolveTask", new[] { typeof(PowerAllOptions), typeof(int), typeof(int), typeof(int), typeof(int) });
            if (resolve != null) h.Patch(resolve, prefix: new HarmonyMethod(typeof(Hooks), "Resolve"), finalizer: new HarmonyMethod(typeof(Hooks), "ResolveDone"));
        }

        private static void Post(Harmony h, MethodInfo m, string name)
        {
            if (m == null) throw new MissingMethodException("Badlands engine binding: " + name);
            h.Patch(m, postfix: new HarmonyMethod(typeof(Hooks), name));
        }

        private static void Pre(Harmony h, MethodInfo m, string name)
        {
            if (m == null) throw new MissingMethodException("Badlands engine binding: " + name);
            h.Patch(m, prefix: new HarmonyMethod(typeof(Hooks), name));
        }

        private static bool Ours(IPlayable p) { return p != null && X != null && X.Owns(p.Card.Id); }

        // ---------- private tags ----------
        private static void PrivateTag(GameTag tag, ref bool __result)
        {
            if ((int)tag >= Tags.First && (int)tag <= Tags.Last) __result = true;
        }

        // ---------- Deepminer Brann ----------
        private static void ExtraBattlecry(Controller __instance, ref bool __result)
        {
            if (!__result && __instance[Tags.DeepminerBrann] != 0) __result = true;
        }

        // ---------- options: Quickdraw glow, Excavate tier tags, Forge ----------
        private static void Options(Controller __instance, List<PlayerTask> __result)
        {
            Indicators.Refresh(__instance.Game);
            if (__result == null || !__result.Any(o => o is EndTurnTask) || TitansForge()) return;
            foreach (var card in __instance.HandZone)
                if (ForgeTask.Eligible(__instance, card)) __result.Add(new ForgeTask(__instance, card));
        }

        private static readonly Dictionary<System.Type, PropertyInfo> MatchGame = new Dictionary<System.Type, PropertyInfo>();

        private static void BeforeSend(object __instance)
        {
            if (X == null || __instance == null) return;
            try
            {
                PropertyInfo p;
                var t = __instance.GetType();
                if (!MatchGame.TryGetValue(t, out p)) MatchGame[t] = p = t.GetProperty("Game", Expansion.Any);
                var game = p == null ? null : p.GetValue(__instance, null) as Game;
                if (game != null && game.State == State.RUNNING) Indicators.Refresh(game);
            }
            catch (Exception e) { Diag.Log("indicator refresh failed: " + e.GetBaseException().Message); }
        }

        /// <summary>Start-of-turn effects that need a real player choice (Purified Dragon Nest) open after the draw.</summary>
        private static void MainStart(Game __instance)
        {
            if (X == null) return;
            try { Deferred.RunPending(__instance); }
            catch (Exception e) { Diag.Log("deferred start-of-turn effect failed: " + e.GetBaseException().Message); }
        }

        private static bool? titans;
        /// <summary>The TITANS plugin implements Forge generically (it also accepts Deepholm's Forge cards).</summary>
        internal static bool TitansForge()
        {
            if (!titans.HasValue) titans = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "SoloStone.Titans");
            return titans.Value;
        }

        private static void PowerOptions(PowerAllOptions __result)
        {
            if (__result == null || TitansForge()) return;
            foreach (var forge in __result.PlayerTaskList.OfType<ForgeTask>())
                __result.PowerOptionList.Add(new PowerOption { OptionType = OptionType.POWER,
                    MainOption = new PowerSubOption { EntityId = forge.Source.Id, PowerKeyword = (int)ForgeTask.Forge, Targets = new List<int>() } });
        }

        /// <summary>
        /// NativeMatch.ResolveTask matches a clicked play option against every task of that card except Trade/Prepare. A Forge
        /// task (any plugin's "ForgeTask") on the same card made a Choose One branch match twice and the click was refused
        /// ("Option target, sub-option, or board position is not legal": Gloomstone Guardian's unselectable choices). While a
        /// non-Forge option resolves, Forge tasks are taken out of the list; the finalizer puts them back.
        /// </summary>
        private static bool Resolve(PowerAllOptions __0, int __1, int __2, int __3, int __4, ref PlayerTask __result, out List<PlayerTask> __state)
        {
            __state = null;
            if (__0 == null || __1 < 0 || __1 >= __0.PowerOptionList.Count) return true;
            var main = __0.PowerOptionList[__1].MainOption;
            if (main != null && main.PowerKeyword == (int)ForgeTask.Forge)
            {
                if (TitansForge()) return true;
                var task = __0.PlayerTaskList.OfType<ForgeTask>().FirstOrDefault(t => t.Source.Id == main.EntityId && t.Valid());
                if (task == null) return true;
                __result = task;
                return false;
            }
            var forges = __0.PlayerTaskList.Where(t => t != null && t.GetType().Name == "ForgeTask").ToList();
            if (forges.Count == 0) return true;
            foreach (var f in forges) __0.PlayerTaskList.Remove(f);
            __state = forges;
            return true;
        }

        private static void ResolveDone(PowerAllOptions __0, List<PlayerTask> __state)
        {
            if (__state != null && __0 != null) __0.PlayerTaskList.AddRange(__state);
        }

        // ---------- Choose One sub-cards with non-default ids ----------
        private static bool ChooseOne(Card parent, ref Card[] __result)
        {
            if (parent == null || parent.Id != "WW_821") return true;
            __result = new[] { Cards.FromId("WW_821t1"), Cards.FromId("WW_821t2") };
            return false;
        }

        // ---------- Overheal (Injured Hauler) ----------
        private static void HealBefore(Character __instance, int heal, out int __state)
        {
            __state = __instance.Damage;
        }

        private static void HealAfter(Character __instance, IPlayable source, int heal, int __state)
        {
            var m = __instance as Minion;
            if (m == null || heal <= __state || m.Card.Id != "WW_381" || m.IsSilenced || !Engine.Live(m)) return;
            foreach (var enemy in Engine.Board(m.Controller.Opponent).ToArray()) Engine.Damage(m, enemy, 2);
            Engine.Settle(m.Game);
        }

        // ---------- card played ----------
        private static void PlayBefore(Controller c, IPlayable source, out int __state)
        {
            __state = (c[Tags.OxNextCard] != 0 ? 1 : 0) | (c[Tags.SandNextCard] != 0 ? 2 : 0) | (c[Tags.NextHoly] != 0 ? 4 : 0)
                | (c[Tags.LoadedFel] != 0 ? 8 : 0) | (c[Tags.LoadedWeapon] != 0 ? 16 : 0) | (c[Tags.LoadedNaga] != 0 ? 32 : 0);
            if (source == null || source.Card.Type != CardType.SPELL || source.Card[GameTag.SPELL_SCHOOL] != CardScripts.Fel) return;
            if (Engine.Board(c).Any(m => m.Card.Id == "WW_091" && !m.IsSilenced)) source[GameTag.LIFESTEAL] = 1;
        }

        private static void PlayAfter(Controller c, IPlayable source, IPlayable target, bool __result, int __state)
        {
            if (!__result || source == null || X == null) return;
            // Death/aura processing runs only when a Badlands reaction did something (other matches keep their exact timing).
            if (AfterPlay(c, source, target, __state)) source.Game.DeathProcessingAndAuraUpdate();
        }

        internal static bool AfterPlay(Controller c, IPlayable card, IPlayable target, int before)
        {
            bool acted = false;
            var game = c.Game;
            int turnMark = game.Turn + 1;
            var def = card.Card;
            bool spell = def.Type == CardType.SPELL;
            // "Next card" discounts are consumed by the card they applied to.
            // Only discounts that existed before this play are consumed (the card that creates one does not consume it).
            if ((before & 1) != 0) c[Tags.OxNextCard] = 0;
            if ((before & 2) != 0) c[Tags.SandNextCard] = 0;
            if ((before & 4) != 0 && spell && def[GameTag.SPELL_SCHOOL] == CardScripts.Holy) c[Tags.NextHoly] = 0;
            if ((before & 8) != 0 && spell && def[GameTag.SPELL_SCHOOL] == CardScripts.Fel) c[Tags.LoadedFel] = 0;
            if ((before & 16) != 0 && def.Type == CardType.WEAPON) c[Tags.LoadedWeapon] = 0;
            if ((before & 32) != 0 && CardScripts.IsA(def, Race.NAGA)) c[Tags.LoadedNaga] = 0;

            // Stargazing: the drawn Arcane spell casts twice if played this turn.
            if (spell && card[Tags.Repeat] == turnMark)
            {
                card[Tags.Repeat] = 0; acted = true;
                var again = target as ICharacter;
                if (again != null && (again.IsDead || again.Zone == null || again.Zone.Type != Zone.PLAY)) again = null;
                CardScripts.CastFree(c, def, again, card);
            }
            // Cactus Cutter: its drawn spell cast this turn buffs the Cutter.
            if (spell && card[CardScripts.CactusLink] != 0 && card[Tags.CastTurn] == turnMark)
            {
                IPlayable cutter;
                if (game.IdEntityDic.TryGetValue(card[CardScripts.CactusLink], out cutter) && Engine.Live(cutter as Minion))
                    Engine.Enchant(card, cutter, "WW_327e2");
                card[CardScripts.CactusLink] = 0; acted = true;
            }
            // Flint Firearm: played this turn -> get another Quickdraw card.
            if (card[CardScripts.FlintMark] == turnMark)
            {
                card[CardScripts.FlintMark] = 0; acted = true;
                CardScripts.FlintGive(c, card);
            }
            // Velarok Windblade: a card from another class reveals the true form.
            if (Engine.OtherClass(def, c))
                foreach (var velarok in c.HandZone.Where(p => p.Card.Id == "WW_364").ToArray())
                { Generic.ChangeEntityBlock(c, velarok, Cards.FromId("WW_364t"), false); acted = true; }
            // Blindeye Sharpshooter alternates Naga/spell.
            foreach (var eye in Engine.Board(c).Where(m => m.Card.Id == "WW_402" && !m.IsSilenced && m != card).ToArray())
            {
                bool naga = CardScripts.IsA(def, Race.NAGA);
                if (eye[Tags.BlindeyeMode] == 0 && naga)
                {
                    Engine.Damage(eye, Engine.Pick(game, Engine.Characters(c.Opponent)), 2);
                    Engine.DrawWhere(c, p => p.Card.Type == CardType.SPELL);
                    eye[Tags.BlindeyeMode] = 1; acted = true;
                }
                else if (eye[Tags.BlindeyeMode] == 1 && spell)
                {
                    Engine.Damage(eye, Engine.Pick(game, Engine.Characters(c.Opponent)), 2);
                    Engine.DrawWhere(c, p => CardScripts.IsA(p.Card, Race.NAGA));
                    eye[Tags.BlindeyeMode] = 0; acted = true;
                }
            }
            // Wishing Well: after you play a Coin.
            if (CardScripts.IsCoin(def))
                foreach (var well in Engine.Board(c).Where(m => m.Card.Id == "WW_415" && !m.IsSilenced).ToArray())
                {
                    var legend = Engine.Pick(game, Engine.Pool(game, x => x.Type == CardType.MINION && x.Rarity == Rarity.LEGENDARY && Engine.OtherClass(x, c)));
                    var given = Engine.Hand(c, legend, well);
                    if (given != null) Engine.Cost(given, 1, true);
                    acted = true;
                }
            // Battlepickaxe: after you play a Taunt minion.
            var minion = card as Minion;
            var weapon = c.Hero.Weapon;
            if (minion != null && def[GameTag.TAUNT] != 0 && weapon != null && weapon.Card.Id == "WW_347")
            {
                Engine.Enchant(card, weapon, "WW_347e");
                weapon[GameTag.DURABILITY] = weapon[GameTag.DURABILITY] + 1; acted = true;
            }
            // Trapdoor Spider: after your opponent plays a minion, attack it.
            if (minion != null && Engine.Live(minion))
                foreach (var spider in Engine.Board(c.Opponent).Where(m => m.Card.Id == "WW_300" && !m.IsSilenced).ToArray())
                    if (Engine.Live(minion)) { CardScripts.ForcedAttack(c.Opponent, spider, minion); acted = true; }
            // Azerite Vein (enemy Secret): a card played the turn it entered the hand.
            var vein = c.Opponent.SecretZone.FirstOrDefault(p => p.Card.Id == "WW_422");
            if (vein != null && Quickdraw.EnteredThisTurn(card))
            {
                RevealSecret(vein);
                var copy = Engine.Hand(c.Opponent, def, vein);
                if (copy != null) Engine.Cost(copy, 0, true);
                acted = true;
            }
            acted |= Howdyfin(c);
            acted |= Howdyfin(c.Opponent);
            return acted;
        }

        internal static void RevealSecret(IPlayable secret)
        {
            var owner = secret.Controller;
            var game = owner.Game;
            if (game.History) game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, secret.Id, "", -1, 0));
            owner.SecretZone.Remove((Spell)secret);
            owner.GraveyardZone.Add(secret);
            RevealedTrigger.Invoke(game.TriggerManager, new object[] { secret });
            if (game.History) game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        }

        internal static bool Howdyfin(Controller c)
        {
            bool gave = false;
            foreach (var fin in Engine.Board(c).Where(m => m.Card.Id == "WW_333" && !m.IsSilenced).ToArray())
            {
                int guard = 0;
                while (c.HandZone.Count < 3 && guard++ < 3)
                {
                    if (Engine.Hand(c, Engine.Pick(c.Game, Engine.Pool(c.Game, x => CardScripts.IsA(x, Race.MURLOC))), fin) == null) break;
                    gave = true;
                }
            }
            return gave;
        }

        internal static void OnDestroyedInDeck(IPlayable card) { CardScripts.OnDestroyedCard(card); }

        // ---------- start of turn ----------
        private static void TurnStart(Controller controller)
        {
            if (X == null || controller == null) return;
            var c = controller;
            var game = c.Game;
            int fissures = c[Tags.FelFissureTurns];
            if (fissures > 0)
            {
                c[Tags.FelFissureTurns] = 0;
                for (int i = 0; i < fissures; i++)
                {
                    var src = Engine.Create(c, Cards.FromId("DEEP_013t"), c.SetasideZone);
                    foreach (var m in Engine.Board(c).Concat(Engine.Board(c.Opponent)).ToArray()) Engine.Damage(src, m, 2, true);
                    Engine.Settle(game);
                }
            }
            foreach (var ward in c.SecretZone.Where(p => p.Card.Id == "DEEP_000").ToArray())
            {
                var board = Engine.Board(c);
                if (board.Length == 0 || c.BoardZone.IsFull) continue;
                int top = board.Max(m => m.Cost);
                RevealSecret(ward);
                Engine.CopyTo(c, ward, Engine.Pick(game, board.Where(m => m.Cost == top)), Zone.PLAY);
                Engine.Settle(game);
            }
            foreach (var mirage in c.HandZone.Where(p => p[Tags.Revealed] == 1).ToArray())
            {
                var into = Engine.Pick(game, c.DeckZone.Where(p => p is Minion).Select(p => p.Card).ToArray());
                if (into == null) continue;
                var changed = Generic.ChangeEntityBlock(c, mirage, into, false) ?? mirage;
                changed[Tags.Revealed] = 1;
                Engine.Enchant(changed, changed, "WW_337e");
            }
            CardScripts.SwapBullet(c);
            Howdyfin(c);
        }

        // ---------- cost rules (scoped to Badlands state) ----------
        private static void Cost(Playable source, ref int __result)
        {
            if (source == null || X == null) return;
            var c = source.Controller;
            if (c == null || source.Zone != c.HandZone) return;
            var card = source.Card;
            int cost = __result;
            if (c[Tags.OxNextCard] == c.Game.Turn + 1) cost -= 7;
            if (c[Tags.SandNextCard] > 0) cost += c[Tags.SandNextCard];
            if (card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == CardScripts.Holy) cost -= 2 * c[Tags.NextHoly];
            if (card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == CardScripts.Fel) cost -= c[Tags.LoadedFel];
            if (card.Type == CardType.WEAPON) cost -= c[Tags.LoadedWeapon];
            if (CardScripts.IsA(card, Race.NAGA)) cost -= c[Tags.LoadedNaga];
            int boards = 0, popgar = 0, taethelan = 0;
            foreach (var m in c.BoardZone)
            {
                if (m.IsSilenced || !Engine.Live(m)) continue;
                if (m.Card.Id == "WW_003") boards++;
                else if (m.Card.Id == "WW_091") popgar++;
                else if (m.Card.Id == "WW_430") taethelan++;
            }
            if (boards > 0 && (card[Excavate.Keyword] != 0 || card[Quickdraw.Keyword] != 0 || card[GameTag.TRADEABLE] != 0 || card.Rarity == Rarity.LEGENDARY))
                cost -= boards;
            if (popgar > 0 && card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == CardScripts.Fel) cost -= 2 * popgar;
            if (cost < 0) cost = 0;
            if (taethelan > 0 && cost > 1 && !StartedInDeck(source)) cost = Math.Max(1, cost - 4 * taethelan);
            __result = cost;
        }

        private static bool StartedInDeck(Playable p)
        {
            try { return p.Game.HistoryFacts.Query.StartedInDeck(p.Id, p.Controller.Id); }
            catch { return p.Id <= p.Controller.DeckCards.Count + p.Controller.Opponent.DeckCards.Count + 7; }
        }

        // ---------- Ogre-Gang 50% attacks ----------
        private static bool Attack(MinionAttackTask __instance, ref bool __result)
        {
            var attacker = __instance.Source as Minion;
            if (attacker == null || attacker.IsSilenced || X == null) return true;
            string id = attacker.Card.Id;
            if (id != "WW_418" && id != "WW_419") return true;
            var c = attacker.Controller;
            var target = __instance.Target;
            if (target == null || !attacker.CanAttack || c.Game.CurrentPlayer != c || !attacker.IsValidAttackTarget(target)) return true;
            if (!Engine.Chance(c.Game)) return true;
            if (id == "WW_419")
            {
                RiderInsteadOfAttack(c, attacker, target);
                __result = true;
                return false;
            }
            var others = Engine.Characters(c.Opponent).Where(e => e != target && attacker.IsValidAttackTarget(e)).ToArray();
            if (others.Length == 0) return true;
            __result = Generic.AttackBlock(c, attacker, Engine.Pick(c.Game, others), false, false);
            return false;
        }

        /// <summary>
        /// Ogre-Gang Rider's "instead of attacking": the attack is declared and then cancelled. 0.1.0 sent only EXHAUSTED, so
        /// the client (which had already lifted the minion for the declared attack) never saw an attack block close. Now the
        /// same rows a cancelled attack has: ATTACK block with proposed attacker/defender, the Rider trigger (hero +3), then the
        /// proposals cleared and the attack spent.
        /// </summary>
        private static void RiderInsteadOfAttack(Controller c, Minion attacker, ICharacter target)
        {
            var g = c.Game;
            if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.ATTACK, attacker.Id, "", -1, target.Id));
            g[GameTag.PROPOSED_ATTACKER] = attacker.Id;
            g[GameTag.PROPOSED_DEFENDER] = target.Id;
            if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, attacker.Id, "", -1, 0, 0));
            Engine.Enchant(attacker, c.Hero, "WW_419e");
            if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            attacker.NumAttacksThisTurn++;
            attacker.IsExhausted = true;
            g[GameTag.PROPOSED_ATTACKER] = 0;
            g[GameTag.PROPOSED_DEFENDER] = 0;
            if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            Diag.Log("Ogre-Gang Rider #" + attacker.Id + ": hero +3 Attack instead of attacking #" + target.Id + " (attack block closed)");
            g.DeathProcessingAndAuraUpdate();
        }

        // ---------- conditional targeting ----------
        private static bool TargetOff(Playable p)
        {
            Func<IPlayable, bool> condition;
            return p != null && ConditionalTarget.TryGetValue(p.Card.Id, out condition) && Ours(p) && !condition(p);
        }

        private static void ValidTarget(Playable __instance, ICharacter target, ref bool __result)
        {
            if (!TargetOff(__instance)) return;
            __result = target == null;
        }

        /// <summary>The engine's own per-entity filter (used by Controller.Options and Playable target lists).</summary>
        internal static void InstallTargetPredicates(Expansion x)
        {
            var property = typeof(Card).GetProperty("SourceTargetingPredicate", Expansion.Any);
            foreach (var pair in ConditionalTarget)
            {
                var condition = pair.Value;
                Func<IPlayable, ICharacter, bool> predicate = (p, t) => condition(p);
                property.SetValue(x.Card(pair.Key), predicate, null);
            }
        }

        private static void AnyTargets(Playable __instance, ref bool __result)
        {
            if (TargetOff(__instance)) __result = false;
        }
    }

    /// <summary>Forge (2 mana, from hand) for the two Deepholm Forge cards when the TITANS plugin is not loaded.</summary>
    internal sealed class ForgeTask : PlayerTask
    {
        internal static readonly GameTag Forge = (GameTag)2785;
        internal static readonly GameTag ForgesInto = (GameTag)3074;
        private static readonly MethodInfo GameDecision = AccessTools.PropertyGetter(typeof(Game), "OptionsDecisionId");
        private readonly Card expectedCard;
        private readonly long decision;

        internal ForgeTask(Controller owner, IPlayable card)
        {
            PlayerTaskType = (PlayerTaskType)11;
            Controller = owner;
            Game = owner.Game;
            Source = card;
            expectedCard = card.Card;
            decision = Decision(Game);
        }

        private static long Decision(Game game) { return GameDecision == null ? 0 : (long)GameDecision.Invoke(game, null); }

        internal static Card ForgedForm(Card card)
        {
            if (card.Id != "DEEP_024" && card.Id != "DEEP_027") return null;
            int id = card[ForgesInto];
            return id > 0 ? Cards.FromAssetId(id) : null;
        }

        internal static bool Eligible(Controller owner, IPlayable source)
        {
            if (source == null || source.Controller != owner || source.Zone != owner.HandZone || owner.RemainingMana < 2 ||
                owner.Game.CurrentPlayer != owner || owner.Game.Step != Step.MAIN_ACTION || owner.Choice != null ||
                owner.Opponent.Choice != null || owner.Game.Resolution.HasSuspendedEffect || source[Forge] == 0) return false;
            var form = ForgedForm(source.Card);
            return form != null && form.Implemented;
        }

        internal bool Valid()
        {
            return ReferenceEquals(Source.Card, expectedCard) && decision == Decision(Game) && Eligible(Controller, Source);
        }

        public override bool Process()
        {
            if (!ReferenceEquals(Source.Card, expectedCard) || !Eligible(Controller, Source)) return false;
            var form = ForgedForm(Source.Card);
            int temporary = Math.Min(2, Controller.TemporaryMana);
            if (Game.History) Game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER, Source.Id, "", -1, 0));
            Controller.TemporaryMana -= temporary;
            Controller.UsedMana += 2 - temporary;
            Controller.TotalManaSpentThisGame += 2;
            Engine.ReplaceIdentity(Source, form);
            if (Game.History) Game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            return true;
        }

        public override string FullPrint() { return "Forge " + Source.Card.Id; }
    }
}
