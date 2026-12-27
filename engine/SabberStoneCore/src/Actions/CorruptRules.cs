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
                // Hand auras are detached and reapplied by ChangeEntityBlock.
                int attack = before?.AuraEffects?.HasSet(GameTag.ATK) == true ? 0 : (before?._modifiedATK ?? previous.ATK) - previous.ATK;
                int health = before?.AuraEffects?.HasSet(GameTag.HEALTH) == true ? 0 : (before?._modifiedHealth ?? previous.Health) - previous.Health;
                var result = Generic.ChangeEntityBlock(owner, held, next, false);
                if (before != null && result is Weapon weapon)
                {
                    // Felsteel changes CLR type. Keep its buffs on the replacement
                    // actor and carry the Health bonus over as Durability.
                    if (before.AppliedEnchantments != null)
                    {
                        weapon.AppliedEnchantments ??= new List<Enchantment>();
                        foreach (var actor in before.AppliedEnchantments)
                        {
                            actor.RebindCardStateTarget(weapon);
                            if (!weapon.AppliedEnchantments.Contains(actor)) weapon.AppliedEnchantments.Add(actor);
                        }
                    }
                    weapon.NativeTags.Remove(GameTag.HEALTH);
                    weapon.AttackDamage = attack + next.ATK;
                    weapon.Durability = health + next[GameTag.DURABILITY];
                }
                if (before != null && result is Minion after)
                {
                    // The repeating form keeps its printing and gains another +1/+1 each time.
                    bool repeat = previous == next;
                    after._modifiedATK = next.ATK + attack + (repeat ? 1 : 0);
                    after._modifiedHealth = next.Health + health + (repeat ? 1 : 0);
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
