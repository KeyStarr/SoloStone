using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void Warlock()
        {
            Play("RLK_531", (g, c, s, t) => Effects.Resurrect(c,
                Effects.Pick(g, Effects.FriendlyDeaths(c, d => Effects.Is(d.Definition.Materialize(), Race.UNDEAD))), s, Effects.Reborn));

            Printed("RLK_532"); // Handles the native discard event.
            Play("RLK_533", Decision("RLK_533", false,
                Effects.Task((g, c, s, t) =>
                {
                    for (int i = 0; i < 3 && g.State != State.COMPLETE; i++)
                    {
                        var draw = Effects.Draw(c);
                        s[(GameTag)((int)Mechanics.ScourgeDraw1 + i)] = draw != null && draw.Zone == c.HandZone ? draw.Id : 0;
                    }
                }),
                // One option per drawn entity: equal cards stay separate options.
                Mechanics.OfferEntities(Mechanics.SuppliesDrawn),
                Chosen((g, c, s, choice) =>
                {
                    var discard = Mechanics.Bound(choice);
                    if (discard != null && discard.Zone == c.HandZone) Generic.DiscardBlock(c, discard);
                })));

            Play("RLK_534", (g, c, s, t) => Mechanics.SoulBarrage(s));
            Play("RLK_535", (g, c, s, t) =>
            {
                foreach (var discard in Effects.Sample(g, c.HandZone.Cast<IPlayable>(), 2))
                    if (discard.Zone == c.HandZone) Generic.DiscardBlock(c, discard);
            });

            Play("RLK_536", (g, c, s, t) =>
            {
                var victim = t as Minion;
                if (!Effects.Live(victim)) return;
                Effects.Run(new ActivateDeathrattleTask(EntityType.TARGET), c, s, victim);
                if (Effects.Live(victim)) victim.Destroy();
            }, Target, MinionTarget, Friendly);

            Play("RLK_537", (g, c, s, t) =>
            {
                var victim = t as Minion;
                if (!Effects.Live(victim)) return;
                var undead = Effects.Pick(g, c.HandZone.OfType<Minion>().Where(m => Effects.Is(m.Card, Race.UNDEAD)));
                if (undead != null)
                {
                    Buff(s, undead, "RLK_537e");
                    Effects.Stats(undead, victim.AttackDamage, victim.Health);
                }
                victim.Destroy();
            }, Target, MinionTarget);
            Printed("RLK_537e");

            Trigger("RLK_538", TriggerType.DEATH, TriggerSource.MINIONS_EXCEPT_SELF, (g, c, s, t) =>
            {
                var donor = (Effects.Event(g, "EventSource") ?? t) as Minion;
                if (donor != null && donor != s) Devourer.Gain(s, donor);
            });
            Printed("RLK_538e");
            Trigger("RLK_539", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => Effects.Deal(s, c.Opponent.Hero, 6));

            int slimeKey = expansion.Edit("RLK_540").AssetId;
            Play("RLK_540", (g, c, s, t) =>
            {
                var undead = Effects.Pick(g, c.HandZone.OfType<Minion>().Where(m => Effects.Is(m.Card, Race.UNDEAD)));
                if (undead == null) return;
                var stored = PayloadRules.Store(s, slimeKey, undead, PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowAll);
                var actor = Effects.Attach(s, s, "RLK_540e");
                if (actor != null) actor[GameTag.TAG_SCRIPT_DATA_NUM_1] = stored.Id;    // "Discarded {0}" reads an entity id.
                Generic.DiscardBlock(c, undead);
            });
            Printed("RLK_540e");
            // The key is the Slime's own, not the holder's: a copied Deathrattle runs on another minion.
            Death("RLK_540", (g, c, s, t) =>
            {
                foreach (var undead in PayloadRules.Entries(s, slimeKey))
                    Effects.CopyTo(c, s, undead, Zone.PLAY);
            });

            Play("NX2_016", (g, c, s, t) =>
            {
                foreach (var minion in Effects.Board(c).Where(m => Effects.Is(m.Card, Race.DEMON) || Effects.Is(m.Card, Race.MURLOC)))
                    Buff(s, minion, "NX2_016e");
            });
            DeathSummon("NX2_016e", "NX2_016t");

            Play("NX2_017", (g, c, s, t) =>
            {
                Effects.DealTo(s, Effects.Board(c).Concat(Effects.Board(c.Opponent)), Conditions.HasDiscarded(s) ? 3 : 2, true);
            });

            Discover("NX2_044", true, (c, s) => Mechanics.PeddlerOffers(s), (g, c, s, choice) =>
            {
                Mechanics.QueuePeddlerGuess(s, choice.Card);
                Effects.Receive(c, choice);
            });
        }
    }
}
