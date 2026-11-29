using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace MODAC2.WorldCraft;

public sealed class CraftPoint
{
    public string Cell { get; set; } = "75B90031";
    public float X { get; set; } = 135;
    public float Y { get; set; } = 15;
    public float Z { get; set; } = 126.5f;
    public byte Heading { get; set; }
    [Browsable(false)] public uint CellId => uint.Parse(Cell.Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber);
    public void Validate()
    {
        var cell = CellId;
        if ((cell & 0xFFFF) == 0 || !float.IsFinite(X) || !float.IsFinite(Y) || !float.IsFinite(Z) || Math.Abs(X) > 10000 || Math.Abs(Y) > 10000 || Math.Abs(Z) > 10000)
            throw new InvalidDataException("Choose a real cell and finite coordinates within 10,000 metres.");
        if ((cell & 0xFFFF) <= 64 && (X < 0 || X >= 160 || Y < 0 || Y >= 160))
            throw new InvalidDataException("Outdoor X and Y must be within their 160-metre landblock.");
    }
    public override string ToString() => $"{Cell}: {X:0.00}, {Y:0.00}, {Z:0.00}";
}

public sealed class CraftActor
{
    [Category("Identity"), ReadOnly(true)] public string Id { get; set; } = "";
    [Category("Identity"), ReadOnly(true)] public string TemplateId { get; set; } = "";
    [Category("Identity"), ReadOnly(true)] public string Kind { get; set; } = "Prop";
    [Category("Identity")] public string Name { get; set; } = "";
    [Category("Placement")] public string Cell { get; set; } = "75B90031";
    [Category("Placement")] public float X { get; set; }
    [Category("Placement")] public float Y { get; set; }
    [Category("Placement")] public float Z { get; set; }
    [Category("Placement")] public byte Heading { get; set; }
    [Category("Placement")] public float Scale { get; set; } = 1;
    [Category("State")] public bool Enabled { get; set; } = true;
    [Category("Combat")] public uint Level { get; set; } = 1;
    [Category("Combat")] public uint Health { get; set; } = 100;
    [Category("Combat")] public uint Damage { get; set; } = 5;
    [Category("Combat")] public uint Experience { get; set; } = 10;
    [Category("Combat")] public float Perception { get; set; }
    [Category("Combat")] public float Leash { get; set; }
    [Category("NPC")] public string Description { get; set; } = "";
    [Browsable(false)] public CraftPoint Point => new() { Cell = Cell, X = X, Y = Y, Z = Z, Heading = Heading };
    public void Validate()
    {
        _ = ParseId(Id); _ = ParseId(TemplateId); Point.Validate();
        if (Name.Length is < 1 or > 120 || Description.Length > 4000 || !float.IsFinite(Scale) || Scale is < .1f or > 10 ||
            Level > 150 || Health is < 1 or > 10000000 || Damage > 1000000 || Experience > 10000000 ||
            !float.IsFinite(Perception) || !float.IsFinite(Leash) || Perception is < 0 or > 500 || Leash is < 0 or > 2000)
            throw new InvalidDataException($"Invalid name, scale or combat values for {Name}.");
    }
    public static ulong ParseId(string value) => ulong.Parse(value.Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber);
    public override string ToString() => Name;
}

public sealed class CraftClimate
{
    [Description("Use the chosen hour when the server next starts. Native day/night continues at normal speed.")]
    public bool OverrideStartHour { get; set; }
    public double StartHour { get; set; } = 12;
    [Description("Enable authored native sky/fog/rain values when Apply climate to client is used.")]
    public bool OverrideSky { get; set; }
    public float FogNear { get; set; } = 80;
    public float FogFar { get; set; } = 500;
    public string FogColor { get; set; } = "A7B6C6";
    public float DirectBrightness { get; set; } = 1;
    public float AmbientBrightness { get; set; } = .5f;
    public float RainAmount { get; set; }
    public float WindX { get; set; }
    public float WindY { get; set; }
    public void Validate()
    {
        if (!double.IsFinite(StartHour) || StartHour is < 0 or >= 24 || !float.IsFinite(FogNear) || !float.IsFinite(FogFar) ||
            FogNear < 0 || FogFar <= FogNear || FogFar > 5000 || FogColor.Length != 6 || !uint.TryParse(FogColor, NumberStyles.HexNumber, null, out _) ||
            !float.IsFinite(DirectBrightness) || DirectBrightness is < 0 or > 4 || !float.IsFinite(AmbientBrightness) || AmbientBrightness is < 0 or > 4 ||
            !float.IsFinite(RainAmount) || RainAmount is < 0 or > 1 || !float.IsFinite(WindX) || Math.Abs(WindX) > 100 || !float.IsFinite(WindY) || Math.Abs(WindY) > 100)
            throw new InvalidDataException("Invalid climate: hour 0-24, fog far greater than near, RGB hex colour, brightness 0-4 and rain 0-1 are required.");
    }
}

public sealed class CraftDocument
{
    public int Schema { get; set; } = 1;
    public List<CraftActor> Actors { get; set; } = new();
    public Dictionary<string, CraftPoint> PlayerStarts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public CraftClimate Climate { get; set; } = new();
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Json))!;
    public void Validate()
    {
        if (Schema != 1 || Actors.Count > 20000 || Actors.Select(a => CraftActor.ParseId(a.Id)).Distinct().Count() != Actors.Count)
            throw new InvalidDataException("Unsupported world schema or duplicate/excessive actor IDs.");
        foreach (var actor in Actors) actor.Validate();
        foreach (var start in PlayerStarts)
        {
            if (start.Key is not ("Human" or "Lugian" or "Tumerok")) throw new InvalidDataException("Start species must be Human, Lugian or Tumerok.");
            start.Value.Validate();
        }
        Climate.Validate();
    }
    public static CraftDocument Load(string path)
    {
        if (!File.Exists(path)) return new();
        var doc = JsonSerializer.Deserialize<CraftDocument>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("Empty world craft document.");
        doc.Validate(); return doc;
    }
    public void Save(string path)
    {
        Validate(); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        { JsonSerializer.Serialize(stream, this, Json); stream.Flush(true); }
        if (File.Exists(path))
        {
            var backup = Path.Combine(Path.GetDirectoryName(path)!, "craft-backups", $"world-craft-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}.json");
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!); File.Copy(path, backup);
        }
        File.Move(temporary, path, true);
    }
}
