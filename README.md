# Tank Inspector for World of Tanks and Mir Tankov

![Tank Inspector for World of Tanks and Mir Tankov](docs/poster.jpg)

This is an updated version of [smellyriver/tankinspector](https://github.com/smellyriver/tankinspector), maintained by **LTRace**. It works with the current World of Tanks EU client (2.4.2) and with Lesta's Mir Tankov (1.47).

**What's new**
- **Updated to the latest game version:** the new split game packages, all 1,277 vehicles, tier XI, the current equipment and the crew rework.
- **3D styles:** switch a tank to any of its 3D styles from the hangar.
- **PBR HD models:** physically based lighting and the game's HD textures. The classic lighting is still available in Preferences.
- **Collision model:** armour read from the game's new Havok armour files, with thickness in mm under the cursor.
- **New camera:** full 360° orbit around the tank, **Left Ctrl + drag** (or middle mouse) to pan, double-click to re-centre.
- **New zoom:** smooth zoom with no limit, so you can get right up close to the tank. Sniper view (Shift) zooms from 0.7x to 60x.
- **Shell icons:** every shell type has its icon again, including premium ammo.
- **More 3D styles:** re-paint styles like Snow Leopard and Winged Hussar now show up too.
- **Mir Tankov support:** also reads Lesta's Mir Tankov client (tested with 1.46 and 1.47), including its extra nation and shell types, with names in English.
- **Live armor view:** tanks.gg-style penetration colours for any shell, from any angle and distance.
- **Compare tab:** up to 4 tanks side by side, every stat, green/red against the base tank; search, differences only, copy as text.
- **Dark tech tree:** optional dark theme for the tech trees (Preferences).
- **Right-click menu and Favorites:** right-click a tank in the tech tree to add it to Favorites (a star page at the top of the nation list), compare it, or set it as reference.
- **Tech tree search and filters:** find tanks by name, filter by class and premium; Favorites grouped by tier, nation or class.
- **Photo mode:** press P in the hangar for clean photos up to 8K with transparent or studio backgrounds and wallpaper shapes.
- **Orthographic camera:** a blueprint-style view without perspective (O), with exact front, side, rear and top views (Numpad 1/3/7).
- **Armour image:** save a tank's armour from six angles as one picture with the mm colour scale.
- **Export to Blender:** save any tank's 3D model with textures as a .glb file for Blender (right-click a tank, or Ctrl+E in the hangar).
- **Tech tree extras:** NEW badge for tanks added by a patch, options to hide Steel Hunter, bunkers/Spectator and event tanks.
- **2D camouflages:** every camouflage in the game, in a dropdown next to 3D Style.
- **Tech tree filters:** options to hide 7x7 and Frontline tanks.
- **Quit** link in the top menu.
- **Stability and speed:** many crashes, freezes and missing-model bugs fixed, plus faster loading and a 64-bit build.

The full list of changes is in [CHANGES-2.4.2.md](CHANGES-2.4.2.md).

## Download
Get the latest version from the [Releases page](https://github.com/LTRace/Tank-Inspector/releases), extract the zip and run `Smellyriver.TankInspector.exe`. On first start, point it at your World of Tanks folder. Tank Inspector reads your own game files, and no game data is included.

Requires Windows with .NET Framework 4.8. The first start takes a few minutes while Tank Inspector builds its cache. After that it starts much faster.

**Game client:** tested with the World of Tanks **EU** client 2.4.2 (latest patch v.2.4.2.2 #1018). Other regions and Mir Tankov (Lesta) haven't been tested and may not work.

## Build
Open `TankInspector.sln` in Visual Studio 2022, or use the VS 2022 Build Tools with the .NET Framework 4.8 targeting pack:

```
msbuild TankInspector.sln -t:restore -p:RestorePackagesConfig=true
msbuild TankInspector.sln -p:Configuration=Release "-p:Platform=Any CPU"
```

The program is built to `bin\Release`.

## Credits
Tank Inspector was created by Hillin and Edward of Smellyriver Studio and released under the MIT licence (see [LICENSE](LICENSE)). The 2.4.2 update is by LTRace. This project is not affiliated with or endorsed by Wargaming.

See [CHANGELOG.md](CHANGELOG.md) for everything that changed.
