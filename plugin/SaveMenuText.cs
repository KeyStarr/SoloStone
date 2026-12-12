// Only presentation strings depend on the running client language. Never translate a save name or an id.
internal static class SaveMenuText
{
    internal static bool Chinese => NativeLanguageOption.Running == "zhCN";
    internal static string Choose => Chinese ? "选择存档" : "Choose save";
    internal static string Create => Chinese ? "创建存档" : "Create save";
    internal static string New => Chinese ? "+ 新建存档" : "+ New save";
    internal static string Previous => Chinese ? "上一页" : "Previous";
    internal static string Name => Chinese ? "名称" : "Name";
    internal static string SaveName => Chinese ? "存档名称" : "Save name";
    internal static string Meta => Chinese ? "对战环境" : "Meta";
    internal static string Pace => Chinese ? "成长速度" : "Pace";
    internal static string Difficulty => Chinese ? "对手难度" : "NPC Difficulty";
    internal static string Unknown => Chinese ? "未知难度" : "Unknown difficulty";
    internal static string NextMatch => Chinese ? "从下一场对战开始生效。" : "Applies from your next match.";
    internal static string Progress => Chinese ? "已取得的进度会保留。" : "Earned progress is kept.";
    internal static string Cards(string english) => Chinese ? "拥有全部卡牌" : english;
    internal static string Decks => Chinese ? "解锁全部套牌" : "All decks";
    internal static string Cosmetics => Chinese ? "解锁全部外观" : "All cosmetics";
    internal static string Gold => Chinese ? "无限金币" : "Infinite gold";
    internal static string Dust => Chinese ? "无限奥术之尘" : "Infinite dust";
    internal static string Legend => Chinese ? "初始排名为传说第 1 名" : "Start at Legend #1";
    internal static string Loading => Chinese ? "正在加载存档…" : "Loading save…";
    internal static string Sandbox => Chinese ? "沙盒模式（可选）" : "Sandbox (optional)";
    internal static string Hint => Chinese ? "存档创建后，沙盒选项无法更改。" : "Sandbox options are locked in when the save is created.";
    internal static string Tooltip => Chinese ? "沙盒模式" : "Sandbox";

    internal static string Unavailable(string reason) => Chinese ? "（不可用：" + reason + "）" : " (unavailable: " + reason + ")";
    internal static string DeleteTitle => Chinese ? "删除存档" : NativeSaveDeleteText.Header;

    internal static string DeleteFailure(string outcome)
    {
        if (Chinese) switch (outcome)
        {
            case "refused-pending": return "此存档有未结束的对战。请先进入存档，完成对战或认输。";
            case "refused-legacy": return "无法在此删除原始存档。";
            case "refused-in-use": return "此存档正在别处使用，请先关闭。";
            case "refused-unknown": return "此存档已不在列表中。";
            case "refused-unreadable": return "存档文件已锁定或无法读取，暂时无法确认是否有未结束的对战。请稍后重试。";
            case "refused-current": return "此存档正在使用，请先切换存档。";
            case "refused-match": return "请先结束当前对战。";
            case "refused-bound": return "暂时无法删除存档。";
        }
        return NativeSaveDeleteText.Failure(outcome);
    }

    internal static string Manage => Chinese ? "管理" : NativeSaveDeleteText.ManageLabel;
    internal static string MetaLabel(string english) => Chinese && english == "Violet Hold — September 2026"
        ? "紫罗兰监狱 — 2026年9月" : english;
    internal static string Backlog(string english) => Chinese ? "此功能仍在计划中。" : english;

    internal static string Level(string id)
    {
        if (Chinese) switch (id)
        {
            case NpcDifficultyIds.Easy: return "简单";
            case NpcDifficultyIds.Medium: return "中等";
            case NpcDifficultyIds.Hard: return "困难";
            case NpcDifficultyIds.Extreme: return "极限";
        }
        return NpcDifficultyIds.Name(id);
    }

    internal static string Summary(string id)
    {
        if (Chinese) switch (id)
        {
            case NpcDifficultyIds.Easy: return "轻松上手，套牌较弱，对手是新手";
            case NpcDifficultyIds.Medium: return "难度适中，略低于完整天梯";
            case NpcDifficultyIds.Hard: return "完整天梯，套牌强劲，对手老练";
            case NpcDifficultyIds.Extreme: return "敬请期待";
        }
        return NpcDifficultyIds.Summary(id);
    }

    internal static string Tier(string name)
    {
        if (Chinese) switch (name)
        {
            case "Dad-gamer": return "休闲";
            case "Normie": return "标准";
            case "Grinder": return "耐力挑战";
            case "Retail": return "正式服节奏";
        }
        return name;
    }

    internal static string Estimate(string deck, string half) => Chinese
        ? "组一套主流套牌约 " + deck + " 小时 · 收集一半卡牌约 " + half + " 小时"
        : "one meta deck ~" + deck + " h · half collection ~" + half + " h";

    internal static string PaceTip(string id, string summary)
    {
        if (!Chinese) return summary
            + "\nDeck estimate: one specific shipped meta deck bought from the shop by a new player (median quote)."
            + "\nIncludes recipe fee and locked Core copies; match gold/dust only, no one-time grants."
            + "\nGrant-only card prerequisites excluded."
            + "\n50% wins, 6 games/hour; dust valued at half its amount in gold."
            + "\nChange later under Options > Pace; earned progress is kept.";
        switch (id)
        {
            case "relaxed-6x": summary = "天梯晋级更快，6 倍对战奖励，3 倍职业经验。"; break;
            case "standard-2x": summary = "天梯规则接近正式服，双倍对战奖励和职业经验。"; break;
            case "grinder": summary = "没有额外星数，对战奖励和职业经验为 0.75 倍。"; break;
            case "retail":
                summary = "对战奖励和职业经验为 0.4 倍，接近正式服免费玩家每天玩两小时的收益。"; break;
        }
        return summary
            + "\n组牌耗时按新玩家在商店购买指定主流套牌的报价中位数估算。"
            + "\n包含套牌配方费和未解锁的核心卡牌，仅计算对战获得的金币和奥术之尘，不含一次性奖励。"
            + "\n不计入只能通过赠送获取的前置卡牌。"
            + "\n按胜率 50%、每小时 6 局估算，每 2 点奥术之尘折合 1 金币。"
            + "\n可在选项中更改成长速度，已有进度会保留。";
    }
}
