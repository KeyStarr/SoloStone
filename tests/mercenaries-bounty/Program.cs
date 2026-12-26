using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using SoloStone.Mercenaries.Content;
using SoloStone.Mercenaries.Bounty;

int checks = 0;
void Check(bool ok, string description)
{
    checks++;
    if (!ok) throw new Exception(description);
}
void Reject(Action call, string description)
{
    try { call(); }
    catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { checks++; return; }
    throw new Exception(description);
}
string Describe(IReadOnlyList<RouteNode> nodes) =>
    string.Join(";", nodes.Select(n => $"{n.Id}:{n.Row}:{n.Kind}:{n.EncounterId}:{string.Join(",", n.Children)}"));

var normal = new[] { 101, 102, 103, 104 };
var elite = new[] { 201, 202, 203 };
for (int seed = -50; seed < 50; seed++)
{
    var map = BountyMap.Generate(seed, 6, normal, elite, 301);
    var shuffled = BountyMap.Generate(seed, 6, normal.Reverse().ToArray(), elite.Reverse().ToArray(), 301);
    Check(Describe(map) == Describe(shuffled), "route deterministic, input order independent");
    Check(map.Count(n => n.Kind == RouteKind.Boss) == 1 && map.Last().EncounterId == 301 && map.Last().Children.Count == 0, "one boss");
    Check(map.Where(n => n.Row < 2).Count() == 2 && map.Where(n => n.Row >= 2 && n.Row < 6).GroupBy(n => n.Row).All(r => r.Count() == 2), "branch pattern");
    foreach (var node in map.Where(n => n.Kind != RouteKind.Boss))
    {
        var children = node.Children.Select(id => map.Single(x => x.Id == id)).ToArray();
        Check(children.All(c => c.Row == node.Row + 1 && c.EncounterId != node.EncounterId), "adjacent nodes distinct and forward");
        Check(children.Any(c => c.Kind != RouteKind.Elite), "normal path always remains");
    }
    var reachable = new HashSet<int> { map[0].Id };
    foreach (var node in map)
        if (reachable.Contains(node.Id)) foreach (int child in node.Children) reachable.Add(child);
    Check(reachable.Count == map.Count, "all nodes reachable");
}
Check(Describe(BountyMap.Generate(0, 6, normal, elite, 301)) != Describe(BountyMap.Generate(1, 6, normal, elite, 301)), "seed variation");
Check(BountyMap.Generate(1, 4, normal, new int[0], 301).All(n => n.Kind != RouteKind.Elite), "no unsupported elite");
Reject(() => BountyMap.Generate(0, 0, normal, elite, 301), "bad row count");
Reject(() => BountyMap.Generate(0, 4, new[] { 101 }, elite, 301), "adjacent normal impossible");
Reject(() => BountyMap.Generate(0, 4, normal, new[] { 201 }, 301), "adjacent elite impossible");
Reject(() => BountyMap.Generate(0, 4, normal, new[] { 101, 201 }, 301), "ambiguous encounter kind");
Reject(() => BountyMap.Generate(0, 4, normal, elite, 101), "boss identity conflict");
Reject(() => BountyMap.Generate(0, 4, new[] { 101, 101 }, elite, 301), "duplicate encounter");

