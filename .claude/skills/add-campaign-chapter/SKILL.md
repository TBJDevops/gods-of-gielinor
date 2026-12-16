---
name: add-campaign-chapter
description: Write or change a chapter of the single-player campaign - story, enemy boards, twist, boss, stars and rewards. Use for any campaign work.
---

# Add or change a campaign chapter

Design: `docs/12-campaign.md`.

1. Lore first (skill `osrs-lore`). Make sure every foe has a model.
2. One idea per chapter: the twist. Teach it in round 1, test it in the middle, use it in the boss.
3. Data in `data/campaigns/<id>.json`. A new twist is one class registered by ID; reuse one if possible.
4. Dialogue: two or three lines at a time, in the speaker's voice, our own words. A player who skips it must still understand the goal.
5. Enemy boards: an opening, a wall with damage behind it, then the boss. Difficulty rises inside a chapter and across them.
6. Run the campaign runner over many seeds. Bots should finish on Adventurer 60–85% of the time.
7. Rewards are cosmetic and never points: progress is stored on the player's computer and can't be trusted.
8. Play it once with skill `build-and-playtest`.
