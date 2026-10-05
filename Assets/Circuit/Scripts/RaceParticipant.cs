using System.Collections.Generic;
using RacingStory.Cars;
using UnityEngine;

namespace RacingStory.Circuit
{
    // Race state of one car (added automatically by RaceManager to every CarPhysicsController).
    //
    //  * The race starts for everyone at the same moment (RaceManager.BeginRace). Cars start on
    //    the grid just behind the line; that first crossing only "arms" the lap counter.
    //  * Checkpoints CP_01..CP_n must be crossed in order, in the racing direction. Skipping one
    //    (shortcut) makes the lap INVALID: it is not counted.
    //  * Crossing start/finish with every checkpoint done completes a lap; after RaceManager.totalLaps
    //    laps the car has finished.
    //  * Only the car's owner runs this logic. Other players' cars (multiplayer) receive laps /
    //    checkpoints / finish from their owner through ApplyNetworkState, so every screen agrees.
    public class RaceParticipant : MonoBehaviour
    {
        public const int MaxSectors = 3;

        [Tooltip("Player slot 0-5 = grid slot the car spawned on (colour, grid box).")]
        public int teamIndex;
        public string displayName = "Player";

        public int LapsCompleted { get; private set; }
        public int NextCheckpoint { get; private set; }
        public bool InRace { get; private set; }            // race running for this car
        public bool LapStarted => InRace;
        public bool LapValid { get; private set; } = true;
        public bool Finished { get; private set; }
        public bool DidNotFinish { get; internal set; }
        public int FinishPosition { get; internal set; }
        public int Position { get; internal set; } = 1;
        public float CurrentLapTime => InRace && !Finished ? Mathf.Max(0f, Clock - lapStart) : 0f;
        public float RaceTime => Finished ? TotalRaceTime : InRace ? Mathf.Max(0f, Clock - raceStart) : 0f;
        public float LastLapTime { get; private set; }
        public float BestLapTime { get; private set; }
        public int CurrentSector { get; private set; }
        public float[] SectorTimes { get; } = new float[MaxSectors];
        public float[] LastSectorTimes { get; } = new float[MaxSectors];
        public float[] BestSectorTimes { get; } = new float[MaxSectors];
        public float TotalRaceTime { get; private set; }
        public float Progress { get; private set; }
        public bool WrongWay { get; private set; }
        public int InvalidLaps { get; private set; }
        public string LastMessage { get; private set; } = "";
        public float LastMessageTime { get; private set; } = -99f;

        public CarPhysicsController Car { get; private set; }
        public bool IsLocal => Car != null && !Car.IsRemote;
        public int TrackIndex => trackHint;

        RaceManager race;
        float lapStart, sectorStart, raceStart;
        bool armed;                     // crossed the line once since the start
        int trackHint = -1;
        static readonly Dictionary<Collider, TrackSurface> SurfaceCache = new Dictionary<Collider, TrackSurface>();

        float Clock => race != null ? race.Clock : Time.time;

        public void Init(RaceManager manager, CarPhysicsController car, int team)
        {
            race = manager;
            Car = car;
            teamIndex = team;
        }

        // ------------------------------------------------------------------ race lifecycle
        /// Resets everything for a new race starting at race-clock time 'start'.
        public void ResetForRace(float start)
        {
            LapsCompleted = 0;
            NextCheckpoint = 0;
            LapValid = true;
            Finished = false;
            DidNotFinish = false;
            FinishPosition = 0;
            LastLapTime = BestLapTime = TotalRaceTime = 0f;
            InvalidLaps = 0;
            CurrentSector = 0;
            for (int i = 0; i < MaxSectors; i++) SectorTimes[i] = LastSectorTimes[i] = BestSectorTimes[i] = 0f;
            raceStart = lapStart = sectorStart = start;
            armed = false;
            InRace = true;
        }

        public void StopRace() => InRace = false;

        // ------------------------------------------------------------------ gates
        bool MovingWith(Transform gate)
        {
            Vector3 heading = Car.transform.forward * Mathf.Sign(Car.ForwardSpeed == 0f ? 1f : Car.ForwardSpeed);
            return Vector3.Dot(heading, gate.forward) > 0.2f;
        }

        public void OnGate(RaceGate gate)
        {
            if (race == null || !IsLocal || !InRace || Finished) return;
            if (Clock < raceStart) return;                       // still in the countdown
            if (!MovingWith(gate.transform)) return;
            int cpCount = race.CheckpointCount;
            switch (gate.type)
            {
                case RaceGate.GateType.StartFinish:
                    if (!armed)
                    {
                        // grid -> line: lap 1 is already running since the start signal
                        armed = true;
                        return;
                    }
                    if (NextCheckpoint == 0) return;              // same crossing, another collider
                    if (NextCheckpoint >= cpCount && LapValid) CompleteLap();
                    else
                    {
                        InvalidLaps++;
                        Message("LAP NOT COUNTED - checkpoint missed");
                        race.NotifyLapInvalid(this);
                        BeginLap();
                    }
                    break;

                case RaceGate.GateType.Checkpoint:
                    if (!armed) armed = true;                     // (respawned past the line)
                    if (gate.index == NextCheckpoint) NextCheckpoint++;
                    else if (gate.index > NextCheckpoint)
                    {
                        if (LapValid) Message($"SHORTCUT - checkpoint {NextCheckpoint + 1} missed");
                        LapValid = false;
                        NextCheckpoint = gate.index + 1;
                    }
                    break;

                case RaceGate.GateType.Sector:
                    int sector = gate.index - 1;
                    if (sector == CurrentSector + 1 && NextCheckpoint >= gate.requiredCheckpoints) SplitSector();
                    break;
            }
        }

