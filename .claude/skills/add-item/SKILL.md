---
name: add-item
description: Add or change an equippable item, component or divine favor in Gods of Gielinor. Use for any work on items, recipes, drops or favors.
---

# Add or change an item or favor

Design and recipes: `docs/11-items-and-favors.md`.

1. The effect follows what the item does in OSRS (skill `osrs-lore`) and fits in one sentence.
2. Every pair of components makes exactly one item. Replacing a recipe replaces the item.
3. Data: `data/items.json` or `data/favors.json`, with `text` and placeholders. Behaviour: one class, registered by ID, on the same hooks as traits.
4. An item should have at least two kinds of holder who want it. A favor must never be offered to someone who can't use it.
5. Tests: the effect, "once per fight" limits, two of the same item on one unit, and the holder dying.
6. Icon: the OSRS inventory picture, through `skin.ron`.
7. Skill `balance-pass`.

No names, terms, art or exact numbers from other auto-battlers.
