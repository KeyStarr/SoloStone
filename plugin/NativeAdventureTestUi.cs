#if !SOLOSTONE_RELEASE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hearthstone.UI;
using UnityEngine;

// Sample the native controls, including widget-generated DontSave hitboxes.
internal static class NativeAdventureTestUi
{
    internal sealed class Detail
    {
        internal string Label, Diagnostic;
        internal bool? Selected;
    }

    private static object Field(object owner, string name) => NativePackTestUi.Field(owner, name);
    private static IEnumerable<T> Items<T>(object owner, string name) => Field(owner, name) as IEnumerable<T> ?? Enumerable.Empty<T>();
    private static string Number(long id) => id.ToString(CultureInfo.InvariantCulture);
    private static string CardId(long id)
    {
        string card = id > 0 && id <= int.MaxValue ? GameUtils.TranslateDbIdToCardId((int)id, false) : null;
        return string.IsNullOrEmpty(card) ? null : card;
    }

    private static PegUIElement Peg(Clickable clickable) => clickable == null ? null
        : Field(clickable, "m_pegUiElement") as PegUIElement ?? clickable.GetComponent<PegUIElement>();

    private static IEnumerable<PegUIElement> Elements(GameObject root) =>
        root.GetComponentsInChildren<PegUIElement>(false)
            .Concat(root.GetComponentsInChildren<Clickable>(false).Select(Peg))
            .Where(element => element != null && element.gameObject.activeInHierarchy).Distinct();

