// SPDX-License-Identifier: AGPL-3.0-only
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// Pack icons for the items the 2002 data leaves with its one question mark (0.4.92, your "improve inventory all items icons imagery
/// and quality"): the gathering tools, the crucibles, the vials, the axes, clubs and daggers, the kite shield. The data has no pictures
/// for them, so each is lent the picture of an item that looks like it (<see cref="KnownIcon"/> accepts only an image the installed
/// data already draws, so the lent icon works in every client copy). The armoury's pieces are done by their slot in
/// <c>ActivateArmoury</c>; this pass takes what is still the question mark afterwards, by a word of the item's name.
/// </summary>
internal sealed partial class GameServer
{
    /// <summary>The game's question mark: every definition that has no picture of its own draws it.</summary>
    internal const uint QuestionMarkIcon = 0x4100034B;

    /// <summary>A word of an item's name (whole word, any position) and the picture lent for it, most specific first.</summary>
    private static readonly (string Word, string Icon)[] LentIcons =
    [
        ("Pickaxe", "0x41001B15"), ("Chisel", "0x41001B15"), ("Mattock", "0x41001B15"), ("Pick", "0x41001B15"),
        ("Hatchet", "0x41001B30"), ("Axe", "0x41001B30"),
        ("Hammer", "0x41000740"), ("Club", "0x41000740"), ("Mace", "0x41000740"), ("Flail", "0x41000740"),
        ("Shortsword", "0x41004430"), ("Sword", "0x41004430"), ("Blade", "0x41004430"),
        ("Dagger", "0x41001B17"), ("Knife", "0x41001B17"),
        ("Crucible", "0x41001A99"), ("Vial", "0x4100430C"),
        ("Ring", "0x41005478"), ("Cesta", "0x410005C1"), ("Bracers", "0x410005C1"),
        ("Shield", "0x410009C6"), ("Bow", "0x4100080A"),
        // The game's own plain armour of the other races (the armoury's pieces already have theirs, by slot).
        ("Helm", "0x41005347"), ("Helmet", "0x41005347"), ("Hood", "0x41005347"), ("Coif", "0x41005347"), ("Hat", "0x41005347"), ("Cap", "0x41005347"),
        ("Pauldron", "0x41005348"), ("Pauldrons", "0x41005348"), ("Spaulders", "0x41005348"), ("Mantle", "0x41005348"),
        ("Gauntlets", "0x410005C1"), ("Gloves", "0x410005C1"),
        ("Breastplate", "0x41000694"), ("Cuirass", "0x41000694"), ("Hauberk", "0x41000694"), ("Jerkin", "0x41001A98"), ("Tunic", "0x41001A98"),
        ("Boots", "0x410048D0"), ("Sabatons", "0x410048D0"), ("Sandals", "0x410048D0"), ("Moccasins", "0x410048D0"), ("Shoes", "0x410048D0"),
        ("Robe", "0x410005B8"), ("Jacket", "0x410005B8"), ("Broadsword", "0x41004430"),
        ("Greaves", "0x41000682"), ("Leggings", "0x41000682"), ("Kilt", "0x41000682"), ("Tailguard", "0x41000682"), ("Pantaloons", "0x41000682"),
    ];

    /// <summary>At start-up, after the armoury: the lent pictures for what still draws the question mark. Returns how many.</summary>
    private int ActivateItemIcons()
    {
        if (_world is null) return 0;
        var lent = LentIcons.Select(l => (l.Word, Icon: KnownIcon(l.Icon))).Where(l => l.Icon != 0).ToArray();
        var changed = 0;
        foreach (var template in _world.Population.ItemTemplates.Values)
        {
            if (template.Icon != QuestionMarkIcon) continue;
            var words = template.Name.Split([' ', '-', '\''], StringSplitOptions.RemoveEmptyEntries);
            foreach (var (word, icon) in lent)
                if (words.Contains(word, StringComparer.OrdinalIgnoreCase))
                {
                    template.Icon = icon; changed++;
                    if (template.Authored) _ownIcons[template.Name] = icon; // kept at login for Kingsland's own (InventoryGameplay.HydrateItems)
                    break;
                }
        }
        Log.Info($"Item icons: {changed} definition(s) that drew the game's question mark are lent a picture of their kind (tools, weapons, vessels, rings, shields, plain armour).");
        return changed;
    }
}
