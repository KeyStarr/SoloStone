using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Engine
{
    using Card = SabberStoneCore.Model.Card;
    using Zone = SabberStoneCore.Enums.Zone;
    using Game = SabberStoneCore.Model.Game;

    /// <summary>
    /// Adds Duels-exclusive cards to the running SabberStone card database with their ORIGINAL ids, database ids and
    /// tags (from the client DBF via the catalog), so the client renders them with its own CardDefs. They are added as
    /// non-collectible and excluded from legacy random pools so they never leak into normal SoloStone games or discovers.
    /// Only cards the content registry scripts (plus their enchantments/tokens) are registered.
    /// </summary>
    public static class EngineCards
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private static ConstructorInfo cardCtor;
        private static MethodInfo setPlayRequirements;

        private static ConstructorInfo CardCtor
        {
            get
            {
                if (cardCtor == null)
                    cardCtor = typeof(Card).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null,
                        new[] { typeof(string), typeof(int), typeof(Tag[]), typeof(Dictionary<PlayReq, int>), typeof(string[]), typeof(Tag[]), typeof(bool) }, null);
                if (cardCtor == null) throw new MissingMethodException("SabberStoneCore.Model.Card", ".ctor(string,int,Tag[],...)");
                return cardCtor;
            }
        }

        /// <summary>The engine's id → Card dictionary (Cards.Data.Cards).</summary>
        public static IDictionary<string, Card> Database()
        {
            object data = null;
            var p = typeof(Cards).GetProperty("Data", Any);
            if (p != null) data = p.GetValue(null, null);
            else
            {
                var f = typeof(Cards).GetField("Data", Any);
                if (f != null) data = f.GetValue(null);
            }
            if (data == null) throw new MissingMemberException("SabberStoneCore.Model.Cards", "Data");
            var cardsProp = data.GetType().GetProperty("Cards", Any);
            return (IDictionary<string, Card>)cardsProp.GetValue(data, null);
        }

        private static readonly int[] DropTags = { 321 /* COLLECTIBLE */ };
        private static readonly int[] KeepClientTags = { 1427 /* SPELLBURST */ };

        /// <summary>Builds an engine Card from catalog data. overrides replace tag values (e.g. HERO_POWER, HEALTH).</summary>
        public static Card Build(CatalogCard source, IDictionary<int, int> overrides)
        {
            var tags = new List<Tag>();
            var values = new Dictionary<int, int>(source.Tags);
            if (overrides != null) foreach (var kv in overrides) values[kv.Key] = kv.Value;
            // The client stores weapon durability in HEALTH (45); the engine reads DURABILITY (187).
            int type, health;
            if (values.TryGetValue(202, out type) && type == 7 && !values.ContainsKey(187) && values.TryGetValue(45, out health))
                values[187] = health;
            foreach (var kv in values)
            {
                if (DropTags.Contains(kv.Key)) continue;
                // client-only tags the engine does not model are dropped, except client keywords the Duels scripts handle
                // themselves and the client must see on the entity (SPELLBURST 1427: the in-play keyword icon)
                // 0.16: also the engine's additional-race tags (Card.AdditionalRaceTags: Gluth is an Undead BEAST via 2542)
                if (!Enum.IsDefined(typeof(GameTag), kv.Key) && !KeepClientTags.Contains(kv.Key)
                    && !SabberStoneCore.Model.Card.AdditionalRaceTags.ContainsKey((GameTag)kv.Key)) continue;
                tags.Add(new Tag((GameTag)kv.Key, kv.Value));
            }
            tags.Add(new Tag(GameTag.CARDNAME, source.Name ?? source.Id));
            tags.Add(new Tag(GameTag.CARDTEXT, source.Text ?? ""));
            var card = (Card)CardCtor.Invoke(new object[] { source.Id, source.Dbf, tags.ToArray(), new Dictionary<PlayReq, int>(),
                new string[0], new Tag[0], true });
            ExcludeFromRandomPools(card);
            return card;
        }

        private static PropertyInfo excludeProperty;

        /// <summary>Card.ExcludeFromLegacyRandomPools is internal; set it by reflection.</summary>
        public static void ExcludeFromRandomPools(Card card)
        {
            if (excludeProperty == null) excludeProperty = typeof(Card).GetProperty("ExcludeFromLegacyRandomPools", Any);
            if (excludeProperty != null) excludeProperty.SetValue(card, true, null);
            else
            {
                var field = typeof(Card).GetField("ExcludeFromLegacyRandomPools", Any) ?? typeof(Card).GetField("<ExcludeFromLegacyRandomPools>k__BackingField", Any);
                if (field != null) field.SetValue(card, true);
            }
        }

        /// <summary>0.17: the engine's own "never a random result" flag (Card.ExcludeFromLegacyRandomPools, internal; set by the
        /// engine for client tags 2936 / 4445 and by card scripts, e.g. Escape the Underfel, its reward and the Rift).</summary>
        public static bool ExcludedFromRandomPools(Card card)
        {
            if (card == null) return false;
            if (excludeProperty == null) excludeProperty = typeof(Card).GetProperty("ExcludeFromLegacyRandomPools", Any);
            if (excludeProperty != null) return (bool)excludeProperty.GetValue(card, null);
            var field = typeof(Card).GetField("ExcludeFromLegacyRandomPools", Any) ?? typeof(Card).GetField("<ExcludeFromLegacyRandomPools>k__BackingField", Any);
            return field != null && (bool)field.GetValue(card);
        }

        public static void SetPlayRequirements(Card card, Dictionary<PlayReq, int> requirements)
        {
            if (setPlayRequirements == null) setPlayRequirements = typeof(Card).GetMethod("SetPlayRequirements", Any);
            setPlayRequirements.Invoke(card, new object[] { requirements });
        }

        /// <summary>Adds a "can this be played/used now" condition (engine Card.PlayAvailabilityPredicate, internal setter):
        /// the client greys the card or Hero Power out while it returns false.</summary>
        public static void AddPlayAvailability(Card card, Func<SabberStoneCore.Model.Entities.Controller, Card, bool> condition)
        {
            var prop = typeof(Card).GetProperty("PlayAvailabilityPredicate", Any);
            var current = (SabberStoneCore.Loader.AvailabilityPredicate)prop.GetValue(card, null);
            SabberStoneCore.Loader.AvailabilityPredicate added = (c, k) => condition(c, k);
            prop.SetValue(card, current == null ? added : (SabberStoneCore.Loader.AvailabilityPredicate)Delegate.Combine(current, added), null);
        }

        /// <summary>0.14: the Overload amount of a Duels card. The client stores OVERLOAD (tag 215) as a keyword flag (1), also
        /// on cards that only mention Overload, while the engine reads it as the amount (Card.HasOverload/Overload, internal
        /// setters). amount 0 = no Overload at all (the tag is removed from the card).</summary>
        public static void SetOverload(Card card, int amount)
        {
            if (amount > 0) card.Tags[GameTag.OVERLOAD] = amount; else card.Tags.Remove(GameTag.OVERLOAD);
            typeof(Card).GetProperty("HasOverload", Any).GetSetMethod(true).Invoke(card, new object[] { amount > 0 });
            typeof(Card).GetProperty("Overload", Any).GetSetMethod(true).Invoke(card, new object[] { Math.Max(0, amount) });
        }

        /// <summary>Registers (or refreshes) the card in the engine database and returns it.</summary>
        public static Card Register(CatalogCard source, Action<Card> configure)
        {
            var db = Database();
            var card = Build(source, null);
            if (configure != null) configure(card);
            db[source.Id] = card;
            return card;
        }

        public static bool Has(string id)
        {
            try { return Database().ContainsKey(id); } catch (Exception) { return false; }
        }

        public static Card Get(string id)
        {
            Card card;
            return Database().TryGetValue(id, out card) ? card : null;
        }

        /// <summary>A per-match copy of a Duels hero with this run's Hero Power and maximum health. Not registered: the
        /// registered hero stays untouched for other seats/matches.</summary>
        public static Card HeroForMatch(CatalogCard hero, CatalogCard power, int health)
        {
            var overrides = new Dictionary<int, int>();
            overrides[(int)GameTag.HEALTH] = health;
            if (power != null) overrides[(int)GameTag.HERO_POWER] = power.Dbf;
            var card = Build(hero, overrides);
            card.Implemented = true;
            return card;
        }

        private static System.Type effectsType;

        /// <summary>The engine's internal stat/cost effect helpers (SabberStoneCore.Enchants.Effects), e.g. SetAttack,
        /// SetMaxHealth, ReduceCost. Raw SET tag effects do not change displayed stats in this engine.</summary>
        public static SabberStoneCore.Enchants.IEffect Effect(string name, int value)
        {
            if (effectsType == null) effectsType = typeof(SabberStoneCore.Enchants.Enchant).Assembly.GetType("SabberStoneCore.Enchants.Effects", true);
            var m = effectsType.GetMethod(name, Any, null, new[] { typeof(int) }, null);
            if (m == null) throw new MissingMethodException("SabberStoneCore.Enchants.Effects", name);
            return (SabberStoneCore.Enchants.IEffect)m.Invoke(null, new object[] { value });
        }

        /// <summary>A class base hero (e.g. HERO_04) with a different maximum health, for non-Duels opponents.</summary>
        public static Card ClassHeroForMatch(Card baseHero, int health)
        {
            var tags = baseHero.Tags.Where(kv => kv.Key != GameTag.HEALTH).Select(kv => new Tag(kv.Key, kv.Value)).ToList();
            tags.Add(new Tag(GameTag.HEALTH, health));
            tags.Add(new Tag(GameTag.CARDNAME, baseHero.Name ?? baseHero.Id));
            tags.Add(new Tag(GameTag.CARDTEXT, baseHero.Text ?? ""));
            var card = (Card)CardCtor.Invoke(new object[] { baseHero.Id, baseHero.AssetId, tags.ToArray(), new Dictionary<PlayReq, int>(),
                new string[0], new Tag[0], true });
            card.Power = baseHero.Power;
            card.Implemented = true;
            return card;
        }
    }
}
