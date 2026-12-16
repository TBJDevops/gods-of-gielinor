---
name: add-trait
description: Add, change or review a trait (domain, class or kin) and its breakpoints in Gods of Gielinor. Use when a trait is confusing, unreachable, too weak, or missing.
---

# Add or change a trait

A trait earns its place if a player understands it in one line and it changes which units they want.

1. Say what it does in one sentence, without numbers. If that takes "and" twice, simplify.
2. Check that its breakpoints can be reached: count its units that one player can have together (patron, neutrals, one champion's followers), not all units.
3. Data in `data/traits.json`: breakpoints, `values`, `text` (one line) and `tiers` (one line per breakpoint, with placeholders).
4. A `TraitBehavior` class registered in `TraitRegistry`. Use the existing hooks; add a hook only if two things would use it.
5. A test for each tier's effect, and one that the trait does nothing below its first breakpoint.
6. Update `docs/02-traits.md` and the coverage table in `docs/03-roster.md`.
7. Run skill `balance-pass` and compare tiers: a higher tier must do better than the one below it.

Never ship a trait that is shown but does nothing.
