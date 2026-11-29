using MODAC2.Server;

internal static class GlyphChecks
{
    public static void Run(WorldPopulation world, AC2RE.Definitions.DatReader portal, Action<bool, string> check)
    {
        var glyphs = world.Glyphs;
        check(glyphs.Template is not null && glyphs.Vaults.Count == 21,
            "vault glyphs load all 21 names and the installed Test Glyph model and icon");
        check(glyphs.Vaults.All(v => v.Dungeon is not null),
            $"every vault has a playable destination ({glyphs.Vaults.Count(v => v.Dungeon is not null)}/21)");
        check(glyphs.Vaults.All(v => v.Entrance is { } entrance && portal.contains(new AC2RE.Definitions.DataId(entrance.Entity)) &&
                portal.contains(new AC2RE.Definitions.DataId(entrance.Visual))),
            "every vault entrance uses an entity and model installed in the 2002 data");
        check(glyphs.Vaults.All(v => v.Entrance?.RequiredGlyph == v.Glyph && v.Entrance.Destination == v.Dungeon?.Inside),
            "each surface entrance requires its own glyph and leads to its announced destination");
        check(world.DungeonList.SelectMany(d => d.Entrances).All(e => e.Portal.RequiredGlyph is null),
            "ordinary dungeon hall portals stay open when vaults share their destination");
        check(glyphs.Vaults.All(v => v.AuthoredRoute && v.Entrance!.Description.Contains("supplied by Kingsland")),
            "unrecovered vault destinations are labelled as Kingsland routes");
        check(glyphs.Profiles == 45 && world.Actors.Values.Count(a => a.Glyph is not null) > 1000 && glyphs.Vaults.All(v => v.Hoarders.Count > 0),
            "the installed hoarder profiles assign creatures and a source for every glyph");
        check(glyphs.Vaults.All(v => world.Surfaces.NearestGround(v.Entrance!.At) is { } floor && Math.Abs(floor.Z - v.Entrance.At.Z) < 0.1f),
            "all vault entrances stand on verified room floors");
        check(glyphs.Vaults.All(v => float.IsFinite(WorldPopulation.SightDistance(v.Entrance!.At,
                v.Entrance.At with { Cell = (v.Entrance.At.Cell & 0xFFFF0000) | 1 }))),
            "surface vault buildings can be seen from the street even in landblocks with underground rooms");
        check(glyphs.Vaults.All(v => glyphs.Make(v, 1) is { Mask: 0, NativeName: null } item && item.Name == v.Glyph),
            "glyphs retain distinct literal names and cannot be equipped");
    }
}
