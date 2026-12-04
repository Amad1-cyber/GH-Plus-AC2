using System.Numerics;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

internal static class InventoryLighting
{
    // PaperDollViewport in local_English.dat layout 0x22000001 uses this scene.
    internal const uint SceneId = 0x21000000;
    private const uint DirectionalLightScene = 0x2100000B;

    internal static byte[]? Edit(DatReader portal)
    {
        if (!portal.contains(new(SceneId)) || !portal.contains(new(DirectionalLightScene))) return null;
        MasterProperty.loadMasterProperties(portal);
        using var inventoryReader = portal.getFileReader(new(SceneId));
        var inventory = new UIScene(inventoryReader);
        // The 2002 scene holds only a camera. A scene already given lights (the first version of this edit: a key and a fill light) is
        // given these instead; anything else in it is left alone.
        if (inventoryReader.BaseStream.Position != inventoryReader.BaseStream.Length ||
            inventory.entityDescs is not [{ type: EntityType.Camera }, ..] || inventory.entityDescs.Skip(1).Any(e => e.type != EntityType.Light)) return null;
        inventory.entityDescs.RemoveRange(1, inventory.entityDescs.Count - 1);
        using var templateReader = portal.getFileReader(new(DirectionalLightScene));
        var native = new UIScene(templateReader).entityDescs.Single(e => e.type == EntityType.Light &&
            e.properties.groups.Any(g => g.properties.Any(p => p.name == PropertyName.LightDirection)));
        // The figure was drawn black in the Inventory window, in the dark places above all (1 December 2026, your "solve inventory in dark places to
        // show the player highlighted"). A light's direction may be where it shines to or where it shines from (the game's one native directional
        // light, the character creation's sky, is <1, 1, 1000>: from above), so it is not guessed: six lights, one along each axis in each sense, light
        // every side of the figure whichever it is (a surface facing any way gets half to nine tenths of a light's strength), from above a little more.
        (string Name, Vector3 Direction, RGBAColor Colour, float Brightness)[] lights =
        [
            ("InventoryTop", new(0, 0, 1), new(1f, .97f, .92f, 1f), .6f), ("InventoryBottom", new(0, 0, -1), new(.9f, .93f, 1f, 1f), .35f),
            ("InventoryFront", new(0, 1, 0), new(1f, .97f, .92f, 1f), .55f), ("InventoryBack", new(0, -1, 0), new(1f, .97f, .92f, 1f), .55f),
            ("InventoryLeft", new(-1, 0, 0), new(.88f, .94f, 1f, 1f), .45f), ("InventoryRight", new(1, 0, 0), new(.88f, .94f, 1f, 1f), .45f),
        ];
        foreach (var light in lights) inventory.entityDescs.Add(Fill(native, light.Name, light.Direction, light.Colour, light.Brightness));
        using var output = new MemoryStream();
        using (var writer = new AC2Writer(output)) inventory.write(writer);
        var replacement = output.ToArray();
        using var check = new AC2Reader(new MemoryStream(replacement));
        var edited = new UIScene(check);
        if (check.BaseStream.Position != replacement.Length || edited.did.id != SceneId ||
            edited.entityDescs.Count != 7 || edited.entityDescs.Skip(1).Any(e => e.type != EntityType.Light || !e.packFlags.HasFlag(EntityDesc.PackFlag.OFFSET) ||
                !e.properties.groups.SelectMany(g => g.properties).Any(p => p.name == PropertyName.LightDiffuseIntensity && p.value is Waveform { amplitude: > 0 })))
            throw new InvalidDataException("The inventory scene lights did not round-trip.");
        return replacement;
    }

    // Each light is packed as the native one is, its place in the scene (OFFSET) included (4 December 2026, your "fix inventory, so the players are
    // visibly lit": the figure was black even in daylight). The first versions packed only the type, properties and name: a light with no place
    // lit nothing, yet a scene with lights is lit by them alone, so the figure went black everywhere.
    private static EntityDesc Fill(EntityDesc template, string name, Vector3 direction, RGBAColor colour, float brightness) =>
        new()
        {
            packFlags = template.packFlags | EntityDesc.PackFlag.TYPE | EntityDesc.PackFlag.PROPERTIES | EntityDesc.PackFlag.WBNAME,
            did = template.did,
            runtimeId = template.runtimeId,
            dataId = template.dataId,
            packageType = template.packageType,
            offset = template.packFlags.HasFlag(EntityDesc.PackFlag.OFFSET) ? template.offset : Matrix4x4.Identity,
            scale = template.scale,
            version = template.version,
            wbId = template.wbId,
            comments = template.comments,
            inside = template.inside,
            type = EntityType.Light,
            wbName = name,
            properties = new PropertyCollection
            {
                groups = template.properties.groups.Select(g => new PropertyGroup
                {
                    name = g.name,
                    properties = g.properties.Select(p => new BaseProperty
                    {
                        name = p.name,
                        type = p.type,
                        group = p.group,
                        value = p.name switch
                        {
                            PropertyName.LightDirection => direction,
                            PropertyName.LightDiffuse => colour,
                            // The native light's own waveform with only its base changed: every light in the 2002 data has amplitude 1 and
                            // frequency 1; the first versions left them 0.
                            PropertyName.LightDiffuseIntensity when p.value is Waveform native => new Waveform
                            {
                                type = native.type, baseValue = brightness, baseVel = native.baseVel, amplitude = native.amplitude,
                                amplitudeVel = native.amplitudeVel, phase = native.phase, phaseVel = native.phaseVel, frequency = native.frequency,
                                frequencyVel = native.frequencyVel, roughness = native.roughness, roughnessVel = native.roughnessVel,
                            },
                            _ => p.value,
                        },
                    }).ToList(),
                }).ToList(),
            },
        };
}
