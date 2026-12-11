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
        // Time of day advances with battle time so a fight visibly ages from morning to dusk.
        public float StartHour = 12f;
        public float HoursPerMinute = 0.2f;
        private int[] _driftPresets = new int[0];

        public void Setup(WeatherState.Preset preset = WeatherState.Preset.Clear)
        {
            State = WeatherState.MakePreset(preset);
            State.TimeOfDay = StartHour;
            Elapsed = 0f;
            DriftEnabled = false;
            _driftPresets = new int[0];
        }

        public void SetupFromState(WeatherState s)
        {
            State = s;
            if (s != null) StartHour = s.TimeOfDay;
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
            if (State != null)
                State.TimeOfDay = Mathf.Repeat(StartHour + Elapsed * HoursPerMinute / 60f, 24f);
            if (DriftEnabled && _driftPresets.Length > 0 && DriftPeriod > 0f)
            {
                int idx = (int)(Elapsed / DriftPeriod) % _driftPresets.Length;
                int target = _driftPresets[idx];
                if (State == null || (int)State.WeatherPreset != target)
                {
                    float keepHour = State != null ? State.TimeOfDay : StartHour;
                    float keepMud = State != null ? State.Mud : 0f;
                    State = WeatherState.MakePreset((WeatherState.Preset)target);
                    State.TimeOfDay = keepHour;
                    State.Mud = keepMud;
                }
            }
            // Ground and air react to the sky: rain churns mud, dry spells harden it, and a
            // strong wind tears fog apart. Only while drifting, so fixed presets stay exactly
            // what the data says (tests depend on that).
            if (DriftEnabled && State != null)
            {
                float soak = State.RainIntensity > 0.01f ? State.RainIntensity * 0.0025f * dt : -0.0015f * dt;
                State.Mud = Mathf.Clamp01(State.Mud + soak);
                State.FogDensity = Mathf.Max(0f, State.FogDensity - State.WindSpeed * 0.00004f * dt);
            }
        }

        public float Visibility() => State != null ? State.Visibility : 1f;
        public float MissileAccuracyMult() => State != null ? State.MissileAccuracyMult : 1f;
        public float FatigueDrainMult() => State != null ? State.FatigueDrainMult : 1f;
        public float MoraleDrain() => State != null ? State.MoraleDrain : 0f;

        // ---- wind / mud / time of day (v2.3) ----
        public float TimeOfDay => State != null ? State.TimeOfDay : StartHour;
        public float Mud => State != null ? State.Mud : 0f;

        public void SetTimeOfDay(float hour)
        {
            StartHour = Mathf.Repeat(hour, 24f);
            if (State != null) State.TimeOfDay = StartHour;
            Elapsed = 0f;
        }

        // Wind as a world-space vector (m/s). Missiles add a fraction of it as drift.
        public Vector3 WindVector()
        {
            if (State == null) return Vector3.zero;
            float rad = State.WindDirectionDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * State.WindSpeed;
        }

        public float MudFatigueMult() => 1f + Mud * 0.8f;
        public float MudChargeMult() => 1f - Mud * 0.3f;
        // Wet ground saps marching speed as well as charges and stamina.
        public float MudSpeedMult() => 1f - Mud * 0.18f;

        public float WindStrength() => State != null ? State.WindSpeed : 0f;

        // A stiff crosswind throws arrows off line; a dead calm does not.
        public float WindAccuracyMult() => Mathf.Clamp(1f - WindStrength() / 60f, 0.85f, 1f);

        // 0 at night, 1 at noon.
        public float SunUp() => Mathf.Clamp01(Mathf.Sin((TimeOfDay - 6f) / 12f * Mathf.PI));
        public float SunPitchDeg() => Mathf.Lerp(12f, 66f, SunUp());
        public float NightFactor() => 1f - SunUp();

        // Combined sight multiplier: weather visibility, darkened further by the hour.
        public float PerceptionMult()
            => Mathf.Clamp(Visibility() * Mathf.Lerp(0.55f, 1f, SunUp()), 0.40f, 1f);
    }
}