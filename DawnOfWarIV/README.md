# Dawn of War IV mods

Experimental community BepInEx plugins for Windows and game build **6938.118397** (Unity 6000.3.23f1).

These mods were made by AI. If you don't like that, don't use them.

They were developed for **Dawn of War IV build 6938.118397** (Unity **6000.3.23f1**). There is **no guarantee they will work with other game versions**. They are provided as-is, with **zero support**.

Feel free to fix problems and submit pull requests.

| Mod | Version | Purpose | Download |
| --- | --- | --- | --- |
| [Auto Upgrade](src/AutoUpgrade/README.md) | 0.1.7 | Right-click autocast for wargear upgrades and researches, automatic squad-size wargear upgrades and qualifying free researches. | [ZIP](https://github.com/obuw/obuws-workshop/releases/download/dow4-auto-upgrade-v0.1.7/DawnOfWarIV-AutoUpgrade-0.1.7.zip) · [Nexus Mods](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/107) |
| [Skirmish Memory](src/SkirmishMemory/README.md) | 0.1.1 | Remember solo-skirmish races, CPU slots/difficulties, teams, heroes and map. | [ZIP](https://github.com/obuw/obuws-workshop/releases/download/dow4-skirmish-memory-v0.1.1/DawnOfWarIV-SkirmishMemory-0.1.1.zip) · [Nexus Mods](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/108) |
| [Upgrade Available](src/UpgradeAvailable/README.md) | 0.1.2 | Yellow + on owned unit portraits when a wargear upgrade is available and affordable. | [ZIP](https://github.com/obuw/obuws-workshop/releases/download/dow4-upgrade-available-v0.1.2/DawnOfWarIV-UpgradeAvailable-0.1.2.zip) · [Nexus Mods](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/109) |

Each mod has its own [GitHub release](https://github.com/obuw/obuws-workshop/releases), including an install ZIP and SHA256 checksum. Use the ZIP links above; GitHub's automatic source-code archives are for development.

## Install

1. Install a compatible BepInEx IL2CPP loader separately; see [third-party downloads](THIRD_PARTY.md).
2. Close the game. Back up an existing version of each plugin before replacing it.
3. Copy the `BepInEx` folder from [releases/current](releases/current) into the directory containing `DawnOfWar4.exe`. Alternatively extract `DawnOfWarIV-Mods.zip` from that folder there.
4. Start the game normally. Each plugin creates its own configuration in `BepInEx/config`.

The three mods are independent. Remove a plugin's folder from `BepInEx/plugins` to uninstall it. Existing preferences are not bundled or replaced. Auto Cast by Default and MCM are separate projects, not part of this release.

## Build and offline checks

Install .NET SDK 8 and PowerShell. Build against your installed game and its generated BepInEx interop files:

```powershell
./DawnOfWarIV/build.ps1 -GameDir 'D:\Games\DawnOfWar4'
./DawnOfWarIV/test.ps1 -GameDir 'D:\Games\DawnOfWar4'
```

The build copies only these custom DLLs to `DawnOfWarIV/artifacts/BepInEx/plugins`; it does not deploy to or start the game. `GameDir` can also come from `DOW4_GAME_DIR`. Individual projects accept `dotnet build <project.csproj> -c Release -p:GameDir=<path>`.

Pure offline tests can run without the game using `test.ps1`. Passing `GameDir` also enables compiled API-contract checks when `BepInEx/core/Mono.Cecil.dll` is available. No proprietary assemblies or loader dependencies are checked in.

## Compatibility and validation

Each current plugin checks the SHA256 of `GameAssembly.dll` and stays inactive on an unreviewed game binary. The supported hash is `0106D97FE3C7739F14E26BCB5D4703AD03FABD4F81A66C43904F6BF9B6C25CE8`.

Purchases use normal native commands, ownership, resource and technology checks.

- **Auto Upgrade:** Single-player only. Auto Upgrade is disabled in all multiplayer matches, including co-op and competitive play. Multiplayer compatibility has not been established.
- **Skirmish Memory:** Solo-skirmish only. Skirmish Memory does not restore settings in multiplayer lobbies. Multiplayer compatibility has not been established.
- **Upgrade Available:** Single-player only. Upgrade Available is disabled in all multiplayer matches, including co-op and competitive play. Multiplayer compatibility has not been established.

Builds and 89 offline checks pass. Full in-game regression testing is still pending; the plugins are experimental. See [release notes and validation status](CHANGELOG.md). Release hashes are in [manifest.json](releases/current/manifest.json). Public DLLs are built without debug metadata.

## License

Custom source and custom binaries: [WTFPL version 2](../LICENSE). This does not license Dawn of War IV, its assets, Unity, BepInEx, Harmony or any other third-party component. See [THIRD_PARTY.md](THIRD_PARTY.md).
