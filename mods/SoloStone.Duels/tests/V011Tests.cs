using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.11: the five bugs found in the user's 2026-11-14 client session (engine state + history rows; the client
/// playback is the user's check).</summary>
public static partial class DuelsTests
{
    static void RunV011BugTests()
    {
        Run("fix 0.11: Droplet's stolen cards travel from the OPPONENT's deck (CONTROLLER_AND_ZONE_CHANGE, both seats, full hand)", StealZoneRows, null);
        Run("fix 0.11: server effects list only real game entities as targets (no target-less missiles)", EffectTargetsAreEntities, null);
        Run("fix 0.11: Voidfiend drains the enemy hero (drain missile hero -> Voidfiend; +1 Health; not Lifesteal; Immune; several)", VoidfiendDrain, null);
        Run("fix 0.11: Nature's Gifts offers both choices to the client; each works alone, with a weapon and with other buffs; expires", NaturesGiftsChoices, null);
        Run("fix 0.11: combined Choose One resolves option a, then b, each fully (Wisps 7x 3/3; Living Roots, Wrath, Power of the Wild, Nourish)", CombinedChooseOneOrder, null);
    }

    static void StealZoneRows()
    {
        foreach (bool ai in new[] { false, true })
        {
            var g = DropletGame(20, true);
            if (ai)
            {
                // the AI steals from my deck: Player 2 with a Droplet, my deck refilled to 20
                g = IlluciaGame(IlluciaContent.ShadowMend, DistinctDeck(30), null, null, true);
                EndTurn(g);
                Mana(g.Player2, 10);
            }
            var thief = ai ? g.Player2 : g.Player1;
            var victim = thief.Opponent;
            ToBoard(thief, IlluciaContent.DropletOfInsanity);
            var deckIds = new HashSet<int>(victim.DeckZone.Select(c => c.Id));
            int mark = g.PowerHistory.Full.Count;
            PlayFromHand(g, thief, ToHand(thief, SafeSpell), null);
            var rows = Rows(g, mark);
            var stolen = thief.HandZone.Where(c => deckIds.Contains(c.Id)).ToList();
            Check(stolen.Count == 2, (ai ? "AI" : "player") + ": stole " + stolen.Count);
            foreach (var c in stolen)
            {
                int meta = IndexOf(rows, e => e is PowerHistoryMetaData && ((PowerHistoryMetaData)e).Type == MetaDataType.CONTROLLER_AND_ZONE_CHANGE && ((PowerHistoryMetaData)e).Info[0] == c.Id);
                int ctrl = IndexOf(rows, e => e is PowerHistoryTagChange && ((PowerHistoryTagChange)e).EntityId == c.Id && ((PowerHistoryTagChange)e).Tag == GameTag.CONTROLLER);
                Check(meta >= 0 && ctrl > meta, c.Id + ": CONTROLLER_AND_ZONE_CHANGE must come right before the CONTROLLER change (" + meta + "/" + ctrl + ")");
                var info = ((PowerHistoryMetaData)rows[meta]).Info;
                Check(info.Count == 5 && info[1] == victim.PlayerId && info[2] == thief.PlayerId && info[3] == (int)Zone.DECK && info[4] == (int)Zone.HAND,
                    c.Id + ": info [" + string.Join(",", info.Select(x => x.ToString()).ToArray()) + "]");
                Check(!rows.Any(e => e is PowerHistoryTagChange && ((PowerHistoryTagChange)e).EntityId == c.Id && ((PowerHistoryTagChange)e).Tag == GameTag.ZONE && ((PowerHistoryTagChange)e).Value == (int)Zone.DECK),
                    c.Id + ": the card must never be shown in the thief's deck");
            }
        }
        // full hand: the burned card's move says GRAVEYARD
        var gf = DropletGame(20, true, 10);
        var pf = gf.Player1;
        var drop = ToBoard(pf, IlluciaContent.DropletOfInsanity);
        int m2 = gf.PowerHistory.Full.Count;
        IlluciaContent.StealCards(gf, pf, drop, 2, 3);
        var metas = Rows(gf, m2).OfType<PowerHistoryMetaData>().Where(m => m.Type == MetaDataType.CONTROLLER_AND_ZONE_CHANGE).ToList();
        Check(metas.Count == 2 && metas.All(m => m.Info[4] == (int)Zone.GRAVEYARD), "full hand: destination must be the graveyard");
    }

