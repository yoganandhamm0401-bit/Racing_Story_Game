using UnityEngine;

namespace RacingStory.Cars
{
    // Minimal engine tone: firing-frequency pulse train + harmonics + a little noise.
    public class ProceduralEngine : MonoBehaviour
    {
        public float frequency = 60f;
        public float load = 0.5f;
        double phase;
        int sampleRate;
        System.Random rng = new System.Random(3);
        float freqSmoothed = 60f, loadSmoothed = 0.5f;

        void Awake() => sampleRate = AudioSettings.outputSampleRate;

        void OnAudioFilterRead(float[] data, int channels)
        {
            float f = frequency, l = load;
            for (int i = 0; i < data.Length; i += channels)
            {
                freqSmoothed += (f - freqSmoothed) * 0.001f;
                loadSmoothed += (l - loadSmoothed) * 0.001f;
                phase += freqSmoothed / sampleRate;
                if (phase > 1.0) phase -= 1.0;
                float p = (float)phase;
                float pulse = Mathf.Exp(-p * 9f) * 2f - 0.4f;                 // combustion pulse
                float body = Mathf.Sin(p * 2f * Mathf.PI) * 0.5f + Mathf.Sin(p * 4f * Mathf.PI) * 0.25f;
                float noise = ((float)rng.NextDouble() * 2f - 1f) * 0.08f * loadSmoothed;
                float s = (pulse * 0.35f * loadSmoothed + body * 0.4f + noise) * 0.4f;
                for (int c = 0; c < channels; c++) data[i + c] = s;
            }
        }
    }
}
