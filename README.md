# **GH+ AC2**

**The open edition of an Asheron's Call 2: Fallen Kings server, for players and developers — 100% Non-Profit.**

GH+ AC2 brings the original 2002 Asheron's Call 2 client (version 2.0.20.6330) back online: a new game server that speaks
the 2002 game's own protocol, a world built from the game's own data (Kingsland), a launcher for hosts, a 3D world editor,
and a Player for everyone who joins. It is the open edition of Mod-AC2 by A-Mad Studios: the same server, launcher, Server Tool,
World Craft editor and Player, built so that anyone can host a world and anyone can join one, and so that developers can
study, run and improve every part of it.

> **Non-Profit & Origins:** Mod-AC2 / GH+ AC2 is a strictly **non-profit** fan project released free under the AGPL-3.0 licence.
> It started as an **AI (Artificial Intelligence) experiment** in a college class I am taking, and is also shaped alongside other
> **sponsors, contributors and preservationists of *Asheron's Call 2*** found on **Discord** and the **Google search engine**
> (including open community projects such as **AC2RE** and **Pyrealium**).
> It is not made, endorsed or supported by Turbine, Microsoft or Warner Bros. Games, and Asheron's Call is their trademark.
> No game files are in this repository: you need your own installed copy of the 2002 game.

## Downloads at www.mod-ac2.net

