# Skirmish Memory 0.1.1

[Nexus Mods page and download](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/108)

## Multiplayer compatibility

Solo-skirmish only. Skirmish Memory does not restore settings in multiplayer lobbies. Multiplayer compatibility has not been established.

Remembers the last solo-skirmish player and CPU races, individual CPU difficulties, teams, hero choices, empty slots and selected map. Settings are stored in `BepInEx/config/SkirmishMemory.settings.json`; the previous file is backed up to `.bak` when it is replaced. General preferences are in `local.dow4.skirmishmemory.cfg`.

On different maps, the player is matched by local-player role and CPU/empty rows by their order. Unsupported races, heroes and teams are skipped. Extra rows keep game defaults.

This version never reads or writes match modifiers. Legacy rule data is discarded on migration to schema 2. Starting positions, colours, lighting, handicap and match rules are not remembered. It does not apply to campaign, multiplayer or saved-game continuation setups.

See the [project instructions](../../README.md) and [change history](../../CHANGELOG.md). The 17 offline persistence checks do not verify full native lobby or match behavior.
