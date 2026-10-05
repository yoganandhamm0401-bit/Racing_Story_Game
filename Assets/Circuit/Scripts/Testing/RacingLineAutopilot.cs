using RacingStory.Cars;
using UnityEngine;

namespace RacingStory.Circuit
{
    // Minimal path-following driver used by the automated circuit tests (and a starting point
    // for future AI). Pure-pursuit steering + speed targets with a braking look-ahead.
    // Drives through CarPhysicsController's external input, so it uses the real car physics.
    public class RacingLineAutopilot : MonoBehaviour
    {
        public CarPhysicsController car;
        public float speedFactor = 0.9f;        // fraction of the line's target speed
        public float brakeDecel = 7.5f;         // m/s^2 assumed when planning braking
        public bool active = true;

        Vector3[] path;
        float[] speeds;                          // m/s
        bool closed;
        int hint;
        public int PathIndex => hint;
        public int PathCount => path != null ? path.Length : 0;

        public void SetPath(Vector3[] points, float[] targetSpeeds, bool loop, int startHint = -1)
        {
            path = points;
            speeds = targetSpeeds;
            closed = loop;
            hint = startHint >= 0 ? startHint : Nearest(car.transform.position, -1);
        }

        public static RacingLineAutopilot FromRacingLine(CarPhysicsController car, RacingLine line, float factor)
        {
            var ap = car.GetComponent<RacingLineAutopilot>();
            if (ap == null) ap = car.gameObject.AddComponent<RacingLineAutopilot>();
            ap.car = car;
            ap.speedFactor = factor;
            var pts = new Vector3[line.Count];
            var spd = new float[line.Count];
            for (int i = 0; i < line.Count; i++) { pts[i] = line[i].transform.position; spd[i] = line[i].targetSpeedKmh / 3.6f; }
            ap.SetPath(pts, spd, true);
            return ap;
        }

        int Wrap(int i) => closed ? ((i % path.Length) + path.Length) % path.Length : Mathf.Clamp(i, 0, path.Length - 1);

        int Nearest(Vector3 p, int around)
        {
            int best = 0; float bd = float.MaxValue;
            int a = around < 0 ? 0 : around - 15, b = around < 0 ? path.Length - 1 : around + 30;
            for (int k = a; k <= b; k++)
            {
                int i = Wrap(k);
                float d = (path[i] - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        public bool AtEnd => !closed && path != null && hint >= path.Length - 2;

        void FixedUpdate()
        {
            if (!active || car == null || path == null) return;
            car.useExternalInput = true;
            var race = RaceManager.Instance;                       // never jump the start
            if (race == null || race.State != RaceManager.RaceState.Countdown) car.ParkingBrake = false;
            Vector3 pos = car.transform.position;
            hint = Nearest(pos, hint);
            float v = Mathf.Max(0f, car.ForwardSpeed);

            // steering: pure pursuit towards a look-ahead point
            float look = Mathf.Clamp(5f + v * 0.45f, 7f, 38f);
            int ti = hint; float acc = 0f;
            while (acc < look)
            {
                int nx = Wrap(ti + 1);
                if (nx == ti) break;
                acc += (path[nx] - path[ti]).magnitude;
                ti = nx;
            }
            Vector3 local = car.transform.InverseTransformPoint(path[ti]);
            float alpha = Mathf.Atan2(local.x, Mathf.Max(local.z, 0.1f));
            float delta = Mathf.Atan(2f * car.wheelbase * Mathf.Sin(alpha) / Mathf.Max(look, 1f)) * Mathf.Rad2Deg;
            float limit = car.maxSteerAngle * car.steerLimitBySpeed.Evaluate(car.SpeedKmh);
            car.externalSteer = Mathf.Clamp(delta / Mathf.Max(limit, 0.5f), -1f, 1f);

            // speed: lowest target we can still brake for within the stopping distance
            float target = speeds[hint] * speedFactor;
            float horizon = v * v / (2f * brakeDecel) + 15f;
            acc = 0f;
            int k = hint;
            while (acc < horizon)
            {
                int nx = Wrap(k + 1);
                if (nx == k) { target = Mathf.Min(target, 0f + speeds[k] * speedFactor); break; }
                acc += (path[nx] - path[k]).magnitude;
                k = nx;
                float reach = Mathf.Sqrt(Mathf.Pow(speeds[k] * speedFactor, 2f) + 2f * brakeDecel * acc);
                target = Mathf.Min(target, reach);
            }
            if (v > target + 0.8f) { car.externalThrottle = 0f; car.externalBrake = Mathf.Clamp01((v - target) / 6f); }
            else { car.externalBrake = 0f; car.externalThrottle = Mathf.Clamp01((target - v) / 3f + 0.25f); }
            car.externalHandbrake = false;
        }

        public void Stop()
        {
            active = false;
            if (car == null) return;
            car.externalThrottle = 0f;
            car.externalSteer = 0f;
            car.externalBrake = 0f;
            car.ParkingBrake = true;
        }
    }
}
