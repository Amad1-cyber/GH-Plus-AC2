// SPDX-License-Identifier: AGPL-3.0-only
using AC2RE.Definitions;

namespace MODAC2.Server;

internal sealed record CraftIngredient(uint Trait, uint Amount, uint[] Items, string Description);
internal sealed record CraftProduct(uint Entity, uint Quantity);
internal sealed record CraftRecipe(uint Id, string Class, string Name, string Description, uint Level, uint Gold,
    CraftIngredient[] Ingredients, CraftProduct[] Products, uint[] Unlocks, int Quality);

/// <summary>
/// The installed 2002 recipe graphs. Recipe's base is 27 words, Ingredient 12, ProduceRecipeAction 3, and
/// PlayerEffectRecipeAction 2, rather than the later reference layouts. The script class of each graph node identifies its
/// action. Creation recipes use the ordinary successful outcome (check threshold 1.0); transformations and derived quest
/// recipes are withheld. Kingsland supplies guaranteed base output and mastery after five successes; retail random
/// mutations, native recipe windows and vocation restrictions are not implemented.
/// </summary>
internal sealed class CraftCatalog
{
    public Dictionary<uint, CraftRecipe> Recipes { get; } = new();
    public Dictionary<uint, SavedItem> Materials { get; } = new();
    public HashSet<uint> InitiallyLocked { get; } = new();
    public int Recovered { get; private set; }
    public const uint MasteryCount = 5, MaximumStack = 10000, MaximumPurchase = 500;

    public bool Unlocked(SavedCharacter who, CraftRecipe recipe) => !InitiallyLocked.Contains(recipe.Id) || who.KnownRecipes.Contains(recipe.Id);
    public uint UnitPrice(SavedItem material) => (material.CraftTrait & 0xFFFF) != 0 || (material.CraftTrait & 0xF0000000) != 0x10000000 ? 5u : 1u;
    public IEnumerable<CraftRecipe> Find(string text) => Recipes.Values.Where(r =>
        r.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || r.Class.Contains(text, StringComparison.OrdinalIgnoreCase));

