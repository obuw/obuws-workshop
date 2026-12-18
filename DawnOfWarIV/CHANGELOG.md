# Release notes

## Auto Upgrade 0.1.7

- Persistent right-click autocast for equipment and research, using the native autocast effect.
- Squad-size additions and qualifying free building upgrades/research default on, with individual opt-outs.
- Respects resource spending, non-consuming thresholds, technology and ownership requirements.
- Duplicate-order protection and retry handling across owned units and research providers.
- Separate local/global condition validation and research-error isolation.

## Skirmish Memory 0.1.1

- Remembers solo-skirmish races, CPU slots and difficulties, teams, heroes and map.
- Migrates older preference files to the current schema.
- Leaves match rules, starting positions, colours, lighting and handicap under native game control.

## Upgrade Available 0.1.2

- Yellow + on owned unit portraits when an equipment upgrade is available and affordable.
- Checks player-facing slots, native conditions, costs and equipment state.

## Validation status

All three projects compile, with 89 offline policy, persistence and indicator checks plus compiled API-contract checks. These checks do not replace in-game testing. Full campaign, lobby and portrait-marker behavior requires further gameplay validation.
