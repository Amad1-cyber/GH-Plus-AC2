using AC2RE.Definitions;
using MODAC2.Server;

internal static class CraftingChecks
{
    internal static void Run(WorldPopulation world, DatReader portal, Action<bool, string> check)
    {
        var catalog = world.Crafting;
        var subjects = catalog.Recipes.Values.Select(r => r.Subject).ToHashSet(StringComparer.OrdinalIgnoreCase);
        check(catalog.Recovered == 456 && catalog.Recipes.Count == 456 && catalog.Materials.Count == 16,
            $"all {catalog.Recipes.Count} installed recipes and 16 native materials can execute");
        check(subjects.SetEquals(["Acid Management", "Crystal Management", "Dyeing", "Gambling", "Human Armorcrafting",
            "Human Weaponsmithing", "Iron Management", "Item Improvement", "Lugian Armorcrafting",
            "Lugian Weaponsmithing", "Potence Management", "Quest Recipes", "Stone Management", "Toolmaking",
            "Tumerok Armorcrafting", "Tumerok Weaponsmithing", "Wood Management"]),
            $"every native Craft subject has recipes ({string.Join(", ", subjects.Order())})");
        check(catalog.Recipes.Values.Count(r => r.Operation.Kind == CraftKind.Dye) == 20 &&
            catalog.Recipes.Values.Count(r => r.Operation.Kind is CraftKind.Enhance or CraftKind.Boost) == 32 &&
            catalog.Recipes.Values.Count(r => r.Operation.Kind == CraftKind.Gamble && r.Operation.Fortunes.Length != 0) == 11,
            "all 20 dyes, 32 equipment improvements and 11 Fickle Fate wagers have executable effects");
        check(catalog.Recipes.Values.All(r => r.Products.All(p => world.ItemTemplates.TryGetValue(p.Entity, out var item) &&
                portal.contains(new DataId(item.Entity)) && portal.contains(new DataId(item.Visual)) && portal.contains(new DataId(item.Icon)))),
            "every craft product has an installed entity, appearance and icon");
        check(catalog.Recipes.TryGetValue(33, out var boots) && boots.Level == 5 && boots.Gold == 0 &&
            boots.Ingredients.Length == 1 && boots.Ingredients[0].Trait == 0x10030000 && boots.Ingredients[0].Amount == 1 &&
            boots.Products.SequenceEqual([new CraftProduct(0x47000FDC, 1)]) && boots.Unlocks.Contains(34u),
            "Leather Boots (Basic) require level 5 and one iron, make the native boots, and unlock recipe 34 at mastery");
        check(catalog.Recipes.TryGetValue(34, out var quality) && quality.Ingredients.Length == 2 &&
            quality.Ingredients.All(i => i.Amount == 1) &&
            quality.Ingredients.Select(i => i.Trait).Order().SequenceEqual([0x10030000u, 0x10040000u]) &&
            quality.Quality == 2 && catalog.InitiallyLocked.Contains(34),
            "Quality Leather Boots require one iron and one stone and start locked");
        check(catalog.Recipes.Values.Any(r => r.Gold > 0) && catalog.Recipes.Values.Any(r => r.Ingredients.Any(i => i.Items.Length > 0)),
            "recipes retain real gold costs and specific trophy requirements");
        var vialRecipes = catalog.Recipes.Values.Where(r => r.Class.StartsWith("Rcp_HumanVial", StringComparison.Ordinal)).ToList();
        check(vialRecipes.Count > 1 && vialRecipes.All(r => GameServer.VocationOf(r, world.ItemTemplates[r.Products[0].Entity]) == "Alchemy") &&
              boots is not null && GameServer.VocationOf(boots, world.ItemTemplates[boots.Products[0].Entity]) == "Armorcraft",
            "native alchemy vial recipes advance Alchemy, while ordinary boots advance Armorcraft");
        var crafter = new SavedCharacter { Experience = 123, AvailableExperience = 42, SkillCredits = 7,
            VocationXp = new() { ["Alchemy"] = 20, ["Mining"] = 10, ["Butchery"] = 10 } };
        check(crafter.CraftExperience == 40 && crafter.Experience == 123 && crafter.AvailableExperience == 42 && crafter.SkillCredits == 7,
            "automatic craft experience is separate from combat experience and skill credits");
        var iron = catalog.Materials[0x10030000];
        check(iron.Entity == 0x470010F3 && iron.CraftTraitAmount == 1 && catalog.UnitPrice(iron) == 1 &&
            catalog.UnitPrice(catalog.Materials[0x10030001]) == 5, "native material traits distinguish iron from silver; Kingsland prices common and rare units separately");
        if (boots is null) return;
        var who = new SavedCharacter { Items = [new SavedItem { Id = 1, Entity = iron.Entity, CraftTrait = iron.CraftTrait,
            CraftTraitAmount = 1, Quantity = 20 }] };
        var plan = CraftCatalog.Plan(who, boots, out _);
        check(plan is not null && plan.GetValueOrDefault(1UL) == 1 && who.Items[0].Quantity == 20,
            "planning reserves exactly one of 20 units and never mutates the pack");
        var gathered = GameServer.CopyOf(iron, 2, "Choice Iron");
        gathered.MaterialQuality = 2;
        gathered.NativeName = null;
        gathered.Quantity = 5;
        var copy = GameServer.CopyOf(gathered, 3);
        var gatheredPlan = CraftCatalog.Plan(new SavedCharacter { Items = [gathered] }, boots, out _);
        check(gatheredPlan?.GetValueOrDefault(2UL) == 1 && copy.MaterialQuality == 2 && copy.MaterialRating == 3 &&
              copy.Name == "Choice Iron" && copy.NativeName is null,
            "one Choice Iron unit satisfies the slot, and copying a stack preserves its rating, quality and name");
        check(GameServer.MaterialStack([gathered, who.Items[0]], iron, 1) == who.Items[0] &&
              GameServer.MaterialStack([who.Items[0], gathered], iron, 1, quality: 2) == gathered,
            "standard and gathered materials only add to stacks of matching quality");
        check(GameServer.GatheredQuality(1, 0, 10) == 0 && GameServer.GatheredQuality(1, 0, 9) == 1 &&
              GameServer.GatheredQuality(1, 0, 1) == 2 && GameServer.GatheredQuality(3, 20, 0) == 3 &&
              GameServer.GatheredQuality(3, 20, 35) == 1 && GameServer.GatheredQuality(3, 20, 36) == 0,
            "tool grade and vocation level improve the chance of higher-rated harvests within the authored bounds");
        var duplicate = boots with { Ingredients = [boots.Ingredients[0], boots.Ingredients[0]] };
        who.Items[0].Quantity = 1;
        check(CraftCatalog.Plan(who, duplicate, out _) is null && who.Items[0].Quantity == 1,
            "two requirements cannot spend the same single unit twice");
        check(CraftCatalog.Plan(new SavedCharacter(), boots, out var missing) is null &&
              missing == $"1 more {boots.Ingredients[0].Description}",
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
