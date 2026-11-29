// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;

namespace MODAC2.Server;

internal sealed partial class GameServer
{
    private bool HandleCraftCommand(Connection client, string text)
    {
        var words = text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0 || words[0].ToLowerInvariant() is not ("@crafting" or "@recipes" or "@recipe" or "@craft" or "@materials" or "@material")) return false;
        if (client.Playing is not { } who || _world is null) return true;
        var catalog = _world.Population.Crafting;
        var argument = words.Length > 1 ? words[1] : "";
        void Tell(string message) => client.Send(Script2002.Chat(message, 8));
        if (words[0].Equals("@crafting", StringComparison.OrdinalIgnoreCase))
        {
            Tell($"Crafting: {catalog.Recipes.Count} recipes, {catalog.Recipes.Values.Count(r => catalog.Unlocked(who, r))} unlocked; " +
                $"{who.CraftProgress.Count(p => p.Value >= CraftCatalog.MasteryCount)} mastered. @recipes WORD lists recipes; @recipe ID explains one; @craft ID makes it.");
            Tell($"Kingsland's rules: guaranteed base output; {CraftCatalog.MasteryCount} successful crafts master a recipe and unlock its successors. " +
                "Crafted quality adds 1, 2 or 3 weapon damage or armour. Use a nearby vendor first; @materials lists raw materials and @material NAME COUNT buys them.");
            return true;
        }
        if (words[0].Equals("@materials", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var material in catalog.Materials.Values.OrderBy(m => m.Name))
                Tell($"{material.Name}: {catalog.UnitPrice(material)} gold per unit; you carry " +
                    $"{who.Items.Where(i => i.Equipped == 0 && i.Entity == material.Entity).Sum(i => (long)i.Quantity)}. @material {material.Name} COUNT buys it at a vendor.");
            return true;
        }
        if (words[0].Equals("@recipes", StringComparison.OrdinalIgnoreCase))
        {
            var recipes = catalog.Find(argument).OrderBy(r => r.Level).ThenBy(r => r.Name).ToList();
            if (argument.Length == 0) recipes = recipes.Where(r => catalog.Unlocked(who, r) && r.Level <= who.Level).ToList();
            Tell($"{recipes.Count} matching recipes; showing {Math.Min(12, recipes.Count)}. Search with @recipes WORD; @recipe ID gives ingredients and progress.");
            foreach (var recipe in recipes.Take(12)) Tell($"{recipe.Id}: {recipe.Name}, level {recipe.Level}, {recipe.Gold} gold" +
                (catalog.Unlocked(who, recipe) ? "." : " (locked: master its preceding recipe)."));
            return true;
        }
        if (words[0].Equals("@material", StringComparison.OrdinalIgnoreCase))
        {
            var split = argument.LastIndexOf(' ');
            if (split <= 0 || !uint.TryParse(argument[(split + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var amount) || amount is 0 or > CraftCatalog.MaximumPurchase)
            { Tell($"Use @material NAME COUNT, with 1 to {CraftCatalog.MaximumPurchase} units; @materials lists names and prices."); return true; }
            var name = argument[..split].Trim();
            var found = catalog.Materials.Values.Where(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count != 1) { Tell("Name a material exactly as @materials lists it."); return true; }
            if (!CraftStation(client, out var character)) return true;
            var template = found[0];
            var price = amount * catalog.UnitPrice(template);
            if (character.Gold < price) { Tell($"You need {price} gold for those materials."); return true; }
            var stack = character.Items.FirstOrDefault(i => i.Equipped == 0 && i.Entity == template.Entity && i.Quest == 0 && i.CraftedRecipe == 0 &&
                (ulong)i.Quantity + amount <= CraftCatalog.MaximumStack);
            if (stack is null && character.Items.Count(i => i.Equipped == 0) >= 42) { Tell("Your backpack is full."); return true; }
            var existing = stack is not null;
            stack ??= CraftCopy(character, template);
            if (!existing) { stack.Quantity = 0; character.Items.Add(stack); }
            stack.Quantity += amount;
            character.Gold -= price;
            _characters.Save();
            RefreshCraftItem(client, stack, existing);
            client.Send(Script2002.Initialize(character)); Script2002.SendVitals(client, character);
            Tell($"Bought {amount} {template.Name} for {price} gold; this stack now holds {stack.Quantity}.");
            return true;
        }
        CraftRecipe? selected;
        if (uint.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) selected = catalog.Recipes.GetValueOrDefault(id);
        else
        {
            var matches = catalog.Find(argument).ToList();
            selected = argument.Length > 0 ? matches.FirstOrDefault(r => r.Name.Equals(argument, StringComparison.OrdinalIgnoreCase) || r.Class.Equals(argument, StringComparison.OrdinalIgnoreCase))
                ?? (matches.Count == 1 ? matches[0] : null) : null;
        }
        if (selected is not { } chosen) { Tell("Choose one recipe by its numeric ID from @recipes WORD."); return true; }
        if (words[0].Equals("@recipe", StringComparison.OrdinalIgnoreCase))
        {
            Tell($"Recipe {chosen.Id}: {chosen.Name}, level {chosen.Level}, {chosen.Gold} gold. " +
                (catalog.Unlocked(who, chosen) ? "Unlocked." : "Locked: master its preceding recipe."));
            Tell("Ingredients: " + string.Join("; ", chosen.Ingredients.Select(i => $"{i.Amount} {i.Description}")) + ". Only items in the backpack count.");
            Tell("Produces: " + string.Join(", ", chosen.Products.Select(p => $"{p.Quantity} {_world.Population.ItemTemplates[p.Entity].Name}")) +
                $". Kingsland quality bonus: +{chosen.Quality} weapon damage or armour; guaranteed base output (retail random mutations are not applied).");
            Tell($"Recipe practice: {Math.Min(CraftCatalog.MasteryCount, who.CraftProgress.GetValueOrDefault(chosen.Id))}/{CraftCatalog.MasteryCount}. " +
                "Mastery unlocks: " + string.Join(", ", chosen.Unlocks.Where(catalog.Recipes.ContainsKey).Select(i => $"{catalog.Recipes[i].Name} ({i})").DefaultIfEmpty("none")) + ".");
            return true;
        }
        if (!CraftStation(client, out var crafter)) return true;
        if (DateTimeOffset.UtcNow < crafter.CraftReadyAt) { Tell("Wait a moment before crafting again."); return true; }
        if (!catalog.Unlocked(crafter, chosen)) { Tell("That recipe is locked: master its preceding recipe first."); return true; }
        if (crafter.Level < chosen.Level) { Tell($"This recipe requires level {chosen.Level}."); return true; }
        if (crafter.Gold < chosen.Gold) { Tell($"This recipe requires {chosen.Gold} gold."); return true; }
        var plan = CraftCatalog.Plan(crafter, chosen, out var missing);
        if (plan is null) { Tell($"Crafting needs {missing}. Nothing was spent."); return true; }
        var removed = crafter.Items.Where(i => plan.TryGetValue(i.Id, out var amount) && amount == i.Quantity).ToArray();
        var outputCount = chosen.Products.Sum(p => (long)p.Quantity);
        if (crafter.Items.Count(i => i.Equipped == 0) - removed.Length + outputCount > 42)
        { Tell("Your backpack has no room for the crafted items. Nothing was spent."); return true; }

        var changed = new List<SavedItem>();
        foreach (var pair in plan.Where(p => p.Value > 0))
        {
            var input = crafter.Items.Single(i => i.Id == pair.Key);
            input.Quantity -= pair.Value;
            if (input.Quantity == 0) crafter.Items.Remove(input); else changed.Add(input);
        }
        crafter.Gold -= chosen.Gold;
        var made = new List<SavedItem>();
        foreach (var product in chosen.Products)
            for (var count = 0u; count < product.Quantity; count++)
            {
                var output = CraftCopy(crafter, _world.Population.ItemTemplates[product.Entity]);
                output.Name = chosen.Name; output.NativeName = null; output.CraftedRecipe = chosen.Id;
                output.CraftedBy = crafter.Name; output.CraftQuality = chosen.Quality;
                crafter.Items.Add(output); made.Add(output);
            }
        var before = crafter.CraftProgress.GetValueOrDefault(chosen.Id);
        crafter.CraftProgress[chosen.Id] = Math.Min(before, 1_000_000) + 1;
        crafter.CraftReadyAt = DateTimeOffset.UtcNow.AddSeconds(2);
        var learned = new List<CraftRecipe>();
        if (before < CraftCatalog.MasteryCount && crafter.CraftProgress[chosen.Id] >= CraftCatalog.MasteryCount)
            foreach (var next in chosen.Unlocks.Where(catalog.Recipes.ContainsKey))
                if (crafter.KnownRecipes.Add(next)) learned.Add(catalog.Recipes[next]);
        _characters.Save();
        foreach (var input in removed) client.Send(DestroyObject(input.Id, input.InstanceFor(crafter)));
        foreach (var input in changed) RefreshCraftItem(client, input, true);
        foreach (var output in made) RefreshCraftItem(client, output, false);
        client.Send(Script2002.Initialize(crafter)); Script2002.SendVitals(client, crafter);
        Tell($"Crafted {chosen.Name}: {made.Count} item(s). Practice {Math.Min(CraftCatalog.MasteryCount, crafter.CraftProgress[chosen.Id])}/{CraftCatalog.MasteryCount}.");
        if (before < CraftCatalog.MasteryCount && crafter.CraftProgress[chosen.Id] >= CraftCatalog.MasteryCount)
            Tell($"You mastered {chosen.Name}." + (learned.Count > 0 ? " Unlocked: " + string.Join(", ", learned.Select(r => $"{r.Name} ({r.Id})")) + "." : ""));
        Log.Info($"Crafting: {crafter.Name} made recipe {chosen.Id}, using {plan.Values.Sum(q => (long)q)} units and {chosen.Gold} gold.");
        return true;
    }

    private bool CraftStation(Connection client, out SavedCharacter who)
    {
        who = null!;
        if (client.Playing is not { Health: > 0 })
        { client.Send(Script2002.Chat("You must be alive to craft or buy materials.")); return false; }
        if (!TryCurrentShop(client, out var character, out _))
        { client.Send(Script2002.Chat("Double-click a nearby vendor first; crafting and material purchases use its workbench.")); return false; }
        if (client.Attacking || _world!.Population.Actors.Values.Any(a => a.IsCreature && a.Health > 0 && a.Attacker == character.Id))
        { client.Send(Script2002.Chat("Leave combat before crafting or buying materials.")); return false; }
        who = character; return true;
    }

    private static SavedItem CraftCopy(SavedCharacter who, SavedItem template)
    {
        var item = new SavedItem { Id = NextCharacterItemId(who), Entity = template.Entity, Visual = template.Visual,
            Implement = template.Implement, Mask = template.Mask, Hand = template.Hand, Name = template.Name };
        item.TakeDefinitionFrom(template); return item;
    }

    private void RefreshCraftItem(Connection client, SavedItem item, bool existing)
    {
        if (existing)
        {
            client.Send(DestroyObject(item.Id));
            item.Instance = unchecked((ushort)(item.InstanceFor(client.Playing!) + 1));
            if (item.Instance == 0) item.Instance = 1;
        }
        client.Send(Script2002.Item(client.Playing!, item));
    }

    private static uint CraftWeaponBonus(SavedCharacter who) => (uint)(who.Items.FirstOrDefault(i => i.Equipped == 0x40)?.Bonus ?? 0); // crafted quality and treasure grade
}
