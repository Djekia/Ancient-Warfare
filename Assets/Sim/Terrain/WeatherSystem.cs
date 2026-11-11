using UnityEngine;

namespace AncientWarfare.Sim
{
    // Runtime weather. Wraps a WeatherState preset and exposes modifier queries.
    // Pure data — no scene nodes. Default behavior is a static preset (deterministic for tests);
    // drift is opt-in via EnableDrift(). Ported from weather_system.gd.
    public class WeatherSystem
    {
        public WeatherState State = null;
        public float Elapsed = 0f;
        public bool DriftEnabled = false;
        public float DriftPeriod = 120f;
        private int[] _driftPresets = new int[0];

        public void Setup(WeatherState.Preset preset = WeatherState.Preset.Clear)
        {
            State = WeatherState.MakePreset(preset);
            Elapsed = 0f;
            DriftEnabled = false;
            _driftPresets = new int[0];
        }

        public void SetupFromState(WeatherState s)
        {
            State = s;
            Elapsed = 0f;
            DriftEnabled = false;
        }

        public void EnableDrift(int[] sequence = null)
        {
            DriftEnabled = true;
            _driftPresets = (sequence != null && sequence.Length > 0)
                ? sequence
                : new[]
                {
                    (int)WeatherState.Preset.Clear,
                    (int)WeatherState.Preset.Overcast,
                    (int)WeatherState.Preset.Rain,
                    (int)WeatherState.Preset.Overcast,
                };
        }

        public void Tick(float dt)
        {
            Elapsed += dt;
            if (DriftEnabled && _driftPresets.Length > 0 && DriftPeriod > 0f)
            {
                int idx = (int)(Elapsed / DriftPeriod) % _driftPresets.Length;
                int target = _driftPresets[idx];
                if (State == null || (int)State.WeatherPreset != target)
                    State = WeatherState.MakePreset((WeatherState.Preset)target);
            }
        }

        public float Visibility() => State != null ? State.Visibility : 1f;
        public float MissileAccuracyMult() => State != null ? State.MissileAccuracyMult : 1f;
        public float FatigueDrainMult() => State != null ? State.FatigueDrainMult : 1f;
        public float MoraleDrain() => State != null ? State.MoraleDrain : 0f;
    }
}