using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using EngineCard = SabberStoneCore.Model.Card;
using EngineGame = SabberStoneCore.Model.Game;

// Rule numbers of cards that the engine scripts explicitly read through Card.EffectValue or that can be
// discovered from their declared task objects. The curated entries below carry the ambiguous cases; other Standard
// and Wild cards are discovered automatically from DamageTask, ArmorTask, DrawTask, AddCardTo, HealTask and fixed stat
// enchantments. A discovered slot is offered only when every occurrence of its shipped number in the English card text
// is accounted for, so the description update cannot silently pick an unrelated digit.
// A slot key identifies one script parameter and the shipped number the script passes (the lookup key): the damage
// amount 3 of a script is "damage:3", the armor amount 5 is "armor:5". A card script can expose several slots.
//
// The shared engine tasks (DamageTask, ArmorTask, DrawTask, AddCardTo, HealTask) read these slots when they run.
// Only numbers a script can actually use are listed; the description is generated from them, never edited.
internal static class CardEffectCatalog
{
    internal sealed class Slot
    {
        internal readonly string Key, LabelKey, EnglishLabel;
        internal readonly int Shipped, Min, Max;
        // Which occurrence, among description numbers equal to Shipped, this slot's text number is (0 = first).
        internal readonly int TextRank;
        // True when every equal-valued number in the description belongs to this one slot (e.g. two separate damage clauses).
        internal readonly bool AllTextMatches;
        // For a slot whose value is read by another card (e.g. JAIL_386t's Armor), where the engine script reads it.
        internal readonly string TargetCardId, EngineKey;
        // True when some locales write the shipped number as a word (JAIL_386's "five" / "五"), not as digits.
        internal readonly bool SpelledText;
        internal Slot(string key, string labelKey, string englishLabel, int shipped, int textRank = 0,
            bool allTextMatches = false, int min = 0, int max = 99, string targetCardId = null, string engineKey = null,
            bool spelledText = false)
        {
            Key = key; LabelKey = labelKey; EnglishLabel = englishLabel; Shipped = shipped;
            TextRank = textRank; AllTextMatches = allTextMatches; Min = min; Max = max;
            TargetCardId = targetCardId; EngineKey = engineKey; SpelledText = spelledText;
        }
    }

    private const string Damage = "cardEditor.effect.damage";
    private const string Armor = "cardEditor.effect.armor";
    private const string Draw = "cardEditor.effect.draw";
    private const string GearArmor = "cardEditor.effect.gearArmor";
    private const string GearCount = "cardEditor.effect.gearCount";
    private const string CardsAdded = "cardEditor.effect.cardsAdded";
    private const string CardsShuffled = "cardEditor.effect.cardsShuffled";
    private const string Heal = "cardEditor.effect.heal";
    private const string BuffAttack = "cardEditor.effect.buffAttack";
    private const string BuffHealth = "cardEditor.effect.buffHealth";
    private const string LegendaryAttack = "cardEditor.effect.legendaryAttack";
    private const string LegendaryHealth = "cardEditor.effect.legendaryHealth";
    private const string CostReduction = "cardEditor.effect.costReduction";
    private const string CostIncrease = "cardEditor.effect.costIncrease";
    private const string CostPerMinion = "cardEditor.effect.costReductionPerMinion";
    private const string DeckThreshold = "cardEditor.effect.deckThreshold";
    private const string HeldMinionCost = "cardEditor.effect.heldMinionCost";
    private static readonly Slot[] None = Array.Empty<Slot>();

