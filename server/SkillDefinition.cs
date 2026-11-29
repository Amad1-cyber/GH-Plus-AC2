using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// A skill as the installed 2002 game data defines it. <see cref="Curve"/> is the id of the skill's
/// "Skill Advancement Table" record, read from the skill itself; <see cref="Cap"/> is its highest rank.
/// <see cref="Required"/> are the skills that must be trained first; <see cref="Forbidden"/> the skills it cannot be
/// trained alongside.
/// </summary>
internal sealed record SkillDefinition(uint Id, uint Curve, uint Species, uint Level, uint Credits, uint Cap,
    uint Flags, string Name, uint Behavior, float Range, float Reset, uint Vigor,
    Dictionary<uint, uint> Required, Dictionary<uint, uint> Forbidden)
{
    /// <summary>The skill's description (the text root word 14 names; 837 of the 864 installed skills have one).</summary>
    public string Description { get; init; } = "";

    /// <summary>Whether the description promises bonuses to critical strikes (End Game, Critical Shot, Critical Throw).</summary>
    public bool CriticalStrikes => CriticalHits.MentionsCriticalStrikes(Description);

    /// <summary>The ActiveSkill flags (root word 51 of a 52-word skill): 0x200 no weapon damage, 0x400 harmful, 0x2000 on the user.</summary>
    public uint ActiveFlags { get; init; }

    /// <summary>The effect records the skill puts on its target (root word 45's list) and on its user (word 31's).</summary>
    public uint[] TargetEffects { get; init; } = [];
    public uint[] UserEffects { get; init; } = [];
    public uint[] RequiredEffects { get; init; } = [];
    public uint[] BarringEffects { get; init; } = [];
    /// <summary>The installed script class, rather than a translated display name.</summary>
    public string ScriptName { get; init; } = "";
    public string Profession => ProfessionRules.Family(ScriptName);
    public uint NativeSpecies => ProfessionRules.Species(ScriptName) is var race and not 0 ? race : Species;
    public bool IsProfessionAdept => Profession.Length > 0 && ScriptName.EndsWith(Profession + "Adept", StringComparison.Ordinal);
    public uint ValidTargets { get; init; }
    public float AreaRadius { get; init; }

    // The skill's own flags (AC2RE's Skill.Flag).
    public bool Untrainable => (Flags & 1) != 0;
    public bool Hidden => (Flags & 2) != 0;
    public bool CannotRaise => (Flags & 4) != 0;
    public bool NotTrainableByPlayer => (Flags & 8) != 0;

    public static SkillDefinition? Read(byte[] bytes, uint expectedId, Func<StringInfo?, string> resolve, string scriptName = "")
    {
        var members = WState.Read(bytes);
        if (members is null || members.Count == 0) return null;
        var root = members[0].Fields;
        if (root.Length is not (20 or 52) || root[0] != expectedId) return null;
        float Float(int index) => BitConverter.UInt32BitsToSingle(root[index]);
        var name = resolve(WState.Find(members, root[18])?.Text);
        // Word 6 names a member that points at the advancement table record; word 12 is the highest rank.
        var table = WState.Find(members, root[6]) is { IsReference: true } reference ? reference.Extra : 0;
        return new(expectedId, table, root[1], root[2], root[15], Math.Max(1, root[12]),
            root[19],
            name.Length == 0 ? $"Skill {expectedId:X}" : name,
            root.Length == 52 ? root[21] : 0,
            root.Length == 52 && float.IsFinite(Float(50)) ? Math.Clamp(Float(50), 1, 100) : 1,
            root.Length == 52 && float.IsFinite(Float(49)) ? Math.Clamp(Float(49), 0.5f, 120) : 1,
            root.Length == 52 ? Math.Min(root[46], 1000) : 0,
            WState.HashAt(members, root[5]), WState.HashAt(members, root[3]))
        {
            Description = resolve(WState.Find(members, root[14])?.Text),
            ActiveFlags = root.Length == 52 ? root[51] : 0,
            ScriptName = scriptName,
            RequiredEffects = root.Length == 52 ? SkillEffect.ListRecords(members, root[24]) : [],
            BarringEffects = root.Length == 52 ? SkillEffect.ListRecords(members, root[27]) : [],
            ValidTargets = root.Length == 52 ? root[38] : 0,
            AreaRadius = root.Length == 52 ? AreaOf(members, root[48]) : 0,
            TargetEffects = root.Length == 52 ? SkillEffect.ListRecords(members, root[45]) : [],
            UserEffects = root.Length == 52 ? SkillEffect.ListRecords(members, root[31]) : []
        };
    }

    private static float AreaOf(IReadOnlyList<WStateMember> members, uint listId)
    {
        var list = members.FirstOrDefault(m => m.Id == listId)?.Native;
        if (list is null || list.Length < 1 || list[0] > 32 || list.Length != list[0] + 1) return 0;
        // 6330 AttackHook: area radius word 0, flags word 15 (the installed 27/33-word subclasses).
        return list.Skip(1).Select(id => members.FirstOrDefault(m => m.Id == id)?.Fields)
            .Where(w => w is { Length: 27 or 33 } && (w[15] & 1) != 0)
            .Select(w => BitConverter.UInt32BitsToSingle(w![0]))
            .Where(r => float.IsFinite(r) && r is > 0 and <= 50).DefaultIfEmpty(0).Max();
    }
}

/// <summary>
/// A skill advancement table: the experience a skill must have spent in it to reach each rank (index = rank;
/// rank 1 costs nothing). The tables are records of the installed game data; every skill names one.
/// </summary>
internal sealed record SkillAdvancement(uint Curve, ulong[] Experience)
{
    public uint MaxRank => (uint)Experience.Length - 1;

    /// <summary>Reads a table record; null unless it is a complete, never-decreasing table starting at rank 1 = 0 experience.</summary>
    public static SkillAdvancement? Read(uint id, byte[] bytes)
    {
        var members = WState.Read(bytes);
        var hash = members?.FirstOrDefault(m => m.Hash is { Count: > 1 })?.Hash;
        if (hash is null) return null;
        var max = hash.Keys.Max();
        if (max is < 2 or > 1024) return null;
        var table = new ulong[max + 1];
        for (uint rank = 1; rank <= max; rank++)
        {
            if (!hash.TryGetValue(rank, out var experience)) return null;
            table[rank] = experience;
            if (rank > 1 && table[rank] < table[rank - 1]) return null;
        }
        return table[1] == 0 ? new SkillAdvancement(id, table) : null;
    }

    /// <summary>The highest rank (not above <paramref name="cap"/>) that <paramref name="spent"/> experience pays for; at least 1.</summary>
    public uint RankFor(ulong spent, uint cap)
    {
        var limit = Math.Min(cap, MaxRank);
        uint rank = 1;
        while (rank < limit && spent >= Experience[rank + 1]) rank++;
        return rank;
    }

    /// <summary>The experience spent on a skill that has exactly this rank.</summary>
    public ulong SpentAt(uint rank) => Experience[Math.Clamp(rank, 1u, MaxRank)];

    /// <summary>What it costs, from <paramref name="spent"/> experience, to reach the next rank; null at the highest rank.</summary>
    public ulong? CostToRaise(ulong spent, uint cap)
    {
        var next = RankFor(spent, cap) + 1;
        if (next > Math.Min(cap, MaxRank)) return null;
        return Experience[next] - spent;
    }
}
