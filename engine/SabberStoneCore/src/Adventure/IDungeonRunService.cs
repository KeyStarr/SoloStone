using System.Collections.Generic;
using SabberStoneCore.Model;

namespace SabberStoneCore.Adventure
{
    /// <summary>插件持有一个实例，只在主线程调用。不引用客户端库和网络代码。
    /// 构造：new DungeonRunService(IRunStore store, IAdventureClientData client, string dataDirectory)。</summary>
    public interface IDungeonRunService
    {
        /// <summary>客户端读存档（登录时的初始状态和之后的 Request 都走这里）：某个冒险服务器键（大劫案普通 55、英雄 344）下的全部子键。
        /// 没有跑团时也要给出 NextBossFight(19) = 5 个章节预览首领，否则章节页显示不出首领。</summary>
        IReadOnlyDictionary<long, long[]> ServerSubkeys(long adventureDataKey);

        /// <summary>客户端写存档（选英雄/技能/卡组、选卡包、选宝藏、放弃、各种“已看过”标记……），照 OpenHS HeistRuns.ClientWrote 解释；
        /// 不认识的子键原样保存，下次 ServerSubkeys 原样返回。同一写入重复到达只生效一次。返回要推回客户端的服务器子键变化。</summary>
        SubkeyChanges ClientWrote(long gameSaveKey, long subkey, long[] values);

        /// <summary>客户端点“开始”（插件拦下 FindGameWithHero 时调用）。没有进行中的跑团就先按选择开跑（OpenHS StartRun）。
        /// 返回这一关的开局参数和要先推给客户端的子键变化；数据不全开不了局时返回 null 并写日志。</summary>
        MatchStart PrepareMatch(long adventureDataKey, int scenarioId);

        /// <summary>赛后结算。matchId 由插件生成，同一个 matchId 只结算一次。</summary>
        SubkeyChanges Settle(long adventureDataKey, string matchId, MatchResult result);
    }

    /// <summary>持久化由插件提供（按档案存文件），服务只读写一段字符串。</summary>
    public interface IRunStore { string Load(); void Save(string state); }

    /// <summary>插件实现：运行时从客户端读的只读数据（不落盘、不提交）。服务用它把客户端给的编号翻成卡牌。
    /// 例：验证时初始卡组 237=1966 就是插件从 GameDbf.DeckCard 现读的 10 张卡。</summary>
    public interface IAdventureClientData
    {
        /// <summary>客户端卡组表里某个卡组号的卡（dbf id，按客户端顺序）；没有返回 null。</summary>
        IReadOnlyList<long> DeckCards(int deckId);
    }

    public sealed class MatchStart
    {
        public MatchSetup Setup;
        public SubkeyChanges Changes;                  // 开跑时写下的子键，插件先推给客户端再开局
    }

    public sealed class SubkeyChanges
    {
        public long AdventureDataKey;
        public IReadOnlyDictionary<long, long[]> Changed;
        public IReadOnlyList<long> Removed;
    }

    public enum MatchOutcomeKind { Won, Lost, Tied }

    /// <summary>What a game changes about the run. The first four are the Dalaran Heist's; the rest came with Tombs of Terror:
    /// SetHeroPower (CardId: the run's Hero Power from now on), PlagueLordDamage (Amount: dealt to the chapter's Plague Lord when
    /// it is fought), NextBossBonus (CardId: a card whose bonus applies to the next boss fight only), EscapeToTavern (the fight was
    /// left for a tavern; Amount: the opponent's Health at that moment).</summary>
    public enum DeckEditKind { AddCard, RemoveCard, AddEnchantment, AddStartingHealth, SetHeroPower, PlagueLordDamage, NextBossBonus, EscapeToTavern }
    public sealed class DeckEdit { public DeckEditKind Kind; public int Slot; public string CardId; public int Amount; }

    /// <summary>What happened in a game that the run counts (Tombs of Terror: the Plague Lords' persistent Health and the unlock
    /// counters). AdventureScenario.CollectStats(game); null from a caller that does not collect them.</summary>
    public sealed class MatchStats
    {
        public int BossHealth;                         // the opponent hero's Health when the game ended (0 or less: dead)
        public int BossDamageTaken;                    // damage the opponent hero took during the game
        public IReadOnlyDictionary<int, int> Counters; // AdventureCounter -> amount, for the player's side
    }

