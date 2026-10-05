using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RacingStory.Cars;
using UnityEngine;

namespace RacingStory.Circuit
{
    // Automated play-mode test of the whole circuit. Does nothing unless the player is started
    // with  -circuitTest  (optional  -circuitLog <file>), or 'runInEditor' is ticked.
    //   1. 6-car grid: spawn, settle, no overlap / collision, all on the road
    //   2. full 3-lap race: countdown hold on the grid, GO, racing line with the real car,
    //      road continuity (no falling, no jumps, no sinking), checkpoints in order, sectors,
    //      finish P1, race Finished, results table shown, PLAY AGAIN restarts on the grid
    //   3. shortcut: skip checkpoints -> lap must be INVALID and not counted
    //   4. every respawn point: car lands on the road, upright, still
    //   5. racing line inside the road; minimap / standings present; console errors
    public class CircuitAutoTest : MonoBehaviour
    {
        public GameObject carPrefab;
        public CarPhysicsController sceneCar;
        public bool runInEditor;

        readonly StringBuilder log = new StringBuilder();
        readonly List<string> failures = new List<string>();
        string logPath = "circuit_test.txt";
        int consoleErrors;
        RaceManager race;
        TrackSpline track;

        void Awake()
        {
            var args = System.Environment.GetCommandLineArgs();
            bool on = runInEditor || args.Contains("-circuitTest");
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-circuitLog") logPath = args[i + 1];
            if (!on) { enabled = false; return; }
            race = FindObjectOfType<RaceManager>();
            race.autoStart = false;             // the race test starts it after the grid test
            Application.logMessageReceived += OnLog;
            Time.captureFramerate = 50;         // fixed 1/50 s per frame: deterministic, as fast as the CPU allows
            Application.targetFrameRate = -1;
        }

        void OnLog(string msg, string stack, LogType type)
        {
            if ((type == LogType.Error || type == LogType.Exception) && !msg.Contains("not supported on this GPU"))
            {
                consoleErrors++;
                if (consoleErrors <= 10) Log("CONSOLE " + type + ": " + msg);
            }
        }

        void Log(string s)
        {
            log.AppendLine(s);
            System.IO.File.WriteAllText(logPath, log.ToString());
        }

