// SPDX-License-Identifier: AGPL-3.0-only
using System;
using SabberStoneCore.CardSets.Client.Adventures.RumbleRun;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    /// <summary>
    /// Rumble Run (Rastakhan's Rumble solo adventure, <c>TRLA_*</c>) card modules.
    /// None are collectible, and all stay out of legacy random pools.
    /// </summary>
    public static class RumbleRunCards
    {
        internal static void Apply(Action<string, Action<Card>> register) => RumbleRunCardScripts.Apply(register);
    }
}
