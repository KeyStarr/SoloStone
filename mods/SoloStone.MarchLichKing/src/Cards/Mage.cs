using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void Mage()
        {
            Printed("RLK_541"); // The additional cast is scheduled by the player-cast hook.
            Death("RLK_542", (g, c, s, t) =>
            {
                Effects.Give(c, "RLK_843", s);
                Effects.Give(c, "RLK_843", s);
            });
            Power("RLK_543").Aura = new Aura(AuraType.HAND, Effects.Stat("ReduceCost", 1))
            {
                Condition = new SelfCondition(p => Effects.School(p.Card, Effects.Arcane))
            };
            PlaySummon("RLK_544", "RLK_544t", 2);

            Play("RLK_545", (g, c, s, t) =>
            {
                var candidates = Effects.Pool(c, Effects.Spell, s);
                foreach (var item in c.HandZone.OfType<Spell>().ToArray())
                {
                    int initialCost = item.Cost;
                    var destination = Effects.Pick(g, candidates.Where(d => d.Cost == initialCost + 3));
                    if (destination == null) continue;
                    var replacement = Generic.ChangeEntityBlock(c, item, destination, true);
                    Effects.ChangeCost(replacement, initialCost, true);
                }
            });

            Func<Controller, IPlayable, Card[]> wisdom = (c, s) =>
                Effects.Offers(c, d => Effects.Spell(d) && d.Cost <= 3, s);
            Play("RLK_546", Decision("RLK_546", false, Offer(wisdom),
                Chosen((g, c, s, choice) =>
                {
                    var held = Effects.Receive(c, choice);
                    s[Mechanics.FirstWisdom] = held == null ? 0 : held.Id;
                }),
                Offer(wisdom),
                Chosen((g, c, s, choice) =>
                {
                    IPlayable first;
                    int firstId = s[Mechanics.FirstWisdom];
                    s[Mechanics.FirstWisdom] = 0;
                    var second = Effects.Receive(c, choice);
                    if (second == null || !g.IdEntityDic.TryGetValue(firstId, out first) || first.Zone != c.HandZone) return;
                    int firstCost = first.Card.Cost;
                    Effects.ChangeCost(first, second.Card.Cost, true);
                    Effects.ChangeCost(second, firstCost, true);
                })));

            Discover("RLK_547", true, (c, s) => Effects.Offers(c, Effects.Spell, s, false),
                (g, c, s, choice) => Effects.ChangeCost(Effects.Receive(c, choice), -1));
            Play("RLK_548", (g, c, s, t) => Effects.Give(c, "RLK_843", s));

            Play("RLK_803", (g, c, s, t) =>
            {
                if (c[Mechanics.RommathUsed] != 0) return;
                c[Mechanics.RommathUsed] = 1;
                var history = g.HistoryFacts.Query.Casts().Where(entry => entry.ControllerId == c.Id &&
                    entry.CasterKind == HistoryCastKind.Player && entry.Outcome == HistoryCastOutcome.Completed &&
                    entry.DefinitionKnown && !g.HistoryFacts.Query.StartedInDeck(entry.EntityId, c.Id))
                    .Select(entry => entry.Definition.Materialize()).ToArray();
                foreach (var spell in history)
                {
                    if (g.State == State.COMPLETE || g.Resolution.HasSuspendedEffect) break;
                    Effects.Cast(c, spell, s);
                }
            });

            Play("RLK_843", (g, c, s, t) => Deal(s, t, Effects.Manathirst(s) ? 3 : 2), Target);

            Play("NX2_001", (g, c, s, t) =>
            {
                var past = Effects.Pool(c, d => Effects.Spell(d) && d.Class != CardClass.NEUTRAL && CardClassRules.IsAllowedInDeck(d, CardClass.MAGE),
                    s, past: true);
                for (int i = 0; i < 2 && !c.HandZone.IsFull; i++) Effects.ChangeCost(Effects.Give(c, Effects.Pick(g, past), s), -2);
            });
            Printed("NX2_002"); // Uses the completed spell-cast event.
            Discover("NX2_003", true, (c, s) =>
                Conditions.SpellLastTurn(s)
                    ? Effects.Offers(c, d => Effects.Is(d, Race.ELEMENTAL), s) : new Card[0], IntoHand);
        }
    }
}
