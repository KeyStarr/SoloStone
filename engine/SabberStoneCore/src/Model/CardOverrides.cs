using System;
using System.Collections.Generic;
using System.Globalization;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;

namespace SabberStoneCore.Model
{
	/// <summary>
	/// A player's own edit of a printed card value: the card editor's row.
	/// <para>
	/// The engine decides everything it plays from a card definition, and a game copies those printed values into its
	/// entities when it starts, so editing the definition here reaches every later match and both seats: the player's
	/// decks, the NPC's decks, the Arena pools and the shop recipes all read the same <see cref="Card"/>. A null member
	/// keeps the shipped value; this is not a rules change, the card's script is untouched.
	/// </para>
	/// </summary>
	public sealed class CardStatOverride
	{
		public int? Cost;
		public int? Attack;
		/// <summary>Health for a minion or a location, durability for a weapon.</summary>
		public int? Health;
	}

	// The player's own edits on the shared definition. Applied once, before a match is built, and cleared on request:
	// every entity made from this definition afterwards carries the edited numbers. Card is sealed and not partial
	// elsewhere, so the members live here and Card.cs declares the class partial.
	public sealed partial class Card
	{
		public const int MinCost = 0, MaxCost = 99;
		public const int MinAttack = 0, MaxAttack = 999;
		public const int MinHealth = 1, MaxHealth = 999;

		private CardStatOverride userOverride;
		private int printedCost, printedAttack, printedHealth, printedDurability;
		private bool printedHealthPresent, printedDurabilityPresent;
		// Rule numbers a card script offers for editing, keyed by the script's semantic slot (for example "damage:2").
		private Dictionary<string, int> effectValues;
		// The shipped stat effects of an enchantment definition, before any "enchant:<index>:..." edit changes them in place.
		private IEffect[] printedEnchantmentEffects;
		// An aura definition (for example TIME_716's opponent-cost tax) keeps its own effect array.
		private IEffect[] printedAuraEffects;

		/// <summary>True while the player's edit is applied to this definition.</summary>
		public bool HasUserOverride => userOverride != null;

		/// <summary>The applied edit, or null. Never mutate it: pass values to <see cref="ApplyUserOverride"/>.</summary>
		public CardStatOverride UserOverride => userOverride;

		/// <summary>True while a rule number of this definition is overridden by the player.</summary>
		public bool HasEffectOverride => effectValues != null && effectValues.Count != 0;

		/// <summary>The edited rule number for a script slot, or the shipped value the script passed.</summary>
		public int EffectValue(string key, int shipped) =>
			effectValues != null && !string.IsNullOrEmpty(key) && effectValues.TryGetValue(key, out int value) ? value : shipped;

		/// <summary>The enchantment definition's shipped effects, even while a player edit is applied to the live array.</summary>
		public IEffect[] ShippedEnchantmentEffects
		{
			get
			{
				IEffect[] effects = printedEnchantmentEffects ?? Power?.Enchant?.Effects;
				return effects == null ? Array.Empty<IEffect>() : (IEffect[])effects.Clone();
			}
		}

		/// <summary>Stores one rule number the script explicitly reads through <see cref="EffectValue"/>.</summary>
		public void ApplyEffectOverride(string key, int value)
		{
			if (string.IsNullOrEmpty(key)) return;
			if (effectValues == null) effectValues = new Dictionary<string, int>(StringComparer.Ordinal);
			effectValues[key] = value;
			if (key.StartsWith("enchant:", StringComparison.Ordinal)) RefreshEnchantmentEffects();
		}

		/// <summary>Forgets one edited rule number.</summary>
		public void ClearEffectOverride(string key)
		{
			if (effectValues != null && !string.IsNullOrEmpty(key)) effectValues.Remove(key);
			if (!string.IsNullOrEmpty(key) && key.StartsWith("enchant:", StringComparison.Ordinal)) RefreshEnchantmentEffects();
		}

		/// <summary>Forgets every edited rule number and lets every script use its shipped values again.</summary>
		public void ClearEffectOverrides()
		{
			effectValues?.Clear();
			RefreshEnchantmentEffects();
		}

