---
name: backend
description: Change, run or deploy the platform service and match servers of Gods of Gielinor - accounts, profiles, matchmaking, tokens, protocol and hosting. Use for any work in server/, deploy/ or sim/Net.
---

# Backend work

Read `docs/05-architecture.md` (protocol), `docs/15-multiplayer.md` (Railway, accounts, social, releases) and `docs/09-hosting.md` (running, limits, security).

- **The platform** knows accounts, friends, chat, ranks and the queue. It gives matches to match hosts (`Pantheon.Server --host`), which run many at once. On one machine it can also start one process per match.
- Points come only from a signed match result, once per match. Nothing a client claims gives points.
- Standalone server and single-player must keep working: both use `LobbySession`.
- A protocol change touches `sim/Pantheon.Sim/Net`, the client and `NetTests`. Add fields; don't change the meaning of existing ones.
- Secrets come from the environment. Never put one in a file, a log line, a URL or a process's arguments.
- A new endpoint needs authentication, a size limit, a rate limit and a test for the refused case.
- Database changes are new numbered migrations; never edit an old one.
- Tests must leave no processes running.
- **Deploying, buying a server, or changing a live one is the user's decision.** Prepare it, then ask.

Then run skill `security-check` on the change.
