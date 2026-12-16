---
name: balance-pass
description: Measure and tune balance in Gods of Gielinor with bot games. Use after changing units, traits, champions, items or economy, or when asked whether something is too strong.
---

# Balance pass

```powershell
dotnet run -c Release --project tools/Pantheon.BalanceRunner -- --games 500
```

CSVs land in `balance-out/`. Data is read at run time, so number changes need no rebuild (`--no-build`).

1. Keep a copy of the CSVs from before the change.
2. Read average placement with its sample size. Average is 4.5; with few samples a difference of 0.3 is noise. Run more games before acting on it.
3. Change **one thing at a time**, by 5–15%, in `/data`. Prefer buffing what is ignored over nerfing what is fine.
4. Targets: gods 4.2–4.8; nothing with a large sample outside 3.8–5.2; games a sensible length.
5. Bots play simply. A thing that needs positioning or planning looks weaker than it is: say so instead of buffing it.
6. Regenerate golden replays for intended data changes and run `dotnet test`.
7. Report before and after, including what is still off.
