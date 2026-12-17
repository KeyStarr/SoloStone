using System.Reflection;
using System.Xml.Linq;
using System.Xml.Serialization;

// #188: several favourite hero skins per class, one seeded draw per match. The ledger, validation and toggle twin
// FavoriteCardBackTests at the portrait level.
internal static class FavoriteHeroSkinsTests
{
    internal static void Run(Action<bool, string> check, Action<Action, string> reject, Func<string, int, string> fresh)
    {
        using var fixture = new CosmeticsFixture();
        string path = fresh("favorite-heroes", 100000);
        var serializer = new XmlSerializer(typeof(LocalProfileData));
        using (var profile = new LocalProfile(path)) {
            foreach (string product in new[] { "heroskin-HERO_08a", "heroskin-HERO_08b", "heroskin-HERO_08e", "heroskin-HERO_01a" })
                profile.Purchase(product, 1, profile.PurchasePrice(product), "favorite-heroes-" + product);
            // The first skin grant of a class auto-equips; later grants never touch an existing choice.
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a" }) && profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01a" }),
                "first skin grant of a class auto-equips, later grants leave the choice");
            // Two favourites for one class: the first stays the primary the old single-favourite readers show.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", true);
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "both mage favourites kept in ledger order");
            check(profile.FavoriteHero("HERO_08") == "HERO_08a" && profile.FavoriteHeroSkins["HERO_08"] == "HERO_08a",
                "primary favourite is the first favorited portrait");
            // An explicit base-hero row is a choice; the fallback list spells the base hero exactly once either way.
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01a", false);
            check(profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01" }), "unfavouriting the only favourite falls back to the base hero");
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01", true);
            check(profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01" }), "explicit base-hero favourite matches the implicit fallback list");
            // Idempotent toggles never commit (the write probe would throw first).
            profile.CommitFailure = _ => throw new IOException("unexpected write");
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01", false);
            check(profile.FavoriteHeroes("HERO_08").Count == 2, "redundant favourite add does not commit");
            reject(() => profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08x", true), "unowned favourite add rejected");
            reject(() => profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08x", false), "unowned favourite remove rejected");
            reject(() => profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_08a", true), "favourite add of another class's skin rejected");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "refusals leave the committed favourites unchanged");
            profile.CommitFailure = stage => { if (stage == "write") throw new IOException("failed write"); };
            reject(() => profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", false), "favourite remove write failure");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "failed remove keeps committed favourites");
            profile.CommitFailure = null;
            try { profile.PickFavoriteHeroSkin("HERO_08", null!); throw new Exception("null random accepted"); }
            catch (ArgumentNullException) { }
            try { profile.DeckHero(null, "HERO_08", null!); throw new Exception("null random accepted"); }
            catch (ArgumentNullException) { }
        }
        using (var profile = new LocalProfile(path)) {
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }),
                "multiple favourites XML round-trip with primary first");
            // Unfavouriting the primary promotes the next stored portrait.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", false);
            check(profile.FavoriteHero("HERO_08") == "HERO_08b" && profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08b" }),
                "unfavouriting the primary promotes the remaining favourite");
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", false);
            check(profile.FavoriteHero("HERO_08") == "HERO_08" && profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08" }),
                "unfavouriting the last favourite restores the base hero");
            // SetFavoriteHeroSkin still resets a class to one portrait next to the toggle.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", true);
            profile.SetFavoriteHeroSkin("HERO_08", "HERO_08e");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08e" }), "SetFavoriteHeroSkin replaces the class's favourite set");
            // #188 review: a middle favourite promotes to primary, no-op promotes commit nothing, and a
            // non-favourite is refused.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08e", "HERO_08a" }), "second favourite appended after the primary");
            profile.PromoteFavoriteHero("HERO_08", "HERO_08a");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08e" }), "promote moves the portrait to primary");
            profile.CommitFailure = _ => throw new IOException("unexpected write");
            profile.PromoteFavoriteHero("HERO_08", "HERO_08a");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08e" }), "no-op promote writes nothing");
            reject(() => profile.PromoteFavoriteHero("HERO_08", "HERO_08b"), "promote of a non-favourite rejected");
            profile.CommitFailure = null;
            // A class with zero ledger rows promotes the always-owned base hero by seeding its row.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", false);
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08e", false);
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08" }), "cleared class falls back to the base hero");
            profile.PromoteFavoriteHero("HERO_08", "HERO_08");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08" }), "promoting the base hero of a rowless class seeds its row");
            // Pre-#188 saves hold a lone explicit base-hero row; starring a skin replaces it, so vanilla
            // does not stay in the rotation unless the player explicitly stars vanilla too.
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01", true);
            check(profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01" }), "explicit lone base-hero row (pre-#188 save shape)");
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01a", true);
            check(profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01a" }), "starring a skin replaces the lone base-hero row");
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01a", false);
            check(profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01" }), "unfavouriting the replacement restores the fallback");
            // Leave one committed skin row behind for the XML round-trip below.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
        }
        // Ledger validation: several favourites per class are fine, the same (class, portrait) pair is not.
        var validate = typeof(LocalProfile).GetMethod("ValidatePurchases", BindingFlags.Static | BindingFlags.NonPublic)!;
        LocalProfileData data;
        using (var stream = File.OpenRead(path)) data = (LocalProfileData)serializer.Deserialize(stream)!;
        data.FavoriteHeroSkins = new System.Collections.Generic.List<LocalHeroFavorite> {
            new LocalHeroFavorite { Class = "HERO_08", HeroCardId = "HERO_08a" },
            new LocalHeroFavorite { Class = "HERO_08", HeroCardId = "HERO_08b" },
            new LocalHeroFavorite { Class = "HERO_01", HeroCardId = "HERO_01a" } };
        bool accepted = true;
        try { validate.Invoke(null, new object[] { data, true, false }); }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { accepted = false; }
        check(accepted, "validation accepts several favourites per class (cheat ownership)");
        data.FavoriteHeroSkins.Add(new LocalHeroFavorite { Class = "HERO_08", HeroCardId = "HERO_08b" });
        bool refused = false;
        try { validate.Invoke(null, new object[] { data, true, false }); }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { refused = true; }
        check(refused, "validation rejects a duplicated (class, portrait) pair");
        // A duplicated pair is refused on load too, not only on commit.
        var saved = XDocument.Load(path);
        var favorites = saved.Root!.Element("FavoriteHeroSkins")!;
        favorites.Add(new XElement("LocalHeroFavorite", new XElement("Class", "HERO_08"), new XElement("HeroCardId", "HERO_08a")));
        saved.Save(path);
        reject(() => { using var probe = new LocalProfile(path); }, "duplicated favourite pair rejected on load");
        favorites.LastNode!.Remove(); saved.Save(path);
        using (var profile = new LocalProfile(path))
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a" }), "cleaned save reloads");
        Console.WriteLine("PASS multiple favourite hero skins: auto-equip, toggle, primary order, base-hero fallback, atomic commits, ownership, validation and XML round-trip");
    }
}
