using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

// Keep temporary resources expandable in the beam, but require a payoff before offering the line as a decision.
internal struct TurnManaSetup
{
    private int smallestGrant;
    private IReadOnlyList<FairCard> spellCosts, elementalCosts;
    private bool enabledCombo, enabledOverload, noManaGain, wasted;
    internal bool Pending => smallestGrant > 0 || spellCosts != null || elementalCosts != null || noManaGain || wasted;
    internal bool Wasted => wasted;
    internal string Key => !Pending ? "" : "|mana-setup:" + smallestGrant + ":" + enabledCombo + ":" + enabledOverload + ":" + noManaGain + ":" + wasted
        + ":" + CostKey(spellCosts) + ":" + CostKey(elementalCosts);

    private static string CostKey(IReadOnlyList<FairCard> hand) =>
        hand == null ? "" : string.Join(",", hand.Select(c => c.EntityId + "=" + c.Cost));

    internal static FairCard PlayedCard(FairFacts facts, BotAction action) => action.Type == PlayerTaskType.PLAY_CARD
        ? facts.Own.Hand.FirstOrDefault(c => c.EntityId == action.Source && !c.Unknown) : null;

    private static bool IsPreparation(FairCard card) =>
        card.CardId == "EX1_145" || card.CardId == "CORE_EX1_145" || card.CardId == "VAN_EX1_145";

    internal static bool IsSetup(FairCard card) => card?.Type == CardType.SPELL
        && (IsPreparation(card) || card.CardId == "TRL_310" || card.CardId == "RLK_042"
            || card.CardId == "SCH_427" || card.CardId == "YOP_019t"
            || Cards.FromId(card.CardId).Power?.PowerTask is TempManaTask);

    internal TurnManaSetup After(FairFacts before, FairFacts after, FairCard card)
    {
        var result = this;
        if (wasted) return result;
        bool setup = IsSetup(card);
        if (Pending)
        {
            bool combo = enabledCombo && card != null && Cards.FromId(card.CardId)[GameTag.COMBO] != 0;
            bool overloadPayoff = enabledOverload && !setup && ((card != null && UsesOverload(card))
                || after.Own.OverloadOwed < before.Own.OverloadOwed
                || after.Own.OverloadLocked < before.Own.OverloadLocked);
            bool spellChainPayoff = !setup && card != null && card.Type == CardType.SPELL
                && after.Own.SpellsPlayedThisTurn > before.Own.SpellsPlayedThisTurn
                && after.Own.SpellsPlayedThisTurn % 3 == 0
                && card.Cost < Cards.FromId(card.CardId).Cost
                && before.Own.Board.Any(m => m.CardId == "BT_255" && DeckPlanEvaluator.Tag(m, GameTag.SILENCED) == 0);
            if (combo || overloadPayoff || spellChainPayoff) result = default;
            else if (spellCosts != null && card?.Type == CardType.SPELL)
            {
                result.wasted = !UsesDiscount(spellCosts, card);
                result.spellCosts = null;
            }
            else if (elementalCosts != null && card?.Type == CardType.MINION && Cards.FromId(card.CardId).IsRace(Race.ELEMENTAL))
            {
                result.wasted = !UsesDiscount(elementalCosts, card);
                result.elementalCosts = null;
            }
            if (card != null) result.enabledCombo = false;
            int spent = after.Own.ManaSpent - before.Own.ManaSpent;
            if (smallestGrant > 0 && !setup && spent > 0 && before.Own.Mana - spent < smallestGrant)
                result.smallestGrant = 0;
        }
        if (!setup || ImmediatePayoff(before, after, card)) return result;
        if (IsPreparation(card)) result.spellCosts = before.Own.Hand;
        else if (card.CardId == "TRL_310") result.elementalCosts = before.Own.Hand;
        else
        {
            int grant = after.Own.Mana - before.Own.Mana + card.Cost;
            if (grant <= 0) result.noManaGain = true;
            else result.smallestGrant = result.smallestGrant == 0 ? grant : Math.Min(grant, result.smallestGrant);
        }
        result.enabledCombo = !before.Own.ComboActive;
        if (after.Own.OverloadOwed > before.Own.OverloadOwed) result.enabledOverload = true;
        return result;
    }