    /// <summary>The things the unlock conditions of Tombs of Terror count, per game.</summary>
    public enum AdventureCounter
    {
        SpellsCast = 1, ArmorGained = 2, DamageToEnemyHero = 3, WeaponAttacks = 4, CombosActivated = 5, SpellDamageDealt = 6,
        OneHealthMinionsSummoned = 7, ManaCrystalsOverloaded = 8
    }

    public sealed class MatchResult
    {
        public MatchOutcomeKind Outcome;
        public IReadOnlyList<DeckEdit> DeckEdits;      // AdventureScenario.CollectDeckEdits(game) 的结果，插件原样转交
        public MatchStats Stats;                       // AdventureScenario.CollectStats(game) 的结果，插件原样转交；可为 null
    }

    public sealed class MatchSetup
    {
        public int ScenarioId;                         // 客户端 Scenario 表 id；插件传给 StartLocalMatch 并设成任务 id
        public bool IsTavern;                          // 鲍勃酒馆（解谜模式场景）
        public string PlayerHeroCardId;
        public string PlayerHeroPowerCardId;
        public int PlayerStartHealth;
        public IReadOnlyList<string> PlayerDeck;       // 卡牌 id；不含被动宝藏
        public int PlayerDeckSlotCount;                // 子键 14 的原始长度，含已移除的槽位和被动宝藏。
        public IReadOnlyList<int> PlayerDeckSlots;     // 与 PlayerDeck 同序，落到标签 1286
        public IReadOnlyList<(int Slot, string EnchantmentCardId)> DeckEnchantments;
        public IReadOnlyList<string> PlayerPassives;   // 带 DUNGEON_PASSIVE_BUFF(783) 的跑团卡：开局放在一旁，换牌结束后各打出一次复制，绝不进牌库
        public IReadOnlyList<int> PlayerPassiveSlots;  // 与 PlayerPassives 同序，原件保留存档槽位。
        public string BossHeroCardId;
        public string BossHeroPowerCardId;
        public int BossHealth;
        public int BossBonusMana;                      // 大劫案第 6/7/8 关为 1/2/3
        public IReadOnlyList<string> BossDeck;
        public string PlotTwistCardId;                 // 可为 null
        public string AnomalyCardId;                   // 可为 null
        public bool PlayerGoesFirst = true;            // 官方规则：冒险里玩家永远先手（插件据此设 GameConfig.StartPlayer）
        public bool BossGetsCoin = false;              // 官方规则：首领不拿幸运币（Apply 负责保证）
        public IReadOnlyDictionary<int, int> ExtraGameTags; // 场景自带的游戏标签（对应 OpenHS 的 ScenarioTags）
        // ---- Tombs of Terror (all optional; the Dalaran Heist leaves them at their defaults)
        public int Chapter;                            // 1-based chapter of the run (0: not told)
        public int BossesDefeated;                     // bosses beaten this run before this game (cards read it: Map of Uldum, the Plague of Murlocs)
        public bool TavernUpgraded;                    // VIP Membership: the tavern is the upgraded one
        public int PlayerBonusMana;                    // extra Mana Crystals for the player in this game only (Tea Time)
        public int PlayerExtraDraws;                   // extra cards the player draws after the mulligan in this game only (Tea Time)
        public IReadOnlyList<BossPhase> BossPhases;    // a Plague Lord's later phases, in order; null for an ordinary boss
        public IReadOnlyList<TombsFinaleExplorer> TombsFinaleParty { get; set; }
        public bool IsTombsFinale => TombsFinaleParty?.Count > 0;
        public bool CountStats;                        // put the unlock counters' watcher on the player (the explorers)
    }

    /// <summary>A later phase of a Plague Lord: once its Health is at or below <see cref="HealthAtOrBelow"/> the Hero Power becomes
    /// <see cref="HeroPowerCardId"/>, the deck is replaced by <see cref="Deck"/> and <see cref="ExtraCards"/> are drawn at once.</summary>
    public sealed class BossPhase
    {
        public int HealthAtOrBelow;
        public string HeroPowerCardId;
        public IReadOnlyList<string> Deck;
        public IReadOnlyList<string> ExtraCards;
    }

}
