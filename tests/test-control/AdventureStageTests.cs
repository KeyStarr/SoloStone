internal sealed partial class NativeTestControl
{
    internal static void CheckAdventureStageProtocol()
    {
        static void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
        static ControlRequest Stage(string extras = "") =>
            TestControlProtocol.Parse("""{"v":1,"id":"stage","cmd":"adventure-stage" """ + extras + "}");

        Check(Stage().Mutation, "adventure-stage defaults to a mutation");
        var staged = Stage("""
            ,"mode":"tombs-of-terror","difficulty":"heroic","action":"stage","chapter":"murlocs",
            "hero":"ULDA_Finley","heroPower":"ULDA_Finley_HP2","starterDeck":"900","signatureTreasure":"ULDA_001",
            "round":12,"boss":"plague-lord","bossHealth":500,"tavern":0,"unlockAll":1,"seed":2147483647
            """);
        Check(staged.Integer("seed") == int.MaxValue && staged.Integer("round") == 12, "adventure-stage wire bounds");
        foreach (var action in new[] { "retire", "reset", "unlock-all" })
            Check(Stage($""","action":"{action}" """).Mutation, action + " is a mutation");
        Check(Stage(""","action":"clear-chapter","chapter":"city" """).Mutation, "clear-chapter is a mutation");

        foreach (var invalid in new[] {
            ""","action":"clear-chapter" """, ""","action":"win" """, ""","difficulty":"expert" """,
            ""","round":0 """, ""","round":13 """, ""","round":"4" """, ""","round":1.5 """,
            ""","bossHealth":0 """, ""","bossHealth":501 """, ""","tavern":2 """, ""","unlockAll":true """,
            ""","seed":1.25 """, ""","seed":"100" """, ""","seed":2147483648 """, ""","hero":" " """, ""","hero":"ABC/123" """,
            ""","boss":null """, ",\"mode\":\"" + new string('a', 65) + "\"", ""","unknown":1 """
        })
        {
            bool rejected = false;
            try { Stage(invalid); } catch (FormatException) { rejected = true; }
            Check(rejected, "adventure-stage accepted " + invalid);
        }

        var snapshot = new UiSnapshot { Scene = "ADVENTURE" };
        foreach (var id in new[] { "adventure.book.play", "adventure.book.done", "adventure.book.anomaly", "adventure.book.chapter.lostcity1",
            "adventure.crawl.play", "adventure.crawl.retire", "adventure.loadout.heropower.abc_123", "adventure.loadout.deck.12",
            "adventure.loadout.treasure.abc_456", "adventure.crawl.back", "adventure.reward.0" })
            snapshot.Elements.Add(new UiElement {
                Id = id, Type = "PegUIElement", Path = "AdventureScene/ExitButton",
                Label = id == "adventure.crawl.back" ? "Exit"
                    : id == "adventure.reward.0" ? "Gift of the Legion"
                    : id == "adventure.book.chapter.lostcity1" ? "GLUE_ADVENTURE_STORE_CHAPTERNUMERAL_DAL_CHAPTER1"
                    : "Choose",
                AdventureCaption = id == "adventure.reward.0",
            });
        snapshot.Elements.Add(new UiElement { Id = "adventure.buy", Type = "PegUIElement", Label = "Buy" });
        snapshot.Elements.Add(new UiElement { Id = "adventure.reward.1", Type = "PegUIElement", Label = "Buy with cash" });
        snapshot.Elements.Add(new UiElement { Id = "adventure.reward.2", Type = "StoreButton", AdventureCaption = true });
        snapshot.Elements.Add(new UiElement { Id = "adventure.reward.3", Type = "PegUIElement", Context = "Payment", AdventureCaption = true });
        snapshot.Elements.Add(new UiElement { Type = "PegUIElement", Path = "AdventureScene/BuyButton", Label = "Purchase" });
        UiRules.Finish(snapshot);
        Check(snapshot.Elements.Count == 16 && snapshot.Elements.Count(element => element.Denied == null) == 11,
            "Adventure controls pass and store controls stay denied");
        foreach (var label in new[] { "Buy with cash", "Store", "GLUE_ADVENTURE_STORE_CHAPTERNUMERAL_DAL_CHAPTER1 Buy with cash" })
        {
            var chapter = new UiElement { Id = "adventure.book.chapter.lostcity1", Type = "PegUIElement", Label = label };
            var book = new UiSnapshot { Scene = "ADVENTURE" };
            book.Elements.Add(chapter);
            UiRules.Finish(book);
            Check(chapter.Denied != null, "chapter ID allowed a commerce caption: " + label);
        }
        Console.WriteLine("PASS adventure-stage request validation and Adventure UI denylist");
    }
}
