using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static bool HasOutcast(Card card) { return card[GameTag.OUTCAST] > 0; }

        private static void DemonHunter()
        {
            Play("RLK_206", (g, c, s, t) =>
            {
                var drawn = Effects.Draw(c);
                if (drawn != null && !Effects.Minion(drawn.Card))
                    Effects.Deal(s, Effects.Characters(c.Opponent).OrderBy(x => x.Health).FirstOrDefault(), 4, true);
            });
            Play("RLK_207", (g, c, s, t) =>
            {
                if (OutcastRules.PlayedFromEdge(s)) Buff(s, c.Hero, "RLK_207e");
            });
            Printed("RLK_207e");

            Play("RLK_208", (g, c, s, t) =>
            {
                Deal(s, t, 4);
                if (Conditions.NoDeckMinions(s)) Effects.Summon(c, "BT_036t", s, 4);
            }, Target);
            Play("RLK_209", (g, c, s, t) =>
            {
                if (Effects.Manathirst(s)) s[GameTag.LIFESTEAL] = 1;
                Effects.DealTo(s, Effects.Characters(c.Opponent), 1, true);
            });
            Printed("RLK_210"); // Routed through player-play completion, which also covers locations and replay effects.
            Play("RLK_211", (g, c, s, t) =>
                Effects.Summon(c, "RLK_211t", s, Conditions.NoDeckMinions(s) ? 4 : 2));
            Printed("RLK_211t");

            Trigger("RLK_212", TriggerType.TAKE_DAMAGE, TriggerSource.SELF, (g, c, s, t) =>
            {
                if (Effects.Live(s as Minion)) Effects.Deal(s, c.Opponent.Hero, Effects.EventNumber(g));
            });

            Adaptive("RLK_213", p => p.Game.HistoryFacts.Query.Plays()
                .Count(f => f.ControllerId == p.Controller.Id && f.DefinitionKnown && HasOutcast(f.Definition.Materialize())));

            var scythe = expansion.Edit("RLK_214");
            Printed("RLK_214");
            StartOfGameRules.Declare(scythe, source =>
            {
                Scythe.Consume(source);
            }, null, Scythe.Priority);
            Play("RLK_214t", Decision("RLK_214t", false, Mechanics.OfferEntities(s => Scythe.Souls(s.Controller)),
                Chosen((g, c, s, choice) =>
                {
                    var soul = Mechanics.Bound(choice);
                    if (soul == null) return;
                    PayloadRules.Remove(soul);      // Each consumed minion is Discovered once.
                    Effects.Receive(c, choice);
                })));

            Play("RLK_215", (g, c, s, t) =>
            {
                var pool = Effects.Pool(c, HasOutcast, s);
                var left = Effects.Give(c, Effects.Pick(g, pool), s);
                if (left != null)
                {
                    if (left.ZonePosition > 0) c.HandZone.Add(c.HandZone.Remove(left), 0);
                    Effects.ChangeCost(left, -2);
                }
                Effects.ChangeCost(Effects.Give(c, Effects.Pick(g, pool), s), -2);
            });

            Death("NX2_024", (g, c, s, t) => Effects.Deal(s, c.Hero, 4));
            Death("NX2_025", (g, c, s, t) =>
                Effects.Give(c, Effects.Pick(g, Effects.Pool(c, HasOutcast, s)), s));
            Play("NX2_026", (g, c, s, t) =>
            {
                if (!Conditions.ThreeSpellsHeld(s) || c.BoardZone.IsFull) return;
                var demon = Effects.Pick(g, c.DeckZone.OfType<Minion>()
                    .Where(m => m.Card.Id != s.Card.Id && Effects.Is(m.Card, Race.DEMON)));
                if (demon != null) Generic.SummonBlock(g, (Minion)c.DeckZone.Remove(demon), -1, s);
            });
        }
    }
}
