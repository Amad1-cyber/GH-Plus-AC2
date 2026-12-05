using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

/// <summary>
/// Upgrades a Remastery copy's landscape mesh from subdiv = 2 (17 x 17, 10 m) to subdiv = 4 (33 x 33, 5 m), upgrades
/// 0x13000000 (CSurfaceDesc) with slope-triggered scree and stratified cliff rock layers, smooths boxy prism mounds
/// (e.g. Cragstone) into hills/mounts while protecting buildings, roads, caves, and shorelines, and sculpts geological mountain/hill relief.
/// </summary>
internal static class TerrainUpgrade
{
    private const uint RegionDescId = 0x36000000;

    internal readonly record struct Result(
        bool Already,
        bool RegionUpdated,
        bool StrataUpdated,
        int LandblocksUpgraded,
        int MoundsSmoothed,
        int SculptedVertices,
        float MaxShiftMetres);

    internal static Result Apply(string directory)
    {
        var client = Path.GetFullPath(directory);
        EnsureClientClosed(client);

        var portalPath = Path.Combine(client, "portal.dat");
        var cellPath = Path.Combine(client, "cell_1.dat");
        if (!File.Exists(portalPath) || !File.Exists(cellPath))
            throw new FileNotFoundException("Choose a game or Remastery folder containing portal.dat and cell_1.dat.", portalPath);

        var regionUpdated = false;
        var strataUpdated = false;
        float[] heightTable;
        var portalEditHashes = new Dictionary<uint, (string Kind, string Before, string After)>();

        string? tempPortal = null;
        try
        {
            using (var portal = new DatReader(portalPath))
            {
                var rawRegion = portal.readFileBytes(new DataId(RegionDescId));
                if (rawRegion.Length != 1076 || BinaryPrimitives.ReadUInt32LittleEndian(rawRegion) != RegionDescId)
                    throw new InvalidDataException("Unsupported landscape region record 0x36000000.");

                heightTable = new float[256];
                for (var i = 0; i < 256; i++)
                    heightTable[i] = BitConverter.ToSingle(rawRegion, 52 + i * 4);

                var edits = new Dictionary<uint, byte[]>();
                var subdiv = BinaryPrimitives.ReadInt32LittleEndian(rawRegion.AsSpan(12));
                if (subdiv == 2)
                {
                    var updatedRegion = (byte[])rawRegion.Clone();
                    BinaryPrimitives.WriteInt32LittleEndian(updatedRegion.AsSpan(12), 4);
                    edits[RegionDescId] = updatedRegion;
                    portalEditHashes[RegionDescId] = ("terrain-lattice", Sha256(rawRegion), Sha256(updatedRegion));
                    regionUpdated = true;
                }
                else if (subdiv != 4)
                {
                    throw new InvalidDataException($"Unsupported landscape subdivision ({subdiv}) in 0x36000000.");
                }

                if (portal.contains(new DataId(Meadow.SurfaceDescription)))
                {
                    var rawSd = portal.readFileBytes(new DataId(Meadow.SurfaceDescription));
                    if (SurfaceStrata.Upgrade(rawSd) is { } updatedSd)
                    {
                        edits[Meadow.SurfaceDescription] = updatedSd;
                        portalEditHashes[Meadow.SurfaceDescription] = ("surface-strata", Sha256(rawSd), Sha256(updatedSd));
                        strataUpdated = true;
                    }
                }

                if (edits.Count > 0)
                {
                    tempPortal = portalPath + ".terrain.tmp";
                    using (var writer = new NativeDatWriter(tempPortal, portal))
                    {
                        foreach (var id in portal.dids.OrderBy(d => d.id))
                            writer.Add(id.id, edits.GetValueOrDefault(id.id) ?? portal.readFileBytes(id), portal.getEntry(id).date);
                        writer.Complete();
                    }
                    using (var verify = new DatReader(tempPortal))
                    {
                        if (!verify.dids.Select(d => d.id).ToHashSet().SetEquals(portal.dids.Select(d => d.id)))
                            throw new InvalidDataException("Terrain portal.dat rewrite lost records.");
                        foreach (var (id, bytes) in edits)
                            if (!verify.readFileBytes(new DataId(id)).SequenceEqual(bytes))
                                throw new InvalidDataException($"Terrain portal.dat read-back mismatch on {id:X8}.");
                        NativeDatRepair.Validate(verify);
                    }
                }
            }
            if (tempPortal is not null)
            {
                ClearReadOnly(portalPath);
                File.Move(tempPortal, portalPath, overwrite: true);
                tempPortal = null;
            }
        }
        finally
        {
            if (tempPortal is not null) try { File.Delete(tempPortal); } catch (IOException) { }
        }

        // Check if cell_1.dat is already subdivided at 33x33 (1089 vertices).
        var manifestPath = Path.Combine(client, "remaster-grade1.json");
        var recordedTerrainVersion = ReadTerrainVersion(manifestPath);
        var upgradedBlocks = 0;
        var moundsSmoothed = 0;
        var sculptedVertices = 0;
        var maxShift = 0f;
        var cellUpdated = false;

        string? tempCell = null;
        try
        {
            using (var cells = new DatReader(cellPath))
            {
                var blockIds = cells.dids.Where(d => (d.id & 0xFFFF) == 0xFFFF).ToList();
                if (blockIds.Count == 0)
                    throw new InvalidDataException("cell_1.dat contains no landblock data records.");

                bool needsCellUpgrade;
                using (var sample = cells.getFileReader(blockIds[0]))
                {
                    var first = new CLandBlockData(sample);
                    needsCellUpgrade = first.heights.Count != 1089 || recordedTerrainVersion > 0 && recordedTerrainVersion < TerrainGeology.Version;
                    if (first.heights.Count != 289 && first.heights.Count != 1089)
                        throw new InvalidDataException($"Unsupported landblock vertex count ({first.heights.Count}).");
                }

                if (needsCellUpgrade)
                {
                    var minBx = blockIds.Min(d => (int)(d.id >> 24));
                    var maxBx = blockIds.Max(d => (int)(d.id >> 24));
                    var minBy = blockIds.Min(d => (int)((d.id >> 16) & 255));
                    var maxBy = blockIds.Max(d => (int)((d.id >> 16) & 255));
                    var blocksX = maxBx - minBx + 1;
                    var blocksY = maxBy - minBy + 1;
                    var sideX = blocksX * 16 + 1;
                    var sideY = blocksY * 16 + 1;

                    var z10 = new float[sideX * sideY];
                    var cellInfo10 = new uint[sideX * sideY];
                    var blockHeaders = new Dictionary<uint, (uint LbiDid, uint PathmapDid)>(blockIds.Count);

                    foreach (var id in blockIds)
                    {
                        using var r = cells.getFileReader(id);
                        var lb = new CLandBlockData(r);
                        if (lb.heights.Count != 289)
                            throw new InvalidDataException($"Mixed landblock size in {id.id:X8} ({lb.heights.Count}); restore baseline cell_1.dat before re-running.");
                        var bx = (int)(id.id >> 24) - minBx;
                        var by = (int)((id.id >> 16) & 255) - minBy;
                        blockHeaders[id.id] = (lb.landBlockInfoDid.id, lb.pathmapDid.id);
                        for (var c = 0; c < 17; c++)
                        {
                            var gx = bx * 16 + c;
                            var colOff = gx * sideY + by * 16;
                            for (var row = 0; row < 17; row++)
                            {
                                var idx = colOff + row;
                                var vi = c * 17 + row;
                                z10[idx] = heightTable[lb.heights[vi]];
                                cellInfo10[idx] = lb.cellInfos[vi];
                            }
                        }
                    }

                    var structures = new List<TerrainGeology.StructurePin>(4096);
                    foreach (var infoId in cells.dids.Where(d => (d.id & 0xFFFF) == 0xFFFE))
                    {
                        var bx = (int)(infoId.id >> 24) - minBx;
                        var by = (int)((infoId.id >> 16) & 255) - minBy;
                        if ((uint)bx >= (uint)blocksX || (uint)by >= (uint)blocksY) continue;
                        try
                        {
                            using var r = cells.getFileReader(infoId);
                            var hasVersion = r.ReadBoolean();
                            _ = r.ReadDataId();
                            if (hasVersion) _ = r.ReadUInt32();
                            _ = r.ReadUInt32();
                            _ = r.ReadDataId();
                            var entities = new EntityGroupDesc(r);
                            foreach (var e in entities.entities)
                            {
                                var wx = (bx * 160.0) + e.offset.M11;
                                var wy = (by * 160.0) + e.offset.M12;
                                var wz = (double)e.offset.M13;
                                var scale = Math.Clamp(Math.Max(e.scale.X, e.scale.Y), 1.0f, 2.5f);
                                structures.Add(new TerrainGeology.StructurePin(wx, wy, wz, 14.0 * scale, 4.0));
                            }
                        }
                        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException or NullReferenceException) { }
                    }

                    foreach (var cellId in cells.dids.Where(d => (d.id & 0xFFFF) < 0xFFFE))
                    {
                        var bx = (int)(cellId.id >> 24) - minBx;
                        var by = (int)((cellId.id >> 16) & 255) - minBy;
                        if ((uint)bx >= (uint)blocksX || (uint)by >= (uint)blocksY) continue;
                        try
                        {
                            using var r = cells.getFileReader(cellId);
                            var pos = new Position(r);
                            var flags = r.ReadEnum<CEnvCell.PackFlag>();
                            if (flags.HasFlag(CEnvCell.PackFlag.SEEN_OUTSIDE))
                            {
                                var o = pos.frame.pos;
                                structures.Add(new TerrainGeology.StructurePin(bx * 160.0 + o.X, by * 160.0 + o.Y, o.Z, 18.0, 4.5));
                            }
                        }
                        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException or NullReferenceException) { }
                    }

                    var pin = TerrainGeology.ClassifyPins(z10, cellInfo10, blocksX, blocksY, structures);
                    var zSmooth = TerrainGeology.SmoothMounds(z10, pin, blocksX, blocksY, out moundsSmoothed, out maxShift);

                    tempCell = cellPath + ".terrain.tmp";
                    var heights5m = new byte[1089];
                    var cellInfos5m = new uint[1089];
                    using (var writer = new NativeDatWriter(tempCell, cells))
                    {
                        foreach (var id in cells.dids.OrderBy(d => d.id))
                        {
                            if ((id.id & 0xFFFF) == 0xFFFF && blockHeaders.TryGetValue(id.id, out var hdr))
                            {
                                var bx = (int)(id.id >> 24) - minBx;
                                var by = (int)((id.id >> 16) & 255) - minBy;
                                var gx0 = bx * 32;
                                var gy0 = by * 32;
                                for (var c = 0; c < 33; c++)
                                    for (var row = 0; row < 33; row++)
                                    {
                                        var vi = c * 33 + row;
                                        var (hIdx, ci, sculpted) = TerrainGeology.Evaluate5m(
                                            zSmooth, z10, pin, cellInfo10, heightTable, blocksX, blocksY, gx0 + c, gy0 + row);
                                        heights5m[vi] = hIdx;
                                        cellInfos5m[vi] = ci;
                                        if (sculpted) sculptedVertices++;
                                    }
                                var packed = TerrainGeology.PackLandBlockData(id.id, hdr.LbiDid, hdr.PathmapDid, heights5m, cellInfos5m);
                                writer.Add(id.id, packed, cells.getEntry(id).date);
                                upgradedBlocks++;
                            }
                            else
                            {
                                writer.Add(id.id, cells.readFileBytes(id), cells.getEntry(id).date);
                            }
                        }
                        writer.Complete();
                    }

                    using (var verify = new DatReader(tempCell))
                    {
                        if (!verify.dids.Select(d => d.id).ToHashSet().SetEquals(cells.dids.Select(d => d.id)))
                            throw new InvalidDataException("Terrain cell_1.dat rewrite lost records.");
                        using var checkBlock = verify.getFileReader(blockIds[0]);
                        var lbCheck = new CLandBlockData(checkBlock);
                        if (lbCheck.heights.Count != 1089)
                            throw new InvalidDataException($"Subdivided landblock {blockIds[0].id:X8} has {lbCheck.heights.Count} vertices instead of 1089.");
                        NativeDatRepair.Validate(verify);
                    }
                }
            }
            if (tempCell is not null)
            {
                ClearReadOnly(cellPath);
                File.Move(tempCell, cellPath, overwrite: true);
                tempCell = null;
                cellUpdated = true;
            }
        }
        finally
        {
            if (tempCell is not null) try { File.Delete(tempCell); } catch (IOException) { }
        }

        if ((regionUpdated || strataUpdated || cellUpdated) && File.Exists(manifestPath))
            UpdateManifest(manifestPath, portalPath, cellPath, regionUpdated || strataUpdated, cellUpdated, portalEditHashes);

        var already = !regionUpdated && !strataUpdated && !cellUpdated;
        return new Result(already, regionUpdated, strataUpdated, upgradedBlocks, moundsSmoothed, sculptedVertices, maxShift);
    }

    private static void EnsureClientClosed(string client)
    {
        foreach (var process in Process.GetProcessesByName("ac2client"))
        {
            using (process)
                if (Path.GetDirectoryName(process.MainModule?.FileName)?.Equals(client, StringComparison.OrdinalIgnoreCase) == true)
                    throw new IOException("Close the game before upgrading the Remastery landscape; try again after closing ac2client.exe.");
        }
    }

    private static int ReadTerrainVersion(string manifestPath)
    {
        try
        {
            if (!File.Exists(manifestPath)) return 0;
            var node = JsonNode.Parse(File.ReadAllText(manifestPath));
            return node?["terrainVersion"]?.GetValue<int>() ?? 0;
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return 0;
        }
    }

    private static void UpdateManifest(
        string manifestPath,
        string portalPath,
        string cellPath,
        bool portalChanged,
        bool cellChanged,
        Dictionary<uint, (string Kind, string Before, string After)> portalEditHashes)
    {
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archives = manifest["archives"]!.AsArray();

        if (portalChanged)
        {
            var portal = archives.Single(a => a!["name"]!.GetValue<string>() == "portal.dat")!;
            var manifestEdits = portal["edits"]!.AsArray();
            foreach (var (id, info) in portalEditHashes)
            {
                var hex = $"{id:X8}";
                var existing = manifestEdits.FirstOrDefault(e => e?["id"]?.GetValue<string>() == hex);
                var originalBefore = existing?["beforeSha256"]?.GetValue<string>() ?? info.Before;
                if (existing is not null) manifestEdits.Remove(existing);
                manifestEdits.Add(JsonSerializer.SerializeToNode(new { id = hex, kind = info.Kind, beforeSha256 = originalBefore, afterSha256 = info.After }));
            }
            using var pStream = File.OpenRead(portalPath);
            portal["outputSha256"] = Convert.ToHexString(SHA256.HashData(pStream));
            portal["changed"] = manifestEdits.Count;
        }

        if (cellChanged)
        {
            var cell1 = archives.FirstOrDefault(a => a?["name"]?.GetValue<string>() == "cell_1.dat");
            if (cell1 is not null)
            {
                using var cStream = File.OpenRead(cellPath);
                cell1["outputSha256"] = Convert.ToHexString(SHA256.HashData(cStream));
            }
            manifest["terrainVersion"] = TerrainGeology.Version;
        }

        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(CraftDocument.Json));
        File.Move(manifestPath + ".tmp", manifestPath, overwrite: true);
    }

    private static void ClearReadOnly(string path)
    {
        if (File.Exists(path))
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        }
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
