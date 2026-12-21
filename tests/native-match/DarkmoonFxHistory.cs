using System.Linq;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void DarkmoonFxHistory()
    {
        foreach (bool enemy in new[] { false, true })
        {
            var split = new[] { "DMF_254" };
            var empty = System.Array.Empty<string>();
            var (match, capture) = SogStart(enemy ? empty : split, enemy ? split : empty);
            SogComplete(match, capture);
            var sources = SogResolvedSources(match);
            Check(sources.Length == 1 && match.Game.IdEntityDic[sources[0]].Card.Id == "DMF_254",
                "Shattered C'Thun resolves after mulligan");
            SogAssertPresentation(match, capture, sources);
            capture.SerializeAll();
        }
        var forms = new (string Original, string Upgraded)[]
        {
            ("DMF_247", "DMF_247t"),
            ("DMF_248", "DMF_248t"),
            ("DMF_061", "DMF_061t"),
            ("DMF_730", "DMF_730t"),
            ("DMF_083", "DMF_083t"),
            ("DMF_090", "DMF_090t"),
            ("DMF_101", "DMF_101t"),
            ("DMF_105", "DMF_105t"),
            ("DMF_064", "DMF_064t"),
            ("DMF_244", "DMF_244t"),
            ("DMF_054", "DMF_054t"),
            ("DMF_184", "DMF_184t"),
            ("DMF_186", "DMF_186a"),
            ("DMF_517", "DMF_517a"),
            ("DMF_701", "DMF_701t"),
            ("DMF_703", "DMF_703t"),
            ("DMF_117", "DMF_117t"),
            ("DMF_118", "DMF_118t"),
            ("DMF_526", "DMF_526a"),
            ("DMF_073", "DMF_073t"),
            ("DMF_078", "DMF_078t"),
            ("DMF_080", "DMF_080t"),
            ("DMF_082", "DMF_082t"),
            ("DMF_124", "DMF_124t"),
            ("DMF_163", "DMF_163t"),
            ("DMF_174", "DMF_174t"),
            ("YOP_003", "YOP_003t"),
            ("YOP_011", "YOP_011t"),
            ("YOP_015", "YOP_015t"),
            ("YOP_025", "YOP_025t"),
            ("DMF_117t", "DMF_117t2"),
        };
        foreach (bool bot in new[] { false, true })
        for (int start = 0; start < forms.Length; start += 4)
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            var owner = match.Game.CurrentPlayer;
            foreach (var old in owner.HandZone.ToArray())
                owner.SetasideZone.Add(owner.HandZone.Remove(old));
            var group = forms.Skip(start).Take(4).ToArray();
            var hand = group.Select(pair => EngineEntity.FromCard(owner, Cards.FromId(pair.Original), zone: owner.HandZone)).ToArray();
            foreach (var held in hand.OfType<SabberStoneCore.Model.Entities.Minion>().Where(m => m.Card.Id == "DMF_248"))
            {
                held.AttackDamage = 6;
                held.BaseHealth = 5;
            }
            var source = EngineEntity.FromCard(owner, Cards.FromId("CORE_YOP_034"), zone: owner.HandZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(owner, source));
            FlushFieldHistory(match);
            var history = History(capture, cursor);
            for (int i = 0; i < hand.Length; i++)
            {
                var name = group[i].Upgraded;
                Check(owner.HandZone[i].Card.Id == name, "Corrupt in place " + name);
                var changes = history.Where(r => r.HasChangeEntity && r.ChangeEntity.Entity == hand[i].Id).ToArray();
                Check(bot ? changes.All(r => string.IsNullOrEmpty(r.ChangeEntity.Name))
                    : changes.Length == 1 && changes[0].ChangeEntity.Name == name, "Corrupt visibility " + name);
                if (!bot && name == "DMF_248t")
                {
                    var tags = changes.Single().ChangeEntity.Tags;
                    Check(TagValue(tags, SabberStoneCore.Enums.GameTag.ATK) == 6 &&
                        TagValue(tags, SabberStoneCore.Enums.GameTag.DURABILITY) == 5, "Felsteel preview includes hand buffs");
                }
            }
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(p =>
                (System.Collections.Generic.IReadOnlyList<PegasusGame.PowerHistoryData>)p.List));
            Check(!faults.Any(), "Corrupt native admission " + string.Join(", ", faults));
        }
    }
}
