---
name: security-check
description: Security review of the Gods of Gielinor server, platform, protocol and client. Use after backend or protocol changes and before any release or deployment.
---

# Security check

Assume the player has a modified client and reads this code. For each change, ask:

**Game:** Can a client act for another seat, act in the wrong phase, see hidden information (other shops, the RNG seed, next opponents), or send something that throws or loops?
**Accounts:** Can tokens be guessed, replayed, used for another match, or used after they expire? Are refresh tokens stored only as hashes? Are comparisons constant-time?
**Points:** Can a result be forged, sent twice, or sent for a match that never ran? Can two requests at once spend the same points?
**Resources:** Is everything from outside bounded: message size and rate, connections, queue tickets, processes, names, log lines? What does a slow reader cost?
**Processes:** Does a match server get only the secrets it needs? Can input reach a path or a command line?
**Web:** Are internal endpoints unreachable from outside, also through the proxy? Is the client's address taken from headers only if the proxy is trusted?
**Data:** Is anything personal stored or logged that isn't needed?

Prove a finding with a failing test or a short script against a local server; never test against a server that isn't ours. Report severity, how it is exploited, and the smallest fix. List what you checked and found fine too.
