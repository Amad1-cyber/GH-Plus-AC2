# Remaster grade 1

Local 2x colour texture enhancement and a native in-game **Remastery** graphics option for the 2002 AC2 client. See
[DEVELOPMENT-CHECKLIST.md](../../DEVELOPMENT-CHECKLIST.md) for scope, commands and remaining graphics work.

`audit` reads the installation. `build` requires a new destination, copies the installation, then adds new 2x colour
surfaces and texture references through a fresh DAT B-tree. Bicubic enlargement, edge sharpening and contrast enhance the
existing art. Material normal/specular/data maps are protected. UI-only art, unsupported encodings and source surfaces
larger than 512 pixels are skipped. Native compression and transparent silhouettes are retained, and original lower mip
surfaces stay unchanged. Every original record is read back with `DatReader`.
`verify` checks archive hashes, 2x dimensions and texture order; supplying the original installation as an extra argument
also checks every unrelated record is unchanged and every generated record matches its manifest. The generated local_English.dat manifest records the deliberate GUN-banner replacement as an explicit interface edit.
`audit-options` reads native option labels; `self-test` checks six supported texture formats and alpha silhouettes.

**Options > Client > Graphics Options > Remastery**, highest detail for Grade 1; lower settings use original levels.
This renames the existing native Texture Detail selector. Restart the client to reload cached scene textures if needed.

Use a new destination outside the installed game folder. The original installation is the rollback. Generated clients
contain the user's game assets and belong outside release/source packages. Newly painted art, shaders, replacement meshes
and climate simulation are remaining work; this tool enhances the existing textures. Real-client appearance and
performance require separate validation.

### Remastery Grade 5

Run `Remaster build-grade5 "<installed game>" "<new client folder>"` to build a separate client. Grade 5 uses the game's highest texture detail setting to apply stronger detail to the native terrain and outdoor scenery, including mountains and rocks. The shared travel portal model gets a new swirl texture in the game's existing portal colours. The original lower texture levels and collision geometry are retained.

Run `Remaster verify "<new client folder>" "<installed game>"` to check the archive against its original installation. The manifest records terrain, scenery and portal coverage.

### Remastery Grade 6

Run `Remaster build-grade6 "<installed game>" "<new client folder>"`. Grade 6 contains everything in Grade 5 and adds:

- **Full-size relief for the land.** Grade 4 enlarged the materials' relief (bump) maps whose sources are up to 256 px and left the larger
  ones alone. Grade 6 enlarges the relief maps of the landscape, the outdoor scenery and the travel portals up to 512 px sources (to
  1024 px), the surfaces of the mountains and rocks. The 294 other relief maps over 256 px stay as they are: enlarging them as well would
  add about 270 MiB to `portal.dat`, which is already 1.8 GB, and the 2002 game reads its archives with 32-bit offsets (2 GiB is the
  edge). `Remaster audit-coverage "<installed game>"` lists what every grade enlarges, what it leaves and why.
- **The game's own filtering and cloud shadows.** At Play the launcher and the Player switch on the game's Anisotropic Filtering and Cloud
  Shadows checkboxes (both off in the 2002 defaults) on a Grade 6 copy, only ever raising them (`ui/GamePreferences.cs`).
- **The selector reads "Remastery Grade 6"**, and `repair-options` keeps a copy's own grade label.

The modern graphics layer (`tools/Install-GraphicsLayer.ps1`) now uses d3d8to9 and ReShade on Direct3D 9 by default: Microsoft Defender
quarantined dgVoodoo2's `D3D8.dll` (`Trojan:Win32/Posilod.CA!cl`, 1 December 2026), and the game then stopped with "Could not initialize
Direct3D". `-Wrapper dgVoodoo2` keeps the old way for a PC whose antivirus allows it.

### Remastery Grade 7

Run `Remaster build-grade7 "<installed game>" "<new client folder>"`, then `tools\Install-GraphicsLayer.ps1 -Client "<new client folder>" -Grade 7 ...` (as for Grade 6). Grade 7 is the grade of **lighting and atmosphere**; it contains everything in Grade 6 and:

