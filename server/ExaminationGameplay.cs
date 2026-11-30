// SPDX-License-Identifier: AGPL-3.0-only
// The examination request was recorded from the real 2002 game; the profile's node layout was read from the 2002 client's
// own code (see ExaminationReply.Profile). Pyrealium's build-7148 natives and AC2RE's 2017 definitions describe LATER
// clients and differ: their break nodes have no appearance word, the 2002 ones do.
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// An examine request from the game (<c>0x820A0007</c>): the object it names, and its own bytes, which the reply
/// echoes so the game can match the profile to the request it is waiting on.
/// </summary>
internal readonly record struct ExamineRequest(bool Clear, uint Kind, ulong Target, byte[] Native)
{
    public const uint ObjectKind = 0x40000002;

    /// <summary>
    /// The arguments are a native-object graph: five header words, the native type, the request's own words and a
    /// zero field count. The 2002 game (build 6330, checked against what it really sent) packs an object request as
    /// [kind][object id (two words)] and a request to clear the panel as [0]. Later clients put an admin word after
    /// the kind, and the newest add a tab word at the end; those are read too.
    /// </summary>
    public static bool TryRead(byte[] args, out ExamineRequest request)
    {
        request = default;
        if (args.Length is < 32 or > 64 || args.Length % 4 != 0) return false;
        uint Word(int index) => BitConverter.ToUInt32(args, index * 4);
        var last = args.Length / 4 - 1;
        // Word 2 is the id the game gave the request object; it counts up from some starting point and is never 0.
        if (Word(0) != 5 || Word(1) != 1 || Word(2) is 0 or uint.MaxValue || Word(3) != 0x44000100 || Word(4) != 0 ||
            Word(5) >> 16 != 0xFFFF || Word(last) != 0) return false;

        var native = args[24..^4];
        var kind = Word(6);
        if (kind == 0) { request = new ExamineRequest(true, 0, 0, native); return true; }
        if (kind != ObjectKind || native.Length < 12) { request = new ExamineRequest(false, kind, 0, native); return true; }
        // 12 bytes: [kind][id]. Longer: [kind][admin][id], then possibly the tab word 0x203.
        var at = native.Length == 12 ? 7 : 8;
        request = new ExamineRequest(false, kind, Word(at) | ((ulong)Word(at + 1) << 32), native);
        return true;
    }

    /// <summary>The request carries the panel's tab word (newer clients only), so the profile must end with it too.</summary>
    public bool Extended => Native.Length >= 20;
}

internal static class ExaminationReply
{
    public const uint ProfileCall = 0x820A0009;
    private const int MaxLines = 12, MaxLineLength = 480;

    // Later clients style the name row separately (0xBE5B6513, from retail captures), but that id is not defined anywhere
    // in this 2002 client's data. 0x33BE4035 is: it is a key in the text-style table (record 0x22000001 of
    // local_English.dat). So every row, the name included, uses it rather than risk an unknown style.
    private const uint NameStyle = RowStyle, RowStyle = 0x33BE4035;

    /// <summary>
    /// The profile as the 2002 client reads it (read from the client's own code, ExaminationProfile at 0x59B6D0 and
    /// ExaminationDataNode at 0x59B720 in ac2client.exe): the request it answers, then a count, then the nodes, and nothing
    /// after. EVERY node is <c>[type][order][appearance]</c> followed by its value: text nodes carry a StringInfo, and a
    /// break (or a tab) carries nothing but still has the appearance word. Until 0.4.6 the breaks were written without it,
    /// which shifted every word after the first break, so the game threw the whole reply away and the examine panel
    /// stayed on "Waiting for response from server".
    /// </summary>
    public static RawMessage Profile(ExamineRequest request, StringInfo name, IEnumerable<string> lines)
    {
        var rows = lines.Select(Clean).Where(line => line.Length > 0).Take(MaxLines).ToList();
        return Script2002.Call(ProfileCall, Script2002.Build(w =>
        {
            foreach (var word in new uint[] { 5, 1, 1, 0x44000100, 0, 0xFFFF0099 }) w.Write(word);
            w.Write(request.Native);                         // the request, exactly as the game sent it
            w.Write((uint)((rows.Count + 1) * 2));           // every row is a text node followed by a break
            uint order = 0;
            Row(w, ref order, NameStyle, name);
            foreach (var row in rows) Row(w, ref order, RowStyle, new StringInfo(row));
            if (request.Extended) w.Write(0x203u);
            w.Write(0u);                                     // the object's field count
        }));
    }

