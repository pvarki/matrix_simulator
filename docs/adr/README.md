# Architecture decision records

One short file per significant decision: context, decision, alternatives, consequences.
New ADRs copy `0000-template.md` and take the next number. Superseded ADRs stay, marked as such.

| ADR | Decision | Status |
|---|---|---|
| [0001](0001-record-decisions.md) | Record decisions as ADRs | Accepted |
| [0002](0002-simulation-presentation-separation.md) | Simulation separate from presentation | Accepted |
| [0003](0003-coordinates-and-units.md) | Coordinates and units | Accepted |
| [0004](0004-world-model-2-5d.md) | 2.5D world model | Accepted |
| [0005](0005-determinism.md) | Deterministic simulation | Accepted |
| [0006](0006-code-quality-gates.md) | Code quality gates and dependency policy | Accepted |
| [0007](0007-tech-stack.md) | Tech stack | Accepted |
| [0008](0008-tdd-and-ai-harness.md) | TDD workflow and AI harness | Accepted, data policy open |
| [0009](0009-forest-edge-is-a-hard-boundary.md) | Leaving forest always crosses a hard boundary | Accepted |
| [0010](0010-cliffs-block-movement-unless-rappelling.md) | Cliffs block movement unless the unit can rappel | Accepted |
| [0011](0011-shared-harness-submodule.md) | Shared AI harness as a git submodule | Superseded by 0012 |
| [0012](0012-shared-harness-as-plugin-and-clone.md) | Shared team knowledge through a plugin and a personal clone | Accepted |
| [0013](0013-system-order.md) | The order the systems run in is behaviour, pinned by a test | Accepted |
| [0014](0014-event-log-compatibility.md) | Event log compatibility: versions, fixed type tags, append-only golden logs | Accepted, new-type rule open |
| [0015](0015-client-web-or-game-engine.md) | Client: a web application, a game engine, or both | Proposed |
| [0016](0016-simulation-language-csharp-rust-for-hotspots.md) | Simulation in C#; port proven hotspots to Rust | Accepted |
| [0017](0017-behaviour-model-and-interrupt-priority.md) | Behaviour model: ordered rule systems, and how contact interrupts orders | Proposed |
| [0018](0018-keyed-random-streams.md) | Keyed random streams per entity and purpose | Accepted |
| [0019](0019-agents-decide-on-belief.md) | Agents decide on belief, not on truth | Accepted |
| [0020](0020-hybrid-decision-model.md) | Decision model: reflex rules for fighters, an HTN planner for leaders | Proposed |
| [0021](0021-run-affected-test-projects.md) | `./dev test` runs the test projects a change affects; CI runs everything | Proposed |
