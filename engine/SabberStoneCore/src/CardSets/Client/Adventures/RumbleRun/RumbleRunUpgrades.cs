// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.RumbleRun
{
    internal static partial class RumbleRunCardScripts
    {
        private static CardDef PlayerMarker => new CardDef(new Power { RetainEnchantmentActor = true });

        private static CardDef GrantShrineUpgrade(string playerEnchantId) => new CardDef(new Power
        {
            PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                Generic.AddEnchantmentBlock(g, Cards.FromId(playerEnchantId), s as IPlayable ?? c.Hero, c);
                ShrineRules.ApplyActiveUpgradesToBoard(c);
                g.AuraUpdate();
            })
        });

        private static bool IsFavoredShrine(IPlayable entity) =>
            entity is Minion m && !m.Untouchable && !m.ToBeDestroyed && ShrineRules.IsShrine(m)
            && m.AppliedEnchantments?.Any(e => e.Card.Id == "TRLA_802e") == true;

        private static bool IsAdjacentToFavoredShrine(IPlayable entity)
        {
            // untouchable-ok: slot adjacency lookup excludes Untouchable on both target and adjacent Shrine
            if (!(entity is Minion m) || m.Untouchable || m.ToBeDestroyed || !(m.Zone is BoardZone board))
                return false;
            int pos = m.ZonePosition;
            if (pos < 0 || pos >= board.SlotCount)
                return false;
            return IsFavoredShrine(pos > 0 ? board.GetSlot(pos - 1) : null)
                || IsFavoredShrine(pos + 1 < board.SlotCount ? board.GetSlot(pos + 1) : null);
        }

        static partial void AddUpgrades(IDictionary<string, CardDef> cards)
        {
            // 1. [TRLA_801] Sacred Ritual — Passive: Your Shrines have "Your spells cost (1) less."
            cards.Add("TRLA_801", GrantShrineUpgrade("TRLA_801e2"));
            cards.Add("TRLA_801e2", PlayerMarker);
            cards.Add("TRLA_801e", new CardDef(new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                {
                    Condition = SelfCondition.IsSpell
                }
            }));

            // 2. [TRLA_802] Favor of the Gods — Passive: Minions adjacent to your Shrines have Taunt.
            cards.Add("TRLA_802", GrantShrineUpgrade("TRLA_802e2"));
            cards.Add("TRLA_802e2", PlayerMarker);
            cards.Add("TRLA_802e", new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD, Effects.TauntEff)
                {
                    Restless = true,
                    Condition = new SelfCondition(IsAdjacentToFavoredShrine)
                }
            }));

            // 3. [TRLA_803] Fortified Spirit — Passive: At the start of each turn, restore your Shrines to full Health.
            cards.Add("TRLA_803", GrantShrineUpgrade("TRLA_803e2"));
            cards.Add("TRLA_803e2", PlayerMarker);
            cards.Add("TRLA_803e", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    EitherTurn = true,
                    OwnerCondition = new SelfCondition(o =>
                        o is Enchantment ench && ench.Target is Minion shrine
                        && shrine.Zone == shrine.Controller.BoardZone
                        && !shrine.IsDead && !shrine.ToBeDestroyed
                        && shrine.Damage > 0),
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Enchantment ench && ench.Target is Minion shrine
                            && shrine.Zone == shrine.Controller.BoardZone
                            && !shrine.IsDead && !shrine.ToBeDestroyed
                            && shrine.Damage > 0)
                        {
                            new HealFullTask(EntityType.TARGET).Process(g, c, shrine, shrine);
                        }
                    })
                }
            }));

            // 4. [TRLA_804] Everlasting Devotion — Passive: Start the game with a copy of your Shrine.
            cards.Add("TRLA_804", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Minion shrine = c.BoardZone.Interactable.FirstOrDefault(ShrineRules.IsShrine);
                    if (shrine == null || c.BoardZone.IsFull) return;
                    if (Generic.Copy(c, s, shrine, Zone.PLAY) is Minion copy && copy.AppliedEnchantments != null)
                    {
                        foreach (Enchantment ench in copy.AppliedEnchantments)
                            ench.ResumeEffects();
                    }
                    ShrineRules.ApplyActiveUpgradesToBoard(c);
                    g.AuraUpdate();
                })
            }));

            // 5. [TRLA_805] Pact with the Loa — Passive: Your Shrines revive in 2 turns instead of 3.
            cards.Add("TRLA_805", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    Generic.AddEnchantmentBlock(g, Cards.FromId("TRLA_805e"), s as IPlayable ?? c.Hero, c))
            }));
            cards.Add("TRLA_805e", PlayerMarker);

            // 6. [TRLA_806] Wrath of the Loas — Passive: Your Shrines have "Deathrattle: Destroy all enemy Shrines."
            cards.Add("TRLA_806", GrantShrineUpgrade("TRLA_806e"));
            cards.Add("TRLA_806e", PlayerMarker);
            cards.Add("TRLA_806e2", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Minion m in c.Opponent.BoardZone.Interactable.Where(ShrineRules.IsShrine).ToArray())
                    {
                        if (m.Zone == c.Opponent.BoardZone && !m.IsDead && !m.ToBeDestroyed)
                            m.Destroy();
                    }
                })
            }));

            // 7. [TRLA_807] Boon Reaper — Passive: Your Shrines have "Deathrattle: Draw cards until your hand is full."
            cards.Add("TRLA_807", GrantShrineUpgrade("TRLA_807e"));
            cards.Add("TRLA_807e", PlayerMarker);
            cards.Add("TRLA_807e2", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int toDraw = Math.Max(0, c.HandZone.MaxSize - c.HandZone.Count);
                    for (int i = 0; i < toDraw; i++)
                    {
                        if (c.HandZone.IsFull || c.Hero.IsDead || c.Hero.ToBeDestroyed || g.State == State.COMPLETE)
                            break;
                        Generic.Draw(c);
                    }
                })
            }));

            // 8. [TRLA_808] Roaring Edifice — Passive: Your Shrines have "Deathrattle: Cards in your hand cost (2) less."
            cards.Add("TRLA_808", GrantShrineUpgrade("TRLA_808e"));
            cards.Add("TRLA_808e", PlayerMarker);
            cards.Add("TRLA_808e2", new CardDef(new Power
            {
                DeathrattleTask = new ApplyEffectTask(EntityType.HAND, Effects.ReduceCost(2))
            }));

            // 9. [TRLA_809] Windfall Blessing — Passive: Your Shrines have "Deathrattle: Give minions in your deck +1/+1."
            cards.Add("TRLA_809", GrantShrineUpgrade("TRLA_809e"));
            cards.Add("TRLA_809e", PlayerMarker);
            cards.Add("TRLA_809e2", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Card buff = Cards.FromId("TRLA_809e3");
                    IPlayable creator = s as IPlayable ?? c.Hero;
                    foreach (Minion m in c.DeckZone.OfType<Minion>().ToArray())
                        Generic.AddEnchantmentBlock(g, buff, creator, m);
                })
            }));
            cards.Add("TRLA_809e3", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            }));
        }
    }
}
