using System.Text.Json;
using AC2RE.Definitions;

namespace MODAC2.Server;

internal sealed class SavedCharacter
{
    public ulong Id { get; set; }
    public string Account { get; set; } = "";
    public string Name { get; set; } = "";
    public uint EntityDid { get; set; }
    public uint StartArea { get; set; }
    public SpeciesType Species { get; set; }
    public SexType Sex { get; set; }
    public ClassType Class { get; set; }
    public uint Implement { get; set; }

    /// <summary>Character creation sliders, keyed by PhysiqueType.</summary>
    public Dictionary<uint, float> Physique { get; set; } = new();

    /// <summary>Where the character was last seen; null until it first moves.</summary>
    public Placement? Position { get; set; }

    /// <summary>Counts world entries; the client uses it to tell one avatar lifetime from the next.</summary>
    public ushort Instance { get; set; }
    public uint Health { get; set; } = 100;
    public uint Vigor { get; set; } = 100;
    /// <summary>The level's maximum health and vigor, before vitae (the game's "raw level" stats 0x100 and 0x101).</summary>
    public uint MaxHealth { get; set; } = 100;
    public uint MaxVigor { get; set; } = 100;

    /// <summary>Vitae points lost to deaths and not yet earned back (0 = full vitae); see <see cref="MODAC2.Server.Vitae"/>.</summary>
    public uint VitaePenalty { get; set; }

    /// <summary>Experience earned towards winning back the next vitae point.</summary>
    public ulong VitaeProgress { get; set; }

    /// <summary>The maximum health and vigor after vitae (the game's "cached maximum" stats 0x107 and 0x108): what health
    /// and vigor can actually reach.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<ActiveEffect> Effects { get; } = new();
    [System.Text.Json.Serialization.JsonIgnore] public uint ProfessionMastery { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public uint HealthCap => Math.Max(1, (uint)SkillEffect.Modify(Effects, 0x40107, MODAC2.Server.Vitae.Cap(MaxHealth, VitaePenalty)));
    [System.Text.Json.Serialization.JsonIgnore] public uint VigorCap => Math.Max(1, (uint)SkillEffect.Modify(Effects, 0x40108, MODAC2.Server.Vitae.Cap(MaxVigor, VitaePenalty)));

    public uint Level { get; set; } = 1;
    public uint Gold { get; set; }
    public ulong Experience { get; set; }
    public ulong AvailableExperience { get; set; }
    public uint SkillCredits { get; set; }
    /// <summary>Trained skills and their ranks.</summary>
    public Dictionary<uint, uint> Skills { get; set; } = new();

    /// <summary>
    /// The experience spent on each raised skill. A skill missing here (a character saved before skills could be
    /// raised) has spent exactly what its rank costs.
    /// </summary>
    public Dictionary<uint, ulong> SkillExperience { get; set; } = new();

    /// <summary>The skill being untrained, or 0. Experience earned meanwhile is paid back from the skill's spent experience.</summary>
    public uint UntrainingSkill { get; set; }
    public Dictionary<uint, DateTimeOffset> SkillCooldowns { get; set; } = new();
    [System.Text.Json.Serialization.JsonIgnore] public bool SkillDisplayNeedsRefresh { get; set; }
    public Dictionary<uint, ActiveHunt> ActiveHunts { get; set; } = new();
    public Dictionary<uint, SavedQuestJournal> QuestJournal { get; set; } = new();
    public Dictionary<uint, DateTimeOffset> HuntCompletions { get; set; } = new();
    public Placement? Binding { get; set; }

    /// <summary>
    /// The quickslot bar, by slot: what the game last told the server with SetShortcut. Until the player changes anything
    /// (<see cref="HotbarCustomized"/>) the bar shows the species' three basic attacks in its first slots.
    /// </summary>
    public Dictionary<uint, SavedShortcut> Hotbar { get; set; } = new();
    public bool HotbarCustomized { get; set; }

    public List<SavedItem> Items { get; set; } = new();
    /// <summary>Items this character put on the ground. Kept in the same atomic save as inventory so a restart cannot duplicate a drop.</summary>
    public List<SavedGroundItem> GroundItems { get; set; } = new();
    /// <summary>Recoverable worn equipment, saved atomically with inventory.</summary>
    public List<SavedDeathCorpse> DeathCorpses { get; set; } = new();
    public Dictionary<uint, uint> CraftProgress { get; set; } = new();
    public HashSet<uint> KnownRecipes { get; set; } = new();
    public DateTimeOffset CraftReadyAt { get; set; }
    public ulong NextItemSequence { get; set; }
    public bool StarterGearGranted { get; set; }
    public bool StarterPotionGranted { get; set; }
    /// <summary>The characters on this one's friends list, by name (FriendsGameplay).</summary>
    public List<string> Friends { get; set; } = new();

    /// <summary>The kingdom pledged to at one of its stones ("Order of Dereth", "Shadow", "Dominion"), or "".</summary>
    public string Kingdom { get; set; } = "";

    /// <summary>The character this one swore allegiance to (0: none).</summary>
    public ulong Patron { get; set; }

    /// <summary>
    /// The game's window and HUD layout (UISaveLocations, native 0x6F), as it last uploaded it (0x8212000E): by layout, by window,
    /// five words each (four position values and whether it is open). Sent back at login in the options profile (bit 0x10).
    /// </summary>
    public Dictionary<uint, Dictionary<uint, uint[]>> UiLayout { get; set; } = new();
}

internal sealed class SavedGroundItem
{
    public SavedItem Item { get; set; } = new();
    public Placement Position { get; set; } = null!;
    public ushort Instance { get; set; } = 1;
}

/// <summary>One quickslot: a skill (0x40000001), an item (0x40000002) or an enumeration entry (0x40000004) and its id.</summary>
internal sealed class SavedShortcut
{
    public const uint Skill = 0x40000001, Item = 0x40000002, Enumeration = 0x40000004;
    public uint Kind { get; set; }
    public ulong Value { get; set; }
}

internal sealed class ActiveHunt
{
    public uint Kills { get; set; }
    public DateTimeOffset StartedAt { get; set; }
}

internal sealed class SavedItem
{
    public ulong Id { get; set; }
    public uint Entity { get; set; }
    public uint Visual { get; set; }
    public uint Implement { get; set; }
    public uint Mask { get; set; } = 0x40;
    public uint Hand { get; set; } = 1;
    public uint Equipped { get; set; }
    public uint CombatMode { get; set; }
    /// <summary>A readable name for chat and examination. Saved with the character.</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// The quest this item is gathered for (a quest item: the quest's id), else 0. Quest items are Kingsland's own: drawn with the
    /// vault glyphs' model, named for what they are, taken by the quest's giver when the quest is handed in.
    /// </summary>
    public uint Quest { get; set; }
    public uint Quantity { get; set; } = 1;
    public uint CraftedRecipe { get; set; }
    public string CraftedBy { get; set; } = "";
    public int CraftQuality { get; set; }
    /// <summary>Kingsland treasure's grade, 0 to 7 (<see cref="TreasureCatalog"/>): +1 weapon damage or armour each, named in the item's name.</summary>
    public int LootGrade { get; set; }
    /// <summary>What the item adds to weapon damage (held) or armour (worn, or a shield): its crafted quality and its treasure grade.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Bonus => Math.Clamp(CraftQuality, 0, 3) + Math.Clamp(LootGrade, 0, TreasureCatalog.MaximumGrade);

