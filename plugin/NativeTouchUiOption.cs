using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Set the screen before the client selects its assets. Input follows the active device in every layout.
internal static class NativeTouchUiOption
{
    private static readonly FieldInfo ResolvedField = AccessTools.Field(typeof(PlatformDependentValue<bool>), "resolved");
    private static readonly FieldInfo IsTouchModeField = AccessTools.Field(typeof(UniversalInputManager), "m_isTouchMode");
    private static readonly TouchInputSwitch inputSwitch = new TouchInputSwitch();
    private static int lastSyncFrame = -1;
    private static bool warnedInputSync;
    private static TouchUiSettings settings;
    private static ManualLogSource log;
    private static string running = TouchUiMode.Desktop;
    private static UIBButton button;
    private static GameObject miniHandPress;

    internal static UIBButton OptionsButton => NativeOptionsPanels.OnScreen(button) ? button : null;
    internal static bool Available => settings != null;
    internal static string Running => running;

    internal static void Initialize(Harmony harmony, ManualLogSource logger, ConfigFile file)
    {
        log = logger;
        ScreenCategory previousScreen = default;
        bool applied = false;
        try
        {
            settings = new TouchUiSettings(file);
            running = settings.Mode;
            MethodInfo updateInput = AccessTools.Method(typeof(UniversalInputManager), "UpdateInput", Type.EmptyTypes)
                ?? throw new MissingMethodException("UniversalInputManager", "UpdateInput");
            MethodInfo mouseInputUpdate = AccessTools.Method(typeof(PegUI), "MouseInputUpdate", Type.EmptyTypes)
                ?? throw new MissingMethodException("PegUI", "MouseInputUpdate");
            harmony.Patch(updateInput, prefix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(BeforeUpdateInput)));
            harmony.Patch(mouseInputUpdate, prefix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(BeforeMouseInputUpdate)));
            if (TouchUiMode.IsActive(running))
            {
                MethodInfo recompute = AccessTools.Method(typeof(PlatformSettings), "RecomputeDeviceSettings", Type.EmptyTypes)
                    ?? throw new MissingMethodException("PlatformSettings", "RecomputeDeviceSettings");
                harmony.Patch(recompute, postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterRecompute)));
                previousScreen = PlatformSettings.s_screen;
                applied = true;
                Apply(running);
                try
                {
                    harmony.Patch(AccessTools.Method(typeof(OptionsMenu), "Awake", Type.EmptyTypes),
                        transpiler: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(PatchGraphicsSetup)));
                }
                catch (Exception error) { log?.LogWarning("UI_MODE graphics options unavailable: " + error.Message); }
                try
                {
                    MethodInfo scrollAwake = AccessTools.Method(typeof(UIBScrollable), "Awake", Type.EmptyTypes)
                        ?? throw new MissingMethodException("UIBScrollable", "Awake");
                    harmony.Patch(scrollAwake, postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(EnableDragScroll)));
                }
                catch (Exception error) { log?.LogWarning("UI_MODE drag scroll unavailable: " + error.Message); }
                if (TouchUiMode.UsesPhoneScreen(running))
                {
                    try
                    {
                        harmony.Patch(AccessTools.Method(typeof(InputManager), "HandleLeftMouseUp", Type.EmptyTypes),
                            transpiler: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(PatchMiniHandRelease)));
                        harmony.Patch(AccessTools.Method(typeof(InputManager), "HandleLeftMouseDown", Type.EmptyTypes),
                            postfix: new HarmonyMethod(typeof(NativeTouchUiOption), nameof(AfterMiniHandPress)));
                    }
                    catch (Exception error) { log?.LogWarning("UI_MODE mini-hand unavailable: " + error.Message); }
                }
            }
            log?.LogInfo("UI_MODE mode=" + running + " screen=" + PlatformSettings.s_screen
                + " input=" + PlatformSettings.s_input + " os=" + PlatformSettings.s_os);
        }
        catch (Exception error)
        {
            if (applied)
            {
                try
                {
                    PlatformSettings.s_screen = previousScreen;
                    ResetCachedValue(UniversalInputManager.UsePhoneUI);
                }
                catch (Exception) { }
            }
            settings = null;
            running = TouchUiMode.Desktop;
            log?.LogWarning("UI_MODE unavailable, keeping default PC UI: " + error.Message);
        }
    }

    private static void AfterRecompute()
    {
        try
        {
            if (TouchUiMode.IsActive(running)) Apply(running);
        }
        catch (Exception error)
        {
            log?.LogWarning("UI_MODE reapply failed: " + error.Message);
        }
    }

    private static void Apply(string mode)
    {
        if (TouchUiMode.UsesPhoneScreen(mode)) PlatformSettings.s_screen = ScreenCategory.Phone;
        else if (TouchUiMode.UsesTabletScreen(mode)) PlatformSettings.s_screen = ScreenCategory.Tablet;
        else return;

        ResetCachedValue(UniversalInputManager.UsePhoneUI);
    }

    private static void BeforeUpdateInput() => SyncInputMode();
    private static void BeforeMouseInputUpdate() => SyncInputMode();

    private static ZoneHand CollapsedHandForClick(InputManager input)
    {
        if (!UniversalInputManager.UsePhoneUI || !input.UseHandEnlarge() || input.GetHeldCard() != null
            || input.GetBattlecrySourceCard() != null) return null;
        var hand = input.GetFriendlyHand();
        if (hand == null || hand.HandEnlarged()) return null;
        var game = GameState.Get();
        if (game == null || game.IsMulliganManagerActive() || game.IsMulliganPhaseNowOrPending() || game.IsGameOver()) return null;
        var mode = game.GetResponseMode();
        if (mode != GameState.ResponseMode.OPTION && mode != GameState.ResponseMode.NONE) return null;
        var choices = ChoiceCardMgr.Get();
        return choices != null && !choices.IsFriendlyShown() && choices.GetSubOptionParentCard() == null ? hand : null;
    }

    private static void AfterMiniHandPress(InputManager __instance, bool ___m_dragging, GameObject ___m_lastObjectTwoFingerDown,
        GameObject ___m_lastObjectMousedDown)
    {
        miniHandPress = null;
        if (!__instance.LeftMouseButtonDown || ___m_dragging || ___m_lastObjectTwoFingerDown != null || ___m_lastObjectMousedDown == null) return;
        var hand = CollapsedHandForClick(__instance);
        if (hand == null) return;
        var standIn = ___m_lastObjectMousedDown.GetComponent<CardStandIn>();
        var card = standIn != null ? standIn.linkedCard : ___m_lastObjectMousedDown.GetComponent<Card>();
        if (card != null && card.GetZone() == hand) miniHandPress = ___m_lastObjectMousedDown;
    }

    private static bool IsMiniHandClick(InputManager input, GameObject pressed, ref RaycastHit hit, bool wasDrag)
    {
        bool matchesPress = pressed != null && pressed == miniHandPress;
        miniHandPress = null;
        if (wasDrag || !matchesPress) return false;
        var hand = CollapsedHandForClick(input);
        if (hand == null) return false;
        var upStandIn = hit.transform.GetComponentInParent<CardStandIn>();
        var upCard = upStandIn != null ? upStandIn.linkedCard : hit.transform.GetComponentInParent<Actor>()?.GetCard();
        return upCard != null && upCard.GetZone() == hand;
    }

    // Branch around card dispatch only. The client owns release cleanup, cancellation, other controls and drag/drop.
    private static IEnumerable<CodeInstruction> PatchMiniHandRelease(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var code = instructions.ToList();
        var pressed = AccessTools.Field(typeof(InputManager), "m_lastObjectMousedDown");
        var drag = AccessTools.Field(typeof(InputManager), "m_lastInputDrag");
        var touched = AccessTools.Field(typeof(InputManager), "m_touchedDownOnSmallHand");
        var show = AccessTools.Method(typeof(InputManager), "ShowPhoneHand", Type.EmptyTypes);
        var packClick = AccessTools.Method(typeof(GameOpenPack), "HandleClick", Type.EmptyTypes);
        int save = code.FindIndex(op => op.LoadsField(pressed));
        int pack = code.FindIndex(op => op.Calls(packClick));
        int hit = pack + 2;
        if (save < 0 || save + 1 >= code.Count || code[save + 1].opcode != OpCodes.Stloc_0
            || pack <= save || pack != code.FindLastIndex(op => op.Calls(packClick)) || hit + 1 >= code.Count
            || (code[pack + 1].opcode != OpCodes.Br && code[pack + 1].opcode != OpCodes.Br_S)
            || (code[hit].opcode != OpCodes.Ldloca_S && code[hit].opcode != OpCodes.Ldloca)
            || !code[hit + 1].Calls(AccessTools.PropertyGetter(typeof(RaycastHit), nameof(RaycastHit.transform)))
            || drag?.FieldType != typeof(bool) || touched?.FieldType != typeof(bool) || show?.ReturnType != typeof(void))
            throw new InvalidOperationException("Unsupported mini-hand release dispatch");

        var originalHit = code[hit];
        var first = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(originalHit);
        var nativeDispatch = generator.DefineLabel();
        originalHit.labels.Add(nativeDispatch);
        code.InsertRange(hit, new[] {
            first, new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(originalHit.opcode, originalHit.operand),
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, drag),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(NativeTouchUiOption), nameof(IsMiniHandClick))),
            new CodeInstruction(OpCodes.Brfalse, nativeDispatch),
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldc_I4_0), new CodeInstruction(OpCodes.Stfld, touched),
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Call, show),
            new CodeInstruction(OpCodes.Br, code[pack + 1].operand)
        });
        return code;
    }

    private static void EnableDragScroll(UIBScrollable __instance)
    {
        try
        {
            if (__instance != null && TouchUiMode.IsActive(running)) __instance.m_ScrollOnMouseDrag = true;
        }
        catch (Exception) { }
    }

    private static bool PcTouchGraphics => PlatformSettings.s_os == OSCategory.PC && TouchUiMode.IsActive(running);

    private static IEnumerable<CodeInstruction> PatchGraphicsSetup(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var phone = AccessTools.Field(typeof(UniversalInputManager), nameof(UniversalInputManager.UsePhoneUI));
        var resolution = AccessTools.Field(typeof(OptionsMenu), nameof(OptionsMenu.m_graphicsRes));
        var choices = AccessTools.Method(typeof(OptionsMenu), "GetGoodGraphicsResolution", Type.EmptyTypes);
        int i = phone == null ? -1 : code.FindIndex(op => op.LoadsField(phone));
        int list = choices?.ReturnType == typeof(List<GraphicsResolution>) ? code.FindIndex(op => op.Calls(choices)) : -1;
        if (i < 0 || i + 4 >= code.Count || resolution == null || i != code.FindLastIndex(op => op.LoadsField(phone))
            || code[i + 1].opcode != OpCodes.Call || !(code[i + 1].operand is MethodInfo read)
            || read.DeclaringType != typeof(PlatformDependentValue<bool>) || read.Name != "op_Implicit"
            || (code[i + 2].opcode != OpCodes.Brtrue && code[i + 2].opcode != OpCodes.Brtrue_S)
            || code[i + 3].opcode != OpCodes.Ldarg_0 || !code[i + 4].LoadsField(resolution)
            || list <= i + 4 || list != code.FindLastIndex(op => op.Calls(choices)))
        {
            log?.LogWarning("UI_MODE unsupported Options graphics setup");
            return code;
        }

        code[i].opcode = OpCodes.Ldarg_0;
        code[i].operand = null;
        code[i + 1].operand = ((Func<OptionsMenu, bool>)SkipGraphicsSetup).Method;
        code.Insert(list + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(NativeTouchUiOption), nameof(Include720p))));
        return code;
    }

    private static bool SkipGraphicsSetup(OptionsMenu menu)
    {
        if (!PcTouchGraphics) return UniversalInputManager.UsePhoneUI;
        if (menu.m_graphicsRes == null || menu.m_graphicsQuality == null || menu.m_fullScreenCheckbox == null)
        {
            log?.LogWarning("UI_MODE graphics controls missing from Options");
            return true;
        }
        menu.m_graphicsRes.gameObject.SetActive(true);
        menu.m_graphicsQuality.gameObject.SetActive(true);
        menu.m_fullScreenCheckbox.gameObject.SetActive(true);
        return false;
    }

    private static List<GraphicsResolution> Include720p(List<GraphicsResolution> choices)
    {
        if (!PcTouchGraphics) return choices;
        var mode = GraphicsResolution.list.Find(r => r.x == 1280 && r.y == 720);
        if (mode != null && !choices.Contains(mode)) choices.Add(mode);
        return choices;
    }

    private static void SyncInputMode()
    {
        try
        {
            int frame = Time.frameCount;
            if (frame == lastSyncFrame || settings == null) return;
            lastSyncFrame = frame;
            var input = UniversalInputManager.Get();
            if (input == null || IsTouchModeField == null) return;

            var mouse = Input.mousePosition;
            bool down = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
            bool held = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
            bool wantTouch = inputSwitch.Update(Input.touchCount, down, held, mouse.x, mouse.y, Input.mouseScrollDelta.y, Time.unscaledTime);
            if (input.IsTouchMode() != wantTouch) IsTouchModeField.SetValue(input, wantTouch);
        }
        catch (Exception error)
        {
            if (warnedInputSync) return;
            warnedInputSync = true;
            log?.LogWarning("UI_MODE input sync failed: " + error.Message);
        }
    }

    private static void ResetCachedValue(PlatformDependentValue<bool> value)
    {
        if (value == null || ResolvedField == null) return;
        ResolvedField.SetValue(value, false);
    }

    internal static void Attach(UIBButton plank)
    {
        if (settings == null) throw new InvalidOperationException("UI Mode settings unavailable");
        NativeButtonKit.Fit(plank, 1f);
        plank.AddEventListener(UIEventType.RELEASE, _ => Cycle());
        button = plank;
        Sync();
    }

    internal static void Sync()
    {
        try
        {
            if (button != null && settings != null)
                button.SetText(TouchUiMode.Label(running, settings.Mode));
        }
        catch (Exception error)
        {
            log?.LogWarning("UI_MODE sync: " + error.Message);
        }
    }

    private static void Cycle()
    {
        try
        {
            if (settings == null) return;
            string next = TouchUiMode.Next(settings.Mode);
            settings.Set(next);
            log?.LogInfo("UI_MODE next=" + next + " running=" + running + " applies=next-start");
        }
        catch (Exception error)
        {
            log?.LogWarning("UI_MODE not saved: " + error.Message);
        }
        Sync();
    }
}