    private static void Row(AC2Writer w, ref uint order, uint style, StringInfo text)
    {
        w.Write(0x40000004u); w.Write(++order); w.Write(style); text.write(w);   // string: type, order, appearance, text
        w.Write(0x40000006u); w.Write(++order); w.Write(0u);                     // break: type, order, appearance, no value
    }

    private static string Clean(string line)
    {
        var text = new string(line.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length > MaxLineLength ? text[..MaxLineLength] : text;
    }
}

internal sealed partial class GameServer
{
    private static readonly (uint Slot, string Name)[] EquipmentSlots =
    [
        (0x1, "Head"), (0x2, "Torso"), (0x4, "Back"), (0x8, "Legs"), (0x10, "Feet"), (0x20, "Hands"),
        (0x40, "Main hand"), (0x80, "Off hand"), (0x100, "Ring I"), (0x200, "Ring II"), (0x400, "Neck")
    ];

    private int _examineRequestsLogged;

    /// <summary>The examine panel asks about whatever is selected and waits until it is answered.</summary>
    private void HandleExamine(Connection client, byte[] arguments)
    {
        if (_examineRequestsLogged < 3)
        {
            _examineRequestsLogged++; // the first few are written out in full, to check the layout against the real game
            Log.Info($"Examine request ({arguments.Length} bytes): {Convert.ToHexString(arguments)}");
        }
        if (!ExamineRequest.TryRead(arguments, out var request))
        {
            Log.Info($"An examine request from {client.Playing!.Name} could not be read ({arguments.Length} bytes).");
            return;
        }
        if (request.Clear) return; // the panel clears its request when nothing is selected

        var (name, lines) = request.Kind == ExamineRequest.ObjectKind
            ? Describe(client, request.Target)
            : (new StringInfo("Details"), ["No details are available for this."]);
        client.Send(ExaminationReply.Profile(request, name, lines));
    }

    /// <summary>What the examine panel shows for one object this client may look at.</summary>
    private (StringInfo Name, List<string> Lines) Describe(Connection client, ulong id)
    {
        var self = client.Playing!;

        var person = self.Id == id
            ? self
            : _clients.Values.FirstOrDefault(other => other.Playing?.Id == id && client.Visible.Contains(id))?.Playing;
        if (person is not null)
        {
            var about = PersonLines(person, person == self);
            if (person.Kingdom.Length > 0) about.Add($"Pledged to the {person.Kingdom}.");
            if (CharacterById(person.Patron) is { } patron) about.Add($"Sworn to {patron.Name}.");
            if (person == self)
            {
                var armour = ArmourOf(self);
                about.Add(armour > 0 ? $"Armour {armour}: creatures' blows do {ArmourRule.Percent(armour)}% of their damage." : "Armour 0 (nothing worn on the body).");
            }
            return (new StringInfo(person.Name), about);
        }

        var owned = self.Items.FirstOrDefault(item => item.Id == id);
        if (owned is not null) return (ItemName(owned), ItemLines(owned, owned.Equipped != 0 ? EquippedWhere(owned) : "In your backpack."));

        var loot = _corpseLoot.Values.Where(corpse => corpse.Owner == self.Id).SelectMany(corpse => corpse.Items)
            .FirstOrDefault(item => item.Id == id);
        if (loot is not null) return (ItemName(loot), ItemLines(loot, "In the loot container."));

        if (_world?.Population.Actors.TryGetValue(id, out var actor) == true && client.Visible.Contains(id))
            return (actor.NativeName ?? new StringInfo(actor.Name), ActorLines(self, actor));

        return (new StringInfo("Unknown"), ["That object is not available to examine."]);
    }

    private static StringInfo ItemName(SavedItem item) => item.NativeName ?? new StringInfo(item.Name);

    private static string EquippedWhere(SavedItem item) => item.Equipped switch
    {
        0x40 => "Equipped in your main hand.",
        0x80 => "Equipped in your off hand.",
        var slot when Apparel.IsSlot(slot) => $"Worn on your {Apparel.SlotName(slot)}.",
        _ => "Equipped."
    };

