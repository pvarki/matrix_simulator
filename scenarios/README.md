# Scenarios

Scenario files and preprocessed map areas used by acceptance tests, the headless runner and the Godot client.
Tests find this directory with `ScenarioFiles` and load a scenario with `ScenarioOnDisk` (`tests/Twin.Testing`).

| Scenario | Use |
|---|---|
| `st1/` | Smoke test I: about 1 x 1 km of real MML data (A1–A4, W4, P1) |
| `st1-2km/` | about 2 x 2 km, pathfinding time only (P1) |
| `st1-ambush/` | a squad of nine runs into three red fighters on the st1 map (`"world": "../st1/world"`, backlog 0004) |
| `st1-openline-ambush/` | the squad in the open line through the forest, ambushed from the flank (`"world": "../st1/world"`, backlog 0011) |
| `st1-combat/` | two fire teams of three in a fire fight on the st1 map, no orders and no leader (format v2) |

```text
scenarios/<name>/
  README.md               what the scenario is, data sources and the required MML attribution
  scenario.json           units and squads, their corridors, scripted leader, rules, seed (below; v1 and v2)
  world/manifest.json     grid, origin, layers, sources, checksums (below)
  world/h_maa.bin         ground height, float32, meters (N2000)
  world/maastoluokka.bin  terrain class, uint8 (codes below)
  world/samples.json      check points read with GDAL from the original GeoTIFF (W4)
  world/jyrkanteet.json   cliff lines, local meters (ADR 0010)
```

The format follows spec v0.1 and may change with it. Layer files are raw little-endian, row-major, **row 0 = the
southernmost row**, index = row * width + column. A cell's value applies to its center. `world/*.bin` files are stored
with Git LFS (`.gitattributes`); run `git lfs install` once per machine.

## world/manifest.json

```json
{
  "schemaVersion": 1,
  "crs": "EPSG:3067",
  "origin": { "easting": 385000.0, "northing": 6672000.0 },
  "cellSize": 2.0,
  "width": 500,
  "height": 500,
  "layers": [
    { "name": "h_maa", "type": "float32", "file": "h_maa.bin", "sha256": "<hex>" },
    { "name": "maastoluokka", "type": "uint8", "file": "maastoluokka.bin", "sha256": "<hex>" }
  ],
  "sources": [ { "name": "MML Korkeusmalli 2 m", "date": "2026-11-08" } ],
  "attribution": "Contains data from the National Land Survey of Finland (Maanmittauslaitos) ...",
  "cliffs": { "file": "jyrkanteet.json", "sha256": "<hex>" }
}
```

`origin` is the south-west corner of the area in ETRS-TM35FIN. Local coordinates are meters east and north of it.
`crs` must be `EPSG:3067`. Every layer and cliff `file` must be a relative path inside the world directory (no
`..`). A layer that is still a Git LFS pointer fails with a message that says so.

## Terrain class codes (`maastoluokka.bin`)

| Code | Class | Code | Class |
|---|---|---|---|
| 0 | open (no other feature) | 4 | bog |
| 1 | road | 5 | water |
| 2 | field | 6 | building |
| 3 | forest | | |

Overlaps are resolved in this order: building, water, road, bog, field, forest, open.
Leaving forest is always a hard boundary (ADR 0009).

`cliffs` is optional; without it the world has no cliffs.