		// Enchantments carry their stat values on the enchantment card itself. Editing that definition (the "enchant:"
		// keys) changes what every application and removal does, so a +2/+2 buff can become +4/+3 without leaving a
		// stranded half of the old buff behind when it is silenced or expires. The original array is kept here because
		// the definition is shared; clearing the overrides restores those shipped effects exactly.
		private void RefreshEnchantmentEffects()
		{
			RefreshEffectValues(Power?.Enchant?.Effects, ref printedEnchantmentEffects);
			if (Power?.Aura is Aura aura) RefreshEffectValues(aura.EditableEffects, ref printedAuraEffects);
		}

		private void RefreshEffectValues(IEffect[] effects, ref IEffect[] printed)
		{
			if (effects == null) return;
			if (printed == null) printed = (IEffect[])effects.Clone();
			for (int i = 0; i < printed.Length && i < effects.Length; i++)
			{
				IEffect shipped = printed[i];
				int value = shipped.Value;
				string key = "enchant:" + i.ToString(CultureInfo.InvariantCulture) + ":" + shipped.Tag + ":"
					+ shipped.Value.ToString(CultureInfo.InvariantCulture);
				if (effectValues != null && effectValues.TryGetValue(key, out int edited)) value = edited;
				if (effects[i].Value != value) effects[i] = shipped.ChangeValue(value);
			}
		}

		/// <summary>The shipped cost, whether or not an edit is applied.</summary>
		public int PrintedCost => userOverride == null ? Cost : printedCost;

		/// <summary>The shipped attack, whether or not an edit is applied.</summary>
		public int PrintedAttack => userOverride == null ? ATK : printedAttack;

		/// <summary>The shipped health (durability for a weapon), edited or not.</summary>
		public int PrintedHealth => userOverride == null
			? (Type == CardType.WEAPON ? (Tags.TryGetValue(GameTag.DURABILITY, out int d) ? d : 0) : Health)
			: (Type == CardType.WEAPON ? printedDurability : printedHealth);

		/// <summary>
		/// Applies the player's edit. Idempotent: the members passed are the new absolute values, and a null member keeps
		/// whatever the definition already shows. Values are clamped to the editor's range: a save is local data, so an
		/// impossible number can never reach a match. Attack and health apply to minions, weapons and locations only
		/// (a hero's health is the game's, not a printed stat); the cost applies to every type.
		/// </summary>
		public void ApplyUserOverride(int? cost, int? attack, int? health)
		{
			if (cost == null && attack == null && health == null) return;
			if (userOverride == null) CapturePrinted();
			bool stats = Type == CardType.MINION || Type == CardType.WEAPON || Type == CardType.LOCATION;
			if (cost.HasValue)
			{
				userOverride.Cost = Clamp(cost.Value, MinCost, MaxCost);
				SetPrintedCost(userOverride.Cost.Value);
			}
			if (stats && attack.HasValue)
			{
				userOverride.Attack = Clamp(attack.Value, MinAttack, MaxAttack);
				ATK = userOverride.Attack.Value;
				Tags[GameTag.ATK] = userOverride.Attack.Value;
			}
			if (stats && health.HasValue)
			{
				userOverride.Health = Clamp(health.Value, MinHealth, MaxHealth);
				if (Type == CardType.WEAPON) Tags[GameTag.DURABILITY] = userOverride.Health.Value;
				else
				{
					Health = userOverride.Health.Value;
					Tags[GameTag.HEALTH] = userOverride.Health.Value;
				}
			}
		}

		/// <summary>Restores the shipped printed values exactly, tags included.</summary>
		public void ClearUserOverride()
		{
			if (userOverride == null) return;
			SetPrintedCost(printedCost);
			ATK = printedAttack;
			Tags[GameTag.ATK] = printedAttack;
			if (printedHealthPresent) { Health = printedHealth; Tags[GameTag.HEALTH] = printedHealth; }
			else Tags.Remove(GameTag.HEALTH);
			if (printedDurabilityPresent) Tags[GameTag.DURABILITY] = printedDurability;
			else Tags.Remove(GameTag.DURABILITY);
			userOverride = null;
		}

		private void CapturePrinted()
		{
			userOverride = new CardStatOverride();
			printedCost = Cost;
			printedAttack = ATK;
			printedHealth = Health;
			printedHealthPresent = Tags.ContainsKey(GameTag.HEALTH);
			printedDurabilityPresent = Tags.TryGetValue(GameTag.DURABILITY, out printedDurability);
		}

		private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
	}
}
