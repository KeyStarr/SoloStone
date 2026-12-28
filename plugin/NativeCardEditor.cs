using System;
using System.Collections.Generic;
using BepInEx.Logging;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using UnityEngine;
using EngineCard = SabberStoneCore.Model.Card;

// The card editor: the player's own numbers for a card, changed in game and played everywhere afterwards (CardOverrides).
//
// Right-clicking a card in the Collection opens its native detail view (CraftingManager's crafting mode). While that view
// shows a card this panel opens beside it for that card only, leaving the big card visible. Closing the detail view saves.
// Keyboard only, as before: the panel sits over the native Collection, whose buttons read the mouse through the game's own
// input, so clickable IMGUI controls would also click whatever is behind. Keys while a card detail is open:
//   Tab / Shift+Tab next / previous field
//   Left / Right change the field (Shift = by five); in Text, change the picked number
//   Up / Down in Text pick which number in the description; R resets the field, Shift+R the whole card
//   Enter save and hide the panel; F2 hide / show it; Esc closes the native detail view and saves
// The card shown is CraftingManager's shown card: exactly the card the player right-clicked and is looking at.
// Every value goes through CardEditorModel's clamps; nothing here can write an impossible card.
internal static class NativeCardEditor
{
    private const string SpellDamageSuffix = " @spelldmg";

    private static ManualLogSource log;
    private static bool failed, panelShown, dirty;
    private static EngineCard card;
    private static string cardId;
    private static int[] fields = Array.Empty<int>();
    private static int field, styleSize;
    private static GUIStyle title, nameStyle, subtitle, body, label, labelChosen, value, valueChosen, hint, hintOneLine;

    internal static void Initialize(ManualLogSource logger) { log = logger; }

    // Called from OfflineProbe.Update, once per frame.
    internal static void Tick()
    {
        if (log == null || failed) return;
        try
        {
            bool detail = false;
            try { detail = CraftingManager.IsInitialized && CraftingManager.GetIsInCraftingMode(); }
            catch { /* a scene without a CraftingManager is simply not a card detail */ }
            if (!detail)
            {
                if (card != null) LeaveDetail();
                return;
            }
            if (card == null)
            {
                // ShownCardId is what the native big card draws. It can be null for the first frame after the detail opens.
                string id = NativeClientApi.ShownCardId();
                if (!Show(id)) return;
            }
            if (Input.GetKeyDown(KeyCode.F2)) TogglePanel();
            if (panelShown) Step();
        }
        catch (Exception error)
        {
            failed = true;
            log?.LogWarning("CARD_EDITOR disabled for the session: " + error.GetType().Name + ": " + error.Message);
        }
    }

    private static bool Show(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        EngineCard found;
        try { found = Cards.FromId(id); }
        catch (KeyNotFoundException) { return false; }
        if (found == null) return false;
        card = found;
        cardId = id;
        fields = FieldsFor(found);
        panelShown = true;
        dirty = false;
        field = 0;
        log?.LogInfo("CARD_EDITOR opened for " + id + " from its card detail");
        return true;
    }

    private static void LeaveDetail()
    {
        bool hadEdits = dirty;
        Save();
        log?.LogInfo("CARD_EDITOR closed detail for " + (cardId ?? "?") + (hadEdits ? " (saved)" : ""));
        panelShown = false;
        card = null;
        cardId = null;
        field = 0;
    }

    private static void TogglePanel()
    {
        if (panelShown) { Save(); panelShown = false; return; }
        panelShown = true;
    }

    private static void Save()
    {
        if (!dirty) return;
        dirty = false;
        CardOverrideHost.Save();
        log?.LogInfo("CARD_EDITOR saved " + CardOverrides.Rows.Count + " edited card(s)");
    }

