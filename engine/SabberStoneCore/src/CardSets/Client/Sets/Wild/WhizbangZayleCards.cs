using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.CardSets.Client.Sets.Wild.Dragons;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Prebuilt-deck legendaries (BOT_914 Whizbang the Wonderful, DAL_800 Zayle, Shadow Cloak, TOY_700 Splendiferous Whizbang)
    /// and all 11 Splendiferous Whizbang Experimental Start-of-Game deck banners and tokens (TOY_700t*).
    /// Command the Elements (SW_031 questline) for Quest Accepted! (TOY_700t14) is registered by StormwindQuestlines.
    /// Registered via WildModules so they never enter StandardSets or legacy random pools.
    /// </summary>
    internal static class WhizbangZayleCards
    {
        private static readonly (int Dbf, string Id)[] ExperimentalAnnouncements =
        {
            (106243, "TOY_700t1"),  // Nonuplet Deck (Priest)
            (106244, "TOY_700t2"),  // Rainbow Deck (Death Knight)
            (106245, "TOY_700t3"),  // Deck of Treasures (Rogue)
            (106246, "TOY_700t4"),  // Shrunken Deck (Warlock)
            (106249, "TOY_700t7"),  // Deck of Discovery (Druid)
            (106250, "TOY_700t8"),  // Questing Deck (Shaman)
            (106251, "TOY_700t9"),  // Deck of Wishes (Demon Hunter)
            (106252, "TOY_700t10"), // Deck of Heroes (Paladin)
            (106253, "TOY_700t11"), // Deck of Legends (Hunter)
        };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // Collectible prebuilt-deck minions (vanilla 4/5 or 3/2 if generated mid-match) and their UI override heroes.
            register(50477, "BOT_914", Plain);
            register(51391, "BOT_914h", Plain);
            register(56047, "DAL_800", Plain);
            register(56963, "DAL_800h", Plain);
            register(104819, "TOY_700", Plain);
            register(104823, "TOY_700h", Plain);

            // 9 pure-announcement Experimental Start-of-Game banners (their twists live in the rolled decklists).
            foreach (var (dbf, id) in ExperimentalAnnouncements)
            {
                register(dbf, id, card =>
                {
                    Plain(card);
                    StartOfGameRules.Declare(card, _ => { });
                });
            }

            // TOY_700t12 (Warrior — Deck of Villains): Your Lackeys cost (0) this game.
            register(108932, "TOY_700t12", card =>
            {
                Plain(card);
                StartOfGameRules.Declare(card, source =>
                {
                    var actor = Enchantment.GetInstance(source.Controller, source, source.Controller, Cards.FromId("TOY_700t12e"));
                    actor.Power.Aura?.Activate(actor);
                });
            });
            register(129314, "TOY_700t12e", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HAND, Effects.SetCost(0))
                    {
                        Condition = new SelfCondition(p => DragonsModules.IsLackey(p.Card))
                    }
                };
            });

            // TOY_700t6 (Mage — Wonderful Deck): Cards in this deck transform into random playable cards each turn in hand.
            register(106248, "TOY_700t6", card =>
            {
                Plain(card);
                StartOfGameRules.Declare(card, source =>
                {
                    int openingMana = UpcomingTurnMana(source.Controller);
                    foreach (var held in source.Controller.HandZone.Where(c => c.Card.Id == "TOY_700t13").ToArray())
                        MorphIntoPlayable(source.Game, source.Controller, held, null, openingMana);
                });
            });

            // TOY_700t13 (Morphing Card): Each turn in hand (and when drawn), transform into a random playable Mage or Neutral card costing (1) less.
            register(106486, "TOY_700t13", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = new Power
                {
                    // Fallback if somehow cast directly: add a random playable Mage or Neutral card costing (1) less.
                    PowerTask = new CustomTask((g, c, s, t, k) =>
                    {
                        var picked = PickMorphTarget(g, c, Math.Max(0, c.RemainingMana));
                        if (picked == null || c.HandZone.IsFull) return;
                        var created = Entity.FromCard(c, picked, new EntityData { [GameTag.ZONE] = (int)Zone.HAND, [GameTag.DISPLAYED_CREATOR] = s.Id });
                        Generic.AddHandPhase(c, created);
                        if (created.Zone == c.HandZone)
                            HandProgressRules.EnrollHeldForm(created, "TOY_700t13e");
                    }),
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.TURN_START)
                        {
                            TriggerSource = TriggerSource.FRIENDLY,
                            TriggerActivation = TriggerActivation.HAND,
                            SingleTask = new CustomTask(ShiftMorphingCardAtTurnStart)
                        },
                        new Trigger(TriggerType.DRAW)
                        {
                            TriggerSource = TriggerSource.SELF,
                            TriggerActivation = TriggerActivation.HAND,
                            SingleTask = new CustomTask((g, c, s, t, k) =>
                            {
                                if (g.Step == Step.BEGIN_DRAW || g.Step == Step.BEGIN_MULLIGAN) return;
                                ShiftMorphingCardOnDraw(g, c, s, t, k);
                            })
                        })
                };
            });
            register(106493, "TOY_700t13e", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.CopyHandTrigger = true;
                card.ExpiresOnHandExit = true;
                card.Power = new Power
                {
                    RetainInHeldForm = true,
                    Enchant = new Enchant(Effects.ReduceCost(1), new Effect(GameTag.SHIFTING, EffectOperator.SET, 1)),
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask(ShiftMorphingCardAtTurnStart)
                    }
                };
            });

            // TOY_700t (Moment of Discovery): Discover a Druid spell, a Druid minion, or a Neutral minion you can afford to play.
            register(105092, "TOY_700t", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = new Power
                {
                    PowerTask = new DecisionSpellTask("client/TOY_700t/v1",
                        new DiscoverThenContinueTask((g, c, s, k) => MomentOfDiscoveryOffers(g, c), markDiscover: true),
                        new CustomTask((g, c, s, t, k) =>
                        {
                            var chosen = k.Playables.FirstOrDefault();
                            if (chosen != null) Generic.AddHandPhase(c, c.SetasideZone.Remove(chosen));
                        }))
                };
            });

            // TOY_700t9t2 (Wish): Wish for the perfect card (ZephrysWish).
            register(113341, "TOY_700t9t2", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = new Power
                {
                    PowerTask = new DecisionSpellTask("client/TOY_700t9t2/v1",
                        new DiscoverThenContinueTask((g, c, s, k) => ZephrysWish.Offers(g, c, s)),
                        new CustomTask((g, c, s, t, k) =>
                        {
                            var chosen = k.Playables.FirstOrDefault();
                            if (chosen != null) Generic.AddHandPhase(c, c.SetasideZone.Remove(chosen));
                        }))
                };
            });

            // TOY_700t14 (Quest Accepted!): Begin 3 Shaman Quests. Draw a Murloc and an Overload card.
            register(108886, "TOY_700t14", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                StartOfGameRules.GuaranteeInOpening(card);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, k) =>
                    {
                        foreach (string qid in new[] { "UNG_942", "ULD_291", "SW_031" })
                        {
                            if (c.SecretZone.IsFull) break;
                            var quest = (Spell)Entity.FromCard(c, Cards.FromId(qid), new EntityData
                            {
                                [GameTag.ZONE] = (int)Zone.SETASIDE,
                                [GameTag.DISPLAYED_CREATOR] = s.Id
                            });
                            if (!QuestRules.ForceInstall(quest))
                                c.SetasideZone.Add(quest);
                        }
                        var murloc = c.DeckZone.FirstOrDefault(p => p.Card.Races.Contains(Race.MURLOC) || p.Card.Races.Contains(Race.ALL));
                        if (murloc != null) Generic.Draw(c, murloc);
                        var overload = c.DeckZone.FirstOrDefault(p => p.Card[GameTag.OVERLOAD] > 0);
                        if (overload != null) Generic.Draw(c, overload);
                    })
                };
            });

            // Register prebuilt sources and all 34 curated recipe decks into WhizbangRules.
            RegisterCuratedDecks();
        }

        private static bool _decksRegistered;

        private static void RegisterCuratedDecks()
        {
            if (_decksRegistered) return;
            _decksRegistered = true;

            WhizbangRules.RegisterSource("BOT_914", "BOT_914h");
            WhizbangRules.RegisterSource("DAL_800", "DAL_800h");
            WhizbangRules.RegisterSource("TOY_700", "TOY_700h");

            void Add(int bucket, string id, string source, string name, string hero, string[] pairs, string[] singles, string sog = null)
            {
                var list = new List<string>((pairs?.Length ?? 0) * 2 + (singles?.Length ?? 0));
                if (pairs != null)
                    foreach (string card in pairs) { list.Add(card); list.Add(card); }
                if (singles != null)
                    list.AddRange(singles);
                WhizbangRules.RegisterDeck(new WhizbangRules.RecipeDeck(id, source, name, hero, list.ToArray(), sog), bucket);
            }

            // 18 curated Descent of Dragons (final Wild rotation) decks for BOT_914 (2 per original 9 classes).
            Add(0, "whizbang-druid-1", "BOT_914", "Trees are Friends", "HERO_06",
                new[] { "EX1_158", "EX1_571", "EX1_160", "CS2_011", "GIL_553", "BOT_420", "BOT_523", "TRL_341", "DAL_354", "ULD_134", "DRG_314", "DRG_312", "DRG_311" },
                new[] { "BOT_419", "DAL_351", "DAL_256", "DRG_319" });
            Add(0, "whizbang-druid-2", "BOT_914", "Ysera's Dream Defenders", "HERO_06",
                new[] { "CS2_012", "EX1_164", "EX1_154", "EX1_043", "GIL_601", "GIL_637", "TRL_523", "ULD_134", "DRG_213", "DRG_313", "DRG_318", "DRG_075" },
                new[] { "BOT_434", "TRL_526", "TRL_569", "DRG_320", "DRG_257", "DRG_081" });
            Add(0, "whizbang-hunter-1", "BOT_914", "Unseal the Vault", "HERO_05",
                new[] { "NEW1_031", "DS1_175", "EX1_538", "EX1_531", "GIL_143", "TRL_348", "TRL_339", "TRL_566", "DAL_587", "DAL_743", "ULD_430", "ULD_713" },
                new[] { "DS1_178", "EX1_534", "GIL_828", "TRL_900", "DAL_371", "ULD_155" });
            Add(0, "whizbang-hunter-2", "BOT_914", "Dragonbane's Devastation", "HERO_05",
                new[] { "EX1_080", "NEW1_031", "EX1_611", "EX1_536", "TRL_530", "DAL_086", "ULD_154", "DRG_252", "DRG_253", "DRG_255" },
                new[] { "EX1_554", "EX1_116", "EX1_610", "EX1_609", "GIL_577", "GIL_650", "BOT_573", "TRL_348", "ULD_152", "DRG_256" });
            Add(0, "whizbang-mage-1", "BOT_914", "Reno's Riches", "HERO_08",
                Array.Empty<string>(),
                new[] { "CS2_022", "NEW1_021", "CS2_029", "CS2_033", "CS2_028", "CS2_023", "CS2_026", "CS2_024", "EX1_085", "EX1_048", "EX1_066", "CS2_032", "EX1_007", "GIL_581", "GIL_614", "BOT_257", "BOT_548", "TRL_526", "DAL_163", "DAL_546", "DAL_577", "DAL_609", "ULD_208", "ULD_003", "ULD_238", "ULD_239", "ULD_178", "DRG_102", "DRG_321", "DRG_089" });
            Add(0, "whizbang-mage-2", "BOT_914", "Aspects of the Arcane", "HERO_08",
                new[] { "EX1_105", "EX1_043", "GIL_548", "GIL_601", "TRL_523", "TRL_526", "DAL_163", "DAL_177", "DAL_578", "DRG_102", "DRG_106", "DRG_322", "DRG_081" },
                new[] { "DAL_575", "DAL_609", "DRG_075", "DRG_270" });
            Add(0, "whizbang-paladin-1", "BOT_914", "Perfect Justice", "HERO_04",
                Array.Empty<string>(),
                new[] { "NEW1_021", "CS2_093", "EX1_354", "EX1_085", "EX1_048", "EX1_619", "CS2_097", "EX1_383", "CS2_092", "NEW1_020", "EX1_362", "EX1_382", "EX1_007", "GIL_578", "BOT_236", "BOT_234", "BOT_548", "TRL_300", "TRL_305", "TRL_307", "TRL_526", "ULD_500", "ULD_208", "ULD_003", "ULD_143", "ULD_178", "ULD_728", "DRG_226", "DRG_229", "DRG_089" });
            Add(0, "whizbang-paladin-2", "BOT_914", "Lightforged Retribution", "HERO_04",
                new[] { "CS2_093", "CS2_092", "EX1_362", "BOT_906", "BOT_909", "ULD_217", "ULD_143", "ULD_439", "ULD_728", "DRG_008", "DRG_225", "DRG_229", "DRG_231", "DRG_232" },
                new[] { "EX1_383", "BOT_236" });
            Add(0, "whizbang-priest-1", "BOT_914", "Day of the Dead", "HERO_09",
                new[] { "CS1_129", "CS2_004", "CS2_236", "EX1_622", "GIL_623", "TRL_258", "DAL_039", "DAL_723", "DAL_724", "ULD_271", "DRG_302" },
                new[] { "CS2_234", "GIL_661", "BOT_448", "BOT_548", "DAL_558", "DAL_721", "DAL_592", "ULD_718" });
            Add(0, "whizbang-priest-2", "BOT_914", "Galakrond's Wit", "HERO_09",
                new[] { "CS2_004", "CS2_181", "EX1_621", "CS2_235", "TRL_258", "ULD_271", "ULD_196", "DRG_300", "DRG_303", "DRG_242", "DRG_246" },
                new[] { "NEW1_020", "BOT_219", "DAL_040", "ULD_262", "ULD_714", "DRG_050", "DRG_099", "DRG_660" });
            Add(0, "whizbang-rogue-1", "BOT_914", "Bazaar Burglary", "HERO_03",
                new[] { "CS2_072", "EX1_124", "EX1_134", "EX1_145", "GIL_827", "DAL_415", "DAL_416", "DAL_714", "DAL_716", "ULD_157", "ULD_328", "DRG_028" },
                new[] { "EX1_613", "EX1_129", "GIL_598", "TRL_092", "ULD_326", "ULD_327" });
            Add(0, "whizbang-rogue-2", "BOT_914", "Galakrond's Guile", "HERO_03",
                new[] { "CS2_072", "EX1_044", "EX1_124", "EX1_134", "EX1_145", "DAL_400", "DAL_415", "DRG_027", "DRG_030", "DRG_050", "DRG_247" },
                new[] { "EX1_015", "EX1_613", "EX1_116", "CS2_077", "TRL_092", "DAL_417", "DRG_242", "DRG_610" });
            Add(0, "whizbang-shaman-1", "BOT_914", "Corrupt the Waters", "HERO_02",
                new[] { "EX1_259", "EX1_085", "EX1_246", "CS2_053", "GIL_622", "DAL_009", "DAL_400", "DAL_433", "ULD_157", "ULD_158" },
                new[] { "GIL_584", "GIL_820", "BOT_291", "DAL_431", "DAL_546", "DAL_432", "DAL_752", "ULD_178", "ULD_291", "DRG_224" });
            Add(0, "whizbang-shaman-2", "BOT_914", "Galakrond's Fury", "HERO_02",
                new[] { "BOT_407", "BOT_451", "DAL_071", "DAL_433", "ULD_158", "ULD_169", "DRG_215", "DRG_216", "DRG_217", "DRG_218", "DRG_050", "DRG_248" },
                new[] { "CS2_046", "GIL_820", "TRL_352", "ULD_173", "DRG_099", "DRG_620" });
            Add(0, "whizbang-warlock-1", "BOT_914", "Ultimate Impfestation", "HERO_07",
                new[] { "CS2_065", "EX1_586", "EX1_308", "EX1_162", "NEW1_019", "EX1_319", "GIL_191", "GIL_608", "BOT_224", "DAL_007", "DAL_087", "DAL_561", "DAL_605", "DAL_606", "ULD_160" },
                Array.Empty<string>());
            Add(0, "whizbang-warlock-2", "BOT_914", "The Clutches of Valdris", "HERO_07",
                new[] { "NEW1_021", "EX1_105", "EX1_043", "CS2_117", "BOT_222", "DAL_185", "ULD_208", "ULD_160", "DRG_201", "DRG_204", "DRG_205", "DRG_207" },
                new[] { "EX1_302", "GIL_825", "BOT_548", "TRL_526", "DRG_208", "DRG_209" });
            Add(0, "whizbang-warrior-1", "BOT_914", "Hack the System", "HERO_01",
                new[] { "EX1_409", "EX1_410", "EX1_606", "EX1_007", "GIL_580", "GIL_654", "BOT_042", "BOT_104", "BOT_059", "TRL_325", "ULD_206", "ULD_708", "ULD_709" },
                new[] { "EX1_407", "BOT_548", "ULD_711", "DRG_055" });
            Add(0, "whizbang-warrior-2", "BOT_914", "Drop the Ancharrr!", "HERO_01",
                new[] { "NEW1_011", "CS2_112", "EX1_409", "NEW1_027", "CS2_146", "NEW1_022", "NEW1_018", "GIL_580", "ULD_206", "ULD_708", "DRG_023", "DRG_024", "DRG_056" },
                new[] { "NEW1_024", "EX1_116", "DRG_025", "DRG_055" });

            // 5 curated League of E.V.I.L. decks for DAL_800.
            Add(1, "zayle-priest", "DAL_800", "Lazul's EVIL Deck", "HERO_09",
                new[] { "EX1_045", "CS2_004", "NEW1_020", "CS2_181", "EX1_332", "CS2_236", "EX1_621", "CS2_235", "DAL_040", "DAL_065", "DAL_723", "DAL_434", "DAL_735" },
                new[] { "EX1_591", "CS1_129", "BOT_517", "DAL_729" });
            Add(1, "zayle-rogue", "DAL_800", "Togwaggle's EVIL Deck", "HERO_03",
                new[] { "CS2_072", "EX1_144", "EX1_129", "EX1_124", "EX1_134", "EX1_145", "GIL_534", "TRL_157", "DAL_400", "DAL_415", "DAL_416" },
                new[] { "EX1_613", "EX1_581", "EX1_012", "BOT_242", "BOT_548", "TRL_092", "DAL_417", "DAL_554" });
            Add(1, "zayle-shaman", "DAL_800", "Hagatha's EVIL Deck", "HERO_02",
                new[] { "EX1_575", "EX1_259", "EX1_085", "EX1_246", "DAL_009", "DAL_400", "DAL_047", "DAL_058", "DAL_071", "DAL_433" },
                new[] { "CS2_053", "GIL_504", "GIL_820", "BOT_411", "BOT_548", "TRL_345", "DAL_538", "DAL_431", "DAL_432", "DAL_736" });
            Add(1, "zayle-warlock", "DAL_800", "Rafaam's EVIL Deck", "HERO_07",
                new[] { "CS2_057", "CS2_062", "EX1_302", "EX1_309", "GIL_667", "BOT_066", "DAL_185", "DAL_551", "DAL_602", "DAL_592" },
                new[] { "EX1_312", "CS2_117", "GIL_620", "GIL_825", "BOT_433", "BOT_548", "BOT_568", "TRL_245", "DAL_422", "DAL_607" });
            Add(1, "zayle-warrior", "DAL_800", "Boom's EVIL Deck", "HERO_01",
                new[] { "GIL_580", "GIL_653", "GIL_803", "BOT_104", "BOT_059", "BOT_511", "BOT_559", "DAL_060", "DAL_063", "DAL_592" },
                new[] { "GIL_113", "GIL_547", "GIL_578", "BOT_238", "BOT_406", "BOT_548", "TRL_329", "DAL_064", "TRL_327", "DAL_088" });

            // 11 Experimental class decks for TOY_700 (1 per class).
            Add(2, "splendiferous-priest", "TOY_700", "Nonuplet Deck", "HERO_09",
                new[] { "TTN_742", "DEEP_025", "TTN_430", "RLK_812", "CORE_CS1_130", "CORE_CS1_112", "CS2_234", "CORE_CS2_004", "EX1_622" },
                new[] { "TTN_401", "TTN_401", "TTN_401", "TTN_401", "TTN_401", "TTN_401", "TTN_401", "TTN_401", "TTN_401",
                    "WW_394", "CORE_EX1_193", "TTN_429" },
                "TOY_700t1");
            Add(2, "splendiferous-deathknight", "TOY_700", "Rainbow Deck", "HERO_11",
                new[] { "RLK_709", "CORE_BT_035", "CORE_EX1_154", "YOG_082", "TTN_480", "TTN_478", "TTN_476",
                    "CORE_CS2_093", "CS2_234", "CORE_EX1_129", "EX1_238", "CORE_CS2_062", "CORE_AT_064" },
                new[] { "CORE_EX1_012", "WW_383", "TTN_071", "TTN_737" },
                "TOY_700t2");
            Add(2, "splendiferous-rogue", "TOY_700", "Deck of Treasures", "HERO_03",
                new[] { "CORE_CS2_074", "CORE_CS2_072", "CORE_KAR_069", "TTN_925", "DEEP_014",
                    "WW_412", "WW_411", "WW_416", "TTN_922", "CORE_EX1_129" },
                new[] { "CS3_022", "WW_417",
                    "LOOT_998h", "LOOT_998j", "LOOT_998k", "LOOT_998l",
                    "LOOTA_843", "LOOTA_806", "LOOTA_827", "LOOTA_840" },
                "TOY_700t3");
            Add(2, "splendiferous-warlock", "TOY_700", "Shrunken Deck", "HERO_07",
                new[] { "WW_042", "WW_092", "DEEP_031", "WW_441", "WW_044", "WW_041", "WW_043", "CORE_EX1_302" },
                new[] { "DAL_554", "DAL_736", "BOT_568", "WW_091" },
                "TOY_700t4");
            Add(2, "splendiferous-mage", "TOY_700", "Wonderful Deck", "HERO_08",
                Array.Empty<string>(),
                Enumerable.Repeat("TOY_700t13", 30).ToArray(),
                "TOY_700t6");
            Add(2, "splendiferous-druid", "TOY_700", "Deck of Discovery", "HERO_06",
                new[] { "EX1_164", "CS2_013", "BT_130", "DEEP_028", "BOT_054" },
                Enumerable.Repeat("TOY_700t", 20).ToArray(),
                "TOY_700t7");
            Add(2, "splendiferous-shaman", "TOY_700", "Questing Deck", "HERO_02",
                new[] { "GVG_040", "AT_053", "CFM_313", "ICC_058", "DAL_049", "DAL_433", "ULD_289",
                    "TTN_722", "UNG_073", "EX1_506", "EX1_507", "EX1_238", "AT_052" },
                new[] { "TOY_700t14", "GVG_042", "LOE_076", "DAL_726" },
                "TOY_700t8");
            Add(2, "splendiferous-demonhunter", "TOY_700", "Deck of Wishes", "HERO_10",
                new[] { "CS3_020", "CORE_BT_921", "CORE_BT_035", "CORE_BT_416", "CORE_BT_801", "CORE_YOP_001",
                    "CORE_BT_351", "CORE_BT_480", "CORE_BT_491", "BT_175", "BT_493", "TTN_843" },
                new[] { "TOY_700t9t2", "TOY_700t9t2", "TOY_700t9t2", "BT_429", "BT_937", "BT_601" },
                "TOY_700t9");
            Add(2, "splendiferous-paladin", "TOY_700", "Deck of Heroes", "HERO_04",
                Array.Empty<string>(),
                new[] { "BRM_001", "LOE_011", "LOE_077", "LOE_079", "OG_221", "OG_229", "ICC_038", "LOOT_088",
                    "BOT_236", "TRL_307", "ULD_500", "ULD_139", "ULD_238", "ULD_156", "ULD_191", "DRG_102",
                    "DRG_313", "DRG_229", "DRG_254", "DRG_089", "YOD_009", "BT_292", "CORE_CS2_093", "CORE_EX1_362",
                    "CORE_EX1_383", "CORE_EX1_619", "TSC_908", "ULD_003", "CS2_097", "ICC_829" },
                "TOY_700t10");
            Add(2, "splendiferous-hunter", "TOY_700", "Deck of Legends", "HERO_05",
                new[] { "BRM_028", "AT_063", "AT_063t", "BT_210", "BT_214", "RLK_590", "RLK_593", "RLK_222",
                    "WW_379", "EX1_543", "DRG_256", "GIL_650", "TTN_092", "TTN_752", "WW_814" },
                Array.Empty<string>(),
                "TOY_700t11");
            Add(2, "splendiferous-warrior", "TOY_700", "Deck of Villains", "HERO_01",
                new[] { "DAL_400", "DAL_413", "DAL_415", "DAL_602", "ULD_160", "ULD_276", "ULD_708", "DRG_020", "DAL_433" },
                new[] { "LOE_092", "BOT_238", "DAL_007", "DAL_008", "DAL_009", "DAL_010", "DAL_011",
                    "DAL_417", "DAL_422", "DAL_431", "DAL_729", "DAL_064" },
                "TOY_700t12");
        }

        private static void Plain(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
            card.Power = new Power();
        }

        private static int UpcomingTurnMana(Controller controller)
        {
            int cap = controller[GameTag.MAXRESOURCES] > 0 ? controller[GameTag.MAXRESOURCES] : Controller.MaxResources;
            int nextBase = Math.Min(cap, controller.BaseMana + 1);
            return Math.Max(0, nextBase - controller.OverloadOwed);
        }

        private static void ShiftMorphingCardAtTurnStart(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            // MainRessources() runs before MainStartTriggers(), so RemainingMana already reflects
            // the new crystal, cleared UsedMana, and OverloadLocked for this turn.
            ShiftMorphingCard(game, controller, source, Math.Max(0, controller.RemainingMana));
        }

        private static void ShiftMorphingCardOnDraw(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            int availableMana = game.CurrentPlayer == controller
                ? Math.Max(0, controller.RemainingMana)
                : UpcomingTurnMana(controller);
            ShiftMorphingCard(game, controller, source, availableMana);
        }

        private static void ShiftMorphingCard(Game game, Controller controller, IEntity source, int availableMana)
        {
            var recurrence = source as Enchantment;
            var held = (recurrence == null ? source : recurrence.Target) as IPlayable;
            if (held?.Zone != controller.HandZone ||
                (recurrence == null && held.AppliedEnchantments?.Any(e => e.Card.Id == "TOY_700t13e") == true)) return;
            MorphIntoPlayable(game, controller, held, recurrence, availableMana);
        }

        private static void MorphIntoPlayable(Game game, Controller controller, IPlayable held, Enchantment recurrence, int availableMana)
        {
            if (held?.Zone != controller.HandZone) return;
            var picked = PickMorphTarget(game, controller, availableMana);
            if (picked == null) return;
            var changed = HandProgressRules.TransformHeld(held, picked, recurrence);
            if (changed == null) return;
            if (recurrence == null) HandProgressRules.EnrollHeldForm(changed, "TOY_700t13e");
            game.OnRandomHappened(true);
        }

        private static Card PickMorphTarget(Game game, Controller controller, int availableMana)
        {
            // TOY_700t13e reduces Cost by (1), so printed Cost <= availableMana + 1 is playable with availableMana.
            int maxPrintedCost = Math.Max(0, availableMana) + 1;
            var pool = Cards.RandomPool(game, PoolDestination.Hand, controller).All
                .Where(c => (c.Class == CardClass.MAGE || c.Class == CardClass.NEUTRAL)
                    && (c.Type == CardType.MINION || c.Type == CardType.SPELL || c.Type == CardType.WEAPON || c.Type == CardType.LOCATION)
                    && c.Cost <= maxPrintedCost)
                .ToList();
            return pool.Count == 0 ? null : pool[game.Random.Next(pool.Count)];
        }

        private static Card[] MomentOfDiscoveryOffers(Game game, Controller controller)
        {
            int budget = Math.Max(0, controller.RemainingMana);
            var pool = Cards.RandomPool(game, PoolDestination.Hand, controller).All;
            var offers = new List<Card>(3);

            Card PickBucket(Func<Card, bool> match)
            {
                var affordable = pool.Where(c => match(c) && c.Cost <= budget && !offers.Any(o => o.Id == c.Id)).ToList();
                return affordable.Count > 0 ? affordable[game.Random.Next(affordable.Count)] : null;
            }

            var druidSpell = PickBucket(c => c.Class == CardClass.DRUID && c.Type == CardType.SPELL);
            if (druidSpell != null) offers.Add(druidSpell);
            var druidMinion = PickBucket(c => c.Class == CardClass.DRUID && c.Type == CardType.MINION);
            if (druidMinion != null) offers.Add(druidMinion);
            var neutralMinion = PickBucket(c => c.Class == CardClass.NEUTRAL && c.Type == CardType.MINION);
            if (neutralMinion != null) offers.Add(neutralMinion);

            // Never violate card text with unaffordable cards; replenish missing slots from affordable candidates
            // across the three categories (or omit if fewer than 3 affordable candidates exist).
            while (offers.Count < 3)
            {
                var extra = PickBucket(c =>
                    (c.Class == CardClass.DRUID && (c.Type == CardType.SPELL || c.Type == CardType.MINION))
                    || (c.Class == CardClass.NEUTRAL && c.Type == CardType.MINION));
                if (extra == null) break;
                offers.Add(extra);
            }
            return offers.ToArray();
        }
    }
}
