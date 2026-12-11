using UnityEngine;

namespace AncientWarfare.Sim
{
    // Weather preset data. Pure data — WeatherSystem reads one of these and exposes runtime
    // modifier queries to the sim. Ported from weather_state.gd (values verbatim).
    public class WeatherState
    {
        public enum Preset { Clear, Overcast, Rain, Fog, Storm, Mist }

        public Preset WeatherPreset = Preset.Clear;
        public string PresetName = "Clear";
        public float Visibility = 1f;
        public float MissileAccuracyMult = 1f;
        public float FatigueDrainMult = 1f;
        public float MoraleDrain = 0f;
        public Color SkyColor = new Color(0.55f, 0.65f, 0.78f);
        public Color AmbientColor = new Color(0.6f, 0.6f, 0.62f);
        public Color FogColor = new Color(0.7f, 0.72f, 0.75f);
        public float FogDensity = 0f;
        public float RainIntensity = 0f;
        public float LightEnergy = 1f;
        public float LightPitchDeg = -50f;
        public float LightYawDeg = -30f;
        // Environmental fields (v2.3): wind bends missile flight, mud saps legs and charges,
        // and the hour drives sun pitch/colour so a battle visibly ages.
        public float WindDirectionDeg = 0f; // 0 = blowing toward +Z
        public float WindSpeed = 2f;        // m/s
        public float Mud = 0f;              // 0 dry .. 1 churned
        public float TimeOfDay = 12f;       // hours, 0..24

        public static WeatherState MakePreset(Preset p)
        {
            var w = new WeatherState { WeatherPreset = p };
            switch (p)
            {
                case Preset.Clear:
                    w.PresetName = "Clear"; w.Visibility = 1f; w.MissileAccuracyMult = 1f;
                    w.FatigueDrainMult = 1f; w.MoraleDrain = 0f;
                    w.SkyColor = new Color(0.55f, 0.65f, 0.78f); w.FogDensity = 0f;
                    w.RainIntensity = 0f; w.LightEnergy = 1f;
                    w.WindSpeed = 3f; w.WindDirectionDeg = 20f; w.Mud = 0f;
                    break;
                case Preset.Overcast:
                    w.PresetName = "Overcast"; w.Visibility = 0.85f; w.MissileAccuracyMult = 0.95f;
                    w.FatigueDrainMult = 1f; w.MoraleDrain = -0.005f;
                    w.SkyColor = new Color(0.50f, 0.52f, 0.55f); w.FogDensity = 0.04f;
                    w.RainIntensity = 0f; w.LightEnergy = 0.82f;
                    w.WindSpeed = 5f; w.WindDirectionDeg = 70f; w.Mud = 0.05f;
                    break;
                case Preset.Rain:
                    w.PresetName = "Rain"; w.Visibility = 0.7f; w.MissileAccuracyMult = 0.7f;
                    w.FatigueDrainMult = 1.2f; w.MoraleDrain = -0.01f;
                    w.SkyColor = new Color(0.42f, 0.46f, 0.52f); w.FogColor = new Color(0.55f, 0.58f, 0.62f);
                    w.FogDensity = 0.12f; w.RainIntensity = 0.6f; w.LightEnergy = 0.6f;
                    w.WindSpeed = 8f; w.WindDirectionDeg = 120f; w.Mud = 0.35f;
                    break;
                case Preset.Fog:
                    w.PresetName = "Fog"; w.Visibility = 0.45f; w.MissileAccuracyMult = 0.6f;
                    w.FatigueDrainMult = 1f; w.MoraleDrain = -0.008f;
                    w.SkyColor = new Color(0.66f, 0.68f, 0.70f); w.FogColor = new Color(0.72f, 0.74f, 0.76f);
                    w.FogDensity = 0.6f; w.RainIntensity = 0f; w.LightEnergy = 0.65f;
                    w.WindSpeed = 1f; w.WindDirectionDeg = 0f; w.Mud = 0.10f;
                    break;
                case Preset.Storm:
                    w.PresetName = "Storm"; w.Visibility = 0.55f; w.MissileAccuracyMult = 0.5f;
                    w.FatigueDrainMult = 1.4f; w.MoraleDrain = -0.02f;
                    w.SkyColor = new Color(0.30f, 0.32f, 0.38f); w.FogColor = new Color(0.40f, 0.42f, 0.46f);
                    w.FogDensity = 0.25f; w.RainIntensity = 1f; w.LightEnergy = 0.45f;
                    w.WindSpeed = 14f; w.WindDirectionDeg = 200f; w.Mud = 0.60f;
                    break;
                case Preset.Mist:
                    w.PresetName = "Mist"; w.Visibility = 0.9f; w.MissileAccuracyMult = 0.95f;
                    w.FatigueDrainMult = 1f; w.MoraleDrain = -0.002f;
                    w.SkyColor = new Color(0.70f, 0.72f, 0.74f); w.FogColor = new Color(0.76f, 0.78f, 0.80f);
                    w.FogDensity = 0.035f; w.RainIntensity = 0f; w.LightEnergy = 1f;
                    w.WindSpeed = 1f; w.WindDirectionDeg = 40f; w.Mud = 0.12f;
                    break;
            }
            return w;
        }
    }
}