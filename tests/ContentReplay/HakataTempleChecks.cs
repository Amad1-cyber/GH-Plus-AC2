using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AC2RE.Definitions;
using MODAC2.Server;

internal static class HakataTempleChecks
{
    // Exercise the same proximity, portal and quest dispatch as a double-click, without a login or a running service.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "UseWorldObject")]
    private static extern void UseWorldObject(GameServer server, Connection client, ulong id);

    internal static int Run(string dats)
    {
        LiveWorld.SetNow(new DateTime(2026, 12, 1, 12, 0, 0));
        var world = WorldData.Load(Path.GetFullPath(dats));
        var population = world.Population;
        var scratch = Path.Combine(AppContext.BaseDirectory, $"hakata-{Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        try
        {
            var file = Path.Combine(scratch, "characters.json");
            var traveler = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 1).id, Name = "Surveyor", Account = "test",
                Species = SpeciesType.Tumerok, Sex = SexType.Female, Class = ClassType.Warrior, Level = 24 };
            File.WriteAllText(file, JsonSerializer.Serialize(new[] { traveler }));
            var store = new CharacterStore(file);
            var taken = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Select(e => e.Port).ToHashSet();
            var port = Enumerable.Range(36000, 4000).First(p => !taken.Contains(p) && !taken.Contains(p + 1));
            using var server = new GameServer(IPAddress.Loopback, port, "Scratch", store, world, verbose: false);
            var who = store.Named(traveler.Name)!;
            var client = new Connection(1, 0, who.Account, new IPEndPoint(IPAddress.Loopback, 0)) { Playing = who };
            var giver = Actor("Ariatah"); var trail = Actor("Vesayen Trail Stone"); var inscription = Actor("Temple Root Inscription");
            var temple = population.DungeonList.Single(d => d.Landblock == 0x01F2);
            var portal = temple.LocalEntrance ?? throw new InvalidDataException("Temple has no local entrance.");
            var search = Quest("Temple Search"); var explore = Quest("Temple Exploration");
            static void Check(bool ok, string text)
            {
                if (!ok) throw new InvalidDataException("FAIL " + text);
                Console.WriteLine("PASS  " + text);
            }
            WorldActor Actor(string name) => population.Actors.Values.Single(a => a.IsNpc && a.Name == name);
            HuntQuest Quest(string title) => population.HuntQuests.Single(q => q.Title == title);
            void Use(WorldActor actor, bool approach = true)
            {
                if (approach) who.Position = actor.At;
                client.WorldUseReadyAt = 0;
                client.Visible.Add(actor.Id);
                UseWorldObject(server, client, actor.Id);
            }
            bool Carries(HuntQuest q) => who.ActiveHunts.ContainsKey(q.Id) &&
                who.Items.Count(i => i.Quest == q.Id && i.Name == q.Item && i.Equipped == 0) == 1;
            var floors = population.Dungeons.WalkingDistances(temple.Inside.Cell);
            var distance = WorldPopulation.Distance(trail.At, portal.At);
            Check(distance is > 4 and < 55 && trail.At.Cell >> 16 == portal.At.Cell >> 16 &&
                  Enumerable.Range(0, 11).All(i => population.Surfaces.OpenLand(trail.At.Cell,
                      trail.At.X + (portal.At.X - trail.At.X) * i / 10, trail.At.Y + (portal.At.Y - trail.At.Y) * i / 10) is not null),
                $"trail stone is {distance:F1} m from the coastal portal across walkable terrain");
            Check(floors.TryGetValue(inscription.At.Cell, out var depth) && depth > 30,
                $"inscription 0x{inscription.At.Cell:X8} is {depth:F1} m along connected rooms from arrival 0x{temple.Inside.Cell:X8}");
            foreach (var actor in new[] { giver, trail, portal, inscription })
            {
                var ground = population.Surfaces.Ground(actor.At);
                Check(ground is not null && ground.Cell == actor.At.Cell && Math.Abs(ground.Z - actor.At.Z) < .02,
                    $"{actor.Name} stands on a verified surface in cell 0x{actor.At.Cell:X8}");
            }
            Use(giver); Use(portal);
            Check(!who.ActiveHunts.ContainsKey(search.Id) && who.Position == portal.At, "level 24 cannot take the survey or enter the coastal portal");
            who.Level = 25; who.Experience = PlayerProgression.ForNumber(25).Experience;
            var before = who.Experience;
            Use(giver); Use(giver);
            Check(Carries(search) && !who.ActiveHunts.ContainsKey(explore.Id), "level 25 receives the route sketch; active Search does not unlock Exploration");
            Use(trail, approach: false); Use(inscription);
            Check(Carries(search) && who.Experience == before, "neither remote use nor the wrong inscription consumes the route sketch");
            Use(trail);
            Check(who.HuntCompletions.ContainsKey(search.Id) && !who.Items.Any(i => i.Quest == search.Id) && who.Experience == before + 50_000,
                "using the trail stone consumes the sketch and awards 50,000 XP");
            Use(giver);
            Check(Carries(explore), "returning to Ariatah after Search grants the inscription rubbing kit");
            Use(portal);
            Check(who.Position == temple.Inside, "using the level-25 coastal portal arrives on the Temple of Roots floor");
            Use(inscription); Use(inscription); Use(temple.Exit);
            Check(temple.Exit.HallExits!.Any(h => h.At == who.Position), "the temple exit returns the traveler to its portal hall");
            Use(trail); Use(giver);
            var saved = new CharacterStore(file).Named(who.Name)!;
            Check(saved.HuntCompletions.ContainsKey(search.Id) && saved.HuntCompletions.ContainsKey(explore.Id) &&
                  !saved.Items.Any(i => i.Quest == search.Id || i.Quest == explore.Id) &&
                  !saved.ActiveHunts.ContainsKey(search.Id) && !saved.ActiveHunts.ContainsKey(explore.Id) && saved.Experience == before + 190_000,
                "both completions persist, no parcel or re-offer remains, and repeat clicks do not duplicate the 140,000 XP");
            return 0;
        }
        finally { Directory.Delete(scratch, recursive: true); }
    }
}