    private static readonly Dictionary<string, Slot[]> ByCard = new Dictionary<string, Slot[]>(StringComparer.Ordinal) {
        ["FIR_939"] = new[] { new Slot("damage:2", Damage, "Damage", 2) },
        ["JAIL_386"] = new[] {
            new Slot("armor:2", Armor, "Armor", 2),
            new Slot("add:JAIL_386t:5", GearCount, "Gear cards shuffled", 5, spelledText: true),
            new Slot("gear.armor:2", GearArmor, "Gear Armor", 2, textRank: 1,
                targetCardId: "JAIL_386t", engineKey: "armor:2")
        },
        ["CAP_102"] = new[] { new Slot("draw:2", Draw, "Cards drawn", 2) },
        ["TIME_715"] = new[] {
            new Slot("draw:2", Draw, "Cards drawn", 2),
            new Slot("costper:1", CostPerMinion, "Cost reduction per enemy minion", 1)
        },
        ["TIME_716"] = new[] {
            new Slot("cost:1", CostIncrease, "Cost increase", 1, targetCardId: "TIME_716e3",
                engineKey: "enchant:0:COST:1")
        },
        ["CATA_591"] = new[] {
            new Slot("cost:3", CostReduction, "Cost reduction", 3, targetCardId: "CATA_591e2",
                engineKey: "enchant:0:COST:3")
        },
        ["JAIL_311"] = new[] {
            new Slot("deck:25", DeckThreshold, "Deck-size threshold", 25),
            new Slot("buff:5", BuffAttack, "Attack buff", 5)
        },
        ["TLC_606"] = new[] { new Slot("damage:2", Damage, "Damage", 2), new Slot("armor:5", Armor, "Armor", 5) },
        ["CORE_AT_064"] = new[] {
            new Slot("damage:3", Damage, "Damage", 3),
            new Slot("armor:3", Armor, "Armor", 3, textRank: 1)
        },
        ["CORE_EX1_606"] = new[] { new Slot("armor:5", Armor, "Armor", 5) },
        ["CORE_EX1_391"] = new[] { new Slot("damage:2", Damage, "Damage", 2) },
        ["CORE_OG_149"] = new[] { new Slot("damage:1", Damage, "Damage", 1) },
        ["CORE_REV_990"] = new[] {
            new Slot("damage:1", Damage, "Damage", 1),
            new Slot("buff:REV_990e:ATK:2", BuffAttack, "Attack buff", 2,
                targetCardId: "REV_990e", engineKey: "enchant:0:ATK:2")
        },
        ["CORE_NX2_028"] = new[] { new Slot("armor:4", Armor, "Armor", 4) },
        ["EDR_531"] = new[] { new Slot("armor:8", Armor, "Armor", 8) },
        ["TLC_620"] = new[] { new Slot("armor:3", Armor, "Armor", 3) },
        ["TLC_478"] = new[] { new Slot("damage:1", Damage, "Damage", 1) },
        ["TIME_750"] = new[] {
            new Slot("damage:3", Damage, "Damage", 3),
            new Slot("minioncost:5", HeldMinionCost, "Held minion Cost threshold", 5)
        },
        ["TIME_873"] = new[] { new Slot("armor:10", Armor, "Armor", 10) },
        ["CATA_582"] = new[] {
            new Slot("damage:1", Damage, "Damage", 1),
            new Slot("buff:CATA_582e:ATK:3", BuffAttack, "Attack buff", 3,
                targetCardId: "CATA_582e", engineKey: "enchant:0:ATK:3")
        },
        ["EDR_459"] = new[] { new Slot("damage:3", Damage, "Damage", 3, allTextMatches: true) },
        ["EDR_468"] = new[] {
            new Slot("damage:1", Damage, "Damage", 1),
            new Slot("buff:EDR_468e1:ATK:4", BuffAttack, "Attack buff", 4,
                targetCardId: "EDR_468e1", engineKey: "enchant:0:ATK:4")
        },
        ["CATA_586"] = new[] { new Slot("damage:2", Damage, "Damage", 2) },
        ["JAIL_307"] = new[] {
            new Slot("damage:2", Damage, "Damage", 2),
            new Slot("deck:25", DeckThreshold, "Deck-size threshold", 25),
            new Slot("cost:2", CostReduction, "Cost reduction", 2, textRank: 1)
        },
        ["TLC_600"] = new[] {
            new Slot("damage:5", Damage, "Damage", 5),
            new Slot("armor:5", Armor, "Armor", 5, textRank: 1),
            new Slot("cost:2", CostReduction, "Cost reduction", 2)
        },
        ["EDR_471"] = new[] { new Slot("armor:1", Armor, "Armor", 1) },
        ["CORE_WON_337"] = new[] { new Slot("armor:4", Armor, "Armor", 4) },
        ["FIR_956"] = new[] { new Slot("armor:6", Armor, "Armor", 6) },
        ["TLC_601"] = new[] { new Slot("damage:1", Damage, "Damage", 1) },
        ["END_021"] = new[] {
            new Slot("buff:END_021e:ATK:2", BuffAttack, "Attack buff", 2,
                targetCardId: "END_021e", engineKey: "enchant:0:ATK:2")
        },
        ["CORE_WON_350"] = new[] {
            new Slot("buff:CFM_940e:ATK:1", BuffAttack, "Attack buff", 1,
                targetCardId: "CFM_940e", engineKey: "enchant:0:ATK:1"),
            new Slot("buff:CFM_940e:HEALTH:2", BuffHealth, "Health buff", 2,
                targetCardId: "CFM_940e", engineKey: "enchant:1:HEALTH:2")
        },
        ["EDR_570"] = new[] {
            new Slot("buff:EDR_570e:ATK:2", BuffAttack, "Attack buff", 2,
                targetCardId: "EDR_570e", engineKey: "enchant:0:ATK:2"),
            new Slot("buff:EDR_570e:HEALTH:2", BuffHealth, "Health buff", 2, textRank: 1,
                targetCardId: "EDR_570e", engineKey: "enchant:1:HEALTH:2")
        },
        ["JAIL_376"] = new[] {
            new Slot("buff:JAIL_376e:ATK:1", BuffAttack, "Attack buff", 1,
                targetCardId: "JAIL_376e", engineKey: "enchant:0:ATK:1"),
            new Slot("buff:JAIL_376e:HEALTH:2", BuffHealth, "Health buff", 2,
                targetCardId: "JAIL_376e", engineKey: "enchant:1:HEALTH:2")
        },
        ["JAIL_387"] = new[] {
            new Slot("buff:JAIL_387e:ATK:1", BuffAttack, "Attack buff", 1,
                targetCardId: "JAIL_387e", engineKey: "enchant:0:ATK:1"),
            new Slot("buff:JAIL_387e:HEALTH:1", BuffHealth, "Health buff", 1, textRank: 1,
                targetCardId: "JAIL_387e", engineKey: "enchant:1:HEALTH:1"),
            new Slot("buff:JAIL_387e2:ATK:2", LegendaryAttack, "Legendary extra Attack", 2,
                targetCardId: "JAIL_387e2", engineKey: "enchant:0:ATK:2"),
            new Slot("buff:JAIL_387e2:HEALTH:1", LegendaryHealth, "Legendary extra Health", 1, textRank: 2,
                targetCardId: "JAIL_387e2", engineKey: "enchant:1:HEALTH:1")
        },
        ["FIR_928"] = new[] {
            new Slot("buff:FIR_928e:ATK:3", BuffAttack, "Attack buff", 3,
                targetCardId: "FIR_928e", engineKey: "enchant:0:ATK:3"),
            new Slot("buff:FIR_928e:HEALTH:3", BuffHealth, "Health buff", 3, textRank: 1,
                targetCardId: "FIR_928e", engineKey: "enchant:1:HEALTH:3")
        },
        ["CORE_WW_329"] = new[] {
            new Slot("buff:WW_329e:ATK:2", BuffAttack, "Attack buff", 2,
                targetCardId: "WW_329e", engineKey: "enchant:0:ATK:2"),
            new Slot("buff:WW_329e:HEALTH:2", BuffHealth, "Health buff", 2, textRank: 1,
                targetCardId: "WW_329e", engineKey: "enchant:1:HEALTH:2")
        },
        ["TLC_623"] = new[] {
            new Slot("buff:TLC_623e:ATK:2", BuffAttack, "Attack buff", 2,
                targetCardId: "TLC_623e", engineKey: "enchant:0:ATK:2"),
            new Slot("buff:TLC_623e:HEALTH:2", BuffHealth, "Health buff", 2, textRank: 1,
                targetCardId: "TLC_623e", engineKey: "enchant:1:HEALTH:2")
        },
        ["JAIL_029"] = new[] {
            new Slot("buff:JAIL_029e:ATK:1", BuffAttack, "Attack buff", 1,
                targetCardId: "JAIL_029e", engineKey: "enchant:0:ATK:1")
        }
    };

