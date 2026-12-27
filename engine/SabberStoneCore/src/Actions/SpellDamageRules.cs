using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
namespace SabberStoneCore.Actions
{
    public static class SpellDamageRules
    {
        internal const GameTag DoubleSpellDamageToMinions = (GameTag)31372;
        internal const GameTag DoubleSpellDamageBonus = (GameTag)31377;

        // Mo'arg Artificer (BT_733): all minions take double damage from spells — one doubling per
        // interactable Mo'arg Artificer on either board, after the Spell Damage bonus and before
        // Lifesteal (Character.TakeDamage calls this before the damage facts are recorded). Heroes are
        // unaffected; dead, dormant and silenced bodies never feed the count.
        internal static int CountMoargArtificers(Game game) =>
            game.Player1.BoardZone.CountInteractable(IsMoargArtificer)
            + game.Player2.BoardZone.CountInteractable(IsMoargArtificer);

        private static bool IsMoargArtificer(Minion minion) =>
            !minion.IsDead && !minion.IsSilenced && minion.Card[DoubleSpellDamageToMinions] != 0;

        // Enchanter (RLK_952): enemy minions take double damage during your turn — one doubling per
        // interactable Enchanter on the active player's board. Snapshotted per simultaneous wave so
        // a lethal AoE (e.g. Whirlwind) that kills a 1-Health Enchanter still doubles the same wave.
        internal static int CountEnchanters(Controller owner) =>
            owner == null ? 0 : owner.BoardZone.CountInteractable(IsEnchanter);

        private static bool IsEnchanter(Minion minion) =>
            !minion.IsDead && !minion.ToBeDestroyed && !minion.IsSilenced && minion.Card.Id == "RLK_952";

        internal static int CountSpellDamageDoublers(Controller owner) =>
            owner == null ? 0 : owner.BoardZone.CountInteractable(IsSpellDamageDoubler);

        private static bool IsSpellDamageDoubler(Minion minion) =>
            !minion.IsDead && !minion.IsSilenced && minion.Card[DoubleSpellDamageBonus] != 0;

        public static bool PreventsHealing(ICharacter target) => target is Hero
            && (target.Controller.Opponent.AppliedEnchantments?.Any(e => e.Card.Id == "TLC_250e") ?? false);

        public static int Bonus(IPlayable source)
        {
            if (source is Spell spell)
            {
                int schoolBonus = spell.Card[GameTag.SPELL_SCHOOL] > 0 && CardSets.Client.WildEffectHooks.SchoolSpellPower != null
                    ? CardSets.Client.WildEffectHooks.SchoolSpellPower(source.Controller, spell.Card[GameTag.SPELL_SCHOOL])
                    : 0;
                int basePower = DamageArithmetic.Add(DamageArithmetic.Add(source.Controller.CurrentSpellPower, schoolBonus), source[GameTag.SPELLPOWER]);
                return DamageArithmetic.Double(basePower, (spell.ReceveivesDoubleSpellDamage ? 1 : 0) + CountSpellDamageDoublers(source.Controller));
            }
            return source.Controller.CurrentSpellPower;
        }
        public static int Amount(IPlayable source, int amount) => DamageArithmetic.Double(DamageArithmetic.Add(amount, Bonus(source)),
            source.Controller.ControllerAuraEffects[GameTag.SPELLPOWER_DOUBLE]);

        internal static int SifDisplay(IPlayable p) =>
            1 + p.Game.HistoryFacts.Query.Casts()
                .Where(f => f.ControllerId == p.Controller.Id && f.Outcome == HistoryCastOutcome.Completed && f.SpellSchool > 0)
                .Select(f => f.SpellSchool).Distinct().Count();
    }
}
