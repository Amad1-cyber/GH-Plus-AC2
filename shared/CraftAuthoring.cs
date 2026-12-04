namespace MODAC2.WorldCraft;

public sealed record CraftQuest(uint Id, string Title, string Text, string Giver, string Target, uint Count, uint Level, uint Experience, bool Once, uint RewardItem = 0)
{
    public const uint FirstId = 0x4CE00000, LastId = 0x4CEFFFFF;

    public void Validate()
    {
        if (Id is < FirstId or > LastId || string.IsNullOrWhiteSpace(Title) || Title.Length > 80 || Title.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(Text) || Text.Length > 500 || Text.Any(char.IsControl) ||
            Count is < 1 or > 100 || Level is < 1 or > 150 || Experience is < 1 or > 10_000_000 ||
            string.IsNullOrEmpty(Giver) || string.IsNullOrEmpty(Target) || CraftActor.ParseId(Giver) == 0 || CraftActor.ParseId(Target) == 0)
            throw new InvalidDataException("Enter a giver, a creature, a title and instructions, 1–100 defeats, level 1–150 and 1–10,000,000 XP.");
    }
}

/// <summary>One outdoor vertex, shared by every landblock meeting at the same 10-metre grid coordinate.</summary>
public readonly record struct CraftLandVertex(byte? Height, byte? Material)
{
    public const int Last = 4096, Limit = 50_000;
    public static int Key(int x, int y) => x * (Last + 1) + y;
    public static (int X, int Y) Coordinates(int key) => (key / (Last + 1), key % (Last + 1));
    public static bool IsValid(int key, CraftLandVertex edit) =>
        key >= 0 && key <= Key(Last, Last) && (edit.Height.HasValue || edit.Material.HasValue);
}