    private List<string> ItemLines(SavedItem item, string where)
    {
        var lines = new List<string> { where };
        if (item.Quantity > 1) lines.Add($"Quantity: {item.Quantity}.");
        if (item.CraftedRecipe != 0) lines.Add($"Crafted by {item.CraftedBy}, recipe {item.CraftedRecipe}; Kingsland quality bonus +{item.CraftQuality} weapon damage or armour.");
        if (item.LootGrade > 0) lines.Add($"Treasure grade: {TreasureCatalog.Grades[Math.Min(item.LootGrade, TreasureCatalog.MaximumGrade)]}, +{item.LootGrade} {(item.Implement != 0 ? "weapon damage when held" : "armour when worn")} (Kingsland's rule).");
        // An authored item's own words (the Hollow Crown: "Welcome to Kingsland").
        if (item.Text.Length > 0) lines.Add(item.Text);
        if (item.ArmourOverride >= 0) lines.Add($"Defense {item.ArmourOverride}.");
        if (item.ExperienceBonus > 0) lines.Add($"Receive {item.ExperienceBonus}% bonus experience when worn.");
        if (item.Bonded) lines.Add("Attuned to you: it stays with you when you die and cannot be given away.");
        var slots = EquipmentSlots.Where(s => (item.Mask & s.Slot) != 0).Select(s => s.Name).ToList();
        if (slots.Count > 0) lines.Add("Worn in: " + string.Join(", ", slots));
        // Clothing and armour fit only the bodies their worn table names.
        if (item.Worn is { Count: > 0 } worn) lines.Add($"Made for {Apparel.Wearers(worn)}.");
        if (item.UsableBy.Length > 0) lines.Add($"Usable by {ItemSpecies.Plural(item.UsableBy)}.");
        if ((item.Mask & BodyArmourSlots) != 0) lines.Add($"Armour {Armour.Of(item.Name) + item.Bonus} when worn (Kingsland's armour rule).");
        else if (Armour.ShieldOf(item.Name) is { } shield) lines.Add($"Armour {shield + item.Bonus} carried in the off hand (Kingsland's armour rule).");
        return lines;
    }

    private static List<string> PersonLines(SavedCharacter c, bool self)
    {
        var lines = new List<string> { c.Species.ToString(), $"Level {c.Level}", $"Health: {c.Health} / {c.HealthCap}" };
        if (c.Health == 0) lines.Add("Dead");
        if (!self) return lines;
        lines.Add($"Vigor: {c.Vigor} / {c.VigorCap}");
        lines.Add(c.VitaePenalty == 0 ? "You are currently at full vitae." : $"Your Vitae is at {Vitae.Percent(c.VitaePenalty)}.");
        lines.Add($"Experience: {c.Experience}");
        lines.Add($"Available experience: {c.AvailableExperience}");
        lines.Add($"Gold: {c.Gold}");
        lines.Add($"Skill credits: {c.SkillCredits}");
        if (c.Binding is not null) lines.Add("Bound to a lifestone.");
        return lines;
    }

    private List<string> ActorLines(SavedCharacter self, WorldActor actor)
    {
        var lines = new List<string>();
        if (actor.IsCreature)
        {
            if (actor.Health == 0)
            {
                lines.Add("Defeated.");
                lines.Add(!_corpseLoot.TryGetValue(actor.Id, out var loot) ? "There is nothing to loot."
                    : loot.Owner == self.Id ? "You can loot this corpse." : "You cannot loot this corpse.");
            }
            else
            {
                lines.Add($"Level {actor.Level}");
                lines.Add($"Health: {actor.Health} / {actor.Maximum}");
                lines.Add($"Chance to hit this target: {Math.Round(CombatRules.PlayerHitChance(self, actor) * 100)}%");
            }
            return lines;
        }
        if (actor.IsLifestone) lines.Add("Lifestone. Double-click nearby to bind here.");
        else if (actor.IsPortal)
        {
            lines.Add("Portal. Double-click nearby to travel.");
            if (actor.RequiredLevel > 1) lines.Add($"Requires level {actor.RequiredLevel}.");
        }
        else if (actor.IsNpc)
        {
            if (actor.Description.Length > 0) lines.Add(actor.Description);
            lines.Add(actor.Topics.Count > 0 || actor.Description.Length > 0 ? "Double-click to hear what it has to say." : "Double-click to interact.");
            lines.Add("Select and use @topics, then @ask SUBJECT for advice; @ask about reads this description.");
        }
        else lines.Add("A part of the world.");
        return lines;
    }
}
