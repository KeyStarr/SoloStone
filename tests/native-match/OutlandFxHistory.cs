using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void OutlandFxHistory()
    {
        var saved = NativeMatch.CardSubSpellPrefab;
        try
        {
            foreach (bool bot in new[] { false, true })
            foreach (var (card, drawn) in new[] { ("BT_117", false), ("BT_196", true), ("BT_196", false), ("BT_230", false) })
            foreach (bool available in new[] { true, false })
            {
                NativeMatch.CardSubSpellPrefab = (id, index) => available ? $"test-{id}-{index}" : null;
                var (match, capture) = AnimationMatch(botTurn: bot);
                var owner = match.Game.CurrentPlayer;
                owner.BaseMana = 10;
                owner.UsedMana = 0;
                foreach (var seat in new[] { owner, owner.Opponent })
                    foreach (var old in seat.BoardZone.ToArray())
                        seat.SetasideZone.Add(seat.BoardZone.Remove(old));
                var friend = EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.BoardZone);
                var enemy = EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_120"), zone: owner.Opponent.BoardZone);
                bool lurker = card == "BT_230";
                var survivor = lurker ? EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_182"), zone: owner.Opponent.BoardZone) : null;
                var source = EngineEntity.FromCard(owner, Cards.FromId(card), zone: drawn ? owner.DeckZone : owner.HandZone);
                if (drawn) Generic.Draw(owner, source);
                FlushFieldHistory(match);
                int cursor = capture.Packets.Count;
                bool blade = card == "BT_117";
                InvokeProcess(match, PlayCardTask.Any(owner, source, drawn || blade ? null : enemy));
                FlushFieldHistory(match);
                var history = History(capture, cursor);
                var effects = history.Where(r => r.HasSubSpellStart).Select(r => r.SubSpellStart).ToArray();
                var targets = blade ? Array.Empty<int>() : drawn ? new[] { friend.Id, enemy.Id } : new[] { enemy.Id };
                Check(history.Count(r => r.HasSubSpellEnd) == effects.Length, card + " balanced effects");
                if (lurker)
                {
                    Check(effects.Length == (available ? 4 : 0)
                        && effects.All(e => e.SourceEntityId == source.Id)
                        && (!available || (effects.Select(e => e.SpellPrefabGuid).SequenceEqual(
                            new[] { 0, 1, 1, 2 }.Select(i => $"test-{card}-{i}"))
                            && effects[0].TargetEntityIds.Count == 0 && effects[3].TargetEntityIds.Count == 0
                            && effects[1].TargetEntityIds.Single() == enemy.Id
                            && effects[2].TargetEntityIds.Single() == survivor.Id)), "Lurker stream follows each victim then stops");
                }
                else Check(effects.Length == (available ? blade ? 3 : 1 : 0)
                    && effects.All(e => e.SpellPrefabGuid == $"test-{card}-0"
                        && e.SourceEntityId == (blade ? owner.Hero.Id : source.Id)
                        && e.TargetEntityIds.SequenceEqual(targets)), card + " native sub-spell actor, targets and count");
                Check(enemy.Zone == owner.Opponent.GraveyardZone && (friend.Zone == owner.GraveyardZone) == drawn,
                    card + " resolves even without the installed effect");
                Check(!NativeAdmission.Validate(History(capture, 0)).Any(f => f.Rule == "R7"),
                    card + " preserves native drop prediction");
            }
        }
        finally { NativeMatch.CardSubSpellPrefab = saved; }
        Console.WriteLine("PASS Outland sub-spells: both seats, missing effects and native drop prediction");
    }
}
