# Expansion plan (2026-12-15)

The user's brief, later the same day extended with equippable items and a five-part campaign: traits that make sense, more traits, factions, units and abilities; better UI, smaller where it's too big, with clear unit explanations; a better main menu; a profile with a customisable avatar; a hostable backend that starts small match servers for players to fight each other.

This doc fixes the decisions and the contracts between the parts, so they can be built at the same time.
The topic docs (01–07) describe the result; delete this doc when everything here is done.

## Decisions

| Topic | Decision | Why |
|---|---|---|
| Factions | Finish **Saradomin** and **Zamorak** (cost 4–5), add **Bandos**, **Zaros** and **Armadyl** | Four God Wars armies plus Zaros: every one has real OSRS models and a clear identity |
| Units per god | 8: two each of cost 1, 2 and 3, one of cost 4, one of cost 5 | Matches the existing plan |
| Neutrals | 8 (see doc 03) | They let any team complete a class |
| Champions | Every god appears in at least 2, so there is always a choice of 2 | Fewer champions would break the 1-of-2 rule |
| Traits | Every trait shown to players works, and says what it does. No unit carries a trait that does nothing | "Traits should make sense" |
| Match server | One small process per match, started by the platform, gone when the match ends | A crash or a hog hurts one match only |
| Accounts | Guest account made by the server on first launch; no email or password | Nothing personal to leak, nothing to type |
| Hosting | One Linux machine first, without containers required; containers as an option | Cheapest start for a solo developer |
| Money | No monetisation anywhere | Condition of the asset permission |

## Order

1. Content, backend and UI, built side by side (this doc's contracts).
2. Merge, then a security review and its fixes.
3. Items and favors ([11](11-items-and-favors.md)).
4. Campaign ([12](12-campaign.md)): the engine with campaign 1 first, then the other four.

## Contracts

### Texts (built)
Abilities have `name` and `text`; traits have `text` (one line) and `tiers` (one line per breakpoint) in `/data`.
Numbers are placeholders filled by `Pantheon.Sim.Data.Describe`: `{damage}`, `{slow_pm%}`, `{duration s}`. Never write a number by hand. The UI shows these texts and adds none of its own.

### Cosmetics (built)
`data/cosmetics.json` → `GameData.Cosmetics`: slots `icon`, `frame`, `backdrop`, `title`. A player's look is `{"icon","frame","backdrop","title"}` with IDs from that file. Priced in points, like boards.

### Protocol additions
- `state.players[]` and `welcome.seats[]` get `"look": {icon, frame, backdrop, title}`. Bots get one from their seat and the lobby's id, never from the game's RNG or seed.
- Client → server `set_look {icon, frame, backdrop, title}`: accepted in single-player and on a server without a platform. With a platform, the look, name and board come from the account and the message is refused (`not_allowed`).
- `join` gets an optional `"token"`. A server started by the platform requires it. Joining again with the same token returns the same seat (reconnect) and sends `welcome`, `phase`, `state` and, in a fight, `combat`.

### Platform API (HTTP, JSON)
`Authorization: Bearer <access token>` on everything except the first two.

| Call | Body → answer |
|---|---|
| `POST /v1/auth/guest` | `{name}` → `{account_id, refresh_token, access_token, expires_in}` |
| `POST /v1/auth/refresh` | `{refresh_token}` → a new pair; the old refresh token stops working |
| `GET /v1/profile` | → `{account_id, name, points, games, wins, top4, board, look, unlocked: {boards, icon, frame, backdrop, title}, history: [{placement, patron, champion, points, ended_at}]}` |
| `PATCH /v1/profile` | any of `{name, board, look}` → the profile. Refuses things not owned |
| `POST /v1/profile/unlock` | `{slot, id}` (slot `board`, `icon`, …) → the profile. Takes the points |
| `POST /v1/matchmaking` | `{mode: "normal"}` → `{ticket_id}` |
| `GET /v1/matchmaking/{id}` | → `{status: "searching" \| "ready" \| "failed", players, waited_ms, url, join_token}` |
| `DELETE /v1/matchmaking/{id}` | leaves the queue |
| `POST /internal/matches/{id}/result` | match server → platform only, signed. Gives points once per match |

Newer calls (accounts, social, leaderboard, `/v1/info`, `/v1/top`) are in [15-multiplayer.md](15-multiplayer.md).

Errors: `{"error": "snake_case_code"}` with a fitting status.

## Who owns which files

Two people never edit the same file. Anything outside your list: ask for it in your report, don't change it.

| Role | Owns |
|---|---|
| **Game design and content** | `data/units/*`, `data/traits.json`, `data/champions.json`, `data/pve.json`, `data/economy.json`, `sim/Pantheon.Sim/{Abilities,Traits,Combat,GameLoop,Samples}`, unit, trait and champion parts of `sim/Pantheon.Sim/Data`, sim tests except `NetTests.cs`, `tools/osrs-export/skin.ron`, `client/Assets/Game/Units/UnitModels.cs`, docs 01–04 |
| **Networking and backend** | `server/**`, `sim/Pantheon.Sim/Net/**`, `sim/Pantheon.Sim.Tests/NetTests.cs`, `client/Assets/Game/Net/**`, `deploy/**`, `docs/05-architecture.md`, `docs/09-hosting.md`, `Pantheon.sln` |
| **Client UI** | the rest of `client/Assets/Game/**`, `data/cosmetics.json`, `docs/10-ui.md` |
| **Lead** | `CLAUDE.md`, `.claude/skills/**`, docs 06–08, merging, the final build |

Only one Unity process may use `client/` at a time.