    static void EffectTargetsAreEntities()
    {
        var g = PowerGame(MozakiContent.Hero, MozakiContent.FrostShards, CardClass.MAGE, false, true);
        var me = g.CurrentPlayer;
        foreach (var t in new ICharacter[] { me.Opponent.Hero, ToBoard(me.Opponent, BigMinion(4)) })
        {
            int mark = g.PowerHistory.Full.Count;
            Mana(me, 10);
            me.Hero.HeroPower.IsExhausted = false;
            UsePower(g, me, t);
            var lance = Rows(g, mark).OfType<PowerHistorySubSpellStart>().FirstOrDefault(s => s.SpellPrefabGuid == DuelsFx.FrostLanceMissile);
            Check(lance != null && lance.Targets.Count == 1 && lance.Targets[0] == t.Id, "Frost Shards lance targets " + (lance == null ? "none" : string.Join(",", lance.Targets.Select(x => x.ToString()).ToArray())) + " (expected " + t.Id + ")");
        }
        // every sub-spell anywhere in these games names only entities that exist
        var all = g.PowerHistory.Full.OfType<PowerHistorySubSpellStart>().ToList();
        Check(all.Count > 0 && all.All(s => g.IdEntityDic.ContainsKey(s.Source) && s.Targets.All(id => g.IdEntityDic.ContainsKey(id))), "a sub-spell names a non-entity");
        Check(all.Where(s => s.SpellPrefabGuid.Contains("Missile")).All(s => s.Targets.Count > 0), "a missile without a target");
    }

    static void VoidfiendDrain()
    {
        var g = IlluciaGame(IlluciaContent.CallOfMadness, null, null, null, true);
        var p = g.Player1; var op = g.Player2;
        UsePower(g, p, null);
        Mana(p, 10);
        var second = ToBoard(p, IlluciaContent.Voidfiend);
        var fiends = p.BoardZone.Where(m => m.Card.Id == IlluciaContent.Voidfiend).ToList();
        Check(fiends.Count == 2 && fiends.All(f => !f.HasLifeSteal), "two Voidfiends, no Lifesteal");
        int enemyHp = op.Hero.Health, myHp = p.Hero.Health;
        p.Hero.Damage = 3; myHp = p.Hero.Health;
        int mark = g.PowerHistory.Full.Count;
        EndTurn(g);
        var rows = Rows(g, mark);
        Check(op.Hero.Health == enemyHp - 2 && p.Hero.Health == myHp, "enemy " + (enemyHp - op.Hero.Health) + " stolen, my hero changed by " + (p.Hero.Health - myHp));
        Check(fiends.All(f => f.Health == 3 && f[GameTag.HEALTH] == 3), "Voidfiends " + string.Join(",", fiends.Select(f => f.Health + "/" + f[GameTag.HEALTH]).ToArray()));
        var drains = rows.OfType<PowerHistorySubSpellStart>().Where(s => s.SpellPrefabGuid == DuelsFx.ShadowDrain).ToList();
        Check(drains.Count == 2 && drains.All(d => d.Source == op.Hero.Id) && drains.Select(d => d.Targets.Single()).OrderBy(x => x).SequenceEqual(fiends.Select(f => f.Id).OrderBy(x => x)),
            "drain rows: " + drains.Count + " from " + string.Join(",", drains.Select(d => d.Source + "->" + string.Join("/", d.Targets.Select(x => x.ToString()).ToArray())).ToArray()));
        foreach (var d in drains)
        {
            int start = rows.IndexOf(d), end = IndexOf(rows, e => e is PowerHistorySubSpellEnd, start);
            Check(IndexOf(rows, e => e is PowerHistoryTagChange && ((PowerHistoryTagChange)e).EntityId == op.Hero.Id && ((PowerHistoryTagChange)e).Tag == GameTag.DAMAGE, start) < end, "the damage is not inside the drain");
        }
        // an Immune enemy hero: nothing stolen, no Health gained
        var g2 = IlluciaGame(IlluciaContent.CallOfMadness, null, null, null, true);
        UsePower(g2, g2.Player1, null);
        var f2 = g2.Player1.BoardZone.Last();
        g2.Player2.Hero[GameTag.IMMUNE] = 1;
        int hp2 = g2.Player2.Hero.Health;
        EndTurn(g2);
        Check(g2.Player2.Hero.Health == hp2 && f2.Health == 2, "Immune: hero " + (hp2 - g2.Player2.Hero.Health) + ", Voidfiend " + f2.Health);
        // the AI's Voidfiend drains me
        var g3 = PowerGame(IlluciaContent.Hero, IlluciaContent.CallOfMadness, CardClass.PRIEST, true, true);
        var ai = g3.CurrentPlayer;
        UsePower(g3, ai, null);
        int mine = ai.Opponent.Hero.Health;
        EndTurn(g3);
        Check(ai.Opponent.Hero.Health == mine - 1 && ai.BoardZone.Last().Health == 3, "AI Voidfiend");
    }

