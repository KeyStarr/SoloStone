using SabberStoneCore.Model;
using SabberStoneCore.Loader;

internal static class WildAdmissionChecks
{
    internal static void Run(string root)
    {
        var shop=LocalShop.Default;
        var rows=new[]{
            (Type:"RETURN_OF_THE_LICH_KING",Booster:821,Version:11,Set:1776,Recipes:new[]{"wild-rlk-arcane-mage","wild-rlk-concoction-rogue"}),
            (Type:"WILD_WEST",Booster:922,Version:12,Set:1892,Recipes:new[]{"wild-ww-showdown-paladin","wild-ww-overheal-priest"}),
            (Type:"TITANS",Booster:819,Version:13,Set:1858,Recipes:Array.Empty<string>())
        };
        foreach(var row in rows.Where(r=>r.Version<=WildCatalog.CurrentPoolVersion))
        {
            var pack=shop.ReceiptProduct("pack-"+row.Type.ToLowerInvariant().Replace('_','-'));
            if(pack==null||pack.PackType!=row.Type||FairPackRules.NativeBoosterId(row.Type)!=row.Booster)
                throw new Exception("Missing or incorrect pack product "+row.Type);
            var eligible=FairPackRules.Eligible(row.Type,FairPackRules.RuleVersion);
            if(eligible.Count!=183||eligible.Any(c=>!c.Implemented||!c.Collectible||(int)c.Set!=row.Set))
                throw new Exception("Invalid expansion pool "+row.Type);
            foreach(string id in row.Recipes)
            {
                var recipe=shop.Recipes.Single(r=>r.Id==id);
                if(recipe.Cards.Sum(c=>c.Count)!=30||recipe.Cards.Any(c=>!LocalDecks.IsLegalWildCard(c.Id)||!Cards.FromId(c.Id).Implemented))
                    throw new Exception("Invalid admitted recipe "+id);
                var recipeProduct=shop.ReceiptProduct("recipe-"+id);var deckProduct=shop.ReceiptProduct("deck-"+id);
                if(recipeProduct==null||deckProduct==null||recipeProduct.RecipeId!=id||deckProduct.RecipeId!=id
                    ||recipeProduct.NativeId!=deckProduct.NativeId||!NativeShopPurchase.IsLocalPmtId(NativeShopPurchase.PmtId(recipeProduct))
                    ||!NativeShopPurchase.IsLocalPmtId(NativeShopPurchase.PmtId(deckProduct)))
                    throw new Exception("Invalid recipe/deck purchase identity "+id);
            }
            Console.WriteLine("PASS "+row.Type+" 183-card pack/recipe/native purchase catalogue");
        }
        CraftingLedgerTests.Run(root);
    }
}
