using System.Text.Json;

namespace MODAC2.Server;

internal sealed class SavedDeathCorpse
{
    public ulong Id { get; set; }
    public Placement Position { get; set; } = null!;
    public byte[] Appearance { get; set; } = [];
    public List<SavedItem> Items { get; set; } = new();
}

internal sealed partial class GameServer
{
    internal const string DeathSigilName = "Death Sigil";
    internal const uint DeathSigilOffer = 0x4F000001, DeathSigilPrice = 30, DeathSigilStock = 50;
    private readonly Dictionary<ulong, SavedCharacter> _deathCorpses = new();
    internal static bool IsDeathSigil(SavedItem item) => item.Authored && item.Entity == VaultGlyphs.GlyphEntity && item.Name == DeathSigilName;

    private void ActivateDeathSigils()
    {
        if (_world?.Population.Glyphs.Template is not { } jewel) return;
        var sigil = new SavedItem { Entity = jewel.Entity, Visual = jewel.Visual, Icon = jewel.Icon, Hand = 1, Mask = 0,
            Name = DeathSigilName, Authored = true, Text = "Carry this sigil in your pack. One is consumed on death, preserving your equipment and vitae." };
        _world.Population.ItemTemplates[DeathSigilOffer] = sigil;
        foreach (var vendor in _world.Population.Actors.Values.Where(a => a.StoreOffers.Count > 0))
            vendor.StoreOffers.Add(new StoreOffer(DeathSigilOffer, DeathSigilPrice, DeathSigilName, DeathSigilStock));
    }

    private void RestoreDeathCorpses()
    {
        if (_world is null) return;
        _nextCorpseItem = Math.Max(_nextCorpseItem, _characters.All.SelectMany(c => c.DeathCorpses).SelectMany(c => c.Items)
            .Select(i => i.Id & 0x0000FFFFFFFFFFFFUL).DefaultIfEmpty(0UL).Max());
        foreach (var owner in _characters.All)
            foreach (var corpse in owner.DeathCorpses.Where(c => c.Items.Count > 0 && c.Position is not null))
            {
                HydrateItems(new SavedCharacter { Items = corpse.Items });
                PlaceDeathCorpse(owner, corpse);
            }
    }

    private void PlaceDeathCorpse(SavedCharacter owner, SavedDeathCorpse corpse)
    {
        _deathCorpses[corpse.Id] = owner;
        _corpseLoot[corpse.Id] = new PendingCorpseLoot(owner.Id, corpse.Items);
        _world!.Population.Add(new WorldActor { Id = corpse.Id, Entity = 0x47001109, Type = 0x20103,
            Visual = MODAC2.Server.Appearance.Find(owner.Species, owner.Sex)!.Visual, NpcVisual = corpse.Appearance,
            At = corpse.Position, SpawnAt = corpse.Position, Name = $"Corpse of {owner.Name}", Health = 0, Maximum = 1,
            Mode = DeadMode, Description = "Your worn equipment can be recovered here. Only its owner can take it." });
    }

    /// <summary>True when a carried sigil also protects this death's vitae.</summary>
    private bool DropDeathEquipment(Connection client, SavedCharacter character)
    {
        if (_world is null) return false;
        var sigil = character.Items.FirstOrDefault(i => i.Equipped == 0 && IsDeathSigil(i) && i.Quantity > 0);
        if (sigil is not null)
        {
            if (sigil.Quantity > 1) sigil.Quantity--;
            else character.Items.Remove(sigil);
            _characters.Save();
            // The game hears of the change after Resurrect (FlushDeathChanges): changing its inventory while it plays the death
            // and holds the interface lock left it frozen after resurrection (0.4.48, your "after death, the player is froze").
            client.PendingDeathRemovals.Add((sigil.Id, sigil.InstanceFor(character)));
            if (character.Items.Contains(sigil))
            { sigil.Instance = sigil.InstanceFor(character) == ushort.MaxValue ? (ushort)1 : (ushort)(sigil.InstanceFor(character) + 1); client.PendingDeathItems.Add(sigil.Id); }
            client.PendingDeathInitialize = true;
            client.Send(Script2002.Chat("A Death Sigil was consumed. Your equipment and vitae are protected.", 8));
            return true;
        }
        var worn = character.Items.Where(i => i.Equipped != 0).ToArray();
        if (worn.Length == 0) return false;
        var corpse = new SavedDeathCorpse { Id = 0x8140DD0000000000UL | (ulong)Random.Shared.NextInt64(1, 1L << 40),
            Position = Position(character), Appearance = MODAC2.Server.Appearance.VisualDesc(character) };
        foreach (var item in worn)
        {
            var dropped = JsonSerializer.Deserialize<SavedItem>(JsonSerializer.Serialize(item))!;
            dropped.Id = 0x8191000000000000UL | (++_nextCorpseItem & 0x0000FFFFFFFFFFFFUL);
            dropped.Equipped = 0; dropped.TakeDefinitionFrom(item);
            corpse.Items.Add(dropped); character.Items.Remove(item);
        }
        character.DeathCorpses.Add(corpse);
        _characters.Save(); // removal and recoverable items share the same durable transaction
        foreach (var item in worn)
        {
            // Others see the gear leave at once; the dying player's own game only after Resurrect (FlushDeathChanges), since
            // destroying the weapon in its hand and resetting its inventory mid-death left the game frozen after resurrection.
            client.PendingDeathRemovals.Add((item.Id, item.InstanceFor(character)));
            foreach (var peer in _clients.Values.Where(p => p != client && p.Visible.Remove(item.Id))) peer.Send(DestroyObject(item.Id, item.InstanceFor(character)));
        }
        client.PendingDeathInitialize = true;
        PlaceDeathCorpse(character, corpse);
        foreach (var peer in _clients.Values.Where(p => p.SceneReady && p != client)) RefreshScene(peer);
        client.Send(Script2002.Chat($"Your {worn.Length} worn item(s) remain in your corpse. Return after resurrection to recover them. Your backpack and pyreal are kept.", 8));
        return false;
    }

    /// <summary>
    /// After Resurrect (alive, unlocked, moved): the inventory changes of the death reach the player's own game: the dropped
    /// gear or the consumed sigil leave it, the pack is refreshed, and the corpse is shown where they fell.
    /// </summary>
    private void FlushDeathChanges(Connection client, SavedCharacter character)
    {
        if (client.PendingDeathRemovals.Count == 0 && client.PendingDeathItems.Count == 0 && !client.PendingDeathInitialize) return;
        foreach (var (id, instance) in client.PendingDeathRemovals)
        {
            client.Send(Script2002.ItemRemoved(id));
            client.Send(DestroyObject(id, instance));
            client.Visible.Remove(id);
        }
        foreach (var id in client.PendingDeathItems)
            if (character.Items.FirstOrDefault(i => i.Id == id) is { } item) client.Send(Script2002.Item(character, item));
        if (client.PendingDeathInitialize) client.Send(Script2002.Initialize(character));
        client.PendingDeathRemovals.Clear(); client.PendingDeathItems.Clear(); client.PendingDeathInitialize = false;
        RefreshScene(client);
    }

    private void FinishDeathCorpse(ulong id)
    {
        if (!_deathCorpses.Remove(id, out var owner)) return;
        owner.DeathCorpses.RemoveAll(c => c.Id == id);
        _characters.Save();
        RemoveEventCreature(id);
    }

    private void RemoveDeathCorpses(ulong owner)
    {
        foreach (var id in _deathCorpses.Where(p => p.Value.Id == owner).Select(p => p.Key).ToArray())
        { _deathCorpses.Remove(id); RemoveEventCreature(id); }
    }
}