    /// <summary>
    /// An authored item (a quest's own reward, such as Mijeeko's Hollow Crown, 0.4.39): its literal name stays (never the base
    /// definition's), its own words show when examined, its armour replaces Kingsland's name rule when not negative, and while
    /// worn it adds <see cref="ExperienceBonus"/> percent to all experience earned.
    /// </summary>
    public bool Authored { get; set; }
    /// <summary>
    /// Attuned (bonded) to its owner (0.4.53, your "the first 3 weapons and the Hollow Crown attuned, bonded"): the starting
    /// weapons and the Hollow Crown. It stays worn when its owner dies (no corpse takes it) and cannot be given away.
    /// </summary>
    public bool Bonded { get; set; }
    public string Text { get; set; } = "";
    public int ArmourOverride { get; set; } = -1;
    public int ExperienceBonus { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public uint CraftTrait { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public uint CraftTraitAmount { get; set; }

    /// <summary>
    /// The item's own name string from the game data, variables included, so the client can build the real name.
    /// Not saved: it is filled in from the item's definition whenever the item is sent.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public AC2RE.Definitions.StringInfo? NativeName { get; set; }

    /// <summary>
    /// The item's icon: the data id its installed definition names (the weenie description's IconID). The game draws the
    /// pack icon from it; without it the pack shows an hourglass. Not saved: it is filled in whenever the item is sent.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public uint Icon { get; set; }

    /// <summary>
    /// The item's hand profile from its installed definition: where it may be worn (<see cref="Mask"/>, stat 0x113), the
    /// slot it prefers (0x11A) and the holding locations it is parented to (<see cref="Hand"/>, 0x114, and 0x115). The
    /// game's equip acknowledgement carries them. Not saved: filled in from the definition whenever items are sent.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public uint Preferred { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public uint Secondary { get; set; }

    /// <summary>
    /// For clothing and armour, how the item looks on each body: species-sex key (<see cref="Apparel.Key"/>) to the
    /// appearance record shown as worn. A body it does not name cannot wear the item. Null for items without one (weapons,
    /// jewelry). Not saved: filled in from the item's installed weenie state.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Dictionary<uint, uint>? Worn { get; set; }

    /// <summary>The slots the item keeps free while worn (stat 283): a robe the legs. Not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public uint Precluded { get; set; }

    /// <summary>The species the item's own description names ("usable by Humans and Lugians"); empty when it names none. Not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string[] UsableBy { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public EquipmentRequirements Requirements { get; set; } = new();

    /// <summary>Copies what comes from the item's definition rather than the save (see the properties above).</summary>
    public void TakeDefinitionFrom(SavedItem template)
    {
        // A crafted or graded item keeps its own (literal) name; anything else is named by its definition's own text.
        NativeName = CraftedRecipe != 0 || LootGrade > 0 || Authored ? null : template.NativeName; Icon = template.Icon;
        CraftTrait = template.CraftTrait; CraftTraitAmount = template.CraftTraitAmount;
        Preferred = template.Preferred; Secondary = template.Secondary; CombatMode = template.CombatMode;
        Worn = template.Worn; Precluded = template.Precluded; UsableBy = template.UsableBy;
        Requirements = template.Requirements;
    }

    /// <summary>
    /// The item's current lifetime stamp. The game treats an object with the id and stamp it was just told to destroy as
    /// the same, dead one, so every time an item is sent again (worn, unworn) it gets a new stamp. 0 means the stamp of the
    /// character's current world entry. Not saved.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ushort Instance { get; set; }

    public ushort InstanceFor(SavedCharacter owner) => Instance != 0 ? Instance : owner.Instance;

    /// <summary>
    /// The item object's position stamp: every parent change (<see cref="Script2002.Parent"/>, <see cref="Script2002.DeParent"/>)
    /// carries the next one, newer than any the game holds, since a CreateObject starts the object's stamps at 0. Not saved.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ushort PositionStamp { get; set; }
}

/// <summary>Characters kept in one JSON file.</summary>
internal sealed class CharacterStore
{
    public const int PerAccount = 5;

    private readonly string _path;
    private readonly List<SavedCharacter> _characters;

    /// <summary>The full path of the saved-characters file.</summary>
    public string FilePath => _path;

    public CharacterStore(string path)
    {
        _path = Path.GetFullPath(path);
        // A damaged file stops the server here rather than being overwritten with an empty list.
        _characters = File.Exists(_path)
            ? JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(_path)) ?? []
            : [];
    }

    public int Count => _characters.Count;

    public IEnumerable<SavedCharacter> For(string account) =>
        _characters.Where(c => c.Account.Equals(account, StringComparison.OrdinalIgnoreCase));

    public SavedCharacter? Find(string account, InstanceId id) => For(account).FirstOrDefault(c => c.Id == id.id);

    public (CharGenResponse Response, SavedCharacter? Character) Create(string account, CharacterCreateMsg request)
    {
        var name = request.characterName.Trim();
        if (name.Length is < 1 or > 32 || !name.All(ch => char.IsAsciiLetter(ch) || ch is ' ' or '\'' or '-'))
            return (CharGenResponse.NameBanned, null);
        if (_characters.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return (CharGenResponse.NameInUse, null);
        if (For(account).Count() >= PerAccount)
            return (CharGenResponse.NoMoreSlots, null);
        if (Appearance.Find(request.species, request.sex) is null || request.physiqueTypeValues.Count > 32 ||
            request.physiqueTypeValues.Values.Any(v => !float.IsFinite(v)))
            return (CharGenResponse.Corrupt, null);

        var next = _characters.Count == 0 ? 1UL : _characters.Max(c => c.Id & 0xFFFFFFFF) + 1;
        var character = new SavedCharacter
        {
            Id = new InstanceId(InstanceId.IdType.Player, next).id,
            Account = account,
            Name = name,
            EntityDid = request.entityDid.id,
            StartArea = request.startArea,
            Species = request.species,
            Sex = request.sex,
            Class = request.classType,
            Implement = (uint)request.implement,
            Physique = request.physiqueTypeValues.ToDictionary(p => (uint)p.Key, p => p.Value)
        };
        _characters.Add(character);
        Save();
        return (CharGenResponse.Ok, character);
    }

    /// <summary>Every saved character, for the host's commands.</summary>
    public IEnumerable<SavedCharacter> All => _characters;

    /// <summary>The character with this name on any account (names are unique on the server).</summary>
    public SavedCharacter? Named(string name) =>
        _characters.FirstOrDefault(c => c.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The host's destructive reset: the character keeps its name, account, body and look, and starts again as if just made
    /// (level 1, no experience, skills, items, gold, hunts, binding or saved position). Saves at once.
    /// </summary>
    public void ResetProgress(SavedCharacter character)
    {
        var fresh = new SavedCharacter();
        character.Position = null; character.Binding = null;
        character.Health = fresh.Health; character.Vigor = fresh.Vigor;
        character.MaxHealth = fresh.MaxHealth; character.MaxVigor = fresh.MaxVigor;
        character.VitaePenalty = 0; character.VitaeProgress = 0;
        character.Level = fresh.Level; character.Gold = 0;
        character.Experience = 0; character.AvailableExperience = 0; character.SkillCredits = fresh.SkillCredits;
        character.Skills = new(); character.SkillExperience = new(); character.UntrainingSkill = 0; character.SkillCooldowns = new();
        character.QuestJournal.Clear();
        character.Effects.Clear(); character.ProfessionMastery = 0;
        character.ActiveHunts = new(); character.HuntCompletions = new();
        character.Hotbar = new(); character.HotbarCustomized = false;
        character.Items = new(); character.StarterGearGranted = false; character.StarterPotionGranted = false;
        character.GroundItems = new();
        character.DeathCorpses = new();
        character.CraftProgress = new(); character.KnownRecipes = new(); character.CraftReadyAt = default;
        character.Kingdom = ""; character.Patron = 0;
        Save();
    }

    public bool Delete(string account, InstanceId id)
    {
        var character = Find(account, id);
        if (character is null) return false;
        _characters.Remove(character);
        Save();
        return true;
    }

    public static CharacterEntry Entry(SavedCharacter character) =>
        new(character.Id, character.Name, Appearance.VisualDesc(character));

    public void Save()
    {
        var temporary = _path + ".tmp";
        // Antivirus, sync clients and readers can briefly prevent replacement on Windows.
        // Retry the durable write before failing the gameplay request; the existing save
        // remains intact if access never returns. Bound the total wait to 375 ms.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, _characters, new JsonSerializerOptions { WriteIndented = true });
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, _path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 4 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(25 << attempt);
            }
        }
    }
}

/// <summary>One character as the selection screen shows it.</summary>
internal sealed record CharacterEntry(ulong Id, string Name, byte[] Visual)
{
    /// <summary>Used when a creation request is refused.</summary>
    public static readonly CharacterEntry None = new(0, "", new byte[4]);
}

/// <summary>
/// The 2002 client reads character names as one byte per letter; AC2RE's 2017 layouts write UTF-16.
/// These two messages are otherwise the same as AC2RE's CharacterSetMsg and CharGenVerificationMsg.
/// </summary>
internal static class Wire2002
{
    public static void WriteEntry(AC2Writer data, CharacterEntry entry)
    {
        data.Write(entry.Id);
        data.Write(entry.Name);
        data.Write(0u); // seconds greyed out
        data.Write(entry.Visual);
    }
}

internal sealed class CharacterListReply(string account, List<CharacterEntry> characters) : INetMessage
{
    public NetBlobId.Flag blobFlags => NetBlobId.Flag.OUT_OF_WORLD;
    public NetQueue queueId => NetQueue.EVENT;
    public MessageOpcode opcode => MessageOpcode.Login__CharacterSet;
    public OrderingType orderingType => OrderingType.UNORDERED;

