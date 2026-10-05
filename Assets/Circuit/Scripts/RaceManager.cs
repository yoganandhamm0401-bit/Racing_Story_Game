using System;
using System.Collections.Generic;
using RacingStory.Cars;
using UnityEngine;

namespace RacingStory.Circuit
{
    // Race director for the circuit (max 6 cars, 3 laps by default).
    //   Waiting   -> cars drive freely (warm-up / waiting for players)
    //   Countdown -> BeginRaceAt(startTime): every local car is put on its grid slot and held
    //   Racing    -> laps, checkpoints, sectors, live positions
    //   Finished  -> everyone finished, or 'dnfTimeout' seconds after the winner (rest = DNF)
    // Time comes from 'networkClock' when set (multiplayer: PhotonNetwork.Time) so every
    // player's countdown, lap and race times use the same clock.
    public class RaceManager : MonoBehaviour
    {
        public const int MaxPlayers = 6;
        public enum RaceState { Waiting, Countdown, Racing, Finished }
        public static RaceManager Instance { get; private set; }

        [Header("Track")]
        public TrackSpline track;
        public RaceGate startFinish;
        public RaceGate[] checkpoints;
        public RaceGate[] sectorGates;
        public Transform[] grid = new Transform[MaxPlayers];
        public RespawnPoint[] respawnPoints;

        [Header("Race")]
        public int totalLaps = 3;
        [Tooltip("Single player: start a race automatically when the scene loads.")]
        public bool autoStart = true;
        public float countdownSeconds = 4f;
        [Tooltip("Seconds after the winner finishes before unfinished cars are marked DNF.")]
        public float dnfTimeout = 60f;
        public KeyCode respawnKey = KeyCode.R;

        /// Optional shared clock (seconds). Multiplayer sets this to PhotonNetwork.Time.
        public Func<double> networkClock;

        public RaceState State { get; private set; } = RaceState.Waiting;
        /// Increments every race; network state from an older race is ignored.
        public int RaceId { get; private set; }
        public float Clock => (float)(Now() - epoch);
        public float RaceStartClock { get; private set; }
        public float CountdownRemaining => State == RaceState.Countdown ? RaceStartClock - Clock : 0f;
        public int CheckpointCount => checkpoints != null ? checkpoints.Length : 0;
        public float StartFinishDistance => startFinish != null ? startFinish.trackDistance : 0f;
        public IReadOnlyList<RaceParticipant> Participants => participants;
        public RaceParticipant LocalParticipant { get; private set; }
        public float DnfRemaining => firstFinishClock > 0f && State == RaceState.Racing ? Mathf.Max(0f, firstFinishClock + dnfTimeout - Clock) : 0f;

        public event Action<RaceParticipant, float, bool> LapCompleted;
        public event Action<RaceParticipant, int, float> SectorCompleted;
        public event Action<RaceParticipant> ParticipantFinished, LapInvalidated, ParticipantRegistered;
        public event Action RaceStarted, RaceCountdown, RaceFinished;

        readonly List<RaceParticipant> participants = new List<RaceParticipant>();
        double epoch;
        float firstFinishClock;
        float nextRank;

        double Now() => networkClock != null ? networkClock() : Time.timeAsDouble;

        void Awake()
        {
            Instance = this;
            CarPhysicsController.Spawned += OnCarSpawned;
            epoch = Now();
        }

        void OnDestroy()
        {
            CarPhysicsController.Spawned -= OnCarSpawned;
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            foreach (var car in FindObjectsOfType<CarPhysicsController>()) Register(car);
            if (autoStart) BeginRaceAt(Now() + countdownSeconds);
        }

        void OnCarSpawned(CarPhysicsController car) => Register(car);

        public RaceParticipant Register(CarPhysicsController car)
        {
            if (car == null) return null;
            if (car.TryGetComponent<RaceParticipant>(out var existing)) return existing;
            var p = car.gameObject.AddComponent<RaceParticipant>();
            p.Init(this, car, NearestGridSlot(car.transform.position));
            p.displayName = car.gameObject.name;
            participants.Add(p);
            if (State == RaceState.Countdown || State == RaceState.Racing) PrepareForRace(p);
            ParticipantRegistered?.Invoke(p);
            return p;
        }

