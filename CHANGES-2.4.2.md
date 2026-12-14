# Tank Inspector: update for World of Tanks 2.4.2 (EU, v.2.4.2.1 #1011)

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
