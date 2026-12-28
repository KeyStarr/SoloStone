using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using L = LocationProofs;

// "When one of your minions dies" and its like must not answer to a weapon: a destroyed weapon raises the same death event.
// Reported with Acidic Swamp Ooze (EX1_066) destroying The Immovable Object (AV_146) while Avenge (FP1_020) was up.
internal static class FriendlyMinionDeathProof
{
    [GroupProof("friendly-minion-death")]
    internal static void Run()
    {
        foreach (bool history in new[] { true, false })
        {
            Avenge(history);
            Bolvar(history);
            SpiritOfTheDead(history);
            SpiritOfTheBat(history);
            BloodTrollSapper(history);
            Thermaplugg(history);
        }
        Console.WriteLine("PASS minion death triggers ignore destroyed weapons");
    }

    // p1 is to move and p2 holds the weapon.
    static (Game, Controller, Controller) Start(bool history)
    {
        var g = L.Game(history: history);
        Equip(g.Player2, "AV_146");
        return (g, g.Player1, g.Player2);
    }

    static void Equip(Controller c, string weapon) =>
        c.Hero.AddWeapon((Weapon)Entity.FromCard(c, Cards.FromId(weapon)));

    static void Ooze(Game g)
    {
        var p = g.CurrentPlayer; var weapon = p.Opponent.Hero.Weapon;
        p.UsedMana = 0;
        var ooze = Entity.FromCard(p, Cards.FromId("EX1_066"), zone: p.HandZone);
        L.Check(weapon != null && g.Process(PlayCardTask.Minion(p, ooze)), "play Acidic Swamp Ooze");
        L.Check(p.Opponent.Hero.Weapon == null && weapon.Zone == p.Opponent.GraveyardZone, "the weapon is destroyed");
    }

    static void Fireball(Game g, Minion target)
    {
        var p = g.CurrentPlayer; p.UsedMana = 0;
        var spell = Entity.FromCard(p, Cards.FromId("CS2_029"), zone: p.HandZone);
        L.Check(g.Process(PlayCardTask.SpellTarget(p, spell, target)) && target.Zone == target.Controller.GraveyardZone, "Fireball kills " + target.Card.Name);
    }

    static void Avenge(bool history)
    {
        var (g, p1, p2) = Start(history);
        g.Process(EndTurnTask.Any(p1));
        p2.UsedMana = 0;
        L.Check(g.Process(PlayCardTask.Spell(p2, Entity.FromCard(p2, Cards.FromId("FP1_020"), zone: p2.HandZone))), "play Avenge");
        g.Process(EndTurnTask.Any(p2));
        var yeti = L.Minion(p2, "CS2_182"); var wisp = L.Minion(p2, "CS2_231");
        Ooze(g);
        L.Check(p2.SecretZone.Count == 1 && yeti.AttackDamage == 4 && wisp.AttackDamage == 1, "Avenge ignores the weapon");
        Fireball(g, wisp);
        L.Check(p2.SecretZone.Count == 0 && yeti.AttackDamage == 7 && yeti.Health == 7, "Avenge answers the minion");
    }

    static void Bolvar(bool history)
    {
        var (g, _, p2) = Start(history);
        var wisp = L.Minion(p2, "CS2_231");
        var bolvar = (Minion)Entity.FromCard(p2, Cards.FromId("GVG_063"), zone: p2.HandZone);
        int attack = bolvar.AttackDamage;
        Ooze(g);
        L.Check(bolvar.AttackDamage == attack, "Bolvar Fordragon ignores the weapon");
        Fireball(g, wisp);
        L.Check(bolvar.AttackDamage == attack + 1, "Bolvar Fordragon answers the minion");
    }

    static void SpiritOfTheDead(bool history)
    {
        var (g, _, p2) = Start(history);
        L.Minion(p2, "TRL_502"); var wisp = L.Minion(p2, "CS2_231");
        int deck = p2.DeckZone.Count;
        Ooze(g);
        L.Check(p2.DeckZone.Count == deck, "Spirit of the Dead ignores the weapon");
        Fireball(g, wisp);
        L.Check(p2.DeckZone.Count == deck + 1 && p2.DeckZone.Any(c => c.Card.Id == "CS2_231" && c.Cost == 1), "Spirit of the Dead shuffles a copy of the minion");
    }

    static void SpiritOfTheBat(bool history)
    {
        var (g, _, p2) = Start(history);
        L.Minion(p2, "TRL_251"); var wisp = L.Minion(p2, "CS2_231");
        var held = (Minion)Entity.FromCard(p2, Cards.FromId("CS2_182"), zone: p2.HandZone);
        foreach (var other in p2.HandZone.Where(c => c != held).ToArray()) p2.HandZone.Remove(other);
        Ooze(g);
        L.Check(held.AttackDamage == 4 && held.Health == 5, "Spirit of the Bat ignores the weapon");
        Fireball(g, wisp);
        L.Check(held.AttackDamage == 5 && held.Health == 6, "Spirit of the Bat answers the minion");
    }

    static void BloodTrollSapper(bool history)
    {
        var (g, p1, p2) = Start(history);
        L.Minion(p2, "TRL_257"); var wisp = L.Minion(p2, "CS2_231");
        int health = p1.Hero.Health;
        Ooze(g);
        L.Check(p1.Hero.Health == health, "Blood Troll Sapper ignores the weapon");
        Fireball(g, wisp);
        L.Check(p1.Hero.Health == health - 2, "Blood Troll Sapper answers the minion");
    }

    // The same check from the other side: "Whenever an enemy minion dies".
    static void Thermaplugg(bool history)
    {
        var (g, p1, p2) = Start(history);
        L.Minion(p1, "GVG_116"); var wisp = L.Minion(p2, "CS2_231");
        Ooze(g);
        L.Check(!p1.BoardZone.Any(m => m.Card.Id == "EX1_029"), "Mekgineer Thermaplugg ignores the weapon");
        Fireball(g, wisp);
        L.Check(p1.BoardZone.Count(m => m.Card.Id == "EX1_029") == 1, "Mekgineer Thermaplugg answers the minion");
    }
}
