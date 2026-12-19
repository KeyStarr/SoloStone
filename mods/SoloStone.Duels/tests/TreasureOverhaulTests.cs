using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;
using SoloStoneMods.Duels.Engine.Ai;

/// <summary>
/// 0.26 treasure overhaul: shared eligibility (hard gates, weights, self-starters, Hero Power capability, Black Soulstone), offer
/// generation never offering a blocked treasure, and one behaviour test per implemented custom passive (marks it tested, which is
/// what puts it into its pool). Writes docs\treasure-overhaul-report.md.
/// </summary>
public static partial class DuelsTests
{
    static readonly StringBuilder overhaulReport = new StringBuilder();

    static void RunTreasureOverhaulTests()
    {
        Run("eligibility 0.26: Black Soulstone and disabled / ambiguous / unsupported custom treasures are always blocked", EligAlwaysBlocked, null);
        Run("eligibility 0.26: Prepare treasures - no Prepare card = blocked, one = low weight, several = higher", EligPrepare, null);
        Run("eligibility 0.26: Imbue treasures need an Imbue Blessing class (Hero Power) AND Imbue cards", EligImbue, null);
        Run("eligibility 0.26: original treasures - Dredge / Naga / Battlecry / Corpse-spend gates, self-starters, broad ones", EligOriginals, null);
        Run("eligibility 0.26: treasure offers never contain a blocked treasure (player and virtual opponents), fallback keeps legality", EligOffers, null);
        foreach (var def in CustomTreasures.Defs.Where(d => d.Status == "implemented" && d.Implemented && d.Host != null))
        {
            Action test; if (!CustomTests.TryGetValue(def.Design, out test)) continue;
            Run("custom treasure 0.26: " + def.Name + " (" + def.Design + ", host " + def.Host + ")", test, def.Host);
        }
        Run("custom treasures 0.26: registry - hosts, pools, names/texts verbatim, only tested ones offered", CustomRegistry, null);
        Run("custom treasures 0.26.1: Hidden Stash and Flawless Plan through a real Prepare play (PrepareCardTask)", PrepareGameplay, null);
        Run("custom treasures 0.26.1: overlapping treasures (Imbue, Quest, steal) and save round trip", TreasureOverlaps, null);
        foreach (var design in new[] { "TLV-DUELS-PASSIVE-00", "TLV-DUELS-PASSIVE-08", "TLV-DUELS-PASSIVE-12", "TLV-DUELS-PASSIVE-06" })
        {
            var d = CustomTreasures.ByDesign(design); var t = CustomTests[design];
            Run("custom treasures 0.26.4: " + d.Name + " with Power History on (as in the client)", () => { HistoryGames = true; try { t(); } finally { HistoryGames = false; } }, null);
        }
        Run("custom treasures 0.26.4: Whisper of the Nightmare - every Discover-a-minion card, Power History on", WhisperSweep, null);
        Run("custom treasures 0.26.4: Explorer's Compass - every Discover card, Power History on", CompassSweep, null);
        Run("custom treasures 0.26.4: Greatest Discovery - the reward copy is a real hand card (shown to the client), the Underfel Rift survives board clears / transforms", QuestRewardCopy, null);
        Run("custom treasures 0.26.3: Azeroth's Integrity + World Restoration - a drawn Shatter card is reassembled and gets the (3) discount and a discounted copy", ShatterPair, null);
        try { File.WriteAllText(Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "treasure-overhaul-report.md"), "# Treasure overhaul (0.26) - headless test report\n\n" + overhaulReport.ToString().Replace("\r\n", "\n")); }
        catch (Exception e) { Console.WriteLine("  overhaul report: " + e.Message); }
    }

    static string Host(string design) { var d = CustomTreasures.ByDesign(design); Check(d != null && d.Host != null, design + " has no host"); return d.Host; }

    static DuelsRunState EligRun(string cls, IEnumerable<string> deck, string heroPower = null)
    {
        var run = new DuelsRunState { Seed = 1, HeroClasses = new List<string> { cls }, HeroPowerId = heroPower };
        run.Deck.AddRange(deck);
        return run;
    }

    static List<string> Fillers(string cls, int n, Func<PoolCard, bool> exclude)
    {
        return pool.EligibleSingles(new[] { cls }).Where(c => c.Type == "MINION" && !exclude(c)).OrderBy(c => c.Id, StringComparer.Ordinal).Take(n).Select(c => c.Id).ToList();
    }

    static EligibilityResult Judge(string id, DuelsRunState run) { return TreasureEligibility.Evaluate(id, run, pool, RewardGenerator.TreasureText); }

    static void EligAlwaysBlocked()
    {
        var run = EligRun("WARLOCK", Fillers("WARLOCK", 15, c => false));
        var bs = Judge("PVPDR_GUEST_Diablot6s4", run);
        Check(bs.Blocked, "Black Soulstone eligible: " + bs.Describe());
        var lines = new List<string> { "Black Soulstone: " + bs.Reason };
        foreach (var def in CustomTreasures.Defs.Where(d => d.Status != "implemented" && d.Host != null))
        {
            var r = Judge(def.Host, run);
            Check(r.Blocked, def.Name + " (" + def.Status + ") eligible");
        }
        foreach (var def in CustomTreasures.Defs.Where(d => d.Status != "implemented"))
            lines.Add(def.Name + " (" + def.Design + "): " + def.Status + (string.IsNullOrEmpty(def.Question) ? "" : " - " + def.Question));
        overhaulReport.AppendLine("## Never offered").AppendLine().AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
    }

    static void EligPrepare()
    {
        var prepare = pool.All.Where(c => c.Collectible && c.Implemented && c.StandardLegal && c.Mechanics.Contains("prepare")).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        Check(prepare.Count >= 3, "Prepare cards in the pool: " + prepare.Count);
        var mentions = pool.All.Where(c => c.Collectible && !c.Mechanics.Contains("prepare") && (c.Text ?? "").IndexOf("Prepare", StringComparison.OrdinalIgnoreCase) >= 0).Select(c => c.Id).ToList();
        string cls = prepare.First(c => c.Class != "NEUTRAL").Class;
        var mine = prepare.Where(c => c.Class == cls || c.Class == "NEUTRAL").ToList();
        var lines = new List<string>();
        foreach (var design in new[] { "TLV-DUELS-PASSIVE-28", "TLV-DUELS-PASSIVE-31" })
        {
            string id = Host(design);
            var none = Judge(id, EligRun(cls, Fillers(cls, 15, c => c.Mechanics.Contains("prepare"))));
            Check(none.Blocked, design + " without Prepare cards: " + none.Describe());
            var one = Judge(id, EligRun(cls, Fillers(cls, 14, c => c.Mechanics.Contains("prepare")).Concat(new[] { mine[0].Id })));
            Check(!one.Blocked && one.Activators.Count == 1, design + " with one Prepare card: " + one.Describe());
            var several = Judge(id, EligRun(cls, Fillers(cls, 15 - Math.Min(3, mine.Count), c => c.Mechanics.Contains("prepare")).Concat(mine.Take(3).Select(c => c.Id))));
            Check(!several.Blocked && several.Weight > one.Weight || mine.Count < 2, design + " weight with several Prepare cards " + several.Weight + " vs one " + one.Weight);
            lines.Add(CustomTreasures.ByDesign(design).Name + ": none -> BLOCKED (" + none.Reason + "); one -> weight " + N2(one.Weight) + "; " + Math.Min(3, mine.Count) + " -> weight " + N2(several.Weight));
        }
        lines.Add("Prepare cards (engine PREPARE tag): " + string.Join(", ", prepare.Select(c => c.Id).ToArray()) + "; cards merely mentioning Prepare (not counted): " + mentions.Count);
        overhaulReport.AppendLine("## Prepare gates").AppendLine().AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
    }

    static void EligImbue()
    {
        string id = Host("TLV-DUELS-PASSIVE-03");
        var imbue = pool.All.Where(c => c.Collectible && c.Implemented && c.StandardLegal && c.Mechanics.Contains("imbue")).ToList();
        Check(imbue.Count > 0, "no Imbue cards");
        var druidCard = imbue.FirstOrDefault(c => c.Class == "DRUID" || c.Class == "NEUTRAL") ?? imbue[0];
        var warrior = Judge(id, EligRun("WARRIOR", Fillers("WARRIOR", 14, c => false).Concat(new[] { druidCard.Id })));
        Check(warrior.Blocked, "Imbue treasure for a Warrior (no Blessing): " + warrior.Describe());
        string cls = druidCard.Class == "NEUTRAL" ? "DRUID" : druidCard.Class;
        var noCards = Judge(id, EligRun(cls, Fillers(cls, 15, c => c.Mechanics.Contains("imbue"))));
        Check(noCards.Blocked, "Imbue treasure without Imbue cards: " + noCards.Describe());
        var ok = Judge(id, EligRun(cls, Fillers(cls, 14, c => c.Mechanics.Contains("imbue")).Concat(new[] { druidCard.Id })));
        Check(!ok.Blocked, "Imbue treasure with a Blessing class and an Imbue card: " + ok.Describe());
        overhaulReport.AppendLine("## Imbue gates").AppendLine().AppendLine("- Warrior (no Imbue Blessing): " + warrior.Reason + "; " + cls + " without Imbue cards: " + noCards.Reason
            + "; " + cls + " with " + druidCard.Id + ": weight " + N2(ok.Weight)).AppendLine();
    }

    static void EligOriginals()
    {
        var lines = new List<string>();
        Action<string, string, Func<PoolCard, bool>, string> gate = (id, cls, provides, label) =>
        {
            var without = Judge(id, EligRun(cls, Fillers(cls, 15, provides)));
            var card = pool.EligibleSingles(new[] { cls }).Where(provides).OrderBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
            Check(without.Blocked, label + " without activators: " + without.Describe());
            if (card != null)
            {
                var with = Judge(id, EligRun(cls, Fillers(cls, 14, provides).Concat(new[] { card.Id })));
                Check(!with.Blocked, label + " with " + card.Id + ": " + with.Describe());
                lines.Add(label + ": without -> BLOCKED; with " + card.Id + " -> weight " + N2(with.Weight));
            }
            else lines.Add(label + ": without -> BLOCKED; no " + cls + " activator in the pool");
        };
        gate("PVPDR_TSC_Passive1", "WARRIOR", c => c.Mechanics.Contains("dredge"), "Edge of Dredge (Dredge)");
        gate("PVPDR_TSC_Passive2", "MAGE", c => c.Races.Contains("NAGA") || c.Races.Contains("ALL"), "Coil Casting (Naga)");
        gate("LOOTA_846", "PALADIN", c => c.Keywords.Contains("BATTLECRY"), "Battle Totem (Battlecry)");
        gate("PVPDR_RLK_Passive03", "DEATHKNIGHT", c => c.Mechanics.Contains("corpse_spend"), "Ghouls Rush In (spends Corpses)");
        gate("PVPDR_TSC_Passive4", "ROGUE", c => c.Races.Contains("PIRATE") || c.Races.Contains("ALL"), "Beckoning Bicorn (Pirate)");
        // self-starters: eligible with no activator in the deck when their pool is not empty
        var depths = Judge("PVPDR_TSC_Passive6", EligRun("DRUID", Fillers("DRUID", 15, c => c.Mechanics.Contains("colossal"))));
        Check(!depths.Blocked, "Forgotten Depths (self-starter) blocked: " + depths.Describe());
        lines.Add("Forgotten Depths (self-starter, no Colossal in the deck): " + depths.Reason);
        var tome = Judge("PVPDR_SCH_Passive06", EligRun("MAGE", Fillers("MAGE", 15, c => c.Mechanics.Contains("secret"))));
        Check(!tome.Blocked, "Mysterious Tome (self-starter) blocked: " + tome.Describe());
        lines.Add("Mysterious Tome (self-starter, no Secret in the deck): " + tome.Reason);
        foreach (var broad in new[] { "LOOT_998k", "PVPDR_SCH_Active56", "PVPDR_SCH_Active45" })
        {
            var r = Judge(broad, EligRun("HUNTER", Fillers("HUNTER", 15, c => false)));
            Check(!r.Blocked, broad + " (self-sufficient) blocked: " + r.Describe());
        }
        lines.Add("Golden Kobold, Wish, Butch: eligible without Legendary/Beast support (self-sufficient)");
        // inventory of all 163 originals for an empty-ish neutral deck: how many are BROAD / gated
        var probe = EligRun("MAGE", Fillers("MAGE", 15, c => false));
        var all = manifest.Treasures.Where(t => t.FinalSeason).Select(t => Judge(t.CardId, probe)).ToList();
        lines.Add("163 originals for a plain 15-minion Mage deck: eligible " + all.Count(r => !r.Blocked) + ", blocked " + all.Count(r => r.Blocked)
            + " (rule gates: " + all.Count(r => !r.Gate.StartsWith("AUTO")) + ", AUTO from text: " + all.Count(r => r.Gate.StartsWith("AUTO")) + ")");
        overhaulReport.AppendLine("## Original treasure gates").AppendLine().AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
        // the full inventory (data\treasure-inventory.tsv)
        var sb = new StringBuilder("cardId\tname\ttype\tpool\tavailability\tplayable\trule\tgate\tneeds\tmage plain deck\treason\ttext\n");
        foreach (var t in manifest.Treasures.OrderBy(t => t.Availability).ThenBy(t => t.PoolKey).ThenBy(t => t.CardId, StringComparer.Ordinal))
        {
            var r = Judge(t.CardId, probe);
            var rule = TreasureEligibility.RuleFor(t.CardId);
            sb.Append(t.CardId).Append('\t').Append(t.Name).Append('\t').Append(t.TreasureType).Append('\t').Append(t.PoolKey).Append('\t').Append(t.Availability).Append('\t')
              .Append(registry.IsPlayable(t.CardId) ? "yes" : "no").Append('\t').Append(rule == null ? "AUTO" : "explicit").Append('\t').Append(r.Gate).Append('\t').Append(r.Needs)
              .Append('\t').Append(r.Blocked ? "BLOCKED" : "eligible " + N2(r.Weight)).Append('\t').Append((r.Reason ?? "").Replace('\t', ' ')).Append('\t')
              .Append(System.Text.RegularExpressions.Regex.Replace(t.Text ?? "", "\\s+", " ").Replace('\t', ' ')).Append('\n');
        }
        foreach (var d in CustomTreasures.Defs)
        {
            var rule = d.Host == null ? null : TreasureEligibility.RuleFor(d.Host);
            sb.Append(d.Host ?? "-").Append('\t').Append(d.Name).Append('\t').Append("Passive (custom ").Append(d.Design).Append(")\t").Append(d.Pool).Append('\t').Append(d.Status).Append('\t')
              .Append(d.Host != null && registry.IsPlayable(d.Host) ? "yes" : "no").Append('\t').Append("custom").Append('\t').Append(rule == null ? "-" : rule.Gate).Append('\t')
              .Append(rule == null ? "" : string.Join("|", rule.Needs.ToArray())).Append('\t').Append("-").Append('\t').Append((d.Question ?? "").Replace('\t', ' ')).Append('\t').Append(d.Text).Append('\n');
        }
        File.WriteAllText(Path.Combine(dataDir, "treasure-inventory.tsv"), sb.ToString());
    }

    static void EligOffers()
    {
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        int offers = 0, offered = 0, blockedOffered = 0;
        foreach (var cls in new[] { "MAGE", "WARRIOR", "PRIEST", "DEATHKNIGHT", "HUNTER" })
            for (int i = 0; i < 6; i++)
            {
                var run = EligRun(cls, pool.EligibleSingles(new[] { cls }).Where(c => !CardPool.UsesRunes(new[] { cls }) || c.Class == "NEUTRAL").OrderBy(c => c.Id).Skip(i * 7).Take(15).Select(c => c.Id));
                run.Seed = 300 + i;
                foreach (var kind in new[] { "Passive", "Active" })
                {
                    var o = gen.Treasures(run, kind, kind == "Passive" ? (i % 2 == 0 ? 1 : 5) : 2, 900 + i);
                    if (o == null) continue;
                    offers++; offered += o.Treasures.Count;
                    foreach (var t in o.Treasures) if (Judge(t, run).Blocked) blockedOffered++;
                    Check(!o.Treasures.Contains("PVPDR_GUEST_Diablot6s4"), "Black Soulstone offered");
                    Check(o.Treasures.Distinct().Count() == o.Treasures.Count, "duplicate treasure in an offer");
                }
            }
        Check(blockedOffered == 0, blockedOffered + " blocked treasures offered");
        Check(offers >= 40, "offers " + offers);
        overhaulReport.AppendLine("## Offers").AppendLine().AppendLine("- " + offers + " treasure offers (" + offered + " treasures) for 5 classes: 0 blocked treasures offered, no Black Soulstone, no duplicates").AppendLine();
    }

    static void CustomRegistry()
    {
        Check(DuelsTreasureHooks.Install026Error == null, "custom treasure hooks: " + DuelsTreasureHooks.Install026Error);
        var lines = new List<string>();
        foreach (var d in CustomTreasures.Defs)
        {
            if (d.Status != "implemented") { Check(d.Host == null || CustomTreasures.Pools.ContainsKey(d.Host) == false, d.Name + " registered while " + d.Status); continue; }
            var e = registry.Entry(d.Host);
            Check(e != null && e.Kind == "Passive", d.Name + ": no passive entry on " + d.Host);
            Check(e.CustomName == d.Name && e.CustomText.EndsWith(d.Text), d.Name + ": name/text not verbatim");
            Check(CustomTreasures.Pools[d.Host] == d.Pool, d.Name + ": pool");
            Check(manifest.Get(d.Host) == null || !manifest.IsFinalSeason(d.Host), d.Name + ": host " + d.Host + " is an offered original treasure");
            bool inPool = registry.TreasurePool(d.Pool).Contains(d.Host);
            Check(inPool, d.Name + " missing from " + d.Pool);
            lines.Add(d.Design + " " + d.Name + " | " + d.Pool + " | host " + d.Host + " | playable " + registry.IsPlayable(d.Host));
        }
        Check(CustomTreasures.Defs.Select(d => d.Host).Where(h => h != null).Distinct().Count() == CustomTreasures.Defs.Count(d => d.Host != null), "a host is used twice");
        // host safety: never a collectible card, an offered original treasure, or a playable hero's Hero Power / Signature Treasure
        var heroCards = new HashSet<string>(catalog.Heroes.Where(h => registry.IsPlayable(h.HeroCardId)).SelectMany(h => h.Powers.Concat(h.Treasures)));
        foreach (var d in CustomTreasures.Defs.Where(x => x.Host != null))
        {
            Card hc = null; try { hc = Cards.FromId(d.Host); } catch (Exception) { }
            Check(hc != null && !hc.Collectible, d.Name + ": host " + d.Host + " is missing or collectible");
            Check(!manifest.IsFinalSeason(d.Host), d.Name + ": host " + d.Host + " is an offered original treasure");
            Check(!heroCards.Contains(d.Host), d.Name + ": host " + d.Host + " belongs to a playable hero");
        }
        foreach (var d in CustomTreasures.Defs.Where(x => x.Status == "removed"))
            Check(d.Host == null && !CustomTreasures.Pools.Values.Any(v => false) && TreasureEligibility.RuleFor(d.Host ?? "-") == null, d.Name + ": removed treasure still has a host or rule");
        overhaulReport.AppendLine("## Custom treasures registered").AppendLine().AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
    }

    // ---- behaviour tests (one per implemented custom passive) ---------------------------------------------------------------

    static Game CG(string design) { var g = TG(); ApplyPassive(g, Host(design)); return g; }

    static string Find(Func<PoolCard, bool> f, string what)
    {
        var c = pool.All.Where(x => x.Implemented && x.Collectible && f(x)).OrderBy(x => (x.Text ?? "").Length).ThenBy(x => x.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(c != null, "no card for " + what);
        return c.Id;
    }

    /// <summary>Plays the first card of the list that the engine lets the player play without a target; answers choices.</summary>
    static IPlayable PlayAny(Game g, Controller p, IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            Mana(p, 10);
            var card = ToHand(p, id);
            var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && o.Target == null);
            if (option == null || !g.Process(option)) continue;
            AnswerAll(g);
            return card;
        }
        throw new Exception("none of the cards could be played");
    }

    /// <summary>The given cards that, played with no target in a fresh test game, really open a choice (a Discover can offer
    /// nothing when the match pool has no matching card).</summary>
    static IEnumerable<string> Discovering(IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            bool offers = false;
            try
            {
                var g = TG(); var p = g.Player1; Mana(p, 10);
                var card = ToHand(p, id);
                var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && o.Target == null);
                offers = option != null && g.Process(option) && g.GetPendingDecisions().Any(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
            }
            catch (Exception) { }
            if (offers) yield return id;
        }
    }

    static IEnumerable<string> Cards_(Func<PoolCard, bool> f)
    {
        return pool.All.Where(x => x.Implemented && x.Collectible && f(x)).OrderBy(x => (x.Text ?? "").Length).ThenBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Id).Take(25).ToList();
    }

    static readonly Dictionary<string, Action> CustomTests = new Dictionary<string, Action>
    {
        { "TLV-DUELS-PASSIVE-02", () => {   // Wisdom of the Ancients (compared with the same plays without the treasure)
            var ids = Cards_(c => c.Mechanics.Contains("chooseone") && c.Type == "MINION");
            Func<bool, int[]> run = with => {
                var g = with ? CG("TLV-DUELS-PASSIVE-02") : TG(); var p = g.Player1;
                var first = PlayAny(g, p, ids); int afterFirst = p.HandZone.Count;
                PlayAny(g, p, new[] { first.Card.Id }); return new[] { afterFirst, p.HandZone.Count };
            };
            var plain = run(false); var with2 = run(true);
            Check(with2[0] == plain[0] + 1, "first Choose One card: hand " + with2[0] + " vs " + plain[0] + " without the treasure");
            Check(with2[1] == plain[1] + 1, "second Choose One card drew again: " + with2[1] + " vs " + plain[1]); } },
        { "TLV-DUELS-PASSIVE-03", () => {   // Ysera's Blessing
            var g = CG("TLV-DUELS-PASSIVE-03"); var p = g.Player1;
            int before = SabberStoneCore.Actions.ImbueRules.Count(p);
            SabberStoneCore.Actions.ImbueRules.Imbue(p, p.Hero, 1);
            Check(SabberStoneCore.Actions.ImbueRules.Count(p) == before + 2, "first Imbue of the turn: " + before + " -> " + SabberStoneCore.Actions.ImbueRules.Count(p));
            SabberStoneCore.Actions.ImbueRules.Imbue(p, p.Hero, 1);
            Check(SabberStoneCore.Actions.ImbueRules.Count(p) == before + 3, "second Imbue of the turn was doubled too"); } },
        { "TLV-DUELS-PASSIVE-05", () => {   // Nature's Unity
            var g = CG("TLV-DUELS-PASSIVE-05"); var p = g.Player1; Refresh(g);
            Check(p.ChooseBoth, "Choose Both not active");
            Check(!TG().Player1.ChooseBoth, "test setup: Choose Both active without the treasure");
            EndTurn(g); EndTurn(g); Refresh(g);
            Check(p.ChooseBoth, "Choose Both lost after aura updates / turns"); } },
        { "TLV-DUELS-PASSIVE-07", () => {   // Primal Instinct
            var g = CG("TLV-DUELS-PASSIVE-07"); var p = g.Player1;
            ApplyPassive(g, Host("TLV-DUELS-PASSIVE-10"));   // forces a Kindred match so the clause runs
            var k = ToHand(p, Find(c => c.Mechanics.Contains("kindred"), "Kindred card"));
            Check(SabberStoneCore.Actions.KindredRules.BeginMatchedClause(k) == 2, "a matched Kindred clause does not run twice"); } },
        { "TLV-DUELS-PASSIVE-08", () => {   // Explorer's Compass
            var g = CG("TLV-DUELS-PASSIVE-08"); var p = g.Player1;
            var before = p.HandZone.ToList();
            PlayAny(g, p, Discovering(Cards_(c => c.Mechanics.Contains("discover") && c.Type == "SPELL")));
            var got = p.HandZone.Where(x => !before.Contains(x)).ToList();
            Check(got.Count >= 1, "nothing Discovered");
            Check(got.Any(x => x.Cost == Math.Max(0, x.Card.Cost - 1)) || got.Any(x => x.Card.Cost == 0), "the Discovered card does not cost (1) less: " + string.Join(",", got.Select(x => x.Card.Id + " " + x.Cost + "/" + x.Card.Cost).ToArray())); } },
        { "TLV-DUELS-PASSIVE-10", () => {   // Call of the Ancestors
            var g0 = TG(); var k0 = ToHand(g0.Player1, Find(c => c.Mechanics.Contains("kindred"), "Kindred card"));
            Check(!SabberStoneCore.Actions.KindredRules.Match(k0), "test setup: Kindred already matched without the treasure");
            var g = CG("TLV-DUELS-PASSIVE-10");
            var k = ToHand(g.Player1, k0.Card.Id);
            Check(SabberStoneCore.Actions.KindredRules.Match(k), "Kindred not activated by Call of the Ancestors"); } },
        { "TLV-DUELS-PASSIVE-11", () => {   // Two Paths
            var g = CG("TLV-DUELS-PASSIVE-11"); var p = g.Player1;
            int hand = p.HandZone.Count;
            PlayAny(g, p, Discovering(Cards_(c => c.Mechanics.Contains("discover") && c.Type == "SPELL" && (c.Text ?? "").IndexOf("Draw", StringComparison.OrdinalIgnoreCase) < 0)));
            Check(p.HandZone.Count >= hand + 2, "Discover gave " + (p.HandZone.Count - hand) + " cards (expected the pick + an unchosen option)"); } },
        { "TLV-DUELS-PASSIVE-14", () => {   // Chromie's Sands
            var g = CG("TLV-DUELS-PASSIVE-14"); var p = g.Player1;
            var r = ToHand(p, Find(c => c.Mechanics.Contains("rewind") && c.Cost >= 3, "Rewind card")); Refresh(g);
            Check(r.Cost == r.Card.Cost - 2, "Rewind card cost " + r.Cost + " (base " + r.Card.Cost + ")"); } },
        { "TLV-DUELS-PASSIVE-17", () => {   // Endless Retry
            var g = CG("TLV-DUELS-PASSIVE-17"); var p = g.Player1; Refresh(g);
            Check(p.AppliedEnchantments != null && p.AppliedEnchantments.Any(e => e.Card.Id == "END_036e"), "the keep-both-outcomes state (END_036e) is not on the player"); } },
        { "TLV-DUELS-PASSIVE-18", () => {   // Heroes of Every Era
            var g = CG("TLV-DUELS-PASSIVE-18"); var p = g.Player1;
            var f = ToHand(p, Find(c => c.Mechanics.Contains("fabled") && c.Id != "TIME_005" && c.Cost >= 2, "Fabled card")); Refresh(g);
            Check(f.Cost == f.Card.Cost - 2, "Fabled card cost " + f.Cost + " (base " + f.Card.Cost + ")");
            var comp = pool.FabledBundle(f.Card.Id).FirstOrDefault(id => { var c = Cards.FromId(id); return c != null && c.Cost >= 2; });
            if (comp != null) { var e = ToHand(p, comp); Refresh(g); Check(e.Cost == e.Card.Cost - 2, "companion cost " + e.Cost + " (base " + e.Card.Cost + ")"); } } },
        { "TLV-DUELS-PASSIVE-19", () => {   // Split Timeline
            var g = CG("TLV-DUELS-PASSIVE-19"); var p = g.Player1;
            var leg = (Minion)PlayAny(g, p, Cards_(c => c.IsLegendary && c.Type == "MINION" && c.Cost <= 8 && (c.Text ?? "").IndexOf("Battlecry", StringComparison.OrdinalIgnoreCase) < 0));
            var copy = p.BoardZone.FirstOrDefault(m => m != leg && m.Card.Id == leg.Card.Id);
            Check(copy != null && copy.AttackDamage == 1 && copy.Health == 1, "no 1/1 copy of " + leg.Card.Id); } },
        { "TLV-DUELS-PASSIVE-20", () => {   // Murozond's Paradox
            var g = CG("TLV-DUELS-PASSIVE-20"); var p = g.Player1;
            var played = PlayAny(g, p, Cards_(c => c.Type == "MINION" && c.Cost >= 3 && c.Cost <= 6 && string.IsNullOrEmpty(c.Text)));
            int hand = p.HandZone.Count;
            EndTurn(g);
            var copy = p.HandZone.LastOrDefault();
            Check(p.HandZone.Count == hand + 1 && copy != null && copy.Card.Id == played.Card.Id && copy.Cost == Math.Max(1, played.Card.Cost - 2),
                "end of turn copy: " + (copy == null ? "none" : copy.Card.Id + " cost " + copy.Cost)); } },
        { "TLV-DUELS-PASSIVE-21", () => {   // Omen of Ruin
            var g = CG("TLV-DUELS-PASSIVE-21"); var p = g.Player1;
            var before = p.BoardZone.ToList();
            PlayAny(g, p, Cards_(c => c.Mechanics.Contains("herald") && c.Type == "MINION"));
            var soldier = p.BoardZone.FirstOrDefault(m => !before.Contains(m) && SabberStoneCore.Actions.HeraldRules.IsSoldier(m.Card));
            Check(soldier != null, "no Soldier summoned");
            Check(soldier.AttackDamage == soldier.Card.ATK + 1 || soldier.AttackDamage > soldier.Card.ATK, "Soldier not buffed: " + soldier.AttackDamage + "/" + soldier.Health); } },
        { "TLV-DUELS-PASSIVE-23", () => {   // Scales of the Aspects
            var g = CG("TLV-DUELS-PASSIVE-23"); var p = g.Player1;
            var d1 = (Minion)PlayAny(g, p, Cards_(c => c.Type == "MINION" && c.Races.Contains("DRAGON") && c.Cost <= 6 && (c.Text ?? "").IndexOf("Battlecry", StringComparison.OrdinalIgnoreCase) < 0));
            Check(d1.AttackDamage == d1.Card.ATK + 2 && d1.BaseHealth == d1.Card.Health + 2, "first Dragon: " + d1.AttackDamage + "/" + d1.BaseHealth + " (base " + d1.Card.ATK + "/" + d1.Card.Health + ")");
            var d2 = (Minion)PlayAny(g, p, new[] { d1.Card.Id });
            Check(d2.AttackDamage == d2.Card.ATK, "second Dragon in the turn was buffed too"); } },
        { "TLV-DUELS-PASSIVE-24", () => {   // Echo of the Cataclysm
            var g = CG("TLV-DUELS-PASSIVE-24"); var p = g.Player1;
            var before = p.BoardZone.ToList();
            PlayAny(g, p, Cards_(c => c.Mechanics.Contains("herald") && c.Type == "MINION"));
            int soldiers = p.BoardZone.Count(m => !before.Contains(m) && SabberStoneCore.Actions.HeraldRules.IsSoldier(m.Card));
            Check(soldiers == 2, "Soldiers summoned: " + soldiers); } },
        { "TLV-DUELS-PASSIVE-26", () => {   // Unstoppable Colossi
            var g = CG("TLV-DUELS-PASSIVE-26"); var p = g.Player1;
            var body = (Minion)PlayAny(g, p, Cards_(c => c.Mechanics.Contains("colossal") && c.Type == "MINION"));
            Check(body.AttackDamage == body.Card.ATK + 2, "Colossal body not +2/+2: " + body.AttackDamage + " (base " + body.Card.ATK + ")");
            var legs = p.BoardZone.Where(m => m != body && SabberStoneCore.Actions.ColossalRules.BodyOf(m) == body).ToList();
            Check(legs.Count == 0 || legs.All(m => m.AttackDamage == m.Card.ATK + 2), "appendage not +2/+2"); } },
        { "TLV-DUELS-PASSIVE-27", () => {   // Hour of Cataclysm
            var g = CG("TLV-DUELS-PASSIVE-27"); var p = g.Player1;
            var before = p.BoardZone.ToList();
            var big = PlayAny(g, p, Cards_(c => c.Type == "MINION" && c.Cost >= 5 && string.IsNullOrEmpty(c.Text)));
            var dragon = p.BoardZone.FirstOrDefault(m => !before.Contains(m) && m != big && m.Card.IsRace(Race.DRAGON));
            Check(dragon != null && dragon.Card.Cost <= 5 && dragon[GameTag.RUSH] == 1, "no Rush Dragon (5) or less: " + (dragon == null ? "none" : dragon.Card.Id)); } },
        { "TLV-DUELS-PASSIVE-28", () => {   // Hidden Stash
            var g = CG("TLV-DUELS-PASSIVE-28"); var p = g.Player1;
            var card = (Playable)ToHand(p, Find(c => c.Mechanics.Contains("prepare"), "Prepare card"));
            int hand = p.HandZone.Count;
            PrepareNow(card);
            Check(p.HandZone.Count == hand + 1, "no draw on the first Prepare");
            var card2 = (Playable)ToHand(p, card.Card.Id); int hand2 = p.HandZone.Count;
            PrepareNow(card2);
            Check(p.HandZone.Count == hand2, "drew again on the second Prepare in the turn"); } },
        { "TLV-DUELS-PASSIVE-31", () => {   // Flawless Plan
            var g = CG("TLV-DUELS-PASSIVE-31"); var p = g.Player1;
            var card = (Playable)ToHand(p, Find(c => c.Mechanics.Contains("prepare") && c.Cost >= 5, "Prepare card costing 5+"));
            var g0 = TG(); var plain = (Playable)ToHand(g0.Player1, card.Card.Id); PrepareNow(plain);
            PrepareNow(card);
            Check(card.Cost == Math.Max(0, plain.Cost - 3), "Prepared cost " + card.Cost + " vs " + plain.Cost + " without the treasure"); } },
        { "TLV-DUELS-PASSIVE-34", () => {   // Escape of the Century
            var g = CG("TLV-DUELS-PASSIVE-34"); var p = g.Player1;
            var a = ToHand(p, Find(c => c.Type == "MINION" && c.Cost >= 7, "7+ minion")); var b = ToHand(p, Find(c => c.Type == "MINION" && c.Cost == 6, "6-cost minion"));
            p.BaseMana = 10; p.UsedMana = 7;   // 3 unspent
            int ca = a.Cost, cb = b.Cost;
            EndTurn(g);
            Check(a.Cost == ca - 3 && b.Cost == cb - 3, "costs " + ca + "->" + a.Cost + ", " + cb + "->" + b.Cost + " with 3 unspent Mana"); } },
        { "TLV-DUELS-PASSIVE-35", () => {   // Sculptor's Mark
            var g = CG("TLV-DUELS-PASSIVE-35"); var p = g.Player1;
            var id = Find(c => c.Type == "MINION" && string.IsNullOrEmpty(c.Text) && c.Cost <= 3, "vanilla minion");
            Mana(p, 10); var m = ToHand(p, id); m[SabberStoneCore.Actions.AssembleRules.FirstHalf] = 1;
            Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == m));
            Check(m[GameTag.RUSH] == 1, "the first Assembled minion has no Rush");
            var plain = PlayAny(g, p, new[] { id });
            Check(plain[GameTag.RUSH] == 0, "a non-Assembled minion got Rush"); } },
        { "TLV-DUELS-PASSIVE-36", () => {   // Whisper of the Void
            var g = CG("TLV-DUELS-PASSIVE-36"); var p = g.Player1;
            Check(CustomTreasures.TentacleToken != null, "no Tentacle token in the engine");
            var god = Board(p, "BE_009");
            var before = p.BoardZone.Count;
            bool used = SabberStoneCore.Actions.OldGodRules.Activate(p, god);
            AnswerAll(g);
            Check(!used || p.BoardZone.Any(x => x.Card.Id == CustomTreasures.TentacleToken && x.AttackDamage == 3 && x.Health == 3 && x[GameTag.TAUNT] == 1), "no 3/3 Taunt Tentacle after the ability (used " + used + ")");
            Check(used, "the Old God ability could not be used in the test"); } },
        { "TLV-DUELS-PASSIVE-37", () => {   // Reclaimed Materials
            var g = CG("TLV-DUELS-PASSIVE-37"); var p = g.Player1;
            var m = Board(p, Vanilla(2)); m[SabberStoneCore.Actions.AssembleRules.FirstHalf] = 1;
            int hand = p.HandZone.Count;
            m.Destroy(); g.DeathProcessingAndAuraUpdate();
            Check(p.HandZone.Count == hand + 1, "no draw when an Assembled minion died"); } },
        // ---- 0.26.1 --------------------------------------------------------------------------------------------------------
        { "TLV-DUELS-PASSIVE-00", () => {   // Whisper of the Nightmare
            var g = CG("TLV-DUELS-PASSIVE-00"); var p = g.Player1;
            var before = p.HandZone.ToList();
            PlayAny(g, p, Cards_(c => c.Mechanics.Contains("discover_minion") && (c.Text ?? "").IndexOf("Dark Gift", StringComparison.OrdinalIgnoreCase) < 0));
            var got = p.HandZone.Where(x => !before.Contains(x) && x is Minion).ToList();
            Check(got.Count >= 1, "no Discovered minion");
            var gifted = got.FirstOrDefault(SabberStoneCore.Model.DarkGifts.Has);
            Check(gifted != null, "the Discovered minion has no Dark Gift");
            CheckGiftStats(gifted, "Whisper of the Nightmare"); } },
        { "TLV-DUELS-PASSIVE-01", () => {   // World Tree Sprouts (compared with the same Imbue without the treasure)
            Func<bool, string> run = with => {
                var g = with ? CG("TLV-DUELS-PASSIVE-01") : TG(); var p = g.Player1;
                SabberStoneCore.Actions.ImbueRules.Imbue(p, p.Hero, 1); AnswerAll(g); Refresh(g);
                return DuelsTurnController.StateHash(g);
            };
            Check(run(true) != run(false), "the Hero Power was not used after the first Imbue"); } },
        { "TLV-DUELS-PASSIVE-04", () => {   // Contagious Nightmare
            var g = CG("TLV-DUELS-PASSIVE-04"); var p = g.Player1;
            Mana(p, 10);
            var m = ToHand(p, Vanilla(3));
            Check(SabberStoneCore.Model.DarkGifts.Give(m, p.Hero), "test setup: no Dark Gift for " + m.Card.Id);
            Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == m)); AnswerAll(g);
            var copy = p.BoardZone.FirstOrDefault(x => x != m && x.Card.Id == m.Card.Id);
            Check(copy != null, "no copy");
            Check(SabberStoneCore.Model.DarkGifts.Has(copy), "the copy has no active Dark Gift");
            var giftIds = SabberStoneCore.Model.DarkGifts.GiftsOf((IPlayable)m).Select(e => e.Card.Id).ToList();
            Check(SabberStoneCore.Model.DarkGifts.GiftsOf(copy).Select(e => e.Card.Id).SequenceEqual(giftIds), "the copy has other gifts than the original");
            // stats: 1/1 + what the gift gives (the original's gift bonus = its stats over its card's)
            int atkBonus = ((Minion)m).AttackDamage - m.Card.ATK, hpBonus = ((Minion)m).BaseHealth - m.Card.Health;
            Check(copy.AttackDamage == 1 + atkBonus && copy.BaseHealth == 1 + hpBonus, "copy " + copy.AttackDamage + "/" + copy.BaseHealth + ", expected 1/1 + gift " + atkBonus + "/" + hpBonus); } },
        { "TLV-DUELS-PASSIVE-06", () => {   // Eternal Emerald Nightmare: a real choice must be waiting (client report: it went straight to hand)
            var g = CG("TLV-DUELS-PASSIVE-06"); var p = g.Player1;
            var before = p.HandZone.ToList();
            EndTurn(g); EndTurn(g);
            Check(p.Choice != null && p.Choice.Choices.Count == 3, "no 3-option choice waiting at the start of the turn");
            var offers = p.Choice.Choices.Select(id => g.IdEntityDic[id]).ToList();
            Check(offers.All(o => o is Minion), "an offer is not a minion");
            Check(offers.Count(o => o[GameTag.DARK_GIFT_ENTITY] != 0) >= 1, "the offers show no Dark Gift (DARK_GIFT_ENTITY)");
            Check(p.HandZone.Count(x => !before.Contains(x)) <= 1, "a minion went to hand before the choice");   // the turn's draw only
            AnswerAll(g);
            var got = p.HandZone.Where(x => !before.Contains(x) && x is Minion && SabberStoneCore.Model.DarkGifts.Has(x)).ToList();
            Check(got.Count == 1 && got[0].Cost == Math.Max(0, got[0].Card.Cost - 1), "picked minion: " + got.Count + (got.Count == 1 ? " cost " + got[0].Cost + "/" + got[0].Card.Cost : ""));
            CheckGiftStats(got[0], "Eternal Emerald Nightmare"); } },
        { "TLV-DUELS-PASSIVE-09", () => {   // Pathfinder's Reward + quest completion through the engine (QuestRules.Advance)
            var g = CG("TLV-DUELS-PASSIVE-09"); var p = g.Player1;
            var quest = InstallQuest(g, p, c => c.Mechanics.Contains("quest_def"));
            int hand = p.HandZone.Count, deck = p.DeckZone.Count;
            SabberStoneCore.Actions.QuestRules.Advance(quest, 99); AnswerAll(g);
            Check(p.DeckZone.Count == deck - 2, "completing the Quest drew " + (deck - p.DeckZone.Count) + " cards (expected 2)");
            var drawn = p.HandZone.Skip(hand).Where(x => x.Card.Id == filler).ToList();
            Check(drawn.Count >= 2 && drawn.All(x => x.Cost == Math.Max(0, x.Card.Cost - 1)), "drawn cards do not cost (1) less"); } },
        { "TLV-DUELS-PASSIVE-12", () => {   // Greatest Discovery
            var g = CG("TLV-DUELS-PASSIVE-12"); var p = g.Player1;
            var quest = InstallQuest(g, p, c => c.Mechanics.Contains("quest_card"));
            SabberStoneCore.Model.QuestDefinition qd; SabberStoneCore.Model.QuestDefinition.TryGet(quest.Card.AssetId, out qd);
            SabberStoneCore.Actions.QuestRules.Advance(quest, 99); AnswerAll(g);
            var rewards = p.HandZone.Where(x => x.Card.Id == qd.RewardCardId).ToList();
            Check(rewards.Count == 2, "reward copies in hand: " + rewards.Count + " (expected the reward + its copy)");
            Check(rewards.Any(x => x.Cost == Math.Max(0, x.Card.Cost - 2)), "the copy does not cost (2) less"); } },
        { "TLV-DUELS-PASSIVE-13", () => {   // Heart of the Lost City
            var g = CG("TLV-DUELS-PASSIVE-13"); var p = g.Player1;
            Check(CustomTreasures.MapCards.Count >= 3, "Map cards found: " + CustomTreasures.MapCards.Count);
            var before = p.HandZone.ToList();
            EndTurn(g); EndTurn(g);
            var map = p.HandZone.FirstOrDefault(x => !before.Contains(x) && CustomTreasures.MapCards.Contains(x.Card.Id));
            Check(map != null && map.Cost == Math.Max(0, map.Card.Cost - 1), "no Map card costing (1) less at the start of the turn"); } },
        { "TLV-DUELS-PASSIVE-15", () => {   // Corrected Mistake
            var g = CG("TLV-DUELS-PASSIVE-15"); var p = g.Player1;
            var fabled = pool.All.Where(c => c.Mechanics.Contains("fabled") && c.Id != "TIME_005" && c.Implemented).OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => c.Id).ToList();
            Check(fabled.Count >= 2, "Fabled cards: " + fabled.Count);
            Create(p, fabled[1], p.DeckZone);
            PlayAny(g, p, new[] { fabled[0] });
            Check(p.HandZone.Any(x => x.Card.Id == fabled[1]), "no Fabled card drawn after playing one"); } },
        { "TLV-DUELS-PASSIVE-16", () => {   // Legends of the Past
            var g = CG("TLV-DUELS-PASSIVE-16"); var p = g.Player1;
            var id = Find(c => c.IsLegendary && c.Type == "MINION" && c.Cost >= 2 && c.Cost <= 7 && (c.Text ?? "").IndexOf("Battlecry", StringComparison.OrdinalIgnoreCase) < 0, "Legendary minion");
            var h = (Minion)ToHand(p, id); Refresh(g);
            Check(h.Cost == h.Card.Cost - 1 && h.AttackDamage == h.Card.ATK + 1, "in hand: cost " + h.Cost + " atk " + h.AttackDamage);
            var b = (Minion)PlayAny(g, p, new[] { id }); Refresh(g);
            Check(b.AttackDamage == b.Card.ATK + 1 && b.Health == b.Card.Health + 1, "on the board: " + b.AttackDamage + "/" + b.Health);
            var plain = (Minion)ToHand(p, Vanilla(3)); Refresh(g);
            Check(plain.Cost == plain.Card.Cost, "a non-Legendary minion is affected"); } },
        { "TLV-DUELS-PASSIVE-22", () => {   // Azeroth's Integrity: a drawn Shatter card is whole in hand (reassembled)
            var g = CG("TLV-DUELS-PASSIVE-22"); var p = g.Player1;
            var parent = ShatterParent();
            Create(p, parent.Id, p.DeckZone);
            SabberStoneCore.Actions.Generic.Draw(p, p.DeckZone[p.DeckZone.Count - 1]); Refresh(g);
            Check(p.HandZone.Count(x => x.Card.Id == parent.Id) == 1, "the drawn Shatter card is not whole in hand");
            Check(!p.HandZone.Any(x => x.Card.Id == parent.Shatter.FirstHalfId || x.Card.Id == parent.Shatter.SecondHalfId), "fragments left in hand");
            var g2 = TG(); var p2 = g2.Player1; Create(p2, parent.Id, p2.DeckZone);
            SabberStoneCore.Actions.Generic.Draw(p2, p2.DeckZone[p2.DeckZone.Count - 1]); Refresh(g2);
            Check(!p2.HandZone.Any(x => x.Card.Id == parent.Id), "test setup: without the treasure the card did not split"); } },
        { "TLV-DUELS-PASSIVE-25", () => {   // World Restoration
            var g = CG("TLV-DUELS-PASSIVE-25"); var p = g.Player1;
            var parent = ShatterParent();
            int before = p.HandZone.Count(x => x.Card.Id == parent.Id);
            ToHand(p, parent.Shatter.FirstHalfId); ToHand(p, parent.Shatter.SecondHalfId);
            SabberStoneCore.Actions.ShatterRules.StabilizeHand(p); Refresh(g);
            var combined = p.HandZone.Where(x => x.Card.Id == parent.Id).ToList();
            Check(combined.Count == before + 2, "combined cards in hand: " + combined.Count + " (expected the combined card + its copy)");
            Check(combined.Count(x => x.Cost == Math.Max(0, x.Card.Cost - 3)) == 2, "the combined card and its copy do not both cost (3) less: "
                + string.Join(",", combined.Select(x => x.Cost + "/" + x.Card.Cost).ToArray())); } },
        { "TLV-DUELS-PASSIVE-30", () => {   // Among the Enemy
            var g = CG("TLV-DUELS-PASSIVE-30"); var p = g.Player1; var o = g.Player2;
            var original = ToHand(o, Vanilla(2));
            var copy = EngineCopy(p, original);
            Check(copy != null && copy.NativeTags.ContainsKey(DuelsTreasureHooks.CopyOf), "the engine copy is not linked to the original");
            int oppHand = o.HandZone.Count;
            Mana(p, 10); Process(g, p.Options().OfType<PlayCardTask>().First(x => x.Source == copy));
            Check(o.HandZone.Count == oppHand - 1 && !o.HandZone.Contains(original), "the original stayed with the opponent");
            Check(p.HandZone.Any(x => x.Card.Id == original.Card.Id), "the stolen card is not in hand");
            var original2 = ToHand(o, Vanilla(2)); var copy2 = EngineCopy(p, original2);
            Mana(p, 10); Process(g, p.Options().OfType<PlayCardTask>().First(x => x.Source == copy2));
            Check(o.HandZone.Contains(original2), "stole twice in one turn"); } },
        { "TLV-DUELS-PASSIVE-32", () => {   // Double Agent
            var g = CG("TLV-DUELS-PASSIVE-32"); var p = g.Player1; var o = g.Player2;
            for (int i = 0; i < 2; i++)
            {
                var original = ToHand(o, Vanilla(2));
                var copy = EngineCopy(p, original);
                Mana(p, 10); Process(g, p.Options().OfType<PlayCardTask>().First(x => x.Source == copy));
                Check(!o.HandZone.Contains(original), "copy " + (i + 1) + ": the original stayed with the opponent");
            }
            var mine = ToHand(p, Vanilla(2)); int oppHand = o.HandZone.Count;
            Mana(p, 10); Process(g, p.Options().OfType<PlayCardTask>().First(x => x.Source == mine));
            Check(o.HandZone.Count == oppHand, "a card that is not a copy stole something"); } },
        { "TLV-DUELS-PASSIVE-38", () => {   // Double Incarnation
            var g = CG("TLV-DUELS-PASSIVE-38"); var p = g.Player1;
            var id = Vanilla(3);
            Mana(p, 10); var m = ToHand(p, id); m[SabberStoneCore.Actions.AssembleRules.FirstHalf] = 1;
            Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == m));
            Check(p.BoardZone.Count(x => x.Card.Id == id) == 2, "no copy of the Assembled minion");
            var plain = PlayAny(g, p, new[] { id });
            Check(p.BoardZone.Count(x => x.Card.Id == id) == 3, "a second copy (or one for a non-Assembled minion)"); } },
        { "TLV-DUELS-PASSIVE-39", () => {   // Inevitable Prophecy (compared with the same Old God ability without the treasure)
            Func<bool, string> run = with => {
                var g = with ? CG("TLV-DUELS-PASSIVE-39") : TG(); var p = g.Player1;
                var god = Board(p, "BE_784"); Board(g.Player2, Vanilla(3)); Board(g.Player2, Vanilla(2));
                Check(SabberStoneCore.Actions.OldGodRules.Activate(p, god), "the Old God ability could not be used");
                AnswerAll(g); Refresh(g);
                return DuelsTurnController.StateHash(g);
            };
            Check(run(true) != run(false), "the first Old God ability did not trigger twice"); } },
        { "TLV-DUELS-PASSIVE-40", () => {   // Perfect Mutation
            var g = CG("TLV-DUELS-PASSIVE-40"); var p = g.Player1;
            var before = p.HandZone.ToList();
            try { PlayAny(g, p, new[] { "BE_114" }); AnswerAll(g); }
            catch (Exception e) { throw new Exception("play: " + e.GetBaseException().GetType().Name + " " + e.GetBaseException().StackTrace + " | hook: " + DuelsTreasureHooks.AssembleError); }
            var assembled = p.HandZone.FirstOrDefault(x => !before.Contains(x) && x[SabberStoneCore.Actions.AssembleRules.FirstHalf] != 0);
            Check(assembled != null, "no Assembled card");
            Check(assembled[GameTag.RUSH] + assembled[GameTag.LIFESTEAL] + assembled[GameTag.DIVINE_SHIELD] >= 1, "no Rush / Lifesteal / Divine Shield bonus (Finish calls "
                + DuelsTreasureHooks.AssembleFinishCalls + ", seen " + DuelsTreasureHooks.AssembleSeen + ", depth " + DuelsTreasureHooks.AssembleDepthAtFinish + ", hook error " + DuelsTreasureHooks.Install026Error + ", assemble error " + DuelsTreasureHooks.AssembleError + ", card " + assembled.Card.Id + " base R/L/D " + assembled.Card[GameTag.RUSH] + assembled.Card[GameTag.LIFESTEAL] + assembled.Card[GameTag.DIVINE_SHIELD] + ")"); } },
        { "TLV-DUELS-PASSIVE-41", () => {   // Flesh Architect
            var g = CG("TLV-DUELS-PASSIVE-41"); var p = g.Player1;
            var before = p.HandZone.ToList();
            EndTurn(g); EndTurn(g); AnswerAll(g);
            var assembled = p.HandZone.FirstOrDefault(x => !before.Contains(x) && x[SabberStoneCore.Actions.AssembleRules.FirstHalf] != 0);
            Check(assembled != null, "no Assembled minion at the start of the turn");
            Check(assembled.Cost == Math.Max(0, assembled.Card.Cost - 2), "the Assembled minion does not cost (2) less: " + assembled.Cost + " / " + assembled.Card.Cost); } },
    };


    /// <summary>A Quest of the given kind installed for the player (played from hand), ready to be completed with QuestRules.Advance.</summary>
    static SabberStoneCore.Model.Entities.Spell InstallQuest(Game g, Controller p, Func<PoolCard, bool> kind)
    {
        foreach (var id in pool.All.Where(c => c.Implemented && c.Collectible && c.IsQuest && kind(c)).OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => c.Id))
        {
            Mana(p, 10);
            var card = ToHand(p, id);
            var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card);
            if (option == null || !g.Process(option)) continue;
            AnswerAll(g);
            var spell = p.SecretZone.ModernQuests.FirstOrDefault(q => q.Card.Id == id) as SabberStoneCore.Model.Entities.Spell;
            if (spell != null) return spell;
        }
        throw new Exception("no Quest could be installed");
    }

    /// <summary>A copy of 'original' put into the player's hand by the engine's own copy routine (Generic.Copy).</summary>
    static IPlayable EngineCopy(Controller p, IPlayable original)
    {
        Controller c = p; IEntity creator = p.Hero; IPlayable src = original;
        return SabberStoneCore.Actions.Generic.Copy(ref c, ref creator, ref src, SabberStoneCore.Enums.Zone.HAND);
    }

    /// <summary>Client report 2026-11-18: a Dark Gift was shown but its stats were missing. The gift texts' "+A/+H" must be on the minion.</summary>
    static void CheckGiftStats(IPlayable minion, string what)
    {
        int a = 0, h = 0;
        foreach (var e in SabberStoneCore.Model.DarkGifts.GiftsOf(minion))
        {
            var m = System.Text.RegularExpressions.Regex.Match(e.Card.Text ?? "", @"\+(\d+)/\+(\d+)");
            if (m.Success) { a += int.Parse(m.Groups[1].Value); h += int.Parse(m.Groups[2].Value); }
        }
        var mi = (Minion)minion;
        Check(mi.AttackDamage >= minion.Card.ATK + a && mi.BaseHealth >= minion.Card.Health + h,
            what + ": " + minion.Card.Id + " " + mi.AttackDamage + "/" + mi.BaseHealth + ", card " + minion.Card.ATK + "/" + minion.Card.Health + " + gifts " + a + "/" + h
            + " (" + string.Join(", ", SabberStoneCore.Model.DarkGifts.GiftsOf(minion).Select(e => e.Card.Id).ToArray()) + ")");
    }

    static SabberStoneCore.Model.Card ShatterParent()
    {
        var c = Cards.All.Where(x => x != null && x.Collectible && x.Implemented && x.Shatter != null && x.Shatter.ParentId == x.Id).OrderBy(x => x.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(c != null, "no Shatter card in the engine");
        return c;
    }

    // ---- real gameplay Prepare (PrepareCardTask from the player's options) -------------------------------------------------

    static Playable PrepareCardInHand(Game g, Controller p, int minCost)
    {
        // a card that can itself be Prepared (engine PREPARE tag), not one that grants Prepare to others
        var id = pool.All.Where(c => c.Implemented && c.Collectible && c.Mechanics.Contains("prepare") && c.Cost >= minCost && Cards.FromId(c.Id)[GameTag.PREPARE] > 0)
            .OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => c.Id).First();
        Mana(p, 10);
        return (Playable)ToHand(p, id);
    }

    static void PrepareByOption(Game g, Controller p, Playable card)
    {
        var task = p.Options().OfType<PrepareCardTask>().FirstOrDefault(t => t.Source == card);
        Check(task != null, "no Prepare option for " + card.Card.Id + " (PREPARE " + card[GameTag.PREPARE] + ")");
        Process(g, task);
    }

    static void PrepareGameplay()
    {
        // Hidden Stash: the first real Prepare of the turn draws a card
        var g = CG("TLV-DUELS-PASSIVE-28"); var p = g.Player1;
        var a = PrepareCardInHand(g, p, 2); int deck = p.DeckZone.Count;
        PrepareByOption(g, p, a);
        Check(p.DeckZone.Count == deck - 1, "Hidden Stash: no draw after a real Prepare");
        // Flawless Plan: a real Prepare costs (3) less than the same Prepare without the treasure
        var g0 = TG(); var p0 = g0.Player1; var plain = PrepareCardInHand(g0, p0, 4); PrepareByOption(g0, p0, plain);
        var g1 = CG("TLV-DUELS-PASSIVE-31"); var p1 = g1.Player1; var b = PrepareCardInHand(g1, p1, 4); PrepareByOption(g1, p1, b);
        Check(b.Cost == Math.Max(0, plain.Cost - 3), "Flawless Plan: prepared cost " + b.Cost + " vs " + plain.Cost + " without the treasure");
        overhaulReport.AppendLine("## Prepare through normal play").AppendLine().AppendLine("- " + a.Card.Id + " prepared from the player's options (PrepareCardTask): Hidden Stash drew 1; "
            + b.Card.Id + ": " + plain.Cost + " -> " + b.Cost + " with Flawless Plan").AppendLine();
    }

    /// <summary>0.26.4 client reports: Greatest Discovery's reward copy was in hand (engine) but not shown; the Underfel Rift
    /// (Escape the Underfel reward, an UNTOUCHABLE minion) was destroyed by board clears and transformed by Archmage Rafaam.</summary>
    static void QuestRewardCopy()
    {
        HistoryGames = true;
        try
        {
            var g = CG("TLV-DUELS-PASSIVE-12"); var p = g.Player1;
            var quest = InstallQuest(g, p, c => c.Id == "TLC_446");
            SabberStoneCore.Actions.QuestRules.Advance(quest, 99); AnswerAll(g);
            var rewards = p.HandZone.Where(x => x.Card.Id == "TLC_446t").ToList();
            Check(rewards.Count == 2, "Underfel reward cards in hand: " + rewards.Count + " (expected the reward + its copy)");
            Check(rewards.Count(x => x.Cost == Math.Max(0, x.Card.Cost - 2)) == 1, "exactly one reward should cost (2) less: " + string.Join(",", rewards.Select(x => x.Cost.ToString()).ToArray()));
            // both must be created the way the engine creates a quest reward: FULL_ENTITY already in HAND, with the quest as displayed creator
            foreach (var r in rewards)
            {
                var full = g.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>().LastOrDefault(e => e.Entity.Id == r.Id);
                Check(full != null, "reward " + r.Id + " has no FULL_ENTITY in the Power History");
                int zone; full.Entity.Tags.TryGetValue(GameTag.ZONE, out zone);
                int creator; full.Entity.Tags.TryGetValue(GameTag.DISPLAYED_CREATOR, out creator);
                Check(zone == (int)SabberStoneCore.Enums.Zone.HAND, "reward " + r.Id + " FULL_ENTITY zone " + zone + " (the client shows it only when it is created in HAND)");
                Check(creator == quest.Id, "reward " + r.Id + " displayed creator " + creator + ", expected the Quest " + quest.Id);
            }
            // the Rift from playing the copy
            var copy = rewards.First(x => x.Cost != x.Card.Cost || x.Card.Cost == 0);
            Mana(p, 10);
            var play = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == copy);
            Check(play != null && g.Process(play), "the reward copy cannot be played"); AnswerAll(g);
            var rift = p.BoardZone.FirstOrDefault(m => m.Card.Id == "TLC_446t1");
            Check(rift != null, "no Underfel Rift after playing the reward copy");
            Check(rift.Card.Untouchable, "TLC_446t1 is not UNTOUCHABLE in the engine card data");
            int riftId = rift.Id;
            Func<string, bool> alive = what => { var r2 = p.BoardZone.FirstOrDefault(m => m.Id == riftId); return r2 != null && r2.Card.Id == "TLC_446t1" && !r2.ToBeDestroyed; };
            // Archmage Rafaam: "Transform all minions that aren't Rafaam into 1/1 Sheep" (iterates the whole board)
            Play(g, p, "TIME_005t9", null); g.DeathProcessingAndAuraUpdate();
            Check(alive("Archmage"), "the Rift was transformed by Archmage Rafaam");
            // a targeted destroy / transform from another source (Hex-like) and a board clear
            TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DestroyTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g, p.Opponent, p.Opponent.Hero, rift);
            g.DeathProcessingAndAuraUpdate();
            Check(alive("destroy"), "the Rift was destroyed by an enemy effect");
            TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.TransformTask("hexfrog", SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g, p.Opponent, p.Opponent.Hero, rift);
            Check(alive("Hex"), "the Rift was transformed (Hex) by an enemy effect");
            rift.Destroy(); g.DeathProcessingAndAuraUpdate();
            Check(alive("direct"), "the Rift was destroyed by a direct Destroy() call (as card scripts that loop over the board)");
            Play(g, p, "EX1_312", null); g.DeathProcessingAndAuraUpdate();   // Twisting Nether
            Check(alive("Twisting Nether"), "the Rift was destroyed by Twisting Nether");
            // a minion's own effect on itself is still allowed (Sherazin-style self transform)
            var self = p.BoardZone.First(m => m.Id == riftId);
            TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.TransformTask("hexfrog", SabberStoneCore.Tasks.SimpleTasks.EntityType.SOURCE), g, p, self, null);
            Check(!alive("self"), "a self-transform of an UNTOUCHABLE minion was blocked (Sherazin / awaken effects need it)");
        }
        finally { HistoryGames = false; }
    }

    /// <summary>Every playable Discover card (no target needed), with Power History on: the picked card must reach the hand
    /// with Whisper's Dark Gift / Explorer's Compass discount. Returns the failures.</summary>
    static List<string> DiscoverSweep(string design, Func<PoolCard, bool> kind, Func<IPlayable, bool> applied, int limit)
    {
        var fails = new List<string>(); int tried = 0;
        foreach (var id in pool.All.Where(c => c.Implemented && c.Collectible && kind(c)).OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => c.Id))
        {
            if (tried >= limit) break;
            HistoryGames = true;
            try
            {
                var g = CG(design); var p = g.Player1;
                Mana(p, 10);
                var card = ToHand(p, id);
                var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && o.Target == null);
                if (option == null) continue;
                var before = new HashSet<int>(p.HandZone.Select(x => x.Id));
                if (!g.Process(option)) continue;
                bool asked = g.GetPendingDecisions().Any(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
                if (!asked) continue;
                AnswerAll(g);
                tried++;
                var got = p.HandZone.Where(x => !before.Contains(x.Id)).ToList();
                if (got.Count == 0) continue;   // the pick went elsewhere (cast / summon)
                if (!got.Any(applied)) fails.Add(id + " -> " + string.Join(",", got.Select(x => x.Card.Id + " " + x.Cost + "/" + x.Card.Cost).ToArray()));
            }
            catch (Exception e) { fails.Add(id + " threw " + e.GetBaseException().Message); }
            finally { HistoryGames = false; }
        }
        overhaulReport.AppendLine("Discover sweep " + design + ": " + tried + " cards, " + fails.Count + " failures").AppendLine();
        return fails;
    }

    static void WhisperSweep()
    {
        var f = DiscoverSweep("TLV-DUELS-PASSIVE-00", c => c.Mechanics.Contains("discover_minion") && (c.Text ?? "").IndexOf("Dark Gift", StringComparison.OrdinalIgnoreCase) < 0,
            x => !(x is Minion) || SabberStoneCore.Model.DarkGifts.Has(x), 400);
        Check(f.Count == 0, f.Count + " Discover cards lose Whisper's Dark Gift: " + string.Join(" | ", f.Take(15).ToArray()));
    }

    static void CompassSweep()
    {
        // Not a Discovered card in hand: Archaedas (BE_055) turns the pick into a weapon whose cost it SETS; Highborne Mentor
        // (TIME_704) gives a Pupil and stores the pick inside it (the spell never reaches the hand).
        var notInHand = new HashSet<string> { "BE_055", "TIME_704" };
        overhaulReport.AppendLine("Explorer's Compass sweep exclusions (the pick never reaches the hand as itself): " + string.Join(", ", notInHand.ToArray())).AppendLine();
        var f = DiscoverSweep("TLV-DUELS-PASSIVE-08", c => c.Mechanics.Contains("discover") && !notInHand.Contains(c.Id), x => x.Cost < x.Card.Cost || x.Card.Cost == 0, 400);
        Check(f.Count == 0, f.Count + " Discover cards lose Explorer's Compass discount: " + string.Join(" | ", f.Take(15).ToArray()));
    }

    static void ShatterPair()
    {
        var g = TG(); var p = g.Player1;
        ApplyPassive(g, Host("TLV-DUELS-PASSIVE-22")); ApplyPassive(g, Host("TLV-DUELS-PASSIVE-25"));
        var parent = ShatterParent();
        Create(p, parent.Id, p.DeckZone);
        SabberStoneCore.Actions.Generic.Draw(p, p.DeckZone[p.DeckZone.Count - 1]); Refresh(g);
        var whole = p.HandZone.Where(x => x.Card.Id == parent.Id).ToList();
        Check(whole.Count == 2, "expected the reassembled card and World Restoration's copy, got " + whole.Count);
        Check(whole.All(x => x.Cost == Math.Max(0, x.Card.Cost - 3)), "costs " + string.Join(",", whole.Select(x => x.Cost + "/" + x.Card.Cost).ToArray()) + " (expected both (3) less)");
        Check(!p.HandZone.Any(x => x.Card.Id == parent.Shatter.FirstHalfId || x.Card.Id == parent.Shatter.SecondHalfId), "fragments left in hand");
        overhaulReport.AppendLine("## Azeroth's Integrity + World Restoration").AppendLine().AppendLine("- drawing " + parent.Id + " (" + parent.Name + "): reassembled at once; both the card and its copy cost " + whole[0].Cost + " (base " + parent.Cost + ")").AppendLine();
    }

    static void TreasureOverlaps()
    {
        // Ysera's Blessing + World Tree Sprouts on one Imbue: no loop, the extra Imbue does not re-trigger either
        var g = TG(); var p = g.Player1;
        ApplyPassive(g, Host("TLV-DUELS-PASSIVE-03")); ApplyPassive(g, Host("TLV-DUELS-PASSIVE-01"));
        int before = SabberStoneCore.Actions.ImbueRules.Count(p);
        SabberStoneCore.Actions.ImbueRules.Imbue(p, p.Hero, 1); AnswerAll(g);
        Check(SabberStoneCore.Actions.ImbueRules.Count(p) == before + 2, "Imbue count " + (SabberStoneCore.Actions.ImbueRules.Count(p) - before));
        // Pathfinder's Reward + Greatest Discovery on one Quest
        var g2 = TG(); var p2 = g2.Player1;
        ApplyPassive(g2, Host("TLV-DUELS-PASSIVE-09")); ApplyPassive(g2, Host("TLV-DUELS-PASSIVE-12"));
        var quest = InstallQuest(g2, p2, c => c.Mechanics.Contains("quest_card"));
        int deck = p2.DeckZone.Count;
        SabberStoneCore.Actions.QuestRules.Advance(quest, 99); AnswerAll(g2);
        Check(p2.DeckZone.Count == deck - 2, "both Quest treasures: drew " + (deck - p2.DeckZone.Count));
        // Double Agent + Among the Enemy: one original is stolen once
        var g3 = TG(); var p3 = g3.Player1; var o3 = g3.Player2;
        ApplyPassive(g3, Host("TLV-DUELS-PASSIVE-30")); ApplyPassive(g3, Host("TLV-DUELS-PASSIVE-32"));
        var original = ToHand(o3, Vanilla(2)); var copy = EngineCopy(p3, original);
        int same = p3.HandZone.Count(x => x.Card.Id == original.Card.Id && x != copy);
        Mana(p3, 10); Process(g3, p3.Options().OfType<PlayCardTask>().First(x => x.Source == copy));
        Check(p3.HandZone.Count(x => x.Card.Id == original.Card.Id) == same + 1, "the original was stolen " + (p3.HandZone.Count(x => x.Card.Id == original.Card.Id) - same) + " times");
        // save/load: the custom passives of a run survive a save round trip
        var run = new DuelsRunState { RunId = "x", HeroClasses = new List<string> { "MAGE" } };
        run.PassiveTreasures.AddRange(CustomTreasures.Pools.Keys.Take(5));
        var back = MiniJson.ToObject<DuelsRunState>(MiniJson.Parse(MiniJson.Write(MiniJson.ToTree(run), false)));
        Check(back.PassiveTreasures.SequenceEqual(run.PassiveTreasures) && back.PassiveTreasures.All(id => registry.Entry(id) != null), "custom passives lost or unplayable after a save round trip");
        overhaulReport.AppendLine("## Overlaps and save").AppendLine().AppendLine("- Ysera's Blessing + World Tree Sprouts: one Imbue -> 2 Imbues, no loop; Pathfinder's Reward + Greatest Discovery on one Quest: 2 draws + reward copy; Among the Enemy + Double Agent: the original is stolen once; custom passives survive a save round trip").AppendLine();
    }

    /// <summary>The engine's Prepare step (PrepareRules.Prepare, internal) on a card, as a Prepare card's effect does.</summary>
    static void PrepareNow(Playable card)
    {
        var m = typeof(SabberStoneCore.Actions.PrepareRules).GetMethod("Prepare", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        Check(m != null, "PrepareRules.Prepare not found");
        m.Invoke(null, new object[] { card, 1 });
    }
}
