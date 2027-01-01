using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using EngineCard = SabberStoneCore.Model.Card;
using EngineCards = SabberStoneCore.Model.Cards;

// Synergy-aware drafter for simulated offline Duels opponents.
// Uses only the opponent's own archetype, current deck, passives, record, mode, NPC difficulty, and RNG seed
// (zero knowledge of the player's class, deck, or treasures).
//
// Three layers:
// 1. Hand-reasoned archetype intent (preferred/avoid buckets & passives) + passive->bucket pivot map.
// 2. Live deck count guardrails (prevents dead Dragon/Demon/Beast/Deathrattle/Weapon/Discover/Spell/Manastorm picks).
// 3. Sharpness scaling with wins, Heroic, and Options difficulty (early/Easy bots draft loosely; high-win/Hard bots pick tight).
public static class DuelsBotDrafter
{
    public const string QuelDelarBlade = "LOOTA_842a";
    public const string QuelDelarHilt = "LOOTA_842b";
    public const double HardBrickScore = -60.0;
    public const double SnapPickScore = 400.0;

    private struct DeckProfile
    {
        public int Count, Spells, DamageSpells, Minions, CheapMinions, OneHpMinions, DivineShieldMinions;
        public int DeckWeapons, TotalWeapons, Deathrattles, DeathrattleMinions, Battlecries, Discovers, Secrets;
        public int Beasts, Demons, Dragons, HighCost;
        public double AvgCost, AvgSpellCost;
    }

