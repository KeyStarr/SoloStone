using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SoloStoneLauncher
{
    /// <summary>
    /// 极轻量本地化层：界面文字统一在这里翻译。
    /// 语言判定顺序：命令行 --lang=zh|en → 环境变量 SOLOSTONE_LANG → 系统 UI 语言（默认英文）。
    /// 中文是原文；英文通过“整句映射 + 动态句式规则”翻译，命中不了的原样返回（便于发现漏翻）。
    /// </summary>
    public static class Lang
    {
        public static readonly bool IsZh = Decide();

        private static bool Decide()
        {
            string forced = "";
            try
            {
                foreach (string a in Environment.GetCommandLineArgs())
                {
                    if (a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase))
                        forced = a.Substring(7).Trim().ToLowerInvariant();
                }
            }
            catch (Exception) { }
            if (forced.Length == 0)
                forced = (Environment.GetEnvironmentVariable("SOLOSTONE_LANG") ?? "").Trim().ToLowerInvariant();

            if (forced == "zh" || forced == "zh-cn" || forced == "cn") return true;
            if (forced == "en" || forced == "en-us") return false;

            try
            {
                string two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                return string.Equals(two, "zh", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private sealed class Rule
        {
            public Regex Re;
            public string To;
            public Rule(string pattern, string to)
            {
                Re = new Regex(pattern, RegexOptions.CultureInvariant);
                To = to;
            }
        }

        private static readonly Dictionary<string, string> Map = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // ── 主界面 ──
            { "SoloStone Mod 控制台", "SoloStone Mod Console" },
            { "SoloStone Mod 控制台已就绪", "SoloStone Mod console ready" },
            { "SoloStone 插件", "SoloStone Plugin" },
            { "SoloStone 插件 · 卡拉赞 13/13", "SoloStone Plugin · Karazhan 13/13" },
            { "卡拉赞 13/13", "Karazhan 13/13" },
            { "MOD 控制台 · 卡拉赞 13/13 · 离线 Aurora 引擎", "MOD CONSOLE · KARAZHAN 13/13 · OFFLINE AURORA ENGINE" },
            { "安装 / 修复插件", "Install / Repair" },
            { "校验完整性", "Verify Files" },
            { "回滚备份", "Roll Back" },
            { "启动游戏", "Launch Game" },
            { "停止插件", "Stop Plugin" },
            { "F5 · 插件随游戏进程启动", "F5 · plugin starts with the game" },
            { "清空日志", "Clear Log" },
            { "存档备份", "Saves" },
            { "诊断包", "Diagnostics" },
            { "浏览…", "Browse…" },
            { "自动检测", "Auto-detect" },
            { "开源协议 · 已签署", "License · Signed" },
            { "游戏目录", "Game Folder" },
            { "需选择含 Hearthstone.exe 的客户端根目录", "Select the folder that contains Hearthstone.exe" },
            { "运行日志", "Run Log" },
            { "关键行自动跟随", "Auto-follow key lines" },
            { "等待操作", "Idle" },
            { "环境自检", "Environment" },
            { "6 项", "6 checks" },
            { "版本", "VERSION" },
            { "构建", "BUILD" },
            { "端口", "PORT" },
            { "备份", "BACKUPS" },
            { "进程", "PROCESS" },
            { "未运行", "Not running" },
            { "未选择游戏目录", "No game folder selected" },
            { "插件就绪", "Plugin ready" },
            { "插件未安装", "Plugin not installed" },
            { "插件文件异常", "Plugin files damaged" },
            { "插件运行中", "Plugin running" },
            { "插件启动中", "Plugin starting" },
            { "正在写入插件文件", "Writing plugin files" },
            { "游戏本体", "Game client" },
            { "BepInEx 注入", "BepInEx injection" },
            { "规则引擎", "Rules engine" },
            { "主插件", "Main plugin" },
            { "客户端指向", "Client target" },
            { "本地端口 1119", "Local port 1119" },
            { "就绪", "Ready" },
            { "缺失", "Missing" },
            { "未知", "Unknown" },
            { "已指向", "Linked" },
            { "未指向", "Not linked" },
            { "已监听", "Listening" },
            { "被占用", "In use" },
            { "空闲", "Free" },
            { "全部数据只写入游戏目录 · 备份保存在 patch-backups · 不在 C 盘生成任何文件", "All data stays in the game folder · backups live in patch-backups · nothing is written to C:" },
            { "Karazhan 13/13 · 插件控制台 v1.0 · F5 启动 / F6 安装", "Karazhan 13/13 · Console v1.0 · F5 launch / F6 install" },
            { "安装仅覆盖插件文件，saves 与游戏本体不受影响", "Only plugin files are replaced — saves and the game client are untouched" },
            { "完整性自校验：完整（已封装）", "Integrity: sealed & verified" },
            { "完整性自校验：源码构建（未启用发布级自校验）", "Integrity: source build (release seal off)" },
            { "警告：启动器正以“低完整性”运行（客户端目录带 Low 标签）。", "Warning: the launcher is running at Low integrity (the client folder carries a Low label)." },
            { "  这会让游戏内 BepInEx 无法写入配置，从而退化成原版游戏。", "  BepInEx inside the game cannot write its config, so the game falls back to vanilla." },
            { "  请点“安装 / 修复插件”校正目录权限，然后重启本程序。", "  Click “Install / Repair” to fix folder permissions, then restart this program." },
            { "请先选择客户端目录，再使用存档备份。", "Pick a game folder before using Saves." },
            { "没有可用的备份。", "No backups available." },
            { "游戏正在运行，请先停止插件再安装。", "The game is running — stop the plugin before installing." },

            // ── 状态与进度 ──
            { "正在校验并写入插件文件…", "Verifying and writing plugin files…" },
            { "安装完成 · 插件就绪", "Install complete · plugin ready" },
            { "安装失败 · 已回滚", "Install failed · rolled back" },
            { "安装失败", "Install failed" },
            { "插件已部署完成，可以启动游戏。", "Plugin deployed — you can launch the game." },
            { "安装未完成。", "Install did not complete." },
            { "已校正客户端目录权限与完整性标签（避免 BepInEx 注入失败）", "Folder permissions and integrity label corrected (prevents BepInEx injection failure)" },
            { "正在逐文件校验 SHA-256…", "Verifying SHA-256 per file…" },
            { "校验通过", "Verification passed" },
            { "存在异常文件", "Damaged files found" },
            { "回滚完成", "Rollback complete" },
            { "回滚失败", "Rollback failed" },
            { "正在收集环境信息与日志…", "Collecting environment info and logs…" },
            { "诊断包已导出", "Diagnostics exported" },
            { "诊断包导出失败", "Diagnostics export failed" },
            { "正在打包存档…", "Packing saves…" },
            { "存档快照失败", "Snapshot failed" },
            { "还原存档", "Restore saves" },
            { "还原失败", "Restore failed" },

            // ── 回滚窗 ──
            { "回滚到安装前快照", "Roll back to a pre-install snapshot" },
            { "选择一次安装前的备份，把插件文件恢复到当时状态。", "Pick a pre-install backup and restore the plugin files to that state." },
            { "存档 saves 不在备份范围内，始终不会被改动。", "The saves folder is never part of these backups and is left untouched." },
            { "回滚会覆盖当前插件文件；若已启动游戏请先停止。", "Rolling back overwrites current plugin files — stop the game first if it is running." },
            { "恢复此快照", "Restore this snapshot" },
            { "取消", "Cancel" },
            { "时间未知", "time unknown" },

            // ── 提示窗 ──
            { "重要提示", "Important" },
            { "重要提示 · 本项目完全免费", "IMPORTANT · THIS PROJECT IS COMPLETELY FREE" },
            { "我已知晓 · 继续启动", "Understood · Launch" },
            { "我已知晓 · 进入", "Understood · Continue" },
            { "取消启动", "Cancel" },
            { "启动前请再确认一次：本程序不收费。", "One more check before launch: this program is free." },
            { "协议已记录。请再确认一次：本程序不收费。", "License recorded. One more check: this program is free." },

            // ── 存档中心 ──
            { "整包快照 saves 目录 · 还原前自动留档 · 不写 C 盘", "Whole-folder snapshot of saves · auto-keeps the old set before restore · nothing written to C:" },
            { "快照与还原都在客户端目录内完成；价格为零，任何收费都是诈骗。", "Snapshots and restores happen inside the game folder. This is free — anyone charging you is scamming you." },
            { "立即快照", "Snapshot now" },
            { "还原所选", "Restore selected" },
            { "打开备份目录", "Open folder" },
            { "还没有快照 · 点左下角「立即快照」把当前存档打包", "No snapshots yet — click “Snapshot now” to pack the current saves." },
            { "（暂无快照）", "(no snapshots)" },
            { "先在列表里选中一份快照。", "Select a snapshot in the list first." },
            { "当前存档会先改名为 saves.old-时间戳 留在原地，可手动换回。", "The current saves folder is renamed to saves.old-<timestamp> and kept in place, so you can swap it back manually." },

            // ── 协议窗 ──
            { "SoloStone 开源使用协议", "SoloStone Open Source License" },
            { "签署并进入", "Sign & Enter" },
            { "关闭", "Close" },
            { "退出启动器", "Exit launcher" },
            { "开源使用协议", "OPEN SOURCE LICENSE" },
            { "已签署 · 仅查看", "Signed · view only" },
            { "首次启动必须签署 · 禁止倒卖", "Signature required on first run · resale prohibited" },
            { "禁止倒卖 · 禁止付费分发", "NO RESALE" },
            { "加密校验", "ENCRYPTED" },
            { "协议全文 · 内容加密存储", "Full text · stored encrypted" },
            { "我已完整阅读并同意上述全部条款（第 1–7 条）", "I have read and agree to all terms above (1–7)" },
            { "请输入这句话并确认签署：", "Type this sentence to sign:" },
            { "① 先勾选同意条款", "① Tick the agreement first" },
            { "② 再输入上面那句话", "② Then type the sentence above" },
            { "文字不匹配，请照抄一遍", "Text does not match — copy it exactly" },
            { "✓ 校验通过，可签署", "✓ Verified — ready to sign" },
            { "签署记录只写入启动器所在目录，不写注册表、不产生 C 盘文件", "The signature record is written next to the launcher only — no registry, no files on C:" },
            { "已签署时间：", "Signed at: " },
            { "记录缺失", "no record" },
            { "签署记录经 HMAC 签名，修改或删除后需重新签署。", "The signature record is HMAC-signed; editing or deleting it forces a new signature." },
            { "协议数据以 AES-256 加密内嵌于程序，移除或篡改将导致启动器拒绝启动。", "The license is AES-256 encrypted inside the executable; removing or altering it makes the launcher refuse to start." },
            { "SoloStone 插件 · Karazhan 13/13 · 开源协议 v1.0", "SoloStone Mod · Karazhan 13/13 · License v1.0" },
            { "在这里输入上面那句话", "Type the sentence above" },
            { "无法保存签署记录", "Cannot save signature" },

            // ── 其它对话框 ──
            { "无法安装插件", "Install failed" },
            { "请选择包含 Hearthstone.exe 的客户端根目录。", "Pick the client folder that contains Hearthstone.exe." },
            { "未在常见位置找到含 Hearthstone.exe 的客户端目录。", "No folder containing Hearthstone.exe was found in the usual locations." },
            { "选择炉石离线客户端根目录（包含 Hearthstone.exe）", "Select the Hearthstone client folder (contains Hearthstone.exe)" },
            { "把存档还原到 {0}？", "Restore saves to {0}?" },
            { "存档快照完成：", "Snapshot complete: " },
            { "诊断包已生成：", "Diagnostics written: " },
            { "现在打开所在文件夹吗？", "Open the containing folder now?" },
            { "SoloStone 启动器已经在运行了。", "SoloStone launcher is already running." },
            { "SoloStone · 协议校验失败", "SoloStone · License check failed" },
            { "开源协议数据校验失败，启动器拒绝运行。", "License data failed verification; the launcher refuses to run." },
            { "请使用完整、未经修改的启动器文件。", "Use the complete, unmodified launcher." },
            { "启动器自校验失败：", "Launcher integrity check failed: " },
            { "校验失败：", "Check failed: " },
            { "文件已被修改，可能是破解、去协议或打包过程中的篡改。", "The file has been modified — likely cracking, license removal, or tampering during repackaging." },
            { "请从官方渠道重新获取原版（本程序免费，任何收费都是诈骗）。", "Get a clean copy from the official channel (this program is free — anyone charging you is scamming you)." },
            { "SoloStone · 完整性校验失败", "SoloStone · Integrity check failed" },

            // ── 自校验状态 ──
            { "未校验", "not checked" },
            { "完整（已封装）", "sealed & verified" },
            { "源码构建（未启用发布级自校验）", "source build (release seal off)" },
            { "文件完整", "file intact" },
            { "文件哈希与发布时不一致", "file hash differs from the release" },
            { "未封装（开发构建）", "unsealed (development build)" },
            { "文件内未找到校验标记", "seal marker not found in file" },
            { "校验槽位越界", "seal slot out of range" },
            { "无法定位自身文件", "cannot locate its own file" }
        };

        private static readonly Rule[] Rules =
        {
            // 主界面动态值
            new Rule(@"^游戏 (.*)$", @"GAME $1"),
            new Rule(@"^内置插件包：(.*)$", @"Built-in package: $1"),
            new Rule(@"^([0-9]+) 个文件 / (.*) · 目标游戏 (.*)$", @"$1 files / $2 · target game $3"),
            new Rule(@"^开源禁售协议已签署(（.*）)? · 严禁倒卖 / 付费分发$", @"License signed$1 · resale and paid distribution prohibited"),
            new Rule(@"^完整性自校验：(.*)$", @"Integrity: $1"),
            new Rule(@"^环境检测：目录 (.*)$", @"Scanning folder: $1"),
            new Rule(@"^插件文件 ([0-9]+)/([0-9]+) 校验通过(，缺失 [0-9]+)?(，不一致 [0-9]+)?$", @"Plugin files $1/$2 verified$3$4"),
            new Rule(@"^检测到已在运行的游戏进程 PID ([0-9]+) · 接管监听$", @"Attached to running game PID $1 · taking over the listener"),
            new Rule(@"^Aurora 本地引擎已监听 127\.0\.0\.1:([0-9]+) · 插件就绪$", @"Aurora engine listening on 127.0.0.1:$1 · plugin ready"),
            new Rule(@"^已启动 Hearthstone\.exe（PID ([0-9]+)），等待 Aurora 引擎监听 127\.0\.0\.1:([0-9]+)…$", @"Hearthstone.exe started (PID $1), waiting for Aurora on 127.0.0.1:$2…"),
            new Rule(@"^开始安装 / 修复插件 → (.*)$", @"Installing / repairing plugin → $1"),
            new Rule(@"^开始校验插件完整性…$", @"Verifying plugin integrity…"),
            new Rule(@"^校验结果：正常 ([0-9]+) · 不一致 ([0-9]+) · 缺失 ([0-9]+)$", @"Result: ok $1 · modified $2 · missing $3"),
            new Rule(@"^  … 其余 ([0-9]+) 项略$", @"  … $1 more omitted"),
            new Rule(@"^开始回滚：(.*)$", @"Rolling back: $1"),
            new Rule(@"^正在回滚至 (.*)$", @"Rolling back to $1"),
            new Rule(@"^开始导出诊断包…$", @"Exporting diagnostics…"),
            new Rule(@"^诊断包已生成：(.*)（(.*)）$", @"Diagnostics written: $1 ($2)"),
            new Rule(@"^无法安装：(.*)$", @"Cannot install: $1"),
            new Rule(@"^无法启动：(.*)$", @"Cannot launch: $1"),
            new Rule(@"^插件文件不完整（缺失 ([0-9]+) · 不一致 ([0-9]+)），请先点“安装 / 修复插件”。$", @"Plugin files incomplete (missing $1 · modified $2) — click “Install / Repair” first."),
            new Rule(@"^已取消启动：未确认提示。$", @"Launch cancelled: prompt not confirmed."),
            new Rule(@"^提示文案校验失败，已阻止启动：(.*)$", @"Notice verification failed — launch blocked: $1"),
            new Rule(@"^启动失败：(.*)$", @"Launch failed: $1"),
            new Rule(@"^BepInEx 注入失败：Doorstop 预加载器异常退出，游戏会以原版模式运行。$", @"BepInEx injection failed: the Doorstop preloader exited — the game will run vanilla."),
            new Rule(@"^  原因：(.*)$", @"  Cause: $1"),
            new Rule(@"^  处理：点“安装 / 修复插件”，确认没有其它程序占用游戏目录文件后再次启动。$", @"  Fix: click “Install / Repair”, make sure no other program locks the game folder, then launch again."),
            new Rule(@"^正在关闭游戏进程 PID ([0-9]+)…$", @"Closing game process PID $1…"),
            new Rule(@"^已识别客户端目录：(.*)$", @"Client folder detected: $1"),
            new Rule(@"^自动检测未找到客户端目录，请手动浏览选择。$", @"Auto-detect found nothing — browse manually."),
            new Rule(@"^游戏进程已退出（PID ([0-9]+)）$", @"Game process exited (PID $1)"),
            new Rule(@"^游戏正在运行，请先停止插件再安装。$", @"The game is running — stop the plugin before installing."),
            new Rule(@"^已运行 (.*) · Aurora 已就绪 · PID ([0-9]+)$", @"up $1 · Aurora ready · PID $2"),
            new Rule(@"^PID ([0-9]+) · 已运行 (.*?)( · Aurora 已就绪)?$", @"PID $1 · up $2$3"),
            new Rule(@"^等待游戏内的 Aurora 引擎监听 127\.0\.0\.1:([0-9]+)…$", @"Waiting for Aurora to listen on 127.0.0.1:$1…"),
            new Rule(@"^卡拉赞 13/13 · ([0-9]+) 个文件校验通过$", @"Karazhan 13/13 · $1 files verified"),
            new Rule(@"^内置 ([0-9]+) 个插件文件待部署$", @"$1 built-in plugin files to deploy"),
            new Rule(@"^缺失 ([0-9]+) · 不一致 ([0-9]+)，建议修复安装$", @"missing $1 · modified $2 — repair recommended"),
            new Rule(@"^(.*) 份$", @"$1"),
            new Rule(@"^(.*) · ([0-9]+) 个文件 · (.*)$", @"$1 · $2 files · $3"),
            new Rule(@"^已生成 (.*)$", @"Created $1"),
            new Rule(@"^签署记录(.*)$", @"Signature record$1"),
            new Rule(@"^已签署时间：(.*)$", @"Signed at: $1"),
            new Rule(@"^把存档还原到 ([0-9\- :]+)？\r?\n\r?\n当前存档会先改名为 saves\.old-时间戳 留在原地，可手动换回。$", @"Restore saves to $1?\n\nThe current saves folder is first renamed to saves.old-<timestamp> and kept in place, so you can swap it back manually."),
            new Rule(@"^存档快照完成：(.*)（([0-9]+) 个文件，(.*)）$", @"Snapshot complete: $1 ($2 files, $3)"),
            new Rule(@"^存档快照完成：(.*)$", @"Snapshot complete: $1")
        };

        /// <summary>翻译一条界面文字；中文环境或未命中时原样返回。</summary>
        public static string T(string s)
        {
            if (IsZh || string.IsNullOrEmpty(s)) return s;

            string hit;
            if (Map.TryGetValue(s, out hit)) return hit;

            for (int i = 0; i < Rules.Length; i++)
            {
                Rule r = Rules[i];
                if (r.Re.IsMatch(s)) return r.Re.Replace(s, r.To);
            }
            return s;
        }
    }
}
