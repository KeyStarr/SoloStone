using System;
using HarmonyLib;
using UnityEngine;

// Shows what the pad has selected with the client's own card glow (HighlightState), which follows the shape of the card, hero or minion.
// The client's glow for a card under the mouse is white when the card can do nothing, but nearly the same green as its neighbours' when
// it can; here a selected card that can do something is blue, and both breathe. Only the glow's material is changed: which cards glow,
// and why, stays the client's, and the client's own look is put back as soon as the card is no longer selected.
internal static class PadGlow
{
    private static readonly AccessTools.FieldRef<ActorStateMgr, HighlightState> Light = AccessTools.FieldRefAccess<ActorStateMgr, HighlightState>("m_HighlightState");
    private static readonly Color Usable = new Color(.04f, .42f, 1f, 1f);
    private const float Dim = 1.3f, Bright = 2f;
    private static Actor actor;
    private static ActorStateMgr manager;
    private static HighlightState light;
    private static Renderer renderer;
    private static ActorStateType before;
    private static Transform face;
    private static Vector3 size, given;
    private static bool lit, asked; // asked: the client showed no glow and was asked for one.

    internal static void Initialize(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(typeof(HighlightState), "ChangeState") ?? throw new MissingMethodException("HighlightState", "ChangeState"),
            postfix: new HarmonyMethod(typeof(PadGlow), nameof(Changed)));

    // A button has no glow to switch on, so the selected one swells a little, in step with the glow: its face where that is a thing of
    // its own, else all of it. `grow` is how much at the most.
    internal static bool Show(PegUIElement button, float grow, float now)
    {
        Transform selected = null;
        if (button != null) selected = button is NormalButton normal && normal.m_button != null ? normal.m_button.transform : button.transform;
        if (!ReferenceEquals(selected, face))
        {
            // Only if it still has the size it was given: the client may have gone on to another one.
            if (face != null && face.localScale == given) face.localScale = size;
            face = selected;
            if (face != null) size = given = face.localScale;
        }
        if (face == null) return false;
        if (face.localScale != given) size = face.localScale; // The client animates it: that is its size now.
        face.localScale = size * (1f + grow * (.65f + .35f * Mathf.Cos(now * 5f)));
        given = face.localScale;
        return true;
    }

    // The End Turn button grows while Y is held, until the turn ends.
    private static Transform end;
    private static Vector3 endSize;
    internal static void Hold(float progress)
    {
        if (progress > 0 && end == null)
        {
            var mesh = EndTurnButton.Get()?.m_EndTurnButtonMesh;
            if (mesh != null) { end = mesh.transform; endSize = end.localScale; }
        }
        if (end == null) return;
        end.localScale = endSize * (1f + .25f * Mathf.Clamp01(progress));
        if (progress <= 0) end = null;
    }

    // Every frame. Returns whether the selection shows; without a glow it needs another mark.
    internal static bool Show(Actor selected, float now)
    {
        if (!ReferenceEquals(selected, actor) || (actor != null && light == null)) { Leave(); Choose(selected); }
        if (light == null || renderer == null) return false;
        if (!renderer.enabled || Quiet(light.CurrentState))
        {
            // Nothing is shown for it just now (between turns, while something resolves): ask for the client's own mouse-over glow.
            if (!asked) { asked = true; before = light.CurrentState; }
            if (!manager.ChangeState(ActorStateType.CARD_MOUSE_OVER) || !renderer.enabled) { lit = false; return false; }
        }
        if (!lit) Paint();
        renderer.sharedMaterial.SetFloat("_Intensity", Mathf.Lerp(Dim, Bright, .5f + .5f * Mathf.Cos(now * 5f)));
        return true;
    }

    internal static void Clear()
    {
        Show(null, 0, 0); Hold(0);
        Leave();
    }

    private static void Leave()
    {
        if (lit && light != null && renderer != null) Copy(light.CurrentState);
        var back = asked && actor != null ? actor.GetCard() : null;
        // Outside a match there is no card to ask: put back what was there, unless the client has moved on.
        if (asked && back == null && manager != null && light != null && light.CurrentState == ActorStateType.CARD_MOUSE_OVER) manager.ChangeState(before);
        actor = null; manager = null; light = null; renderer = null; lit = asked = false;
        if (back != null) back.UpdateActorState();
    }

    private static void Choose(Actor selected)
    {
        actor = selected;
        if (selected == null) { actor = null; return; }
        manager = selected.GetActorStateMgr();
        light = manager == null ? null : Light(manager);
        renderer = light == null || light.m_RenderPlane == null ? null : light.m_RenderPlane.GetComponent<Renderer>();
    }

    private static bool Quiet(ActorStateType state) => state == ActorStateType.NONE || state == ActorStateType.CARD_IDLE || state == ActorStateType.HIGHLIGHT_OFF;

    // The client has just put its own material on the glow.
    private static void Changed(HighlightState __instance) { if (ReferenceEquals(__instance, light) && renderer != null) { lit = false; if (renderer.enabled) Paint(); } }

    private static void Paint()
    {
        lit = true;
        ActorStateType state = light.CurrentState;
        if (!Copy(ActorStateType.CARD_MOUSE_OVER)) return;
        if (state == ActorStateType.CARD_MOUSE_OVER) return;
        renderer.sharedMaterial.SetColor("_Color", Usable); renderer.sharedMaterial.SetColor("_HiColor", Usable);
    }

    // The look of a state, without the card's own outline and the glow's place among the other layers.
    private static bool Copy(ActorStateType state)
    {
        foreach (HighlightRenderState one in light.m_HighlightStates)
        {
            if (one.m_StateType != state || one.m_Material == null) continue;
            Material glow = renderer.sharedMaterial;
            Texture outline = glow.mainTexture; float seed = glow.GetFloat("_Seed"); int queue = glow.renderQueue;
            glow.CopyPropertiesFromMaterial(one.m_Material);
            glow.mainTexture = outline; glow.SetFloat("_Seed", seed); glow.renderQueue = queue;
            return true;
        }
        return false;
    }
}
