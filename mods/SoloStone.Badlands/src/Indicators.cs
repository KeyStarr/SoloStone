using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.Badlands
{
    /// <summary>
    /// Hand-card state the client renders but the engine never sends on its own:
    /// * POWERED_UP (386): the client's "powered up" actor state (Card.DoOptionHighlight → ActorStateType 16) for a playable
    ///   card whose condition is met right now (retail sends it for Quickdraw, Finale, "if you're holding…", Highlander, …).
    /// * TAG_SCRIPT_DATA_NUM_1 (2): the number the client's SCRIPT_DATA_NUM_1 text builder writes over "@"
    ///   (Overflow Surger copies, Skarr damage).
    /// * CURRENT/MAX_EXCAVATE_TIER (3249/3326) for the Excavate tooltip.
    /// Every value is computed from the same engine rule the card's effect uses. Called before each NativeMatch history
    /// flush and on every options refresh; only changed values are written (one TAG_CHANGE each).
    /// </summary>
    public static class Indicators
    {
        public const GameTag PoweredUp = GameTag.POWERED_UP;
        public const GameTag ScriptData1 = GameTag.TAG_SCRIPT_DATA_NUM_1;

        private static readonly HashSet<string> ExcavatedTwice = new HashSet<string>(StringComparer.Ordinal)
            { "DEEP_007", "WW_356", "WW_413", "WW_432", "WW_437", "WW_349" };
        private static readonly HashSet<string> NoDuplicates = new HashSet<string>(StringComparer.Ordinal)
            { "DEEP_020", "DEEP_037", "WW_010", "WW_337", "WW_0700", "WW_392", "WW_401", "WW_815", "WW_824" };
        private static readonly HashSet<string> HoldingDragon = new HashSet<string>(StringComparer.Ordinal) { "WW_819", "WW_820", "WW_826" };
        private static readonly HashSet<string> ElementalLastTurn = new HashSet<string>(StringComparer.Ordinal) { "WW_024", "WW_326", "WW_428", "DEEP_034" };
        private static readonly Dictionary<string, int> HoldingOtherCost = new Dictionary<string, int>(StringComparer.Ordinal)
            { { "WW_433", 3 }, { "WW_901", 2 }, { "WW_906", 4 } };

        /// <summary>True when the card's conditional text is satisfied now (the rule its effect checks).</summary>
        public static bool ConditionMet(IPlayable p)
        {
            var c = p.Controller;
            string id = p.Card.Id;
            if (id == "WW_363") return Quickdraw.Active(p) || c.IsComboActive;
            if (p.Card[Quickdraw.Keyword] != 0) return Quickdraw.Active(p);
            if (id == "DEEP_029") return p.Cost == c.RemainingMana;
            if (ExcavatedTwice.Contains(id)) return Excavate.Twice(c);
            if (NoDuplicates.Contains(id)) return Highlander.StartedWithoutDuplicates(c);
            if (HoldingDragon.Contains(id)) return c.HandZone.Any(o => o != p && CardScripts.IsA(o.Card, Race.DRAGON));
            if (ElementalLastTurn.Contains(id)) return History.PlayedElementalLastTurn(c);
            int cost;
            if (HoldingOtherCost.TryGetValue(id, out cost)) return c.HandZone.Any(o => o != p && o.Cost == cost);
            if (id == "WW_407") return History.SpellsCastSince(c, History.EnteredHand(p)) > 0;
            if (id == "WW_404") return History.PlayedCardsSince(c, History.EnteredHand(p)).Any(x => CardScripts.IsA(x, Race.NAGA));
            if (id == "WW_359") return c.Hero.Health <= 20;
            return false;
        }

        public static bool HasCondition(IPlayable p)
        {
            string id = p.Card.Id;
            return p.Card[Quickdraw.Keyword] != 0 || id == "DEEP_029" || id == "WW_407" || id == "WW_404" || id == "WW_359"
                || ExcavatedTwice.Contains(id) || NoDuplicates.Contains(id) || HoldingDragon.Contains(id)
                || ElementalLastTurn.Contains(id) || HoldingOtherCost.ContainsKey(id);
        }

        /// <summary>The "@" number of a card in hand (null when the card has none).</summary>
        public static int? Counter(IPlayable p)
        {
            if (p.Card.Id == "WW_424") return History.ElementalStreak(p.Controller, p.Id);
            if (p.Card.Id == "WW_026") return CardScripts.SkarrBase + History.ElementalStreak(p.Controller, p.Id);
            return null;
        }

        public static void Refresh(Game game)
        {
            var x = Expansion.Active;
            if (x == null || game == null) return;
            foreach (var c in new[] { game.Player1, game.Player2 })
            {
                if (c == null) continue;
                bool holdsExcavate = false;
                foreach (var card in c.HandZone)
                {
                    if (!x.Owns(card.Card.Id)) continue;
                    if (card.Card[Excavate.Keyword] != 0) holdsExcavate = true;
                    if (HasCondition(card))
                    {
                        int glow = game.CurrentPlayer == c && ConditionMet(card) ? 1 : 0;
                        if (card[PoweredUp] != glow)
                        {
                            card[PoweredUp] = glow;
                            Diag.Log("glow " + card.Card.Id + " #" + card.Id + " (" + card.Card.Name + ") P" + c.PlayerId + " turn " + game.Turn + " -> " + glow);
                        }
                    }
                    var counter = Counter(card);
                    if (counter.HasValue && card[ScriptData1] != counter.Value)
                    {
                        card[ScriptData1] = counter.Value;
                        Diag.Log("counter " + card.Card.Id + " #" + card.Id + " P" + c.PlayerId + " turn " + game.Turn + " Elemental streak "
                            + History.ElementalStreak(c, card.Id) + " -> @ " + counter.Value);
                    }
                }
                // Excavate tooltip tags only for players who excavated or hold an Excavate card (no new tags in other matches).
                if (c[Tags.ExcavateCount] > 0 || holdsExcavate) Excavate.Publish(c);
            }
        }
    }

    /// <summary>Optional, lightweight diagnostics (config [Diagnostics] Log = true): one line per Badlands event.</summary>
    public static class Diag
    {
        public static Action<string> Sink;
        public static readonly List<string> Recent = new List<string>();

        public static void Log(string line)
        {
            var sink = Sink;
            if (sink == null) return;
            lock (Recent)
            {
                Recent.Add(line);
                if (Recent.Count > 200) Recent.RemoveAt(0);
            }
            try { sink("[Badlands] " + line); } catch { }
        }
    }
}