`attribution` is optional: the sentence the data licence requires (for MML data, the one in the scenario's README).
Any client that draws the map must show it; the replay viewer draws it above its timeline.

## world/jyrkanteet.json

Cliff lines from the Topographic Database layer `jyrkanne`, clipped to the area, as polylines in local meters. A route
may not cross one unless the agent can rappel (ADR 0010).

```json
{ "lines": [ [[120.5, 340.25], [131.0, 352.75]] ] }
```

## world/samples.json

At least 10 points at cell centers, with the height GDAL reads from the original GeoTIFF at that ETRS point:

```json
[ { "easting": 385101.0, "northing": 6672333.0, "h_maa": 23.41 } ]
```

## scenario.json

Points are ETRS-TM35FIN `[easting, northing]`, as read from a map; the simulation converts them to local meters.
A key the format does not know is an error, and every error names its JSON path (`$.squad.members[2].role`).
`schemaVersion` chooses the format: 1 (one agent or one squad, below) or 2 (any number of units and squads, and a
`rules` section; see [Format v2](#format-v2)). Both are read; there is no mixing, so v1's `agent`, `squad`, `enemies`,
`corridor` and `doctrine` are unknown keys in a v2 file. `leader.delaySeconds`, `leader.permitRadius`,
`permission.threshold` and `permission.timeoutSeconds` must be 0 or more.

### Format v1

```json
{
  "schemaVersion": 1,
  "seed": 1,
  "dtSeconds": 0.5,
  "agent": { "id": "alpha", "start": [385120.0, 6672110.0], "canRappel": false },
  "corridor": {
    "centerline": [[385120.0, 6672110.0], [385400.0, 6672500.0], [385830.0, 6672700.0]],
    "width": 100,
    "softMargin": 25,
    "softPenalty": 1,
    "hardBoundaries": [ { "id": "road-1", "line": [[385300.0, 6672000.0], [385300.0, 6673000.0]] } ]
  },
  "leader": { "answer": "grant", "delaySeconds": 30, "permitRadius": 25 },
  "permission": { "threshold": 1.5, "timeoutSeconds": 120 },
  "expect": { "detourWithoutCrossing": false },
  "doctrine": { "returnFireOverridesFireAt": true, "permissionAnswers": "whenFree" }
}
```

- `dtSeconds` is the tick, 0.5 s (2 Hz) as in spec v0.1; the engine's own default is 20 Hz. A timer resolves to the
  first tick at or after it is due (at most one tick late); weapon rates are average rates at any tick.
- The agent's destination B is the last centerline point. The agent is spec v0.1 infantry; `canRappel` (optional,
  default false) lets it cross cliffs (ADR 0010).
- `leader.answer` is `grant`, `deny` or `noAnswer`. `./dev replay` uses it unless `--answer` is given; acceptance
  tests run every variant regardless of this value.
- `hardBoundaries` are lines from the order. Forest edges need no line (ADR 0009).
- A corridor's `centerline` needs at least two points, its `width` must be above 0, and `softMargin` and
  `softPenalty` 0 or more. The agent or squad must start within the outer limit, half the width plus the soft margin
  from the centerline. Each fails at load with its path.
- `doctrine` (optional) holds rules decided by people, not by physics (backlog 0002). Any key left out keeps its
  default, which is shown above:
  - `returnFireOverridesFireAt`: true means the duty to return fire beats a `FireAt` order whose target cannot be
    engaged.
  - `permissionAnswers`: `whenFree` means a permission answer that arrives while the agent is pinned or suppressed is
    handled when it is free; `immediately` means it is handled on time, but the agent still waits.
- `world` (optional, default `world`) is the world directory relative to the scenario directory, so scenarios can
  share a map: `"world": "../st1/world"`.
- Instead of `agent`, a scenario can have a `squad` (backlog 0004; exactly one of the two):

  ```json
  "squad": {
    "id": "blue", "start": [403915.0, 6686879.0], "formation": "wedge", "rules": "freeFire",
    "teams": ["command", "point", "support"],
    "members": [
      { "id": "rj", "role": "squadLeader", "team": "command", "experience": "regular" },
      { "id": "kk", "role": "machineGunner", "team": "support", "experience": "conscript", "weapon": "machineGun" }
    ]
  }
  ```

  Roles: `squadLeader`, `secondInCommand`, `teamLeader`, `machineGunner`, `rifleman`. A member's `experience`
  (`conscript`, `regular`, `specialForces`; default `regular`), `weapon` (`rifle`, `machineGun` or `heavyMachineGun`;
  default `rifle`) and
  `rules` (`freeFire`, `returnFire`, `holdFire`; default the squad's, which defaults to `returnFire`) are optional, as is
  the squad's `formation` (`file` or `wedge`; default `file`). The squad is checked as the simulation checks any squad
  (one squad leader, a leader in every team, ...). Members start in their slots of the starting formation around
  `start`, along the corridor's first segment; the squad leader gets the corridor order.
- `enemies` (optional) are fighters that get no movement order:
  `{ "id": "red-mg", "position": [E, N], "side": "red", "posture": "prone", "rules": "freeFire", "weapon": "machineGun",
  "experience": "regular", "watchToward": [E, N] }`. Only `id` and `position` are required; the defaults are those
  shown, except `posture` `standing`, `weapon` `rifle` and no `watchToward` (the fighter keeps its default watch).
- The squad is always on the blue side. A scenario that cannot be placed fails when it is loaded: the agent's or
  squad's start, a member's starting slot, an enemy or B off the map or in water or a building (impassable for
  infantry), an id used twice, a corridor whose first segment has no length. Cliffs are not checked here: whether B
  can be reached across them is for the route to find out.
- `expect` is read only by tests: `detourWithoutCrossing` says whether B can be reached inside the corridor without
  crossing any hard boundary, including leaving forest. A person sets it after studying the area.

### Format v2

```json
{
  "schemaVersion": 2,
  "seed": 1,
  "dtSeconds": 0.5,
  "world": "../st1/world",
  "rules": { "combat": { "pinnedSeconds": 30, "observation": "off" }, "weapons": { "rifle": { "maxRangeMeters": 500 } } },
  "units": [
    { "id": "alpha", "position": [403460.0, 6686940.0], "side": "blue", "canRappel": false,
      "corridor": { "centerline": [[403460.0, 6686940.0], [404300.0, 6687050.0]], "width": 100, "softMargin": 25, "softPenalty": 1 } },
    { "id": "red-mg", "position": [404148.0, 6686972.0], "side": "red", "rules": "freeFire", "weapon": "machineGun",
      "experience": "conscript", "unit": "red", "posture": "prone", "watchToward": [404020.0, 6686930.0] }
  ],
  "squads": [
    { "id": "blue", "side": "blue", "start": [403915.0, 6686879.0], "formation": "wedge", "rules": "freeFire",
      "teams": ["command"], "members": [ { "id": "rj", "role": "squadLeader", "team": "command" } ],
      "corridor": { "centerline": [[403915.0, 6686879.0], [404300.0, 6687050.0]], "width": 100, "softMargin": 25, "softPenalty": 1 } }
  ],
  "leader": { "answer": "grant", "delaySeconds": 30, "permitRadius": 25 },
  "permission": { "threshold": 1.5, "timeoutSeconds": 120 }
}
```

- `units` (optional): every unit is a fighter. Each has an `id`, a `position` and a `side` (`blue` or `red`; required,
  a unit without one fails at load), and may have `rules` (rules of engagement, default `returnFire`), `weapon`
  (default `rifle`), `experience` (default `regular`), `unit` (its fire team or squad), `posture` and `watchToward` (as
  v1's enemies), `profile` (only `infantry`, the default) and `canRappel` (as v1's agent). A `corridor` (as v1's) gives
  the unit a corridor order; without one it gets no movement order. v1's agent, which is not a fighter, has no v2
  equivalent; non-hostile sides are a later feature.
- `squads` (optional): as v1's `squad`, plus `side` (default `blue`) and its own `corridor`, which every squad needs
  (its first segment lays the members out). Its squad leader gets the corridor order.
- Ids are unique across units, squads and squad members.
- `leader` is optional, but required as soon as any unit or squad has a corridor order (someone must answer
  permission requests). Without a leader `./dev replay` rejects `--answer` and writes `replays/<name>.jsonl`.
- **`rules` means two things.** At the root, `rules` is calibration: the values below. On a unit, a squad or a
  member, `rules` is the rules of engagement (`freeFire`, `returnFire`, `holdFire`), as in v1. So
  `"rules": "freeFire"` on a unit is not calibration.

#### The `rules` section (calibration)

Every key is optional; a value the file does not name keeps the simulation's default, and a nested section keeps the
values it does not name (`"prone": { "eyeHeight": 0.4 }` keeps the other prone values). Numbers must be finite and 0
or more, counts (`rounds`, `roundsPerBurst`, `snapShots`, `teamStillFiring`) whole numbers. These must be above 0,
because 0 would hang or crash a run, or leave nobody visible in the open: a weapon's `hitFalloffMeters`,
`maxRangeMeters`, `secondsPerShot`, `snapSecondsPerShot` and `roundsPerBurst`, `combat.sightSampleMeters`,
`combat.forestAttenuationMeters`, `combat.suppression.crackRadiusMeters`, and the `searchGridMeters` of
`combat.doctrine.drill` and `squad.advance`. A weapon's `hitProbabilityAtZero` is at most 1. A movement speed of 0
makes that terrain impassable, so a unit cannot start, stand in a squad's starting slot or end its corridor there. A
bad value fails at load with its path and range, checked by `ScenarioRulesRangeTests`. Key names are the C# names in
camel case, pinned by `ScenarioRulesTests.The_rules_keys_are_pinned`.

```text
rules
  combat: standing|crouching|prone {eyeHeight aimHeight speedFactor sizeFactor}, postureChangeSeconds,
          sightSampleMeters, canopyHeightMeters, forestAttenuationMeters, visibleTransmission, flashTransmission,
          suppressedHitFactor, woundedHitFactor, woundedSpeedFactor, pinnedSeconds,
    suppression: conscript|regular|specialForces {accuracy dispersion reactionSeconds suppressionThreshold
                 pressureHalfLifeSeconds}, aimed|snap {hitFactor dispersionMils}, crackRadiusMeters,
                 flashObservationFactor, standingCover, crouchingCover, proneCover, releaseFraction, lightFactor,
                 heavyFactor, underFireMeters
    doctrine: returnFireOverridesFireAt (true/false), permissionAnswers (whenFree|immediately),
      drill: snapShots, coverSearchMeters, searchGridMeters, fireSectorHalfAngleDegrees, reserveFraction
    observation: "off" | {conscriptSeconds regularSeconds specialForcesSeconds referenceDistanceMeters
                 focusHalfAngleDegrees fieldOfViewHalfAngleDegrees fieldOfViewFactor trackStepMeters
                 firedUponBearingErrorDegrees firedUponRangeErrorFraction reportBearingErrorDegrees
                 reportRangeErrorFraction radiusGrowthMetersPerSecond forgetRadiusMeters firedUponMemorySeconds
                 openLineErrorFactor}
  squad: experiencedReactionSeconds, inexperiencedReactionSeconds, relaySeconds, takeoverSeconds, intervalMeters,
         minimumGapMeters, leaderSpeedFactor, stragglerMeters, regroupMeters, localSearchMeters, edgeInsetMeters,
         edgeDeploymentSeconds, secondLineDepthMeters, sectorWidthDegrees, suppressedDelayFactor,
         heavilySuppressedDelayFactor, frontMarginDegrees, teamShareWidening, voiceRangeMeters, moveOffShare,
         openLineIntervalMeters, trackReportMeters, forwardCrossingDegrees, platoonOrderWaitSeconds,
    firingPositions: fighterSearchMeters, teamLeaderSearchMeters, squadLeaderSearchMeters, coverWeight,
                     concealmentWeight, heightWeightPerMeter, distanceWeightPerMeter, openGroundWeightPerMeter,
                     teamStillFiring, retrySeconds, superiorityWindowSeconds, superiorityFactor
    advance: boundMinAheadMeters, boundMaxMeters, inLineDepthMeters, objectiveRadiusMeters, assaultDistanceMeters,
             searchGridMeters, retrySeconds, nearRouteFraction, nearRouteMaxMeters, outOfContactSeconds,
             sameEnemyDegrees, exposedShare, exposedWayWeightPerMeter, openWayWeightPerMeter, detourMaxMeters,
             rushMinSeconds, rushMaxSeconds, rushSpeedFactor
    defencePreparation: enabled (true/false), exchangeTurnDegrees, backupNearMeters, backupFarMeters,
                        flankRadiusMeters, flankHalfAngleDegrees, settleWaitSeconds
  digging: true|false
  movement: { infantry: roadMps openMps fieldMps forestMps bogMps maxSlope eyeHeightMeters }
  weapons: rifle|machineGun|heavyMachineGun { hitProbabilityAtZero hitFalloffMeters maxRangeMeters secondsPerShot
           rounds soundRangeMeters flashSeconds suppressionPerRound roundsPerBurst snapSecondsPerShot }
```

`observation: "off"` switches spotting off (backlogs 0002 and 0003). `digging: false` switches digging off (backlog
0014); without it soldiers dig, the simulation's default. A weapon's class and `canRappel` are not calibration and
cannot be set here; nor can the squad's cover fire (backlog 0016), which is off unless a demo turns it on.
The weapons named on units and members, every unit's infantry profile and the squads' starting intervals use the
calibrated values. Tests can start from a file's world and rules with `Scenario.FromDefinition(definition)`
(`tests/Twin.Testing`), digging included.

#### Migrating a v1 file

Set `schemaVersion` to 2. Move the `squad` into `squads` with the `corridor` inside it, or the `agent` into `units`
(`start` becomes `position`, and it needs a `side`, which makes it a fighter) with the `corridor` inside it. Move each
of `enemies` into `units`, adding `"side": "red"` and `"rules": "freeFire"` (v1's enemy defaults; v2 has no default
side and `returnFire` as the default rules). Move `doctrine` to `rules.combat.doctrine`. v1 files
keep working unchanged, so there is no need to migrate.

Data rules: open data only, no classified or personal data, and no areas restricted under the Finnish territorial
surveillance act (ADR 0008).