    private static readonly Regex Digits = new Regex("[0-9]+", RegexOptions.CultureInvariant);
    private static readonly BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly Lazy<Dictionary<string, Slot[]>> Discovered =
        new Lazy<Dictionary<string, Slot[]>>(Discover);

    private static readonly Lazy<IReadOnlyDictionary<string, Slot[]>> EveryCard =
        new Lazy<IReadOnlyDictionary<string, Slot[]>>(() => {
            var all = new Dictionary<string, Slot[]>(ByCard, StringComparer.Ordinal);
            foreach (var pair in Discovered.Value) all[pair.Key] = pair.Value;
            return all;
        });

    internal static Slot[] For(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return None;
        if (ByCard.TryGetValue(cardId, out var curated)) return curated;
        return Discovered.Value.TryGetValue(cardId, out var discovered) ? discovered : None;
    }

    internal static Slot SlotFor(string cardId, string key)
    {
        var slots = For(cardId);
        for (int i = 0; i < slots.Length; i++)
            if (slots[i].Key == key) return slots[i];
        return null;
    }

    internal static IReadOnlyDictionary<string, Slot[]> All => EveryCard.Value;

    // The curated entries above are the reviewed, ambiguous cases. Every other implemented collectible card gets the slots that its
    // declared task graph can actually read. Tasks created lazily inside a lambda (most modern cards) cannot be found
    // here and still need an explicit script slot.
    private static Dictionary<string, Slot[]> Discover()
    {
        var result = new Dictionary<string, Slot[]>(StringComparer.Ordinal);
        foreach (var card in Cards.All)
        {
            if (card == null || !card.Collectible || !card.Implemented || ByCard.ContainsKey(card.Id)) continue;
            var tasks = new List<ISimpleTask>();
            CollectTasks(card, tasks);
            var candidates = new List<Slot>();
            var enchantTargets = new HashSet<string>(StringComparer.Ordinal);
            foreach (var task in tasks)
            {
                if (task is DamageTask damage)
                {
                    if (damage.Amount > 0) candidates.Add(new Slot("damage:" + damage.Amount, Damage, "Damage", damage.Amount));
                }
                else if (task is ArmorTask armor)
                {
                    if (!armor.ReadsStack && armor.Amount > 0)
                        candidates.Add(new Slot("armor:" + armor.Amount, Armor, "Armor", armor.Amount));
                }
                else if (task is DrawTask draw)
                {
                    if (draw.Count > 1) candidates.Add(new Slot("draw:" + draw.Count, Draw, "Cards drawn", draw.Count));
                }
                else if (task is AddCardTo add)
                {
                    if (add.Amount > 1 && add.AddedCard != null)
                        candidates.Add(new Slot("add:" + add.AddedCard.Id + ":" + add.Amount, CardsAdded, "Cards added",
                            add.Amount));
                }
                else if (task is AddGeneratedToDeckTask generated)
                {
                    if (generated.Amount > 1 && generated.AddedCard != null)
                        candidates.Add(new Slot("add:" + generated.AddedCard.Id + ":" + generated.Amount,
                            CardsShuffled, "Cards shuffled into deck", generated.Amount));
                }
                else if (task is HealTask heal)
                {
                    if (heal.Amount > 0) candidates.Add(new Slot("heal:" + heal.Amount, Heal, "Healing", heal.Amount));
                }
                else if (task is AddEnchantmentTask addEnchantment)
                {
                    var enchantmentCard = addEnchantment.EnchantmentCard;
                    var enchant = enchantmentCard?.Power?.Enchant;
                    if (addEnchantment.UsesScriptTag || enchant == null || enchant.UseScriptTag) continue;
                    var effects = enchantmentCard.ShippedEnchantmentEffects;
                    var tags = new HashSet<GameTag>();
                    bool valid = true;
                    foreach (var effect in effects)
                    {
                        if (effect.Tag != GameTag.ATK && effect.Tag != GameTag.HEALTH) continue;
                        if (effect.Operator != EffectOperator.ADD || !tags.Add(effect.Tag)) { valid = false; break; }
                    }
                    if (!valid || tags.Count == 0) continue;
                    enchantTargets.Add(enchantmentCard.Id);
                    for (int i = 0; i < effects.Length; i++)
                    {
                        var effect = effects[i];
                        if (effect.Tag != GameTag.ATK && effect.Tag != GameTag.HEALTH) continue;
                        string tag = effect.Tag == GameTag.ATK ? "ATK" : "HEALTH";
                        candidates.Add(new Slot("buff:" + enchantmentCard.Id + ":" + tag + ":" + effect.Value,
                            effect.Tag == GameTag.ATK ? BuffAttack : BuffHealth,
                            effect.Tag == GameTag.ATK ? "Attack buff" : "Health buff", effect.Value,
                            targetCardId: enchantmentCard.Id,
                            engineKey: "enchant:" + i + ":" + tag + ":" + effect.Value));
                    }
                }
            }
            // Two different enchantments on one card would show indistinguishable "Attack buff" rows. Leave those
            // cards to the curated catalog until the slot carries a better label.
            if (enchantTargets.Count > 1) candidates.RemoveAll(slot => slot.Key.StartsWith("buff:", StringComparison.Ordinal));

            var unique = new List<Slot>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var candidate in candidates)
            {
                if (candidate.Shipped < 1 || candidate.Shipped > 99 || !keys.Add(candidate.Key)) continue;
                unique.Add(candidate);
            }
            if (unique.Count == 0) continue;

            var text = card.Text ?? "";
            var digits = new List<int>();
            foreach (Match match in Digits.Matches(text))
                if (int.TryParse(match.Value, out int value)) digits.Add(value);

            // Map one slot to each text occurrence of its shipped number, in task order, only when the counts agree.
            // This leaves a number alone when the script also uses it for something we did not discover.
            var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var group in unique.GroupBy(slot => slot.Shipped))
            {
                if (digits.Count(value => value == group.Key) != group.Count()) continue;
                int rank = 0;
                foreach (var slot in group) ranks[slot.Key] = rank++;
            }
            if (ranks.Count == 0) continue;

