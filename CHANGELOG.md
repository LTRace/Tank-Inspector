# Tank Inspector changelog: 14–21 December 2026

Tank Inspector, updated by LTRace for World of Tanks 2.4.2 (EU) and Mir Tankov 1.47. Source and releases: github.com/LTRace/Tank-Inspector

## Sunday, 14 December: works with World of Tanks 2.4.2

### Game support
- Reads the 2.4.2 client: new version format, game files split into several parts, tier XI tanks, the reworked equipment system and the new crew perks.
- Builds on .NET Framework 4.8 with Visual Studio 2019/2022, with a one-step build script.

### Stability and speed
- Fixed tank models that went missing, loaded the wrong parts or broke after switching tanks quickly.
- Fixed a crash when viewing the same tank twice.
- Runs as a 64-bit program, so it no longer runs out of memory with today's game files.
- Fixed random startup failures where the database didn't load.
- Faster startup and tank loading (parallel loading and quicker file lookups).
- Fixed model files that never loaded (e.g. AMX 29 Bélier, WZ-219, Yongshi).

### Tier XI
- Tier XI textures (BC7 format) now load and display.
- Fixed the CS-67 Szakal freeze and the broken 3D view afterwards.
- Tier XI column in the tech trees.

## Monday, 15 December: graphics, armour and polish

### 3D view
- Fixed missing hulls on big tanks (CS-67, PTZ-78, Ho-Ri Shugo, Strv 107-12, AT-FV230 Breaker).
- Fixed crashes on multi-track vehicles (M-II-Y to M-VII-Y, Ares series, AHT-7, LTC II).
- HD textures: uses the game's high-resolution textures when available (Settings, on by default).
- 3D styles: new "3D Style" picker in the hangar, with the styles' real names (e.g. Erlang Shen).
- PBR lighting: new physically based lighting (Settings, on by default); metal 3D styles no longer render black. The original lighting is still available.
- Armour view works again: armour models are now read from the game's new Havok files.

### Camera
- Full 360° orbit over and under the tank.
- Pan with Left Ctrl + left drag (or middle-button drag); double-click to centre the tank again.

### Tech tree and search
- Options to hide 7x7 (Onslaught) and Frontline tanks.
- Tank search works again.

### Other
- Shell icons from the current game, including premium, SPG and stun shells.
- Quit link in the top-right menu.
- About page: "Updated by LTRace", "LTRace Project 2024-2026", version 2.4.2.0; LICENSE.txt ships with the program.
- New README and poster for the GitHub page.

## Tuesday, 16 December: looks, zoom, camouflages and Compare

### 3D view
- Re-texture 3D styles (Snow Leopard, Kursk Battle, Sirocco, Winged Hussar, Fear Naught) now show up instead of an empty hangar.
- 2D camouflages: new "Camouflage" dropdown with every camouflage in the game (about 1,700), sized and placed like in the game.
- Lighting and surface detail tuned to look closer to tanks.gg: less washed out, darker undersides, the steel grain and scratches of the game's detail texture, more neutral colour.

### Zoom
- New Zoom option (on by default): smooth, even mouse-wheel zoom with no practical limit, right up to the tank.
- Sniper view (Shift) has 9 steps from 0.7x to 60x.

### Tech tree
- Battle tiers now stop at XI (no more "tier XII").
- Steel Hunter tank icons fit the tech tree properly instead of covering the name.

### Compare tab (new)
- Compare link in the top-right menu: up to 4 tanks side by side with every stat, green/red against the base tank, like tanks.gg.
- Tank pictures in each column; "Make base" and remove buttons per column.

## Wednesday, 17 December: patch update, Live armour and Mir Tankov

### Game patch
- Checked against the EU patch v.2.4.2.2 #1018: everything loads, no changes needed.

### Live armour view (new)
- In the armour view, pick "Live" to colour every plate by the chance your shell penetrates it from the current angle, like tanks.gg: green = pens, yellow = 50/50, red = no pen, magenta = ricochet, blue = spaced armour/tracks.
- Uses the game's rules (normalization, ricochet angles, overmatch, ±25% penetration), with a shell picker and distance (50–500 m).

### Compare tab
- Search box to add any tank without loading it in the hangar (Enter adds the first result).
- "Differences only" hides rows where every tank is the same.
- "Copy table" copies it as text for Excel, Google Sheets or Discord.
- Your compared tanks are remembered for next time.

### Tech tree
- NEW badge on tanks added by a game patch.
- Options to hide Steel Hunter tanks, bunkers/Spectator/training dummies (on by default) and event tanks.

### Other
- F12 takes a screenshot, like PrintScreen.
- Dark tech tree option in Preferences.
- New poster with the new features.

### Mir Tankov support (new)
- Reads Lesta's Mir Tankov client (tested with 1.46 and 1.47): all 12 nations including Lesta's Combined Nations, 1,295 vehicles in 1.47.
- Supports Mir Tankov's APFSDS and flamethrower shells.
- Mir Tankov in English (on by default): tank, module, shell and equipment names in English. Texts World of Tanks also has come from your World of Tanks client's English files; Lesta-only names are translated or transliterated (Т-34 → T-34, Объект 279 → Object 279). Long descriptions without an English version stay in Russian.
- Tech tree hide options and NEW badges also cover Mir Tankov (its supply bunkers, airship, portal-mode and clan-wars copies), and NEW badges work when a newer Mir Tankov version is installed in another folder.
- To switch: Preferences → Game folder → pick the Mir Tankov folder.

## Friday, 19 December: Favorites and export to Blender

### Tech tree
- Right-click a tank for a menu: Open in hangar, Add to / Remove from Favorites, Add to Compare, Set as reference tank, Export 3D model.
- New Favorites page at the top of the nation list, with a star instead of a flag: your saved tanks from every nation, by tier. Saved between sessions, separately for World of Tanks and Mir Tankov.

### Export to Blender
- Export 3D model saves a .glb file that Blender imports with File → Import → glTF 2.0: chassis, hull, turret and gun as separate objects, with textures (colour, normal, metal/roughness) and optionally the armour model. Ctrl+E exports the tank in the hangar.
- Exported models belong to Wargaming/Lesta: use them for your own renders, not for re-uploading.

## Sunday, 20 December: search, photo mode and armour image

### Tech tree
- Search bar: matches get an orange frame, other tanks are dimmed, and each nation flag shows its number of matches. Enter jumps to the next nation with matches.
- Filters by class (LT, MT, HT, TD, SPG) and by type (tech tree or premium).
- Favorites can be grouped by tier, nation or class, with a small nation flag on each card.

### Hangar
- Photo mode (P): hides the panels, lets you pick a background (transparent, dark, light, warm, white, green screen), a shape (16:9, 21:9, 1:1, 9:16) and a size up to 8K, then F12 takes the photo.
- Armour image: one picture of the armour from six angles at the same scale, with the mm colour scale.

## Monday, 21 December: orthographic camera, exact views, styled exports

### Hangar
- Orthographic camera (O or Numpad 5): a blueprint-style view without perspective.
- Front, Side, Rear and Top buttons, also on Numpad 1 / 3 / 7 (Ctrl for the opposite side).

### Export to Blender
- Tanks with 3D styles ask which look to export; the .glb gets the style's model and textures.

### Graphics
- Soft shadows from the main light (under the gun and turret, fenders over the tracks); Preferences > Shadows.
- Lighting rebalanced against tanks.gg: light from the upper left, less flat ambient, paint keeps its colour instead of turning pale.
