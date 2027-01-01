#if !SOLOSTONE_RELEASE
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Hearthstone.UI;
using UnityEngine;

// Exposes stable, hit-tested live UI control IDs for Duels lobby, Casual/Heroic entry popup, and 15-card deckbuilder
// so agents can drive the native Duels flow end to end via hslive ui/press.
internal static class NativeDuelsTestUi
{
    private static readonly string[] DismissTokens = {
        "close", "back", "cancel", "dismiss", "scrim", "clickcatcher", "dimmed"
    };

    internal static void Name(Action<PegUIElement, string> name, List<PegUIElement> controls, List<PegUIElementProxy> proxies)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);

        void Walk(GameObject root)
        {
            if (root == null || !root.activeInHierarchy) return;
            foreach (var el in root.GetComponentsInChildren<PegUIElement>(false))
                if (el != null && el.gameObject.activeInHierarchy) controls.Add(el);
            foreach (var clickable in root.GetComponentsInChildren<Clickable>(false))
            {
                var peg = Peg(clickable);
                if (peg != null && peg.gameObject.activeInHierarchy) controls.Add(peg);
            }
            proxies.AddRange(root.GetComponentsInChildren<PegUIElementProxy>(false));
        }

        void Add(PegUIElement el, string id)
        {
            if (el == null || !el.gameObject.activeInHierarchy || !ids.Add(id)) return;
            name(el, id);
            controls.Add(el);
        }

        void AddByName(GameObject root, string objectName, string id)
        {
            if (root == null || !root.activeInHierarchy) return;
            Transform match = root.GetComponentsInChildren<Transform>(false)
                .FirstOrDefault(t => t != null && t.gameObject.activeInHierarchy && t.name == objectName);
            if (match == null) return;
            Add(FirstControl(match.gameObject), id);
        }

        // 1. Duels Lobby overlay
        GameObject lobby = NativeDuelsLobbyUI.RootObject;
        if (lobby != null && lobby.activeInHierarchy)
        {
            Walk(lobby);
            AddByName(lobby, "Button_Play", "duels.lobby.play");
            AddByName(lobby, "Button_Back", "duels.lobby.back");
        }

        // 2. Casual / Heroic Entry Popup
        GameObject entry = NativeDuelsEntryUI.RootObject;
        if (entry != null && entry.activeInHierarchy)
        {
            Walk(entry);
            AddByName(entry, "NormalButton", "duels.entry.casual");
            AddByName(entry, "HeroicButton", "duels.entry.heroic");
            UIBButton entryBack = NativeDuelsEntryUI.BackButtonForTest;
            if (entryBack != null && entryBack.gameObject.activeInHierarchy)
            {
                Add(entryBack, "duels.entry.close");
            }
            else
            {
                Transform dismiss = entry.GetComponentsInChildren<Transform>(false)
                    .FirstOrDefault(t => t != null && t.gameObject.activeInHierarchy
                        && DismissTokens.Any(tok => t.name.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                        && FirstControl(t.gameObject) != null);
                if (dismiss != null) Add(FirstControl(dismiss.gameObject), "duels.entry.close");
            }
        }

        // 3. Active run Retire button (Phone UI kit plank or native AdventureDungeonCrawlDisplay widget)
        if (NativeDuelsMode.IsDuelsAdventureActive)
        {
            UIBButton phoneRetire = NativeDuelsVaultUI.RetireButtonForTest;
            if (phoneRetire != null && phoneRetire.gameObject.activeInHierarchy)
            {
                Add(phoneRetire, "duels.retire");
            }
            else
            {
                AdventureDungeonCrawlDisplay display = AdventureDungeonCrawlDisplay.Get();
                var nativeRetire = Field(display, "m_retireButton") as GameObject;
                if (nativeRetire != null && nativeRetire.activeInHierarchy)
                    Add(FirstControl(nativeRetire), "duels.retire");
            }
        }

        // 4. 15-card Duels deckbuilder controls
        if (NativeDuelsDeck.StepActive && NativeDuelsDeck.OpenedTrayForTest != null)
        {
            CollectionDeckTray tray = NativeDuelsDeck.OpenedTrayForTest;
            if (tray.gameObject.activeInHierarchy)
            {
                Walk(tray.gameObject);
                Add(tray.m_doneButton, "duels.deck.done");
                AddByName(tray.gameObject, "DoneButton", "duels.deck.done");
                Add(Field(tray, "m_backButton") as PegUIElement ?? Field(tray, "m_BackButton") as PegUIElement, "duels.deck.back");
                AddByName(tray.gameObject, "BackButton", "duels.deck.back");
            }
        }
    }

    private static object Field(object owner, string field) =>
        owner == null ? null : AccessTools.Field(owner.GetType(), field)?.GetValue(owner);

    private static PegUIElement Peg(Clickable clickable) =>
        clickable == null || !clickable.gameObject.activeInHierarchy ? null
            : Field(clickable, "m_pegUiElement") as PegUIElement ?? clickable.GetComponent<PegUIElement>();

    private static PegUIElement FirstControl(GameObject root)
    {
        if (root == null) return null;
        var clickable = root.GetComponentsInChildren<Clickable>(false).FirstOrDefault(c => Peg(c) != null);
        if (clickable != null) return Peg(clickable);
        return root.GetComponentsInChildren<PegUIElement>(false).FirstOrDefault(e => e != null && e.gameObject.activeInHierarchy);
    }
}
#endif