    private static void Step()
    {
        if (card == null) return;
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            int at = Array.IndexOf(fields, field);
            if (at < 0) at = 0;
            at = (at + (shift ? fields.Length - 1 : 1)) % fields.Length;
            field = fields[at];
        }
        if (Input.GetKeyDown(KeyCode.LeftArrow)) Change(-(shift ? 5 : 1));
        if (Input.GetKeyDown(KeyCode.RightArrow)) Change(shift ? 5 : 1);
        if (Input.GetKeyDown(KeyCode.R)) Reset();
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            Save();
            panelShown = false;
        }
    }

    private static int[] FieldsFor(EngineCard current)
    {
        bool stats = current.Type == CardType.MINION || current.Type == CardType.WEAPON || current.Type == CardType.LOCATION;
        var effects = CardEffectCatalog.For(current.Id);
        var result = new int[(stats ? 3 : 1) + effects.Length];
        int at = 0;
        result[at++] = 0;
        if (stats) { result[at++] = 1; result[at++] = 2; }
        for (int i = 0; i < effects.Length; i++) result[at++] = 3 + i;
        return result;
    }

    private static CardEffectCatalog.Slot EffectSlot(int value)
    {
        if (card == null) return null;
        var slots = CardEffectCatalog.For(card.Id);
        int at = value - 3;
        return at >= 0 && at < slots.Length ? slots[at] : null;
    }

    private static void Change(int delta)
    {
        if (card == null) return;
        CardOverrides.Effective(card.Id, out int cost, out int attack, out int health, out _);
        switch (field)
        {
            case 0: CardOverrides.Set(card.Id, CardEditorModel.Step(cost, delta, CardEditorModel.MinCost, CardEditorModel.MaxCost), null, null); break;
            case 1: CardOverrides.Set(card.Id, null, CardEditorModel.Step(attack, delta, CardEditorModel.MinAttack, CardEditorModel.MaxAttack), null); break;
            case 2: CardOverrides.Set(card.Id, null, null, CardEditorModel.Step(health, delta, CardEditorModel.MinHealth, CardEditorModel.MaxHealth)); break;
            default:
            {
                var slot = EffectSlot(field);
                if (slot == null) break;
                int value = CardOverrides.Effect(card.Id, slot.Key, slot.Shipped);
                CardOverrides.SetEffect(card.Id, slot.Key, CardEditorModel.Step(value, delta, slot.Min, slot.Max), slot.Shipped);
                break;
            }
        }
        dirty = true;
    }

    private static void Reset()
    {
        if (card == null) return;
        bool all = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (all) { CardOverrides.Reset(card.Id); dirty = true; return; }
        switch (field)
        {
            case 0: CardOverrides.Set(card.Id, card.PrintedCost, null, null); break;
            case 1: CardOverrides.Set(card.Id, null, card.PrintedAttack, null); break;
            case 2: CardOverrides.Set(card.Id, null, null, card.PrintedHealth); break;
            default:
            {
                var slot = EffectSlot(field);
                if (slot != null) CardOverrides.ClearEffect(card.Id, slot.Key);
                break;
            }
        }
        dirty = true;
    }

    private static string ShippedText(EngineCard current)
    {
        string text = current?.Text;
        if (text != null && text.EndsWith(SpellDamageSuffix, StringComparison.Ordinal))
            text = text.Substring(0, text.Length - SpellDamageSuffix.Length);
        return text ?? "";
    }

    private static string Text(EngineCard current)
    {
        if (current == null) return "";
        string locale = LocalNativeText.ClientLocale();
        try
        {
            string nativeId = NativeMatch.TransportCardId(current.Id);
            var probe = ClientBridge.RawCardTextProbe(nativeId);
            if (probe != null && probe.TryGetValue("text", out object raw) && raw is string shown && !string.IsNullOrEmpty(shown))
                return shown;
            // Classic bypasses the localized facts for its own text; still use a translation when one exists, never the English engine template.
            string unlocked = LocalNativeText.RawFor(nativeId, locale);
            if (!string.IsNullOrEmpty(unlocked))
            {
                unlocked = TextUtils.GetDefaultTextVariant(LocalNativeText.NormalizeRawText(unlocked));
                if (!string.IsNullOrEmpty(unlocked)) return unlocked;
            }
        }
        catch (Exception error) { log?.LogInfo("CARD_EDITOR localized text unavailable: " + error.Message); }
        return ShippedText(current);
    }

    // ---- drawing ---------------------------------------------------------------------------------------------------
    private static void BuildStyles(int size)
    {
        var ink = new Color(0.97f, 0.92f, 0.82f, 1f);
        var gold = new Color(1f, 0.82f, 0.45f, 1f);
        var muted = new Color(0.71f, 0.65f, 0.54f, 0.96f);
        title = new GUIStyle(GUI.skin.label) { fontSize = size + 5, wordWrap = false, clipping = TextClipping.Clip };
        nameStyle = new GUIStyle(GUI.skin.label) { fontSize = size + 1, wordWrap = false, clipping = TextClipping.Clip };
        subtitle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(10, size - 4), wordWrap = false, clipping = TextClipping.Clip };
        body = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true };
        label = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = false };
        labelChosen = new GUIStyle(label);
        value = new GUIStyle(GUI.skin.label) { fontSize = size + 2, wordWrap = false };
        valueChosen = new GUIStyle(value);
        hint = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(10, size - 4), wordWrap = true };
        hintOneLine = new GUIStyle(hint) { wordWrap = false };
        title.normal.textColor = gold;
        nameStyle.normal.textColor = ink;
        subtitle.normal.textColor = muted;
        body.normal.textColor = ink;
        label.normal.textColor = muted;
        labelChosen.normal.textColor = gold;
        value.normal.textColor = ink;
        valueChosen.normal.textColor = gold;
        hint.normal.textColor = muted;
        styleSize = size;
    }

    private static void Fill(Rect rect, Color color)
    {
        Color before = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = before;
    }

    // Called from OfflineProbe.OnGUI. Nothing here takes a click, so the native screen behind stays usable.
    internal static void Draw()
    {
        if (!panelShown || failed || card == null || Event.current.type != EventType.Repaint) return;
        try
        {
            float ui = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.6f);
            int size = Mathf.Clamp(Mathf.RoundToInt(18f * ui), 13, 30);
            if (title == null || styleSize != size) BuildStyles(size);
            var current = card;
            bool stats = current.Type == CardType.MINION || current.Type == CardType.WEAPON || current.Type == CardType.LOCATION;
            CardOverrides.Effective(current.Id, out int cost, out int attack, out int health, out _);
            string text = Text(current);
            float gap = 10f * ui;
            float pad = 22f * ui;
            float rowGap = 5f * ui;
            float rowH = size * 2.12f;
            float width = Mathf.Clamp(Screen.width * 0.25f, 420f * ui, 680f * ui);
            width = Mathf.Min(width, Screen.width - 32f * ui);
            float left = 24f * ui;
            float top = Mathf.Clamp(Screen.height * 0.13f, 24f, 180f * ui);
            float inner = width - pad * 2f;
            float titleH = size * 1.45f;
            float nameH = size * 1.6f;
            float subH = size * 1.45f;
            float labelH = Mathf.Max(10, size - 4) * 1.5f;
            float textH = Mathf.Max(size * 1.45f, body.CalcHeight(new GUIContent(text), inner - size));
            float textBlockH = size * 1.5f + textH + gap * 2f;
            string keys = LocalUiText.Get("cardEditor.keys",
                "Tab / Shift+Tab  field     Left / Right  change (Shift x5)     Up / Down  pick description number\nR  reset field     Shift+R  reset card     Enter  save & hide     F2  hide     Esc  close preview");
            float hintH = hint.CalcHeight(new GUIContent(keys), inner);
            float rowsH = rowH + (stats ? (rowH + rowGap) * 2f : 0f) + rowGap;
            var effectSlots = CardEffectCatalog.For(current.Id);
            float effectsH = effectSlots.Length == 0 ? 0f
                : size * 1.65f + 2f * ui + effectSlots.Length * (rowH + rowGap) + gap;
            float height = pad + titleH + nameH + subH + gap
                + rowsH + gap + effectsH + size * 1.8f + textBlockH + hintH + pad;
            var panel = new Rect(left, top, width, height);

            // A warm, dark card-like panel with a thin brass rim; the native card stays visible beside it.
            Fill(new Rect(panel.x + 7f * ui, panel.y + 9f * ui, panel.width, panel.height), new Color(0f, 0f, 0f, .38f));
            Fill(panel, new Color(.83f, .68f, .40f, .90f));
            Fill(new Rect(panel.x + 1.5f * ui, panel.y + 1.5f * ui, panel.width - 3f * ui, panel.height - 3f * ui),
                new Color(.095f, .075f, .055f, .965f));
            GUI.color = Color.white;

            float x = panel.x + pad, y = panel.y + pad;
            GUI.Label(new Rect(x, y, inner, titleH), LocalUiText.Get("cardEditor.title", "Card Editor"), title);
            if (dirty || HasAnyEdit(current))
                MatchOverlay.Text(new Rect(x, y, inner, titleH),
                    LocalUiText.Get("cardEditor.changed", "edited"), hintOneLine, MatchOverlay.Align.Right);
            y += titleH;
            GUI.Label(new Rect(x, y, inner, nameH), current.Name ?? "", nameStyle); y += nameH;
            GUI.Label(new Rect(x, y, inner, subH), current.Id + "   " + current.Type, subtitle); y += subH + gap;

            bool selected;
            selected = field == 0;
            DrawValueRow(x, y, inner, rowH, size, ui, selected, LocalUiText.Get("cardEditor.cost", "Cost"), cost, current.PrintedCost);
            y += rowH + rowGap;
            if (stats)
            {
                selected = field == 1;
                DrawValueRow(x, y, inner, rowH, size, ui, selected, LocalUiText.Get("cardEditor.attack", "Attack"), attack, current.PrintedAttack);
                y += rowH + rowGap;
                selected = field == 2;
                DrawValueRow(x, y, inner, rowH, size, ui, selected,
                    current.Type == CardType.WEAPON ? LocalUiText.Get("cardEditor.durability", "Durability") : LocalUiText.Get("cardEditor.health", "Health"),
                    health, current.PrintedHealth);
                y += rowH + rowGap;
            }
            y += gap;

            if (effectSlots.Length != 0)
            {
                GUI.Label(new Rect(x, y, inner, size * 1.65f),
                    LocalUiText.Get("cardEditor.effects", "Actual effect (used in matches)"), labelChosen);
                y += size * 1.65f + 2f * ui;
                for (int i = 0; i < effectSlots.Length; i++)
                {
                    var slot = effectSlots[i];
                    int value = CardOverrides.Effect(current.Id, slot.Key, slot.Shipped);
                    DrawValueRow(x, y, inner, rowH, size, ui, field == 3 + i,
                        LocalUiText.Get(slot.LabelKey, slot.EnglishLabel), value, slot.Shipped);
                    y += rowH + rowGap;
                }
                y += gap;
            }

            // The description is read-only: it is generated from the localized template and the actual effect values above.
            var textRect = new Rect(x, y, inner, size * 1.8f + textBlockH);
            GUI.Label(new Rect(x + size * .45f, y + 2f * ui, inner - size * .9f, size * 1.5f),
                LocalUiText.Get("cardEditor.text", "Description (follows actual effects)"), label);
            GUI.Label(new Rect(x + size * .45f, y + size * 1.5f + 2f * ui, inner - size * .9f, textH), text, body);
            y = textRect.y + textRect.height + gap;
            GUI.Label(new Rect(x, y, inner, hintH), keys, hint);
        }
        catch (Exception error)
        {
            failed = true;
            log?.LogWarning("CARD_EDITOR panel disabled for the session: " + error.Message);
        }
    }

    private static void DrawValueRow(float x, float y, float width, float height, int size, float ui, bool selected,
        string labelText, int current, int printed)
    {
        var row = new Rect(x, y, width, height);
        if (selected)
        {
            Fill(row, new Color(.80f, .62f, .30f, .16f));
            Fill(new Rect(row.x, row.y, 3f * ui, row.height), new Color(1f, .82f, .45f, .95f));
        }
        string baseText = printed == current ? "" : "  " + LocalUiText.Format("cardEditor.original", "original {0}", printed);
        MatchOverlay.Text(new Rect(x + size * .45f, y, width * .58f, height), labelText + baseText,
            selected ? labelChosen : label, MatchOverlay.Align.Left);
        string shown = selected ? "<  " + current + "  >" : current.ToString();
        MatchOverlay.Text(new Rect(x + width * .58f, y, width * .42f - size * .45f, height), shown,
            selected ? valueChosen : value, MatchOverlay.Align.Right);
    }

    private static bool HasAnyEdit(EngineCard current)
    {
        return current != null && CardOverrides.HasAnyEdit(current.Id);
    }
}
