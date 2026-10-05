using System.Collections.Generic;
using UnityEngine;

namespace RacingStory.Cars
{
    // Brake, reverse, indicator, tail and head lights.
    // Each light group owns a per-car instance of its emissive material, swapped into every
    // renderer (all LODs) that used the shared asset - so switching a light is one material
    // property write and the merged LOD1/LOD2 meshes light up together with LOD0.
    public class CarLights : MonoBehaviour
    {
        public enum Indicator { Off, Left, Right, Hazard }

        public CarPhysicsController car;

        [Header("Shared material assets (swapped for per-car instances)")]
        public Material brakeMaterial;
        public Material reverseMaterial;
        public Material indicatorMaterial;
        public Material tailMaterial;
        public Material drlMaterial;

        [Header("Colours (HDR)")]
        [ColorUsage(false, true)] public Color brakeOn = new Color(6f, 0.15f, 0.08f);
        [ColorUsage(false, true)] public Color tailOn = new Color(1.6f, 0.05f, 0.03f);
        [ColorUsage(false, true)] public Color reverseOn = new Color(4f, 4f, 4f);
        [ColorUsage(false, true)] public Color indicatorOn = new Color(5f, 2.2f, 0.1f);
        [ColorUsage(false, true)] public Color drlOn = new Color(4f, 4.4f, 5f);

        [Header("Headlights")]
        public Light[] headlightBeams;
        public bool headlightsOn;
        public float beamIntensity = 18f;

        [Header("Indicators")]
        public Indicator indicator;
        public float blinkHz = 1.5f;
        public bool autoCancel = true;

        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        Material brake, reverse, indicatorLeft, indicatorRight, indicatorMerged, tail, drl;
        float steerPeak;

        void Awake()
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            brake = Instance(brakeMaterial, renderers);
            reverse = Instance(reverseMaterial, renderers);
            // LOD0 indicators are separate _L/_R objects; merged LOD meshes get a third
            // instance that flashes when either side does
            indicatorLeft = Instance(indicatorMaterial, renderers, r => r.name.EndsWith("_L"));
            indicatorRight = Instance(indicatorMaterial, renderers, r => r.name.EndsWith("_R"));
            indicatorMerged = Instance(indicatorMaterial, renderers);
            tail = Instance(tailMaterial, renderers);
            drl = Instance(drlMaterial, renderers);
        }

        static Material Instance(Material shared, Renderer[] renderers, System.Func<Renderer, bool> filter = null)
        {
            if (shared == null) return null;
            var inst = new Material(shared) { name = shared.name + " (Car)" };
            inst.EnableKeyword("_EMISSION");
            inst.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            foreach (var r in renderers)
            {
                if (filter != null && !filter(r)) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] == shared) { mats[i] = inst; changed = true; }
                if (changed) r.sharedMaterials = mats;
            }
            return inst;
        }

        void Update()
        {
            bool remote = car != null && car.IsRemote;   // other players' lights come from the network
            if (!remote && Input.GetKeyDown(KeyCode.H)) ToggleHeadlights();
            if (!remote && Input.GetKeyDown(KeyCode.Q)) SetIndicator(indicator == Indicator.Left ? Indicator.Off : Indicator.Left);
            if (!remote && Input.GetKeyDown(KeyCode.E)) SetIndicator(indicator == Indicator.Right ? Indicator.Off : Indicator.Right);
            if (!remote && Input.GetKeyDown(KeyCode.Z)) SetIndicator(indicator == Indicator.Hazard ? Indicator.Off : Indicator.Hazard);

            bool braking = car != null && car.IsBraking && !car.IsReversing;
            bool reversing = car != null && car.IsReversing;
            Set(brake, braking ? brakeOn : Color.black);
            Set(reverse, reversing ? reverseOn : Color.black);
            Set(tail, headlightsOn ? tailOn : tailOn * 0.35f);
            Set(drl, drlOn);

            UpdateIndicatorCancel();
            bool phase = Mathf.Repeat(Time.time * blinkHz, 1f) < 0.5f;
            bool left = phase && (indicator == Indicator.Left || indicator == Indicator.Hazard);
            bool right = phase && (indicator == Indicator.Right || indicator == Indicator.Hazard);
            Set(indicatorLeft, left ? indicatorOn : Color.black);
            Set(indicatorRight, right ? indicatorOn : Color.black);
            Set(indicatorMerged, left || right ? indicatorOn : Color.black);

            if (headlightBeams != null)
                foreach (var l in headlightBeams)
                    if (l != null) { l.enabled = headlightsOn; l.intensity = beamIntensity; }
        }

        void UpdateIndicatorCancel()
        {
            if (!autoCancel || car == null || indicator == Indicator.Off || indicator == Indicator.Hazard) return;
            float s = car.SteerInput * (indicator == Indicator.Right ? 1f : -1f);
            steerPeak = Mathf.Max(steerPeak, s);
            if (steerPeak > 0.5f && s < 0.1f) { indicator = Indicator.Off; steerPeak = 0f; }
        }

        static void Set(Material m, Color c)
        {
            if (m != null) m.SetColor(EmissionColor, c);
        }

        public void ToggleHeadlights() => headlightsOn = !headlightsOn;
        public void SetIndicator(Indicator value) { indicator = value; steerPeak = 0f; }

        void OnDestroy()
        {
            foreach (var m in new List<Material> { brake, reverse, indicatorLeft, indicatorRight, indicatorMerged, tail, drl })
                if (m != null) Destroy(m);
        }
    }
}
