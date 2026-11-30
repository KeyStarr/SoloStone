using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Can the player kill the opponent this turn with what is on the board? Zephrys's view: the Basic or Upgraded hero power,
    /// attacks by minions and the hero, Taunts cleared by attacks first. The attacks are played on copies, so Divine Shield,
    /// Poisonous, Lifesteal, Windfury and Deathrattles behave as the rules say.
    /// </summary>
    internal static class ZephrysLethal
    {
        private const int NodeBudget = 64;
        private const int MaxPowerReach = 3;

        private static readonly Lazy<HashSet<string>> BasicPowers = new Lazy<HashSet<string>>(() => {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (CardClass c in new[] { CardClass.DRUID, CardClass.HUNTER, CardClass.MAGE, CardClass.PALADIN, CardClass.PRIEST,
                         CardClass.ROGUE, CardClass.SHAMAN, CardClass.WARLOCK, CardClass.WARRIOR, CardClass.DEMONHUNTER })
            {
                try { names.Add(Cards.FromId(BasicHeroPowerRules.PowerId(c)).Name); }
                catch (KeyNotFoundException) { }
            }
            foreach (var card in Cards.All.Where(card => card.Id.StartsWith("AT_132_", StringComparison.Ordinal)
                         && card.Type == CardType.HERO_POWER))
                names.Add(card.Name);
            return names;
        });

        /// <summary>Basic and Upgraded hero powers, matched by name so hero skins count too.</summary>
        internal static bool IsBasicPower(Card card) => BasicPowers.Value.Contains(card.Name);

        /// <summary>True if the player can win this turn. The game passed in is consumed.</summary>
        internal static bool Can(Game game, int controllerId)
        {
            var me = game.ControllerById(controllerId);
            if (Won(me)) return true;
            if (CannotWin(me) || game.State == State.COMPLETE || me.Opponent.Hero.IsImmune) return false;
            int budget = NodeBudget;
            var power = me.Hero.HeroPower;
            bool basic = power != null && IsBasicPower(power.Card);
            // A Basic power adds up to 3 direct damage, or up to 2 attack for each remaining hero swing.
            long powerReach = basic ? Math.Max(MaxPowerReach, 2L * RemainingAttacks(me.Hero)) : 0;
            if (UpperBound(me) + powerReach < (long)me.Opponent.Hero.Health + me.Opponent.Hero.Armor) return false;
            if (basic)
            {
                var withPower = game.CloneForSimulation(game.Seed ^ 0x5A5A);
                if (UsePower(withPower, controllerId) && Attack(withPower, controllerId, ref budget)) return true;
            }
            return Attack(game, controllerId, ref budget);
        }

        internal static bool CannotWin(Controller me) => me.Hero.IsDead
            || me.PlayState is PlayState.LOST or PlayState.TIED or PlayState.CONCEDED;

        internal static bool Won(Controller me) => !CannotWin(me) &&
            (me.Opponent.Hero.IsDead || me.Opponent.PlayState is PlayState.LOST or PlayState.CONCEDED);

        private static bool UsePower(Game game, int controllerId)
        {
            var me = game.ControllerById(controllerId);
            var tasks = me.Options().OfType<HeroPowerTask>().ToList();
            if (tasks.Count == 0) return false;
            var task = tasks.FirstOrDefault(t => t.Target?.Id == me.Opponent.Hero.Id) ?? tasks.FirstOrDefault(t => t.Target == null);
            return task != null && game.Process(task);
        }

        private static bool Attack(Game game, int controllerId, ref int budget)
        {
            var me = game.ControllerById(controllerId);
            if (Won(me)) return true;
            if (--budget < 0 || CannotWin(me) || game.State == State.COMPLETE) return false;
            var attacks = me.Options().Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
                                                  || t.PlayerTaskType == PlayerTaskType.HERO_ATTACK).ToList();
            if (attacks.Count == 0) return false;
            if (UpperBound(me) < (long)me.Opponent.Hero.Health + me.Opponent.Hero.Armor) return false;

            if (attacks.Any(t => t.Target?.Id == me.Opponent.Hero.Id))
            {
                // Nothing in the way: every attack goes face.
                for (int guard = 0; guard < 32; guard++)
                {
                    var next = me.Options().FirstOrDefault(t => (t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
                        || t.PlayerTaskType == PlayerTaskType.HERO_ATTACK) && t.Target?.Id == me.Opponent.Hero.Id);
                    if (next == null || !game.Process(next)) break;
                    if (Won(me)) return true;
                    if (CannotWin(me) || game.State == State.COMPLETE) break;
                }
                return false;
            }

            // A Taunt blocks the hero: try each attacker on the first Taunt, then search on.
            var taunt = attacks.Select(t => t.Target).OfType<Minion>().FirstOrDefault(m => m.HasTaunt);
            if (taunt == null) return false;
            foreach (var task in attacks.Where(t => t.Target?.Id == taunt.Id))
            {
                int attacker = task.Source?.Id ?? 0; // a hero attack has no source
                var child = game.CloneForSimulation(game.Seed + attacker);
                var copy = child.ControllerById(controllerId);
                var replay = copy.Options().FirstOrDefault(t => t.PlayerTaskType == task.PlayerTaskType
                    && (t.Source?.Id ?? 0) == attacker && t.Target?.Id == taunt.Id);
                if (replay == null || !child.Process(replay)) continue;
                if (Attack(child, controllerId, ref budget)) return true;
                if (budget < 0) return false;
            }
            return false;
        }

        /// <summary>All attack damage that could still be dealt this turn, ignoring Taunts.</summary>
        private static long UpperBound(Controller me)
        {
            long total = 0;
            foreach (var m in WishView.Minions(me))
                if (m.CanAttack || m.AttackableByRush)
                    total += RemainingAttackDamage(m);
            if (me.Hero.CanAttack)
                total += RemainingAttackDamage(me.Hero);
            return total;
        }

        internal static long RemainingAttackDamage(ICharacter attacker) => (long)attacker.AttackDamage * RemainingAttacks(attacker);

        private static int RemainingAttacks(ICharacter attacker)
        {
            int limit = attacker is Hero hero ? hero.AttackLimit : CombatRules.AttackLimit(attacker);
            return Math.Max(0, limit - attacker.NumAttacksThisTurn);
        }
    }
}
