using System.Globalization;
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// Trading between players, the three kingdoms and allegiances, by chat command. The 2002 game has windows for all three, but
/// their requests have not been seen from the real game yet (trade 0x8215…, allegiance swearing), so Kingsland runs them from
/// chat until they are: what a player sees in those windows is unchanged (the allegiance panel still shows no allegiance).
/// <list type="bullet">
/// <item>Trading: <c>@items</c> lists the pack; <c>@give NAME N</c> offers item N to a player within 10 m, who takes it with
///       <c>@take</c> (or not) within a minute; <c>@pay NAME N</c> hands over gold.</item>
/// <item>Kingdoms (the Order of Dereth, the Shadow, the Dominion): <c>@pledge</c> beside one of a kingdom's stones joins it,
///       <c>@renounce</c> leaves, <c>@kingdom</c> says yours and where the nearest stone of each stands, <c>@k MESSAGE</c>
///       speaks to its members.</item>
/// <item>Allegiance: <c>@swear NAME</c> offers your allegiance; the patron accepts with <c>@patron NAME</c>; <c>@break</c>
///       leaves your patron; <c>@allegiance</c> shows patron, vassals and monarch; <c>@a MESSAGE</c> speaks to the whole
///       allegiance. A patron receives 10% more on top of each vassal's experience (Kingsland's pass-up; the vassal loses
///       nothing).</item>
/// </list>
/// </summary>
internal sealed partial class GameServer
{
    private const float GiveDistance = 10, StoneDistance = 8, OfferSeconds = 60;
    private const double PassUp = 0.10;
    private static readonly string[] Kingdoms = ["Order of Dereth", "Shadow", "Dominion"];

    /// <summary>Open item offers: receiver → (giver, item, until).</summary>
    private readonly Dictionary<ulong, (ulong Giver, ulong Item, float Until)> _offers = new();
    /// <summary>Open allegiance offers: patron → vassals asking, until when.</summary>
    private readonly Dictionary<ulong, Dictionary<ulong, float>> _oaths = new();
    private List<(WorldActor Stone, string Kingdom)>? _kingdomStones;

