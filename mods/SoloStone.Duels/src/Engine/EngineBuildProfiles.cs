using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.SimpleTasks;
using SoloStoneMods.Duels.Core.Opponents;

namespace SoloStoneMods.Duels.Engine
{
    using Card = SabberStoneCore.Model.Card;
    using Cards = SabberStoneCore.Model.Cards;
    /// <summary>
    /// 0.30: reads what a Hero Power or treasure DOES from its engine definition, for the build-aware virtual opponents
    /// (Core\Opponents\BuildSynergy). The card's Power (play task, triggers, auras, deathrattle, enchantment) is walked as an
    /// object graph: engine task types and their target/zone parameters become synergy tags and effect kinds (ArmorTask ->
    /// armor/resource; a card shuffled into the OPPONENT's deck that casts when drawn -> bomb; WeaponTask -> weapon; SummonTask
    /// -> summon; DamageTask -> damage (enemy hero -> burn); DiscoverTask -> discover ...). Keyword tags set on the card and the
    /// engine mechanics (EnginePool.MechanicsOf: imbue via ImbueRules, secret, quest, corpse ...) are added. Script callbacks
    /// (Duels' own CustomTask lambdas) cannot be read: the result is then marked Opaque and BuildSynergy relies on the curated
    /// bucket signals and the text for the rest.
    /// </summary>
    public static class EngineBuildProfiles
    {
        private static readonly Dictionary<string, EngineEffects> cache = new Dictionary<string, EngineEffects>(StringComparer.Ordinal);
        private static readonly Assembly EngineAssembly = typeof(Card).Assembly;

        private static readonly Dictionary<string, string[]> TaskTags = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            // task type name -> tags (bucket archetype ids) / effects (prefixed '!')
            { "ArmorTask", new[] { "armor", "!resource", "!defense" } },
            { "WeaponTask", new[] { "weapon", "!summon" } },
            { "SummonTask", new[] { "summon", "!summon" } },
            { "SummonCopyTask", new[] { "summon", "!summon" } },
            { "SummonOpTask", new[] { "summon", "!summon" } },
            { "DamageTask", new[] { "!damage" } },
            { "DamageNumberTask", new[] { "!damage" } },
            { "DrawTask", new[] { "draw", "!draw" } },
            { "DrawOpTask", new[] { "draw", "!draw" } },
            { "DiscoverTask", new[] { "discover", "!generate" } },
            { "HealTask", new[] { "!heal" } },
            { "AddEnchantmentTask", new[] { "!modify" } },
            { "BuffTask", new[] { "!modify" } },
            { "SetGameTagTask", new[] { "!modify" } },
            { "DestroyTask", new[] { "!removal" } },
            { "ManaCrystalEmptyTask", new[] { "!resource" } },
            { "ManaCrystalFullTask", new[] { "!resource" } },
            { "TempManaTask", new[] { "!resource" } },
        };

        public static void Install()
        {
            BuildSynergy.EngineEffectTags = Read;
        }

        public static EngineEffects Read(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (cache)
            {
                EngineEffects known;
                if (cache.TryGetValue(id, out known)) return known;
            }
            Card card = null;
            try { card = Cards.FromId(id); } catch (Exception) { }
            if (card == null) return null;
            var e = new EngineEffects();
            try
            {
                foreach (var kv in card.Tags)
                    if (kv.Value != 0 && Enum.IsDefined(typeof(GameTag), kv.Key)) e.Keywords.Add(kv.Key.ToString());
                if (card[GameTag.HERO_POWER] != 0 || card.Type == CardType.HERO_POWER)
                {
                    if (card.Power != null && card.Power.PowerTask == null && card.Power.Trigger != null) e.Effects.Add("passive");
                }
                foreach (var m in EnginePool.MechanicsOf(card))
                {
                    switch (m)
                    {
                        case "imbue": Tag(e, "imbue", 1.0, "engine mechanic imbue"); break;
                        case "secret": Tag(e, "secret", 0.9, "engine mechanic secret"); break;
                        case "discover": Tag(e, "discover", 0.8, "engine mechanic discover"); break;
                        case "corpse_spend": Tag(e, "corpse", 1.0, "engine mechanic corpse"); break;
                    }
                }
                var seen = new HashSet<object>(Ref.Instance);
                if (card.Power != null) Walk(card.Power, e, seen, 0, null);
            }
            catch (Exception x) { e.Evidence.Add("walk failed: " + x.GetBaseException().Message); }
            lock (cache) cache[id] = e;
            return e;
        }

