using System;
// The replays and checks that count on Kingsland's low-point vitals and attributes run with them ON (0.4.93: the shipped default is the 2002 game's own
// vitals and no attributes, your "if the 2002 version did not have attributes, disable them ... re-enable the 2002 version of vitals"). A test that wants the
// shipped default sets the variable to 0 first (the 2002 checks of GameplayReplay do). Compiled into each test project; runs when its assembly loads.
internal static class KingslandMode
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Init()
    {
        foreach (var name in new[] { "MODAC2_KINGSLAND_SCALE", "MODAC2_ATTRIBUTES", "MODAC2_START_AREA_OBJECTS" }) // (the last: the Crafting Hall and the forges at the Arwic start, which the shipped server leaves out since 0.4.94)
            if (Environment.GetEnvironmentVariable(name) is null) Environment.SetEnvironmentVariable(name, "1");
    }
}
