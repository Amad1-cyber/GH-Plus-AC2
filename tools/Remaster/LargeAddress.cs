namespace MODAC2.Remaster;

/// <summary>
/// Remastery grade 2 (0.4.38): the generated client may use 4 GB of memory instead of 2 GB. The 2002 ac2client.exe is a
/// 32-bit program without the "large address aware" flag. With the 2x textures its address space ran out, and on 29 November
/// it crashed twice copying a string into memory it could not get (offset 0x3E66F, an access violation 16 to 22 s after
/// entering the world). Setting IMAGE_FILE_LARGE_ADDRESS_AWARE in the copy's header gives it the whole 4 GB a 32-bit program
/// can have on 64-bit Windows: the usual remedy for games of its time. Only the generated copy is changed, never the
/// installed game.
/// </summary>
internal static class LargeAddress
{
    private const ushort LargeAddressAware = 0x20;

    /// <summary>True when the flag was set now, false when the copy already had it.</summary>
    public static bool Apply(string clientFolder)
    {
        var exe = Path.Combine(clientFolder, "ac2client.exe");
        var bytes = File.ReadAllBytes(exe);
        var pe = BitConverter.ToInt32(bytes, 0x3C);
        if (pe <= 0 || pe + 24 + 68 > bytes.Length || BitConverter.ToUInt32(bytes, pe) != 0x00004550)
            throw new InvalidDataException($"{exe} is not a Windows program.");
        var characteristicsAt = pe + 4 + 18; // IMAGE_FILE_HEADER.Characteristics
        var characteristics = BitConverter.ToUInt16(bytes, characteristicsAt);
        if ((characteristics & LargeAddressAware) != 0) return false;
        BitConverter.GetBytes((ushort)(characteristics | LargeAddressAware)).CopyTo(bytes, characteristicsAt);
        var checksumAt = pe + 24 + 64; // IMAGE_OPTIONAL_HEADER.CheckSum (the same place in PE32 and PE32+)
        if (BitConverter.ToUInt32(bytes, checksumAt) != 0)
            BitConverter.GetBytes(Checksum(bytes, checksumAt)).CopyTo(bytes, checksumAt);
        File.WriteAllBytes(exe + ".tmp", bytes);
        File.Move(exe + ".tmp", exe, true);
        return true;
    }

    public static bool IsSet(string clientFolder)
    {
        var bytes = File.ReadAllBytes(Path.Combine(clientFolder, "ac2client.exe"));
        var pe = BitConverter.ToInt32(bytes, 0x3C);
        return (BitConverter.ToUInt16(bytes, pe + 4 + 18) & LargeAddressAware) != 0;
    }

    /// <summary>The PE header checksum (as CheckSumMappedFile computes it): 16-bit words folded with carry, plus the length.</summary>
    internal static uint Checksum(byte[] data, int checksumAt)
    {
        ulong sum = 0;
        for (var i = 0; i < data.Length; i += 2)
        {
            if (i == checksumAt || i == checksumAt + 2) continue;
            sum += i + 1 < data.Length ? BitConverter.ToUInt16(data, i) : data[i];
            sum = (sum & 0xFFFF) + (sum >> 16);
        }
        sum = (sum & 0xFFFF) + (sum >> 16);
        return (uint)sum + (uint)data.Length;
    }
}
