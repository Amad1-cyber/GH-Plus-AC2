using AC2RE.Definitions;

namespace MODAC2.Remaster;

/// <summary>
/// "audit-ui-scenes" (1 December 2026, your "fix GUI player inventory (to be under light to see all graphical detail)"): the 2002
/// game draws the figure in its inventory window, the character-select scenes and the like as small 3D scenes of their own
/// (UI scene records, portal.dat 0x21...), each with its lights, cameras and fog. This lists them: what is in each, and every
/// property of each light, so the figure's light can be found and judged. Reads the installed game (or any client); writes nothing.
/// </summary>
internal static class UiSceneAudit
{
    internal static void Run(string game)
    {
        using var portal = new DatReader(Path.Combine(game, "portal.dat"));
        MasterProperty.loadMasterProperties(portal); // the property names and types the lights' properties are read by
        var scenes = portal.dids.Where(d => d.id >> 24 == 0x21).OrderBy(d => d.id).ToArray();
        Console.WriteLine($"{scenes.Length} UI scene records (0x21......) in portal.dat.");
        foreach (var id in scenes)
        {
            var raw = portal.readFileBytes(id);
            Console.WriteLine($"\n== {id.id:X8}: {raw.Length} bytes");
            try
            {
                using var reader = new AC2Reader(new MemoryStream(raw));
                var scene = new UIScene(reader);
                Console.WriteLine($"   read {reader.BaseStream.Position} of {raw.Length} bytes; fog {(scene.wantFog ? "on" : "off")} near {scene.fogNear} far {scene.fogFar} colour {scene.fogColor.r:0.##},{scene.fogColor.g:0.##},{scene.fogColor.b:0.##}; {scene.entityDescs.Count} entities");
                foreach (var entity in scene.entityDescs)
                {
                    Console.WriteLine($"   - did {entity.did.id:X8} type {entity.type} data {entity.dataId.id:X8} pkg {entity.packageType} scale {(entity.packFlags.HasFlag(EntityDesc.PackFlag.SCALE) ? entity.scale.ToString() : "-")} offset {(entity.packFlags.HasFlag(EntityDesc.PackFlag.OFFSET) ? $"({entity.offset.M41:0.##},{entity.offset.M42:0.##},{entity.offset.M43:0.##})" : "-")} name '{entity.wbName}'");
                    foreach (var group in entity.properties?.groups ?? [])
                        foreach (var property in group.properties)
                            Console.WriteLine($"       {group.name}.{property.name} ({property.type}) = {Show(property.value)}");
                }
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException or KeyNotFoundException or NullReferenceException or IOException)
            {
                Console.WriteLine($"   not read as an AC2RE UIScene ({e.GetType().Name}: {e.Message}); first bytes {Convert.ToHexString(raw.AsSpan(0, Math.Min(64, raw.Length)))}");
            }
        }
    }

    /// <summary>
    /// "audit-ui-layouts": which UI layout (0x22......) elements name a UI scene (0x21......) in an attribute: the scene a window's 3D view
    /// is drawn in (the inventory figure's, a torch's, the portal's). Reads only.
    /// </summary>
    internal static void Layouts(string game)
    {
        using var portal = new DatReader(Path.Combine(game, "portal.dat"));
        foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x22).OrderBy(d => d.id))
        {
            try
            {
                using var reader = portal.getFileReader(id);
                var layout = new LayoutDesc(reader);
                void Walk(IEnumerable<ElementDesc> elements, string path)
                {
                    foreach (var element in elements)
                        foreach (var state in element.states)
                        {
                            foreach (var attribute in state.attributes.Where(a => a.type == AttributeDesc.AttributeType.DATAID && a.valDid.id >> 24 == 0x21))
                                Console.WriteLine($"layout {id.id:X8} {layout.displayWidth}x{layout.displayHeight}: {path}/element {element.id:X8} (type {element.type:X}) state {state.id:X8} attribute {attribute.id:X8} -> scene {attribute.valDid.id:X8}; box {element.x0},{element.y0}-{element.x1},{element.y1}");
                            Walk(state.children, $"{path}/{element.id:X8}");
                        }
                }
                Walk(layout.elements, "");
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException or KeyNotFoundException or NullReferenceException or IOException) { }
        }
    }

    private static string Show(object? value) => value switch
    {
        RGBAColor c => $"colour {c.r:0.###},{c.g:0.###},{c.b:0.###},{c.a:0.###}",
        float f => f.ToString("0.####"),
        Waveform w => $"waveform {w.type} base {w.baseValue:0.####} amplitude {w.amplitude:0.####} frequency {w.frequency:0.####}",
        null => "null",
        _ => value.ToString() ?? ""
    };
}
