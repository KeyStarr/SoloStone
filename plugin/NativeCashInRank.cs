using System;
using System.Globalization;
using System.Linq;
using BepInEx.Logging;
using UnityEngine;

// #608 Cash in rank (lean v1). Options > SoloStone Options: a plank labelled "Cash in & Reset" (NativeOptionsPanels
// builds the row and hands it to Attach), shown at the hub while this save's ladder sits above Bronze 10. It opens one
// native confirm showing the season, the current rank and the exact chest, then resets the ladder to Bronze 10 and
// starts the next season. At Bronze 10 the plank is hidden; every path fails closed: nothing throws into Options.
internal static class NativeCashInRank
{
    private static ManualLogSource log;
    private static UIBButton button;

    internal const string OptionsObject = "SoloStoneCashInRank", OptionsLabel = "Cash in & Reset", OptionsId = "options.cash-in-rank";
    private const string PopupId = "LOCAL_SOLOSTONE_CASH_IN_RANK";
    private const string ConfirmLabel = "CASH IN";
    private const string ConfirmId = "cashin.confirm", CancelId = "cashin.cancel";

    internal static UIBButton OptionsButton => NativeOptionsPanels.OnScreen(button) ? button : null;

    internal static void Initialize(ManualLogSource logger) { log = logger; }

    private static bool AtHub => SceneMgr.Get()?.GetMode() == SceneMgr.Mode.HUB;

    // The panel re-checks the ladder on every layout: the plank shows only at the hub, outside a match, when this save
    // can cash in (a settled season above Bronze 10).
    internal static bool Wanted(LocalProfile profile, bool inMatch) => profile != null && !inMatch && profile.CanCashInRank(ActiveFormat(profile));

    internal static bool Wanted()
    {
        var profile = NativeUIProbe.RewardProfile;
        return AtHub && profile != null && profile.CanCashInRank(ActiveFormat(profile));
    }

    internal static string ActiveFormat(LocalProfile profile) =>
        profile.IsClassicPreferred ? LocalProfile.ClassicFormat : profile.IsWildPreferred ? LocalProfile.WildFormat : LocalProfile.StandardFormat;

    // The panel's row, built once; it stays for the session. The panel shows it while Wanted.
    internal static void Attach(UIBButton plank)
    {
        plank.SetText(LocalUiText.Get(OptionsId, OptionsLabel));
        plank.AddEventListener(UIEventType.RELEASE, _ => Confirm());
        button = plank;
    }

    private static void Confirm()
    {
        try
        {
            // Cash-ins commit only from the hub: never from a match, a run fight or a loading screen.
            if (!AtHub) return;
            var profile = NativeUIProbe.RewardProfile;
            if (profile == null) return;
            string format = ActiveFormat(profile);
            // Fail closed: show the exact block reason (pending match, run fight, Bronze 10, unsettled ladder)
            // instead of letting the cash-in throw.
            string blocked = profile.CashInBlockReason(format);
            if (blocked != null)
            {
                DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                    m_id = PopupId + "_BLOCKED", m_headerText = LocalUiText.Get(OptionsId, OptionsLabel),
                    m_text = LocalUiText.Get("cashin.blocked-body", blocked),
                    m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.OK,
                    m_okText = LocalUiText.Get("cashin.ok", NativeStrings.Get("GLOBAL_OKAY", "OK")), m_keyboardEscIsCancel = true
                });
                return;
            }
            int season = profile.LadderSeason(format);
            string rank = profile.LadderRank(format);
            var (chest, packType) = profile.SeasonCashInPreview(format);
            string body = "Season " + season + " — " + rank + "\n\n" + ChestText(chest, packType)
                + "\n\nYour " + format + " rank resets to Bronze 10 and Season " + (season + 1) + " starts.";
            DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                m_id = PopupId, m_headerText = LocalUiText.Get(OptionsId, OptionsLabel), m_text = LocalUiText.Get("cashin.body", body),
                m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL,
                m_confirmText = LocalUiText.Get(ConfirmId, ConfirmLabel),
                m_cancelText = LocalUiText.Get(CancelId, NativeStrings.Get("GLOBAL_CANCEL", "Cancel")), m_keyboardEscIsCancel = true,
                m_responseCallback = (response, data) => { if (response == AlertPopup.Response.CONFIRM) CashIn(profile, format); }
            });
        }
        catch (Exception error) { log?.LogWarning("CASH_IN confirm unavailable: " + error.Message); }
    }

    private static string ChestText(LadderRules.SeasonChest chest, string packType)
    {
        string packs = chest.Packs > 0 ? chest.Packs.ToString(CultureInfo.InvariantCulture) + " " + packType + " pack"
            + (chest.Packs == 1 ? "" : "s") : null;
        string gold = chest.Gold > 0 ? chest.Gold.ToString(CultureInfo.InvariantCulture) + " Gold" : null;
        string dust = chest.Dust > 0 ? chest.Dust.ToString(CultureInfo.InvariantCulture) + " Dust" : null;
        return string.Join("\n", new[] { packs, gold, dust }.Where(part => part != null));
    }

    private static void CashIn(LocalProfile profile, string format)
    {
        try
        {
            if (!AtHub) return;
            var receipt = profile.CashInRank(format);
            try { NativeUIProbe.RefreshSeasonCashIn(); }
            catch (Exception error) { log?.LogWarning("CASH_IN projection: " + error.Message); }
            string body = "You received " + ChestText(receipt.PackCount > 0
                ? new LadderRules.SeasonChest { Packs = receipt.PackCount, Gold = receipt.Gold, Dust = (int)receipt.Dust, Tier = receipt.RankLabel }
                : new LadderRules.SeasonChest { Gold = receipt.Gold, Dust = (int)receipt.Dust, Tier = receipt.RankLabel }, receipt.PackType)
                + "\n\nSeason " + receipt.Season + " started!";
            DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                m_id = PopupId + "_DONE", m_headerText = LocalUiText.Get(OptionsId, OptionsLabel),
                m_text = LocalUiText.Get("cashin.done-body", body),
                m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.OK,
                m_okText = LocalUiText.Get("cashin.ok", NativeStrings.Get("GLOBAL_OKAY", "OK")), m_keyboardEscIsCancel = true
            });
            log?.LogInfo("CASH_IN season=" + receipt.Season + " format=" + receipt.Format + " rank=" + receipt.RankLabel
                + " gold=" + receipt.Gold + " dust=" + receipt.Dust + " packs=" + receipt.PackCount + "x" + receipt.PackType);
        }
        catch (Exception error) { log?.LogWarning("CASH_IN not saved: " + error.Message); }
    }
}

internal static partial class NativeUIProbe
{
    // #608 cash in rank: the ladder reset to Bronze 10 and the chest paid packs/gold/dust. Re-publish the projected
    // medal (back to the bottom rank), the pack stacks and the dust balance; the hub gold reads the ledger directly.
    // Each refresh is isolated: one failure can never suppress the others. Lives here, not in NativeShopProjection,
    // so tests/shop's standalone extraction of that file stays free of native-only dependencies.
    internal static void RefreshSeasonCashIn()
    {
        NativeTestControl.AssertMainThread();
        foreach (var refresh in new Action[] { () => NativeCrafting.RefreshProfileDust(Profile), PublishBoosters, PublishMedal })
            try { refresh(); }
            catch (Exception error) { log?.LogWarning("CASH_IN projection: " + error.Message); }
    }
}
