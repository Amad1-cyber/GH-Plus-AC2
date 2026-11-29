// SPDX-License-Identifier: AGPL-3.0-only
// The body table and VisualDesc layout follow Pyrealium (https://github.com/CrimsonMage/Pyrealium),
// crates/pyrealium/src/appearance.rs, AGPL-3.0-only. See PYREALIUM-LICENSE.txt.
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>Records for one species and sex. Every record listed exists in the 2002 portal.dat.</summary>
internal sealed record Body(
    uint Visual,
    uint Entity,
    Placement Start,
    (PhysiqueType Physique, uint Aspect)[] Aspects,
    (PhysiqueType Physique, uint Aspect)[] Clothing);

internal static class Appearance
{
    // Humans start outdoors at Arwic: the 2002 cell_1.dat has no human tutorial dungeon.
    private static readonly Placement Arwic = new(0x75B90031, 131.13126f, 13.535009f, 126.6f, 0);
    private static readonly Placement LugianStart = new(0x58740039, 147.74f, 15.13f, 161.75f, 96);
    private static readonly Placement TumerokStart = new(0x03FD0113, -4.16552f, -27.519f, -24.2035f, 236);

    private static readonly Dictionary<(SpeciesType, SexType), Body> Bodies = new()
    {
        { (SpeciesType.Human, SexType.Male), new(0x1F000023, 0x470000CD, Arwic,
            Faces(0x2000000C, 0x2000000D, 0x2000000E), Clothes(0x20000016, 0x20000014, 0x20000019)) },
        { (SpeciesType.Human, SexType.Female), new(0x1F000024, 0x470000CE, Arwic,
            Faces(0x2000000F, 0x20000010, 0x20000011), Clothes(0x20000017, 0x20000013, 0x2000001A)) },
        { (SpeciesType.Lugian, SexType.Male), new(0x1F000025, 0x470000CF, LugianStart,
            Faces(0x20000000, 0x20000001, 0x20000002), Clothes(0x200001F6, 0x200001F7, 0x2000001C)) },
        { (SpeciesType.Lugian, SexType.Female), new(0x1F000079, 0x470000D1, LugianStart,
            Faces(0x20000003, 0x20000004, 0x20000005), Clothes(0x200001F8, 0x200001F9, 0x20000043)) },
        { (SpeciesType.Tumerok, SexType.Male), new(0x1F000026, 0x470000D0, TumerokStart,
            Faces(0x20000006, 0x20000007, 0x20000008), Clothes(0x20000038, 0x20000039, 0)) },
        { (SpeciesType.Tumerok, SexType.Female), new(0x1F00007A, 0x470000D2, TumerokStart,
            [.. Faces(0x20000009, 0x2000000A, 0x2000000B), (PhysiqueType.Special, 0x2000000A)],
            Clothes(0x20000038, 0x20000039, 0)) },
    };

    /// <summary>The value id each slider writes on its appearance record.</summary>
    private static readonly Dictionary<PhysiqueType, uint> TraitIds = new()
    {
        { PhysiqueType.SkinTone, 0x1 },
        { PhysiqueType.HeadDetail, 0x3 },
        { PhysiqueType.FrillColor, 0xB },
        { PhysiqueType.HeadFrill, 0xC },
        { PhysiqueType.SkinDetail, 0xF },
        { PhysiqueType.Special, 0x41000003 },
        { PhysiqueType.FaceDetail, 0x4100001C },
        { PhysiqueType.EyeColor, 0x4100002E },
    };

    private const uint ClothingColor = 0x2;
    private const uint ClothingWorn = 0x10;

    private static (PhysiqueType, uint)[] Faces(uint skin, uint head, uint detail) =>
    [
        (PhysiqueType.SkinTone, skin),
        (PhysiqueType.FrillColor, head), (PhysiqueType.HeadDetail, head), (PhysiqueType.HeadFrill, head),
        (PhysiqueType.SkinDetail, detail), (PhysiqueType.FaceDetail, detail),
    ];

    private static (PhysiqueType, uint)[] Clothes(uint shirt, uint pants, uint boots)
    {
        var clothes = new List<(PhysiqueType, uint)>
        {
            (PhysiqueType.ShirtClothingColor, shirt), (PhysiqueType.PantsClothingColor, pants)
        };
        if (boots != 0) clothes.Add((PhysiqueType.BootsClothingColor, boots));
        return clothes.ToArray();
    }

    public static Body? Find(SpeciesType species, SexType sex) => Bodies.GetValueOrDefault((species, sex));

    /// <summary>VisualDesc with parent, scale and per-record appearance values (pack flags 0x122).</summary>
    public static byte[] VisualDesc(SavedCharacter character)
    {
        var body = Find(character.Species, character.Sex)
                   ?? throw new InvalidDataException($"No body records for {character.Species} {character.Sex}.");
        float? Slider(PhysiqueType type) => character.Physique.TryGetValue((uint)type, out var v) ? v : null;

        var records = new Dictionary<uint, Dictionary<uint, float>>();
        Dictionary<uint, float> Record(uint id) =>
            records.TryGetValue(id, out var values) ? values : records[id] = new();

        foreach (var (physique, aspect) in body.Aspects)
            if (Slider(physique) is { } value && TraitIds.TryGetValue(physique, out var trait))
                Record(aspect)[trait] = Math.Clamp(value, 0, 1);

        // Worn clothing and armour show as their own appearance record for this body, marked worn, exactly as the starter
        // clothes do (the starter shirt, pants and boots are the starter items' worn records). Starter clothes are not
        // inventory items yet: each is shown unless something worn covers its slot or keeps it free (a robe, the legs).
        var key = Apparel.Key(character.Species, character.Sex);
        var worn = character.Items.Where(item => Apparel.IsBody(item.Equipped) && item.Worn?.ContainsKey(key) == true).ToList();
        var covered = worn.Aggregate(0u, (mask, item) => mask | item.Equipped | item.Precluded);
        foreach (var (physique, aspect) in body.Clothing)
        {
            if (Slider(physique) is { } colour)
                Record(aspect)[ClothingColor] = Math.Clamp(colour, 0, 1);
            Record(aspect)[ClothingWorn] = (covered & Apparel.StarterSlot(physique)) != 0 ? 0 : 1;
        }
        foreach (var item in worn)
            Record(item.Worn![key])[ClothingWorn] = 1;

        var build = Math.Clamp(Slider(PhysiqueType.Build) ?? 1, 0.5f, 1.5f);
        var height = Math.Clamp(Slider(PhysiqueType.Height) ?? 1, 0.5f, 1.5f);

        var buffer = new MemoryStream();
        using var data = new BinaryWriter(buffer);
        data.Write(0x122u);
        data.Write(body.Visual);
        data.Write(build);
        data.Write(build);
        data.Write(height);
        data.Write(0x21u); // part group: whole tree
        data.Write(0x40000002u);
        data.Write(TableHeader(records.Count));
        foreach (var (record, values) in BucketOrder(records))
        {
            data.Write(record);
            data.Write(TableHeader(values.Count));
            foreach (var (trait, value) in BucketOrder(values))
            {
                data.Write(trait);
                data.Write(value);
            }
        }
        data.Flush();
        return buffer.ToArray();
    }

    // Appearance tables use 47 buckets (size index 2); the client needs each bucket's entries together.
    private static uint TableHeader(int count) => 0x02000000u | (uint)count;

    private static IEnumerable<KeyValuePair<uint, T>> BucketOrder<T>(Dictionary<uint, T> table) =>
        table.OrderBy(p => p.Key % 47).ThenBy(p => p.Key);
}
