using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    internal static class CorruptRules
    {
        private static readonly Dictionary<int, string> Upgrades = new Dictionary<int, string>();

        internal static void Declare(Card card, string next) => Upgrades.Add(card.AssetId, next);

        internal static bool TryCorruptId(int assetId, out string nextId) => Upgrades.TryGetValue(assetId, out nextId);

        internal static IEnumerable<int> CorruptibleAssetIds => Upgrades.Keys;

        internal static void PlayCommitted(Controller owner, int cost)
        {
            if (cost <= 0) return;
            // Freeze eligibility before any replacement changes the price of another card.
            if (!owner.HandZone.Any(p => Upgrades.ContainsKey(p.Card.AssetId))) return;
            var ready = owner.HandZone.Where(p => Upgrades.ContainsKey(p.Card.AssetId) && p.Cost < cost).ToArray();
            var game = owner.Game;
            foreach (var held in ready)
            {
                if (held.Zone != owner.HandZone) continue;
                var next = Cards.FromId(Upgrades[held.Card.AssetId]);
                if (game.History)
                    game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, held.Id, "", -1, 0,
                        effectIndex: 0, triggerKeyword: 1524));
                var previous = held.Card;
                var before = held as Minion;
                int attack = before?.AttackDamage ?? 0;
                int health = before?.BaseHealth ?? 0;
                var retained = next.Type == CardType.WEAPON ? held.AppliedEnchantments?.ToList() : null;
                var result = Generic.ChangeEntityBlock(owner, held, next, false);
                if (before != null && result is Weapon weapon)
                {
                    // Felsteel changes CLR type. Keep its buffs on the replacement
                    // actor and carry the Health bonus over as Durability.
                    if (retained != null)
                    {
                        weapon.AppliedEnchantments = retained;
                        foreach (var actor in retained) actor.RebindCardStateTarget(weapon);
                    }
                    weapon.NativeTags.Remove(GameTag.HEALTH);
                    weapon.AttackDamage = attack + next.ATK - previous.ATK;
                    weapon.Durability = health + next[GameTag.DURABILITY] - previous.Health;
                }
                if (before != null && result is Minion after)
                {
                    // The repeating form keeps its printing and gains another +1/+1 each time.
                    bool repeat = previous == next;
                    after.AttackDamage = attack + (repeat ? 1 : next.ATK - previous.ATK);
                    after.BaseHealth = health + (repeat ? 1 : next.Health - previous.Health);
                }
                if (game.History)
                {
                    var change = game.PowerHistory.Last.OfType<PowerHistoryChangeEntity>().Last(e => e.Entity.Id == held.Id);
                    change.Entity.Tags[GameTag.COST] = result.Cost;
                    if (result is Weapon equipped)
                    {
                        change.Entity.Tags[GameTag.ATK] = equipped.AttackDamage;
                        change.Entity.Tags[GameTag.DURABILITY] = equipped.Durability;
                    }
                    if (result is Minion body)
                    {
                        change.Entity.Tags[GameTag.ATK] = body.AttackDamage;
                        change.Entity.Tags[GameTag.HEALTH] = body.BaseHealth;
                    }
                }
                if (game.History) game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            }
        }
    }
}