- **The inventory figure's own lights.** The 2002 scene the Inventory window draws the figure in (`portal.dat` 0x21000000, named by the paper doll viewport of
  `local_English.dat` layout 0x22000001) holds only a camera, and the figure was drawn black, in the dark places above all. It now holds six directional
  lights, one along each axis in each sense (`InventoryTop`, `Bottom`, `Front`, `Back`, `Left`, `Right`, `tools/Remaster/InventoryLighting.cs`): a light's
  direction may be where it shines to or from (the game's one native directional light, the character creation's sky, is <1, 1, 1000>: from above), so it is not
  guessed, and every side of the figure is lit whichever it is. `armor-ethics` (run by the Player at Play, version 4) rewrites an earlier version of these lights.
- **Shadows lifted** in the graphics layer's Grade 7 preset (`Install-GraphicsLayer.ps1 -Grade 7`: qUINT Lightroom's shadows curve +0.12 instead of -0.04), so a dark
  place or a figure in the dark keeps its shapes. (Dungeons themselves are lit by the Torch each character carries: `server/TorchGameplay.cs`.)
- **The selector reads "Remastery Grade 7"**; the game's own options are raised at Play as for Grade 6.

**No more texture enlargement.** Colour surfaces up to 512 px (the people's, creatures' and equipment's among them) are already enlarged by Grade 4, and the 894 colour
chains over 512 px (516 MiB at their first level) would need 2048 px surfaces, about 2 GiB more in a `portal.dat` that is already 1.75 GiB, past the 32-bit offsets the
game reads. `Remaster audit-coverage` lists them.

### Remastery Grade 10

Run `Remaster grade10-landscape "<generated client folder>"` with that copy closed (the Player and the launcher run it at Play, as part of
`armor-ethics`). Grade 10 is the grade of **the far grass** (4 December 2026, the pictures of the grass ending a few metres away, the dark
green and the yellow spots, and "adjust draw distance to full"):

- **The grass and flowers drawn far out** (`FrillDistance.cs`). The 2002 game draws its blades of grass and its flowers only within about
  20 m and shows flat ground beyond; no option, record or switch of the released program moves that edge (its `--frill` and `--farview`
  switches are accepted and ignored). In the copy's own `ac2client.exe` seven bytes change, each checked first: the Options window's High
  grass distance gives level 5 (the most the program's own switch allowed) instead of 2, and the radius that level gives is tripled (the
  0.65 that only Low used becomes 3, applied at Medium and High): 7.5 times the 2002 distance. Seen in the real game at Arwic and in the
  forest of Old Cragstone, the game's memory unchanged. `Remaster grass-distance CLIENT on|off` switches it; the self-test patches a
  made-up program with the same sections.
- **The landscape at Very High**: the game's own Options have a fifth Landscape Draw Distance above High (a view radius of 8 instead of 6),
  set at Play on a Grade 10 copy (`ui\GamePreferences.cs`). The scenery's top choice is High already.
- **Even grass grounds** (`MeadowGrade10.cs`): the meadows, the steppe, the dry meadow and the forest floor are one even grass of the blades'
  own colour (measured in the real game) with fine green blades, at every mip level. Grade 9 had painted shrubs, thorn bushes and vines
  (the dark green spots) and grain, dead grass and flowers (the yellow ones) into them; the real flowers now stand among the far grass instead.
  The open grasslands' native vertex tint has a brighter floor (no dark patches); the forest floor keeps its shade.
- **The Options label** reads "Remastery Grade 10".

The Player's **Remastery** list (Play page) switches a copy between Off (the installed 2002 game itself) and Grades 1 to 10: the graphics
layer from Grade 6, the far grass and Very High landscape at Grade 10, the game's own distances and filtering from Grades 4 and 6. The
textures, models and ground a copy was made with stay in its data; the game's Options still pick the original textures at their lower settings.