    internal static CraftCatalog Load(DatReader portal, Func<StringInfo?, string> resolve, Func<uint, SavedItem?> item)
    {
        var result = new CraftCatalog();
        using var reader = portal.getFileReader(new DataId(0x56000005));
        var names = new WLib(reader, SectionType.VTable).byteStream.vTable.packageNameToType;
        var byPackage = names.GroupBy(p => (uint)p.Value).ToDictionary(g => g.Key, g => g.First().Key);
        foreach (var entity in Enumerable.Range(0x10F1, 16).Select(n => 0x47000000u | (uint)n))
            if (item(entity) is { CraftTrait: > 0, CraftTraitAmount: > 0 } material) result.Materials.TryAdd(material.CraftTrait, material);
        foreach (var (name, package) in names.Where(p => p.Key.StartsWith("Rcp_", StringComparison.Ordinal)))
        {
            var did = new DataId(0x70000000u | (uint)package);
            if (!portal.contains(did) || WState.Read(portal.readFileBytes(did)) is not { Count: > 0 } members) continue;
            result.Recovered++;
            var nodes = members.ToDictionary(m => m.Id);
            var root = members[0].Fields;
            // Derived recipes have additional conditions/actions; unlimited, base creation recipes are the supported subset.
            if (root.Length != 27 || root[0] == 0 || root[9] is 0 or > 100 || root[11] != uint.MaxValue || root[25] > 1_000_000) continue;
            uint[] List(uint reference) => nodes.GetValueOrDefault(reference)?.Native is { Length: > 0 } list &&
                list[0] == list.Length - 1 ? list[1..] : [];
            var ingredients = new List<CraftIngredient>();
            var valid = true;
            foreach (var reference in List(root[3]))
            {
                if (nodes.GetValueOrDefault(reference) is not { Package: 0x1D4, Fields.Length: 12 } ingredient)
                { valid = false; break; }
                var words = ingredient.Fields;
                var allowed = nodes.GetValueOrDefault(words[7])?.Hash?.Keys.Where(id => id >> 24 == 0x47).ToArray() ?? [];
                var classes = nodes.GetValueOrDefault(words[10])?.Hash;
                if (classes is { Count: > 0 } || words[0] != 0 || words[6] != 0 || words[11] != 0 ||
                    (words[1] != 0 ? !result.Materials.ContainsKey(words[1]) || words[3] is 0 or > 10000
                        : allowed.Length == 0 || words[9] is 0 or > 10000 || allowed.Any(id => item(id) is null)))
                { valid = false; break; }
                ingredients.Add(new CraftIngredient(words[1], words[1] != 0 ? words[3] : words[9], allowed,
                    words[1] != 0 ? result.Materials[words[1]].Name : resolve(nodes.GetValueOrDefault(words[4])?.Text)));
            }
            if (!valid || ingredients.Count == 0 || !nodes.TryGetValue(root[2], out var checks) ||
                checks.Hash?.TryGetValue(BitConverter.SingleToUInt32Bits(1f), out var check) != true ||
                nodes.GetValueOrDefault(check) is not { Package: 0x1D0, Fields.Length: 3 } checkedOutcome ||
                nodes.GetValueOrDefault(checkedOutcome.Fields[2])?.Hash is not { Count: > 0 } randoms) continue;
            // Ordinary successful outcome, not the failure or superior-product branches.
            var outcome = randoms.Values.Select(id => nodes.GetValueOrDefault(id)).FirstOrDefault(n => n is { Package: 0x1D1, Fields.Length: 3 });
            if (outcome is null) continue;
            var products = List(outcome.Fields[0]).Select(id => nodes.GetValueOrDefault(id))
                .Where(n => n is { Package: 0x144, Fields.Length: 3 }).Select(n => new CraftProduct(n!.Fields[1], n.Fields[2])).ToArray();
            if (products.Length == 0 || products.Any(p => p.Quantity is 0 or > 10 || item(p.Entity) is null) || products.Sum(p => (long)p.Quantity) > 10) continue;
            var unlocks = new List<uint>();
            foreach (var action in List(root[7]).Select(id => nodes.GetValueOrDefault(id)).Where(n => n is { Package: 0x143, Fields.Length: 2 }))
            {
                var effect = nodes.GetValueOrDefault(action!.Fields[1]);
                var value = BitConverter.UInt32BitsToSingle(action.Fields[0]);
                if (effect is { IsReference: true } && byPackage.GetValueOrDefault(effect.Extra & 0xFFFF, "").Contains("GrantRecipe") &&
                    float.IsFinite(value) && value is >= 1 and <= 10000 && value == MathF.Truncate(value)) unlocks.Add((uint)value);
            }
            var title = resolve(nodes.GetValueOrDefault(root[4])?.Text);
            if (title.Length == 0) continue;
            result.Recipes.TryAdd(root[0], new CraftRecipe(root[0], name, title, resolve(nodes.GetValueOrDefault(root[5])?.Text), root[9], root[25],
                ingredients.ToArray(), products, unlocks.Distinct().ToArray(), name.Contains("Masterwork") ? 3 : name.Contains("Quality") ? 2 : 1));
        }
        result.InitiallyLocked.UnionWith(result.Recipes.Values.SelectMany(r => r.Unlocks).Where(result.Recipes.ContainsKey));
        Log.Info($"Crafting: {result.Recovered} installed recipe graphs recovered; {result.Recipes.Count} base creation recipes supported; " +
            $"{result.Materials.Count} native materials; {result.InitiallyLocked.Count} recipes unlock through mastery. Kingsland's rules: guaranteed base output, mastery after {MasteryCount} successes.");
        return result;
    }

    /// <summary>Reserve all inputs before any mutation; several requirements cannot spend the same unit twice.</summary>
    public static Dictionary<ulong, uint>? Plan(SavedCharacter who, CraftRecipe recipe, out string missing)
    {
        var used = new Dictionary<ulong, uint>();
        foreach (var requirement in recipe.Ingredients)
        {
            var remaining = requirement.Amount;
            foreach (var item in who.Items.Where(i => i.Equipped == 0 && i.Quest == 0 && i.Quantity > 0 &&
                (requirement.Trait != 0 ? i.CraftTrait == requirement.Trait && i.CraftTraitAmount == 1 : requirement.Items.Contains(i.Entity))))
            {
                var available = item.Quantity - Math.Min(item.Quantity, used.GetValueOrDefault(item.Id));
                var take = Math.Min(available, remaining);
                used[item.Id] = used.GetValueOrDefault(item.Id) + take;
                remaining -= take;
                if (remaining == 0) break;
            }
            if (remaining > 0) { missing = $"{remaining} more {requirement.Description}"; return null; }
        }
        missing = "";
        return used;
    }
}