var treasures = new[] {
    new TreasureDefinition(41, 5, new int[0]),
    new TreasureDefinition(42, 2, new[] { 1 }),
    new TreasureDefinition(43, 1, new[] { 2 }),
    new TreasureDefinition(44, 4, new[] { 1, 2 }),
    new TreasureDefinition(45, 3, new int[0])
};
var offer = TreasureChoices.Offer(1, 30, true, 17, treasures, new TreasureChoice(41, 3));
Check(offer.Count == 3 && offer.Select(x => x.Id).Distinct().Count() == 3, "three unique choices");
Check(offer[0].Id == 41 && offer[0].Rank == 5 && offer.All(x => x.Id != 43), "held upgrade and eligibility");
Check(TreasureChoices.Select(offer, 41, 5).Rank == 5, "select exact option");
Reject(() => TreasureChoices.Select(offer, 41, 4), "cannot choose wrong rank");
Reject(() => TreasureChoices.Select(offer, 43, 1), "cannot inject unavailable treasure");
Check(TreasureChoices.Offer(1, 1, false, 0, treasures, new TreasureChoice(41, 5)).All(x => x.Id != 41), "max-rank treasure not reoffered");
Check(TreasureChoices.Offer(2, 1, false, 0, new[] { treasures[1] }).Count == 0, "sparse pool no fabricated fallback");
Check(TreasureChoices.Offer(1, 1, false, 0, new[] { treasures[1] }).Count == 1, "one eligible treasure");
Check(TreasureChoices.RankFor(30, true, 1) == 1 && TreasureChoices.RankFor(9, false, 5) == 1 && TreasureChoices.RankFor(10, false, 5) == 2, "rank bands bounded");
Reject(() => TreasureChoices.Offer(2, 1, false, 0, treasures, new TreasureChoice(42, 1)), "unadmitted held treasure");
Reject(() => new TreasureDefinition(1, 0, new int[0]), "unsupported rank");
Reject(() => TreasureChoices.Offer(2, 1, false, 0, new[] { treasures[0], treasures[0] }), "duplicate admitted treasure");
Reject(() => TreasureChoices.Select(new[] { new TreasureChoice(1, 1), new TreasureChoice(1, 2) }, 1, 1), "malformed offer");

var task = new CampfireTask(1, CampfireObjective.BountyClear, 2, bountyId: 5, requiredPartyMember: 2);
var p = CampfireProgress.Start(task);
var ev = new CampfireEvent("clear:a", CampfireObjective.BountyClear, 1, 5, new[] { 1, 2 });
p = CampfireTasks.Apply(task, p, ev);
Check(p.Progress == 1 && p.Receipts.Count == 1, "matching clear advances");
Check(ReferenceEquals(p, CampfireTasks.Apply(task, p, ev)), "duplicate receipt no progress");
Check(ReferenceEquals(p, CampfireTasks.Apply(task, p, new CampfireEvent("debug:a", CampfireObjective.BountyClear, 1, 5, new[] { 1, 2 }, debugTainted:true))), "debug no progress");
Check(ReferenceEquals(p, CampfireTasks.Apply(task, p, new CampfireEvent("clear:b", CampfireObjective.BountyClear, 1, 6, new[] { 1, 2 }))), "wrong bounty ignored");
Check(ReferenceEquals(p, CampfireTasks.Apply(task, p, new CampfireEvent("clear:c", CampfireObjective.BountyClear, 1, 5, new[] { 1, 3 }))), "wrong party ignored");
Reject(() => CampfireTasks.Claim(task,p), "early claim rejected");
p = CampfireTasks.Apply(task, p, new CampfireEvent("clear:d", CampfireObjective.BountyClear, 1, 5, new[] { 1, 2 }));
Check(p.Progress == 2 && p.Receipts.Count == 2, "task completion");
p = CampfireTasks.Claim(task, p);
Check(p.Claimed, "claim transition");
Reject(() => CampfireTasks.Claim(task, p), "duplicate claim rejected");
Check(ReferenceEquals(p, CampfireTasks.Apply(task, p, new CampfireEvent("clear:e", CampfireObjective.BountyClear, 1, 5, new[] { 1, 2 }))), "claimed task stable");
var ability = new CampfireTask(2, CampfireObjective.AbilityUse, 3, actorId: 1, abilityId: 20);
var ap = CampfireProgress.Start(ability);
Check(ReferenceEquals(ap, CampfireTasks.Apply(ability, ap, new CampfireEvent("cast:1", CampfireObjective.AbilityUse, 1, 5, new[] { 1, 2 }, 2, 20))), "wrong actor ignored");
Check(ReferenceEquals(ap, CampfireTasks.Apply(ability, ap, new CampfireEvent("cast:2", CampfireObjective.AbilityUse, 1, 5, new[] { 1, 2 }, 1, 21))), "wrong ability ignored");
ap = CampfireTasks.Apply(ability, ap, new CampfireEvent("cast:3", CampfireObjective.AbilityUse, 1, 5, new[] { 1, 2 }, 1, 20));
Check(ap.Progress == 1, "ability objective");
var damage = new CampfireTask(3, CampfireObjective.DamageDealt, 15, actorId: 2);
var dp = CampfireTasks.Apply(damage, CampfireProgress.Start(damage), new CampfireEvent("damage:1", CampfireObjective.DamageDealt, int.MaxValue, 5, new[] { 1, 2 }, 2));
Check(dp.Progress == 15, "quota clamp without overflow");
Reject(() => new CampfireTask(1, (CampfireObjective)1000, 1), "unsupported task kind");
Reject(() => new CampfireTask(1, CampfireObjective.BountyClear, 1, actorId: 2), "unsupported task filter");
Reject(() => new CampfireEvent("bad", CampfireObjective.AbilityUse, 1, 5, new[] { 1, 2 }, 3, 20), "enemy cast rejected");