    private static bool UsesOverload(FairCard card)
    {
        var def = Cards.FromId(card.CardId);
        string text = def?.Text;
        return text != null && text.IndexOf("Overloaded", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool UsesDiscount(IReadOnlyList<FairCard> before, FairCard card) =>
        (before.FirstOrDefault(c => c.EntityId == card.EntityId)?.Cost ?? Cards.FromId(card.CardId).Cost) > card.Cost;

    internal static bool ImmediatePayoff(FairFacts before, FairFacts after, FairCard spell) =>
        after.Own.Hand.Count != before.Own.Hand.Count - 1
        || after.Own.DeckCount != before.Own.DeckCount
        || after.Opponent.Hand.Count != before.Opponent.Hand.Count
        || after.Opponent.DeckCount != before.Opponent.DeckCount
        || Changed(before.Own, after.Own) || Changed(before.Opponent, after.Opponent)
        || after.Own.Hand.Any(c => before.Own.Hand.Any(b => b.EntityId == c.EntityId
            && (DifferentMaterial(b, c) || !IsPreparation(spell) && spell.CardId != "TRL_310" && b.Cost != c.Cost)));

    private static bool Changed(FairPlayer before, FairPlayer after) =>
        before.PlayState != after.PlayState || Different(before.Hero, after.Hero)
        || Different(before.HeroPower, after.HeroPower) || Different(before.Weapon, after.Weapon)
        || !Same(before.Board, after.Board) || !Same(before.Locations, after.Locations)
        || !Same(before.Quests, after.Quests) || !Same(before.QuestEffects, after.QuestEffects) || !Same(before.Auras, after.Auras)
        || !before.SecretEntityIds.SequenceEqual(after.SecretEntityIds);

    // True when an untargeted spell deterministically spends a card with no payoff anywhere (at best hurting own hero or owing Overload).
    internal static bool IsNoPayoffUntargetedSpell(FairBotState before, BotAction action)
    {
#if ENGINE_SOURCE
        if (before == null || action == null || action.Type != PlayerTaskType.PLAY_CARD || action.Target != 0) return false;
        var facts = before.Facts;
        if (before.HasPendingChoice || facts.OpponentSecretCount > 0 || facts.Own.Hand.Count >= 10) return false;
        var card = facts.Own.Hand.FirstOrDefault(c => c.EntityId == action.Source && !c.Unknown && c.Type == CardType.SPELL);
        if (card == null) return false;
        if (!facts.Own.ComboActive && facts.Own.Hand.Any(c => c.EntityId != card.EntityId && !c.Unknown && Cards.FromId(c.CardId)[GameTag.COMBO] != 0))
            return false;
        FairBotState after;
        try { after = before.Apply(action); }
        catch (Exception e) when (FairHistory.IsPrivate(e) || e is SimulationFailureException) { return false; }
        if (after == null || after.HasPendingChoice || after.IsTerminal || after.RandomDraws != before.RandomDraws) return false;
        if (after.WaitsUnseen(card.EntityId)) return false;
        var next = after.Facts;
        if (next.Own.Mana > facts.Own.Mana || next.Own.BaseMana > facts.Own.BaseMana || next.Own.MaxMana > facts.Own.MaxMana) return false;
        if (next.Own.OverloadOwed > facts.Own.OverloadOwed
            && facts.Own.Hand.Any(c => c.EntityId != card.EntityId && !c.Unknown && UsesOverload(c)))
            return false;
        if (next.Own.Hand.Count != facts.Own.Hand.Count - 1 || next.Own.DeckCount != facts.Own.DeckCount
            || next.Opponent.Hand.Count != facts.Opponent.Hand.Count || next.Opponent.DeckCount != facts.Opponent.DeckCount) return false;
        if (Changed(facts.Opponent, next.Opponent) || ChangedExceptHeroLoss(facts.Own, next.Own)) return false;
        return !next.Own.Hand.Any(c => facts.Own.Hand.Any(b => b.EntityId == c.EntityId
            && (DifferentMaterial(b, c) || b.Cost != c.Cost)));
#else
        return false;
#endif
    }

    private static bool ChangedExceptHeroLoss(FairPlayer before, FairPlayer after) =>
        before.PlayState != after.PlayState || !HeroSameExceptLoss(before.Hero, after.Hero)
        || Different(before.HeroPower, after.HeroPower) || Different(before.Weapon, after.Weapon)
        || !Same(before.Board, after.Board) || !Same(before.Locations, after.Locations)
        || !Same(before.Quests, after.Quests) || !Same(before.QuestEffects, after.QuestEffects) || !Same(before.Auras, after.Auras)
        || !before.SecretEntityIds.SequenceEqual(after.SecretEntityIds);

    private static bool HeroSameExceptLoss(FairCard before, FairCard after)
    {
        if (before == after) return true;
        if (before == null || after == null) return false;
        if (before.EntityId != after.EntityId || before.CardId != after.CardId
            || before.Durability != after.Durability || before.HasAttachedEffects != after.HasAttachedEffects) return false;
        if (after.Health > before.Health || after.Armor > before.Armor || after.Attack > before.Attack) return false;
        return HeroTagsEqualExceptLoss(before.Tags, after.Tags);
    }

    private static bool HeroTagsEqualExceptLoss(IReadOnlyDictionary<GameTag, int> before, IReadOnlyDictionary<GameTag, int> after)
    {
        foreach (var pair in before)
        {
            if (pair.Key == GameTag.DAMAGE || pair.Key == GameTag.ARMOR) continue;
            int next = after.TryGetValue(pair.Key, out var v) ? v : 0;
            if (pair.Key == GameTag.PREDAMAGE && pair.Value == 0 && next == 0) continue;
            if (!after.ContainsKey(pair.Key) && pair.Key != GameTag.PREDAMAGE || next != pair.Value) return false;
        }
        foreach (var pair in after)
        {
            if (pair.Key == GameTag.DAMAGE || pair.Key == GameTag.ARMOR) continue;
            if (pair.Key == GameTag.PREDAMAGE && pair.Value == 0 && !before.ContainsKey(pair.Key)) continue;
            if (!before.ContainsKey(pair.Key)) return false;
        }
        return true;
    }

    private static bool Same(IReadOnlyList<FairCard> before, IReadOnlyList<FairCard> after) =>
        before.Count == after.Count && !before.Where((card, index) => Different(card, after[index])).Any();

    private static bool Different(FairCard before, FairCard after) => before != after
        && (before == null || after == null || DifferentMaterial(before, after) || !before.Tags.SequenceEqual(after.Tags));

    // Removing the cast spell shifts hand positions. Only compare the remaining cards' material here.
    private static bool DifferentMaterial(FairCard before, FairCard after) =>
        before.EntityId != after.EntityId || before.CardId != after.CardId
            || before.Health != after.Health || before.Attack != after.Attack || before.Armor != after.Armor
            || before.Durability != after.Durability || before.HasAttachedEffects != after.HasAttachedEffects;
}
