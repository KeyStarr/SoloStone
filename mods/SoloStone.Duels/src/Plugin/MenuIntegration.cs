using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// The main menu's Fan-made modes slot. SoloStone shows the Battlegrounds button there relabelled "Fan-made modes" and keeps
    /// it inert (NativeHomeUI.LabelFanModes / DisableMode / IsUnavailableMode, tooltip "Not done yet! In the backlog").
    /// This class re-labels that same native button "Duels", keeps it enabled and routes its press to the Duels screen.
    /// Nothing is removed: with Menu.DuelsInThirdSlot = false SoloStone's own behaviour returns unchanged.
    /// The Fan-made modes face has no functionality behind it in SoloStone 0.1.0, so no feature is displaced.
    /// </summary>
    internal sealed class MenuIntegration
    {
        internal const string Label = "Duels";
        private static DuelsPlugin plugin;
        private static PropertyInfo labelText;

        internal MenuIntegration(DuelsPlugin owner, Harmony harmony)
        {
            plugin = owner;
            var home = owner.SoloStone.GetType("NativeHomeUI", true);
            harmony.Patch(DuelsPlugin.Method(home, "DisableMode", typeof(Box), typeof(BoxMenuButton)), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "KeepButton"));
            harmony.Patch(DuelsPlugin.Method(home, "IsUnavailableMode", typeof(Box), typeof(PegUIElement)), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "Available"));
            harmony.Patch(DuelsPlugin.Method(home, "LabelFanModes", typeof(Box), typeof(Action<string>)), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "LabelDuels"));
            harmony.Patch(DuelsPlugin.Method(typeof(Box), "OnButtonPressed", typeof(UIEvent)), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "Pressed"));
            harmony.Patch(DuelsPlugin.Method(typeof(Box), "OnBattleGroundsButtonPressed", typeof(UIEvent)), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "BattlegroundsPressed"));
            harmony.Patch(DuelsPlugin.Method(typeof(Box), "OnButtonMouseOver", typeof(UIEvent)), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "MouseOver"));
            // The slot is the Battlegrounds BoxScrollButton: on hover it pops up a scroll that, with Battlegrounds offline, shows
            // its deactivated face "Temporarily unavailable". Duels shows a tooltip instead of that pop-up.
            harmony.Patch(DuelsPlugin.Method(typeof(BoxScrollButton), "TriggerOver", new System.Type[0]), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "ScrollOver"));
            harmony.Patch(DuelsPlugin.Method(typeof(BoxScrollButton), "TriggerOut", new System.Type[0]), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "ScrollOut"));
            harmony.Patch(DuelsPlugin.Method(typeof(BoxScrollButton), "SetDisabledVisuals", new System.Type[0]), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "SkipForDuels"));
            // BoxScrollButton.TriggerPress/TriggerRelease only dispatch clicks when the slot's server feature flag
            // (Battlegrounds) is on, which is never the case offline: report the feature active for the Duels slot only.
            harmony.Patch(DuelsPlugin.Method(typeof(BoxScrollButton), "IsFeatureActive", new System.Type[0]), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "FeatureActive"));
            harmony.Patch(DuelsPlugin.Method(typeof(BoxScrollButton), "CanDownloadMode", new System.Type[0]), prefix: DuelsPlugin.Patch(typeof(MenuIntegration), "NoDownload"));
            // SoloStone's home setup calls Box.DisableAllButtons() and re-enables only Play: enable the Duels slot right after it.
            var probe = owner.SoloStone.GetType("NativeUIProbe", true);
            harmony.Patch(DuelsPlugin.Method(probe, "ConfigureHomeButtons", typeof(Box), typeof(bool)), postfix: DuelsPlugin.Patch(typeof(MenuIntegration), "AfterHomeButtons"));
        }

        private static bool Active { get { return plugin != null && plugin.MenuEntry.Value; } }

        private static bool IsDuelsButton(Box box, PegUIElement element)
        {
            return Active && box != null && element != null && ReferenceEquals(element, box.m_BattleGroundsButton);
        }

        // ---- patches -------------------------------------------------------------------------------------------------

        private static bool KeepButton(Box __0, BoxMenuButton __1) { return !IsDuelsButton(__0, __1); }

        private static bool Available(Box __0, PegUIElement __1, ref bool __result)
        {
            if (!IsDuelsButton(__0, __1)) return true;
            __result = false;
            return false;
        }

        private static bool LabelDuels(Box __0)
        {
            if (!Active || __0 == null || __0.m_BattleGroundsButton == null) return true;
            SetLabel(__0.m_BattleGroundsButton);
            return false;
        }

        private static bool Pressed(Box __instance, UIEvent __0)
        {
            if (__0 == null || !IsDuelsButton(__instance, __0.GetElement())) return true;
            DuelsPlugin.Log("menu: Duels pressed");
            plugin.Screen.OpenFromMenu();
            return false;
        }

        private static bool BattlegroundsPressed(Box __instance)
        {
            if (!Active) return true;
            plugin.Screen.OpenFromMenu();
            return false;
        }

        private static bool MouseOver(Box __instance, UIEvent __0)
        {
            return __0 == null || !IsDuelsButton(__instance, __0.GetElement());
        }

        private static bool IsDuelsScroll(BoxScrollButton button)
        {
            var box = Box.Get();
            return Active && box != null && button != null && ReferenceEquals(button, box.m_BattleGroundsButton);
        }

        private static bool SkipForDuels(BoxScrollButton __instance) { return !IsDuelsScroll(__instance); }

        private static bool NoDownload(BoxScrollButton __instance, ref bool __result)
        {
            if (!IsDuelsScroll(__instance)) return true;
            __result = false;   // no Battlegrounds download icon/progress on the Duels slot
            return false;
        }

        private static bool FeatureActive(BoxScrollButton __instance, ref bool __result)
        {
            if (!IsDuelsScroll(__instance)) return true;
            __result = true;
            return false;
        }

        private static bool ScrollOver(BoxScrollButton __instance)
        {
            if (!IsDuelsScroll(__instance)) return true;
            var tip = __instance.GetComponent<TooltipZone>();
            if (tip != null && Box.Get().IsInStateWithButtons())
            {
                string desc = GameStrings.Get("GLUE_GAME_MODES_POPUP_PVPDR_DESC");
                if (string.IsNullOrEmpty(desc) || desc == "GLUE_GAME_MODES_POPUP_PVPDR_DESC") desc = "Loot, draft, and fight for glory!";
                tip.ShowBoxTooltip(Label, desc);
            }
            return false;
        }

        private static bool ScrollOut(BoxScrollButton __instance)
        {
            if (!IsDuelsScroll(__instance)) return true;
            var tip = __instance.GetComponent<TooltipZone>();
            if (tip != null) tip.HideTooltip();
            return false;
        }

        private static void AfterHomeButtons(Box __0)
        {
            if (!Active || __0 == null || __0.m_BattleGroundsButton == null) return;
            Enable(__0, __0.m_BattleGroundsButton, true);
        }

        private static readonly System.Reflection.FieldInfo pressDisabled = AccessTools.Field(typeof(Box), "OnPressDisabledButtons");

        /// <summary>Enables the slot the way the Box itself does (removes it from the Box's press/hover-disabled sets, turns
        /// press/release back on, restores the active plate material); a bare PegUIElement.SetEnabled is not enough.</summary>
        private static void Enable(Box box, BoxMenuButton button, bool log)
        {
            var disabled = pressDisabled == null ? null : pressDisabled.GetValue(box) as System.Collections.Generic.HashSet<PegUIElement>;
            bool needs = !button.IsEnabled(UIEventType.PRESS) || (disabled != null && disabled.Contains(button));
            if (!button.gameObject.activeSelf) { button.gameObject.SetActive(true); needs = true; }
            if (needs)
            {
                box.SetBoxButtonInteractions(true, button, false);
                if (disabled != null && disabled.Contains(button)) ForceEnable(box, button);   // railroad (new-player lock) refused it
                if (log) DuelsPlugin.Log("menu: Fan-made modes slot enabled as Duels (press=" + button.IsEnabled(UIEventType.PRESS)
                    + ", blocked=" + (disabled != null && disabled.Contains(button)) + ")");
            }
            SetLabel(button);
        }

        private static readonly System.Reflection.FieldInfo hoverDisabled = AccessTools.Field(typeof(Box), "OnHoverDisabledButtons");
        private static readonly System.Reflection.MethodInfo activeMaterial = AccessTools.Method(typeof(Box), "get_ActiveBoxButtonMaterial");

        /// <summary>The enable branch of Box.SetBoxButtonInteractions, without the new-player railroad check.</summary>
        private static void ForceEnable(Box box, BoxMenuButton button)
        {
            var press = pressDisabled.GetValue(box) as System.Collections.Generic.HashSet<PegUIElement>;
            var hover = hoverDisabled == null ? null : hoverDisabled.GetValue(box) as System.Collections.Generic.HashSet<PegUIElement>;
            if (press != null) press.Remove(button);
            if (hover != null) hover.Remove(button);
            button.SetEnabled(UIEventType.PRESS, true);
            button.SetEnabled(UIEventType.RELEASE, true);
            button.SetEnabled(UIEventType.ROLLOVER, true);
            button.SetEnabled(UIEventType.ROLLOUT, true);
            button.EnableHoverSpell();
            button.EnablePressSpell();
            var material = activeMaterial == null ? null : activeMaterial.Invoke(box, null) as Material;
            if (material != null) button.SetButtonMaterial(material);
        }

        // ---- upkeep --------------------------------------------------------------------------------------------------

        /// <summary>Every frame at the HUB: the button visible, enabled and labelled (native refreshes rewrite all three).</summary>
        internal void Tick()
        {
            if (!Active || !SceneMgr.IsInitialized() || SceneMgr.Get().GetMode() != SceneMgr.Mode.HUB) return;
            var box = Box.Get();
            if (box == null || box.m_BattleGroundsButton == null || !box.IsInStateWithButtons()) return;
            Enable(box, box.m_BattleGroundsButton, false);
        }

        private static void SetLabel(BoxMenuButton button)
        {
            var label = Traverse.Create(button).Field("m_TextMesh").GetValue();
            if (label == null) return;
            if (labelText == null) labelText = label.GetType().GetProperty("Text", BindingFlags.Public | BindingFlags.Instance);
            if (labelText != null && !Equals(labelText.GetValue(label, null), Label)) labelText.SetValue(label, Label, null);
        }
    }
}
