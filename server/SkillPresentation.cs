namespace MODAC2.Server;

internal sealed partial class GameServer
{
    private void SendSkills(Connection client)
    {
        var character = client.Playing!;
        // RemoveInfo redraws the row while it still exists in the client's previous repository.
        foreach (var id in client.SkillsShown.Where(id => !character.Skills.ContainsKey(id)).ToArray())
        {
            client.Send(Script2002.Call(0x82140014, Script2002.Build(w => Script2002.Integer(w, id))));
            client.SkillsShown.Remove(id);
        }
        client.Send(Script2002.Skills(character));
        foreach (var id in character.Skills.Keys) SendSkillInfo(client, id);
        character.SkillDisplayNeedsRefresh = false;
    }

    private void SendSkillInfo(Connection client, uint id)
    {
        var character = client.Playing!;
        if (!character.Skills.ContainsKey(id)) return;
        var skill = _world?.Population.Skills.GetValueOrDefault(id);
        var flags = 1u | (skill?.Untrainable == true ? 2u : 0u) | (skill?.CannotRaise == true ? 16u : 0u);
        double lastUsed = -1;
        if (skill is not null && SkillCooldownRemaining(character, id) is var remaining && remaining > 0)
        { lastUsed = WireTime - skill.Reset + remaining; flags |= 32; }
        var bits = BitConverter.DoubleToUInt64Bits(lastUsed);
        // WM_Skill::UpdateInfo redraws this row. UpdateRepository takes a repository header.
        client.Send(Script2002.Call(0x8214000D, Script2002.Build(w => Script2002.Graph(w,
            Script2002.Object(0x231, ((uint)bits, 0xC3), ((uint)(bits >> 32), 0xCD),
                Script2002.Int((uint)Math.Min(uint.MaxValue, character.SkillExperience.GetValueOrDefault(id))), Script2002.Int(flags),
                (0, 0xC3), (0xBFF00000, 0xCD), Script2002.Int(0), Script2002.Int(0),
                Script2002.Int(skill?.Credits ?? 0), Script2002.Int(id))))));
        client.SkillsShown.Add(id);
    }
}
