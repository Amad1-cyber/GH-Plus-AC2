using AC2RE.Definitions;
using MODAC2.Server;

internal static class CraftingChecks
{
    internal static void Run(WorldPopulation world, DatReader portal, Action<bool, string> check)
    {
        var catalog = world.Crafting;
        check(catalog.Recovered == 456 && catalog.Recipes.Count > 300 && catalog.Materials.Count == 16,
            $"crafting recovers all 456 recipe graphs, {catalog.Recipes.Count} supported creations and 16 native materials");
        check(catalog.Recipes.Values.All(r => r.Products.All(p => world.ItemTemplates.TryGetValue(p.Entity, out var item) &&
                portal.contains(new DataId(item.Entity)) && portal.contains(new DataId(item.Visual)) && portal.contains(new DataId(item.Icon)))),
            "every craft product has an installed entity, appearance and icon");
        check(catalog.Recipes.TryGetValue(33, out var boots) && boots.Level == 5 && boots.Gold == 0 &&
            boots.Ingredients.Length == 1 && boots.Ingredients[0].Trait == 0x10030000 && boots.Ingredients[0].Amount == 15 &&
            boots.Products.SequenceEqual([new CraftProduct(0x47000FDC, 1)]) && boots.Unlocks.Contains(34u),
            "the 2002 Leather Boots (Basic) recipe requires level 5 and 15 iron, makes its native boots, and grants recipe 34 at mastery");
        check(catalog.Recipes.TryGetValue(34, out var quality) && quality.Ingredients.Length == 2 &&
            quality.Ingredients.All(i => i.Amount == 27) && quality.Quality == 2 && catalog.InitiallyLocked.Contains(34),
            "Quality Leather Boots require 27 iron and 27 stone and start locked");
        check(catalog.Recipes.Values.Any(r => r.Gold > 0) && catalog.Recipes.Values.Any(r => r.Ingredients.Any(i => i.Items.Length > 0)),
            "recipes retain real gold costs and specific trophy requirements");
        var iron = catalog.Materials[0x10030000];
        check(iron.Entity == 0x470010F3 && iron.CraftTraitAmount == 1 && catalog.UnitPrice(iron) == 1 &&
            catalog.UnitPrice(catalog.Materials[0x10030001]) == 5, "native material traits distinguish iron from silver; Kingsland prices common and rare units separately");
        if (boots is null) return;
        var who = new SavedCharacter { Items = [new SavedItem { Id = 1, Entity = iron.Entity, CraftTrait = iron.CraftTrait,
            CraftTraitAmount = 1, Quantity = 20 }] };
        var plan = CraftCatalog.Plan(who, boots, out _);
        check(plan is not null && plan.GetValueOrDefault(1UL) == 15 && who.Items[0].Quantity == 20,
            "planning reserves exactly 15 of 20 units and never mutates the pack");
        var duplicate = boots with { Ingredients = [boots.Ingredients[0], boots.Ingredients[0]] };
        check(CraftCatalog.Plan(who, duplicate, out _) is null && who.Items[0].Quantity == 20,
            "two requirements cannot spend the same 20 units twice");
        who.Items[0].Quantity = 14;
        check(CraftCatalog.Plan(who, boots, out var missing) is null && missing.StartsWith("1 more"),
            "a shortage names the missing units and refuses the whole plan");
        who.Items[0].Quantity = 20; who.Items[0].Equipped = 0x40;
        check(CraftCatalog.Plan(who, boots, out _) is null, "equipped items are never crafting inputs");
        who.Items[0].Equipped = 0; who.Items[0].Quest = 7;
        check(CraftCatalog.Plan(who, boots, out _) is null, "quest items are never spent as ordinary crafting resources");
        check(catalog.Unlocked(who, boots) && !catalog.Unlocked(who, quality!), "a new crafter knows Basic boots but must earn Quality boots");
        who.KnownRecipes.Add(34);
        check(catalog.Unlocked(who, quality!), "saved mastery unlocks a successor recipe");
    }
}