            var slots = new List<Slot>();
            foreach (var slot in unique)
            {
                if (!ranks.TryGetValue(slot.Key, out int rank)) continue;
                slots.Add(new Slot(slot.Key, slot.LabelKey, slot.EnglishLabel, slot.Shipped, rank,
                    slot.AllTextMatches, slot.Min, slot.Max, slot.TargetCardId, slot.EngineKey, slot.SpelledText));
            }
            if (slots.Count != 0) result[card.Id] = slots.ToArray();
        }
        return result;
    }

    private static void CollectTasks(EngineCard card, List<ISimpleTask> tasks)
    {
        var power = card.Power;
        if (power == null) return;
        var seen = new HashSet<object>(ReferenceComparer.Instance);
        CollectTask(power.PowerTask, tasks, seen);
        CollectTask(power.DeathrattleTask, tasks, seen);
        CollectTask(power.ComboTask, tasks, seen);
        CollectTask(power.TopdeckTask, tasks, seen);
        CollectTask(power.HandEntryTask, tasks, seen);
        CollectTask(power.OverkillTask, tasks, seen);
        if (power.Trigger != null) CollectTask(power.Trigger.SingleTask, tasks, seen);
        if (power.LocationActivation != null) CollectTask(power.LocationActivation.Task, tasks, seen);
    }

    private static void CollectTask(ISimpleTask task, List<ISimpleTask> tasks, HashSet<object> seen)
    {
        if (task == null || !seen.Add(task)) return;
        tasks.Add(task);
        foreach (var field in task.GetType().GetFields(InstanceFields))
        {
            object value;
            try { value = field.GetValue(task); }
            catch { continue; }
            CollectTaskValue(value, tasks, seen);
        }
    }

    private static void CollectTaskValue(object value, List<ISimpleTask> tasks, HashSet<object> seen)
    {
        if (value == null) return;
        var type = value.GetType();
        if (value is string || type.IsPrimitive || type.IsEnum) return;
        if (value is ISimpleTask task) { CollectTask(task, tasks, seen); return; }
        if (value is IEnumerable items)
        {
            foreach (object item in items)
                if (item is ISimpleTask nested) CollectTask(nested, tasks, seen);
            return;
        }
        if (value is Delegate || value is EngineCard || value is EngineGame) return;
        string ns = type.Namespace;
        if (ns != "SabberStoneCore.Tasks"
            && (ns == null || !ns.StartsWith("SabberStoneCore.Tasks.", StringComparison.Ordinal))) return;
        if (!seen.Add(value)) return;
        foreach (var field in type.GetFields(InstanceFields))
        {
            object inner;
            try { inner = field.GetValue(value); }
            catch { continue; }
            CollectTaskValue(inner, tasks, seen);
        }
    }

    private sealed class ReferenceComparer : IEqualityComparer<object>
    {
        internal static readonly ReferenceComparer Instance = new ReferenceComparer();
        bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);
        int IEqualityComparer<object>.GetHashCode(object obj) =>
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }
}