        int NearestGridSlot(Vector3 pos)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < grid.Length; i++)
            {
                if (grid[i] == null) continue;
                float d = (grid[i].position - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ race lifecycle
        /// Starts a race whose green light is at shared-clock time 'startTime' (seconds).
        public void BeginRaceAt(double startTime) => BeginRaceAt(startTime, RaceId + 1);

        public void BeginRaceAt(double startTime, int raceId)
        {
            RaceId = raceId;
            epoch = startTime - 100.0;                 // keep race-clock floats small and positive
            RaceStartClock = 100f;
            firstFinishClock = 0f;
            State = RaceState.Countdown;
            foreach (var p in participants) if (p != null) PrepareForRace(p);
            RaceCountdown?.Invoke();
        }

        void PrepareForRace(RaceParticipant p)
        {
            p.ResetForRace(RaceStartClock);
            if (!p.IsLocal) return;
            var slot = GridSlot(p.teamIndex);
            if (slot != null) p.Car.ResetMotion(slot.position, slot.eulerAngles.y);
            p.Car.ParkingBrake = Clock < RaceStartClock;
        }

        /// Back to free driving (left the room, waiting for the host).
        public void ResetToWaiting()
        {
            State = RaceState.Waiting;
            firstFinishClock = 0f;
            foreach (var p in participants)
            {
                if (p == null) continue;
                p.StopRace();
                if (p.IsLocal) p.Car.ParkingBrake = false;
            }
        }

        public void EndRaceForAll()
        {
            if (State == RaceState.Finished) return;
            foreach (var p in participants)
                if (p != null && !p.Finished) p.DidNotFinish = true;
            State = RaceState.Finished;
            AssignFinishPositions();
            RaceFinished?.Invoke();
        }

        void Update()
        {
            if (State == RaceState.Countdown && Clock >= RaceStartClock)
            {
                State = RaceState.Racing;
                foreach (var p in participants) if (p != null && p.IsLocal) p.Car.ParkingBrake = false;
                RaceStarted?.Invoke();
            }
            if (State == RaceState.Racing)
            {
                bool all = participants.Count > 0;
                foreach (var p in participants) if (p != null && !p.Finished) { all = false; break; }
                if (all || (firstFinishClock > 0f && Clock > firstFinishClock + dnfTimeout)) EndRaceForAll();
            }

            if (LocalParticipant == null || !LocalParticipant.IsLocal)
            {
                LocalParticipant = null;
                foreach (var p in participants) if (p != null && p.IsLocal) { LocalParticipant = p; break; }
            }
            if (LocalParticipant != null && Input.GetKeyDown(respawnKey)) RespawnParticipant(LocalParticipant);

            if (Time.time >= nextRank)
            {
                nextRank = Time.time + 0.2f;
                Rank();
            }
        }

        void Rank()
        {
            for (int i = participants.Count - 1; i >= 0; i--)
                if (participants[i] == null) participants.RemoveAt(i);
            foreach (var p in participants) p.UpdateProgress(track, StartFinishDistance);
            participants.Sort(Compare);
            for (int i = 0; i < participants.Count; i++) participants[i].Position = i + 1;
        }

        static int Compare(RaceParticipant a, RaceParticipant b)
        {
            if (a.Finished != b.Finished) return a.Finished ? -1 : 1;
            if (a.Finished) return a.TotalRaceTime.CompareTo(b.TotalRaceTime);
            if (a.DidNotFinish != b.DidNotFinish) return a.DidNotFinish ? 1 : -1;
            return b.Progress.CompareTo(a.Progress);
        }

        void AssignFinishPositions()
        {
            Rank();
            int pos = 0;
            foreach (var p in participants) if (p.Finished) p.FinishPosition = ++pos;
        }

        // ------------------------------------------------------------------ events from participants
        internal void NotifyLap(RaceParticipant p, float time, bool best) => LapCompleted?.Invoke(p, time, best);
        internal void NotifySector(RaceParticipant p, int sector, float time) => SectorCompleted?.Invoke(p, sector, time);
        internal void NotifyLapInvalid(RaceParticipant p) => LapInvalidated?.Invoke(p);

        internal void NotifyFinished(RaceParticipant p)
        {
            if (firstFinishClock <= 0f) firstFinishClock = Clock;
            AssignFinishPositions();
            ParticipantFinished?.Invoke(p);
        }

        // ------------------------------------------------------------------ respawn
        public void RespawnParticipant(RaceParticipant p)
        {
            if (p == null || p.Car == null || respawnPoints == null || respawnPoints.Length == 0 || track == null) return;
            if (State == RaceState.Countdown) return;
            int idx = track.NearestIndex(p.Car.transform.position, p.TrackIndex);
            float d = track.DistanceAt(idx);
            RespawnPoint best = null;
            float bestBack = float.MaxValue;
            foreach (var r in respawnPoints)
            {
                if (r == null) continue;
                float back = d - r.trackDistance;
                if (track.closed) { back %= track.length; if (back < 0f) back += track.length; }
                if (back >= 0f && back < bestBack) { bestBack = back; best = r; }
            }
            if (best == null) return;
            p.Car.ResetMotion(best.transform.position, best.transform.eulerAngles.y);
            p.Message("RESPAWNED");
        }

        public Transform GridSlot(int slot) => grid != null && slot >= 0 && slot < grid.Length ? grid[slot] : null;

        public static string FormatTime(float t)
        {
            if (t <= 0f) return "--:--.---";
            int m = (int)(t / 60f);
            float s = t - m * 60f;
            return $"{m:00}:{s:00.000}";
        }
    }
}
