# Esports Circuit Foundation

A 6.2 km, 15-corner circuit for 6 players, generated from editable control points. All gameplay comes from the control points, never from art, so Blender environment assets can be added or replaced freely.

## Scenes
- `Scenes/EsportsCircuit.unity`: single-player 3-lap race. Tyson starts on Grid_01.
- `Scenes/EsportsCircuit_MP.unity`: Photon room for up to 6 players. Player slot N spawns on Grid_0N and belongs to Team N.

## Game flow (multiplayer)
1. Enter your name, then CREATE ROOM (you get a 5-letter code) or JOIN with a code.
2. Waiting room: everyone spawns on their own grid slot and can warm up. The room card lists the players.
3. The host presses **START RACE (3 LAPS)**.
   - Every car is put back on its grid slot and held for a 4 s countdown.
   - All clients start on the same Photon clock.
   - The room is closed while the race runs.
4. Race:
   - **Round minimap** (top right): the track plus one coloured dot per player. Yours is bigger, with a white ring.
   - **Live standings** (top left): rows slide up and down as positions change, showing lap, gap or finish time.
5. Finish: after 3 laps your results table appears.
   - Columns: POS / PLAYER / TIME / BEST LAP / GAP.
   - It stays live while the others finish.
   - The race closes when everyone has finished, or 60 s after the winner (the rest get DNF).
6. **PLAY AGAIN** (host) starts a new race in the same room. **BACK** leaves to the lobby, where you can create or join another match.

In single player, the race starts automatically, and PLAY AGAIN restarts it from the grid.

## Editing the track
1. Move the control points in `RacingCircuit/TrackLayout/MainNodes/Node_xx` (closed loop). The point's Y value is the elevation.
2. On a `TrackControlPoint` you can set:
   - `width`
   - `runoff`
   - `gravelOutside` (adds a gravel trap on the outside of the bend)
   - `extraBank`
3. Run **Racing Story > Circuit > Rebuild Track From Control Points**.

Everything except `TrackLayout` is regenerated, including:
- road and edge lines, curbs, runoff, barriers, embankments
- gates, grid and sectors
- the racing line, respawns and environment placeholders

## Hierarchy
```
RacingCircuit
├── TrackLayout     (editable control points)
├── Track           TrackSpline + Road, Curbs, Runoff, Barriers, TrackBoundaries (edge lines, ground)
├── Race            RaceManager + StartFinish, Grid_01..06, GridPaint, Checkpoints/CP_01..14,
│                   Sectors/Sector_01..03, Finish
├── AI              RacingLine/Point_001..534
├── Respawn         Respawn_01..24
└── EnvironmentPlaceholders
                    Grandstands, SpectatorAreas, RaceControl, Paddock, ServiceRoads,
                    SafetyAreas, Bridges, TracksideBuildings, AdvertisingZones, MarshalPosts
                    (none of these have colliders)
MiniMap / Leaderboard / RaceResults / RaceHUD   (UI, built in code)
```

## Rules
- **Race:** `RaceManager.totalLaps` (3). The race clock starts at GO. The grid is just behind the line, so lap 1 is already running when you cross it.
- **Checkpoints:** CP_01..CP_14 must be crossed in order and in the racing direction. Skipping one marks the lap INVALID; it is not counted.
- **Sectors:** S1 runs from the line to Sector_02, S2 from Sector_02 to Sector_03, and S3 from Sector_03 back to the line. Best times are tracked.
- **Positions:**
  - Finished cars are ranked by total time.
  - Running cars are ranked by laps plus distance round the lap.
  - DNF cars are ranked last.
- **Respawn:** the R key or the RESPAWN button puts the car on the nearest respawn point behind it.

## Automated test
Run a build with `-circuitTest -circuitLog result.txt`, or tick `runInEditor` on CircuitTestRunner. The test checks:
- the grid
- the countdown hold
- a full 3-lap race (road continuity, all checkpoints, sectors)
- the finish, results table and PLAY AGAIN
- a shortcut attempt
- all 24 respawn points
- the racing line and UI
- console errors
