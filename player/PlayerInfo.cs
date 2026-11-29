namespace MODAC2.Player;

/// <summary>The Player's name in each edition (see Directory.Build.props): its window, its saved sign-in's folder.</summary>
internal static class PlayerInfo
{
#if OPEN_EDITION
    public const string Name = "GH+ AC2 Player";
    public const string Tagline = "Play on any GH+ AC2 world · encrypted sign-in · no hosting";
#else
    public const string Name = "MOD-AC2S Player";
    public const string Tagline = "Play on Kingsland at " + MODAC2.Online.TunnelLink.SiteHost + " · encrypted sign-in";
#endif
}
