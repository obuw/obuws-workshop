# Auto Upgrade 0.1.7

[Nexus Mods page and download](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/107)

## Multiplayer compatibility

Single-player only. Auto Upgrade is disabled in all multiplayer matches, including co-op and competitive play. Multiplayer compatibility has not been established.

Right-click a wargear upgrade or research card to toggle its global, persistent automatic purchase preference. Enabled cards use the game's native autocast material. Squad-size wargear upgrades and unambiguous free researches default on. Right-click can disable them individually.

Native construction, technology, conditions, ownership and resource rules still apply. Non-consuming thresholds such as Waaagh are checked but are not spending costs. Automatic choices do not replace equipped items or select between mutually exclusive alternatives without an explicit preference. Paid wargear upgrades and researches are opt-in except default squad-size wargear upgrades.

The scheduler checks every 0.5 seconds by default; pending requests are guarded against duplicates. Processed requests not observed as started return to the queue tail. Wargear upgrades and researches share a pending spending budget. Global/local research condition checks use separate native pools; research errors do not disable wargear purchases.

Configuration: `BepInEx/config/local.dow4.autoupgrade.cfg`. The plugin is single-player only, and verifies the game assembly hash before loading. It uses native purchase commands and does not change balance.

See the [project instructions](../../README.md) for installation, build commands and compatibility. Offline checks do not establish full in-game correctness; see [CHANGELOG.md](../../CHANGELOG.md).
