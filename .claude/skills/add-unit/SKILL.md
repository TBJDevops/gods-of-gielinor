---
name: add-unit
description: Add or change a unit, champion, follower, neutral or monster in Gods of Gielinor, from lore check to model, ability, tests and balance. Use for any work on the roster or on an ability.
---

# Add or change a unit

1. **Check the lore** on the OSRS Wiki (skill `osrs-lore`): who they serve, race, weapon, attack style, signature attack. Record a deliberate deviation in `docs/03-roster.md`.
2. **Find the role it fills.** Read the class coverage table in `docs/03-roster.md`. Every god needs tanks, damage and support, and every trait breakpoint must be reachable.
3. **Data:** add it to `data/units/*.json`. Copy a unit with the same cost and role and change it. Attack style and wind-up follow the rules in `docs/04`: big and heavy is slow and hits hard.
4. **Ability:** a class in `sim/Pantheon.Sim/Abilities`, registered in `AbilityRegistry`. Act only through `CombatSim` methods. Give it `name` and `text`; numbers in the text are placeholders (`{damage}`, `{stun s}`, `{slow_pm%}`) that `Describe` fills in.
5. **Look:** an entry in `tools/osrs-export/skin.ron`, size and effects in `client/Assets/Game/Units/UnitModels.cs` (`docs/06`). A unit must also work as a capsule.
6. **Test** what is special about the ability, then `dotnet test`. Golden replays that fail are either the intended change or a determinism bug: decide which before regenerating.
7. **Balance:** skill `balance-pass`.
8. **Look at it:** skill `build-and-playtest` with `-autoplay-showcase`.

Determinism rules in `CLAUDE.md` have no exceptions: integers only, no `System.Random`, no reliance on dictionary order.
