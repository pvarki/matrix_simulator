# Testing guide

## Test layers

| Project | Tests | Speed | Share |
|---|---|---|---|
| `Twin.Scenarios.Tests` | Behaviour of agents in a simulated world | ms each | most tests |
| `Twin.Sim.Tests` | Pure logic: terrain sampling, math, random | µs each | many |
| `Twin.Architecture.Tests` | Structural rules (no engine in sim, no non-determinism) | fast | few, stable |
| `Twin.Acceptance.Tests` | Acceptance tests on real preprocessed maps in `scenarios/` (also alone: `./dev smoke`) | slowest (path search on real maps) | few |
| Godot client | Manual play-testing for now; GdUnit4 when the client grows logic | slow | very few |

Test IDs such as `M2` or `SU1` are unique only within their ticket. Filter with the class and end the ID with `_`
(`--filter` matches substrings, so `SU1` also finds `SU12`): `./dev test --filter FireModeTests.M2_`.

All of `./dev test` should run in seconds. If it gets slow, the tests or the simulation need attention.

## The scenario kit

`tests/Twin.Testing` is a small language for describing situations and expectations. It has no dependency on
a test framework and lives in the test tree, so it is changed in the spec phase like any test code.

```csharp
var sim = Scenario.Create()                     // 1 km flat map, 20 Hz, seed 1, no digging (WithDigging) by default
    .WithTerrain(TestTerrain.Hill(peak: new(500, 500), heightMeters: 40))
    .WithUnit("alpha", at: new(100, 100), speedMps: 5)
    .Build();

sim.Order("alpha", new MoveTo(new(500, 500)));  // takes effect on the next tick
sim.Step();                                      // exactly one tick
sim.RunFor(TimeSpan.FromSeconds(10));            // simulated time, rounded up to whole ticks
sim.RunUntil(s => s.Unit("alpha").IsIdle,        // stops as soon as the condition holds...
             TimeSpan.FromMinutes(5), "alpha idle"); // ...or fails with a state dump at the timeout

sim.Unit("alpha").Should().BeAt(new Vec3(500, 500, 40), toleranceMeters: 0.5).BeIdle();
```

Failure messages always include the unit's full state, for example:

```
Expected unit 'alpha' to be at (500, 500, 40) (±0.01 m), but it is 40 m away.
  unit 'alpha': position (500, 500, 0), velocity (0, 0, 0), activity Idle, order none
```

## Patterns

- **Started vs finished.** "Starts moving toward X after the next tick" and "reaches X" are separate tests.
  The first catches orders that are ignored; the second catches orders that never complete.
- **Expectations from inputs.** Write `Start.DistanceTo(Destination) / speed`, not `113.137`.
- **Tolerances.** Exact positions are fine where the model is exact (arrival snaps to the destination).
  Use explicit tolerances elsewhere, and justify unusual ones in a comment.
- **Determinism.** Every scenario is reproducible. A test that passes only sometimes is a bug in the
  simulation (ADR 0005), never something to retry.

## Extending the kit

Add vocabulary when two tests would otherwise duplicate setup or assertion logic. Each addition gets a doc
comment and a failure message that says what was expected and what happened. Keep it small: the kit is
read far more often than it is written.

## Mutation testing

Mutation testing (Stryker.NET) asks whether the tests notice when the code is wrong: it changes the code in small
ways (a `<` becomes `<=`, a `+` becomes `-`) and runs the tests against each change, called a mutant.

- `./dev mutate` mutates the `src/Twin.Sim` files changed since `origin/main`; `./dev mutate --full` mutates all of
  Twin.Sim. Expect more than an hour even for one file: Stryker first measures which tests cover which mutant, one
  test at a time, and the scenario tests are slow. For a quick look, add
  `--test-project ../../tests/Twin.Sim.Tests/Twin.Sim.Tests.csproj` (about a minute), at the cost of missing what
  only the scenario tests catch.
  It prints a score per file and writes `StrykerOutput/reports/mutation-report.html`; each run overwrites the last.
- A survived mutant is a test gap: no test failed. A timeout counts as detected (usually a loop that no longer ends).
  Mutants that do not compile are left out of the score.
- Scope: Twin.Sim, tested with `Twin.Sim.Tests` and `Twin.Scenarios.Tests`. The acceptance tests are too slow and
  would turn mutants into timeouts; the architecture tests check structure, not behaviour.
- Blind spot: when a mutant does not compile (for example in a method with an `is not { } v || ...` guard), Stryker's
  Safe Mode drops every mutant in that method, so the score says nothing about it. Today that is most systems' `Update`.
- The `mutation` workflow runs all of Twin.Sim nightly and on demand, with the scores in its job summary. It has no
  threshold. The nightly run is skipped when nothing in `src/Twin.Sim/`, `tests/`, `stryker-config.json`,
  `.config/dotnet-tools.json`, the build files (`Directory.Build.props`, `Directory.Packages.props`, `global.json`)
  or the workflow changed since its last successful run; a manual run always mutates. GitHub turns scheduled
  workflows off after 60 days without repository activity.