        void BeginLap()
        {
            lapStart = Clock;
            sectorStart = Clock;
            CurrentSector = 0;
            NextCheckpoint = 0;
            LapValid = true;
            for (int i = 0; i < MaxSectors; i++) SectorTimes[i] = 0f;
        }

        void SplitSector()
        {
            float t = Clock - sectorStart;
            SectorTimes[CurrentSector] = t;
            if (LapValid && (BestSectorTimes[CurrentSector] <= 0f || t < BestSectorTimes[CurrentSector]))
                BestSectorTimes[CurrentSector] = t;
            race.NotifySector(this, CurrentSector, t);
            sectorStart = Clock;
            CurrentSector = Mathf.Min(CurrentSector + 1, MaxSectors - 1);
        }

        void CompleteLap()
        {
            if (CurrentSector == MaxSectors - 1) SplitSector();
            float lap = Clock - lapStart;
            LastLapTime = lap;
            for (int i = 0; i < MaxSectors; i++) LastSectorTimes[i] = SectorTimes[i];
            bool best = BestLapTime <= 0f || lap < BestLapTime;
            if (best) BestLapTime = lap;
            LapsCompleted++;
            race.NotifyLap(this, lap, best);
            if (LapsCompleted >= race.totalLaps)
            {
                Finished = true;
                TotalRaceTime = Clock - raceStart;
                race.NotifyFinished(this);
                Message("FINISHED!");
                return;
            }
            Message(LapsCompleted + 1 == race.totalLaps ? "FINAL LAP" : $"LAP {LapsCompleted + 1}");
            BeginLap();
        }

        /// Multiplayer: race state of another player's car, sent by its owner.
        public void ApplyNetworkState(int raceId, bool inRace, int laps, int nextCp, bool lapValid, bool finished,
                                      float totalTime, float bestLap, float lastLap)
        {
            if (race == null || raceId != race.RaceId) return;      // state from an older race
            InRace = inRace;
            LapsCompleted = laps;
            NextCheckpoint = nextCp;
            LapValid = lapValid;
            BestLapTime = bestLap;
            LastLapTime = lastLap;
            if (finished && !Finished)
            {
                Finished = true;
                TotalRaceTime = totalTime;
                race?.NotifyFinished(this);
            }
            else if (!finished) Finished = false;
        }

        // ------------------------------------------------------------------ per-frame
        void FixedUpdate()
        {
            if (Car == null || !IsLocal) return;
            ApplySurfaceDrag();
        }

        void ApplySurfaceDrag()
        {
            float drag = 0f;
            foreach (var w in Car.wheels)
            {
                if (w.collider == null || !w.collider.GetGroundHit(out var hit) || hit.collider == null) continue;
                if (!SurfaceCache.TryGetValue(hit.collider, out var s))
                {
                    hit.collider.TryGetComponent(out s);
                    SurfaceCache[hit.collider] = s;
                }
                if (s != null) drag += s.dragPerWheel;
            }
            if (drag > 0f)
            {
                var rb = Car.Body;
                Vector3 v = rb.velocity;
                v.y = 0f;
                rb.AddForce(-v * drag, ForceMode.Acceleration);
            }
        }

        /// Track position / race progress (RaceManager calls this a few times per second).
        public void UpdateProgress(TrackSpline track, float startFinishDistance)
        {
            if (Car == null || track == null || track.Count == 0) return;
            trackHint = track.NearestIndex(Car.transform.position, trackHint);
            float rel = track.DeltaDistance(startFinishDistance, track.DistanceAt(trackHint));
            if (NextCheckpoint > 0 && rel < 0f) rel += track.length;
            if (NextCheckpoint == 0 && rel > track.length * 0.25f) rel -= track.length;   // still before the line
            Progress = LapsCompleted * track.length + rel;
            if (Finished) Progress = 1e7f - TotalRaceTime;

            Vector3 heading = Car.transform.forward * Mathf.Sign(Car.ForwardSpeed);
            WrongWay = Car.SpeedKmh > 15f && Vector3.Dot(heading, track.tangents[trackHint]) < -0.5f;
        }

        public void Respawn() => race?.RespawnParticipant(this);

        public void Message(string text)
        {
            LastMessage = text;
            LastMessageTime = Time.time;
        }
    }
}