long now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc).Ticks;
long hour = TimeSpan.TicksPerHour;
Check(TrainingGrounds.AccruedXp(now - hour / 2, now, 100, 300) == 50, "fractional hour XP");
Check(TrainingGrounds.AccruedXp(now - hour * 20, now, 100, 300) == 300, "session cap");
Check(TrainingGrounds.AccruedXp(now + hour, now, 100, 300) == 0, "future start no XP");
Check(TrainingGrounds.AccruedXp(0, now, 100, 300) == 0, "inactive training no XP");
long accelerated = TrainingGrounds.Accelerate(now-hour, now, 100, 300, hour*100, false);
Check(accelerated == now-hour*3 && TrainingGrounds.AccruedXp(accelerated, now, 100,300) == 300, "bonus cap");
Check(TrainingGrounds.Accelerate(now-hour, now, 100, 300, hour*100, true) == now-hour, "debug bonus blocked");
Check(TrainingGrounds.Accelerate(now-hour*5, now, 100, 300, hour, false) == now-hour*5, "full training remains full");
Check(TrainingGrounds.Accelerate(0, now, 100, 300, hour, false) == 0, "empty training remains empty");
Check(TrainingGrounds.Accelerate(now+hour, now, 100, 300, hour, false) == now+hour, "clock rollback grants no bonus");
Reject(() => TrainingGrounds.AccruedXp(now, now, 0, 300), "unknown training rate rejected");
Reject(() => TrainingGrounds.Accelerate(now-hour, now, 100,300,-1,false), "negative bonus rejected");
var arrivals = DailyCampfire.Generate(new DateTime(2026,1,1), 10, 4, new[] { 1, 2, 3 }, new[] { 8, 9 });
Check(arrivals.Count == 3 && arrivals.Select(v => v.VisitorMercenaryId).Distinct().Count() == 3,
    "daily visitors never duplicate and sparse pool is bounded");
Check(arrivals.All(v => v.VisitorMercenaryId != v.RequiredMercenaryId && new[] { 8,9 }.Contains(v.BountyId)
    && v.DayKey == 20260101), "daily visitors choose eligible party and bounty");
var repeated = DailyCampfire.Generate(new DateTime(2026,1,1,17,0,0), 10, 4, new[] { 3, 1, 2 }, new[] { 9,8 });
Check(arrivals.Select(v => (v.Slot,v.VisitorMercenaryId,v.RequiredMercenaryId,v.BountyId))
    .SequenceEqual(repeated.Select(v => (v.Slot,v.VisitorMercenaryId,v.RequiredMercenaryId,v.BountyId))),
    "same day stable, pool order irrelevant");
Check(DailyCampfire.Generate(new DateTime(2026,1,2),10,4,new[] { 1 },new[] { 8 }).Count == 0,
    "no daily quest if only one owned mercenary");
Check(DailyCampfire.Generate(new DateTime(2026,1,2),10,4,new[] { 1,2 },new int[0]).Count == 0,
    "no daily quest if no accessible bounties");
