using System;
using System.Collections.Generic;

namespace SoloStoneMods.Duels.Core.Buckets
{
    /// <summary>0.25: names of the client's bucket-title cards (data\duels_bucket_labels.tsv; the loot screen shows the label card's
    /// name as the bucket title) and the labels that describe a bucket by what its cards DO, for titles that follow the content.</summary>
    public static class BucketLabels
    {
        /// <summary>Unused original label renamed (DuelsCardText custom name) for the 0.25 empty bucket.</summary>
        public const string Empty = "PVPDR_Duels_Buckets_Blacklist";
        public const string EmptyName = "Empty Bucket (no cards)";
        /// <summary>Unused original label renamed for the 0.25 Fabled bucket.</summary>
        public const string Fabled = "PVPDR_Duels_Buckets_NAuctionHs";
        public const string FabledName = "Fabled";
        /// <summary>0.31: unused original label renamed for a bucket that breaks a deck condition the run meets (DeckConditions).</summary>
        public const string Breaks = "PVPDR_Duels_Buckets_NBarensCht";
        public const string BreaksName = "Breaks Your Deck!";

        public static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "PVPDR_Duels_Buckets_Aggro", "No Retreat!" },
            { "PVPDR_Duels_Buckets_Armor", "Iron and Steel" },
            { "PVPDR_Duels_Buckets_Balance", "Balance" },
            { "PVPDR_Duels_Buckets_Beast", "Beasts" },
            { "PVPDR_Duels_Buckets_Beasts", "Beasts" },
            { "PVPDR_Duels_Buckets_Big", "All Might" },
            { "PVPDR_Duels_Buckets_Blacklist", "Blacklist" },
            { "PVPDR_Duels_Buckets_DBeasts", "Deathly Beasts" },
            { "PVPDR_Duels_Buckets_DHBig", "Overwhelm" },
            { "PVPDR_Duels_Buckets_DHControl", "Divide and Conquer" },
            { "PVPDR_Duels_Buckets_DHFurusFel", "Furious Fel" },
            { "PVPDR_Duels_Buckets_DHNaga", "Nasty Nagas" },
            { "PVPDR_Duels_Buckets_DHRelic", "Relic Hunter" },
            { "PVPDR_Duels_Buckets_DHSoulFrag", "Soul Strategy" },
            { "PVPDR_Duels_Buckets_DHToken", "Fearless" },
            { "PVPDR_Duels_Buckets_DHWeapon", "Whirling Weapons" },
            { "PVPDR_Duels_Buckets_DH_DR", "Razerrattle" },
            { "PVPDR_Duels_Buckets_DMana", "Mana Growth" },
            { "PVPDR_Duels_Buckets_Deathrattl", "Deathly Minions" },
            { "PVPDR_Duels_Buckets_Enrage", "Enrage" },
            { "PVPDR_Duels_Buckets_Face", "The Best Defense..." },
            { "PVPDR_Duels_Buckets_Feral", "Feral" },
            { "PVPDR_Duels_Buckets_HAHHHHRATS", "AHHHH RATS!!!!" },
            { "PVPDR_Duels_Buckets_HNaga", "Beasts of the Deep" },
            { "PVPDR_Duels_Buckets_H_GT", "Green Thumb" },
            { "PVPDR_Duels_Buckets_HonorableR", "Honorable Recruits" },
            { "PVPDR_Duels_Buckets_IceCold", "Ice Cold" },
            { "PVPDR_Duels_Buckets_LittleBite", "Little Bites" },
            { "PVPDR_Duels_Buckets_MFire", "Fire!!!" },
            { "PVPDR_Duels_Buckets_MFrost", "Frost" },
            { "PVPDR_Duels_Buckets_MHP", "Hero Power" },
            { "PVPDR_Duels_Buckets_MMechs", "Mecha Magic!" },
            { "PVPDR_Duels_Buckets_MNaga", "Naga Power" },
            { "PVPDR_Duels_Buckets_MSecret", "Enigmas" },
            { "PVPDR_Duels_Buckets_MSpellPowe", "Path to Power" },
            { "PVPDR_Duels_Buckets_MSpells", "More Spells!" },
            { "PVPDR_Duels_Buckets_NAuctionHs", "Auction House" },
            { "PVPDR_Duels_Buckets_NBarensCht", "Barrens Chat" },
            { "PVPDR_Duels_Buckets_NBattlecry", "Battlecries and Combos" },
            { "PVPDR_Duels_Buckets_NCute", "Why? Why Not?" },
            { "PVPDR_Duels_Buckets_NDeathratt", "Deathrattle" },
            { "PVPDR_Duels_Buckets_NDefense", "Natural Defense" },
            { "PVPDR_Duels_Buckets_NDisruptor", "Mischief Makers" },
            { "PVPDR_Duels_Buckets_NDragons", "Dragons" },
            { "PVPDR_Duels_Buckets_NDraw", "Draw!" },
            { "PVPDR_Duels_Buckets_NFace", "Shock Troops" },
            { "PVPDR_Duels_Buckets_NHeroPower", "Hero Power" },
            { "PVPDR_Duels_Buckets_NHighCost", "Bruisers" },
            { "PVPDR_Duels_Buckets_NLiveToWin", "Live to Win" },
            { "PVPDR_Duels_Buckets_NLowCost", "Underlings" },
            { "PVPDR_Duels_Buckets_NMedCost", "Followers" },
            { "PVPDR_Duels_Buckets_NMenagerie", "Menagerie" },
            { "PVPDR_Duels_Buckets_NTaunt", "Taunt" },
            { "PVPDR_Duels_Buckets_Naga", "Down where it's wetter" },
            { "PVPDR_Duels_Buckets_PBuffs", "Strength Within" },
            { "PVPDR_Duels_Buckets_PControl", "In Control" },
            { "PVPDR_Duels_Buckets_PDivineDty", "Divine Duty" },
            { "PVPDR_Duels_Buckets_PDragon", "Dragons" },
            { "PVPDR_Duels_Buckets_PHealing", "Curatives" },
            { "PVPDR_Duels_Buckets_PMech", "Divine Engines" },
            { "PVPDR_Duels_Buckets_PMind", "What's Mind is Mine" },
            { "PVPDR_Duels_Buckets_PShadow", "Shadows" },
            { "PVPDR_Duels_Buckets_PShenaniga", "Visions" },
            { "PVPDR_Duels_Buckets_PSilence", "Silence" },
            { "PVPDR_Duels_Buckets_PSummon", "Summoning" },
            { "PVPDR_Duels_Buckets_PaBuffs", "Blessings" },
            { "PVPDR_Duels_Buckets_PaControl", "Peacekeepers" },
            { "PVPDR_Duels_Buckets_PaDivine", "Holy Warriors" },
            { "PVPDR_Duels_Buckets_PaDragon", "Dragons" },
            { "PVPDR_Duels_Buckets_PaHealing", "Caretaking" },
            { "PVPDR_Duels_Buckets_PaMid", "Veterans" },
            { "PVPDR_Duels_Buckets_PaSecrets", "Secret Whispers" },
            { "PVPDR_Duels_Buckets_PaSlver", "The Silver Hand" },
            { "PVPDR_Duels_Buckets_Pnaga", "Holy Mackerel" },
            { "PVPDR_Duels_Buckets_RAggro", "Swift Strikes" },
            { "PVPDR_Duels_Buckets_RCombo", "Combos" },
            { "PVPDR_Duels_Buckets_RDeathratl", "Deathrattle" },
            { "PVPDR_Duels_Buckets_RNaga", "Sea Scoundrels" },
            { "PVPDR_Duels_Buckets_RRemoval", "Sneaky Tricks" },
            { "PVPDR_Duels_Buckets_RSI7", "SI:7" },
            { "PVPDR_Duels_Buckets_RStealth", "Shadow Agents" },
            { "PVPDR_Duels_Buckets_RWeapon", "Mercenaries" },
            { "PVPDR_Duels_Buckets_RWeaponBuf", "Thieves' Tools" },
            { "PVPDR_Duels_Buckets_Removal", "Clobber 'Em!" },
            { "PVPDR_Duels_Buckets_Rshenan", "Light Fingers" },
            { "PVPDR_Duels_Buckets_SElement", "Invoke the Elements" },
            { "PVPDR_Duels_Buckets_Secret", "Traps and Trappers" },
            { "PVPDR_Duels_Buckets_ShAggro", "Elemental Assault" },
            { "PVPDR_Duels_Buckets_ShControl", "Hexes and Vexes" },
            { "PVPDR_Duels_Buckets_ShDraw", "Wisdom" },
            { "PVPDR_Duels_Buckets_ShMurlocs", "From the Deep" },
            { "PVPDR_Duels_Buckets_ShOverload", "Overloaded!" },
            { "PVPDR_Duels_Buckets_ShSpellDmg", "Spells Unleashed" },
            { "PVPDR_Duels_Buckets_ShTotems", "Totems" },
            { "PVPDR_Duels_Buckets_ShWeapon", "Sacred Weapons" },
            { "PVPDR_Duels_Buckets_Sswarm", "Al Dente" },
            { "PVPDR_Duels_Buckets_Taunt", "Taunt" },
            { "PVPDR_Duels_Buckets_Tokens", "Nature's Army" },
            { "PVPDR_Duels_Buckets_WControl", "In Control" },
            { "PVPDR_Duels_Buckets_WDeathratt", "Sacrifice" },
            { "PVPDR_Duels_Buckets_WDemons", "Demons" },
            { "PVPDR_Duels_Buckets_WDiscard", "Discard" },
            { "PVPDR_Duels_Buckets_WMenagerie", "Menagerie" },
            { "PVPDR_Duels_Buckets_WMurloc", "Chum Bucket" },
            { "PVPDR_Duels_Buckets_WPainZoo", "Pain" },
            { "PVPDR_Duels_Buckets_WRush", "Rush" },
            { "PVPDR_Duels_Buckets_WSoulF", "Soul Exploits" },
            { "PVPDR_Duels_Buckets_WZoo", "Swarming" },
            { "PVPDR_Duels_Buckets_Weapon", "Arsenal" },
            { "PVPDR_Duels_Buckets_WrARRRRRRG", "ARRRRRRG!" },
        };

        public static string NameOf(string label)
        {
            if (label == Empty) return EmptyName;
            if (label == Fabled) return FabledName;
            if (label == Breaks) return BreaksName;
            string n; return label != null && Names.TryGetValue(label, out n) ? n : null;
        }

        /// <summary>Function labels: what a bucket's cards do -> original labels ("CLASS:label" only for that class, then generic).</summary>
        public static readonly Dictionary<string, string[]> ByFunction = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "removal", new[] { "ROGUE:PVPDR_Duels_Buckets_RRemoval", "SHAMAN:PVPDR_Duels_Buckets_ShControl", "PALADIN:PVPDR_Duels_Buckets_PaControl", "DEMONHUNTER:PVPDR_Duels_Buckets_DHControl", "PVPDR_Duels_Buckets_Removal" } },
            { "aoe", new[] { "PVPDR_Duels_Buckets_PControl", "PVPDR_Duels_Buckets_WControl" } },
            { "draw", new[] { "SHAMAN:PVPDR_Duels_Buckets_ShDraw", "PVPDR_Duels_Buckets_NDraw" } },
            { "defense", new[] { "PVPDR_Duels_Buckets_NDefense", "PVPDR_Duels_Buckets_Taunt" } },
            { "heal", new[] { "PALADIN:PVPDR_Duels_Buckets_PaHealing", "PVPDR_Duels_Buckets_PHealing", "PVPDR_Duels_Buckets_NLiveToWin" } },
            { "early", new[] { "ROGUE:PVPDR_Duels_Buckets_RAggro", "SHAMAN:PVPDR_Duels_Buckets_ShAggro", "PVPDR_Duels_Buckets_NLowCost", "PVPDR_Duels_Buckets_Aggro" } },
            { "mid", new[] { "PALADIN:PVPDR_Duels_Buckets_PaMid", "PVPDR_Duels_Buckets_NMedCost" } },
            { "big", new[] { "DEMONHUNTER:PVPDR_Duels_Buckets_DHBig", "PVPDR_Duels_Buckets_NHighCost", "PVPDR_Duels_Buckets_Big" } },
            { "finisher", new[] { "PVPDR_Duels_Buckets_NFace", "PVPDR_Duels_Buckets_Face" } },
            { "buff", new[] { "PALADIN:PVPDR_Duels_Buckets_PaBuffs", "PVPDR_Duels_Buckets_PBuffs" } },
            { "armor", new[] { "PVPDR_Duels_Buckets_Armor" } },
            { "weapon", new[] { "ROGUE:PVPDR_Duels_Buckets_RWeapon", "SHAMAN:PVPDR_Duels_Buckets_ShWeapon", "DEMONHUNTER:PVPDR_Duels_Buckets_DHWeapon", "PVPDR_Duels_Buckets_Weapon" } },
            { "summon", new[] { "PVPDR_Duels_Buckets_PSummon", "PVPDR_Duels_Buckets_WZoo" } },
            { "generate", new[] { "ROGUE:PVPDR_Duels_Buckets_Rshenan", "PVPDR_Duels_Buckets_PShenaniga" } },
            { "discover", new[] { "PVPDR_Duels_Buckets_PShenaniga" } },
            { "spell", new[] { "PVPDR_Duels_Buckets_MSpells" } },
            { "value", new[] { "PVPDR_Duels_Buckets_NDisruptor", "PVPDR_Duels_Buckets_NMenagerie" } },
        };
    }
}
