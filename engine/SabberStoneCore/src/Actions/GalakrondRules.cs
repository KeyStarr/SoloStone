using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.Actions
{
    /// <summary>
    /// Shared Invoke &amp; Galakrond rules for Descent of Dragons (DRG_600/610/620/650/660 and Invoke cards).
    /// All per-match state lives in existing GameTags on Controller and Entity so SnapshotSchema stays unchanged.
    /// </summary>
    public static class GalakrondRules
    {
        internal sealed class GalakrondInfo
        {
            public readonly CardClass Class;
            public readonly string BaseId;
            public readonly string Tier2Id;
            public readonly string Tier3Id;
            public readonly string HeroPowerId;
            public readonly int HeroPowerDbfId;

            public GalakrondInfo(CardClass cardClass, string baseId, string tier2Id, string tier3Id,
                string heroPowerId, int heroPowerDbfId)
            {
                Class = cardClass;
                BaseId = baseId;
                Tier2Id = tier2Id;
                Tier3Id = tier3Id;
                HeroPowerId = heroPowerId;
                HeroPowerDbfId = heroPowerDbfId;
            }
        }

        private static readonly GalakrondInfo[] Infos =
        {
            new GalakrondInfo(CardClass.WARLOCK, "DRG_600", "DRG_600t2", "DRG_600t3", "DRG_238p3", 55807),
            new GalakrondInfo(CardClass.ROGUE,   "DRG_610", "DRG_610t2", "DRG_610t3", "DRG_238p2", 55806),
            new GalakrondInfo(CardClass.SHAMAN,  "DRG_620", "DRG_620t2", "DRG_620t3", "DRG_238p4", 55808),
            new GalakrondInfo(CardClass.WARRIOR, "DRG_650", "DRG_650t2", "DRG_650t3", "DRG_238p",  55805),
            new GalakrondInfo(CardClass.PRIEST,  "DRG_660", "DRG_660t2", "DRG_660t3", "DRG_238p5", 55810),
        };

        private static readonly Dictionary<string, GalakrondInfo> ByCardId = BuildByCardId();

        private static Dictionary<string, GalakrondInfo> BuildByCardId()
        {
            var map = new Dictionary<string, GalakrondInfo>(StringComparer.Ordinal);
            foreach (var info in Infos)
            {
                map[info.BaseId] = info;
                map[info.Tier2Id] = info;
                map[info.Tier3Id] = info;
            }
            return map;
        }

        public static bool IsGalakrondCard(Card card) =>
            card != null && (card[GameTag.GALAKROND_HERO_CARD] != 0 || ByCardId.ContainsKey(card.Id));

        public static bool IsGalakrondInPlay(Controller controller) =>
            controller != null && (controller[GameTag.GALAKROND_IN_PLAY] != 0 || IsGalakrondCard(controller.Hero?.Card));

        public static bool IsGalakrondInPlay(IPlayable source) =>
            source != null && IsGalakrondInPlay(source.Controller);

        public static bool HasInvokedTwice(Controller controller) =>
            controller != null && controller[GameTag.INVOKE_COUNTER] >= 2;

        public static bool HasInvokedTwice(IPlayable source) =>
            source != null && HasInvokedTwice(source.Controller);

        public static void PrepareDecks(Game game)
        {
            foreach (var owner in new[] { game.Player1, game.Player2 })
            {
                var galakronds = owner.DeckZone.Where(e => IsGalakrondCard(e.Card)).ToArray();
                if (galakronds.Length == 0) continue;
                var main = galakronds.FirstOrDefault(e => e.Card.Class == owner.HeroClass) ?? galakronds[0];
                owner[GameTag.MAIN_GALAKROND] = main.Id;
                foreach (var g in galakronds)
                {
                    if (g[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0)
                        g[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
                }
            }
        }

        public static void OnHeroInstalled(Controller controller, Hero hero)
        {
            if (controller == null || hero == null) return;
            bool isGala = IsGalakrondCard(hero.Card);
            controller[GameTag.GALAKROND_IN_PLAY] = isGala ? 1 : 0;
            if (isGala && controller[GameTag.MAIN_GALAKROND] == 0)
                controller[GameTag.MAIN_GALAKROND] = hero.Id;
        }

        internal static GalakrondInfo ResolveMainInfo(Controller controller)
        {
            if (controller == null) return null;
            int mainId = controller[GameTag.MAIN_GALAKROND];
            if (mainId > 0 && controller.Game.IdEntityDic.TryGetValue(mainId, out var existing)
                && ByCardId.TryGetValue(existing.Card.Id, out var existingInfo))
                return existingInfo;

            if (controller.Hero != null && ByCardId.TryGetValue(controller.Hero.Card.Id, out var heroInfo))
            {
                controller[GameTag.MAIN_GALAKROND] = controller.Hero.Id;
                return heroInfo;
            }

            foreach (var entity in controller.HandZone)
            {
                if (ByCardId.TryGetValue(entity.Card.Id, out var handInfo))
                {
                    controller[GameTag.MAIN_GALAKROND] = entity.Id;
                    return handInfo;
                }
            }

            foreach (var entity in controller.DeckZone)
            {
                if (ByCardId.TryGetValue(entity.Card.Id, out var deckInfo))
                {
                    controller[GameTag.MAIN_GALAKROND] = entity.Id;
                    return deckInfo;
                }
            }

            return null;
        }

        public static void Invoke(Game game, Controller controller, IEntity source, int times = 1)
        {
            if (game == null || controller == null || times <= 0) return;
            var mainInfo = ResolveMainInfo(controller);
            if (mainInfo == null) return;

            for (int i = 0; i < times && game.State == State.RUNNING; i++)
            {
                controller[GameTag.INVOKE_COUNTER] = controller[GameTag.INVOKE_COUNTER] + 1;
                UpgradeOwnedGalakronds(controller);
                ExecuteInvokeHeroPower(game, controller, source, mainInfo);
            }
        }

        private static void UpgradeOwnedGalakronds(Controller controller)
        {
            UpgradeZone(controller, controller.HandZone.ToArray());
            UpgradeZone(controller, controller.DeckZone.ToArray());
        }

        private static void UpgradeZone(Controller controller, IPlayable[] snapshot)
        {
            foreach (var entity in snapshot)
            {
                if (!ByCardId.TryGetValue(entity.Card.Id, out var info)) continue;
                string nextId = entity.Card.Id == info.BaseId ? info.Tier2Id
                    : entity.Card.Id == info.Tier2Id ? info.Tier3Id
                    : null;
                if (nextId == null) continue;

                int progress = entity[GameTag.TAG_SCRIPT_DATA_NUM_1] + 1;
                if (progress >= 2)
                {
                    var upgraded = Generic.ChangeEntityBlock(controller, entity, Cards.FromId(nextId), false);
                    if (upgraded != null)
                        upgraded[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
                }
                else
                {
                    entity[GameTag.TAG_SCRIPT_DATA_NUM_1] = progress;
                }
            }
        }

        internal static void ExecuteInvokeHeroPower(Game game, Controller controller, IEntity source, GalakrondInfo info)
        {
            switch (info.Class)
            {
                case CardClass.WARLOCK:
                    SummonToken(game, controller, source, "DRG_238t12t2", 2);
                    break;
                case CardClass.ROGUE:
                    new AddLackeyTask(1).Process(game, controller, source, null);
                    break;
                case CardClass.SHAMAN:
                    SummonToken(game, controller, source, "DRG_238t14t3", 1);
                    break;
                case CardClass.WARRIOR:
                    Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_238t10e"), source as IPlayable ?? controller.Hero, controller.Hero);
                    break;
                case CardClass.PRIEST:
                    AddRandomPriestMinion(game, controller, source);
                    break;
            }
        }

        internal static void SummonToken(Game game, Controller controller, IEntity source, string cardId, int count)
        {
            var tokenCard = Cards.FromId(cardId);
            for (int i = 0; i < count && !controller.BoardZone.IsFull; i++)
            {
                var minion = (Minion)Entity.FromCard(controller, tokenCard);
                Generic.SummonBlock(game, minion, -1, source);
            }
        }

        internal static void AddRandomPriestMinion(Game game, Controller controller, IEntity source)
        {
            if (controller.HandZone.IsFull) return;
            var pool = Cards.RandomPool(game, PoolDestination.Hand, source, controller)
                .ClassOnly(CardClass.PRIEST)
                .Where(c => c.Type == CardType.MINION)
                .ToArray();
            if (pool.Length == 0) return;
            var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
            if (pool.Length > 1) game.OnRandomHappened(true);
            var created = Entity.FromCard(controller, pick, new EntityData {
                [GameTag.ZONE] = (int)Zone.HAND,
                [GameTag.DISPLAYED_CREATOR] = source?.Id ?? controller.Hero.Id
            });
            Generic.AddHandPhase(controller, created);
        }
    }
}
