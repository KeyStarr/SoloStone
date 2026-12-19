using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SoloStoneMods.Duels.Engine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// 0.27.2 (client report: "spell school damage treasures don't work"). Kindling Flame, Bitter Cold, Natural Force ... add
    /// +1 Spell Damage to one spell school. The engine applies it to real damage (SpellDamageRules.Bonus postfix), but the
    /// client builds a spell's "$" damage text from the player tags CURRENT_SPELLPOWER_&lt;school&gt; (Player.TotalSpellpower:
    /// 1936 Arcane, 1937 Fire, 1938 Frost, 1939 Nature, 1940 Holy, 1941 Shadow, 1942 Fel), and SoloStone only sends the base
    /// tag 291 (NativeMatch.AppendSpellPowerSummary). So the cards in hand never showed the bonus. This postfix sends the
    /// school tags beside 291 whenever the owned school bonus changes, with the same value the engine adds to the damage.
    /// Duels passives only; nothing is sent when no school bonus is owned.
    /// </summary>
    internal static class DuelsSchoolSpellPower
    {
        private const int FirstSchoolTag = 1935;   // + engine SPELL_SCHOOL (1 Arcane .. 7 Fel)
        private static readonly ConditionalWeakTable<object, Dictionary<int, int>> sent = new ConditionalWeakTable<object, Dictionary<int, int>>();
        private static FieldInfo listField;
        private static Type dataType, tagChangeType;
        internal static string InstallError;
        internal static int Sent;

        internal static void Install(Harmony harmony, Assembly solo)
        {
            try
            {
                var match = solo.GetType("NativeMatch", true);
                var target = AccessTools.Method(match, "AppendSpellPowerSummary");
                if (target == null) throw new MissingMethodException("NativeMatch", "AppendSpellPowerSummary");
                harmony.Patch(target, postfix: DuelsPlugin.Patch(typeof(DuelsSchoolSpellPower), "AfterSpellPowerSummary"));
            }
            catch (Exception e) { InstallError = e.GetBaseException().Message; DuelsPlugin.Warn("school spell damage text unavailable: " + InstallError); }
        }

        private static void AfterSpellPowerSummary(object __0, SabberStoneCore.Model.Entities.Controller __1)
        {
            try
            {
                var packet = __0; var controller = __1;
                if (packet == null || controller == null || controller.Game == null) return;
                var last = sent.GetValue(controller.Game, g => new Dictionary<int, int>());
                for (int school = 1; school <= 7; school++)
                {
                    int value = DuelsTreasureHooks.SchoolBonus(controller, school);
                    int key = controller.PlayerId * 16 + school, before;
                    if (!last.TryGetValue(key, out before)) before = 0;
                    if (value == before) continue;
                    if (!Append(packet, controller.Id, FirstSchoolTag + school, value)) return;
                    last[key] = value;
                    Sent++;
                }
            }
            catch (Exception e) { if (InstallError == null) { InstallError = e.GetBaseException().Message; DuelsPlugin.Warn("school spell damage text: " + InstallError); } }
        }

        /// <summary>packet.List.Add(new PowerHistoryData { TagChange = new PowerHistoryTagChange { Entity, Tag, Value } }) by reflection.</summary>
        private static bool Append(object packet, int entity, int tag, int value)
        {
            if (listField == null) listField = AccessTools.Field(packet.GetType(), "List");
            var list = (listField == null ? AccessTools.Property(packet.GetType(), "List").GetValue(packet, null) : listField.GetValue(packet)) as IList;
            if (list == null) return false;
            if (dataType == null)
            {
                dataType = list.GetType().GetGenericArguments()[0];
                tagChangeType = AccessTools.Property(dataType, "TagChange").PropertyType;
            }
            var change = Activator.CreateInstance(tagChangeType);
            AccessTools.Property(tagChangeType, "Entity").SetValue(change, entity, null);
            AccessTools.Property(tagChangeType, "Tag").SetValue(change, tag, null);
            AccessTools.Property(tagChangeType, "Value").SetValue(change, value, null);
            var data = Activator.CreateInstance(dataType);
            AccessTools.Property(dataType, "TagChange").SetValue(data, change, null);
            list.Add(data);
            return true;
        }
    }
}
