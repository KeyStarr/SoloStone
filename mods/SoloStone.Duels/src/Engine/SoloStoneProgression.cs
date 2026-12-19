using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Engine
{
    /// <summary>
    /// 0.29: SoloStone's real profile as Duels' reward and progression target (reflection only, no Unity, so the headless
    /// suite drives it against a real LocalProfile on a temporary save). Every write is ONE SoloStone commit built the way
    /// SoloStone builds its own: Snapshot() -> change -> Commit(next), which re-validates the whole profile (ValidateV14) and
    /// writes it atomically; an invalid change throws and nothing is saved. Then SoloStone's automatic backup runs.
    /// </summary>
    public sealed class SoloStoneProfileSink : IRewardSink
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        public readonly object Profile;
        private static Type profileType, dataType;

        public SoloStoneProfileSink(object profile) { Profile = profile; }

        public static Type ProfileType
        {
            get
            {
                if (profileType != null) return profileType;
                profileType = AppDomain.CurrentDomain.GetAssemblies().Select(a => { try { return a.GetType("LocalProfile", false); } catch { return null; } }).FirstOrDefault(t => t != null);
                if (profileType != null) dataType = profileType.Assembly.GetType("LocalProfileData", false);
                return profileType;
            }
        }

        public static Type SoloType(string name) { return ProfileType == null ? null : ProfileType.Assembly.GetType(name, false); }

        /// <summary>The signed-in SoloStone profile (LocalLadder.Profile), or null.</summary>
        public static object SignedIn()
        {
            var ladder = SoloType("LocalLadder");
            var p = ladder == null ? null : ladder.GetProperty("Profile", All);
            return p == null ? null : p.GetValue(null, null);
        }

        public string ProfileKey
        {
            get { var p = ProfileType.GetProperty("FilePath", All); return p == null ? "" : ((string)p.GetValue(Profile, null) ?? "").ToLowerInvariant(); }
        }

        public object Data { get { return ProfileType.GetField("data", All).GetValue(Profile); } }
        public object Snapshot() { return ProfileType.GetMethod("Snapshot", All, null, Type.EmptyTypes, null).Invoke(Profile, null); }

        public void Commit(object next, string backupReason)
        {
            try { ProfileType.GetMethod("Commit", All, null, new[] { dataType }, null).Invoke(Profile, new[] { next }); }
            catch (TargetInvocationException e) { throw e.GetBaseException(); }
            var backup = ProfileType.GetMethod("Backup", All, null, new[] { typeof(string) }, null);
            if (backup != null) try { backup.Invoke(Profile, new object[] { backupReason }); } catch { }
        }

        public static object F(object o, string name) { var f = o.GetType().GetField(name, All); return f == null ? null : f.GetValue(o); }
        public static void SetF(object o, string name, object v) { o.GetType().GetField(name, All).SetValue(o, v); }

        public bool Read(out long gold, out long dust, out int packs, out string why)
        {
            gold = dust = 0; packs = 0; why = null;
            try
            {
                var d = Data;
                if (d == null) { why = "no profile data"; return false; }
                gold = Convert.ToInt64(F(d, "GoldBalance"));
                dust = Convert.ToInt64(F(d, "DustBalance"));
                foreach (var row in (IEnumerable)F(d, "UnopenedPacks")) packs += Convert.ToInt32(F(row, "Count"));
                return true;
            }
            catch (Exception e) { why = e.GetBaseException().Message; return false; }
        }

        /// <summary>The pack a Duels chest grants: SoloStone's newest set, the same pack its V1/V2 match rewards grant.</summary>
        public static string RewardPackType()
        {
            var t = SoloType("FairPackRules");
            var p = t == null ? null : t.GetProperty("NewestSet", All);
            return p == null ? null : (string)p.GetValue(null, null);
        }

        public string Grant(RewardTransaction tx)
        {
            var next = Snapshot();
            foreach (var item in tx.Items)
            {
                if (item.Amount <= 0) continue;
                if (item.Kind == "Gold") SetF(next, "GoldBalance", checked(Convert.ToInt32(F(next, "GoldBalance")) + item.Amount));
                else if (item.Kind == "Dust") SetF(next, "DustBalance", checked(Convert.ToInt64(F(next, "DustBalance")) + item.Amount));
                else if (item.Kind == "Pack")
                {
                    string type = RewardPackType();
                    if (string.IsNullOrEmpty(type)) return "SoloStone has no reward pack type";
                    var add = ProfileType.GetMethod("AddPacks", All, null, new[] { dataType, typeof(string), typeof(int) }, null);
                    if (add == null) return "SoloStone has no pack grant (LocalProfile.AddPacks)";
                    add.Invoke(null, new object[] { next, type, item.Amount });
                    item.Detail = type;
                }
                else return "unsupported reward kind '" + item.Kind + "'";
            }
            Commit(next, "duels-reward");
            return null;
        }

        /// <summary>
        /// 0.29.3 (user request: no Gold or Dust after individual Duels matches). SoloStone's save validation recomputes every
        /// settled match's gold from its own formula, so the match record keeps what SoloStone settled; the same amount is taken
        /// back from the balances in one validated commit right after settlement (net zero). Never below zero. Returns what was
        /// taken back, or throws (then nothing changed).
        /// </summary>
        public string ReverseMatchCurrency(int gold, long dust)
        {
            if (gold <= 0 && dust <= 0) return "nothing to take back";
            var next = Snapshot();
            int g = Math.Min(Math.Max(0, gold), Convert.ToInt32(F(next, "GoldBalance")));
            long d = Math.Min(Math.Max(0, dust), Convert.ToInt64(F(next, "DustBalance")));
            SetF(next, "GoldBalance", Convert.ToInt32(F(next, "GoldBalance")) - g);
            SetF(next, "DustBalance", Convert.ToInt64(F(next, "DustBalance")) - d);
            Commit(next, "duels-match-currency");
            return g + " gold, " + d + " dust";
        }

        // ---- card mastery --------------------------------------------------------------------------------------------

        public sealed class MasteryTier { public string CardId; public int Premium, Points, Threshold; }

        /// <summary>SoloStone's own mastery tiers for a card at 'points' (LocalCardMastery.Tiers: golden, then signature/diamond
        /// where the active meta has them). Empty for a card SoloStone gives no mastery (not collectible, no rarity).</summary>
        public static List<MasteryTier> Tiers(string cardId, int points)
        {
            var list = new List<MasteryTier>();
            var m = SoloType("LocalCardMastery").GetMethod("Tiers", All);
            var rows = (IEnumerable)m.Invoke(null, new object[] { cardId, points, null });
            foreach (var r in rows) list.Add(new MasteryTier { CardId = (string)F(r, "CardId"), Premium = (int)F(r, "Premium"), Points = (int)F(r, "Points"), Threshold = (int)F(r, "Threshold") });
            return list;
        }

        /// <summary>SoloStone's own mastery points and wins per card from its match history (personal-deck wins only).</summary>
        public Dictionary<string, int> SoloStoneCounts(string method)
        {
            var m = SoloType("LocalCardMastery").GetMethod(method, All);
            var r = (IDictionary)m.Invoke(null, new[] { F(Data, "Matches") });
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (DictionaryEntry e in r) d[(string)e.Key] = (int)e.Value;
            return d;
        }

        public HashSet<string> ClaimedTiers()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var g in (IEnumerable)F(Data, "MasteryGrants")) set.Add(F(g, "CardId") + ":" + F(g, "Premium"));
            return set;
        }

        /// <summary>
        /// Grants every SoloStone mastery tier the combined points (SoloStone's history + Duels') reach and the profile has not
        /// claimed: the same LocalMasteryGrant row, premium copies (playset minus progression-owned) and deck upgrade as
        /// LocalCardMastery.Grant, receipted to 'matchId' (a settled match in the profile). One commit. Returns the grants.
        /// </summary>
        public List<string> GrantMastery(string matchId, IDictionary<string, int> duelsPoints, IDictionary<string, int> duelsWins)
        {
            var granted = new List<string>();
            var soloPoints = SoloStoneCounts("PointCounts");
            var soloWins = SoloStoneCounts("WinCounts");
            var claimed = ClaimedTiers();
            var next = Snapshot();
            var grants = (IList)F(next, "MasteryGrants");
            var premiums = (IEnumerable)F(next, "PremiumCollection");
            var crafting = SoloType("LocalCrafting");
            var mastery = SoloType("LocalCardMastery");
            var grantType = SoloType("LocalMasteryGrant");
            int thresholdVersion = (int)mastery.GetField("ThresholdVersion", All).GetValue(null);
            Func<int, int> quality = p => (int)crafting.GetMethod("PremiumQuality", All).Invoke(null, new object[] { p });
            foreach (var pair in duelsPoints.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                int total = pair.Value + (soloPoints.ContainsKey(pair.Key) ? soloPoints[pair.Key] : 0);
                int wins = (duelsWins.ContainsKey(pair.Key) ? duelsWins[pair.Key] : 0) + (soloWins.ContainsKey(pair.Key) ? soloWins[pair.Key] : 0);
                foreach (var tier in Tiers(pair.Key, total))
                {
                    if (tier.Points < tier.Threshold || !claimed.Add(tier.CardId + ":" + tier.Premium)) continue;
                    int owned = 0;
                    foreach (var row in premiums)
                        if ((string)F(row, "Id") == tier.CardId && quality((int)F(row, "Premium")) >= quality(tier.Premium))
                            owned += (int)ProfileType.GetMethod("ProgressionGrantedCount", All, null, new[] { dataType, typeof(string), typeof(int) }, null).Invoke(null, new[] { next, F(row, "Id"), F(row, "Premium") });
                    int playset = (int)crafting.GetMethod("Playset", All, null, new[] { typeof(string) }, null).Invoke(null, new object[] { tier.CardId });
                    var g = Activator.CreateInstance(grantType);
                    SetF(g, "CardId", tier.CardId); SetF(g, "Premium", tier.Premium); SetF(g, "Copies", Math.Max(0, playset - owned));
                    SetF(g, "Wins", Math.Max(1, wins)); SetF(g, "Points", tier.Points); SetF(g, "ThresholdVersion", thresholdVersion);
                    SetF(g, "MatchId", matchId); SetF(g, "GrantedUtc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    grants.Add(g);
                    int copies = (int)F(g, "Copies");
                    if (copies > 0) ProfileType.GetMethod("AddPremium", All).Invoke(null, new object[] { next, tier.CardId, tier.Premium, copies });
                    int count = 0;
                    foreach (var row in (IEnumerable)F(next, "PremiumCollection"))
                        if ((string)F(row, "Id") == tier.CardId && (int)F(row, "Premium") == tier.Premium) count = (int)F(row, "Count");
                    var decks = ((IEnumerable)F(next, "CustomDecks")).Cast<object>().ToList();
                    var single = F(next, "CustomDeck");
                    if (single != null && !decks.Contains(single)) decks.Add(single);
                    var reconcile = crafting.GetMethod("ReconcileUpgradeDeck", All);
                    foreach (var deck in decks) reconcile.Invoke(null, new[] { deck, tier.CardId, 0, count, tier.Premium });
                    granted.Add(tier.CardId + " " + (tier.Premium == 1 ? "Golden" : tier.Premium == 3 ? "Signature" : "Diamond") + " x" + copies);
                }
            }
            if (granted.Count > 0) Commit(next, "duels-mastery");
            return granted;
        }

        /// <summary>The settled match record (copy) with this id from the profile's history, or null.</summary>
        public object SettledMatch(string id)
        {
            foreach (var m in (IEnumerable)F(Data, "Matches")) if ((string)F(m, "Id") == id) return m;
            return null;
        }

        public static int MasteryPointsPerWin(string grindTier)
        {
            var t = SoloType("GrindTiers");
            var tier = t.GetMethod("Find", All).Invoke(null, new object[] { grindTier });
            return (int)tier.GetType().GetProperty("MasteryPointsPerWin", All).GetValue(tier, null);
        }
    }

    /// <summary>
    /// 0.29.1: SoloStone's match flow (LocalLadder) as Duels needs it. LocalLadder keeps its OWN copy of the pending match
    /// record (static 'active') and decides "debug scenario (no result screen, no reward) or settled result" from that copy
    /// in Observe, BEFORE it calls LocalProfile.Settle. A match must therefore be turned into a debug scenario on both the
    /// copy and the profile's Pending record, before Observe branches; flagging only the profile record at Settle (0.29.0)
    /// left LocalLadder on its result screen with a record that was never settled: the victory softlock.
    /// </summary>
    public static class SoloStoneLadder
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static Type Ladder { get { return SoloStoneProfileSink.SoloType("LocalLadder"); } }

        /// <summary>LocalLadder's own copy of the running match's record, or null.</summary>
        public static object Active() { return Ladder == null ? null : Ladder.GetField("active", All).GetValue(null); }
        public static object Profile() { return Ladder == null ? null : Ladder.GetField("profile", All).GetValue(null); }
        public static string Screen() { return Ladder == null ? null : (string)Ladder.GetField("screen", All).GetValue(null); }

        /// <summary>
        /// Makes the running match 'recordId' a SoloStone debug scenario: LocalLadder's copy AND the profile's Pending record.
        /// Then Observe ends it the way every 0.28 Duels match ended (FinishDebugScenario: no result screen, nothing settled,
        /// back to the menu). Returns what it did, or null when that record is not the running match or is already one.
        /// </summary>
        public static string Suppress(string recordId)
        {
            var active = Active();
            if (active == null || recordId == null || (string)SoloStoneProfileSink.F(active, "Id") != recordId) return null;
            if ((bool)SoloStoneProfileSink.F(active, "DebugScenario")) return null;
            var profile = Profile();
            var data = profile == null ? null : SoloStoneProfileSink.F(profile, "data");
            var pending = data == null ? null : SoloStoneProfileSink.F(data, "Pending");
            if (pending == null || (string)SoloStoneProfileSink.F(pending, "Id") != recordId) return null;   // already settled: never rewrite history
            SoloStoneProfileSink.SetF(pending, "DebugScenario", true);
            SoloStoneProfileSink.SetF(active, "DebugScenario", true);
            return "LocalLadder and the profile now treat match " + recordId + " as a debug scenario";
        }
    }

    /// <summary>0.29: which Duels deck cards may earn SoloStone card mastery.</summary>
    public static class DuelsMasteryRules
    {
        /// <summary>
        /// Distinct collectible cards of the match deck. Excluded: custom treasure hosts (their ids are unused Duels cards
        /// renamed by ContentRegistry, so they must never advance the original card), every PVPDR_ Duels card (treasures,
        /// Signature Treasures, Duels-only cards), non-collectible cards (tokens, generated and transformed cards never enter
        /// the deck list) and ids the engine does not know. SoloStone's own rule then gives tiers only to cards with a rarity.
        /// </summary>
        public static List<string> Cards(IEnumerable<string> deck, ICollection<string> customHosts)
        {
            var list = new List<string>();
            foreach (var id in deck ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrEmpty(id) || list.Contains(id)) continue;
                if (customHosts != null && customHosts.Contains(id)) continue;
                if (id.StartsWith("PVPDR_", StringComparison.Ordinal)) continue;
                SabberStoneCore.Model.Card card;
                try { card = SabberStoneCore.Model.Cards.FromId(id); } catch { card = null; }
                if (card == null || !card.Collectible) continue;
                list.Add(id);
            }
            return list;
        }

        /// <summary>SoloStone's EligibleWin without the personal-deck clause (the user's 0.29 ruling): a win, not conceded,
        /// at least 4 turns.</summary>
        public static string WinProblem(string result, bool conceded, int turns)
        {
            if (result != "Won") return "not a win (" + result + ")";
            if (conceded) return "conceded";
            if (turns < 4) return "fewer than 4 turns (" + turns + ")";
            return null;
        }
    }
}
