# Tank Inspector: update for World of Tanks 2.4.2 (EU, v.2.4.2.1 #1011, v.2.4.2.2 #1018)

Tested by compiling the data layer (Modeling/ + IO/) and loading the real 2.4.2 client data: all 11 nations
and 1,277 vehicles (including 33 tier XI) load and every property is read without exceptions. The stats I
spot-checked match the game XML.

## What changed
- **Version detection**: accepts the 4-part version string `v.2.4.2.1 #1011` (Database.ParseVersion).
- **Tier XI**: MaxTankTier is now 11, so benchmark tanks are generated for tier XI too. Tier XI icons already existed.
- **Split packages**: `gui.pkg` is now `gui-part1..4.pkg` and `shared_content.pkg` is now `shared_content-part1..3.pkg`.
  PackageStream resolves the missing `name.pkg` to its `name-partN.pkg` files, so tank/shell/crew icons,
  tech-tree layouts and model textures load from the split files. LoadingImage was rewritten to use them.
- **Tank list safety net**: if vehicle icons are not at `gui/maps/icons/vehicle/` in this client, tanks are no
  longer all marked invalid (before, that would have left the tank list empty).
- **Equipment (1.10+ rework)**: new `FactorsDeviceScript` reads the generic `<factors>` list
  (StaticOptionalDevice, Upgradable/Upgraded*, ImprovedConfiguration, ExtraHealthReserve,
  RotationMechanisms, LowNoiseTracks, plus any unknown script type). It publishes values under the old
  `staticFactorDevice:` / `staticAdditiveDevice:` domains, so the existing UI applies them. Stereoscope reads
  `circularVisionRadius`; Grousers reads `rollingFrictionFactor` / `rotationFactor`.
- **Per-level values** (`"0.9 0.885"` = normal / specialization slot): scalar readers take the first value.
- **Prices**: any currency tag (`gold`, `crystal`, `equipCoin`, `credits`, ...) is accepted.
- **Crew rework**: unknown skills and perks load as `GenericCrewSkill`. Names and descriptions fall back to
  `crew_perks.mo`, and icons fall back to `<key>.png`. Missing skill parameters no longer throw.
- **hitTester**: client and server collision models are accepted in any order, and either one may be missing.
- **Build**: retargeted .NET Framework 4.0 -> 4.8 (VS 2019/2022). The post-build localization script no longer
  pauses and now works with paths that contain spaces. `build.bat` restores and builds in one step.

## Known limitations
- Crew perk effects (the new `vsePerk` scripts) are not simulated. Perks are listed, but they don't change stats.
  Brotherhood and the other crew-level bonuses still apply.
- Battle tiers come from the bundled `Additional/BattleTiers.xml` (from 0.9.19). Tanks without a rule use tier..tier+2.
- Wheeled vehicles, siege mode, dual guns and other mechanics added after 2019 are not modeled beyond their base stats.
- The WPF UI and 3D viewer were not run here, only compiled logic. Model/armor viewing on new-format models is untested.

## Update 2: performance and 3D model fixes
- **Models randomly missing or misplaced after changing tanks**: every part of a tank (hull, chassis, turret,
  gun) is loaded on its own thread, and on 2.x clients they all come from the same split package. SharpZipLib's
  ZipFile shares one file handle and is not thread-safe, so the parallel reads corrupted each other. Package reads
  are now locked per package and buffered into memory.
- **Stale parts after quick tank switches**: a slower load for the previous tank could finish last and replace
  the new tank's part. Each part load now has a request number, and only the latest request is applied.
- TankMesh.Dispose crashed for parts without a collision model, which skipped cleanup (GPU memory leak).
- **Faster file lookups**: SharpZipLib's FindEntry scanned every entry of a package (case-insensitive) for each
  file opened, including the icon check for every tank across all four gui-part packages. Packages now keep a
  dictionary index.
- **Faster startup**: all ~1,300 vehicle definitions are parsed in parallel (sti.log reports the time), the package
  index is built in parallel without keeping ~230 packages open, and it is cached in a plain-text file instead of
  the slow binary serializer. The cache is invalidated when any package changes.

## Update 3: tanks failing to load / missing parts
- **Viewing a tank a second time failed**: Hull.TurretPosition was a queue whose getter dequeued, so every read
  consumed the value and the next read crashed with "Queue empty". It now reads without consuming (original bug).