Reject(() => DailyCampfire.Generate(new DateTime(2026,1,1),10,4,new[] { 1,1 },new[] { 8 }), "duplicate daily pool rejected");

// Only synthetic content is admitted for the test entry; production refuses it.
const string row = " origin=\"Synthetic\" fidelity=\"Implemented\" review=\"fixture-review\"";
string xml = "<mercenaries schema=\"1\">"
    + $"<unit id=\"1\"{row} role=\"Fighter\" collectible=\"true\" starter=\"true\" attack=\"4\" health=\"20\" craftCost=\"100\"><ability ref=\"1\"/></unit>"
    + $"<ability id=\"1\"{row} owner=\"1\" effect=\"hit\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"4\" cooldown=\"0\" amount=\"3\" secondary=\"0\"/></ability>"
    + $"<unit id=\"2\"{row} role=\"Neutral\" collectible=\"false\" starter=\"false\" attack=\"4\" health=\"20\" craftCost=\"0\"><ability ref=\"2\"/></unit>"
    + $"<ability id=\"2\"{row} owner=\"2\" effect=\"hit\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"4\" cooldown=\"0\" amount=\"3\" secondary=\"0\"/></ability>"
    + $"<encounter id=\"1\"{row} boss=\"false\"><unit ref=\"2\"/></encounter>"
    + $"<encounter id=\"2\"{row} boss=\"false\"><unit ref=\"2\"/></encounter>"
    + $"<encounter id=\"3\"{row} boss=\"true\"><unit ref=\"2\"/></encounter>"
    + $"<treasure id=\"1\"{row} effect=\"boost\"/>"
    + $"<bounty id=\"1\"{row} heroic=\"false\"><encounter ref=\"1\"/><encounter ref=\"2\"/><encounter ref=\"3\"/><treasure ref=\"1\"/></bounty>"
    + "</mercenaries>";
using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
var catalog = MercenariesContentCatalog.Read(stream);
var production = MercenariesContentAdmission.Evaluate(catalog, _ => true, (_,_) => true);
Reject(() => AdmittedBounty.Generate(production, 1, 1, 3, new[] { 1, 2 }, new int[0]), "production rejects synthetic maps");
var admission = MercenariesContentAdmission.EvaluateSyntheticForTests(catalog, _ => true, (_,_) => true);
Check(AdmittedBounty.Generate(admission, 1, 1, 3, new[] { 1, 2 }, new int[0]).Last().EncounterId == 3, "adapter uses admitted boss");
Reject(() => AdmittedBounty.Generate(admission, 1, 1, 3, new[] { 1, 2, 999 }, new int[0]), "adapter rejects foreign encounter");
Reject(() => AdmittedBounty.Generate(admission, 1, 1, 3, new[] { 1 }, new int[0]), "adapter rejects incomplete partition");
var layout = new[] { new TreasureDefinition(1, 3, new int[0]) };
Check(AdmittedBounty.Offer(admission, 1, 1, 20, false, 4, layout).Single().Rank == 3, "adapter emits admitted treasure");
Reject(() => AdmittedBounty.Offer(admission, 1, 1, 20, false, 4, new TreasureDefinition[0]), "adapter rejects incomplete treasure layout");
Reject(() => AdmittedBounty.Offer(admission, 1, 2, 20, false, 4, layout), "adapter rejects non-collectible recipient");
Reject(() => AdmittedBounty.Offer(admission, 1, 1, 20, false, 4, new[] { new TreasureDefinition(1, 3, new[] { 999 }) }), "adapter rejects unadmitted eligibility");
var blocked = MercenariesContentAdmission.EvaluateSyntheticForTests(catalog, _ => true, (kind,_) => kind != MercenariesContentKind.Treasure);
Reject(() => AdmittedBounty.Generate(blocked, 1, 1, 3, new[] { 1, 2 }, new int[0]), "unsupported treasure blocks bounty");

Console.WriteLine($"PASS Mercenaries bounty, treasure, Campfire and Training Grounds: {checks} checks");