    public static int ChooseOptionIndex(
        DuelsOpponentCatalog catalog,
        DuelsOpponentArchetype arch,
        RunState state,
        RunOffer offer,
        int targetWins,
        bool heroic,
        string difficultyId,
        int seed)
    {
        if (offer == null || offer.Options == null || offer.Options.Count == 0) return 0;
        if (offer.Options.Count == 1) return 0;

        DeckProfile profile = BuildDeckProfile(state);
        var scores = new double[offer.Options.Count];
        for (int i = 0; i < offer.Options.Count; i++)
            scores[i] = ScoreOption(catalog, arch, state, offer.Kind, offer.Options[i], profile, targetWins);

        // Layer 1: Always snap-pick Quel'Delar completion regardless of sharpness.
        int bestIdx = 0;
        for (int i = 1; i < scores.Length; i++)
            if (scores[i] > scores[bestIdx]) bestIdx = i;
        if (scores[bestIdx] >= SnapPickScore) return bestIdx;

        // Layer 2: Filter out hard bricks whenever at least one non-brick alternative exists.
        var eligible = new List<int>(scores.Length);
        for (int i = 0; i < scores.Length; i++)
            if (scores[i] > HardBrickScore) eligible.Add(i);
        if (eligible.Count == 0)
        {
            double bestBrick = scores.Max();
            for (int i = 0; i < scores.Length; i++)
                if (Math.Abs(scores[i] - bestBrick) < 1e-6) eligible.Add(i);
        }
        if (eligible.Count == 1) return eligible[0];

        // Layer 3: Sharpness scaling (survivorship bias: high-win / Heroic / Hard decks draft tightly).
        double sharpness = Sharpness(targetWins, heroic, difficultyId);
        double maxScore = eligible.Max(i => scores[i]);
        if (sharpness >= 0.85)
        {
            var tied = eligible.Where(i => Math.Abs(scores[i] - maxScore) < 1e-6).ToList();
            return tied.Count == 1 ? tied[0] : tied[StableSeed.Index(seed, tied.Count)];
        }

        double temperature = Math.Max(2.0, (1.0 - sharpness) * 45.0);
        double totalWeight = 0.0;
        var weights = new double[eligible.Count];
        for (int i = 0; i < eligible.Count; i++)
        {
            double w = Math.Exp((scores[eligible[i]] - maxScore) / temperature);
            weights[i] = w;
            totalWeight += w;
        }
        double roll = (StableSeed.Index(seed, 100000) / 100000.0) * totalWeight;
        for (int i = 0; i < eligible.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0.0) return eligible[i];
        }
        return eligible[eligible.Count - 1];
    }

    public static double Sharpness(int wins, bool heroic, string difficultyId)
    {
        double diff = 0.10; // default / hard
        if (string.Equals(difficultyId, "easy", StringComparison.OrdinalIgnoreCase)) diff = -0.25;
        else if (string.Equals(difficultyId, "medium", StringComparison.OrdinalIgnoreCase)) diff = -0.10;
        double raw = 0.25 + 0.06 * Math.Min(10, Math.Max(0, wins)) + (heroic ? 0.15 : 0.0) + diff;
        if (raw < 0.10) return 0.10;
        if (raw > 1.0) return 1.0;
        return raw;
    }

    public static double ScoreOption(
        DuelsOpponentCatalog catalog,
        DuelsOpponentArchetype arch,
        RunState state,
        RunRewardKind kind,
        RunOption option,
        int targetWins = 0)
    {
        return ScoreOption(catalog, arch, state, kind, option, BuildDeckProfile(state), targetWins);
    }

    private static double ScoreOption(
        DuelsOpponentCatalog catalog,
        DuelsOpponentArchetype arch,
        RunState state,
        RunRewardKind kind,
        RunOption option,
        DeckProfile profile,
        int targetWins)
    {
        if (option == null || option.Cards == null || option.Cards.Count == 0) return -100.0;
        switch (kind)
        {
            case RunRewardKind.PassiveTreasure:
                return ScorePassive(arch, state, option.Cards[0], profile);
            case RunRewardKind.ActiveTreasure:
                return ScoreActive(arch, state, option.Cards[0], profile, targetWins);
            case RunRewardKind.Loot:
                return ScoreBucket(catalog, arch, state, option, profile);
            default:
                return 0.0;
        }
    }

    private static double ScorePassive(DuelsOpponentArchetype arch, RunState state, string id, DeckProfile d)
    {
        if (string.IsNullOrEmpty(id)) return -100.0;
        double score = BasePassiveScore(arch?.Style, id);

        if (arch != null)
        {
            if (arch.PreferredPassives != null && arch.PreferredPassives.Contains(id)) score += 35.0;
            if (arch.AvoidPassives != null && arch.AvoidPassives.Contains(id)) score -= 50.0;
        }

        // Structural brick guardrails and deck-count scaling.
        bool hasLunar = state?.Passives != null && state.Passives.Contains("PVPDR_SCH_Passive10");
        bool hasDTotem = state?.Passives != null && state.Passives.Contains("LOOTA_845");
        bool hasSpellDmg = state?.Passives != null && (state.Passives.Contains("PVPDR_SCH_Passive09") || state.Passives.Contains("LOOTA_825"));

        switch (id)
        {
            case "PVPDR_SCH_Passive20": // Dragon Affinity
            case "PVPDR_SCH_Passive21": // Dragonblood
            case "PVPDR_SCH_Passive22": // Dragonbone Ritual
                if (d.Dragons < 3) return -100.0;
                score += Math.Min(25, (d.Dragons - 2) * 8);
                break;
            case "PVPDR_SCH_Passive18": // All Shall Serve (Demon)
                if (d.Demons < 3) return -100.0;
                score += Math.Min(24, (d.Demons - 2) * 7);
                break;
            case "PVPDR_SCH_Passive36": // Starving (Beast)
                if (d.Beasts < 3) return -100.0;
                score += Math.Min(24, (d.Beasts - 2) * 7);
                break;
            case "PVPDR_SCH_Passive10": // Lunar Band (Deathrattle minion)
                if (d.DeathrattleMinions < 3) return -100.0;
                score += Math.Min(28, (d.DeathrattleMinions - 2) * 7) + (hasDTotem && d.DeathrattleMinions >= 4 ? 25 : 0);
                break;
            case "LOOTA_845": // Totem of the Dead (Deathrattle x2, minions + weapons)
                if (d.Deathrattles < 3) return -100.0;
                score += Math.Min(32, (d.Deathrattles - 2) * 8) + (hasLunar && d.DeathrattleMinions >= 4 ? 25 : 0);
                break;
            case "PVPDR_SCH_Passive16": // Pillage the Fallen (Weapon broken)
                if (d.TotalWeapons < 2) return -100.0;
                score += Math.Min(20, (d.TotalWeapons - 1) * 7);
                break;
            case "PVPDR_DMF_Passive01": // Grommash's Armguards (draws weapon from deck)
                if (d.DeckWeapons < 2) return -100.0;
                score += Math.Min(24, (d.DeckWeapons - 1) * 8);
                break;
            case "PVPDR_SCH_Passive34": // Staking A Claim (Discover)
                if (d.Discovers < 2) return -100.0;
                score += Math.Min(20, (d.Discovers - 1) * 7);
                break;
            case "PVPDR_SCH_Passive09": // Robe of the Apprentice (+1 Spell Damage)
                if (d.DamageSpells < 2) score -= 80.0;
                else score += Math.Min(24, (d.DamageSpells - 2) * 6);
                break;
            case "LOOTA_825": // Robe of the Magi (+3 Spell Damage)
                if (d.DamageSpells < 2) score -= 80.0;
                else score += Math.Min(38, (d.DamageSpells - 2) * 9);
                break;
            case "PVPDR_SCH_Passive23": // Fireshaper
                if (d.Spells < 5) score -= 45.0;
                else score += Math.Min(22, (d.Spells - 4) * 3.5) + (hasSpellDmg ? 10 : 0);
                break;
            case "PVPDR_SCH_Passive05": // Rhonin's Scrying Orb
            case "PVPDR_SCH_Passive07": // Robes of Shrinking
                if (d.Spells < 5) score -= 40.0;
                else score += Math.Min(22, (d.Spells - 4) * 3.0);
                break;
            case "PVPDR_SCH_Passive30": // Plaguebringer (spells -2, Overload 1)
                if (d.Spells < 7 || d.AvgSpellCost < 2.5) return -100.0;
                score += Math.Min(26, (d.Spells - 6) * 4.0 + (d.AvgSpellCost - 2.5) * 6.0);
                break;
            case "LOOTA_846": // Battle Totem (double Battlecries)
                if (d.Battlecries < 4) score -= 45.0;
                else score += Math.Min(32, (d.Battlecries - 3) * 6.0);
                break;
            case "PVPDR_SCH_Passive28": // Manastorm (start at 10 mana)
                if (d.AvgCost <= 2.6) return -100.0;
                else if (d.AvgCost >= 3.6 || d.HighCost >= 5) score += 26.0;
                else score -= 12.0;
                break;
            case "PVPDR_SCH_Passive32": // Sandy Surprise (minions <=3 get Stealth)
                if (d.CheapMinions < 3) score -= 50.0;
                else score += Math.Min(22, (d.CheapMinions - 2) * 4.0);
                break;
            case "PVPDR_SCH_Passive39": // The Floor is Lava (1 dmg, +2 atk to 1st minion)
                if (d.OneHpMinions >= 4 || d.DivineShieldMinions >= 3) score -= 50.0;
                break;
            case "LOOTA_828": // Captured Flag (+1/+1)
            case "PVPDR_SCH_Passive19": // Cannibalism
            case "PVPDR_SCH_Passive17": // Recycling
                if (d.Minions < 6) score -= 25.0;
                break;
            case "PVPDR_DMF_Passive02": // Sticky Fingers
                if (d.Discovers >= 2 || d.Secrets >= 2) score += 10.0;
                break;
        }
        return score;
    }

    private static double BasePassiveScore(string style, string id)
    {
        bool aggro = style == "AGGRO" || style == "TEMPO";
        bool control = style == "CONTROL" || style == "COMBO";
        switch (id)
        {
            case "LOOTA_828": return aggro ? 24 : control ? 4 : 18;
            case "PVPDR_SCH_Passive11": return aggro ? 20 : 18;
            case "PVPDR_SCH_Passive14": return aggro ? 20 : 14;
            case "PVPDR_SCH_Passive12": return 18;
            case "PVPDR_SCH_Passive08": return 16;
            case "PVPDR_SCH_Passive06": return aggro ? 18 : 14;
            case "PVPDR_SCH_Passive24": return aggro ? 16 : 12;
            case "LOOTA_831": return control ? 22 : 12;
            case "PVPDR_SCH_Passive15a1": return control ? 18 : 10;
            case "LOOTA_800": return control ? 24 : aggro ? -10 : 10;
            case "LOOTA_832": return 16;
            case "PVPDR_SCH_Passive19": return aggro ? 18 : 10;
            case "PVPDR_SCH_Passive17": return control ? 18 : 8;
            case "PVPDR_SCH_Passive05": return 14;
            case "PVPDR_SCH_Passive07": return 12;
            case "PVPDR_SCH_Passive09": return 10;
            case "LOOTA_825": return 16;
            case "PVPDR_SCH_Passive23": return 12;
            case "LOOTA_846": return 10;
            case "LOOTA_845": return 12;
            case "PVPDR_SCH_Passive10": return 10;
            case "PVPDR_SCH_Passive32": return aggro ? 14 : 0;
            case "PVPDR_SCH_Passive39": return 6;
            case "PVPDR_DMF_Passive02": return 8;
            case "PVPDR_DMF_Passive01": return 10;
            case "PVPDR_SCH_Passive16": return 8;
            case "PVPDR_SCH_Passive28": return control ? 10 : -12;
            default: return 0;
        }
    }

    private static double ScoreActive(DuelsOpponentArchetype arch, RunState state, string id, DeckProfile d, int targetWins)
    {
        if (string.IsNullOrEmpty(id)) return -100.0;
        bool hasBlade = state?.Deck != null && state.Deck.Contains(QuelDelarBlade);
        bool hasHilt = state?.Deck != null && state.Deck.Contains(QuelDelarHilt);
        if ((id == QuelDelarBlade && hasHilt) || (id == QuelDelarHilt && hasBlade))
            return 500.0; // Always forge Quel'Delar!

        string style = arch?.Style;
        bool aggro = style == "AGGRO" || style == "TEMPO";
        bool control = style == "CONTROL" || style == "COMBO";
        int wins = Math.Max(0, state?.BossesDefeated ?? targetWins);
        bool hasManastorm = state?.Passives != null && state.Passives.Contains("PVPDR_SCH_Passive28");

        double score = 10.0;
        switch (id)
        {
            // Quel'Delar pieces (good chance to forge across a run)
            case QuelDelarBlade:
            case QuelDelarHilt:
                score = 28; break;

            // Self-sabotage / high-variance RNG chaos avoided unless forced
            case "LOOTA_822": // Rod of Roasting
            case "PVPDR_SCH_Active49": // Chaos Theory
            case "LOOTA_820": // Aleatoric Cube
            case "LOOTA_839": // Scroll of Confusion
            case "PVPDR_SCH_Active58": // Mindpocalypse
                score = -45; break;

            // Deck-dependent actives
            case "PVPDR_SCH_Active59": // Jaws (minion Deathrattles only)
                score = d.DeathrattleMinions < 3 ? -80 : 18 + Math.Min(20, d.DeathrattleMinions * 3); break;
            case "PVPDR_SCH_Active45": // Butch
                score = d.Beasts < 3 ? -80 : 20 + Math.Min(20, d.Beasts * 3); break;
            case "PVPDR_SCH_Active48": // Clockwork Assistant
                score = d.Spells < 4 ? -30 : 12 + Math.Min(24, d.Spells * 2.5); break;
            case "PVPDR_SCH_Active08": // Party Portal
                score = d.Spells < 5 ? -20 : 18 + Math.Min(20, d.Spells * 2); break;
            case "PVPDR_SCH_Active44": // Amalgamate
                score = d.Minions < 6 ? -30 : 10; break;
            case "PVPDR_SCH_Active30": // Blood Moon
            case "PVPDR_SCH_Active60": // Supercharge
            case "PVPDR_SCH_Active03": // Sow the Seeds
                score = d.Minions < 5 ? -25 : (aggro ? 24 : 14); break;
            case "LOOTA_812": // Boots of Haste
            case "LOOTA_837": // Horn of Cenarius
                score = d.Minions < 5 ? -20 : (hasManastorm ? 30 : 24); break;

            // Scaling actives (only PVPDR_SCH_Active26 receives NPC ScriptDataNum1 in DuelsOpponent.BuildScriptDataNum1;
            // Dungeon Run LOOTA_829/830/817 do not get RunProgressRules for Player 2 in Game.cs)
            case "PVPDR_SCH_Active26": // Loyal Sidekick (Duels)
                score = 16 + Math.Min(20, wins * 2.5); break;
            case "LOOTA_829": // Loyal Sidekick (Dungeon Run)
                score = 10; break;
            case "LOOTA_830": // Shifting Hourglass (Dungeon Run)
                score = 12; break;
            case "LOOTA_817": // Primordial Wand (Dungeon Run)
                score = aggro ? 14 : 10; break;

            // Universally premium Pool 2 & Pool 1 actives
            case "PVPDR_SCH_Active54": // Book of the Dead
            case "LOOTA_843": // THE CANDLE
            case "PVPDR_SCH_Active07": // Wand of Disintegration
            case "PVPDR_SCH_Active53": // LOCUUUUSTS!!!
            case "LOOTA_840": // Wax Rager
            case "PVPDR_SCH_Active56": // Wish
                score = control ? 34 : 26; break;
            case "LOOT_998l": // Wondrous Wand
            case "PVPDR_SCH_Active17": // Hunter's Insight
            case "PVPDR_SCH_Active50": // Loyal Henchman
            case "PVPDR_SCH_Active51": // Hyperblaster
            case "PVPDR_SCH_Active47": // Bubba
            case "PVPDR_SCH_Active52": // Crusty
            case "LOOTA_838": // Dr. Boom's Boombox
            case "PVPDR_SCH_Active05": // Overpowered
                score = 26; break;
            case "PVPDR_SCH_Active25": // Quel'Delar (if directly offered)
                score = 40; break;
            case "PVPDR_SCH_Active61": // Pure Cold
            case "PVPDR_SCH_Active55": // Embers of Ragnaros
            case "PVPDR_SCH_Active14": // Bag of Coins
            case "LOOTA_821": // Vorpal Dagger
                score = aggro ? 24 : 18; break;
            case "PVPDR_SCH_Active11": // Bag of Stuffing
            case "PVPDR_SCH_Active10": // Archmage Staff
            case "PVPDR_YOP_Active02": // Mage Armor
            case "LOOTA_811": // Orb of Destruction
            case "LOOTA_834": // Gloves of Mugging
            case "PVPDR_SCH_Active38": // Spyglass
            case "PVPDR_SCH_Active34": // Detective Murloc Holmes
                score = control ? 24 : (aggro ? 8 : 16); break;
            case "PVPDR_SCH_Active21": // Ancient Reflections
            case "PVPDR_SCH_Active23": // Banana Split
            case "PVPDR_SCH_Active19": // Canopic Jars
            case "PVPDR_SCH_Active29": // Beastly Beauty
            case "PVPDR_SCH_Active20": // Phaoris' Blade
            case "PVPDR_SCH_Active43": // Holy Book
            case "PVPDR_YOP_Active01": // Astral Portal
            case "LOOTA_841": // Portable Forge
                score = 18; break;
            case "LOOTA_826": // Portable Ice Wall
            case "PVPDR_SCH_Active42": // The Exorcisor
            case "PVPDR_SCH_Active27": // Greedy Pickaxe
            case "PVPDR_SCH_Active57": // Necrotic Poison
                score = control ? 14 : 6; break;
            case "LOOTA_847": // Mask of Mimicry
            case "LOOT_998k": // Golden Kobold
            case "LOOTA_805": // Amulet of Domination
            case "LOOTA_813": // Magic Mirror
                score = 8; break;
        }
        return score;
    }

    private static double ScoreBucket(
        DuelsOpponentCatalog catalog,
        DuelsOpponentArchetype arch,
        RunState state,
        RunOption option,
        DeckProfile d)
    {
        double score = 0.0;
        string bucketId = option.BucketId;
        if (!string.IsNullOrEmpty(bucketId))
        {
            if (arch?.PreferredBuckets != null && arch.PreferredBuckets.Contains(bucketId)) score += 35.0;
            if (arch?.AvoidBuckets != null && arch.AvoidBuckets.Contains(bucketId)) score -= 35.0;
            if (bucketId.EndsWith("-group-learning", StringComparison.Ordinal)) score -= 15.0;
        }

        var passives = state?.Passives;
        bool hasManastorm = passives != null && passives.Contains("PVPDR_SCH_Passive28");
        if (passives != null && passives.Count > 0)
        {
            if (!string.IsNullOrEmpty(bucketId) && catalog?.PassiveBuckets != null)
            {
                foreach (string p in passives)
                {
                    IReadOnlyList<string> fed;
                    if (catalog.PassiveBuckets.TryGetValue(p, out fed) && fed.Contains(bucketId))
                        score += 30.0;
                }
            }

            // Live card-level synergy with owned passives across the 3 cards in this bucket.
            foreach (string cid in option.Cards)
            {
                EngineCard card = TryGetCard(cid);
                if (card == null) continue;
                foreach (string p in passives)
                {
                    switch (p)
                    {
                        case "PVPDR_SCH_Passive09": // +1 Spell Damage
                        case "LOOTA_825": // +3 Spell Damage
                            if (IsDamageSpell(card)) score += 10.0;
                            break;
                        case "PVPDR_SCH_Passive23": // Fireshaper
                        case "PVPDR_SCH_Passive05": // Scrying Orb
                        case "PVPDR_SCH_Passive07": // Robes of Shrinking
                            if (card.Type == CardType.SPELL) score += 5.0;
                            break;
                        case "PVPDR_SCH_Passive30": // Plaguebringer
                            if (card.Type == CardType.SPELL && card.Cost >= 3) score += 8.0;
                            break;
                        case "PVPDR_SCH_Passive10": // Lunar Band (minion Deathrattle only)
                            if (card.Type == CardType.MINION && card[GameTag.DEATHRATTLE] > 0) score += 11.0;
                            break;
                        case "LOOTA_845": // Totem of the Dead (all Deathrattles)
                            if (card[GameTag.DEATHRATTLE] > 0) score += 11.0;
                            break;
                        case "PVPDR_SCH_Passive16": // Pillage the Fallen
                        case "PVPDR_DMF_Passive01": // Armguards
                            if (card.Type == CardType.WEAPON) score += 10.0;
                            break;
                        case "PVPDR_SCH_Passive18": // All Shall Serve
                            if (card.IsRace(Race.DEMON)) score += 10.0;
                            break;
                        case "PVPDR_SCH_Passive36": // Starving
                            if (card.IsRace(Race.BEAST)) score += 10.0;
                            break;
                        case "PVPDR_SCH_Passive20": // Dragon Affinity
                        case "PVPDR_SCH_Passive21": // Dragonblood
                        case "PVPDR_SCH_Passive22": // Dragonbone Ritual
                            if (card.IsRace(Race.DRAGON)) score += 10.0;
                            break;
                        case "PVPDR_SCH_Passive32": // Sandy Surprise
                            if (card.Type == CardType.MINION && card.Cost <= 3) score += 6.0;
                            break;
                        case "LOOTA_846": // Battle Totem
                            if (card[GameTag.BATTLECRY] > 0) score += 7.0;
                            break;
                        case "PVPDR_SCH_Passive34": // Staking A Claim
                            if (HasDiscover(card)) score += 9.0;
                            break;
                        case "PVPDR_SCH_Passive39": // The Floor is Lava
                            if (card.Type == CardType.MINION && (card.Health <= 1 || card[GameTag.DIVINE_SHIELD] > 0))
                                score -= 8.0;
                            break;
                    }
                }
            }
        }

        // Curve fit across the 3 offered cards.
        string style = arch?.Style;
        bool aggro = style == "AGGRO" || style == "TEMPO";
        bool control = style == "CONTROL" || style == "COMBO";
        foreach (string cid in option.Cards)
        {
            EngineCard card = TryGetCard(cid);
            if (card == null) continue;
            if (hasManastorm && card.Cost >= 6) score += 8.0;
            else if (aggro && card.Cost >= 7) score -= 9.0;
            else if (control && card.Cost >= 5) score += 3.0;
        }
        return score;
    }

    private static DeckProfile BuildDeckProfile(RunState state)
    {
        var d = new DeckProfile();
        if (state == null) return d;
        double totalCost = 0, totalSpellCost = 0;
        if (state.Deck != null)
        {
            foreach (string id in state.Deck)
            {
                EngineCard c = TryGetCard(id);
                if (c == null) continue;
                d.Count++;
                totalCost += c.Cost;
                if (c.Cost >= 5) d.HighCost++;
                if (c.Type == CardType.SPELL)
                {
                    d.Spells++;
                    totalSpellCost += c.Cost;
                    if (IsDamageSpell(c)) d.DamageSpells++;
                    if (c[GameTag.SECRET] > 0) d.Secrets++;
                }
                else if (c.Type == CardType.MINION)
                {
                    d.Minions++;
                    if (c.Cost <= 3) d.CheapMinions++;
                    if (c.Health <= 1) d.OneHpMinions++;
                    if (c[GameTag.DIVINE_SHIELD] > 0) d.DivineShieldMinions++;
                }
                else if (c.Type == CardType.WEAPON)
                {
                    d.DeckWeapons++;
                    d.TotalWeapons++;
                }
                if (c[GameTag.DEATHRATTLE] > 0)
                {
                    d.Deathrattles++;
                    if (c.Type == CardType.MINION) d.DeathrattleMinions++;
                }
                if (c[GameTag.BATTLECRY] > 0) d.Battlecries++;
                if (HasDiscover(c)) d.Discovers++;
                if (c.IsRace(Race.BEAST)) d.Beasts++;
                if (c.IsRace(Race.DEMON)) d.Demons++;
                if (c.IsRace(Race.DRAGON)) d.Dragons++;
            }
        }
        // Signature treasures are already included in state.Deck by RunEngine.StartDuels, so do not double-count weapons.
        EngineCard hp = TryGetCard(state.HeroPower);
        if (hp != null && hp.Id == "PVPDR_SCH_Roguep1") d.TotalWeapons++;

        d.AvgCost = d.Count > 0 ? totalCost / d.Count : 0.0;
        d.AvgSpellCost = d.Spells > 0 ? totalSpellCost / d.Spells : 0.0;
        return d;
    }

    private static bool IsDamageSpell(EngineCard card) =>
        card.Type == CardType.SPELL && card.IsAffectedBySpellDamage;

    private static bool HasDiscover(EngineCard card) =>
        card[GameTag.DISCOVER] == 1;

    private static EngineCard TryGetCard(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        try { return EngineCards.FromId(id); }
        catch (KeyNotFoundException) { return null; }
    }
}
