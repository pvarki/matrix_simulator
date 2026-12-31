# st1-combat: two fire teams in a fire fight

A fire fight for looking at shooting in a replay (backlog 0002). Two fire teams of three face each other across the
field of acceptance test K2 on st1, a few meters apart within each team, each fighter watching toward the other team's
leader. Everyone is a regular soldier with the rifle under free fire. Nobody has a movement order, so the scenario has
no leader, and `--answer` does not apply.

The run ends when one side has nobody left in action, or nobody has fired for 120 s.

The map is st1's (`"world": "../st1/world"`); see `../st1/README.md` for the area, the data sources and the required
MML attribution. Run it with `./dev replay st1-combat` (add `--godot` to watch it). Until format v2 this was a
built-in demo (`CombatDemo.cs`); the file reproduces its event log byte for byte.