    private bool HandleSocietyCommand(Connection client, string text)
    {
        var parts = text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || client.Playing is not { } character) return false;
        var argument = parts.Length > 1 ? parts[1] : "";
        switch (parts[0].ToLowerInvariant())
        {
            case "@items": ListPack(client, character); return true;
            case "@give": Give(client, character, argument); return true;
            case "@take": Take(client, character); return true;
            case "@pay": Pay(client, character, argument); return true;
            case "@kingdom" or "@kingdoms": TellKingdom(client, character); return true;
            case "@pledge": Pledge(client, character); return true;
            case "@renounce": Renounce(client, character); return true;
            case "@k": KingdomChat(client, character, argument); return true;
            case "@swear" when argument.Length > 0: Swear(client, character, argument); return true;
            case "@patron" when argument.Length > 0: AcceptVassal(client, character, argument); return true;
            case "@break": BreakAllegiance(client, character); return true;
            case "@allegiance": TellAllegiance(client, character); return true;
            case "@a": AllegianceChat(client, character, argument); return true;
            default: return false;
        }
    }

    private Connection? Near(SavedCharacter character, string name, float distance) =>
        _clients.Values.FirstOrDefault(c => c.SceneReady && c.Playing is { } other && other != character &&
            other.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase) && WorldPopulation.Distance(Position(character), Position(other)) <= distance);

    // ---- trading ----------------------------------------------------------------------------------------------------

    private static List<SavedItem> Pack(SavedCharacter character) => character.Items.Where(i => i.Equipped == 0).ToList();

    private static void ListPack(Connection client, SavedCharacter character)
    {
        var pack = Pack(character);
        client.Send(Script2002.Chat(pack.Count == 0 ? "Your pack is empty." :
            "Your pack: " + string.Join("; ", pack.Select((item, i) => $"{i + 1} {item.Name}{(item.Bonded ? " (attuned)" : "")}")) +
            ". @give NAME N offers item N (not an attuned one).", 8));
    }

    private void Give(Connection client, SavedCharacter character, string argument)
    {
        var at = argument.LastIndexOf(' ');
        if (at <= 0 || !int.TryParse(argument[(at + 1)..], out var number) || number < 1)
        { client.Send(Script2002.Chat("Use @give NAME N, where N is the item's number in @items.")); return; }
        if (Near(character, argument[..at], GiveDistance) is not { Playing: { } other } receiver)
        { client.Send(Script2002.Chat($"Nobody of that name is within {GiveDistance:0} m.")); return; }
        var pack = Pack(character);
        if (number > pack.Count) { client.Send(Script2002.Chat($"Your pack has {pack.Count} item(s); see @items.")); return; }
        var item = pack[number - 1];
        if (item.Quest != 0) { client.Send(Script2002.Chat("Quest items are bound to their owner and cannot be traded.")); return; }
        if (item.Bonded) { client.Send(Script2002.Chat($"Your {item.Name} is attuned to you and cannot be given away.")); return; }
        _offers[other.Id] = (character.Id, item.Id, Elapsed + OfferSeconds);
        client.Send(Script2002.Chat($"You offer {item.Name} to {other.Name}.", 8));
        receiver.Send(Script2002.Chat($"{character.Name} offers you {item.Name}. Type @take within a minute to accept it.", 8));
    }

    private void Take(Connection client, SavedCharacter character)
    {
        if (!_offers.Remove(character.Id, out var offer) || Elapsed > offer.Until)
        { client.Send(Script2002.Chat("Nobody is offering you anything.")); return; }
        var giverClient = _clients.Values.FirstOrDefault(c => c.Playing?.Id == offer.Giver && c.SceneReady);
        var giver = giverClient?.Playing;
        var item = giver?.Items.FirstOrDefault(i => i.Id == offer.Item && i.Equipped == 0);
        if (giver is null || giverClient is null || item is null || WorldPopulation.Distance(Position(character), Position(giver)) > GiveDistance)
        { client.Send(Script2002.Chat("The offer is no longer possible: you must both still be here, and the item still in the pack.")); return; }
        if (item.Quest != 0) { client.Send(Script2002.Chat("Quest items are bound to their owner and cannot be traded.")); return; }
        // The item leaves one pack and a copy with a new identity enters the other (the receiver's game makes it its own).
        giver.Items.Remove(item);
        giverClient.Send(DestroyObject(item.Id, item.InstanceFor(giver)));
        giverClient.Send(Script2002.Initialize(giver));
        var received = new SavedItem
        {
            Id = NextCharacterItemId(character), Entity = item.Entity, Visual = item.Visual, Implement = item.Implement, Mask = item.Mask,
            Hand = item.Hand, Name = item.Name, Quest = item.Quest,
            Quantity = item.Quantity, CraftedRecipe = item.CraftedRecipe, CraftedBy = item.CraftedBy, CraftQuality = item.CraftQuality, LootGrade = item.LootGrade, Authored = item.Authored, Text = item.Text, ArmourOverride = item.ArmourOverride, ExperienceBonus = item.ExperienceBonus
        };
        received.TakeDefinitionFrom(item);
        received.NativeName = item.NativeName;
        character.Items.Add(received);
        _characters.Save();
        client.Send(Script2002.Item(character, received));
        client.Send(Script2002.Initialize(character));
        client.Send(Script2002.Chat($"You take {received.Name} from {giver.Name}.", 8));
        giverClient.Send(Script2002.Chat($"{character.Name} takes your {item.Name}.", 8));
        Log.Info($"Trade: {giver.Name} gave {item.Name} to {character.Name}.");
    }

    private void Pay(Connection client, SavedCharacter character, string argument)
    {
        var at = argument.LastIndexOf(' ');
        if (at <= 0 || !uint.TryParse(argument[(at + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var gold) || gold == 0)
        { client.Send(Script2002.Chat("Use @pay NAME N, for N gold.")); return; }
        if (Near(character, argument[..at], GiveDistance) is not { Playing: { } other } receiver)
        { client.Send(Script2002.Chat($"Nobody of that name is within {GiveDistance:0} m.")); return; }
        if (character.Gold < gold) { client.Send(Script2002.Chat($"You have {character.Gold} gold.")); return; }
        character.Gold -= gold; other.Gold += gold;
        _characters.Save();
        Script2002.SendVitals(client, character); Script2002.SendVitals(receiver, other);
        client.Send(Script2002.Chat($"You pay {other.Name} {gold} gold ({character.Gold} left).", 8));
        receiver.Send(Script2002.Chat($"{character.Name} pays you {gold} gold ({other.Gold} now).", 8));
        Log.Info($"Trade: {character.Name} paid {other.Name} {gold} gold.");
    }

    // ---- kingdoms ---------------------------------------------------------------------------------------------------

    /// <summary>The kingdom stones: NPCs whose own text says which kingdom they speak for ("…lore about the Dominion…").</summary>
    private List<(WorldActor Stone, string Kingdom)> KingdomStones => _kingdomStones ??= FindKingdomStones();

    private List<(WorldActor, string)> FindKingdomStones()
    {
        var stones = new List<(WorldActor, string)>();
        if (_world is null) return stones;
        foreach (var actor in _world.Population.Actors.Values.Where(a => a.IsNpc))
        {
            var text = actor.Description;
            var at = text.IndexOf("lore about the", StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            var about = text[(at + 14)..];
            var kingdom = Kingdoms.FirstOrDefault(k => about.TrimStart().StartsWith(k.Split(' ')[0], StringComparison.OrdinalIgnoreCase));
            if (kingdom is not null) stones.Add((actor, kingdom));
        }
        Log.Info($"Kingdoms: {stones.Count} kingdom stones ({string.Join(", ", Kingdoms.Select(k => $"{k} {stones.Count(s => s.Item2 == k)}"))}).");
        return stones;
    }

    private void TellKingdom(Connection client, SavedCharacter character)
    {
        var at = Position(character);
        var lines = new List<string> { character.Kingdom.Length > 0 ? $"You are pledged to the {character.Kingdom}." : "You are pledged to no kingdom." };
        foreach (var kingdom in Kingdoms)
        {
            var nearest = KingdomStones.Where(s => s.Kingdom == kingdom)
                .Select(s => (s.Stone, Distance: WorldPopulation.Distance(at, s.Stone.At))).Where(s => float.IsFinite(s.Distance)).OrderBy(s => s.Distance).FirstOrDefault();
            lines.Add(nearest.Stone is null ? $"{kingdom}: no stone in this area."
                : $"{kingdom}: {nearest.Stone.Name}, {(nearest.Distance < 1000 ? $"{Math.Round(nearest.Distance / 10) * 10:0} m" : $"{nearest.Distance / 1000:0.0} km")} away.");
        }
        client.Send(Script2002.Chat(string.Join(" ", lines) + " Stand beside a stone and @pledge to join its kingdom.", 8));
    }

    private void Pledge(Connection client, SavedCharacter character)
    {
        var at = Position(character);
        var stone = KingdomStones.Select(s => (s.Stone, s.Kingdom, Distance: WorldPopulation.Distance(at, s.Stone.At)))
            .Where(s => s.Distance <= StoneDistance).OrderBy(s => s.Distance).FirstOrDefault();
        if (stone.Stone is null) { client.Send(Script2002.Chat($"Stand within {StoneDistance:0} m of a kingdom's stone to pledge (@kingdom says where they are).")); return; }
        if (character.Kingdom == stone.Kingdom) { client.Send(Script2002.Chat($"You are already pledged to the {stone.Kingdom}.")); return; }
        if (character.Kingdom.Length > 0) { client.Send(Script2002.Chat($"You are pledged to the {character.Kingdom}; @renounce it first.")); return; }
        character.Kingdom = stone.Kingdom;
        _characters.Save();
        client.Send(Script2002.Chat($"You pledge yourself to the {stone.Kingdom} at {stone.Stone.Name}. @k MESSAGE speaks to its members.", 8));
        Log.Info($"{character.Name} pledged to the {stone.Kingdom}.");
    }

    private void Renounce(Connection client, SavedCharacter character)
    {
        if (character.Kingdom.Length == 0) { client.Send(Script2002.Chat("You are pledged to no kingdom.")); return; }
        client.Send(Script2002.Chat($"You renounce the {character.Kingdom}.", 8));
        Log.Info($"{character.Name} renounced the {character.Kingdom}.");
        character.Kingdom = "";
        _characters.Save();
    }

    private void KingdomChat(Connection client, SavedCharacter character, string text)
    {
        if (character.Kingdom.Length == 0) { client.Send(Script2002.Chat("Pledge to a kingdom first (@kingdom).")); return; }
        if (text.Length == 0) { client.Send(Script2002.Chat("Use @k MESSAGE.")); return; }
        foreach (var member in _clients.Values.Where(c => c.SceneReady && c.Playing?.Kingdom == character.Kingdom))
            member.Send(Script2002.Chat($"[{character.Kingdom}] {character.Name}: {text}", 8));
        Log.Info($"Chat [{character.Kingdom}]: {character.Name}: {text}");
    }

    // ---- allegiance -------------------------------------------------------------------------------------------------

    private SavedCharacter? CharacterById(ulong id) => id == 0 ? null : _characters.All.FirstOrDefault(c => c.Id == id);

    /// <summary>The top of the chain above a character (itself when it has no patron).</summary>
    private SavedCharacter MonarchOf(SavedCharacter character)
    {
        var at = character;
        for (var depth = 0; depth < 64 && CharacterById(at.Patron) is { } patron; depth++) at = patron;
        return at;
    }

    private void Swear(Connection client, SavedCharacter character, string name)
    {
        if (character.Patron != 0) { client.Send(Script2002.Chat("You already have a patron; @break first.")); return; }
        if (Near(character, name, GiveDistance) is not { Playing: { } patron } patronClient)
        { client.Send(Script2002.Chat($"Your patron must be within {GiveDistance:0} m.")); return; }
        if (MonarchOf(patron).Id == character.Id) { client.Send(Script2002.Chat($"{patron.Name} already serves you.")); return; }
        if (!_oaths.TryGetValue(patron.Id, out var asking)) _oaths[patron.Id] = asking = new();
        asking[character.Id] = Elapsed + OfferSeconds;
        client.Send(Script2002.Chat($"You offer your allegiance to {patron.Name}.", 8));
        patronClient.Send(Script2002.Chat($"{character.Name} offers you allegiance. Type @patron {character.Name} within a minute to accept.", 8));
    }

    private void AcceptVassal(Connection client, SavedCharacter character, string name)
    {
        var vassalClient = _clients.Values.FirstOrDefault(c => c.Playing?.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase) == true);
        if (vassalClient?.Playing is not { } vassal || !_oaths.TryGetValue(character.Id, out var asking) ||
            !asking.Remove(vassal.Id, out var until) || Elapsed > until)
        { client.Send(Script2002.Chat($"{name.Trim()} has not offered you allegiance.")); return; }
        if (vassal.Patron != 0 || MonarchOf(character).Id == vassal.Id) { client.Send(Script2002.Chat("That allegiance is no longer possible.")); return; }
        vassal.Patron = character.Id;
        _characters.Save();
        client.Send(Script2002.Chat($"{vassal.Name} is now your vassal: you will receive {PassUp:P0} more on top of the experience they earn.", 8));
        vassalClient.Send(Script2002.Chat($"You swear allegiance to {character.Name}. Your monarch is {MonarchOf(vassal).Name}; @a MESSAGE speaks to the allegiance.", 8));
        Log.Info($"{vassal.Name} swore allegiance to {character.Name}.");
    }

    private void BreakAllegiance(Connection client, SavedCharacter character)
    {
        if (CharacterById(character.Patron) is not { } patron) { character.Patron = 0; client.Send(Script2002.Chat("You have no patron.")); return; }
        character.Patron = 0;
        _characters.Save();
        client.Send(Script2002.Chat($"You break your allegiance to {patron.Name}.", 8));
        _clients.Values.FirstOrDefault(c => c.Playing == patron)?.Send(Script2002.Chat($"{character.Name} breaks their allegiance to you.", 8));
        Log.Info($"{character.Name} broke allegiance to {patron.Name}.");
    }

    private void TellAllegiance(Connection client, SavedCharacter character)
    {
        var vassals = _characters.All.Where(c => c.Patron == character.Id).Select(c => c.Name).ToList();
        var patron = CharacterById(character.Patron);
        client.Send(Script2002.Chat($"Patron: {patron?.Name ?? "none"}. Vassals: {(vassals.Count > 0 ? string.Join(", ", vassals) : "none")}. " +
            $"Monarch: {MonarchOf(character).Name}. @swear NAME offers your allegiance; @patron NAME accepts a vassal; @break leaves your patron.", 8));
    }

    private void AllegianceChat(Connection client, SavedCharacter character, string text)
    {
        var monarch = MonarchOf(character);
        if (monarch == character && !_characters.All.Any(c => c.Patron == character.Id))
        { client.Send(Script2002.Chat("You are in no allegiance (@allegiance).")); return; }
        if (text.Length == 0) { client.Send(Script2002.Chat("Use @a MESSAGE.")); return; }
        foreach (var member in _clients.Values.Where(c => c.SceneReady && c.Playing is { } p && MonarchOf(p).Id == monarch.Id))
            member.Send(Script2002.Chat($"[allegiance of {monarch.Name}] {character.Name}: {text}", 8));
        Log.Info($"Chat [allegiance of {monarch.Name}]: {character.Name}: {text}");
    }

    /// <summary>Kingsland's pass-up: the patron receives 10% more on top of a vassal's experience (online or not).</summary>
    private void PassUpExperience(SavedCharacter vassal, uint amount)
    {
        if (CharacterById(vassal.Patron) is not { } patron || amount < 10) return;
        var bonus = (uint)(amount * PassUp);
        var patronClient = _clients.Values.FirstOrDefault(c => c.Playing == patron && c.SceneReady);
        if (patronClient is not null)
        {
            AwardExperience(patronClient, patron, bonus, passUp: false);
            patronClient.Send(Script2002.Chat($"Your vassal {vassal.Name} passes up {bonus} experience.", 8));
        }
        else { patron.Experience += bonus; patron.AvailableExperience += bonus; }
    }
}
