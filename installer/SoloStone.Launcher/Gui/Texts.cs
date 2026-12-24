using System;
using System.IO;
using System.Linq;

namespace SoloStone
{
    // Everything a player reads. No WinForms here, so the wording is tested on any machine.
    // Every member goes through Loc: English is returned exactly as shipped; a Chinese Windows gets Chinese.
    public enum VerdictTone { Neutral, Warning, Block }
    public static class Texts
    {
        public static string AppName => "SoloStone";
        public static string HowTitle => Loc.T("How SoloStone works");
        public static string HowBody => Loc.T("• Plays Hearthstone offline, on your PC.\r\n• Makes a separate copy of your Hearthstone. Your own install is only read, never changed.\r\n• Blocks the copy from the internet.");
        public static string BeforeBody => Loc.T("• Hearthstone is installed through Battle.net.\r\n• Battle.net and Hearthstone are closed.\r\n• Choose Windows Firewall or AppContainer (Beta) before installing.");
        public static string LegalLine => Loc.T("Includes no Hearthstone program files, art or sound. Card names and text belong to Blizzard (see NOTICE).");
        public static string FanNotice => Loc.T("Unofficial fan project, not affiliated with Blizzard. Offline only; use at your own risk.");
        public static string ProjectUrl => "https://github.com/KeyStarr/SoloStone";
        public static string ProjectLinkText => "GitHub";
        public static string FreeNoticePrefix => Loc.T("SoloStone is a free, community-driven project (");
        public static string FreeNoticeSuffix => Loc.T("). It will never cost money or ask for payment — if someone sold this to you, you were scammed.");
        public static string FreeNotice => FreeNoticePrefix + ProjectLinkText + FreeNoticeSuffix;
        internal static string FreeNoticeWithUrl => FreeNoticePrefix + ProjectUrl + FreeNoticeSuffix;
        public static string FolderTitle => Loc.T("Your Hearthstone folder");
        public static string FolderHint => Loc.T("Not sure where it is? In Battle.net, open Hearthstone, click the gear next to Play, then Show in Explorer.");
        public static string FolderHelp => Loc.T("Choose the folder where Hearthstone is installed. SoloStone only reads it.");
        public static string FolderBrowse => Loc.T("Browse…");
        public static string Recheck => Loc.T("Check again");
        public static string FolderNone => Loc.T("No Hearthstone folder was found. Choose it with Browse.");
        public static string FolderChecking => Loc.T("Checking this folder…");
        public static string AcceptWarning => Loc.T("I understand. Continue with this client anyway.");
        public static string CopyTitle => Loc.T("Where to put the offline copy");
        public static string CopyHelp => Loc.T("The copy takes a lot of space. It must be a new or empty folder, outside your Hearthstone folder.");
        public static string ReviewTitle => Loc.T("What will happen");
        public static string ReviewUpdates => Loc.T("Check for updates when SoloStone starts");
        public static string ReviewUpdatesOff => Loc.T("Updates are not set up in this build, so there is nothing to check.");
        public static string RunTitle => Loc.T("Setting up SoloStone");
        public static string Install => Loc.T("Install");
        public static string Next => Loc.T("Next");
        public static string Back => Loc.T("Back");
        public static string Cancel => Loc.T("Cancel");
        public static string Close => Loc.T("Close");
        public static string Retry => Loc.T("Try again");
        public static string AskAgain => Loc.T("Ask again");
        public static string RemovePartial => Loc.T("Remove partial copy");
        public static string OpenLog => Loc.T("Open log");
        public static string OpenSoloStone => Loc.T("Open SoloStone");
        public static string Play => Loc.T("Play");
        public static string Skip => Loc.T("Skip update");
        public static string UpdateNow => Loc.T("Update now");
        public static string Later => Loc.T("Later");
        public static string SkipVersion => Loc.T("Skip this version");
        public static string InstallUpdate => Loc.T("Install this update");
        public static string RollBack => Loc.T("Roll back");
        public static string BackUpSaves => Loc.T("Back up saves…");
        public static string RestoreSaves => Loc.T("Restore saves…");
        public static string RestoreSavesTitle => Loc.T("Restore saves");
        public static string RestoreBackup => Loc.T("Restore backup");
        public static string ChooseSaveBackup => Loc.T("Choose a save backup to restore.");
        public static string RestoreWarning => Loc.T("Restoring this backup will replace your current saves and SoloStone settings. SoloStone will keep the replaced saves and settings in a separate folder next to the backups.");
        public static string NoSaveBackups => Loc.T("There is no verified backup to restore.");
        public static string RestoringSaves => Loc.T("Restoring your saves…");
        public static string RestoreProfileWarning => Loc.T("Restoring this profile will replace your current saves. SoloStone will keep your replaced saves in a separate folder next to the backups.");
        public static string RestoreFileWarning(string path) => string.Equals(Path.GetExtension(path), ".xml", StringComparison.OrdinalIgnoreCase) ? RestoreProfileWarning : RestoreWarning;
        public static string DefaultBackupFileName() => "SoloStone-saves-" + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".zip";
        public static string BackupLabel(SaveBackupInfo backup) {
            DateTime when;
            string time = DateTime.TryParse(backup.Utc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out when)
                ? when.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " UTC" : backup.Id;
            return time + (string.IsNullOrEmpty(backup.From) ? "" : ", SoloStone " + backup.From);
        }
        public static string UpgradeClient => Loc.T("Update client copy…");
        public static string UpgradeClientGo => Loc.T("Update client copy");
        public static string UpgradeClientNoRollback => Loc.T("Upgrade without rollback");
        public static string DeleteClientBackup => Loc.T("Delete backup copy");
        public static string DeleteClientBackupText(long bytes) => bytes > 0 ? Loc.F("Delete backup copy (frees ~{0})", ClientUpgrade.Gb(bytes)) : DeleteClientBackup;
        public static string Uninstall => Loc.T("Uninstall…");
        public static string FixFirewall => Loc.T("Repair firewall");
        public static string Firewall => Loc.T("Windows Firewall (recommended)");
        public static string AppContainer => Loc.T("AppContainer (Beta)");
        public static string UseSandbox => Loc.T("Use AppContainer (Beta)");
        public static string UseFirewall => Loc.T("Use Windows Firewall");
        public static string ProtectionHelp => Loc.T("Windows Firewall needs administrator approval and protects the copy even if opened directly. AppContainer needs no admin prompt and only protects games started through SoloStone.");
        public static string SandboxHelp => Loc.T("Opening Hearthstone.exe directly skips AppContainer. Existing firewall rules stay in place.");
        public static string UpdatesSwitch => Loc.T("Check for updates");
        public static string PlayWarning => Loc.T("I understand. Play with this client anyway.");
        public static string UninstallAsk => Loc.T("Remove SoloStone and its copy of Hearthstone? Your own Hearthstone is not touched. Saves are kept unless you choose to delete them.");
        // SoloStone records only the files it must check, not all 12 GB, so it can't tell what a player added to the copy.
        public static string UninstallAskFor(string client) => string.IsNullOrEmpty(client) ? UninstallAsk
            : Loc.F("Remove SoloStone and its copy of Hearthstone? Your own Hearthstone is not touched. Saves are kept unless you choose to delete them. Everything in {0} is deleted, including anything you added there. Move your own files out first.", client);
        public static string UninstallSaves => Loc.T("Also delete my saves. This cannot be undone.");
        public static string UninstallGo => Loc.T("Uninstall");
        public static string UninstallKeep => Loc.T("Keep SoloStone");
        public static string NotInstalled => Loc.T("SoloStone is not set up yet.");

