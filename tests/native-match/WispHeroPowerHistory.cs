using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void WispHeroPowerHistory()
    {
        // Retail 37.2 replay evidence (#746): Blessing of the Wisp (EDR_851p) sends no-target Crystal_Quick
        // sub-spells from the power itself for its hits, plus one OverrideSpawn_Hop per Wisp it summons.
        const string crystal = "ReuseFX_Arcane_Missile_Crystal_Small_Super_Quick:bf8ee57eaa36e41478b9af9d50741670";
        const string hop = "ReuseFX_Arcane_OverrideSpawn_Hop_Super:344d741e42819844da4ea3e8f5087814";
        foreach (bool bot in new[] { false, true })
        foreach (string mode in new[] { "missiles", "wisp", "full-board", "mixed", "bonuses", "zero" })
        {
            var (match, capture) = AnimationMatch(bot);
            var game = match.Game; var owner = game.CurrentPlayer;
            bool wisp = mode != "missiles";
            int magnitude = mode == "zero" ? 0 : 3;
            IPlayable source;
            if (wisp)
            {
                ImbueRules.Imbue(owner, owner.Hero, 3);
                source = owner.Hero.HeroPower;
                source[GameTag.TAG_SCRIPT_DATA_NUM_1] = magnitude;
            }
            else source = EngineEntity.FromCard(owner, Cards.FromId("EX1_277"), zone: owner.HandZone);
            if (mode == "full-board")
                for (int i = 0; i < 7; i++) EngineEntity.FromCard(owner, Cards.FromId("CS2_231"), zone: owner.BoardZone);
            if (mode == "bonuses")
            {
                owner.Hero.HeroPowerDamage = 1;
                owner.ControllerAuraEffects[GameTag.HERO_POWER_DOUBLE] = 1;
                Generic.SummonBlock(game, (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_222")), -1, null);
            }
            if (mode == "mixed")
            {
                var shield = (Minion)EngineEntity.FromCard(owner.Opponent, Cards.FromId("EX1_008"), zone: owner.Opponent.BoardZone);
                shield.HasDivineShield = true;
                EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_231"), zone: owner.Opponent.BoardZone);
            }
            FlushFieldHistory(match);
            PlayerTask Action(Controller player) => wisp ? HeroPowerTask.Any(player)
                : PlayCardTask.Spell(player, player.HandZone.Single(p => p.Id == source.Id));
            var on = game.CloneExact(history: true); var off = game.CloneExact(history: false);
            foreach (var clone in new[] { on, off }) Check(clone.Process(Action(clone.CurrentPlayer)), "split-damage clone action accepted");
            Check(on.Hash() == off.Hash(), "Wisp presentation leaves state unchanged: " + mode);
            var random = typeof(SabberStoneCore.Model.Game).GetProperty("Random", BindingFlags.Instance | BindingFlags.NonPublic);
            var left = random.GetValue(on); var right = random.GetValue(off); var next = left.GetType().GetMethod("Next", System.Type.EmptyTypes);
            for (int i = 0; i < 5; i++) Check(Equals(next.Invoke(left, null), next.Invoke(right, null)), "Wisp presentation leaves RNG unchanged");
            int cursor = capture.Packets.Count;
            InvokeProcess(match, Action(owner)); FlushFieldHistory(match);
            var rows = History(capture, cursor);
            if (Environment.GetEnvironmentVariable("HS_WISP_FX_TRACE") == "1")
            {
                Console.WriteLine($"WIRE {mode} seat={owner.PlayerId} source={source.Id} hero={owner.Hero.Id}");
                foreach (var row in rows)
                {
                    if (row.HasPowerStart) Console.WriteLine($"BLOCK {row.PowerStart.Type} source={row.PowerStart.Source} index={row.PowerStart.EffectIndex} sub={row.PowerStart.SubOption} target={row.PowerStart.Target}");
                    if (row.HasPowerEnd) Console.WriteLine("BLOCK_END");
                    if (row.HasMetaData) Console.WriteLine($"META {row.MetaData.Type} data={row.MetaData.Data} info={string.Join(',', row.MetaData.Info)}");
                    if (row.HasSubSpellStart) Console.WriteLine($"SUB_SPELL {row.SubSpellStart.SpellPrefabGuid} source={row.SubSpellStart.SourceEntityId} targets={string.Join(',', row.SubSpellStart.TargetEntityIds)}");
                    if (row.HasSubSpellEnd) Console.WriteLine("SUB_SPELL_END");
                }
            }
            int hits = mode == "bonuses" ? 8 : magnitude;
            int wisps = wisp && mode != "full-board" ? magnitude : 0;
            int volleys = !wisp || hits == 0 ? 0 : 1;
            var powers = rows.Where(e => e.HasPowerStart && e.PowerStart.Source == source.Id && (int)e.PowerStart.Type == 3).ToArray();
            Check(powers.Length == 1 && powers[0].PowerStart.EffectIndex == 0 && powers[0].PowerStart.SubOption == -1
                && powers[0].PowerStart.Target == 0 && string.IsNullOrEmpty(powers[0].PowerStart.EffectCardId),
                "Wisp and Arcane Missiles share one primary POWER activation");
            var metadata = rows.Where(e => e.HasMetaData && (int)e.MetaData.Type is 0 or 1).Select(e => e.MetaData).ToArray();
            Check(metadata.Length == hits * 2, "each missile retains TARGET/DAMAGE pair: " + mode);
            for (int i = 0; i < hits; i++)
                Check((int)metadata[2 * i].Type == 0 && metadata[2 * i].Data == source.Id
                    && (int)metadata[2 * i + 1].Type == 1 && metadata[2 * i + 1].Data is 0 or 1
                    && metadata[2 * i].Info.SequenceEqual(metadata[2 * i + 1].Info), "ordered per-hit target and damage");
            if (mode != "mixed") Check(owner.Opponent.Hero.Damage == hits, "split damage total unchanged: " + mode);
            Check(!wisp || owner.BoardZone.Count(p => p.Card.Id == "EDR_851t") == (mode == "full-board" ? 0 : magnitude), "Wisp summons unchanged");
            var starts = rows.Where(e => e.HasSubSpellStart).Select(e => e.SubSpellStart).ToArray();
            var hops = starts.Where(s => s.SpellPrefabGuid == hop).ToArray();
            var crystals = starts.Where(s => s.SpellPrefabGuid == crystal).ToArray();
            Check(starts.Length == wisps + volleys && hops.Length == wisps && crystals.Length == volleys,
                "Wisp FX: one crystal volley per activation and one hop per summoned Wisp: " + mode);
            Check(starts.All(s => s.SourceEntityId == source.Id && s.TargetEntityIds.Count == 0),
                "Wisp FX starts at the hero power itself with no targets: " + mode);
            int firstVolley = rows.FindIndex(e => e.HasSubSpellStart && e.SubSpellStart.SpellPrefabGuid == crystal);
            int lastHop = rows.FindLastIndex(e => e.HasSubSpellStart && e.SubSpellStart.SpellPrefabGuid == hop);
            Check(volleys == 0 || lastHop < firstVolley, "Wisp hops play before the crystal volley: " + mode);
            if (volleys > 0)
            {
                int volleyEnd = rows.FindIndex(firstVolley, e => e.HasSubSpellEnd);
                int lastHit = rows.FindLastIndex(e => e.HasMetaData && (int)e.MetaData.Type == 1);
                Check(firstVolley < lastHit && volleyEnd > lastHit,
                    "the single crystal volley scope spans every damage hit: " + mode);
            }
            var blocks = new Stack<int>(); int open = 0;
            foreach (var row in rows)
            {
                if (row.HasPowerStart) blocks.Push(row.PowerStart.Source);
                if (row.HasPowerEnd) blocks.Pop();
                if (row.HasSubSpellStart)
                {
                    Check(blocks.Count > 0 && blocks.Peek() == source.Id, "Wisp sub-spell inside its POWER block: " + mode);
                    open++;
                }
                if (row.HasMetaData && (int)row.MetaData.Type == 1)
                {
                    Check(blocks.Count > 0 && blocks.Peek() == source.Id, "damage inside the Wisp POWER block: " + mode);
                }
                if (row.HasSubSpellEnd) Check(--open >= 0, "one completed sub-spell: " + mode);
            }
            Check(open == 0 && blocks.Count == 0, "balanced viewer blocks");
            capture.SerializeAll();
        }
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(bot);
            var game = match.Game; var owner = game.CurrentPlayer; var foe = owner.Opponent;
            ImbueRules.Imbue(owner, owner.Hero);
            owner.Hero.HeroPowerDamage = 1;
            EngineEntity.FromCard(foe, Cards.FromId("CS2_186"), zone: foe.BoardZone);
            EngineEntity.FromCard(foe, Cards.FromId("CS2_186"), zone: foe.BoardZone);
            FlushFieldHistory(match);
            var rider = EngineEntity.FromCard(owner, Cards.FromId("BAR_544"), zone: owner.HandZone);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD
                && t.Source?.Id == rider.Id));
            FlushFieldHistory(match);
            var rows = History(capture, cursor);
            var power = owner.Hero.HeroPower;
            var starts = rows.Where(e => e.HasSubSpellStart
                    && (e.SubSpellStart.SpellPrefabGuid == crystal || e.SubSpellStart.SpellPrefabGuid == hop))
                .Select(e => e.SubSpellStart).ToArray();
            Check(rows.Count(e => e.HasPowerStart && e.PowerStart.Source == power.Id
                    && (int)e.PowerStart.Type == (int)BlockType.POWER) == 3,
                "Reckless Apprentice puts its three hero-power invocations in the power's own POWER block");
            var blocks = new Stack<(int Type, int Source)>(); int open = 0; int lastSub = -1; int scopeDepth = -1;
            for (int ri = 0; ri < rows.Count; ri++)
            {
                var row = rows[ri];
                if (row.HasPowerStart) blocks.Push(((int)row.PowerStart.Type, row.PowerStart.Source));
                if (row.HasSubSpellStart)
                {
                    Check(blocks.Count > 0, "Reckless sub-spell inside a block");
                    Check(blocks.Peek().Type == (int)BlockType.POWER && blocks.Peek().Source == power.Id,
                        "Reckless Wisp sub-spell inside the power's own POWER block");
                    if (open == 0) scopeDepth = blocks.Count;
                    open++; lastSub = ri;
                }
                if (row.HasSubSpellEnd) Check(--open >= 0, "balanced Reckless sub-spell end");
                if (row.HasPowerEnd)
                {
                    Check(blocks.Count > 0, "balanced Reckless block end");
                    var block = blocks.Pop();
                    Check(open == 0 || blocks.Count >= scopeDepth,
                        "Reckless Wisp sub-spell closes before the block it opened in ends: row=" + ri + " subRow=" + lastSub
                            + " block=" + block.Type + ":" + block.Source + " depth=" + blocks.Count + "/" + scopeDepth + " open=" + open);
                }
            }
            Check(open == 0 && blocks.Count == 0, "balanced Reckless Wisp blocks");
            int damage = foe.Hero.Damage + foe.BoardZone.Sum(m => m.Damage);
            Check(owner.BoardZone.Count(m => m.Card.Id == "EDR_851t") == 3 && damage == 6,
                "Reckless Apprentice fires an untargeted boosted Wisp power once per enemy: " + damage + " damage");
            Check(starts.Length == 6 && starts.Count(s => s.SpellPrefabGuid == crystal) == 3
                && starts.Count(s => s.SpellPrefabGuid == hop) == 3
                && starts.All(s => s.SourceEntityId == power.Id && s.TargetEntityIds.Count == 0),
                "Reckless Apprentice's Wisp volley carries the crystal and Hop sub-spells from the power");
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots(0).Select(p => p.List)).ToArray();
            Check(faults.Length == 0, "Reckless Apprentice passes R1-R7 native admission: " + string.Join("; ", faults));
            capture.SerializeAll();
        }
        // When no live enemies remain, Wisp does not open an empty Crystal_Quick volley scope.
        {
            var (match, capture) = AnimationMatch(false);
            var game = match.Game; var owner = game.CurrentPlayer; var foe = owner.Opponent;
            ImbueRules.Imbue(owner, owner.Hero);
            foe.Hero.ToBeDestroyed = true;
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, HeroPowerTask.Any(owner));
            FlushFieldHistory(match);
            var rows = History(capture, cursor);
            Check(!rows.Any(e => e.HasSubSpellStart && e.SubSpellStart.SpellPrefabGuid == crystal),
                "Wisp does not emit an empty Crystal_Quick scope when no live enemies remain");
            capture.SerializeAll();
        }
        Console.WriteLine("PASS Wisp hero-power FX: one no-target Crystal_Quick volley scope from the power, a Hop per Wisp, both seats, full board, bonuses, zero, state/RNG equality");
    }
}
