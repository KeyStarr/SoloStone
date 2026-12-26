using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SoloStone
{
    // Device-language localisation for the launcher window. English stays the base language (the shipped
    // strings are produced exactly as before); when Windows is set to Chinese every launcher string is
    // shown in Simplified Chinese. SOLOSTONE_LANG=en|zh overrides detection for testing.
    internal static class Loc
    {
        static readonly bool chinese = DetectChinese();
        public static bool IsChinese => chinese;

        static bool DetectChinese()
        {
            try
            {
                string forced = Environment.GetEnvironmentVariable("SOLOSTONE_LANG");
                if (!string.IsNullOrEmpty(forced))
                {
                    forced = forced.Trim().ToLowerInvariant();
                    if (forced == "en" || forced.StartsWith("en-")) return false;
                    if (forced == "zh" || forced.StartsWith("zh-") || forced == "cn" || forced == "chinese") return true;
                }
                CultureInfo c = CultureInfo.CurrentUICulture ?? CultureInfo.InstalledUICulture;
                if (c == null) return false;
                string name = (c.Name ?? "").ToLowerInvariant();
                if (name.StartsWith("zh")) return true;
                return string.Equals(c.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // Plain lookup, then pattern rules for sentences that carry file paths, versions or numbers.
        public static string T(string en)
        {
            if (!chinese || string.IsNullOrEmpty(en)) return en;
            string zh;
            if (Exact.TryGetValue(en, out zh)) return zh;
            for (int i = 0; i < Rules.Length; i++)
            {
                Match m = Rules[i].Key.Match(en);
                if (!m.Success) continue;
                var args = new object[Math.Max(0, m.Groups.Count - 1)];
                for (int g = 1; g < m.Groups.Count; g++) args[g - 1] = m.Groups[g].Value;
                try { return string.Format(CultureInfo.InvariantCulture, Rules[i].Value, args); } catch { return en; }
            }
            return en;
        }

        // Template lookup: English returns string.Format(en, args), which is exactly the shipped sentence.
        public static string F(string en, params object[] args)
        {
            string fmt = en;
            if (chinese)
            {
                string zh;
                if (Exact.TryGetValue(en, out zh)) fmt = zh;
            }
            try { return string.Format(CultureInfo.InvariantCulture, fmt, args); } catch { return en; }
        }

        public static string Date(DateTimeOffset when)
        {
            try
            {
                if (chinese) return when.ToLocalTime().ToString("yyyy年M月d日", CultureInfo.InvariantCulture);
                return when.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
            }
            catch { return ""; }
        }

        public static string Time(DateTime when)
        {
            try { return when.ToString(chinese ? "HH:mm" : "HH:mm", CultureInfo.InvariantCulture); } catch { return ""; }
        }

        static KeyValuePair<Regex, string> R(string pattern, string zh) =>
            new KeyValuePair<Regex, string>(new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.Singleline), zh);

        static readonly KeyValuePair<Regex, string>[] Rules = new[]
        {
            // ---- launcher status / update engine ----
            R(@"^SoloStone (\S+) is available$", "SoloStone {0} 已发布"),
            R(@"^Update refused: (.+)$", "更新被拒绝：{0}"),
            R(@"^SoloStone (\S+) could not be installed twice, so SoloStone tries again after (.+)\. Your version keeps working\.$", "SoloStone {0} 无法连续安装两次，因此 SoloStone 将在 {1} 之后重试。当前版本仍可正常使用。"),
            R(@"^SoloStone (\S+) was held back: (.+) Your current version keeps working\.$", "SoloStone {0} 已暂缓更新：{1} 当前版本仍可正常使用。"),
            R(@"^SoloStone (\S+) needs an updated Hearthstone copy\. Update Hearthstone in Battle\.net, quit Battle\.net, then check its folder\.$", "SoloStone {0} 需要更新后的炉石传说副本。请在战网中更新炉石传说，退出战网，然后检查其文件夹。"),
            R(@"^SoloStone (\S+) needs a new Hearthstone copy\. Update Hearthstone in Battle\.net, quit Battle\.net, then check its folder\.$", "SoloStone {0} 需要新的炉石传说副本。请在战网中更新炉石传说，退出战网，然后检查其文件夹。"),
            R(@"^The update did not install\. The current version keeps working\. (.+)$", "更新未安装成功，当前版本仍可正常使用。{0}"),
            R(@"^The update did not install, so the current version stays\. (.+)$", "更新未安装，当前版本保持不变。{0}"),
            R(@"^Installing SoloStone (\S+)\. The launcher opens again when it finishes\.$", "正在安装 SoloStone {0}，完成后启动器会自动重新打开。"),
            R(@"^SoloStone (\S+) is installed\.$", "SoloStone {0} 已安装。"),
            R(@"^SoloStone (\S+) is available, but you skipped it\.$", "SoloStone {0} 已发布，但您已选择跳过。"),
            R(@"^Skipped SoloStone (\S+)\. SoloStone will ask again when a newer version is out\.$", "已跳过 SoloStone {0}。有更新版本发布时 SoloStone 会再次询问。"),
            R(@"^SoloStone (\S+) is restored\. The launcher opens again when it finishes\.$", "SoloStone {0} 已恢复，完成后启动器会自动重新打开。"),
            R(@"^SoloStone (\S+) failed its first start, so (\S+) is restored\.$", "SoloStone {0} 首次启动失败，已恢复 {1}。"),
            R(@"^SoloStone (\S+) cannot read your current saves\. Restoring this backup makes rollback possible, but progress since the update is lost\.$", "SoloStone {0} 无法读取您当前的存档。恢复此备份后即可回滚，但更新后的进度将会丢失。"),
            R(@"^The current files changed since the update, so a rollback is not safe\. (.+)$", "更新后当前文件已发生变化，回滚不安全。{0}"),
            R(@"^Your saves were backed up to (.+)\.$", "您的存档已备份至 {0}。"),
            R(@"^Your saves were restored from (.+)\. The replaced saves are kept in (.+)\.$", "已从 {0} 恢复您的存档，被替换的存档保存在 {1}。"),
            R(@"^Your saves were restored from (.+)\.$", "已从 {0} 恢复您的存档。"),
            R(@"^Your saves and settings were restored from (.+)$", "已从 {0} 恢复您的存档和设置"),
            R(@"^Save restore recovery is blocked\. (.+)$", "存档恢复被阻止。{0}"),
            R(@"^SoloStone could not complete this step\. Your original game was not changed\. Details: (.+)$", "SoloStone 无法完成此步骤，您的原版游戏未被改动。详情：{0}"),
            R(@"^SoloStone hit a problem in this window\. Close SoloStone and start it again\. Details: (.+)$", "SoloStone 在此窗口中遇到问题。请关闭 SoloStone 并重新启动。详情：{0}"),
            R(@"^Could not open the browser\. Visit (.+)$", "无法打开浏览器。请访问 {0}"),
            R(@"^SoloStone (\S+) is restored\.", "SoloStone {0} 已恢复。"),
            // ---- client verdicts ----
            R(@"^Client version (.+) is not supported\. Tested version: (.+)\.$", "客户端版本 {0} 不受支持，已测试版本：{1}。"),
            R(@"^Latest client tested with this SoloStone: (.+?)\. Your client: (.+?)\.$", "此版 SoloStone 测试过的最新客户端：{0}。您的客户端：{1}。"),
            R(@"^Latest client tested with this SoloStone: (.+?)\. Your client's version is unknown\.$", "此版 SoloStone 测试过的最新客户端：{0}。无法获知您客户端的版本。"),
            R(@"^Latest client tested with this SoloStone: (.+?)\.?$", "此版 SoloStone 测试过的最新客户端：{0}。"),
            R(@"^This SoloStone release runs on Hearthstone (\d+) only, and your client is Hearthstone (\d+)\.$", "此版 SoloStone 仅支持炉石传说 {0}，而您的客户端是炉石传说 {1}。"),
            R(@"^This client's code no longer matches SoloStone: (.+)$", "此客户端的代码已不再匹配 SoloStone：{0}"),
            R(@"^Your client folder is incomplete: (.+) is missing\.$", "您的客户端文件夹不完整：缺少 {0}。"),
            R(@"^Cannot identify (.+)\.exe \(PID (\d+)\)\. Check its location in Task Manager\. Only close it if you confirm it belongs to Battle\.net\.$", "无法识别 {0}.exe（PID {1}）。请在任务管理器中检查其位置，确认属于战网后再关闭。"),
            R(@"^Battle\.net is running\. Quit Battle\.net before using SoloStone\. \((.+)\)$", "战网正在运行。使用 SoloStone 前请退出战网。（{0}）"),
            R(@"^Battle\.net is still closing\. This usually takes a minute, then SoloStone continues by itself\. \((.+)\)$", "战网仍在关闭中，通常需要一分钟，之后 SoloStone 会自动继续。（{0}）"),
            R(@"^Latest client we tested with: (.+)$", "我们测试过的最新客户端：{0}"),
            R(@"^Your client: (.+)$", "您的客户端：{0}"),
            R(@"^SoloStone: (.+)$", "SoloStone：{0}"),
            // ---- client copy upgrade ----
            R(@"^Free up at least (.+) to update SoloStone and keep the previous client copy for rollback\.$", "请至少释放 {0}，以更新 SoloStone 并保留先前的客户端副本用于回滚。"),
            R(@"^Not enough available space even after replacing your old copy: free up at least (.+) and try again\.$", "即使替换旧副本后空间仍不足：请至少释放 {0} 后重试。"),
            R(@"^SoloStone does not own (.+)\. No files were removed\.$", "SoloStone 不拥有 {0}，未移除任何文件。"),
            R(@"^Client copy updated to Hearthstone (\S+)\. Previous (\S+) copy kept for rollback\. Saves were kept untouched\.$", "客户端副本已更新至炉石传说 {0}。先前的 {1} 副本已保留用于回滚，存档未被改动。"),
            R(@"^Client copy updated to Hearthstone (\S+)\. Saves were kept untouched\.$", "客户端副本已更新至炉石传说 {0}，存档未被改动。"),
            R(@"^Deleted previous client backup copy \(freed (.+)\)\.$", "已删除先前的客户端备份副本（释放 {0}）。"),
            R(@"^About (.+) needed\. (.+) available on that drive\.$", "约需 {0}，该驱动器可用 {1}。"),
            // ---- firewall permission ----
            R(@"^Permission wasn't given after (\d+) of (\d+) permission steps, so some SoloStone firewall rules may already have been removed\. Click Uninstall again to finish\.$", "授权步骤 {1} 个中完成了 {0} 个后未获得授权，部分 SoloStone 防火墙规则可能已被移除。请再次点击“卸载”以完成。"),
            R(@"^Firewall permission was cancelled after (\d+) of (\d+) permission steps, so some SoloStone firewall rules may already be in place\. Your copy was kept\. Retry or choose AppContainer in SoloStone\.$", "授权步骤 {1} 个中完成了 {0} 个后取消了防火墙授权，部分 SoloStone 防火墙规则可能已生效。您的副本已保留。请重试，或在 SoloStone 中选择 AppContainer。"),
            // ---- upgrade panel ----
            R(@"^SoloStone (\S+) needs a new Hearthstone copy\. Update Hearthstone in Battle\.net, quit Battle\.net, then check its folder\.$", "SoloStone {0} 需要新的炉石传说副本。请在战网中更新炉石传说，退出战网，然后检查其文件夹。"),
            R(@"^Update Hearthstone in Battle\.net, quit Battle\.net, then check your folder\.$", "请在战网中更新炉石传说，退出战网，然后检查您的文件夹。"),
            R(@"^Both copies use Hearthstone (.+)$", "两个副本使用的都是炉石传说 {0}"),
        };

        static readonly Dictionary<string, string> Exact = BuildExact();

        static Dictionary<string, string> BuildExact()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            // ---- Texts: plain labels ----
            d["unknown"] = "未知";
            d["client"] = "客户端";
            d["How SoloStone works"] = "SoloStone 的工作原理";
            d["• Plays Hearthstone offline, on your PC.\r\n• Makes a separate copy of your Hearthstone. Your own install is only read, never changed.\r\n• Blocks the copy from the internet."] = "• 在您的电脑上离线运行炉石传说。\r\n• 为您的炉石传说创建一份独立副本，您自己的安装只被读取，绝不会被改动。\r\n• 阻止该副本连接互联网。";
            d["• Hearthstone is installed through Battle.net.\r\n• Battle.net and Hearthstone are closed.\r\n• Choose Windows Firewall or AppContainer (Beta) before installing."] = "• 炉石传说已通过战网安装。\r\n• 战网和炉石传说均已关闭。\r\n• 安装前请选择 Windows 防火墙或 AppContainer（Beta）。";
            d["Includes no Hearthstone program files, art or sound. Card names and text belong to Blizzard (see NOTICE)."] = "不包含任何炉石传说程序文件、美术或音频。卡牌名称与文本归暴雪所有（详见 NOTICE）。";
            d["Unofficial fan project, not affiliated with Blizzard. Offline only; use at your own risk."] = "非官方粉丝项目，与暴雪无关。仅限离线使用，风险自负。";
            d["SoloStone is a free, community-driven project ("] = "SoloStone 是一个免费的社区驱动项目（";
            d["). It will never cost money or ask for payment — if someone sold this to you, you were scammed."] = "）。它永远不会收费或索要付款——如果有人把它卖给了您，您就被骗了。";
            d["Your Hearthstone folder"] = "您的炉石传说文件夹";
            d["Not sure where it is? In Battle.net, open Hearthstone, click the gear next to Play, then Show in Explorer."] = "不确定在哪里？在战网中打开炉石传说，点击“开始游戏”旁的齿轮，再选择“在资源管理器中显示”。";
            d["Choose the folder where Hearthstone is installed. SoloStone only reads it."] = "选择炉石传说的安装文件夹。SoloStone 只会读取它。";
            d["Browse…"] = "浏览…";
            d["Check again"] = "重新检查";
            d["No Hearthstone folder was found. Choose it with Browse."] = "未找到炉石传说文件夹，请用“浏览”选择。";
            d["Checking this folder…"] = "正在检查此文件夹…";
            d["I understand. Continue with this client anyway."] = "我了解风险，仍然使用此客户端继续。";
            d["Where to put the offline copy"] = "离线副本的存放位置";
            d["The copy takes a lot of space. It must be a new or empty folder, outside your Hearthstone folder."] = "副本会占用大量空间，它必须是炉石传说文件夹之外的一个新的或空的文件夹。";
            d["What will happen"] = "即将进行的操作";
            d["Check for updates when SoloStone starts"] = "SoloStone 启动时检查更新";
            d["Updates are not set up in this build, so there is nothing to check."] = "此版本未配置更新功能，因此没有可检查的更新。";
            d["Setting up SoloStone"] = "正在设置 SoloStone";
            d["Install"] = "安装";
            d["Next"] = "下一步";
            d["Back"] = "上一步";
            d["Cancel"] = "取消";
            d["Close"] = "关闭";
            d["Try again"] = "重试";
            d["Ask again"] = "再次询问";
            d["Remove partial copy"] = "移除未完成的副本";
            d["Open log"] = "打开日志";
            d["Open SoloStone"] = "打开 SoloStone";
            d["Play"] = "开始游戏";
            d["Skip update"] = "跳过更新";
            d["Update now"] = "立即更新";
            d["Later"] = "稍后";
            d["Skip this version"] = "跳过此版本";
            d["Install this update"] = "安装此更新";
            d["Roll back"] = "回滚";
            d["Back up saves…"] = "备份存档…";
            d["Restore saves…"] = "恢复存档…";
            d["Restore saves"] = "恢复存档";
            d["Restore backup"] = "恢复备份";
            d["Choose a save backup to restore."] = "选择要恢复的存档备份。";
            d["Restoring this backup will replace your current saves and SoloStone settings. SoloStone will keep the replaced saves and settings in a separate folder next to the backups."] = "恢复此备份将替换您当前的存档和 SoloStone 设置。被替换的存档和设置会保留在备份旁的单独文件夹中。";
            d["There is no verified backup to restore."] = "没有可恢复的已验证备份。";
            d["Restoring your saves…"] = "正在恢复您的存档…";
            d["Restoring this profile will replace your current saves. SoloStone will keep your replaced saves in a separate folder next to the backups."] = "恢复此配置将替换您当前的存档。被替换的存档会保留在备份旁的单独文件夹中。";
            d["Update client copy…"] = "更新客户端副本…";
            d["Update client copy"] = "更新客户端副本";
            d["Upgrade without rollback"] = "不保留回滚升级";
            d["Delete backup copy"] = "删除备份副本";
            d["Delete backup copy (frees ~{0})"] = "删除备份副本（释放约 {0}）";
            d["Uninstall…"] = "卸载…";
            d["Repair firewall"] = "修复防火墙";
            d["Windows Firewall (recommended)"] = "Windows 防火墙（推荐）";
            d["AppContainer (Beta)"] = "AppContainer（Beta）";
            d["Use AppContainer (Beta)"] = "使用 AppContainer（Beta）";
            d["Use Windows Firewall"] = "使用 Windows 防火墙";
            d["Windows Firewall needs administrator approval and protects the copy even if opened directly. AppContainer needs no admin prompt and only protects games started through SoloStone."] = "Windows 防火墙需要管理员批准，即使直接打开副本也能保护它。AppContainer 无需管理员提示，但只保护通过 SoloStone 启动的游戏。";
            d["Opening Hearthstone.exe directly skips AppContainer. Existing firewall rules stay in place."] = "直接打开 Hearthstone.exe 会绕过 AppContainer，现有防火墙规则保持不变。";
            d["Check for updates"] = "检查更新";
            d["I understand. Play with this client anyway."] = "我了解风险，仍然使用此客户端开始游戏。";
            d["Remove SoloStone and its copy of Hearthstone? Your own Hearthstone is not touched. Saves are kept unless you choose to delete them."] = "要移除 SoloStone 及其炉石传说副本吗？您自己的炉石传说不会受到影响。除非您选择删除，否则存档会被保留。";
            d["Remove SoloStone and its copy of Hearthstone? Your own Hearthstone is not touched. Saves are kept unless you choose to delete them. Everything in {0} is deleted, including anything you added there. Move your own files out first."] = "要移除 SoloStone 及其炉石传说副本吗？您自己的炉石传说不会受到影响。除非您选择删除，否则存档会被保留。{0} 中的所有内容都会被删除，包括您放在那里的任何文件。请先将您自己的文件移出。";
            d["Also delete my saves. This cannot be undone."] = "同时删除我的存档。此操作无法撤销。";
            d["Uninstall"] = "卸载";
            d["Keep SoloStone"] = "保留 SoloStone";
            d["SoloStone is not set up yet."] = "SoloStone 尚未完成设置。";
            // ---- Texts: templates ----
            d["Latest client we tested with: {0}"] = "我们测试过的最新客户端：{0}";
            d["Your client: {0}"] = "您的客户端：{0}";
            d["SoloStone: {0}"] = "SoloStone：{0}";
            d["About {0} needed. {1} available on that drive."] = "约需 {0}，该驱动器可用 {1}。";
            d["Remove SoloStone and its copy of Hearthstone? Your own Hearthstone is not touched. Saves are kept unless you choose to delete them. Everything in {0} is deleted, including anything you added there. Move your own files out first."] = "要移除 SoloStone 及其炉石传说副本吗？您自己的炉石传说不会受到影响。除非您选择删除，否则存档会被保留。{0} 中的所有内容都会被删除，包括您放在那里的任何文件。请先将您自己的文件移出。";
            // ---- Texts: verdicts ----
            d["This client works with SoloStone."] = "此客户端可与 SoloStone 配合使用。";
            d["SoloStone has not been tested with this Hearthstone version."] = "SoloStone 尚未针对此炉石传说版本进行测试。";
            d["SoloStone cannot use this client."] = "SoloStone 无法使用此客户端。";
            d[" Your build differs from the tested build."] = " 您的构建版本与测试版本不同。";
            d["Your build differs from the tested build."] = "您的构建版本与测试版本不同。";
            d["The game could not verify SoloStone's firewall protection and stopped. {0}"] = "游戏无法验证 SoloStone 的防火墙保护，因此已停止。{0}";
            d["SoloStone has not been tested with this Hearthstone version. Matches can break, and card text can differ from the rules."] = "SoloStone 尚未针对此炉石传说版本进行测试，对局可能出错，卡牌文本也可能与规则不符。";
            d["The game may still reject this client."] = "游戏仍可能拒绝此客户端。";
            d["SoloStone could not read it from the client files."] = "SoloStone 无法从客户端文件中读取版本。";
            d["This exact client is on SoloStone's known-bad list."] = "此确切客户端在 SoloStone 的已知问题列表中。";
            d["Battle.net is running. Quit Battle.net before using SoloStone."] = "战网正在运行。使用 SoloStone 前请退出战网。";
            d["Battle.net is still closing. This usually takes a minute, then SoloStone continues by itself."] = "战网仍在关闭中，通常需要一分钟，之后 SoloStone 会自动继续。";
            d["Hearthstone is running. Quit Hearthstone before using SoloStone."] = "炉石传说正在运行。使用 SoloStone 前请退出炉石传说。";
            d["SoloStone's game is running. Quit it before using SoloStone."] = "SoloStone 的游戏正在运行。使用 SoloStone 前请先退出它。";
            d["The new version's client check returned no readable result."] = "新版本的客户端检查未返回可读结果。";
            // ---- update status ----
            d["SoloStone is up to date."] = "SoloStone 已是最新版本。";
            d["Updates are not configured in this build. Everything else works."] = "此版本未配置更新功能，其他一切功能均可正常使用。";
            d["Updates are not set up in this build."] = "此版本未配置更新功能。";
            d["Update checks are off."] = "更新检查已关闭。";
            d["Checking for updates…"] = "正在检查更新…";
            d["Couldn't check for updates."] = "无法检查更新。";
            d["The last update is still finishing."] = "上一次更新仍在收尾。";
            d["Another update is still finishing. Start SoloStone again."] = "另一个更新仍在收尾，请重新启动 SoloStone。";
            d["The new version's client check could not run, so the update waits. SoloStone will try again next time."] = "无法对新版本执行客户端检查，因此更新暂缓。SoloStone 下次会重试。";
            d["This update no longer requires a new copy. Choose Update now again."] = "此更新不再需要新的副本，请再次点击“立即更新”。";
            d["The update's version is not valid."] = "更新版本号无效。";
            d["Installing the update…"] = "正在安装更新…";
            d["Downloading and checking the update…"] = "正在下载并校验更新…";
            d["Update skipped. You can play now. SoloStone will look again next time."] = "已跳过更新。您现在可以开始游戏，SoloStone 下次会再次检查。";
            d["No update this time. SoloStone will ask again next time."] = "本次不更新，SoloStone 下次会再次询问。";
            d["An update did not finish, so it was undone. Your earlier version is back."] = "更新未完成，已自动撤销，先前的版本已恢复。";
            d["Starting SoloStone…"] = "正在启动 SoloStone…";
            d["The game stopped. Your installation and saves were kept."] = "游戏已停止。您的安装和存档均已保留。";
            d["SoloStone is running. Quit from the game to close this window."] = "SoloStone 正在运行。请从游戏中退出后再关闭此窗口。";
            d["SoloStone is running. Quit from the game to close this launcher."] = "SoloStone 正在运行。请从游戏中退出后再关闭此启动器。";
            d["Wait until SoloStone finishes starting."] = "请等待 SoloStone 完成启动。";
            d["The game did not confirm the mod in time. SoloStone was stopped; your installation and saves were kept."] = "游戏未能及时确认模组加载。SoloStone 已停止，您的安装和存档均已保留。";
            d["The game closed before the offline safety plugin confirmed startup. Check the startup stage and log."] = "游戏在离线安全插件确认启动前就已关闭。请检查启动阶段和日志。";
            d["Another SoloStone operation is running. Wait for it to finish."] = "另一个 SoloStone 操作正在运行，请等待其完成。";
            d["There is no previous version to roll back to."] = "没有可回滚的先前版本。";
            d["The save restore could not finish. Close the game and retry recovery before playing."] = "存档恢复未能完成。请关闭游戏，重试恢复后再开始游戏。";
            d["SoloStone is finishing an update. The launcher opens by itself when it is done."] = "SoloStone 正在完成更新，完成后启动器会自动打开。";
            d["Stopped. Nothing else was changed."] = "已停止，其他内容均未改动。";
            d["Windows denied access to a folder. Choose a folder your account owns."] = "Windows 拒绝访问某个文件夹。请选择一个您账户拥有的文件夹。";
            d["A required file is missing, busy, or cannot be copied. Quit Battle.net and the game, check available space, then try again."] = "所需文件缺失、被占用或无法复制。请退出战网和游戏，检查可用空间后重试。";
            d["Firewall permission was cancelled. Your copy was kept. Choose offline protection in SoloStone before playing."] = "防火墙授权已取消。您的副本已保留。开始游戏前请在 SoloStone 中选择离线保护。";
            d["Permission wasn't given, so nothing was removed. Click Uninstall again."] = "未获得授权，因此未移除任何内容。请再次点击“卸载”。";
            d["The rules now look correct. Try launching again."] = "规则现在看起来正确，请再次尝试启动。";
            // ---- LauncherForm / LauncherModel ----
            d["Recopy without rollback"] = "不保留回滚重新复制";
            d["Recopy same build…"] = "重新复制相同版本…";
            d["Update SoloStone and client copy"] = "更新 SoloStone 与客户端副本";
            d["Checking Hearthstone folder and disk space…"] = "正在检查炉石传说文件夹和磁盘空间…";
            d["Update Hearthstone in Battle.net, quit Battle.net, then check your folder."] = "请在战网中更新炉石传说，退出战网，然后检查您的文件夹。";
            d["Ready to update your offline copy to Hearthstone {0}. "] = "准备将您的离线副本更新至炉石传说 {0}。";
            d["Both copies use Hearthstone {0}. Update Hearthstone in Battle.net first for a newer version. Recopy only for repair or a language change. "] = "两个副本使用的都是炉石传说 {0}。如需更新版本，请先在战网中更新炉石传说；仅在修复或更改语言时才需要重新复制。";
            d["Not enough free space to keep a rollback backup: free up {0} and click Check again to keep rollback available, or choose \"{1}\"."] = "可用空间不足以保留回滚备份：请释放 {0} 后点击“重新检查”以保留回滚，或选择“{1}”。";
            d["Your current {0} copy will be kept as a rollback backup. Saves stay untouched."] = "您当前的 {0} 副本将作为回滚备份保留，存档不会被改动。";
            d["Backing up your saves…"] = "正在备份您的存档…";
            d["Saving your choice…"] = "正在保存您的选择…";
            d["Back up saves"] = "备份存档";
            d["Rolling back…"] = "正在回滚…";
            d["AppContainer is ready. {0}"] = "AppContainer 已就绪。{0}";
            d["Windows Firewall protection verified."] = "Windows 防火墙保护已验证。";
            d["The internet block is in place again."] = "断网保护已重新生效。";
            d["Checking AppContainer protection…"] = "正在检查 AppContainer 保护…";
            d["Checking Windows Firewall…"] = "正在检查 Windows 防火墙…";
            d["Windows will ask for permission…"] = "Windows 将请求权限…";
            d["Updating your client copy…"] = "正在更新您的客户端副本…";
            d["Preparing the SoloStone and client update…"] = "正在准备 SoloStone 与客户端更新…";
            d["Deleting previous client backup copy…"] = "正在删除先前的客户端备份副本…";
            d["Removing SoloStone…"] = "正在移除 SoloStone…";
            d["SoloStone was removed."] = "SoloStone 已被移除。";
            d["Opening the SoloStone uninstaller…"] = "正在打开 SoloStone 卸载程序…";
            d["Client upgrade was cancelled. Your installation and saves were kept."] = "客户端升级已取消，您的安装和存档均已保留。";
            d["Client and SoloStone update cancelled."] = "客户端与 SoloStone 更新已取消。";
            d["Firewall permission was cancelled. AppContainer is still selected."] = "防火墙授权已取消，仍选择 AppContainer。";
            d["Offline protection: AppContainer (Beta). {0}"] = "离线保护：AppContainer（Beta）。{0}";
            d["Offline protection: Windows Firewall. AppContainer needs no admin prompt and only protects games started through SoloStone."] = "离线保护：Windows 防火墙。AppContainer 无需管理员提示，但只保护通过 SoloStone 启动的游戏。";
            d["The build is unchanged. Recopy the entire client for repair or language changes? Any previous rollback copy will be replaced."] = "版本未变化。是否为了修复或更改语言而重新复制整个客户端？之前的回滚副本将被替换。";
            d["\r\nThe current copy cannot be kept for rollback."] = "\r\n当前副本无法保留用于回滚。";
            d["Showing the SoloStone launcher."] = "正在显示 SoloStone 启动器。";
            // ---- file dialogs ----
            d["SoloStone save backup (*.zip)|*.zip"] = "SoloStone 存档备份 (*.zip)|*.zip";
            d["SoloStone backups and saves (*.zip;*.xml)|*.zip;*.xml|SoloStone save backup (*.zip)|*.zip|SoloStone profile (*.xml)|*.xml"] = "SoloStone 备份与存档 (*.zip;*.xml)|*.zip;*.xml|SoloStone 存档备份 (*.zip)|*.zip|SoloStone 配置文件 (*.xml)|*.xml";
            // ---- client copy upgrade problems ----
            d["Choose your updated Hearthstone folder first."] = "请先选择已更新的炉石传说文件夹。";
            d["That Hearthstone folder does not exist. Choose your Hearthstone folder with Browse."] = "该炉石传说文件夹不存在，请用“浏览”选择您的炉石传说文件夹。";
            d["The source Hearthstone folder and SoloStone's copy overlap. Choose your retail Hearthstone folder."] = "源炉石传说文件夹与 SoloStone 的副本重叠，请选择您正式安装的炉石传说文件夹。";
            d["The staged release could not verify bindings for that Hearthstone folder."] = "暂存的版本无法验证与该炉石传说文件夹的绑定。";
            d["The updated client has a different executable list. The existing firewall rules do not cover a safe combined update."] = "更新后的客户端可执行文件列表不同，现有防火墙规则无法安全覆盖合并更新。";
            d["Your copy folder path is too long for the new client's deepest file."] = "您的副本文件夹路径过长，无法容纳新客户端最深的文件。";
            d["Play the newly installed SoloStone version once to finish its update before replacing or restoring the client copy."] = "请先启动一次新安装的 SoloStone 以完成其更新，然后再替换或恢复客户端副本。";
            d["SoloStone is not set up yet."] = "SoloStone 尚未完成设置。";
            // ---- GitHub updates panel ----
            d["Official updates · GitHub"] = "官方动态 · GitHub";
            d["Refresh"] = "刷新";
            d["Fetching official releases from GitHub…"] = "正在从 GitHub 获取官方更新…";
            d["Couldn't reach GitHub. Check your connection."] = "无法连接 GitHub，请检查网络连接。";
            d["Open GitHub ↗"] = "打开 GitHub ↗";
            d["Up to date"] = "已是最新";
            d["New version available"] = "有新版本";
            d["View full release notes ↗"] = "查看完整更新日志 ↗";
            d["Updated at {0}"] = "更新于 {0}";
            d["No release notes for this version."] = "此版本没有发布说明。";
            // ---- account profile card ----
            d["Account profile"] = "账号档案";
            d["Card collection"] = "卡牌收藏";
            d["Ladder rank"] = "天梯段位";
            d["Classic"] = "经典";
            d["Standard"] = "标准";
            d["Wild"] = "狂野";
            d["Unranked"] = "未定级";
            d["Not played"] = "未出战";
            d["Placement {0}/{1}"] = "定级 {0}/{1}";
            d["Win streak {0}"] = "连胜 {0}";
            d["Star bonus ×{0}"] = "星数加成 ×{0}";
            d["Best {0}"] = "最佳 {0}";
            d["Hidden rating {0}"] = "隐藏分 {0}";
            d["MMR {0}"] = "隐藏分 {0}";
            d["No games yet"] = "尚无对局";
            d["Gold"] = "金币";
            d["Arcane dust"] = "奥术之尘";
            d["Matches"] = "对局";
            d["Legend · #{0}"] = "传说 · 第 {0} 名";
            d["No save data yet"] = "暂无存档数据";
            d["Save data could not be read"] = "无法读取存档数据";
            d["Your account data appears here once a save exists."] = "创建或载入存档后，这里会显示您的账号数据。";
            d["Rank:Bronze"] = "青铜";
            d["Rank:Silver"] = "白银";
            d["Rank:Gold"] = "黄金";
            d["Rank:Platinum"] = "白金";
            d["Rank:Diamond"] = "钻石";
            d["Legend"] = "传说";
            d["Mage"] = "法师";
            d["Paladin"] = "圣骑士";
            d["Priest"] = "牧师";
            d["Warrior"] = "战士";
            d["Druid"] = "德鲁伊";
            d["Hunter"] = "猎人";
            d["Rogue"] = "潜行者";
            d["Shaman"] = "萨满祭司";
            d["Warlock"] = "术士";
            d["Death Knight"] = "死亡骑士";
            d["Demon Hunter"] = "恶魔猎手";
            // ---- theme library ----
            d["Theme library"] = "主题库";
            d["Pick a theme and apply it. Import a .sstheme package to add your own design."] = "点选主题后点击“应用主题”；导入 .sstheme 主题包即可使用自制主题。";
            d["Apply theme"] = "应用主题";
            d["Import theme package…"] = "导入主题包…";
            d["Import theme package"] = "导入主题包";
            d["Export editable template…"] = "导出可编辑模板…";
            d["Export editable template"] = "导出可编辑模板";
            d["Delete theme"] = "删除主题";
            d["Esc to close"] = "Esc 关闭";
            d["In use"] = "使用中";
            d["Built-in"] = "内置";
            d["Custom"] = "自定义";
            d["SoloStone theme package (*.sstheme;*.zip)|*.sstheme;*.zip"] = "SoloStone 主题包 (*.sstheme;*.zip)|*.sstheme;*.zip";
            d["SoloStone theme package (*.sstheme)|*.sstheme"] = "SoloStone 主题包 (*.sstheme)|*.sstheme";
            d["Imported “{0}”. Click Apply theme to use it."] = "已导入《{0}》，点击“应用主题”即可使用。";
            d["Import failed: the theme package is invalid or damaged."] = "导入失败：主题包无效或已损坏。";
            d["Template exported: {0} — edit theme.json / bg.jpg, zip it as .sstheme and import it back."] = "已导出模板：{0} — 修改 theme.json / bg.jpg 等文件后压缩为 .sstheme 再导入即可。";
            d["Could not write the theme package."] = "无法写入主题包。";
            d["Delete the custom theme “{0}”?"] = "要删除自制主题《{0}》吗？";
            d["Deleted “{0}”."] = "已删除《{0}》。";
            d["Sakura petals"] = "樱花飘落";
            d["Falling snow"] = "飞雪";
            d["Rising embers"] = "星火升腾";
            d["Still air"] = "静止";
            d["Drifting sparks"] = "微光飘动";
            d["Anime"] = "二次元";
            d["Realistic"] = "写实";
            d["Dark fantasy"] = "暗黑奇幻";
            d["Grand hall"] = "宏伟圣殿";
            d["Classic hall"] = "经典厅堂";
            d["Mirror split"] = "镜像分栏";
            d["Data ribbon"] = "数据横带";
            d["Gilded gradient"] = "鎏金渐变";
            d["Neon glow"] = "霓虹辉光";
            d["Frost chrome"] = "霜银金属";
            d["Molten flame"] = "熔岩烈焰";
            d["How to make a theme:\r\n1. Unzip this package. Edit theme.json, bg.jpg (background, 16:10 recommended) and optionally crest.png.\r\n2. theme.json keys: name (zh/en), layout (classic | mirror | ribbon), textEffect (gold | neon | chrome | flame), particles (embers | sakura | snow | ash | none), palette colours (#rrggbb), uiFont / displayFont (any installed font name).\r\n3. Zip the files back (theme.json must sit at the root of the zip) and rename the file to .sstheme.\r\n4. In the launcher open Theme library > Import theme package and pick the .sstheme file.\r\n"] = "自制主题说明：\r\n1. 解压此模板，修改 theme.json、bg.jpg（背景图，建议 16:10）以及可选的 crest.png（徽章）。\r\n2. theme.json 字段：name（中/英名称）、layout（classic 经典 | mirror 镜像 | ribbon 数据横带）、textEffect（gold 鎏金 | neon 霓虹 | chrome 霜银 | flame 烈焰）、particles（embers 星火 | sakura 樱花 | snow 飞雪 | ash 余烬 | none 无）、palette 配色（#rrggbb）、uiFont / displayFont（任意已安装字体名）。\r\n3. 重新压缩这些文件（theme.json 必须在压缩包根目录），把扩展名改为 .sstheme。\r\n4. 在启动器打开“主题库 > 导入主题包”，选择该 .sstheme 文件即可。\r\n";
            d["OK"] = "确定";
            // ---- save manager ----
            d["Save manager"] = "存档管理";
            d["Switching silently moves save files; a blank slot gets a brand-new profile the next time the game starts."] = "切换存档会静默移动存档文件；空白存档槽会在下次启动游戏时自动创建全新档案。";
            d["Switch to this save"] = "切换到此存档";
            d["New blank save"] = "新建空白存档";
            d["Duplicate current"] = "复制当前存档";
            d["Duplicate current save"] = "复制当前存档";
            d["Rename"] = "重命名";
            d["Rename save"] = "重命名存档";
            d["New save"] = "新存档";
            d["My save"] = "我的存档";
            d["{0} copy"] = "{0} 副本";
            d["Copy of {0}"] = "{0} 的副本";
            d["Save slot not found."] = "未找到该存档槽。";
            d["Save switched. It takes effect the next time the game starts."] = "存档已切换，下次启动游戏时生效。";
            d["Selected save"] = "已选存档";
            d["Empty slot"] = "空存档";
            d["Empty slot · a new profile is created when the game starts"] = "空存档 · 游戏启动时会创建全新档案";
            d["A brand-new profile is created the first time the game starts with this slot active."] = "切换到此槽后首次启动游戏，会自动创建一个全新的存档档案。";
            d["Ladder"] = "段位";
            d["Collection"] = "收藏";
            d["Highest class"] = "最高职业";
            d["Card collection"] = "卡牌收藏";
            d["Class levels"] = "各职业等级";
            d["{0} played · {1} won"] = "共 {0} 场 · 胜 {1} 场";
            d["Quit the game first, then switch saves."] = "请先退出游戏（含后台的 SoloStone），再切换存档。";
            d["Switch to “{0}”?\n\nThe current save is archived silently first; the next game launch will use the selected save."] = "要切换到《{0}》吗？\n\n当前存档会先被静默归档保存；下次启动游戏将使用所选存档。";
            d["Switched to “{0}”. It takes effect the next time the game starts."] = "已切换到《{0}》，下次启动游戏即生效。";
            d["Created blank slot “{0}”. Switch to it and start the game to create a brand-new profile."] = "已创建空白存档《{0}》。切换到它并启动游戏，即会创建全新档案。";
            d["Copied the current save to “{0}”."] = "已把当前存档复制为《{0}》。";
            d["Renamed “{0}” to “{1}”."] = "已将《{0}》重命名为《{1}》。";
            d["Could not archive the current save. Nothing was changed."] = "无法归档当前存档，未做任何改动。";
            d["Switching saves failed. Your previous save is untouched."] = "切换存档失败，您之前的存档未被改动。";
            return d;
        }
    }
}