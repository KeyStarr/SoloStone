using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SoloStoneMods.Duels.Core.Buckets;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>One executable rule of a profile: "highlander", "hamuul_nature", "chef_low_curve", "mug", "zee", "noneutrals", or a minimum:
    /// "min:&lt;mechanic&gt;" (Mechanics id), "schools" (different spell schools), "beast_attacks" (a Beast with 1, 3, 5 and 7 Attack).</summary>
    public sealed class ProfileConstraint
    {
        public string Id; public int Min;
        public string Mechanic { get { return Id.StartsWith("min:", StringComparison.Ordinal) ? Id.Substring(4) : null; } }
        public override string ToString() { return Min > 0 ? Id + ">=" + Min : Id; }

        public bool Known
        {
            get
            {
                if (Mechanic != null) return Mechanics.Get(Mechanic) != null && Min > 0;
                return Id == "schools" || Id == "beast_attacks" || DeckIds.Contains(Id);
            }
        }
        private static readonly string[] DeckIds = { "highlander", "hamuul_nature", "chef_low_curve", "mug", "zee", "noneutrals" };
        /// <summary>The deck condition it stands for (DeckConditions id); null for a minimum.</summary>
        public string Condition
        {
            get
            {
                switch (Id) { case "highlander": return "unique"; case "hamuul_nature": return "hamuul"; case "chef_low_curve": return "chef"; case "mug": return "mug"; case "zee": return "zee"; case "noneutrals": return "noneutrals"; }
                return null;
            }
        }

        /// <summary>How much of the minimum the deck still lacks (0 = met). Deck conditions are checked by DeckConditions.</summary>
        public int Missing(IList<string> deck, CardPool pool, Func<string, CardMechanics> mech)
        {
            if (Mechanic != null) { ulong m = Mechanics.Mask(Mechanic); return Math.Max(0, Min - deck.Count(id => (mech(id).En & m) != 0)); }
            if (Id == "schools") return Math.Max(0, Min - deck.Select(pool.Get).Where(c => c != null && c.Type == "SPELL" && c.SpellSchool.Length > 0).Select(c => c.SpellSchool).Distinct().Count());
            if (Id == "beast_attacks") return new[] { 1, 3, 5, 7 }.Count(a => !deck.Select(pool.Get).Any(c => c != null && Beast(c, a)));
            return 0;
        }

        /// <summary>Would this card bring the deck closer to the minimum?</summary>
        public bool Helps(PoolCard c, IList<string> deck, CardPool pool, Func<string, CardMechanics> mech)
        {
            if (Mechanic != null) return (mech(c.Id).En & Mechanics.Mask(Mechanic)) != 0;
            if (Id == "schools") return c.Type == "SPELL" && c.SpellSchool.Length > 0 && !deck.Select(pool.Get).Any(d => d != null && d.Type == "SPELL" && d.SpellSchool == c.SpellSchool);
            if (Id == "beast_attacks") return new[] { 1, 3, 5, 7 }.Any(a => Beast(c, a) && !deck.Select(pool.Get).Any(d => d != null && Beast(d, a)));
            return false;
        }

        private static bool Beast(PoolCard c, int attack) { return c.Type == "MINION" && c.Races.Contains("BEAST") && c.Attack == attack; }
    }

    /// <summary>
    /// 0.33: the 165 profiles of the Buckets 2.2 package (data\opponents\profiles-22.json), beside the 269 research archetypes, which keep
    /// their ids and data. Only profiles that are enabled (every card and Hero Power resolved exactly, rules executable, decks, simulated
    /// runs and AI matches verified headless) become opponents; the others stay in the file with the reason.
    /// </summary>
    public sealed class ArchetypeProfileCatalog
    {
        public readonly List<OpponentArchetype> All = new List<OpponentArchetype>();
        public readonly List<string> Problems = new List<string>();
        public IEnumerable<OpponentArchetype> Enabled { get { return All.Where(a => a.Enabled); } }

        public static ArchetypeProfileCatalog Parse(string json)
        {
            var cat = new ArchetypeProfileCatalog();
            if (string.IsNullOrEmpty(json)) return cat;
            Dictionary<string, object> root;
            try { root = MiniJson.Parse(json) as Dictionary<string, object>; } catch (Exception e) { cat.Problems.Add("profiles-22.json: " + e.Message); return cat; }
            object list;
            if (root == null || !root.TryGetValue("profiles", out list)) return cat;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var x in (list as List<object>) ?? new List<object>())
            {
                var o = x as Dictionary<string, object>; if (o == null) continue;
                var a = new OpponentArchetype { Profile = true, Id = Str(o, "id"), Source = Str(o, "source"), Class = Str(o, "class"), Name = Str(o, "name"), Style = Str(o, "style") ?? "MIDRANGE",
                    Category = Str(o, "category") ?? "EXPERIMENTAL", Performance = "UNTESTED_PROFILE", Strength = 0.5, WinCondition = Str(o, "win") ?? "", Status = Str(o, "status") ?? "disabled" };
                a.Enabled = a.Status == "verified";
                a.HeroCardId = Str(o, "hero"); a.Treasure = Str(o, "treasure"); a.ImbuePreference = Str(o, "imbue"); a.Policy = Str(o, "policy");
                a.Classes = Strs(o, "classes"); a.Starter = Strs(o, "starter"); a.Mulligan = Strs(o, "mulligan"); a.Activators = Strs(o, "activators");
                object mu;
                if (o.TryGetValue("matchups", out mu) && mu is Dictionary<string, object>)
                    foreach (var kv in (Dictionary<string, object>)mu) a.Matchups[kv.Key] = Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                a.KeyCards = Strs(o, "keys"); a.OptionalCards = Strs(o, "optional"); a.HeroPowers = Strs(o, "powers"); a.Mechanics = Strs(o, "mechanics"); a.AllowedPivots = Strs(o, "pivots"); a.Reasons = Strs(o, "reasons");
                object c;
                if (o.TryGetValue("constraints", out c))
                    foreach (var y in (c as List<object>) ?? new List<object>())
                    {
                        var co = y as Dictionary<string, object>; if (co == null) continue;
                        a.Constraints.Add(new ProfileConstraint { Id = ConstraintIds.Canonical(Str(co, "id") ?? ""), Min = co.ContainsKey("min") ? Convert.ToInt32(co["min"], CultureInfo.InvariantCulture) : 0 });
                    }
                if (string.IsNullOrEmpty(a.Id) || !ids.Add(a.Id)) { cat.Problems.Add("profile without an id or twice: " + a.Id); continue; }
                if (a.Constraints.Any(k => !k.Known)) { a.Enabled = false; a.Reasons.Add("unknown constraint " + string.Join(", ", a.Constraints.Where(k => !k.Known).Select(k => k.Id).ToArray())); }
                if (a.KeyCards.Count == 0 || a.HeroPowers.Count == 0 || a.HeroPowers.Count > 3) a.Enabled = false;
                cat.All.Add(a);
            }
            return cat;
        }

        /// <summary>Profiles whose cards, powers or class are not there in this installation (a set switched off, a hero not playable)
        /// are left out: never replaced by something else.</summary>
        public List<OpponentArchetype> Usable(CardPool pool, Func<string, bool> playablePower, bool includeUnverified)
        {
            var list = new List<OpponentArchetype>();
            foreach (var a in All)
            {
                if (!a.Enabled && !(includeUnverified && a.Status == "candidate")) continue;
                var classes = a.DeckClasses;
                var bad = a.KeyCards.Concat(a.Starter).Distinct().Where(id => pool.Ineligible(id, classes) != null).ToList();
                if (bad.Count > 0) { Problems.Add(a.Id + " " + a.Name + " not used: " + string.Join("; ", bad.Select(id => id + " " + pool.Ineligible(id, classes)).ToArray())); continue; }
                if (!a.HeroPowers.Any(playablePower)) { Problems.Add(a.Id + " " + a.Name + " not used: no playable Hero Power"); continue; }
                // 0.35: a hero-bound profile needs its hero, its power and its treasure playable, and an explicit starter of distinct cards
                if (a.HeroBound && (!playablePower(a.HeroCardId) || (a.Treasure != null && !playablePower(a.Treasure))))
                { Problems.Add(a.Id + " " + a.Name + " not used: hero or Signature Treasure not playable"); continue; }
                if (a.HeroBound && a.Starter.Count > 0 && a.Starter.Distinct().Count() != a.Starter.Count)
                { Problems.Add(a.Id + " " + a.Name + " not used: duplicate cards in the starter"); continue; }
                list.Add(a);
            }
            return list;
        }

        private static string Str(Dictionary<string, object> o, string k) { object v; return o.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null; }
        private static List<string> Strs(Dictionary<string, object> o, string k)
        { object v; return o.TryGetValue(k, out v) && v is List<object> ? ((List<object>)v).Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToList() : new List<string>(); }
    }
}
