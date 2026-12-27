using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
namespace SabberStoneCore.Actions
{
    public static class SpellDamageRules
    {
        internal const GameTag DoubleSpellDamageToMinions = (GameTag)31372;
        private const int SchoolSpellPowerBase = 35000; // 35001..35007 for SpellSchool 1..7 (Arcane..Fel)
        private const int MaxSpellSchool = 7;

        public static bool IsInternalTag(GameTag tag) =>
            (int)tag >= SchoolSpellPowerBase + 1 && (int)tag <= SchoolSpellPowerBase + MaxSpellSchool;

        public static int SchoolBonus(Controller controller, int school) =>
            controller != null && school >= 1 && school <= MaxSpellSchool
                ? controller[(GameTag)(SchoolSpellPowerBase + school)]
                : 0;

        public static void AddSchoolBonus(Controller controller, int school, int delta)
        {
            if (controller == null || school < 1 || school > MaxSpellSchool || delta == 0) return;
            GameTag tag = (GameTag)(SchoolSpellPowerBase + school);
            int next = controller[tag] + delta;
            if (next <= 0) controller.NativeTags.Remove(tag);
            else controller[tag] = next;
        }

        // Mo'arg Artificer (BT_733): all minions take double damage from spells — one doubling per
        // interactable Mo'arg Artificer on either board, after the Spell Damage bonus and before
        // Lifesteal (Character.TakeDamage calls this before the damage facts are recorded). Heroes are
        // unaffected; dead, dormant and silenced bodies never feed the count.
        internal static int CountMoargArtificers(Game game) =>
            game.Player1.BoardZone.CountInteractable(IsMoargArtificer)
            + game.Player2.BoardZone.CountInteractable(IsMoargArtificer);

        private static bool IsMoargArtificer(Minion minion) =>
            !minion.IsDead && !minion.IsSilenced && minion.Card[DoubleSpellDamageToMinions] != 0;

        public static bool PreventsHealing(ICharacter target) => target is Hero
            && (target.Controller.Opponent.AppliedEnchantments?.Any(e => e.Card.Id == "TLC_250e") ?? false);

        public static int Bonus(IPlayable source) => source is Spell spell
            ? DamageArithmetic.Double(
                DamageArithmetic.Add(
                    DamageArithmetic.Add(source.Controller.CurrentSpellPower, source[GameTag.SPELLPOWER]),
                    SchoolBonus(source.Controller, spell.Card[GameTag.SPELL_SCHOOL])),
                spell.ReceveivesDoubleSpellDamage ? 1 : 0)
            : source.Controller.CurrentSpellPower;
        public static int Amount(IPlayable source, int amount) => DamageArithmetic.Double(DamageArithmetic.Add(amount, Bonus(source)),
            source.Controller.ControllerAuraEffects[GameTag.SPELLPOWER_DOUBLE]);

        internal static int SifDisplay(IPlayable p) =>
            1 + p.Game.HistoryFacts.Query.Casts()
                .Where(f => f.ControllerId == p.Controller.Id && f.Outcome == HistoryCastOutcome.Completed && f.SpellSchool > 0)
                .Select(f => f.SpellSchool).Distinct().Count();
    }
}