        public static string ReviewBody(string source, string target, bool updatesConfigured) {
            string en = "• Copy and check Hearthstone from " + source + " to " + target + ".\r\n"
                + "• Add offline files and give the copy separate Windows settings.\r\n"
                + (updatesConfigured ? "• If enabled, check GitHub for signed updates at launch. GitHub sees your internet address; SoloStone sends nothing else about you.\r\n" : "")
                + "Your Hearthstone folder, Battle.net and account stay unchanged. Your saves are kept when you uninstall.";
            if (!Loc.IsChinese) return en;
            return "• 将炉石传说从 " + source + " 复制并校验到 " + target + "。\r\n"
                + "• 添加离线文件，并为副本设置独立的 Windows 配置。\r\n"
                + (updatesConfigured ? "• 若启用，启动时会从 GitHub 检查已签名的更新。GitHub 会看到您的 IP 地址；SoloStone 不会发送其他个人信息。\r\n" : "")
                + "您的炉石传说文件夹、战网和账号保持不变。卸载时会保留您的存档。";
        }
        public static string TestedLine(string tested) => Loc.F("Latest client we tested with: {0}", string.IsNullOrEmpty(tested) ? Loc.T("unknown") : tested);
        public static string YourLine(string found) => Loc.F("Your client: {0}", string.IsNullOrEmpty(found) ? Loc.T("unknown") : found);
        public static string SoloStoneLine(string release) => Loc.F("SoloStone: {0}", string.IsNullOrEmpty(release) ? Loc.T("unknown") : release);
        public static string SpaceLine(long required, long free) =>
            Loc.F("About {0} needed. {1} available on that drive.", Gb(required), Gb(Math.Max(0, free)));
        static string Gb(long bytes) => (bytes / (1024.0 * 1024 * 1024)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
        public static string Version(string version, string build) => string.IsNullOrEmpty(version) || string.IsNullOrEmpty(build) ? version : (build.IndexOf('.') >= 0 ? build : version + "." + build);
        public static VerdictTone VerdictColor(VerdictKind? kind) => kind == VerdictKind.Block ? VerdictTone.Block : kind == VerdictKind.Warning ? VerdictTone.Warning : VerdictTone.Neutral;
        public static string Headline(Verdict v) {
            string en = v.Kind == VerdictKind.Allow ? "This client works with SoloStone."
                : v.Kind == VerdictKind.Warning ? "SoloStone has not been tested with this Hearthstone version."
                : v.Reasons != null && v.Reasons.Length != 0 ? (v.Reasons[0].StartsWith("This SoloStone release runs on Hearthstone ", StringComparison.Ordinal) ? "Client version " + Version(v.FoundVersion, v.FoundBuild) + " is not supported. Tested version: " + Version(v.TestedVersion, v.TestedBuild) + "." : string.Join(" ", v.Reasons)) : "SoloStone cannot use this client.";
            return Loc.T(en);
        }
        public static string Detail(Verdict v) {
            if (v == null) return "";
            if (v.Kind == VerdictKind.Block) return "";
            string lead = ClientPolicy.Sentence(Version(v.TestedVersion, v.TestedBuild), Version(v.FoundVersion, v.FoundBuild));
            string message = v.Message ?? "";
            string detail = message.StartsWith(lead, StringComparison.Ordinal) ? message.Substring(lead.Length).Trim() : message;
            if (v.Kind == VerdictKind.Block && v.Reasons != null) foreach (string reason in v.Reasons) detail = detail.Replace(reason, "").Trim();
            if (v.Kind == VerdictKind.Allow && !string.IsNullOrEmpty(v.FoundBuild) && !string.IsNullOrEmpty(v.TestedBuild) && v.FoundBuild.Split('.').Last() != v.TestedBuild.Split('.').Last()) detail = (detail + " Your build differs from the tested build.").Trim();
            return Loc.T(detail);
        }
        public static string LogFile(string root) => Path.Combine(root, "reports", "installer.log");
    }
}