- **Random missing parts / tanks not loading**: the app was built as a 32-bit process (about 2 GB of address space).
  With 2.x data it ran out of memory (OutOfMemoryException in the log), and the failed allocations showed up as
  random model decode errors. It now builds as AnyCPU without "prefer 32-bit", so it runs 64-bit on 64-bit Windows.
- Model loading retries a failed part once and skips the primitive/collision step cleanly when the visual is missing.

## Update 4: startup race conditions
- The parallel tank preload could corrupt shared tables (a nation's module registry, battle-tier rules), so
  sometimes the database failed to load and nothing worked. Tanks now load one thread per nation, the registry
  is locked, and the battle-tier rules are built completely before they're published. The full load passed six
  runs in a row with 12 simulated cores.

## Update 5: models that never loaded
- Some 2.x model files (e.g. the AMX 29 Bélier hull, WZ-219, Yongshi parts) failed to decode every time with
  "end of stream". The packed-XML decoder read strings as UTF-8 characters instead of bytes, skipped 8-byte
  integers without consuming them, and threw on unusual booleans, so one odd value desynced the rest of the file.
  Values are now read byte-exact, and the decoder always continues at the next value's offset. Its output was
  checked against an independent decoder.

## Update 6: tier XI tanks
- Tier XI vehicles use BC7 textures (DDS with a DX10 header), which Direct3D 9 / D3DX9 cannot load. A new CPU
  decoder (Graphics/DdsDecoder.cs: BC7, plus BC1/BC3 inside DX10 headers) turns them into A8R8G8B8 textures with
  all mip levels. On real tier XI textures (CS-67 Szakal, WZ-219) its output is bit-identical to an independent
  reference decoder.
- An exception in the middle of a frame left the Direct3D scene open, so every later frame failed with
  D3DERR_INVALIDCALL and the 3D view broke. The frame now always ends the scene.

## Update 7: CS-67 freeze
- Decoded BC7 textures were created in Pool.Managed, which the app's Direct3D 9Ex device rejects. They now go
  through a system-memory staging texture and UpdateTexture into Pool.Default. Decoding moved outside the
  texture-cache lock.
- Every primitive group's index/vertex ranges are now checked against its buffers before it may be drawn. A draw
  that reads outside a buffer can hang the GPU, which is the likely cause of the 30-second freeze and the device
  failure afterwards.
- Effect Begin/BeginPass/EndPass/End stay balanced even when a draw fails, and a failing group is switched off.
  Before, the effect was left "inside a pass" and every later frame failed.
- Additional DX10 formats: BC4, BC5, RGBA8/BGRA8.

## Update 8: missing hulls, unclickable tanks
- Big hulls (more than 65535 vertices, e.g. CS-67 Szakal, PTZ-78, Ho-Ri Shugo, Strv 107-12, AT-FV230 Breaker)
  store 32-bit indices ("list32"). The primitives parser dropped digits from the section type, read it as "list"
  and decoded the indices as 16-bit, so those hulls rendered as nothing or as stray fragments. The type and
  vertex-format strings are now read as plain null-terminated ASCII.
- Multi-track vehicles (M-II-Y..M-VII-Y, Ares series, AHT-7, LTC II) keep track armour in `trackPairParams`.
  Their chassis had no armour, which crashed tank selection. Armour is now read from the first track pair, and
  armour lookups are null-safe.
- DX10 texture arrays (the shared Detail_T2DA detail map) decode their first slice instead of failing.

## Update 9: HD textures
- New setting "HD Textures" (Settings > graphics, on by default): when a tank has the game's `_hd` copy of a
  texture (in the `*_hd*.pkg` packages), that higher-resolution file is used instead. Applies to tanks loaded
  after changing it.
- DX10/BC7 decoding runs block rows in parallel, so large HD textures don't slow tank loading as much.
  Output is unchanged (verified byte-identical).

## Update 10: 3D styles
- Vehicle parts' `<models><sets>` (3D style model sets, 237 tanks) are now read.
- The hangar shows a "3D Style" picker next to the model button when the tank has 3D styles. Picking one reloads
  hull, chassis, turret and gun from the style's `_skins/...` models; parts without a styled version keep their
  standard model. Style names come from the game's vehicle_customization texts (e.g. "Erlang Shen").
- Cache folder suffix bumped ("-2") so cached module data is regenerated with the style sets.

## Update 11: Erlang Shen 3D style crash
- Windows' crash record showed an access violation inside d3dx9_43.dll (D3DXCreateTextureFromFileInMemory)
  while loading one of the style's HD textures, which killed the process.
- Plain DXT1/DXT3/DXT5 DDS files no longer go through D3DX: they are parsed directly and uploaded to the GPU
  in their compressed format (byte counts verified against real files).
- Textures that ship with a single mip level (many HD/style textures) are decoded and given a generated mip chain,
  as D3DX used to do; decoding verified pixel-identical to a reference decoder for DXT1, DXT5 and BC7.
- The remaining D3DX path (other formats) is guarded so a crash there skips that texture instead of the app.

## Update 12: PBR lighting
- New physically based lighting (Settings > "PBR Lighting", on by default):
  - G-buffer: linear albedo + gloss, normal + metallic, position + ambient occlusion (the materials' AO map,
    which was never used before). Channel meanings checked on real files (GMM: R gloss, G metallic; AO map: G).
  - Lighting: GGX / Smith / Schlick BRDF for four studio lights, reflections from a procedural studio
    environment (split-sum, Karis' analytic environment BRDF), ACES tone mapping, gamma output.
  - The camera position is now passed to the shader (it was never set; specular assumed a fixed camera).
- Why metal 3D styles rendered black: the classic shader blended a material's colour toward the detail map
  value using the metallic channel, so metal pixels became near-black.
- Defaults tuned with an offline render of the identical maths on real game files (Erlang Shen 3D style and CS-67).
- The original shaders are kept as RenderGBufferClassic.fx / LightingTankClassic.fx: used when PBR is turned off,
  or automatically if the PBR shaders fail to compile (the compiler output is written to sti.log).
- Per-draw material state is reset (a group without a detail map used to inherit the previous group's settings);
  newer materials' g_detailUVTiling / g_detailPowerGloss are read.

## Update 13: hide 7x7 tanks
- Settings > General > "Hide 7x7 tanks in tech trees" (off by default). Removes 7x7 (Onslaught) vehicles from
  every nation's tech tree; the trees rebuild immediately when toggled. A vehicle counts as 7x7 if it has the
  game's "comp7" tag or "7x7" in its key (41 vehicles in 2.4.2; 5 of them have no tag).
- Settings > General > "Hide Frontline (FL) tanks in tech trees": same for Frontline vehicles ("epic_battles" tag;
  30 vehicles in 2.4.2, all of which also end in "_FL").

## Update 14: armour (collision) models from Havok files
- The client no longer ships BigWorld collision models; each part's armour is in
  `collision_client/<Part>.havok`, a Havok 2020 binary tagfile (TAG0, SDK 20200200, compact revision).
- New `Graphics/HavokTagfile.cs`: tagfile reader (sections, type names/bodies, item table; in the compact
  revision every pointer/array/string field is a 32-bit item index; the member count's high bits carry extra
  information and are masked off).
- New `Graphics/HavokCollisionModel.cs`: takes the "Collision Physics Data" bodies (one per armour group:
  s_armor_N, s_gun, s_leftTrack, ...), decodes each hknpCompressedMeshShape's hkcdStaticMeshTree (quads/triangles;
  shared vertices 21/21/22-bit over the mesh domain, packed vertices 11/11/10-bit per section), and builds the same
  ModelVisual/ModelPrimitive the old loader produced (material identifier = armour key, material kind from
  HKBodyFlagsData). Armour colouring, the thickness readout under the cursor and hit testing are unchanged.
- Model.cs uses the .havok file when present and falls back to the old .visual/.primitives otherwise.
- Verified: decoded triangle counts equal Havok's own numTriangles for every group; the C# reader matches an
  independent Python decoder on all 36 groups of 4 parts (names, counts, vertex sums); a thickness-coloured render
  of the VK 72.01 (K) matches its known armour layout; geometry sits in the same frame as the visual models.

## Update 15: tank search, style picker
- Search (including the reference-tank search) returned nothing: usa/list.xml contains an <xmlref> node that was
  parsed as a nameless tank, and the first null name threw inside the search. Non-vehicle nodes are now skipped
  when reading list.xml and the keyword match is null-safe. Verified: "obj" 52 results, "260" Object 260, "m10" 5.
- 3D style picker showed a blank entry: the selection is re-applied after the ComboBox processes its new item list,
  and items render through an explicit template (StyleOption is now a public type).

## Update 16: camera controls
- **Full rotation:** drag with the left mouse button to orbit all the way over and under the tank (the old view stopped
  just above the ground and short of straight down). Past the top or bottom, horizontal dragging still spins the tank
  the way the mouse moves.
- **Pan:** Left Ctrl + left drag (or middle-button drag) moves the camera sideways and up/down; the camera then orbits and
  zooms around the new point at the screen centre, like tanks.gg. Double-click the view to centre the tank again.
  Entering sniper view also re-centres it.

## Update 17: shell icons, Quit link
- **Shell icons**: current clients moved them to `gui/maps/icons/shell/<size>/` with lower-case names, and each shell
  names its own icon in `shells.xml` (`<icon>ap_cr_premium</icon>`). Icons are now picked from that name (premium,
  SPG, stun, modern HE etc. all get their own picture), falling back to the plain icon for the shell kind.
  Cache version bumped (shell data now includes the icon name).
- **Quit** link next to About in the top-right menu.

## Update 18: re-texture 3D styles (Snow Leopard etc.)
- Some 3D styles only re-texture the tank (Snow Leopard, Kursk Battle, Sirocco, Winged Hussar, Fear Naught): their
  `_skins/<style>` folder has its own `.visual_processed` but no `.primitives_processed`, because they share the
  normal model's geometry. Tank Inspector now falls back to the normal model's primitives, so these styles show up
  instead of an empty hangar (100 model parts across the game were affected).
- Style names: when the model set name doesn't match the text key (`SnowLeopard` -> `special_style/snow_leopard`,
  `WingedHussar` -> `special_style/50TP_prototyp_WingedHussar`), the matching key is looked up, so the dropdown shows
  "Snow Leopard" instead of "SnowLeopard". Names without a text entry are split at capitals ("Kursk Battle").

## Update 19: battle tiers
- The battle tier rules file predates tier XI and let tier X tanks show "X XI XII". A battle tier is the highest
  vehicle tier in the battle, so it now never goes above XI: tier X shows X–XI, tier XI shows XI, tier IX IX–XI.
  Old per-tank rules are also kept at or above the tank's own tier. Added tier XI rules; cache version bumped.
- The Battle Tiers tooltip text no longer mentions tier XII battles.

## Update 20: zoom
- **New Zoom** option (Preferences → Garage, on by default): mouse-wheel zoom moves in small, even steps (12% per
  notch, in log space) and glides smoothly, with no practical limit, so the camera can go right up to the tank
  (camera distance down to 7 mm; the near clip plane shrinks with it so close-ups aren't cut off). Turning it off
  restores the original inertia zoom (0.2x - 2x).
- **Sniper view** (Shift): the scope now has 9 steps, 0.7x, 1x, 2x, 4x, 8x, 16x, 25x, 40x and 60x, one per wheel
  notch, starting at 2x. Magnification is done like a real scope, by narrowing the field of view from a fixed
  camera position, so high zoom never puts the camera inside the tank. Mouse aim gets finer as the zoom goes up.

## Update 21: Steel Hunter tank icons
- The Steel Hunter vehicles (Bái Láng, Arlequin, Huragan, Walküre, Bobvulf, Harbinger, Raven, Varyag) ship tank
  icons on a bigger canvas with the tank drawn on the right, so in the tech tree the icon sat on top of the name.
  Icons that are larger than a standard icon (MS-1 is the reference) or have the tank pushed far right are now
  trimmed to the tank and scaled to fit the standard icon box. Ordinary icons are untouched.

## Update 22: 2D camouflages
- New **Camouflage** dropdown in the hangar (next to 3D Style) listing every 2D camouflage the game allows on the
  tank: all of `scripts/item_defs/customization/camouflages` (1,695 camouflages; nation, tag and tier filters as in
  the game; `list.xml` and China-only files skipped), sorted by season and name. Loaded in the background the first
  time.
- Pattern size follows the game: for "relative" tiling the part's UV square is `aoTextureSize / density` metres
  (from the hull/turret/gun `<camouflage>` section of the tank) and the camouflage factor is the pattern size in
  metres; per-part rotation is applied. Hull, turret and gun get the camouflage, the chassis never does.
- Shader: the pattern's RGBA channels weight the palette's 4 colours (alpha = coverage); `excludeMaskAndAOMap.r`
  keeps it off excluded parts (tools, tracks, details); the base texture's light/dark detail is kept. Works with
  both PBR and classic lighting.
- Cache version bumped (parts now store their camouflage size).
- Camouflage brightness: light palettes (winter, white and sand paints) were too bright under PBR. The texture
  detail factor may now only lift colours slightly (max 1.1x instead of 1.6x), palette colours are applied at 85%,
  and the brightest channel is capped at 0.55 linear albedo (about white paint).

## Update 23: lighting closer to tanks.gg / the game
- Side-by-side with tanks.gg the PBR hangar was about 1.5 stops too bright and flat: a strong uniform ambient
  washed out the texture and normal-map detail. Rebalanced (checked with an offline render of the same maths on the
  Tiger I): exposure 1.35 -> 1.0, ambient (environment) 0.55x, key light 1.4x, side/fill/front lights 0.5x, darker
  ground bounce so undersides and lower hulls fall into shade, environment reflections kept at ~80% (separate
  `environmentSpecularIntensity`) so metal still shines. Average tank brightness now matches its albedo instead of
  being ~1.7x brighter.
- Camouflage colours re-balanced for the new lighting (95% of the palette, cap 0.6).
- The Camouflage box no longer shows empty: the list is one collection that is refilled, so "None" stays selected.

## Update 24: surface detail and colour (closer to tanks.gg)
- **Details_map** (WoT's shared micro-detail texture, already bound as `metallicDetailMap`) is now used fully: its
  G/B channels are a cast-steel grain normal map added to the model's normal map (strength 0.35), and R varies the
  albedo (`g_detailPowerAlbedo`, 0.11) as well as the gloss. Armour now has the grainy surface, scratches and pits
  seen on tanks.gg instead of looking smooth. Channels checked on the file from the client (2048x2048 RGBA8).
- Colour: measured against tanks.gg screenshots of the same tank (BZT-70) Tank Inspector was ~15% darker and
  warmer. Exposure 1.0 -> 1.15, neutral key light instead of warm, slightly blue sky ambient.

## Update 25: Compare tab
- New **Compare** link (top-right menu) opens a side-by-side table like tanks.gg's Compare page: up to 4 tanks in
  columns, every stat of the Data View in rows (fire power, maneuverability, mobility, survivability, scouting,
  economy, battle, miscellaneous, including sub-items such as hull/turret armour).
- The first column is the base; other cells are light green / red when better / worse than it (lower-is-better
  stats handled), stronger for bigger differences, using the same comparison logic as the reference-tank arrows.
- Each column shows the tank picture. "Add current tank" / "Add reference tank" add tanks with the configuration they have at that moment (modules,
  equipment, crew, shell; shown under the name). Each column can be removed or made the base. Opening Compare the
  first time starts with the hangar tank and the reference tank. Esc closes it.

## Update 26: game patch v.2.4.2.2 #1018
- Checked against the patched EU client (version.xml `v.2.4.2.2 #1018`; new scripts.pkg, shaders.pkg and tier VIII/IX
  vehicle packages). Every nation, vehicle, module, shell, equipment, consumable, camouflage, 3D style and battle-tier
  entry loads without errors, so no code changes were needed.
- The data cache is keyed by the game version, so the first start after the patch rebuilds it automatically
  (takes a little longer once).

## Update 27: Live armor view and quality-of-life
- **Live armor** (armor / collision view): new "Armor: Thickness / Live" picker. Live colours every plate by the
  chance that the chosen shell penetrates it from the current camera direction, like tanks.gg: green = pens,
  yellow = 50/50, red = no pen, magenta = ricochet, blue = spaced armour / tracks. It uses the game's rules
  (normalization, 70°/85° ricochet, 2x/3x caliber overmatch, ±25% penetration). The shell list has the reference
  tank's and the current tank's shells; distance 50–500 m changes the penetration (linear 100 m → 500 m).
  Set your own tank as the reference tank and look at the enemy tank to see where you can pen it.
- **Compare tab:** search box to add any tank (elite configuration) without loading it in the hangar, Enter adds the
  first result; "Differences only" hides rows where every tank is equal; "Copy table" copies it as tab-separated
  text (pastes into Excel, Google Sheets or Discord); the tanks are remembered for the next start.
- **Tech tree:** new Preferences options to hide Steel Hunter tanks, bunkers / Spectator / map-training dummies
  (on by default) and event / special-mode tanks. Tanks added by a game patch get a red NEW badge for that patch
  (starts tracking from the first run with this version).
- **Screenshot:** F12 works like PrintScreen.

## Update 28: Mir Tankov (Lesta) support
- Tested against a Mir Tankov 1.46 client (v.1.46.0.0 #2302): all 12 nations (including the Lesta-only
  Combined Nations / `intunion` nation), 1,291 vehicles, equipment, consumables, camouflages, 3D styles and battle
  tiers load without errors. Model files use the same format as World of Tanks.
- Texts: Mir Tankov keeps them per language (`res\text\ru\lc_messages`); the game folder check and text loading now
  find that folder, so tank names show in Russian as in the game.
- New shell types from Mir Tankov: APFSDS (`ARMOR_PIERCING_FSDS`, handled like APCR) and flamethrower (`FLAME`, no
  penetration angle rules, like HE). They show in stats, shell icons, the shot test and the Live armor view.
- Guns with no "gun" armour group (flamethrowers) no longer stop the database from loading.
- A flag for the Combined Nations nation in the tech tree.
- The NEW-tank tracker keeps one list per game folder, so switching games doesn't mark every tank as new.
- To use it: Preferences → Game folder → pick the Mir Tankov folder (the one with version.xml), e.g.
  `E:\Games\WoT Lesta 1.46\Tanki`.

## Update 29: Mir Tankov in English
- New Preferences option "Mir Tankov in English" (on by default; restart to apply). Mir Tankov ships only Russian and
  Belarusian texts, so each text is looked up in this order: our own English for Lesta-only texts
  (`Additional/MirTankovEnglish.txt`, e.g. equipment such as "Coffee and Biscuits", the "Combined Nations" nation);
  the same text in the user's World of Tanks client's English files (under the id World of Tanks uses; 115 ids differ
  and are mapped); otherwise known words are replaced and the rest transliterated (Т-34 → T-34, Объект 279 →
  Object 279, СУ-122 → SU-122, Мk. 1 → Mk. 1). Long descriptions without an English version stay Russian.
- The World of Tanks folder is remembered whenever a World of Tanks client is loaded; common install folders are also
  tried. No game text is shipped with Tank Inspector.
- Checked on Mir Tankov 1.46: all 1,291 tank names come out in English, and module and shell names too.
- English and Russian names are cached separately.
- New CHANGELOG.md with the changes from 14 to 17 December 2026.

## Update 30: tech tree extras for Mir Tankov
- "Hide bunkers, Spectator and dummies" also hides Mir Tankov's supply bunkers, MLRS launcher and airship
  (`stationary` / `supply` / `aircraft` tags).
- "Hide event and special-mode tanks" also hides Mir Tankov's portal-mode and clan-wars (КЛ) copies and event bosses
  (`portal`, `mode_hidden`, `hidden_in_hangar`, `clanWarsBattles` tags).
- NEW badges across installs: when a game folder is opened for the first time, Tank Inspector compares it with the
  newest older version of the same game it has seen in another folder (e.g. Mir Tankov 1.46 in one folder, 1.49 in
  another), so the tanks added in between get the NEW badge. World of Tanks and Mir Tankov lists are kept apart.

## Update 31: dark tech tree and new poster
- New Preferences option "Dark tech tree": dark background, dark tank cards with light, outlined names (premium names in light gold),
  lighter connection lines and arrows, lighter tier numbers. It applies straight away (the trees are rebuilt).
- New poster (docs/poster.jpg) with the Live armor view, Compare tab, 2D camouflages, Mir Tankov support and the
  quality-of-life features.
- Dark tech tree readability: names have a dark outline and the premium (gold) and obsolete (silver) stripes are dimmed, so names over them stay readable.

## Update 32: Mir Tankov 1.47
- Checked against Mir Tankov 1.47 (v.1.47.0.0 #2337, launcher 1.47.0.8889): all 1,295 vehicles, equipment,
  consumables, 1,769 camouflages, 3D styles and battle tiers load without errors; all 1,295 tank names come out in
  English; tier XI model files use the same format. No code changes were needed.

## Update 33: right-click menu, Favorites and export to Blender
- Right-click any tank in a tech tree (dark menu, readable on both tech tree themes): Open in hangar, Add to / Remove from Favorites, Add to Compare,
  Set as reference tank, Export 3D model for Blender (.glb).
- New Favorites page at the top of the nation list (star instead of a flag): your saved tanks from every nation,
  sorted by tier. Favorite tanks get a small gold star in the tech trees. Favorites are saved between sessions,
  separately for World of Tanks and Mir Tankov.
- Export 3D model: writes a binary glTF (.glb) that Blender opens with File → Import → glTF 2.0. Chassis, hull,
  turret and gun are separate objects at their in-game positions, with the modules and 3D style shown in the hangar,
  and the textures (HD when enabled) embedded as PNG: colour, normal map and metal/roughness. Optionally the armor
  (collision) model is added as a separate set of objects, coloured by thickness. Ctrl+E exports the tank in the hangar.
  Exported models are Wargaming's/Lesta's, read from your own game install: for personal renders, not for re-uploading.

## Update 34: tech tree search and filters, Favorites grouping, photo mode, armour image
- Tech tree search bar: type part of a name ("is7" finds IS-7); matching tanks get an orange frame, the rest are dimmed,
  nation flags show how many matches they have and nations without matches are dimmed. Enter jumps to the next nation
  with matches (and opens the tank if it's the only match), Esc clears.
- Filters: tank class (LT, MT, HT, TD, SPG) and type (all, tech tree only, premium and special only); Reset clears everything.
- Favorites: group by tier, nation or class (each group gets its own rows); the cards show their nation's flag. Remembered.
- Photo mode (P or the "Photo mode" button in the hangar): hides the panels, previews the background behind the tank,
  and takes PNG photos up to 8K with a transparent, dark, light, warm, white or green-screen background, in the view's
  shape or 16:9, 21:9, 1:1 or 9:16 (phone wallpaper). F12 takes the photo, Esc leaves photo mode.
- Armour image (button in the hangar): saves the armour from the front, side, rear, top and both 3/4 angles as one
  picture, all at the same scale, with the thickness colour scale in mm (or the Live armour legend when Live is on).
- Photos are saved much faster (the old one-pixel-at-a-time PNG writer is gone).

## Update 35: Blender export renders correctly
- Exported .glb models had their triangles wound backwards (a side effect of converting the game's left-handed
  coordinates), so Blender's Cycles shaded them from behind and tanks rendered almost black. The exporter now
  checks each part against its normals and writes the winding glTF expects.
- Exported metal/roughness textures now decode WoT's metalness (stored with the sRGB curve), so painted armour no
  longer renders like bare steel in Blender. These textures are named "... linear" in the .glb.

## Update 36: orthographic camera and 3D styles in the Blender export
- Orthographic camera (O or Numpad 5, or the button in the hangar): no perspective, everything at the same scale like
  a blueprint. The mouse wheel zooms as before; armour hover, Live armour and photos work in it too.
- Exact views: Front, Side, Rear and Top buttons in the hangar, or Numpad 1 / 3 / 7 like Blender
  (Ctrl + Numpad for rear, the other side and bottom).
- Export 3D model: tanks with 3D styles now ask which look to export (standard or a style). The hangar switches to it
  and the .glb gets the style's own model and textures; the file name includes the style.

## Update 37: smoother tech tree and hangar
- Buttons with hover/greyscale effects (tech tree cards, module, crew and equipment slots, menus, checkboxes) are now
  cached as bitmaps at the monitor's DPI (UIComponents/PerfCache.cs). WPF used to re-run every one of these pixel
  shaders on every frame the window redrew: each frame of the 3D view, each frame of tech tree scrolling.
- The hangar UI is hidden once the tech tree has slid over it. WPF has no occlusion culling, so the covered hangar
  was being redrawn underneath the tech tree.
- Tech tree: dragging no longer swaps the tree for a snapshot picture (that re-laid out the whole tree at the start
  and end of every drag, and the picture went stale after search/favorites changes).
- Tech tree: smooth mouse-wheel scrolling (glides instead of jumping; Shift+wheel scrolls sideways).
