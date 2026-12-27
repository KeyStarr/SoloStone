using System.Collections.Generic;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Shared Secret predicate (glow, targeting, and effect share one check) and reentrancy guard.
    /// Kept in Actions so no SnapshotSchema namespace-discovered type ID shifts.
    /// </summary>
    public static class SecretRules
    {
        public static bool Controls(Controller me) => me != null && me.SecretZone.Count > 0;

        public static bool ControlsSecret(IPlayable card) => Controls(card?.Controller);

        public static void GlowsWithSecret(Card card) => card.PoweredUpWhen(ControlsSecret);

        internal static bool Firing(IEntity secret) => secret?.Game?.FiringSecrets?.Contains(secret.Id) == true;

        /// <summary>Wraps a Secret effect with the firing guard (idempotent if already guarded by SecretResolution).</summary>
        public static ISimpleTask Once(ISimpleTask effect) => new OnceTask(effect);

        internal static ISimpleTask Unwrap(ISimpleTask task) => task is OnceTask once ? once.Effect : task;

        internal sealed class OnceTask : SimpleTask
        {
            private readonly ISimpleTask _effect;
            internal ISimpleTask Effect => _effect;

            internal OnceTask(ISimpleTask effect)
            {
                _effect = effect;
                IsTrigger = effect.IsTrigger;
            }

            public override TaskState Process(in Game game, in Controller controller, in IEntity source, in IPlayable target,
                in TaskStack stack = null)
            {
                var firing = game.FiringSecrets ??= new HashSet<int>();
                if (!firing.Add(source.Id)) return TaskState.COMPLETE;
                try { return _effect.Process(in game, in controller, in source, in target, in stack); }
                finally { firing.Remove(source.Id); }
            }

            public override string ToString() => $"[SecretOnce][{_effect}]";
        }
    }
}