        private static void Tag(EngineEffects e, string tag, double w, string why)
        {
            double old; e.Tags.TryGetValue(tag, out old);
            e.Tags[tag] = Math.Max(old, w);
            if (e.Evidence.Count < 24) e.Evidence.Add(why);
        }

        private static void Walk(object o, EngineEffects e, HashSet<object> seen, int depth, object parent)
        {
            if (o == null || depth > 14) return;
            var t = o.GetType();
            if (t.IsPrimitive || t.IsEnum || o is string) return;
            if (!seen.Add(o)) return;
            var d = o as Delegate;
            if (d != null)
            {
                // a script callback: its declaring type tells whose it is; its body is not readable here
                if (d.Method != null && d.Method.DeclaringType != null && d.Method.DeclaringType.Assembly != EngineAssembly) e.Opaque = true;
                return;
            }
            if (o is Card)
            {
                // a card the effect creates: a card shuffled into the opponent's deck that casts when drawn is a Bomb
                var c = (Card)o;
                if (parent != null && IsOpponentDeck(parent) && (c[GameTag.CASTSWHENDRAWN] != 0 || c[GameTag.TOPDECK] != 0)) Tag(e, "bomb", 1.0, "engine: " + parent.GetType().Name + " puts " + c.Id + " (casts when drawn) into the opponent's deck");
                else if (parent != null && c.Type == CardType.WEAPON) Tag(e, "weapon", 1.0, "engine: creates weapon " + c.Id);
                return;
            }
            if (o is IEnumerable && !(o is IDictionary) && t.Assembly != EngineAssembly)
            {
                foreach (var x in (IEnumerable)o) Walk(x, e, seen, depth + 1, parent);
                return;
            }
            if (t.Assembly != EngineAssembly) return;
            string[] map;
            if (TaskTags.TryGetValue(t.Name, out map))
                foreach (var m in map)
                {
                    if (m.StartsWith("!", StringComparison.Ordinal)) e.Effects.Add(m.Substring(1));
                    else Tag(e, m, 1.0, "engine task " + t.Name);
                }
            if ((t.Name == "DamageTask" || t.Name == "DamageNumberTask") && TargetsEnemyHero(o)) Tag(e, "burn", 0.8, "engine: damage to the enemy hero");
            if (t.Name.IndexOf("AddCardTo", StringComparison.Ordinal) >= 0 || t.Name.IndexOf("AddStackTo", StringComparison.Ordinal) >= 0)
                e.Effects.Add(IsOpponentDeck(o) ? "disrupt" : "generate");
            foreach (var f in Fields(t))
            {
                object v;
                try { v = f.GetValue(o); } catch (Exception) { continue; }
                Walk(v, e, seen, depth + 1, o);
            }
        }

        private static bool IsOpponentDeck(object task)
        {
            foreach (var f in Fields(task.GetType()))
            {
                object v; try { v = f.GetValue(task); } catch (Exception) { continue; }
                if (v is EntityType && ((EntityType)v == EntityType.OP_DECK)) return true;
                if (v is bool && (bool)v && f.Name.IndexOf("Opponent", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private static bool TargetsEnemyHero(object task)
        {
            foreach (var f in Fields(task.GetType()))
            {
                object v; try { v = f.GetValue(task); } catch (Exception) { continue; }
                if (v is EntityType && ((EntityType)v == EntityType.OP_HERO || (EntityType)v == EntityType.ENEMIES)) return true;
            }
            return false;
        }

        private static readonly Dictionary<System.Type, FieldInfo[]> fieldCache = new Dictionary<System.Type, FieldInfo[]>();
        private static FieldInfo[] Fields(System.Type t)
        {
            lock (fieldCache)
            {
                FieldInfo[] f;
                if (fieldCache.TryGetValue(t, out f)) return f;
                var list = new List<FieldInfo>();
                for (var x = t; x != null && x != typeof(object); x = x.BaseType)
                    list.AddRange(x.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
                f = list.ToArray();
                fieldCache[t] = f;
                return f;
            }
        }

        private sealed class Ref : IEqualityComparer<object>
        {
            internal static readonly Ref Instance = new Ref();
            public new bool Equals(object x, object y) { return ReferenceEquals(x, y); }
            public int GetHashCode(object o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
        }
    }
}
