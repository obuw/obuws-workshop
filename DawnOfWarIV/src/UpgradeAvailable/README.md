# Upgrade Available 0.1.2

[Nexus Mods page and download](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/109)

## Multiplayer compatibility

Single-player only. Upgrade Available is disabled in all multiplayer matches, including co-op and competitive play. Multiplayer compatibility has not been established.

Shows a yellow + in the top-right corner of owned HUD unit portrait cards when a native wargear upgrade is available and affordable. It considers choices requiring manual selection, independently of Auto Upgrade preferences.

The plugin checks player-facing mutable slots, visible options, registered native conditions, modified costs, availability and execution restrictions. It does not purchase upgrades or change the game state. Multiplayer is disabled and a game assembly hash check prevents use after unreviewed updates.

Configuration: `BepInEx/config/local.dow4.upgradeavailable.cfg`. Availability refreshes every 0.25 seconds by default. Debug logging records the exact option responsible for marker transitions.

See the [project instructions](../../README.md) and [change history](../../CHANGELOG.md). Offline rule checks do not establish full in-game portrait-marker correctness.
