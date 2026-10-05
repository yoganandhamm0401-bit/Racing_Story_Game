using UnityEngine;

namespace RacingStory.Cars
{
    // Engine sound mounted on Engine_Sound_Point (and exhaust pops on Exhaust_Point).
    // Drop looping clips into idle/low/high and they are cross-faded and pitched by the real
    // engine rpm and load. With no clips assigned, a small procedural V8-style tone is
    // synthesised instead so the car is never silent during development.
    public class CarEngineAudio : MonoBehaviour
    {
        public CarPhysicsController car;
        public Transform engineMount;

        [Header("Loop clips (optional)")]
        public AudioClip idleClip;
        public AudioClip lowClip;      // recorded around 3000 rpm
        public AudioClip highClip;     // recorded around 6500 rpm
        public float lowClipRpm = 3000f;
        public float highClipRpm = 6500f;

        [Header("Mix")]
        [Range(0f, 1f)] public float volume = 0.7f;
        public float minDistance = 4f;
        public float maxDistance = 120f;
        public bool proceduralFallback = true;
        public int cylinders = 8;

        AudioSource idle, low, high, synth;
        ProceduralEngine generator;

        void Start()
        {
            var mount = engineMount != null ? engineMount : transform;
            idle = Make(mount, idleClip, "Engine_Idle");
            low = Make(mount, lowClip, "Engine_Low");
            high = Make(mount, highClip, "Engine_High");
            if (proceduralFallback && idleClip == null && lowClip == null && highClip == null)
            {
                var go = new GameObject("Engine_Synth");
                go.transform.SetParent(mount, false);
                synth = go.AddComponent<AudioSource>();
                Configure(synth);
                generator = go.AddComponent<ProceduralEngine>();
                synth.Play();
            }
        }

        AudioSource Make(Transform mount, AudioClip clip, string name)
        {
            if (clip == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(mount, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            Configure(src);
            src.Play();
            return src;
        }

        void Configure(AudioSource src)
        {
            src.loop = true;
            src.spatialBlend = 1f;
            src.dopplerLevel = 0.3f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.volume = 0f;
        }

        void Update()
        {
            if (car == null) return;
            float rpm = car.EngineRpm;
            float load = Mathf.Lerp(0.55f, 1f, car.ThrottleInput);
            if (idle != null)
            {
                float w = 1f - Mathf.InverseLerp(car.idleRpm, lowClipRpm, rpm);
                idle.volume = w * volume;
                idle.pitch = rpm / Mathf.Max(car.idleRpm, 1f);
            }
            if (low != null)
            {
                float w = Mathf.Min(Mathf.InverseLerp(car.idleRpm, lowClipRpm, rpm),
                                    1f - Mathf.InverseLerp(lowClipRpm, highClipRpm, rpm));
                low.volume = w * volume * load;
                low.pitch = rpm / lowClipRpm;
            }
            if (high != null)
            {
                float w = Mathf.InverseLerp(lowClipRpm, highClipRpm, rpm);
                high.volume = w * volume * load;
                high.pitch = rpm / highClipRpm;
            }
            if (synth != null && generator != null)
            {
                synth.volume = volume * 0.5f;
                generator.frequency = rpm / 60f * cylinders * 0.5f;   // firing frequency
                generator.load = load;
            }
        }
    }
}
