# Testing guide

## Test layers

| Project | Tests | Speed | Share |
|---|---|---|---|
| `Twin.Scenarios.Tests` | Behaviour of agents in a simulated world | ms each | most tests |
| `Twin.Sim.Tests` | Pure logic: terrain sampling, math, random | µs each | many |
| `Twin.Architecture.Tests` | Structural rules (no engine in sim, systems internal, no shared random generator; banned APIs are BannedApiAnalyzers' job) | fast | few, stable |
| `Twin.Acceptance.Tests` | Acceptance tests on real preprocessed maps in `scenarios/` (also alone: `./dev smoke`) | slowest (path search on real maps) | few |
| Godot client | Manual play-testing for now; GdUnit4 when the client grows logic | slow | very few |

Test IDs such as `M2` or `SU1` are unique only within their ticket. Filter with the class and end the ID with `_`
(`--filter` matches substrings, so `SU1` also finds `SU12`): `./dev test --filter FireModeTests.M2_`.

`./dev test` runs only the test projects your branch's changes affect, and says which ([ADR 0021](adr/0021-run-affected-test-projects.md)).
`./dev test --all`, or any option such as `--filter`, runs every project, as CI does. If the tests get slow, the tests
or the simulation need attention.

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

## Sharing a run

A slow scenario that several facts only read runs once, as a `SharedRun` (`tests/Twin.Testing/SharedRun.cs`).
Share a run only when every fact reads it without ordering, stepping or running it on; a fact that gives an
order after setup builds its own run. Determinism tests that compare two runs keep a second, independent run.

```csharp
private static readonly StopRecord AtStop = new(); // what a stage records at its moment

private const string OneTickAfterStop = "one tick after Stop";

private static readonly SharedRun Stopped = SharedRun.Start("every member remembers", () => Ordered().RunUntil(
        s => Members.All(id => s.Unit(id).RememberedPositions.ContainsKey(PositionKind.Primary)), Preparation, "every member remembers"))
    .Stage(OneTickAfterStop, sim =>
    {
        AtStop.StoppedAt = sim.TimeSeconds;
        sim.Order("rj", new Stop()).Step();
        AtStop.StillRemembering = Members.Where(id => sim.Unit(id).RememberedPositions.Count > 0).ToList();
    })
    .Stage("two minutes after Stop", sim => sim.RunFor(TimeSpan.FromMinutes(2)));

[Fact]
public void EX7_stop_ends_the_preparation_and_the_members_forget_their_positions()
{
    Stopped.Require(OneTickAfterStop);
    Assert.Empty(AtStop.StillRemembering);
}
```

(`tests/Twin.Scenarios.Tests/Positions/SquadDefencePreparationTests.cs`)

- **One stage per wait.** Each `RunUntil` or `RunFor` in a row is its own stage, named by what it waits for
  (reuse the name as the `RunUntil` description). A run with one wait is `Start` alone.
- **Require the last stage a fact needs.** `Require(stage)` runs the shared run on first use and returns it.
  `Require()` needs the whole run. If a stage fails, only the facts that need it fail, each naming the stage.
- **The run comes back at its end.** The first `Require` runs every stage, so a fact gets the run as far as it
  got, not as it stood at the stage it named.
- **Record values at their moment.** What a fact reads at an earlier moment (a count, a time, a place) is set by
  the stage that reaches it, in a small holder like `AtStop`.
- **Keep the moment.** Splitting a wait into stages must not step an extra tick or stretch its timeout.

## Extending the kit

Add vocabulary when two tests would otherwise duplicate setup or assertion logic. Each addition gets a doc
comment and a failure message that says what was expected and what happened. Keep it small: the kit is
read far more often than it is written.
