using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using static BlackTempleProof;

internal static class DarkmoonFaireProof
{
    private static void Check(bool ok, string message) => Core2026Proof.Check(ok, "Darkmoon: " + message);

    internal static void Run()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = NewGame(CardClass.WARLOCK, seed);
            var p = g.Player1;
            var arborist = AddToHand(p, "DMF_061");
            var felsteel = AddToHand(p, "DMF_248");
            var spell = AddToHand(p, "DMF_117");
            var hidden = AddToHand(g.Player2, "DMF_117");
            Play(g, AddToHand(p, "CS2_182"));
            Check(arborist.Card.Id == "DMF_061t" && arborist.ChooseOnePlayables == null, "retire choices");
            Check(p.HandZone[1] is Weapon weapon && weapon.Id == felsteel.Id, "replace in hand");
            Check(spell.Card.Id == "DMF_117", "equal cost");
            Play(g, AddToHand(p, "CS2_187"));
            Check(spell.Card.Id == "DMF_117t" && hidden.Card.Id == "DMF_117", "one stage on own side");
            VerifyCloneAndSnapshot(g, "Corrupt", branch =>
            {
                var owner = branch.Player1;
                owner.UsedMana = 0;
                Play(branch, AddToHand(owner, "CS2_187"));
                Check(owner.HandZone[2].Card.Id == "DMF_117t2", "second stage");
                for (int i = 0; i < 3; i++) Summon(branch.Player2, "CS2_182");
                Play(branch, owner.HandZone[2]);
                Check(branch.Player2.BoardZone.Count == 0, "destroy three distinct enemies");
                owner.UsedMana = 0;
                Play(branch, owner.HandZone[1]);
                Check(owner.Hero.Weapon?.Card.Id == "DMF_248t", "equip weapon");
                Play(branch, owner.HandZone[0]);
                Check(owner.HandZone.Count == 1 && owner.BoardZone.Count == 5, "both branches");
            });
        }
    }
}
