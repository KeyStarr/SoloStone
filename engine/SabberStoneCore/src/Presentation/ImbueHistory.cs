using System;
using System.Collections.Generic;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Presentation
{
    // Pinned 37.0 client asset contract; see docs/reports/2026-11-02-deck-playtest-bugs.md (Imbue upgrade FX).
    // No hero-power CardDef or tag reader owns this effect: the client only plays it from an explicit SUB_SPELL_START.
    public static class ImbueHistory
    {
        public const string Upgrade = "EDRFX_Imbue_HeroPower_Buffimpact_Super:9a395e68d208eee4e920283927ab00cb";
        public const string WispVolley = "ReuseFX_Arcane_Missile_Crystal_Small_Super_Quick:bf8ee57eaa36e41478b9af9d50741670";
        public const string WispHop = "ReuseFX_Arcane_OverrideSpawn_Hop_Super:344d741e42819844da4ea3e8f5087814";

        // SuperSpell places its impact at the subspell source, so the source is the upgraded hero power itself.
        // START/END stay adjacent: the caller's tag rows follow, and PowerProcessor replays a list whose packet ends on END.
        internal static void Pulse(HeroPower power)
        {
            if (!power.Game.History) return;
            power.Game.PowerHistory.Add(new PowerHistorySubSpellStart {
                Source = power.Id, SpellPrefabGuid = Upgrade, Targets = new List<int> { power.Id }
            });
            power.Game.PowerHistory.Add(new PowerHistorySubSpellEnd());
        }

        // Retail 37.2 (#746): the Mage power's crystal volley is one no-target scope over its whole damage loop; each
        // Wisp gets its own Hop scope. A normal use is inside the power's own POWER block, and the source is the power.
        // Delegated uses (Wisprider, Reckless Apprentice) enter the same POWER block through
        // ImbueRules.InvokeDelegatedPower, so their cues are sourced from the power too. The hero fallback is for
        // a caller that reaches the task without that block; a cue pointed at an off-block power is not played.
        internal static IDisposable Cue(Game game, HeroPower power, string prefab)
        {
            if (!game.History) return null;
            int source = game.PowerHistory.CurrentBlock?.Source == power.Id ? power.Id : power.Controller.Hero.Id;
            game.PowerHistory.Add(new PowerHistorySubSpellStart { Source = source, SpellPrefabGuid = prefab });
            return new WispCue(game.PowerHistory);
        }

        private sealed class WispCue : IDisposable
        {
            private PowerHistory _history;
            internal WispCue(PowerHistory history) => _history = history;
            public void Dispose()
            {
                _history?.Add(new PowerHistorySubSpellEnd());
                _history = null;
            }
        }
    }
}
