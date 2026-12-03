using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// Issue #363: Prophet Velen doubles "your spells and Hero Power" through one SPELLPOWER_DOUBLE controller aura, but
// Generic.DamageCharFunc's HeroPower branch never applied it, so Voidform and every other damaging hero power missed
// the doubling after a hero swap. The branch keeps stacking with HERO_POWER_DOUBLE.
internal static class HeroPowerSpellpowerProof
{
    private static Game NewGame(CardClass hero = CardClass.PRIEST) => new Game(new GameConfig {
        RandomSeed = 11, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false,
        Player1HeroClass = hero, Player2HeroClass = CardClass.WARRIOR,
        Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 8).ToList(),
        Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 8).ToList() });

    [GroupProof("hero-power-spellpower")]
    internal static void Run()
    {
        var game = NewGame(); game.StartGame();
        var p = game.Player1;
        p.BaseMana = 10; p.UsedMana = 0;
        Play(game, p, "ICC_830");
        Core2026Proof.Check(p.Hero.HeroPower.Card.Id == "ICC_830p", "Shadowreaper Anduin installed Voidform");
        CheckPowerDamage(game, 2);
        Summon(p, "EX1_350");
        CheckPowerDamage(game, 4);
        Summon(p, "EX1_350");
        CheckPowerDamage(game, 8);
        new ReplaceHeroPower(Cards.FromId("EX1_625t")).Process(game, p, p.Hero, null);
        CheckPowerDamage(game, 8);

        var mage = NewGame(CardClass.MAGE); mage.StartGame();
        var m = mage.Player1; m.BaseMana = 10; m.UsedMana = 0;
        Summon(m, "EX1_350");
        Play(mage, m, "CS2_029", m.Opponent.Hero);
        Core2026Proof.Check(m.Opponent.Hero.Damage == 12, "Fireball with one Velen doubles once (6 * 2)");
        Console.WriteLine("PASS Velen doubles Voidform and Mind Spike per copy, and still doubles spells");
    }

    private static void CheckPowerDamage(Game game, int expected)
    {
        var owner = game.CurrentPlayer;
        var victim = owner.Opponent.Hero;
        owner.Hero.HeroPower.IsExhausted = false;
        owner.UsedMana = 0;
        int before = victim.Damage;
        Core2026Proof.Check(game.Process(HeroPowerTask.Any(owner, victim)), "hero power use accepted");
        int damage = victim.Damage - before;
        Core2026Proof.Check(damage == expected, $"{owner.Hero.HeroPower.Card.Id} dealt {damage}, expected {expected}");
    }
}
