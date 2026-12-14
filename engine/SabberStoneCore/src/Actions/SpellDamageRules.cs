using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
namespace SabberStoneCore.Actions
{
    public static class SpellDamageRules
    {
        // Mo'arg Artificer (BT_733): all minions take double damage from spells — one doubling per
        // interactable Mo'arg Artificer on either board, after the Spell Damage bonus and before
        // Lifesteal (Character.TakeDamage calls this before the damage facts are recorded). Heroes are
        // unaffected; dead, dormant and silenced bodies never feed the count.
        internal static int DoubleForMoargArtificers(Game game, int amount)
        {
            int artificers = game.Player1.BoardZone.CountInteractable(IsMoargArtificer)
                + game.Player2.BoardZone.CountInteractable(IsMoargArtificer);
            return artificers == 0 ? amount : DamageArithmetic.Double(amount, artificers);
        }

        private static bool IsMoargArtificer(Minion minion) =>
            !minion.IsDead && !minion.IsSilenced && minion.Card.Id == "BT_733";

        public static bool PreventsHealing(ICharacter target) => target is Hero
            && (target.Controller.Opponent.AppliedEnchantments?.Any(e => e.Card.Id == "TLC_250e") ?? false);

        public static int Bonus(IPlayable source) => source is Spell spell
            ? DamageArithmetic.Double(DamageArithmetic.Add(source.Controller.CurrentSpellPower, source[GameTag.SPELLPOWER]), spell.ReceveivesDoubleSpellDamage ? 1 : 0)
            : source.Controller.CurrentSpellPower;
        public static int Amount(IPlayable source, int amount) => DamageArithmetic.Double(DamageArithmetic.Add(amount, Bonus(source)),
            source.Controller.ControllerAuraEffects[GameTag.SPELLPOWER_DOUBLE]);
    }
}
