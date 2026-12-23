# Developer documentation

Start with [`ARCHITECTURE.md`](ARCHITECTURE.md). [`GUIDE.md`](GUIDE.md) is for players and [`SERVER.md`](SERVER.md) for running a room code server.

The `netplay` documents were written for OmniBonk by CEOYap. They are kept because the code refers to them (the P, SE and OB ids).
Parts about Steam no longer apply, and links to `reverse-engineering` lead nowhere: those notes are not in this repo.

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
