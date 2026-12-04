using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class StormZombeastCombatProof
{
    [GroupProof("storm-zombeast-combat")]
    internal static void Run()
    {
        foreach (var (ingredient, lifesteal, cleave) in new[] {
            ("CORE_GIL_558", true, false), ("CORE_SCH_605", false, true)
        })
        {
            var game = QuestLifecycleProof.Fixture();
            var p = game.Player1;
            var ids = new[] { "EDR_849", ingredient };
            var catalog = OfflinePoolFixtures.FixtureCatalog(ids);
            var members = catalog.Root.Element("Members");
            members.ReplaceNodes(members.Elements("Card").Where(c => ids.Contains((string)c.Attribute("cardId"))).ToArray());
            typeof(Game).GetProperty(nameof(Game.OfflinePools)).SetValue(game, OfflinePoolFixtures.Manifest(catalog));

            var quest = (Spell)Play(game, p, "TLC_EVENT_400");
            QuestRules.Advance(quest, 3);
            Core2026Proof.Check(p.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id).SequenceEqual(ids.Take(1)),
                "Storm first choice offers Dreambound Raptor");
            EvHooksCardsProof.Pick(game);
            Core2026Proof.Check(p.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id).SequenceEqual(ids.Skip(1)),
                "Storm second choice offers the keyword Beast");
            EvHooksCardsProof.Pick(game);

            var crafted = p.HandZone.OfType<Minion>().Single();
            Core2026Proof.Check(crafted.Card.Id == "ICC_828t" && crafted[GameTag.MODULAR_ENTITY_PART_1] == Cards.FromId(ids[0]).AssetId
                && crafted[GameTag.MODULAR_ENTITY_PART_2] == Cards.FromId(ingredient).AssetId
                && crafted[GameTag.DISPLAYED_CREATOR] == quest.Id && crafted.Cost == Math.Max(0, crafted.Card.Cost - 3),
                "Storm retains both components, the quest creator, and the discount");

            game = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
            p = game.Player1;
            var beast = (Minion)game.IdEntityDic[crafted.Id];
            PlayEntity(game, p, beast);
            Core2026Proof.Check(beast.HasLifeSteal == lifesteal && beast[GameTag.LIFESTEAL] == (lifesteal ? 1 : 0)
                && beast[CombatRules.Cleave] == (cleave ? 1 : 0)
                && !BonusEffects.HasState(beast),
                "Storm Zombeast inherits printed keywords without giving itself a Bonus Effect");

            var left = Summon(p.Opponent, "CS2_200");
            var target = Summon(p.Opponent, "EX1_007");
            var right = Summon(p.Opponent, "CS2_200");
            var distant = Summon(p.Opponent, "CS2_200");
            p.Hero.TakeDamage(p.Opponent.Hero, 10);
            int attack = beast.AttackDamage;
            Attack(game, beast, target);
            Core2026Proof.Check(target.Zone == p.Opponent.GraveyardZone && (cleave ? left.Damage == attack && right.Damage == attack
                : left.Damage == 0 && right.Damage == 0) && distant.Damage == 0,
                "Storm attack kills its target and cleaves only immediate neighbors when inherited");
            Core2026Proof.Check(p.Hero.Damage == 10 - (lifesteal ? attack : 0), "Storm Lifesteal heals for combat damage");

            if (beast.Zone == p.BoardZone)
            {
                var later = (Minion)Play(game, p, "CS2_182");
                Core2026Proof.Check(BonusEffectsProof.Count(later) == 1, "Raptor component grants a Bonus Effect to a later minion");
            }
        }
        Console.WriteLine("PASS Storm Zombeast combat: Lifesteal, cleave, and no self-granted Bonus Effect");
    }
}
