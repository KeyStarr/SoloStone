using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class DrgShamanProof
{
    internal static void Run()
    {
        // DRG_096 Bandersmosh — shifts into a 5-mana 5/5 Legendary at start of turn in hand.
        DragonsProof.Case("DRG_096", CardClass.SHAMAN, (game, p, card) =>
        {
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            var shifted = p.HandZone.First(e => e.Id == card.Id);
            DragonsProof.Check(shifted.Card.Id != "DRG_096" && shifted.Card.Rarity == Rarity.LEGENDARY
                && shifted is Minion m && m.Cost == 5 && m.AttackDamage == 5 && m.Health == 5,
                "Bandersmosh shifts into a 5-mana 5/5 Legendary minion in hand");
            int trigger = shifted.AppliedEnchantments.Single(e => e.Card.Id == "DRG_096e").Id;
            foreach (var next in new[] { game.CloneExact(history: true), Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools), game })
            {
                Core2026Proof.End(next);
                Core2026Proof.End(next);
                var again = (Minion)next.Player1.HandZone.Single(e => e.Id == card.Id);
                DragonsProof.Check(again.AppliedEnchantments.Single(e => e.Card.Id == "DRG_096e").Id != trigger
                    && again.Cost == 5 && again.AttackDamage == 5 && again.Health == 5, "Bandersmosh shifts again after restore");
            }
        });

        // DRG_211 Squallhunter
        DragonsProof.Case("DRG_211", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "DRG_211") && p.OverloadOwed == 2,
                "Squallhunter lands with Overload (2)");
        });

        // DRG_215 Storm's Wrath
        DragonsProof.Case("DRG_215", CardClass.SHAMAN, (game, p, card) =>
        {
            var m = DragonsProof.Summon(p, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(m.AttackDamage == 5 && m.Health == 6 && p.OverloadOwed == 1,
                "Storm's Wrath gives friendly minions +1/+1 and Overloads (1)");
        });

        // DRG_216 Surging Tempest
        DragonsProof.Case("DRG_216", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var st = p.BoardZone.First(m => m.Card.Id == "DRG_216");
            DragonsProof.Check(st.AttackDamage == 1, "Surging Tempest is 1/3 without Overload");
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_215"));
            DragonsProof.Check(st.AttackDamage == 3, "Surging Tempest gains +1 aura while Overloaded (+1 from Storm's Wrath too)");
        });

        // DRG_217 Dragon's Pack (invoked twice vs not)
        DragonsProof.Case("DRG_217", CardClass.SHAMAN, (game, p, card) =>
        {
            p[GameTag.INVOKE_COUNTER] = 2;
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_217t" && m.AttackDamage == 5 && m.Health == 6 && m.HasTaunt) == 2,
                "Dragon's Pack after 2 Invokes summons two 5/6 Taunt wolves");
        });

        // DRG_218 Corrupt Elementalist
        DragonsProof.Case("DRG_218", CardClass.SHAMAN, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_620"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 2 && p.BoardZone.Count(m => m.Card.Id == "DRG_238t14t3") == 2,
                "Corrupt Elementalist Invokes twice and summons two 2/1 Rush Elementals");
        });

        // DRG_223 Cumulo-Maximus (unoverloaded vs overloaded)
        DragonsProof.Case("DRG_223", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Opponent.Hero.Damage == 0, "Cumulo-Maximus without Overload deals no damage");
        });
        DragonsProof.Case("DRG_223", CardClass.SHAMAN, (game, p, card) =>
        {
            p.OverloadOwed = 1;
            DragonsProof.Play(game, card, p.Opponent.Hero);
            DragonsProof.Check(p.Opponent.Hero.Damage == 5, "Cumulo-Maximus while Overloaded deals 5 damage");
        });

        // DRG_224 Nithogg
        DragonsProof.Case("DRG_224", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_224t") == 2, "Nithogg summons two 0/3 Eggs");
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_224t2" && m.AttackDamage == 4 && m.Health == 4 && m.IsRush) == 2,
                "Storm Eggs hatch into 4/4 Rush Storm Drakes next turn");
        });

        // DRG_248 Invocation of Frost
        DragonsProof.Case("DRG_248", CardClass.SHAMAN, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_620"), zone: p.DeckZone);
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card, enemy);
            DragonsProof.Check(enemy.IsFrozen && p[GameTag.INVOKE_COUNTER] == 1 && p.BoardZone.Any(m => m.Card.Id == "DRG_238t14t3"),
                "Invocation of Frost freezes enemy and Invokes Galakrond");
        });

        Console.WriteLine("PASS DRG Shaman proofs (9 cards)");
    }
}