    internal static Dictionary<PegUIElement, Detail> Name(UiSnapshot snapshot, Action<PegUIElement, string> name,
        List<PegUIElement> controls, List<PegUIElementProxy> proxies)
    {
        var details = new Dictionary<PegUIElement, Detail>();
        if (snapshot.Scene != "ADVENTURE" || AdventureScene.Get() is not { } scene || scene == null) return details;
        var current = Field(scene, "m_CurrentSubScene") as GameObject;
        var root = current != null ? current : scene.gameObject;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        void Walk(GameObject owner)
        {
            if (owner == null || !owner.activeInHierarchy) return;
            controls.AddRange(Elements(owner));
            proxies.AddRange(owner.GetComponentsInChildren<PegUIElementProxy>(false));
        }

        void Add(object native, string id, Detail detail = null)
        {
            PegUIElement element = native as PegUIElement;
            if (element == null && native is Clickable clickable) element = Peg(clickable);
            GameObject owner = native as GameObject;
            if (owner == null && native is Component component && component != null) owner = component.gameObject;
            if (owner != null && owner.activeInHierarchy)
            {
                if (element == null) element = owner.GetComponent<PegUIElement>() ?? Peg(owner.GetComponent<Clickable>());
                if (element == null)
                {
                    var candidates = Elements(owner).Take(2).ToArray();
                    if (candidates.Length == 1) element = candidates[0];
                }
                if (element != null) Walk(owner);
            }
            if (element == null || !element.gameObject.activeInHierarchy || details.ContainsKey(element)
                || !ids.Add(id.ToLowerInvariant())) return;
            name(element, id.ToLowerInvariant());
            controls.Add(element);
            details.Add(element, detail ?? new Detail());
        }

        Walk(scene.gameObject);
        if (root != scene.gameObject) Walk(root);
        foreach (var tray in root.GetComponentsInChildren<AdventureChooserTray>(false))
        {
            foreach (var button in tray.GetComponentsInChildren<AdventureChooserButton>(false))
                if (Field(button, "m_AdventureId") is AdventureDbId adventure && (int)adventure > 0)
                    Add(button, "adventure.chooser.adv." + Number((int)adventure));
            foreach (var button in tray.GetComponentsInChildren<AdventureChooserSubButton>(false))
                if (Field(button, "m_TargetAdventure") is AdventureDbId adventure && Field(button, "m_TargetMode") is AdventureModeDbId mode)
                    Add(button, "adventure.chooser.mode." + Number((int)adventure) + "." + Number((int)mode));
            Add(tray.m_ChooseButton, "adventure.chooser.choose");
            Add(tray.m_BackButton, "adventure.chooser.back");
        }

        foreach (var book in root.GetComponentsInChildren<AdventureLocationSelectBook>(false))
        {
            Add(Field(book, "m_bookCover"), "adventure.book.cover");
            Add(Field(book, "m_playButton"), "adventure.book.play");
            Add(Field(book, "m_anomalyModeButton"), "adventure.book.anomaly");
            var manager = book.m_BookPageManager;
            if (manager != null)
            {
                Add(manager.m_pageLeftClickableRegion, "adventure.book.page.prev");
                Add(manager.m_pageRightClickableRegion, "adventure.book.page.next");
                foreach (var page in manager.GetComponentsInChildren<AdventureBookPageDisplay>(false)
                    .OrderByDescending(page => Field(page, "<IsShown>k__BackingField") is true))
                    if (Field(page, "m_chapterButtonClickablesNameMap") is IEnumerable<KeyValuePair<string, Clickable>> chapters)
                    {
                        int index = 0;
                        foreach (var chapter in chapters.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        {
                            string key = chapter.Key;
                            if (string.IsNullOrEmpty(key) || key.Any(c => !char.IsLetterOrDigit(c) && c != '_' && c != '-'))
                                key = Number(index);
                            Add(chapter.Value, "adventure.book.chapter." + key);
                            index++;
                        }
                    }
            }
            // Some book prefabs supply their own Back, Done, or completion polaroid controls.
            foreach (var element in Elements(root))
            {
                switch (element.gameObject.name)
                {
                    case "BackButton": case "ExitButton": Add(element, "adventure.book.back"); break;
                    case "DoneButton": Add(element, "adventure.book.done"); break;
                }
                if (element.gameObject.name == "Clickable" && HasAncestor(element.transform, "AdventureBookPolaroid"))
                    Add(element, "adventure.book.popup.dismiss");
            }
        }

        if (GuestHeroPickerTrayDisplay.Get() is { } heroes && heroes != null && heroes.gameObject.activeInHierarchy)
        {
            Walk(heroes.gameObject);
            Add(Field(heroes, "m_playButton"), "adventure.hero.play");
            Add(heroes.m_backButton, "adventure.hero.back");
            int index = 0;
            foreach (var hero in Items<HeroPickerButton>(heroes, "m_heroButtons")
                .Concat(heroes.GetComponentsInChildren<HeroPickerButton>(false)).Distinct())
            {
                if (hero == null) continue;
                string card = CardId(hero.HeroCardDbId);
                Add(hero, "adventure.hero." + (card ?? Number(index)), new Detail {
                    Selected = hero.IsSelected(), Diagnostic = "locked=" + hero.IsLocked() + " cardId=" + card
                });
                index++;
            }
        }

        AdventureDungeonCrawlPlayMat mat = null;
        if (AdventureDungeonCrawlDisplay.Get() is { } crawl && crawl != null && crawl.gameObject.activeInHierarchy)
        {
            Walk(crawl.gameObject);
            Add(crawl.m_BackButton, "adventure.crawl.back");
            Add(Field(crawl, "m_retireButton"), "adventure.crawl.retire");
            Add(crawl.m_ShowDeckButton, "adventure.crawl.deck");
            mat = crawl.m_playMat;
            if (mat != null)
            {
                Walk(mat.gameObject);
                Add(Field(mat, "m_playButton"), "adventure.crawl.play");
                foreach (var element in Elements(mat.gameObject))
                {
                    if (!HasAncestor(element.transform, "AdventureTreasureCardInspect")) continue;
                    if (element.gameObject.name == "Dismisser") Add(element, "adventure.loadout.treasure.dismiss");
                    else if (HasAncestor(element.transform, "ChooseContainer")) Add(element, "adventure.loadout.treasure.choose");
                }
                var offer = NativeRunModes.ShownOfferForTest();
                int index = 0;
                var rewards = Items<AdventureDungeonCrawlRewardOption>(mat, "m_rewardOptions").ToArray();
                if (rewards.Length == 0)
                    rewards = mat.GetComponentsInChildren<AdventureDungeonCrawlRewardOption>(false).OrderBy(reward => reward.transform.position.x).ToArray();
                foreach (var reward in rewards)
                {
                    if (reward == null) { index++; continue; }
                    var option = offer?.Options.ElementAtOrDefault(index);
                    var cards = option == null ? reward.GetOptionData().options?.Select(CardId) ?? Enumerable.Empty<string>()
                        : new[] { option.Title }.Concat(option.Cards);
                    string label = string.Join(", ", cards.Where(id => id != null).Distinct().Select(NativeRunModes.TestCardName));
                    Add(reward.m_chooseButton, "adventure.reward." + Number(index), new Detail { Label = label });
                    index++;
                }
            }

        }
        Options("heropower", mat?.m_heroPowerOptions, root.GetComponentsInChildren<AdventureDungeonCrawlHeroPowerOption>(false));
        Options("deck", mat?.m_deckOptions, root.GetComponentsInChildren<AdventureDungeonCrawlDeckOption>(false));
        Options("treasure", Items<AdventureDungeonCrawlTreasureOption>(mat, "m_treasureSatchelOptions"),
            root.GetComponentsInChildren<AdventureDungeonCrawlTreasureOption>(false));

        void Options(string kind, IEnumerable<AdventureOptionWidget> listed, IEnumerable<AdventureOptionWidget> discovered)
        {
            int index = 0;
            foreach (var option in (listed ?? Enumerable.Empty<AdventureOptionWidget>()).Concat(discovered).Distinct())
            {
                if (option == null) continue;
                long dbId = Field(option, "m_databaseId") is long id ? id : 0;
                string value = kind == "deck" ? (dbId > 0 ? Number(dbId) : null) : CardId(dbId);
                var model = option.GetDataModel();
                Add(Field(option, "m_clickable"), "adventure.loadout." + kind + "." + (value ?? Number(index)), new Detail {
                    Label = model?.Name, Selected = model?.IsSelectedOption,
                    Diagnostic = (kind == "deck" ? "deckId=" : "cardId=") + value + " locked=" + model?.Locked
                });
                index++;
            }
        }

        foreach (var bonus in root.GetComponentsInChildren<AdventureBonusChallengeDisplay>(false))
        {
            Add(bonus.m_playButton, "adventure.bonus.play");
            Add(bonus.m_backButton, "adventure.bonus.back");
        }
        return details;
    }

    private static bool HasAncestor(Transform transform, string prefix)
    {
        for (Transform cur = transform; cur != null; cur = cur.parent)
            if (cur.name.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }
}
#endif
