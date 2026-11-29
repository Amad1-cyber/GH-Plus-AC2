# **GH+ AC2**

**The open edition of an Asheron's Call 2: Fallen Kings server, for players and developers.** Version 0.4.50, build 76.

GH+ AC2 brings the original 2002 Asheron's Call 2 client (version 2.0.20.6330) back online: a new game server that speaks
the 2002 game's own protocol, a world built from the game's own data (Kingsland), a launcher for hosts and a Player for
everyone who joins. It is the open edition of Mod-AC2 by A-Mad Studios: the same server, launcher and Player, built so that
anyone can host a world and anyone can join one, and so that developers can study, run and improve every part of it.

> GH+ AC2 is a fan project. It is not made, endorsed or supported by Turbine, Microsoft or Warner Bros. Games, and Asheron's
> Call is their trademark. No game files are in this repository: you need your own installed copy of the 2002 game.

## What is in it

| Folder | What it is |
| --- | --- |
| `server/` | The game server (C#, .NET 10): login and characters; the world (towns and their people, creatures, portals, dungeons and vaults, from the 2002 data and reference captures); combat, skills and their effects, experience and levels; loot, vendors and trading; fellowships, allegiances, kingdoms and duels; world events, monthly content updates and community events; and the online bridge that carries the game's UDP inside a WebSocket |
| `server/content/` | Everything a host can edit: the world (`world.json`), raids, bosses and the storyline (`events.json`), what people say, sell and ask for (`npc-life.json`), dungeons (`dungeons.json`), armour (`combat.json`), vault glyphs (`glyphs.json`), and the monthly updates and community events (`updates.json`) |
| `src/` | The launcher (Windows): one-click Play, hosting on the LAN or online, host controls |
| `player/` | The Player: account, password and PIN; joins any GH+ AC2 world from its link |
| `tests/` | Packet replays of the real 2002 client's traffic against a scratch server, link and rule tests, NPC and glyph data checks |
| `tools/` | Packaging and data probes |
| `third_party/` | AC2RE (MIT) and Pyrealium (AGPL-3.0), each with its licence |

## Build

Windows 10 or 11 with the .NET 10 SDK. In the repository's folder:

```
build.cmd
```

It builds the launcher into `dist\`, the server into `dist\server\` and the Player into `dist\player\`, and makes the
packages in `release\`. This tree builds the open edition (`Directory.Build.props`, `Edition` = `Open`);
`dotnet build -p:Edition=Mod-AC2` builds Mod-AC2's own Kingsland edition instead, whose Player joins only www.mod-ac2.net.

## Host a world

1. Start `dist\MOD-AC2S.exe` (its window says GH+ AC2). Under **Settings**, choose the folder Asheron's Call 2 is installed
   in. The first start copies the game's data into a world folder (about 1.2 GB), so the installed game is never changed.
2. Press **Play**: the server starts, then the game, pointed at it.
3. **On your home network:** Settings â†’ **Allow in firewall** (Windows must list the network as Private). Others point their
   game at your PC's address.
4. **Online:** press **Host online**. GH+ AC2 opens a temporary Cloudflare address (it downloads `cloudflared` once and checks
   it against the SHA-256 Cloudflare publishes) and shows a join link like `wss://random-words.trycloudflare.com/b#CODE`.
   Send it to your players. The address changes every time and stops when you close the online world.

The 2002 game cannot send a password, so the host's bridge asks for one before any game traffic passes: the first sign-in
with an account sets its password, and only a salt and a SCRAM-style stored key are kept (`accounts.json`, beside the saved
characters). Five wrong passwords lock an account for five minutes.

## Play

Download or build the **GH+ AC2 Player** (`dist\player`, or the release's Player zip). You need Windows 10 or 11, Microsoft's
.NET 10 Desktop Runtime (x64) and your own Asheron's Call 2. Start the Player, paste the host's link, choose an account name,
a password (8+ characters, letters and a digit) and a PIN (4-8 digits), and press **Create account and sign in**. After
that: the PIN and **Play**. See `PLAYER-APP.md`.

## For developers

- **Run the server on its own:** `MODAC2.Server --port 9000 --dats "<world folder>" --data characters.json --dev`. With
  `--dev`, chat commands help testing: `@hunt`, `@start`, `@xp N`, `@gold N`, `@item ID`, `@goto NAME`, `@raid`, `@boss`
  (`@help` lists everything players and developers can type).
- **Host commands** on the server's console: `help`, `players`, `broadcast`, `teleport`, `kick`, `ban`, `reset`, `password
  reset` and more. **Admins** use them in game chat as `@host COMMAND`: add an account with the console's `admin NAME`, and set
  its password for the online world with `MODAC2.Server --set-password NAME --admin --data characters.json` (the password in
  the environment variable `ACCOUNT_PASSWORD`, never on the command line). Admin commands work only from the host's PC or
  through the online bridge, where the account's password is checked; never from a direct LAN connection.
- **The live world:** `server/content/updates.json` holds dated monthly updates (new creature camps, dungeons, quests,
  equipment, balancing) and community events; `--live-now "yyyy-mm-dd hh:mm"` starts the server as if on that date.
- **Tests:** `tests\Run-ProtocolReplay.ps1 -GameDirectory "<game folder>"` builds everything into a scratch folder and runs
  every packet-replay phase and check against scratch servers.
- **Reference:** `CLIENT-NOTES-2002.md` (what the 2002 client sends and expects), `FEATURE-CHECKLIST.md` (every feature
  and its state), `PLAYER-GUIDE.md` (the game's chat commands and systems).

## Licence and credits

GH+ AC2 is free software under the **GNU Affero General Public License, version 3** ([LICENSE](LICENSE)). If you run a changed
version as a server for others, offer them its source. AC2RE's code in `third_party/ac2re` keeps its MIT licence, and
Pyrealium's in `third_party/pyrealium` its AGPL-3.0.

GH+ AC2 is the open edition of Mod-AC2 by **A-Mad Studios**. Asheron's Call 2 by **Turbine / MSN**. The message definitions
come from AC2RE; parts of the server follow Pyrealium's recovered handling of the game.
