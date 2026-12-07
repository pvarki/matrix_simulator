# 0010. Cheaper scenario runs: the core test suite back within its Docker limit

**Status:** draft (2026-12-06). Nothing here is decided. Everything marked **[PROPOSAL]** is for the developer to
choose. Found while getting the pull request of [0009](0009-squad-defensive-position.md) green.

## Why
CI runs the core tests in Docker with a time limit (Smoke test I, acceptance criterion 4; `./dev docker-test`
measures the same). With 0008's and 0009's scenario tests the run took 65 to 68 s against the limit of 60 s; `main`,
without them, took 54 s. The limit was raised to 2 minutes on 2026-12-06 (`docs/smoke-test-1.md`); this ticket keeps
the suite fast within it.

What was measured (2026-12-06, a laptop with 8 cores and 16 threads; Docker with 16 CPUs and 7 GB):

| Run | Scenario tests | Whole container |
|---|---|---|
| `main`, Docker | 36 s | 54 s |
| 0009 branch (runs shared between facts), Docker | 46 to 48 s | 66 to 68 s |
| the same with the server garbage collector, Docker (five runs) | 39 to 49 s | 58 to 68 s |
| 0009 branch, Release, one test at a time | 74 s | |
| 0009 branch, Release, in parallel (16 threads) | 43 s (37 s with the server collector) | |

- **The tests are not the cost; the simulation is.** Measured one at a time, all of 0009's test classes together take
  about 20 s. Sharing one run between facts that only read it (done in 0009) cut the Debug run from 2 m 35 s to
  1 m 31 s; the container run stayed at 66 to 68 s.
- **The parallel run gains little.** 74 s of work takes 43 s on 16 threads: the scenarios allocate a lot and the
  threads wait on the garbage collector. The server collector (`<ServerGarbageCollection>` in the test project)
  helps locally (43 to 37 s) but not reliably in Docker, where the timing varies by up to 10 s between runs. It was
  tried in 0009 and left out.
- **Where the time goes.** A profile of the Positions tests (0007, 0008 and 0009: 135 tests, 30 s of 74):
  - `Looker.Score`, a position's score: 16.7 s for 96,000 scores, of which sight lines 15.9 s;
  - 0008's calm improvement: 15.0 s, of which its searches 14.2 s (951 searches, about 15 ms each);
  - the grid walks of the searches: 7.5 s for 1,434 walks, of which exploring the grid 3.3 s;
  - 0009's estimate of the places: 1.1 s.

  The whole suite: `SquadAdvanceSystem` (0006) 22.5 s, the movement systems 13.5 s, fire, spotting and observation
  together 13 s.

## Options **[PROPOSAL]**
### A. Faster, same behaviour (no test changes)
1. **Sort only the candidates of a walk.** `CoverSearch.Grid.Reached()` sorts every reached node by distance, up to
   about 240,000 in a 300 m area, before the search filters them to the spots in its area. Filter first, then sort
   by the same key: the same spots in the same order.
2. **Reuse the grid's arrays.** Every walk allocates its parent array (width x width integers, about 1 MB in a 300 m
   area) on the large-object heap, which costs a full collection now and then.
3. **Profile `LineOfSight.Between`.** It is the inner loop of nearly every cost above. Any change must keep results
   bit for bit (the determinism tests compare logs and state hashes).

### B. Cheaper behaviour (the developer decides, tests change)
4. **The calm loop backs off.** A calm fighter looks every 10 s and is settled after 4 looks in a row find nothing
   better. It could look less often after each look that finds nothing (10, 20, 40 s).
5. **A smaller budget for calm looks.** A search may cast 1,500 sight lines (0007). A calm look could use fewer,
   since it looks again later.
6. **Fewer sample points in a full score:** 5 directions x 6 distances x 2 lines. Four distances would cut a third.

### C. Tests and CI
7. **Shorter calm runs where a fact needs only the first placement.** Many facts run three calm minutes.
8. **Share runs in the other heavy classes** (`BreakContact*`, `CaterpillarAdvance*`, 0007 and 0008's classes).
9. **The limit itself** (`.github/workflows/ci.yml`, human-only): the 60 s include building the tests inside the
   container. Building in the image (`docker/test.Dockerfile`) would leave the limit to the tests alone, but changes
   what the criterion measures.

## Acceptance criteria (draft)
- `./dev docker-test` well within the limit **[PROPOSAL: under 50 s]**, three runs in a row.
- Options A change no behaviour: every test passes unchanged, the determinism tests included.
- Any option B is decided first and comes with its own test changes.

## Done when
- [ ] The options to take are decided
- [ ] `./dev docker-test` is under the target, three runs in a row
- [ ] `./dev check` passes
