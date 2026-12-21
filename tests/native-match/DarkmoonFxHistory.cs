using System.Linq;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void DarkmoonFxHistory()
    {
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            var owner = match.Game.CurrentPlayer;
            foreach (var old in owner.HandZone.ToArray())
                owner.SetasideZone.Add(owner.HandZone.Remove(old));
            var ids = new[] { "DMF_061", "DMF_248", "DMF_117" };
            var hand = ids.Select(id => EngineEntity.FromCard(owner, Cards.FromId(id), zone: owner.HandZone)).ToArray();
            var source = EngineEntity.FromCard(owner, Cards.FromId("CS2_187"), zone: owner.HandZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(owner, source));
            FlushFieldHistory(match);
            var history = History(capture, cursor);
            for (int i = 0; i < hand.Length; i++)
            {
                var name = ids[i] + "t";
                Check(owner.HandZone[i].Card.Id == name, "Corrupt in place " + name);
                var changes = history.Where(r => r.HasChangeEntity && r.ChangeEntity.Entity == hand[i].Id).ToArray();
                Check(bot ? changes.All(r => string.IsNullOrEmpty(r.ChangeEntity.Name))
                    : changes.Length == 1 && changes[0].ChangeEntity.Name == name, "Corrupt visibility " + name);
            }
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(p =>
                (System.Collections.Generic.IReadOnlyList<PegasusGame.PowerHistoryData>)p.List));
            Check(!faults.Any(), "Corrupt native admission " + string.Join(", ", faults));
        }
    }
}