    static void NaturesGiftsChoices()
    {
        var g = PowerGame(OmuContent.Hero, OmuContent.NaturesGifts, CardClass.DRUID, false, true);
        var p = g.Player1;
        var all = PowerOptionsBuilder.AllOptions(g, p.Options());
        var power = all.PowerOptionList.FirstOrDefault(o => o.MainOption != null && o.MainOption.EntityId == p.Hero.HeroPower.Id);
        Check(power != null && power.SubOptions.Count == 2 && power.SubOptions.Select(s => s.EntityId).SequenceEqual(p.Hero.HeroPower.ChooseOnePlayables.Select(c => c.Id)),
            "the client gets " + (power == null ? "no option" : power.SubOptions.Count + " sub-options") + " for Nature's Gifts");
        Check(p.Hero.HeroPower.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { OmuContent.RazorClaws, OmuContent.Starlight }), "sub-cards");
        // choice 1 alone: +2 Attack, exactly once, no Spell Damage
        Process(g, p.Options().OfType<HeroPowerTask>().First(o => o.ChooseOne == 1));
        Check(p.Hero.AttackDamage == 2 && p.CurrentSpellPower == 0 && p.Choice == null, "choice 1: attack " + p.Hero.AttackDamage + ", spell damage " + p.CurrentSpellPower);
        Check(p.Options().OfType<HeroPowerTask>().Count() == 0, "the power is still usable after choice 1");
        var heroAttack = p.Options().OfType<HeroAttackTask>().Any();
        Check(heroAttack, "the hero cannot attack after +2 Attack");
        EndTurn(g);
        Check(p.Hero.AttackDamage == 0, "the +2 lasted past the turn");
        // choice 1 with a weapon (3 Attack) and another one-turn buff (+1): 6, and back to 3 next turn
        var g2 = PowerGame(OmuContent.Hero, OmuContent.NaturesGifts, CardClass.DRUID, false, true);
        var p2 = g2.Player1;
        var weapon = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.WEAPON && k.ATK == 3 && k.Power == null).OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        PlayFromHand(g2, p2, ToHand(p2, weapon), null);
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.AddEnchantmentTask(OmuContent.RazorClawsE, SabberStoneCore.Tasks.SimpleTasks.EntityType.HERO), g2, p2, p2.Hero, null);
        Check(p2.Hero.AttackDamage == 5, "setup " + p2.Hero.AttackDamage);
        Mana(p2, 10);
        Process(g2, p2.Options().OfType<HeroPowerTask>().First(o => o.ChooseOne == 1));
        Check(p2.Hero.AttackDamage == 7, "weapon 3 + 2 + 2: " + p2.Hero.AttackDamage);
        NextOwnTurn(g2);   // the weapon's Attack counts on its owner's turn
        Check(p2.Hero.AttackDamage == 3, "next turn only the weapon: " + p2.Hero.AttackDamage);
        // choice 2 alone: Spell Damage +2, no Attack; expires
        var g3 = PowerGame(OmuContent.Hero, OmuContent.NaturesGifts, CardClass.DRUID, false, true);
        var p3 = g3.Player1;
        Process(g3, p3.Options().OfType<HeroPowerTask>().First(o => o.ChooseOne == 2));
        Check(p3.CurrentSpellPower == 2 && p3.Hero.AttackDamage == 0, "choice 2: spell damage " + p3.CurrentSpellPower + ", attack " + p3.Hero.AttackDamage);
        EndTurn(g3);
        Check(p3.CurrentSpellPower == 0, "Spell Damage lasted past the turn");
    }

    static Minion[] CastCombined(Game g, Controller p, string card, ICharacter target)
    {
        var e = ToHand(p, card);
        e[GameTag.CHOOSE_BOTH] = 1;
        Mana(p, 10);
        var opt = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == e && (target == null || o.Target == target));
        Check(opt != null, card + " (combined) cannot be played" + (target == null ? "" : " on " + target.Card.Id));
        Process(g, opt);
        return p.BoardZone.ToArray();
    }

    static void CombinedChooseOneOrder()
    {
        // Wisps of the Old Gods, empty board: seven Wisps, then +2/+2 -> seven 3/3
        var g = OmuGame(OmuContent.HarvestTime);
        var p = g.Player1;
        var board = CastCombined(g, p, "OG_195", null);
        Check(board.Length == 7 && board.All(m => m.Card.Id == "OG_195c" && m.AttackDamage == 3 && m.Health == 3),
            "Wisps: " + string.Join(",", board.Select(m => m.Card.Id + " " + m.AttackDamage + "/" + m.Health).ToArray()));
        // two minions already there: five Wisps, all seven buffed
        var g2 = OmuGame(OmuContent.HarvestTime);
        var p2 = g2.Player1;
        var a = ToBoard(p2, BigMinion(4)); var b = ToBoard(p2, BigMinion(4));
        int aAtk = a.AttackDamage;
        var b2 = CastCombined(g2, p2, "OG_195", null);
        Check(b2.Length == 7 && b2.Count(m => m.Card.Id == "OG_195c") == 5 && b2.Where(m => m.Card.Id == "OG_195c").All(m => m.AttackDamage == 3 && m.Health == 3) && a.AttackDamage == aAtk + 2,
            "Wisps with 2 minions: " + string.Join(",", b2.Select(m => m.Card.Id + " " + m.AttackDamage + "/" + m.Health).ToArray()));
        // a Mycelium card keeps its marker through the deck and the draw
        var g3 = OmuGame(OmuContent.HarvestTime);
        var p3 = g3.Player1;
        var wisps = Create(p3, "OG_195", p3.DeckZone);
        wisps[GameTag.CHOOSE_BOTH] = 1;
        Generic.Draw(p3, wisps);
        Check(wisps.Zone == p3.HandZone && wisps[GameTag.CHOOSE_BOTH] == 1, "the marker did not survive the draw");
        Mana(p3, 10);
        Check(p3.Options().OfType<PlayCardTask>().Count(o => o.Source == wisps) == 1, "a combined card must offer ONE option, not a choice");
        Process(g3, p3.Options().OfType<PlayCardTask>().First(o => o.Source == wisps));
        Check(p3.BoardZone.Count == 7 && p3.BoardZone.All(m => m.AttackDamage == 3), "drawn combined Wisps");
        // Living Roots: 2 damage and two Saplings
        var g4 = OmuGame(OmuContent.HarvestTime);
        var e4 = ToBoard(g4.Player2, BigMinion(6));
        int hp4 = e4.Health;
        CastCombined(g4, g4.Player1, "AT_037", e4);
        Check(e4.Health == hp4 - 2 && g4.Player1.BoardZone.Count(m => m.Card.Id == OmuContent.Sapling) == 2, "Living Roots");
        // Wrath: 3 damage, then 1 damage and a draw, same target
        var g5 = OmuGame(OmuContent.HarvestTime);
        var e5 = ToBoard(g5.Player2, BigMinion(6));
        int hp5 = e5.Health, hand5 = g5.Player1.HandZone.Count;
        CastCombined(g5, g5.Player1, "EX1_154", e5);
        Check(e5.Health == hp5 - 4 && g5.Player1.HandZone.Count == hand5 + 1, "Wrath: damage " + (hp5 - e5.Health) + ", drew " + (g5.Player1.HandZone.Count - hand5));
        // Power of the Wild: option a (Summon a Panther) first, then option b (+1/+1): the Panther is 4/3
        var g6 = OmuGame(OmuContent.HarvestTime);
        var m6 = ToBoard(g6.Player1, BigMinion(4));
        int atk6 = m6.AttackDamage;
        CastCombined(g6, g6.Player1, "EX1_160", null);
        var panther = g6.Player1.BoardZone.FirstOrDefault(m => m.Card.Id != m6.Card.Id);
        Check(m6.AttackDamage == atk6 + 1 && panther != null && panther.AttackDamage == 4 && panther.Health == 3, "Power of the Wild: " + string.Join(",", g6.Player1.BoardZone.Select(m => m.Card.Id + " " + m.AttackDamage + "/" + m.Health).ToArray()));
        // Nourish: 2 Mana Crystals and 3 cards
        var g7 = OmuGame(OmuContent.HarvestTime);
        var p7 = g7.Player1;
        p7.BaseMana = 5; p7.UsedMana = 0;
        int hand7 = p7.HandZone.Count;
        var n7 = ToHand(p7, "EX1_164");
        n7[GameTag.CHOOSE_BOTH] = 1;
        Process(g7, p7.Options().OfType<PlayCardTask>().First(o => o.Source == n7));
        Check(p7.BaseMana == 7 && p7.HandZone.Count == hand7 + 3, "Nourish: mana " + p7.BaseMana + ", hand " + p7.HandZone.Count + " from " + hand7);
        // an ordinary (not combined) Wisps is untouched: choice 1 = seven 1/1
        var g8 = OmuGame(OmuContent.HarvestTime);
        var w8 = ToHand(g8.Player1, "OG_195");
        Mana(g8.Player1, 10);
        Process(g8, g8.Player1.Options().OfType<PlayCardTask>().First(o => o.Source == w8 && o.ChooseOne == 1));
        Check(g8.Player1.BoardZone.Count == 7 && g8.Player1.BoardZone.All(m => m.AttackDamage == 1), "normal Wisps changed");
    }
}
