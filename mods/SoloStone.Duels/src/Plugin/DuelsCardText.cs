using System;
using System.Reflection;
using HarmonyLib;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// "(Improves during run)" card text OUTSIDE a match (0.8): the Signature Treasure choice, the run's deck tray, the
    /// loot/treasure choices and their big-card tooltips all show a card from its EntityDef. The client text builder for
    /// these cards (CARD.CardTextBuilderType 7 = ScriptDataNum1CardTextBuilder) replaces @ with the EntityDef's own
    /// TAG_SCRIPT_DATA_NUM_1, i.e. the stage-0 value, whatever the run's record. This prefix gives the same text with the
    /// CURRENT run's value instead - only for the improving cards the plugin scripts and only while a Duels run is open;
    /// the EntityDef and every other card keep their static text (nothing global is overwritten).
    /// Inside a match the entities carry the value themselves (Engine.DuelsUpgradeHooks), and the client's own
    /// Entity overload of the same builder shows it.
    /// </summary>
    internal static class DuelsCardText
    {
        private static MethodInfo rawText, transform;
        internal static int Rewritten;

        internal static string Install(Harmony harmony)
        {
            var builder = AccessTools.TypeByName("ScriptDataNum1CardTextBuilder");
            var target = builder == null ? null : AccessTools.Method(builder, "BuildCardTextInHand", new[] { typeof(EntityDef) });
            rawText = AccessTools.Method(AccessTools.TypeByName("CardTextBuilder"), "GetRawCardTextInHand", new[] { typeof(string) });
            var parms = AccessTools.TypeByName("TextUtils+TransformCardTextParams") ?? AccessTools.Inner(AccessTools.TypeByName("TextUtils"), "TransformCardTextParams");
            transform = parms == null ? null : AccessTools.Method(AccessTools.TypeByName("TextUtils"), "TransformCardText", new[] { typeof(string), parms });
            if (target == null || rawText == null || transform == null) throw new MissingMethodException("ScriptDataNum1CardTextBuilder.BuildCardTextInHand(EntityDef) / GetRawCardTextInHand / TransformCardText");
            harmony.Patch(target, prefix: DuelsPlugin.Patch(typeof(DuelsCardText), "BuildFromDef"));
            // SoloStone-custom card texts (Droplet of Insanity): every client text path reads the card's record text through
            // CardTextBuilder.GetCardRecordTextInHand(cardId) (GetRawCardTextInHand and the Assemble path both call it), so
            // one prefix covers hand, play, tooltips and the Duels screens. It is not the 4-byte wrapper, which Mono may inline.
            var record = AccessTools.Method(AccessTools.TypeByName("CardTextBuilder"), "GetCardRecordTextInHand", new[] { typeof(string) });
            if (record == null) throw new MissingMethodException("CardTextBuilder.GetCardRecordTextInHand");
            harmony.Patch(record, prefix: DuelsPlugin.Patch(typeof(DuelsCardText), "CustomRawText"));
            // SoloStone-custom card NAMES (0.12, Savage Instincts): outside a match the client reads EntityDef.GetName()
            // (cached name, 26 IL bytes, not inlined by Mono); in a match Entity.GetName() builds it through
            // CardTextBuilder.GetDefaultCardName(EntityDef). Both are answered for the custom card ids only.
            var defName = AccessTools.Method(typeof(EntityDef), "GetName", Type.EmptyTypes);
            var defaultName = AccessTools.Method(AccessTools.TypeByName("CardTextBuilder"), "GetDefaultCardName", new[] { typeof(EntityDef) });
            if (defName == null || defaultName == null) throw new MissingMethodException("EntityDef.GetName / CardTextBuilder.GetDefaultCardName");
            harmony.Patch(defName, postfix: DuelsPlugin.Patch(typeof(DuelsCardText), "CustomDefName"));
            harmony.Patch(defaultName, prefix: DuelsPlugin.Patch(typeof(DuelsCardText), "CustomDefaultName"));
            return "improving treasure text, custom card text and names";
        }

        /// <summary>The run's value for this card, or null outside a Duels run / for other cards.</summary>
        internal static int? RunValue(string cardId)
        {
            var plugin = DuelsPlugin.Instance;
            if (plugin == null || plugin.Content == null || plugin.Runs == null || cardId == null) return null;
            return plugin.Content.Upgrades.DisplayValue(cardId, plugin.Runs.Current);   // 0.34.0: one calculation with the match
        }

        /// <summary>Card id -> custom raw text (SoloStone redesigns of Duels-only cards).</summary>
        internal static readonly System.Collections.Generic.Dictionary<string, string> CustomTexts = new System.Collections.Generic.Dictionary<string, string>
        {
            { SoloStoneMods.Duels.Content.IlluciaContent.DropletOfInsanity, SoloStoneMods.Duels.Content.IlluciaContent.DropletText },
        };

        private static bool CustomRawText(string __0, ref string __result)
        {
            string text;
            if (__0 == null || !(CustomTexts.TryGetValue(__0, out text) || SoloStoneMods.Duels.Content.ContentRegistry.CustomTexts.TryGetValue(__0, out text))) return true;
            __result = text;
            return false;
        }

        internal static int NamesRewritten;

        private static string CustomName(EntityDef def)
        {
            string name;
            if (def == null) return null;
            var id = def.GetCardId();
            return id != null && SoloStoneMods.Duels.Content.ContentRegistry.CustomNames.TryGetValue(id, out name) ? name : null;
        }

        private static void CustomDefName(EntityDef __instance, ref string __result)
        {
            try { var name = CustomName(__instance); if (name != null) { __result = name; NamesRewritten++; } } catch (Exception) { }
        }

        private static bool CustomDefaultName(EntityDef __0, ref string __result)
        {
            try { var name = CustomName(__0); if (name == null) return true; __result = name; NamesRewritten++; return false; }
            catch (Exception) { return true; }
        }

        private static bool BuildFromDef(EntityDef __0, ref string __result)
        {
            try
            {
                if (__0 == null) return true;
                int? value = RunValue(__0.GetCardId());
                if (value == null) return true;
                var raw = rawText.Invoke(null, new object[] { __0.GetCardId() }) as string;
                if (string.IsNullOrEmpty(raw) || raw.IndexOf('@') < 0) return true;
                __result = (string)transform.Invoke(null, new object[] { raw.Replace("@", value.Value.ToString()), null });
                Rewritten++;
                return false;
            }
            catch (Exception) { return true; }
        }
    }
}