Ready-to-run Windows packages are hosted free at **[www.mod-ac2.net](https://www.mod-ac2.net)**:

| Download | What it does | Link on www.mod-ac2.net |
| --- | --- | --- |
| **MOD-AC2S Player** | Join Kingsland or any host's world via **Direct Servers** | [Download Player](https://www.mod-ac2.net/#download) · [Latest ZIP](https://www.mod-ac2.net/download/latest) |
| **MOD-AC2Server Tool** | Create, configure (LAN / WAN) and host your own Fallen Kings server | [Download Server Tool](https://www.mod-ac2.net/#server-tool) |
| **MOD-AC2 World Craft 1** | Edit any Fallen Kings world in 3D (terrain, props, NPCs, enemies, quests, spawns) | [Download World Craft 1 (World Editor)](https://www.mod-ac2.net/#world-craft) |

Update manifests: [Player](https://www.mod-ac2.net/player-update.json) · [Server Tool](https://www.mod-ac2.net/server-tool-update.json) · [World Craft 1](https://www.mod-ac2.net/world-craft-update.json).

## What is in it

| Folder | What it is |
| --- | --- |
| `server/` | The game server (C#, .NET 10): login and characters; the world (towns and their people, creatures, portals, dungeons and vaults, from the 2002 data and reference captures); combat, skills and their effects, experience and levels; loot, vendors and trading; fellowships, allegiances, kingdoms and duels; world events, monthly content updates and community events; and the online bridge that carries the game's UDP inside a WebSocket |
| `server/content/` | Everything a host can edit: the world (`world.json`), raids, bosses and the storyline (`events.json`), what people say, sell and ask for (`npc-life.json`), dungeons (`dungeons.json`), armour (`combat.json`), vault glyphs (`glyphs.json`), and the monthly updates and community events (`updates.json`) |
| `src/` | The launcher (Windows): one-click Play, hosting on the LAN or online, host controls |
| `player/` | The Player: account, password and PIN; joins any GH+ AC2 world from its link |
| `tests/` | Packet replays of the real 2002 client's traffic against a scratch server, link and rule tests, NPC and glyph data checks, World Craft and updater tests |
| `tools/ServerTool/` | The **MOD-AC2Server Tool**: create, host and back up your own worlds without the launcher |
| `tools/WorldCraft/` | **MOD-AC2 World Craft 1**: the 3D editor of a world's landscape and everything placed on it |
| `tools/Install/` | The Windows installer every package carries (`Install.cmd`, `Setup.ps1`, `Uninstall.ps1`) |
| `tools/` | Packaging, the app updater (`AppUpdater.cs`), the trailer maker (`Trailer/`), the Remastery tool and data probes |
| `CHANGELOG.md` | Every release's patch notes, newest first |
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
3. **On your home network:** Settings → **Allow in firewall** (Windows must list the network as Private). Others point their
   game at your PC's address.
4. **Online:** press **Host online**. GH+ AC2 opens a temporary Cloudflare address (it downloads `cloudflared` once and checks
   it against the SHA-256 Cloudflare publishes) and shows a join link like `wss://random-words.trycloudflare.com/b#CODE`.
   Send it to your players. The address changes every time and stops when you close the online world.

The 2002 game cannot send a password, so the host's bridge asks for one before any game traffic passes: the first sign-in
with an account sets its password, and only a salt and a SCRAM-style stored key are kept (`accounts.json`, beside the saved
characters). Five wrong passwords lock an account for five minutes.

## Server Tool and World Craft 1

- **MOD-AC2Server Tool** (`tools\ServerTool`; `tools\Build-ServerTool.ps1` builds it into `dist\server-tool`): creates and runs
  your own worlds on their own, with a guided (**Typical**) or direct (**Moderate**) setup: this PC's LAN address and your public
  WAN address (a mistyped one is moved to where it belongs, and the log says why), an approved hostname, saved worlds, backups and
  the players online. Players join with the Player's **Direct Servers**. See `tools/ServerTool/README.md`.
- **MOD-AC2 World Craft 1** (`tools\WorldCraft`; `tools\Build-WorldCraft.ps1` builds it into `dist\world-craft`, and the Server
  Tool carries it in its `worldcraft` folder): the 3D editor of a world's landscape and every prop, NPC, enemy, portal and
  lifestone on it. It opens Server Tool worlds, any server folder and any installed game folder. The first time a world is opened
  its host registers that world's admin account and password (kept beside the world as a salted PBKDF2-SHA256 hash), and every
  later opening asks for them. **Update world** saves and waits until the running world says the changes are live; **Send to
  world…** moves the edits made in one world (a game folder, for example, which no server reads) into another. See
  `tools/WorldCraft/README.md`, which also lists what the 2002 client cannot show.

## Packages and installing

`build.cmd` makes the Player's zip; `tools\Make-ServerToolPackage.ps1` and `tools\Make-WorldCraftPackage.ps1` make the Server
Tool's and World Craft 1's (run their `Build-` scripts first). Each zip in `release\` carries its own source and the Windows
installer: extract it and run **Install.cmd**. It checks for Windows 10 or 11 (x64) and the .NET 10 Desktop Runtime, installs
for your Windows account only into `%LOCALAPPDATA%\Programs` (no administrator rights), and adds Start menu and desktop
shortcuts and an entry in Settings > Apps that uninstalls it. A packaged Server Tool or World Craft 1 checks www.mod-ac2.net for
a newer published version and installs it only after checking its size, SHA-256, paths and version, putting every replaced file
back if a step fails (`tools/AppUpdater.cs`, which accepts no other address). A copy run straight from `dist\` never updates
itself.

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

GH+ AC2 is free, **non-profit** software under the **GNU Affero General Public License, version 3** ([LICENSE](LICENSE)). If you run a changed
version as a server for others, offer them its source. AC2RE's code in `third_party/ac2re` keeps its MIT licence, and
Pyrealium's in `third_party/pyrealium` its AGPL-3.0.

GH+ AC2 is the open edition of Mod-AC2 by **A-Mad Studios** (`www.mod-ac2.net`), which began as an AI experiment in a college class.
Asheron's Call 2 by **Turbine / MSN**. Also made possible alongside other **Asheron's Call 2 sponsors and community contributors**
found via **Discord** and the **Google search engine**; the message definitions come from **AC2RE**, and parts of the server follow
**Pyrealium**'s recovered handling of the game.
