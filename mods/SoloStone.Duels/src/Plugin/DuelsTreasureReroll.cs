using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// Copies the native Choose button beside the treasure heading and uses the play mat's reward animations.
    /// </summary>
    internal static class DuelsTreasureReroll
    {
        private static readonly FieldInfo RewardOptions = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_rewardOptions");
        private static readonly FieldInfo OptionsPane = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_optionsPane");
        private static readonly FieldInfo HeaderText = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_headerText");
        private static readonly FieldInfo ClickBlocker = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_selectedOptionClickBlocker");
        private static readonly FieldInfo ChooseButton = AccessTools.Field(typeof(AdventureDungeonCrawlRewardOption), "m_chooseButton");
        private static readonly FieldInfo CardBone = AccessTools.Field(typeof(AdventureDungeonCrawlRewardOption), "m_bigCardBone");
        private static readonly FieldInfo CardActor = AccessTools.Field(typeof(AdventureDungeonCrawlRewardOption), "m_bigCardActor");

        internal static bool Busy { get; private set; }
        private static UIBButton button;
        private static AdventureDungeonCrawlPlayMat mat;
        private static RewardOffer displayedOffer;
        private static float nextLookAt, showAt, reloadAt;
        private static List<long> pendingIds;
        private static List<List<long>> pendingLoot;
        private static DuelsPlugin owner;

        internal static void Tick(DuelsPlugin plugin)
        {
            owner = plugin;
            try
            {
                float now = Time.realtimeSinceStartup;
                var runs = plugin.Runs;
                var run = runs == null ? null : runs.Current;
                var offer = run == null || run.Phase != RunPhase.Reward ? null : runs.CurrentOffer;
                // 0.29.1: the same button on the card bucket (loot) screen; each offer has its own reroll state
                int limit = plugin.Rules == null || offer == null ? 0 : offer.Kind == "Bucket" ? plugin.Rules.BucketRerolls : plugin.Rules.TreasureRerolls;
                bool wanted = offer != null && (limit > 0 || offer.RerollsUsed > 0)
                    && plugin.Native != null && plugin.OriginalScreens.Value && NativeDuelsUI.Active;
                if (!wanted) { Reset(); return; }
                if (Busy)
                {
                    if (mat == null || !mat.isActiveAndEnabled || !ReferenceEquals(offer, displayedOffer)) Reset();
                    else Advance(now);
                    return;
                }
                if (mat == null || !mat.isActiveAndEnabled)
                {
                    if (now < nextLookAt) return;
                    Reset();
                    nextLookAt = now + 0.5f;
                    mat = UnityEngine.Object.FindFirstObjectByType<AdventureDungeonCrawlPlayMat>();
                }
                if (!IsTreasureScreenReady()) { SetVisible(false); return; }
                if (button == null)
                {
                    if (now < nextLookAt) return;
                    nextLookAt = now + 0.5f;
                    Create();
                    if (button == null) return;
                }
                if (!ReferenceEquals(offer, displayedOffer))
                {
                    displayedOffer = offer;
                    Label(runs.RerollsLeft);
                }
                SetVisible(true);
            }
            catch (Exception e) { DuelsPlugin.Warn("reroll button: " + e.GetBaseException().Message); Reset(); }
        }

        private static bool IsTreasureScreenReady()
        {
            var offer = owner == null || owner.Runs == null ? null : owner.Runs.CurrentOffer;
            var wantType = offer != null && offer.Kind == "Bucket" ? AdventureDungeonCrawlPlayMat.OptionType.LOOT : AdventureDungeonCrawlPlayMat.OptionType.TREASURE;
            if (mat == null || !mat.isActiveAndEnabled
                || mat.GetPlayMatState() != AdventureDungeonCrawlPlayMat.PlayMatState.SHOWING_OPTIONS
                || mat.GetPlayMatOptionType() != wantType) return false;
            var blocker = (GameObject)ClickBlocker.GetValue(mat);
            return blocker == null || !blocker.activeInHierarchy;
        }

        private static List<AdventureDungeonCrawlRewardOption> Options()
        {
            return (List<AdventureDungeonCrawlRewardOption>)RewardOptions.GetValue(mat);
        }

        private static void Create()
        {
            var options = Options();
            if (options == null || options.Count == 0) return;
            var rightSlot = options[options.Count - 1];
            if (rightSlot == null) return;
            var source = (UIBButton)ChooseButton.GetValue(rightSlot);
            var pane = (GameObject)OptionsPane.GetValue(mat);
            var header = (Component)HeaderText.GetValue(mat);
            var cardAnchor = (Transform)CardBone.GetValue(rightSlot);
            if (source == null || pane == null || header == null || cardAnchor == null || source.GetComponent<BoxCollider>() == null) return;
            var cardHit = options.Where(option => option != null && option.isActiveAndEnabled)
                .Select(option => (Actor)CardActor.GetValue(option)).Where(actor => actor != null)
                .Select(actor => actor.GetCollider()).FirstOrDefault(hit => hit != null && hit.enabled);
            // 0.29.1 loot screen: the buckets show crates, not big cards; their own colliders give the input layer
            if (cardHit == null)
                cardHit = options.Where(option => option != null && option.isActiveAndEnabled)
                    .SelectMany(option => option.GetComponentsInChildren<Collider>()).FirstOrDefault(hit => hit != null && hit.enabled && hit.gameObject.activeInHierarchy);
            if (cardHit == null) return;
            var box = Box.Get();
            var camera = box == null ? CameraUtils.FindFirstByLayer(source.gameObject.layer) : box.GetCamera();
            if (camera == null) return;

            // The Choose button is under a hidden loot crate on this screen. Its world bounds are empty there.
            // Align its actual collider center with the right-hand card slot on the heading row.
            var copy = UnityEngine.Object.Instantiate(source.gameObject, pane.transform, true);
            copy.name = "SoloStoneDuels_RerollButton";
            copy.SetActive(false);
            copy.layer = cardHit.gameObject.layer;
            button = copy.GetComponent<UIBButton>();
            var collider = copy.GetComponent<BoxCollider>();
            copy.transform.localScale *= 0.85f;
            var target = camera.WorldToScreenPoint(header.transform.position);
            target.x = camera.WorldToScreenPoint(cardAnchor.position).x;
            target.z -= 0.5f; // Keep the button clear of the wooden play mat.
            copy.transform.position += camera.ScreenToWorldPoint(target) - copy.transform.TransformPoint(collider.center);
            button.SetOriginalLocalPosition();
            button.enabled = true;
            button.ClearEventListeners();
            button.BubbleUpEvent = null;
            button.SetReceiveReleaseWithoutMouseDown(false);
            button.AddEventListener(UIEventType.RELEASE, OnClick);
            DuelsPlugin.Log("reroll button beside treasure heading (camera " + camera.name + ", input layer " + copy.layer + ")");
        }

        private static void Label(int left)
        {
            if (button == null) return;
            button.SetText(left > 0 ? "Reroll" : "Rerolled");
            bool enabled = left > 0;
            button.SetEnabled(enabled);
            button.SetEnabled(UIEventType.RELEASE, enabled);
            button.Flip(enabled, true);
            button.EnableCollider = enabled;
        }

        private static void SetVisible(bool on) { if (button != null && button.gameObject.activeSelf != on) button.gameObject.SetActive(on); }

        internal static void Reset()
        {
            if (button != null)
            {
                SetVisible(false);
                UnityEngine.Object.Destroy(button.gameObject);
                button = null;
            }
            mat = null;
            displayedOffer = null;
            pendingIds = null;
            pendingLoot = null;
            Busy = false;
        }

        private static void OnClick(UIEvent e)
        {
            if (Busy || owner == null || owner.Runs == null || !NativeDuelsUI.Active || !IsTreasureScreenReady()) return;
            var offer = owner.Runs.CurrentOffer;
            if (offer == null || !ReferenceEquals(offer, displayedOffer) || owner.Runs.RerollsLeft <= 0) return;
            string why = offer.Kind == "Bucket" ? owner.Runs.RerollBuckets(offer.Round) : owner.Runs.RerollTreasures(offer.Round, offer.Kind);
            foreach (var line in owner.Runs.Log) DuelsPlugin.Log(line);
            owner.Runs.Log.Clear();
            if (why != null) { DuelsPlugin.Log("reroll refused: " + why); DuelsPlugin.Notify("Reroll", why); Label(owner.Runs.RerollsLeft); return; }
            Busy = true;
            displayedOffer = owner.Runs.CurrentOffer;
            reloadAt = Time.realtimeSinceStartup + 15f;
            Label(0);
            try
            {
                owner.Native.RefreshSaveData();
                if (displayedOffer.Kind == "Bucket")
                {
                    // the loot screen reads each bucket as [title card (0 = none), its cards...], like NativeDuelsUI's save data
                    pendingLoot = displayedOffer.Buckets.Select(b =>
                    {
                        var l = new List<long> { string.IsNullOrEmpty(b.LabelCardId) ? 0L : NativeDuelsUI.DbfOf(b.LabelCardId) };
                        l.AddRange(b.Cards.Select(NativeDuelsUI.DbfOf));
                        return l;
                    }).ToList();
                    if (pendingLoot.Count < 3 || pendingLoot.Any(l => l.Skip(1).Any(id => id <= 0))) throw new InvalidOperationException("a rerolled bucket card has no client card ID");
                    pendingIds = new List<long>();
                }
                else
                {
                    pendingLoot = null;
                    pendingIds = displayedOffer.Treasures.Select(NativeDuelsUI.DbfOf).ToList();
                    if (pendingIds.Any(id => id <= 0)) throw new InvalidOperationException("a rerolled treasure has no client card ID");
                }
                if (displayedOffer.Kind == "Bucket")
                {
                    // 0.29.3 blank-screen fix. A loot option's outro (PlayOutro(false)) sends its crate's PlayMaker FSM the
                    // "burn" event; a burnt crate does not come back (0.29.1: card lists without crates, titles or Choose
                    // buttons; 0.29.2's play-mat reload did not run while the Adventure scene was already open, leaving it
                    // blank). The crates are therefore kept: each option gets the new bucket through the same call the play mat
                    // uses when it builds the screen (ShowLootOptions -> SetRewardData(new OptionData(LOOT, [title, cards], i))),
                    // which sets the crate's title, refills its card list and re-enables its Choose button. Same screen, at once.
                    var options = Options();
                    if (options == null || options.Count < pendingLoot.Count) throw new InvalidOperationException("the loot screen has " + (options == null ? 0 : options.Count) + " options");
                    for (int i = 0; i < pendingLoot.Count; i++)
                        options[i].SetRewardData(new AdventureDungeonCrawlRewardOption.OptionData(AdventureDungeonCrawlPlayMat.OptionType.LOOT, pendingLoot[i], i));
                    DuelsPlugin.Log("reroll: the three loot crates now show the new buckets (in place, no reload)");
                    pendingLoot = null;
                    pendingIds = null;                       // Advance: done as soon as the screen reports ready
                    return;
                }
                foreach (var option in Options())
                {
                    if (option == null || !option.IsInitialized()) continue;
                    option.DisableInteraction();
                    option.PlayOutro(false);
                }
                showAt = Time.realtimeSinceStartup + 1.2f;
            }
            catch (Exception error) { Reload(error.GetBaseException().Message); }
        }

        private static void Advance(float now)
        {
            if (pendingIds != null)
            {
                if (now < showAt) return;
                var ids = pendingIds; pendingIds = null;
                try
                {
                    mat.ShowTreasureOptions(ids);
                    DuelsPlugin.Log("reroll: new treasures shown with the play mat's own intro");
                }
                catch (Exception error) { Reload(error.GetBaseException().Message); }
                return;
            }
            if (IsTreasureScreenReady()) { Busy = false; displayedOffer = null; }
            else if (now >= reloadAt) Reload("the treasure card intro did not finish");
        }

        private static void Reload(string reason)
        {
            DuelsPlugin.Warn("reroll: " + reason + ". Reloading the play mat from the saved run");
            owner.Native.ReloadPlayMat();
            Reset();
        }
    }
}
