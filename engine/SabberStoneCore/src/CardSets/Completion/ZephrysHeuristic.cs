using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.CardSets.Completion
{
    /// <summary>
    /// What Zephrys the Great offers. The game picks three Basic and Classic cards that suit the situation; this is
    /// a deterministic stand-in for that: a list of rules, each of which reads the board and proposes cards in order
    /// of preference. No randomness is used, so the same situation always gives the same three cards.
    ///
    /// The offer is built like this:
    ///   1. every card that wins the game this turn, cheapest first (up to three);
    ///   2. then one card from each remaining rule in turn, in the order of <see cref="Rules"/>, until there are three;
    ///   3. then a fixed fallback list, so the offer is never short.
    /// Only collectible, implemented cards of the Basic and Classic sets (CORE and EXPERT1 in the legacy data) are
    /// offered, and a rule only proposes a card the player can pay for with the mana left after Zephrys.
    /// </summary>
    internal static class ZephrysHeuristic
    {
        /// <summary>The three cards of the wish: always different, never empty while the card pool has three cards.</summary>
        internal static Card[] Pick(Game game, Controller controller)
        {
            var s = new Situation(controller);
            var picks = new List<Card>(3);

            // 1. Winning now beats everything else: all three slots go to lethal cards when there are that many.
            foreach (string id in Lethal(s)) Add(picks, id);

            // 2. One card per rule, round robin, so the offer covers different needs.
            List<string>[] proposals = Rules.Select(rule => rule(s)).ToArray();
            for (int depth = 0; picks.Count < 3 && proposals.Any(list => depth < list.Count); depth++)
                foreach (List<string> list in proposals)
                    if (depth < list.Count) Add(picks, list[depth]);

            // 3. Never an empty or short offer.
            foreach (string id in Fallback) Add(picks, id);
            foreach (Card card in Pool.Value.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
                Add(picks, card.Id);
            return picks.ToArray();
        }

        private static void Add(List<Card> picks, string id)
        {
            if (picks.Count < 3 && Pool.Value.TryGetValue(id, out Card card) && !picks.Any(p => p.IsSameCardAs(card))) picks.Add(card);
        }

        /// <summary>The rules after lethal, in priority order.</summary>
        private static readonly Func<Situation, List<string>>[] Rules =
        {
            BoardClear, Removal, Survival, Wall, Tech, Ramp, Draw, Tempo, NextTurn
        };

        // Used only when the rules did not fill three slots (for example with no mana and a full board).
        private static readonly string[] Fallback =
        {
            "CS2_182", "CS2_023", "CS2_029", "EX1_015", "CS2_231", "CS2_089", "CS2_022"
        };

        // The catalogue the wish draws from. It is card data, the same in every game, so a process-wide cache is safe.
        private static readonly Lazy<Dictionary<string, Card>> Pool = new Lazy<Dictionary<string, Card>>(() =>
            Cards.All.Where(c => (c.Set == CardSet.CORE || c.Set == CardSet.EXPERT1) && c.Collectible && c.Implemented
                    && (c.Type == CardType.MINION || c.Type == CardType.SPELL || c.Type == CardType.WEAPON))
                .ToDictionary(c => c.Id, StringComparer.Ordinal));

        // ------------------------------------------------------------------------------------------------ situation

        /// <summary>The facts the rules read, taken once when the Battlecry resolves.</summary>
        private sealed class Situation
        {
            internal readonly Controller Me;
            internal readonly Hero Hero, EnemyHero;
            internal readonly int Mana;                 // mana left after paying for Zephrys
            internal readonly int SpellPower;
            internal readonly Minion[] Mine, Enemies;   // minions that can be interacted with
            internal readonly bool EnemyTaunt, BoardFull, HeroReady;
            internal readonly Minion[] FaceAttackers;   // friendly minions that may still hit the enemy hero
            internal readonly int BoardDamage;          // damage already available against the enemy hero
            internal readonly int MyHealth, EnemyHealth, EnemyAttack;

            internal Situation(Controller me)
            {
                Me = me;
                Hero = me.Hero;
                EnemyHero = me.Opponent.Hero;
                Mana = Math.Max(0, me.RemainingMana);
                SpellPower = me.CurrentSpellPower;
                Mine = me.BoardZone.Where(m => !m.Untouchable && !m.ToBeDestroyed).ToArray();
                Enemies = me.Opponent.BoardZone.Where(m => !m.Untouchable && !m.ToBeDestroyed).ToArray();
                EnemyTaunt = Enemies.Any(m => m.HasTaunt && !m.HasStealth);
                BoardFull = me.BoardZone.IsFull;
                HeroReady = !Hero.IsFrozen && !Hero.IsExhausted && !Hero.CantAttack;
                FaceAttackers = EnemyTaunt
                    ? new Minion[0]
                    : Mine.Where(m => m.CanAttack && !m.CantAttackHeroes && !m.AttackableByRush).ToArray();
                BoardDamage = FaceAttackers.Sum(Swings)
                    + (!EnemyTaunt && HeroReady && Hero.AttackDamage > 0 ? Hero.AttackDamage : 0);
                MyHealth = Hero.Health + Hero.Armor;
                EnemyHealth = EnemyHero.Health + EnemyHero.Armor;
                EnemyAttack = Enemies.Where(m => !m.IsFrozen).Sum(m => m.AttackDamage)
                    + (EnemyHero.Weapon != null ? EnemyHero.Weapon.AttackDamage : 0);
            }

            internal static int Swings(Minion m) => m.AttackDamage * (m.HasWindfury && m.NumAttacksThisTurn == 0 ? 2 : 1);

            /// <summary>Affordable now, and for a minion there is room on the board.</summary>
            internal bool CanPlay(string id) => CanPlayWith(id, Mana);

            internal bool CanPlayWith(string id, int budget) => Pool.Value.TryGetValue(id, out Card card)
                && card.Cost <= budget && (card.Type != CardType.MINION || !BoardFull);

            internal static int Cost(string id) => Pool.Value.TryGetValue(id, out Card card) ? card.Cost : int.MaxValue;
        }

        private static List<string> None => new List<string>();

        // ------------------------------------------------------------------------------------------------ rule: lethal

        // Damage each card adds against the enemy hero this turn, 0 when it cannot be used that way.
        private static readonly (string Id, Func<Situation, int> Damage)[] Finishers =
        {
            // Burn spells go past Taunt; Spell Damage counts.
            ("EX1_308", s => 4 + s.SpellPower),      // Soulfire
            ("EX1_238", s => 3 + s.SpellPower),      // Lightning Bolt
            ("CS2_075", s => 3 + s.SpellPower),      // Sinister Strike
            ("DS1_185", s => 2 + s.SpellPower),      // Arcane Shot
            ("CS1_130", s => 2 + s.SpellPower),      // Holy Smite
            ("CS2_024", s => 3 + s.SpellPower),      // Frostbolt
            ("EX1_124", s => 4 + s.SpellPower),      // Eviscerate: Combo is on, Zephrys was played first
            ("EX1_241", s => 5 + s.SpellPower),      // Lava Burst
            ("EX1_539", s => (s.Mine.Any(m => m.IsRace(Race.BEAST)) ? 5 : 3) + s.SpellPower),   // Kill Command
            ("CS2_061", s => 2 + s.SpellPower),      // Drain Life
            ("CS2_029", s => 6 + s.SpellPower),      // Fireball
            ("EX1_408", s => (s.Hero.Health <= 12 ? 6 : 4) + s.SpellPower),   // Mortal Strike
            ("CS2_094", s => 3 + s.SpellPower),      // Hammer of Wrath
            ("CS2_012", s => 4 + s.SpellPower),      // Swipe
            ("CS2_093", s => 2 + s.SpellPower),      // Consecration
            ("EX1_173", s => 5 + s.SpellPower),      // Starfire
            ("EX1_624", s => 5 + s.SpellPower),      // Holy Fire
            ("EX1_279", s => 10 + s.SpellPower),     // Pyroblast
            // Charge minions need a free slot and no Taunt in the way.
            ("CS2_171", s => Charge(s, 1)),          // Stonetusk Boar
            ("CS2_173", s => Charge(s, 2)),          // Bluegill Warrior
            ("CS2_124", s => Charge(s, 3)),          // Wolfrider
            ("NEW1_011", s => Charge(s, 4)),         // Kor'kron Elite
            ("CS2_131", s => Charge(s, 2)),          // Stormwind Knight
            ("EX1_116", s => Charge(s, 6)),          // Leeroy Jenkins
            ("CS2_213", s => Charge(s, 5)),          // Reckless Rocketeer
            ("EX1_067", s => Charge(s, 4)),          // Argent Commander
            ("EX1_414", s => Charge(s, 4)),          // Grommash Hellscream
            ("NEW1_010", s => Charge(s, 6)),         // Al'Akir the Windlord: 3 Attack with Windfury
            ("EX1_543", s => Charge(s, 8)),          // King Krush
            // Weapons and hero Attack need a hero that has not attacked and no Taunt in the way.
            ("CS2_005", s => HeroAttack(s, 2)),      // Claw
            ("CS2_105", s => HeroAttack(s, 4)),      // Heroic Strike
            ("EX1_570", s => HeroAttack(s, 4)),      // Bite
            ("CS2_106", s => Weapon(s, 3)),          // Fiery War Axe
            ("CS2_097", s => Weapon(s, 4)),          // Truesilver Champion
            ("CS2_112", s => Weapon(s, 5)),          // Arcanite Reaper
            ("EX1_411", s => Weapon(s, 7)),          // Gorehowl
            // Attack buffs for a board that is already swinging.
            ("CS2_045", s => s.FaceAttackers.Length > 0 ? 3 : HeroAttack(s, 3)),                // Rockbiter Weapon
            ("CS2_087", s => s.FaceAttackers.Length > 0 ? 3 : 0),                               // Blessing of Might
            ("CS2_073", s => s.FaceAttackers.Length > 0 ? 4 : 0),                               // Cold Blood (Combo)
            ("CS2_011", s => 2 * (s.FaceAttackers.Sum(Swing) + (HeroAttack(s, 1) > 0 ? 1 : 0))),   // Savage Roar
            ("CS2_046", s => 3 * s.FaceAttackers.Sum(Swing)),                                   // Bloodlust
        };

        private static int Swing(Minion m) => m.HasWindfury && m.NumAttacksThisTurn == 0 ? 2 : 1;
        private static int Charge(Situation s, int damage) => s.EnemyTaunt || s.BoardFull ? 0 : damage;
        private static int HeroAttack(Situation s, int bonus) => s.EnemyTaunt || !s.HeroReady ? 0 : bonus;
        // A new weapon replaces the Attack the hero already brings, which BoardDamage has counted.
        private static int Weapon(Situation s, int attack) =>
            s.EnemyTaunt || !s.HeroReady ? 0 : Math.Max(0, attack - s.Hero.AttackDamage);

        /// <summary>
        /// Rule 1, lethal: the enemy hero's Health and Armor, minus what the board already deals, can be covered by
        /// one affordable burn spell, Charge minion, weapon or Attack buff. Cheapest first. Nothing is proposed
        /// when the board alone already wins, or when the enemy hero is Immune.
        /// </summary>
        private static List<string> Lethal(Situation s)
        {
            int missing = s.EnemyHealth - s.BoardDamage;
            if (missing <= 0 || s.EnemyHero.IsImmune) return None;
            return Finishers.Where(f => s.CanPlay(f.Id) && f.Damage(s) >= missing)
                .OrderBy(f => Situation.Cost(f.Id)).Select(f => f.Id).ToList();
        }

        // ------------------------------------------------------------------------------------------------ rule: board clear

        private static bool Dies(Minion m, int damage) => !m.HasDivineShield && !m.IsImmune && m.Health <= damage;

        // Enemy minions killed minus friendly minions killed, for each mass removal card.
        private static readonly (string Id, Func<Situation, int> Net)[] Clears =
        {
            ("EX1_400", s => s.Enemies.Count(m => Dies(m, 1 + s.SpellPower)) - s.Mine.Count(m => Dies(m, 1 + s.SpellPower))),   // Whirlwind
            ("EX1_129", s => s.Enemies.Count(m => Dies(m, 1 + s.SpellPower))),      // Fan of Knives
            ("EX1_259", s => s.Enemies.Count(m => Dies(m, 2 + s.SpellPower))),      // Lightning Storm (2-3: count 2)
            ("CS2_093", s => s.Enemies.Count(m => Dies(m, 2 + s.SpellPower))),      // Consecration
            ("CS2_062", s => s.MyHealth <= 3 + s.SpellPower ? 0                     // Hellfire also hits my side
                : s.Enemies.Count(m => Dies(m, 3 + s.SpellPower)) - s.Mine.Count(m => Dies(m, 3 + s.SpellPower))),
            ("CS1_112", s => s.Enemies.Count(m => Dies(m, 2 + s.SpellPower))),      // Holy Nova
            ("EX1_407", s => s.Enemies.Length - s.Mine.Length - 1),                 // Brawl: one minion survives
            ("CS2_028", s => s.Enemies.Count(m => Dies(m, 2 + s.SpellPower))),      // Blizzard
            ("CS2_032", s => s.Enemies.Count(m => Dies(m, 4 + s.SpellPower))),      // Flamestrike
            ("EX1_312", s => s.Enemies.Length - s.Mine.Length),                     // Twisting Nether
        };

        /// <summary>
        /// Rule 2, board clear: the opponent has three or more minions. The affordable mass removal that kills the
        /// most enemy minions net of my own losses comes first; ties go to the cheaper card. A card that would not
        /// come out ahead is not proposed.
        /// </summary>
        private static List<string> BoardClear(Situation s)
        {
            if (s.Enemies.Length < 3) return None;
            return Clears.Where(c => s.CanPlay(c.Id) && c.Net(s) > 0)
                .OrderByDescending(c => c.Net(s)).ThenBy(c => Situation.Cost(c.Id)).Select(c => c.Id).ToList();
        }

        // ------------------------------------------------------------------------------------------------ rule: removal

        // Single-target answers in order of preference, each with the minions it works on.
        private static readonly (string Id, bool Spell, Func<Situation, Minion, bool> Works)[] Answers =
        {
            ("CS1_113", true, (s, t) => true),                              // Mind Control
            ("CS2_108", true, (s, t) => t.Damage > 0),                      // Execute
            ("EX1_622", true, (s, t) => t.AttackDamage >= 5),               // Shadow Word: Death
            ("CS2_234", true, (s, t) => t.AttackDamage <= 3),               // Shadow Word: Pain
            ("EX1_005", false, (s, t) => t.AttackDamage >= 7),              // Big Game Hunter
            ("EX1_617", false, (s, t) => s.Enemies.Length == 1),            // Deadly Shot: random, so only when alone
            ("EX1_246", true, (s, t) => true),                              // Hex
            ("CS2_022", true, (s, t) => true),                              // Polymorph
            ("EX1_002", false, (s, t) => t.HasTaunt),                       // The Black Knight
            ("CS2_076", true, (s, t) => true),                              // Assassinate
            ("EX1_309", true, (s, t) => true),                              // Siphon Soul
            ("CS2_029", true, (s, t) => Dies(t, 6 + s.SpellPower)),         // Fireball
            ("CS2_057", true, (s, t) => Dies(t, 4 + s.SpellPower)),         // Shadow Bolt
            ("EX1_581", true, (s, t) => true),                              // Sap
            ("EX1_382", false, (s, t) => t.AttackDamage >= 4),              // Aldor Peacekeeper
        };

        /// <summary>The opponent's biggest minion, when it is big: 5 or more Attack, or Attack plus Health of 9 or more.</summary>
        private static Minion Threat(Situation s)
        {
            Minion biggest = s.Enemies.OrderByDescending(m => m.AttackDamage + m.Health).ThenBy(m => m.ZonePosition)
                .FirstOrDefault();
            return biggest != null && (biggest.AttackDamage >= 5 || biggest.AttackDamage + biggest.Health >= 9)
                ? biggest : null;
        }

        /// <summary>
        /// Rule 3, single-target removal: the opponent has a big minion (see <see cref="Threat"/>). Answers that work
        /// on that minion are proposed in order of preference. A minion with Stealth cannot be targeted at all, and
        /// one that spells cannot target only leaves the Battlecry and random answers.
        /// </summary>
        private static List<string> Removal(Situation s)
        {
            Minion threat = Threat(s);
            if (threat == null) return None;
            bool targetable = !threat.HasStealth;
            return Answers.Where(a => s.CanPlay(a.Id) && a.Works(s, threat)
                    && (a.Id == "EX1_617" || targetable && (!a.Spell || !threat.CantBeTargetedBySpells)))
                .Select(a => a.Id).ToList();
        }

        // ------------------------------------------------------------------------------------------------ rule: survival

        private static bool InDanger(Situation s) => s.MyHealth <= 12 || s.EnemyAttack >= s.MyHealth;

        private static int Heal(Situation s, int amount) => s.Me.RestoreToDamage ? 0 : Math.Min(amount, s.Hero.Damage);

        // Health or Armor each card gives my hero.
        private static readonly (string Id, Func<Situation, int> Gain)[] Lifelines =
        {
            ("EX1_561", s => s.Hero.Health < 15 ? 15 - s.Hero.Health : 0),  // Alexstrasza
            ("EX1_354", s => Heal(s, 8)),                                   // Lay on Hands
            ("CS2_007", s => Heal(s, 8)),                                   // Healing Touch
            ("EX1_289", s => s.Enemies.Length > 0 ? 8 : 0),                 // Ice Barrier: needs an attack to trigger
            ("CS2_088", s => Heal(s, 6)),                                   // Guardian of Kings
            ("CS2_089", s => Heal(s, 6)),                                   // Holy Light
            ("EX1_606", s => 5),                                            // Shield Block
            ("EX1_624", s => Heal(s, 5)),                                   // Holy Fire
            ("NEW1_008", s => Heal(s, 5)),                                  // Ancient of Lore
            ("EX1_583", s => Heal(s, 4)),                                   // Priestess of Elune
            ("EX1_570", s => 4),                                            // Bite
            ("CS2_117", s => Heal(s, 3)),                                   // Earthen Ring Farseer
            ("CS2_005", s => 2),                                            // Claw
            ("EX1_011", s => Heal(s, 2)),                                   // Voodoo Doctor
        };

        /// <summary>
        /// Rule 4, healing and Armor: my hero has 12 or less Health and Armor, or the opponent's board can kill it
        /// next turn. The affordable card that gives the most comes first; ties go to the cheaper card. Healing is
        /// worth nothing while my restores deal damage instead (Auchenai Soulpriest).
        /// </summary>
        private static List<string> Survival(Situation s)
        {
            if (!InDanger(s)) return None;
            return Lifelines.Where(l => s.CanPlay(l.Id) && l.Gain(s) > 0)
                .OrderByDescending(l => l.Gain(s)).ThenBy(l => Situation.Cost(l.Id)).Select(l => l.Id).ToList();
        }

        // Taunt minions, biggest first.
        private static readonly string[] Walls =
        {
            "EX1_383", "EX1_032", "EX1_250", "CS2_179", "EX1_396", "CS2_125", "CS2_121", "EX1_405"
        };

        /// <summary>
        /// Rule 5, a wall: my hero is in danger (as in rule 4) and the opponent has minions to stop. The biggest
        /// affordable Taunt minion comes first.
        /// </summary>
        private static List<string> Wall(Situation s) =>
            InDanger(s) && s.Enemies.Length > 0 ? Walls.Where(s.CanPlay).ToList() : None;

        // ------------------------------------------------------------------------------------------------ rule: tech

        /// <summary>Rule 6, weapon removal: the opponent has a weapon equipped. Harrison Jones before the Ooze.</summary>
        private static List<string> Tech(Situation s) => s.EnemyHero.Weapon != null
            ? new[] { "EX1_558", "EX1_066" }.Where(s.CanPlay).ToList() : None;

        // ------------------------------------------------------------------------------------------------ rules: ramp, draw, tempo

        /// <summary>
        /// Rule 7, ramp: Wild Growth or Nourish while I have fewer than ten Mana Crystals; Innervate when I am out of
        /// mana but still hold cards to spend it on.
        /// </summary>
        private static List<string> Ramp(Situation s)
        {
            var ramp = new List<string>();
            if (s.Me.BaseMana < 10) ramp.AddRange(new[] { "CS2_013", "EX1_164" }.Where(s.CanPlay));
            if (s.Mana == 0 && s.Me.HandZone.Count > 0 && s.CanPlay("EX1_169")) ramp.Add("EX1_169");
            return ramp;
        }

        // Card draw and how many cards each one draws, most first.
        private static readonly (string Id, int Cards)[] Drawers =
        {
            ("CS2_077", 4), ("EX1_354", 3), ("EX1_164", 3), ("CS2_023", 2), ("NEW1_008", 2), ("CS2_147", 1), ("EX1_015", 1)
        };

        /// <summary>
        /// Rule 8, card draw: the most cards I can afford, as long as the deck holds them (no fatigue) and the hand
        /// has room for them and for the wished card itself.
        /// </summary>
        private static List<string> Draw(Situation s) => Drawers
            .Where(d => s.CanPlay(d.Id) && s.Me.DeckZone.Count >= d.Cards && s.Me.HandZone.Count + d.Cards <= 10)
            .Select(d => d.Id).ToList();

        // Strong bodies, most expensive first: the best minion to put on the board for a given amount of mana.
        private static readonly string[] Bodies =
        {
            "EX1_572", "EX1_562", "EX1_383", "NEW1_038", "EX1_178", "CS2_222", "EX1_016", "EX1_110", "EX1_032", "CS2_200",
            "EX1_028", "CS2_187", "CS2_182", "CS2_179", "EX1_020", "CS2_125", "NEW1_019", "CS2_172", "EX1_008", "CS2_065",
            "CS2_231"
        };

        /// <summary>Rule 9, tempo: the biggest minion I can pay for right now.</summary>
        private static List<string> Tempo(Situation s) => Bodies.Where(s.CanPlay).ToList();

        /// <summary>
        /// Rule 10, next turn: with little or no mana left, the best cards for the mana I will have next turn
        /// (one more Mana Crystal, at most ten): a minion first, then card draw.
        /// </summary>
        private static List<string> NextTurn(Situation s)
        {
            int next = Math.Min(10, s.Me.BaseMana + 1);
            if (next <= s.Mana) return None;
            return Bodies.Where(id => s.CanPlayWith(id, next)).Take(1)
                .Concat(Drawers.Where(d => s.CanPlayWith(d.Id, next)).Select(d => d.Id).Take(1))
                .Concat(Bodies.Where(id => s.CanPlayWith(id, next)).Skip(1)).ToList();
        }
    }
}