        void Check(bool ok, string what)
        {
            Log((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures.Add(what);
        }

        IEnumerator Start()
        {
            track = race.track;
            Log($"CIRCUIT TEST  length {track.length / 1000f:0.000} km, checkpoints {race.CheckpointCount}, grid {race.grid.Length}, laps {race.totalLaps}, respawns {race.respawnPoints.Length}");
            yield return null;
            yield return GridTest();
            yield return RaceTest();
            yield return ShortcutTest();
            yield return RespawnTest();
            yield return ReenableTest();
            RacingLineTest();
            Check(FindObjectOfType<MiniMapUI>() != null && FindObjectOfType<LeaderboardUI>() != null && FindObjectOfType<RaceResultsUI>() != null,
                  "minimap, standings and results UI present in the scene");
            Check(consoleErrors == 0, $"console errors/exceptions during the test: {consoleErrors}");
            Log(failures.Count == 0 ? "RESULT PASS" : "RESULT FAIL (" + failures.Count + "): " + string.Join("; ", failures));
            Application.logMessageReceived -= OnLog;
            yield return null;
            if (!Application.isEditor) Application.Quit();
        }

        // ------------------------------------------------------------------ helpers
        static int GroundedWheels(CarPhysicsController c)
        {
            int n = 0;
            foreach (var w in c.wheels) if (w.collider != null && w.collider.isGrounded) n++;
            return n;
        }

        static bool OnRoad(CarPhysicsController c)
        {
            foreach (var w in c.wheels)
                if (w.collider != null && w.collider.GetGroundHit(out var h) && h.collider != null &&
                    h.collider.name.StartsWith("Road_"))
                    return true;
            return false;
        }

        IEnumerator Wait(float seconds)
        {
            int frames = Mathf.CeilToInt(seconds * 50f);
            for (int i = 0; i < frames; i++) yield return null;
        }

        // ------------------------------------------------------------------ 1. grid
        IEnumerator GridTest()
        {
            // park the scene car out of the way (cars are never disabled in real play)
            var away = race.respawnPoints[race.respawnPoints.Length / 2];
            sceneCar.ResetMotion(away.transform.position, away.transform.eulerAngles.y);
            sceneCar.ParkingBrake = true;
            var cars = new List<CarPhysicsController>();
            int impacts = 0;
            for (int k = 0; k < race.grid.Length; k++)
            {
                var g = race.grid[k];
                var go = Instantiate(carPrefab, g.position, g.rotation);
                go.name = $"GridCar_{k + 1}";
                var c = go.GetComponent<CarPhysicsController>();
                c.ParkingBrake = true;
                c.Impact += _ => impacts++;
                cars.Add(c);
            }
            yield return Wait(3f);
            float minGap = float.MaxValue;
            for (int a = 0; a < cars.Count; a++)
                for (int b = a + 1; b < cars.Count; b++)
                    minGap = Mathf.Min(minGap, Vector3.Distance(cars[a].transform.position, cars[b].transform.position));
            for (int k = 0; k < cars.Count; k++)
            {
                var c = cars[k];
                var p = c.GetComponent<RaceParticipant>();
                float drift = Vector3.Distance(c.transform.position, race.grid[k].position);
                Check(c.transform.up.y > 0.99f && GroundedWheels(c) == 4 && OnRoad(c) && drift < 0.6f,
                      $"Grid_{k + 1:00}: upright {c.transform.up.y:0.000}, wheels {GroundedWheels(c)}/4, on road {OnRoad(c)}, moved {drift:0.00} m");
                Check(p != null && p.teamIndex == k, $"Grid_{k + 1:00} -> team {(p != null ? p.teamIndex + 1 : -1)} (expected {k + 1})");
            }
            Check(minGap > 6f, $"grid spacing: closest cars {minGap:0.0} m apart");
            Check(impacts == 0, $"no collisions while spawning 6 cars (impacts {impacts})");
            foreach (var c in cars) Destroy(c.gameObject);
            yield return null;
            sceneCar.ResetMotion(race.grid[0].position, race.grid[0].eulerAngles.y);
            yield return Wait(1f);
        }

        // ------------------------------------------------------------------ 2. 3-lap race
        IEnumerator RaceTest()
        {
            var car = sceneCar;
            var p = car.GetComponent<RaceParticipant>();
            var line = FindObjectOfType<RacingLine>();
            var results = FindObjectOfType<RaceResultsUI>();
            var flow = FindObjectOfType<SinglePlayerRaceFlow>();
            race.totalLaps = 3;
            race.BeginRaceAt(Time.timeAsDouble + race.countdownSeconds);
            yield return Wait(1f);
            Vector3 held = car.transform.position;
            float gridGap = Vector3.Distance(held, race.grid[p.teamIndex].position);
            Check(race.State == RaceManager.RaceState.Countdown && gridGap < 0.8f, $"countdown: state {race.State}, car on its grid slot ({gridGap:0.00} m)");
            var ap = RacingLineAutopilot.FromRacingLine(car, line, 0.86f);
            yield return Wait(race.countdownSeconds - 1.6f);
            Check(car.SpeedKmh < 1f && Vector3.Distance(held, car.transform.position) < 0.3f, $"car held on the grid during the countdown ({car.SpeedKmh:0.0} km/h)");
            float tGo = Time.time;
            while (race.State == RaceManager.RaceState.Countdown && Time.time - tGo < 5f) yield return null;
            Check(race.State == RaceManager.RaceState.Racing, $"GO: race state {race.State}");
            var gates = new List<string>();
            int laps = 0, sectors = 0, invalid = 0;
            float lastLap = 0f;
            System.Action<RaceParticipant, float, bool> onLap = (q, t, b) => { if (q == p) { laps++; lastLap = t; } };
            System.Action<RaceParticipant, int, float> onSector = (q, s, t) => { if (q == p) { sectors++; Log($"   sector {s + 1}: {t:0.000}s"); } };
            System.Action<RaceParticipant> onInvalid = q => { if (q == p) invalid++; };
            race.LapCompleted += onLap; race.SectorCompleted += onSector; race.LapInvalidated += onInvalid;

            float maxAir = 0f, air = 0f, maxVy = 0f, minClear = float.MaxValue, maxClear = float.MinValue;
            float maxSlipAngle = 0f, topSpeed = 0f;
            int lapsLogged = 0;
            int offRoadFrames = 0, frames = 0, lastNext = -1, hint = -1;
            bool fell = false;
            float timeout = 900f, t0 = Time.time;
            while (!p.Finished && Time.time - t0 < timeout)
            {
                yield return null;
                frames++;
                if (p.NextCheckpoint != lastNext)
                {
                    if (p.NextCheckpoint > 0)
                    {
                        gates.Add($"CP{p.NextCheckpoint:00}");
                        if (laps == 0) Log($"   lap1 CP{p.NextCheckpoint:00} at {p.CurrentLapTime:0.0}s  {car.SpeedKmh:0} km/h  gear {car.Gear}");
                    }
                    lastNext = p.NextCheckpoint;
                }
                int g = GroundedWheels(car);
                air = g == 0 ? air + Time.deltaTime : 0f;
                maxAir = Mathf.Max(maxAir, air);
                maxVy = Mathf.Max(maxVy, Mathf.Abs(car.Body.velocity.y));
                hint = track.NearestIndex(car.transform.position, hint);
                Vector3 road = track.positions[hint];
                float lat = track.LateralOffset(car.transform.position, hint);
                float roadY = road.y + track.rights[hint].y * lat;
                float clear = car.transform.position.y - roadY;
                minClear = Mathf.Min(minClear, clear); maxClear = Mathf.Max(maxClear, clear);
                if (Mathf.Abs(lat) > track.widths[hint] * 0.5f + 0.5f) offRoadFrames++;
                if (clear < -2f) { fell = true; break; }
                if (laps == 0 && frames % 100 == 0 && Time.time - t0 < 60f)
                    Log($"   t={Time.time - t0:0}s speed {car.SpeedKmh:0} gear {car.Gear} rpm {car.EngineRpm:0} thr {car.ThrottleInput:0.00} brk {car.BrakeInput:0.00} park {car.ParkingBrake} limit {car.SpeedLimitKmh:0} ext {car.useExternalInput} lapStarted {p.LapStarted} pos ({car.transform.position.x:0},{car.transform.position.z:0})");
                if (p.LapStarted) { maxSlipAngle = Mathf.Max(maxSlipAngle, Mathf.Abs(car.SlipAngleDeg)); topSpeed = Mathf.Max(topSpeed, car.SpeedKmh); }
                if (laps > lapsLogged)
                {
                    lapsLogged = laps;
                    Log($"   lap {laps}: {RaceManager.FormatTime(lastLap)}  top {topSpeed:0} km/h  max slip {maxSlipAngle:0} deg");
                    maxSlipAngle = 0f; topSpeed = 0f;
                }
            }
            race.LapCompleted -= onLap; race.SectorCompleted -= onSector; race.LapInvalidated -= onInvalid;
            Log($"   checkpoints in order (last lap): {string.Join(" ", gates.Skip(Mathf.Max(0, gates.Count - race.CheckpointCount)))}");
            Check(!fell, "car never fell through / off the road");
            Check(laps == 3 && p.LapsCompleted == 3, $"completed {laps} laps (last {RaceManager.FormatTime(lastLap)}, best {RaceManager.FormatTime(p.BestLapTime)})");
            Check(invalid == 0, $"no invalid laps when driving the full circuit ({invalid})");
            Check(sectors >= 9, $"sector splits recorded: {sectors} (3 per lap)");
            Check(p.LastSectorTimes.All(s => s > 0f), $"all three sector times set: {string.Join(" / ", p.LastSectorTimes.Select(s => s.ToString("0.000")))}");
            Check(maxAir < 0.35f, $"no jumps / airborne sections (longest all-wheels-off {maxAir:0.00}s)");
            Check(minClear > -0.3f && maxClear < 1.2f, $"no sinking or floating (car root {minClear:0.00}..{maxClear:0.00} m from road surface)");
            Check(maxVy < 6f, $"no harsh bumps (max vertical speed {maxVy:0.0} m/s)");
            Check(offRoadFrames < frames * 0.02f, $"stayed on the road ({offRoadFrames}/{frames} frames off the tarmac)");
            Check(p.Finished && p.FinishPosition == 1 && p.TotalRaceTime > 0f, $"race finished: P{p.FinishPosition} in {RaceManager.FormatTime(p.TotalRaceTime)}");
            yield return Wait(1f);
            Check(race.State == RaceManager.RaceState.Finished, $"race closed after the last driver finished (state {race.State})");
            Check(results != null && results.IsVisible, "results table shown at the end of the race");

            // PLAY AGAIN -> new countdown on the grid, results hidden; long race for the next tests
            Check(flow != null, "single-player play-again flow present");
            if (flow != null) flow.PlayAgain();
            race.totalLaps = 20;
            yield return Wait(0.5f);
            bool hidden = results != null && !results.IsVisible;
            float back = Vector3.Distance(car.transform.position, race.grid[p.teamIndex].position);
            Check(race.State == RaceManager.RaceState.Countdown && p.LapsCompleted == 0 && !p.Finished && hidden && back < 0.8f,
                  $"PLAY AGAIN: state {race.State}, laps {p.LapsCompleted}, results hidden {hidden}, {back:0.00} m from the grid slot");
            ap.SetPath(GetPath(out var spd), spd, true);
            ap.active = true;
            t0 = Time.time;
            while (race.State != RaceManager.RaceState.Racing && Time.time - t0 < 10f) yield return null;
        }

        // ------------------------------------------------------------------ 3. shortcut
        IEnumerator ShortcutTest()
        {
            var car = sceneCar;
            var p = car.GetComponent<RaceParticipant>();
            var ap = car.GetComponent<RacingLineAutopilot>();
            int lapsBefore = p.LapsCompleted, invalid = 0;
            System.Action<RaceParticipant> onInvalid = q => { if (q == p) invalid++; };
            race.LapInvalidated += onInvalid;
            // wait until CP_01 is passed, then "cut" straight to the middle of CP_03 -> CP_04
            float t0 = Time.time;
            while (p.NextCheckpoint < 1 && Time.time - t0 < 120f) yield return null;
            var cp3 = race.checkpoints[2].trackDistance; var cp4 = race.checkpoints[3].trackDistance;
            float mid = cp3 + track.DeltaDistance(cp3, cp4) * 0.5f;
            int idx = track.Wrap(Mathf.RoundToInt(mid / track.sampleSpacing));
            Vector3 f = track.tangents[idx];
            car.ResetMotion(track.positions[idx] + Vector3.up * 0.15f, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg);
            ap.SetPath(GetPath(out var spd), spd, true);
            bool flagged = false;
            t0 = Time.time;
            while (invalid == 0 && Time.time - t0 < 400f) { if (!p.LapValid) flagged = true; yield return null; }
            race.LapInvalidated -= onInvalid;
            Check(flagged, "shortcut detected immediately (lap marked invalid at the next checkpoint)");
            Check(invalid == 1 && p.LapsCompleted == lapsBefore, $"shortcut lap rejected at the line (laps {lapsBefore} -> {p.LapsCompleted}, invalid events {invalid})");
        }

        Vector3[] GetPath(out float[] speeds)
        {
            var line = FindObjectOfType<RacingLine>();
            var pts = new Vector3[line.Count];
            speeds = new float[line.Count];
            for (int i = 0; i < line.Count; i++) { pts[i] = line[i].transform.position; speeds[i] = line[i].targetSpeedKmh / 3.6f; }
            return pts;
        }

        // ------------------------------------------------------------------ 4. respawns
        IEnumerator RespawnTest()
        {
            var car = sceneCar;
            var ap = car.GetComponent<RacingLineAutopilot>();
            if (ap != null) ap.Stop();
            yield return Wait(1f);
            int ok = 0;
            foreach (var r in race.respawnPoints)
            {
                car.ResetMotion(r.transform.position, r.transform.eulerAngles.y);
                yield return Wait(1.5f);
                int idx = track.NearestIndex(car.transform.position);
                float lat = Mathf.Abs(track.LateralOffset(car.transform.position, idx));
                bool good = GroundedWheels(car) == 4 && car.transform.up.y > 0.97f && lat < track.widths[idx] * 0.5f && car.SpeedKmh < 3f
                            && Vector3.Dot(car.transform.forward, track.tangents[idx]) > 0.95f;
                if (good) ok++; else Log($"   {r.name}: wheels {GroundedWheels(car)}, up {car.transform.up.y:0.00}, lateral {lat:0.0}, speed {car.SpeedKmh:0.0}");
            }
            Check(ok == race.respawnPoints.Length, $"respawn points safe: {ok}/{race.respawnPoints.Length}");
            // respawn API puts the car on the last point behind it
            var p = car.GetComponent<RaceParticipant>();
            car.ResetMotion(race.respawnPoints[5].transform.position + race.respawnPoints[5].transform.forward * 80f, race.respawnPoints[5].transform.eulerAngles.y);
            yield return Wait(0.5f);
            race.RespawnParticipant(p);
            yield return Wait(0.5f);
            Check(Vector3.Distance(car.transform.position, race.respawnPoints[5].transform.position) < 2f, "RespawnParticipant() uses the nearest point behind the car");
        }

        // ------------------------------------------------------------------ disable / enable
        IEnumerator ReenableTest()
        {
            var car = sceneCar;
            var r = race.respawnPoints[0];
            car.ResetMotion(r.transform.position, r.transform.eulerAngles.y);
            car.gameObject.SetActive(false);
            yield return null;
            car.gameObject.SetActive(true);
            car.ResetMotion(r.transform.position, r.transform.eulerAngles.y);
            car.ParkingBrake = false;
            car.useExternalInput = true;
            car.externalSteer = 0f; car.externalBrake = 0f; car.externalThrottle = 1f;
            yield return Wait(5f);
            Check(car.SpeedKmh > 90f && car.Gear >= 2, $"car drives normally after being disabled/re-enabled ({car.SpeedKmh:0} km/h, gear {car.Gear} after 5 s)");
            car.externalThrottle = 0f;
            car.ParkingBrake = true;
        }

        // ------------------------------------------------------------------ 5. racing line
        void RacingLineTest()
        {
            var line = FindObjectOfType<RacingLine>();
            int outside = 0, hint = -1;
            float lastD = -1f; int order = 0;
            var phases = new Dictionary<RacingLinePoint.Phase, int>();
            for (int i = 0; i < line.Count; i++)
            {
                var pt = line[i];
                hint = track.NearestIndex(pt.transform.position, hint);
                if (Mathf.Abs(track.LateralOffset(pt.transform.position, hint)) > track.widths[hint] * 0.5f) outside++;
                if (lastD >= 0f && track.DeltaDistance(lastD, pt.trackDistance) <= 0f) order++;
                lastD = pt.trackDistance;
                phases[pt.phase] = phases.TryGetValue(pt.phase, out var c) ? c + 1 : 1;
            }
            Check(outside == 0, $"racing line inside the road ({line.Count} points, {outside} outside)");
            Check(order == 0, $"racing line points ordered around the lap ({order} out of order)");
            Log("   phases: " + string.Join(", ", phases.Select(kv => kv.Key + " " + kv.Value)));
        }
    }
}