    public void write(AC2Writer data)
    {
        data.Write((uint)characters.Count);
        foreach (var entry in characters)
            Wire2002.WriteEntry(data, entry);
        data.Write(0u); // no deleted characters
        data.Write(0u); // status
        data.Write((uint)CharacterStore.PerAccount);
        data.Write(account);
    }
}

internal sealed class CharacterCreatedReply(CharGenResponse response, CharacterEntry entry) : INetMessage
{
    public NetBlobId.Flag blobFlags => NetBlobId.Flag.OUT_OF_WORLD;
    public NetQueue queueId => NetQueue.EVENT;
    public MessageOpcode opcode => MessageOpcode.Login__CharGenVerification;
    public OrderingType orderingType => OrderingType.UNORDERED;

    public void write(AC2Writer data)
    {
        data.WriteEnum(response);
        Wire2002.WriteEntry(data, entry);
        data.Write(0u); // weenieCharGenResult
    }
}

/// <summary>Server-to-client error shown on the character screen.</summary>
internal sealed class CharacterErrorReply(CharError error) : INetMessage
{
    public NetBlobId.Flag blobFlags => NetBlobId.Flag.OUT_OF_WORLD;
    public NetQueue queueId => NetQueue.EVENT;
    public MessageOpcode opcode => MessageOpcode.Login__CharacterError;
    public OrderingType orderingType => OrderingType.UNORDERED;
    public void write(AC2Writer data) => data.WriteEnum(error);
}
