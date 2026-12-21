# Developer documentation

Start with [`ARCHITECTURE.md`](ARCHITECTURE.md) and [`CHECKLIST.md`](CHECKLIST.md). The rest was written for OmniBonk, which
TeamBonk is based on, and is kept because the code refers to it; parts about Steam no longer apply. These documents answer what is broken in netplay right now,
how each fix was reasoned out, and what the transport layer looks like.

## Index

Open bugs live in [`netplay/08-observed-bugs.md`](netplay/08-observed-bugs.md); how to test a change
in game, by hand or hands-off, is in [`netplay/05-local-testing.md`](netplay/05-local-testing.md).

### Netplay

| Doc | What it covers |
|---|---|
| [`netplay/01-critical-fixes.md`](netplay/01-critical-fixes.md) | Ranked fix list (the P0/P1/P2 ids cited in code) with root cause, patch, and test for each |
| [`netplay/02-delivery-method-reference.md`](netplay/02-delivery-method-reference.md) | Reliability policy, the full current message→channel map, and how to classify a new message |
| [`netplay/04-performance-and-gc.md`](netplay/04-performance-and-gc.md) | Measured allocation sites, hot paths, and the ordered list of what to fix for 400–600 enemy density |
| [`netplay/05-local-testing.md`](netplay/05-local-testing.md) | Two netplay clients on one PC and one Steam account, including the hands-off auto-host session (`scripts/test/run-local-session.ps1`), and what that setup cannot prove |
| [`netplay/07-shared-experience-audit.md`](netplay/07-shared-experience-audit.md) | The shared-experience pause/reward barrier: protocol, its holes (the SE ids cited in code), and the softlock reports |
| [`netplay/08-observed-bugs.md`](netplay/08-observed-bugs.md) | Bugs seen in play (the OB ids cited in code): what each looked like, the cause, and its status |
| [`netplay/09-performance-audit.md`](netplay/09-performance-audit.md) | Second pass on per-frame cost: the globally patched Unity properties, the per-enemy interpolator Update, and what a profiler capture would settle |

### Feature designs

| Doc | What it covers |
|---|---|
| [`netplay/17-enemy-cap.md`](netplay/17-enemy-cap.md) | The enemy cap: current state, the cost of raising it, and the No Enemy Cap plan |
| [`netplay/18-endless-and-projectile-cap-plan.md`](netplay/18-endless-and-projectile-cap-plan.md) | Endless Run and No Projectile Cap: research, plan, and what was built |
| [`netplay/20-shrine-charge-scaling-plan.md`](netplay/20-shrine-charge-scaling-plan.md) | Duo Shrines: charge-shrine decompile notes, the design as built, and the hands-off result |

### Reverse engineering

| Doc | What it covers |
|---|---|
| [`reverse-engineering/00-decompilation-guide.md`](reverse-engineering/00-decompilation-guide.md) | Toolchain and workflow for inspecting the IL2CPP game build |
| [`reverse-engineering/01-investigation-targets.md`](reverse-engineering/01-investigation-targets.md) | Concrete types and methods to decompile, each tied to an open question in the code |
| [`reverse-engineering/02-item-visual-audit.md`](reverse-engineering/02-item-visual-audit.md) | Which items and weapons draw visuals on one machine only, the game chokepoints, and the replication design (OB-56) |
| [`reverse-engineering/03-enemy-limits.md`](reverse-engineering/03-enemy-limits.md) | The three limits on enemies alive at once (the game's 550, the mod's 500/600, the enemy pool's 700) and how No Enemy Cap lifts each |
