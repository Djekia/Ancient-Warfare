using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // Per-soldier fatigue (M11 gap closure). SoldierStore.Fatigue is a 0..100 SoA field
    // (100 = fresh, 0 = exhausted); this system owns its per-tick update. One flat loop:
    // no neighbour queries, no allocations, no RNG — the combat/projectile SimRandom streams
    // and their call order are untouched.
    //
    // Drain: melee fighting, running (scaled by actual speed), routing (panic sprint) and
    // landed-charge swings exhaust soldiers; terrain surface (sand/rock/forest/ford) and
    // weather (rain/storm) amplify drain. Recovery: idle/held soldiers regain fatigue,
    // faster while a missile formation holds its anchor.
    //
    // Gameplay effect (modest): an exhausted attacker deals reduced melee damage, and exhausted
    // soldiers march slower. Both multipliers are pure functions applied AFTER hit/block rolls
    // (damage) or to the speed cap (movement), so they never change which RNG draws happen.
    public sealed class FatigueSystem
    {
        public const float FatigueMax = 100f;

        // Drain/recovery rates, fatigue points per second.
        const float FightDrain = 4.5f;
        const float RunDrain = 3.0f;
        const float ChargeDrain = 6.0f;      // extra, on top of FightDrain, for a charging swing
        const float RecoverRate = 3.0f;
        const float HeldRecoverMult = 1.5f;
        const float ChargeSpeedFraction = 0.7f; // mirrors CombatSystem's charge speed gate

        // Melee damage effect: full damage at >= EffectThreshold fatigue, linear down to
        // MinDamageMult at 0. Pure function so combat and tests share one formula.
        public const float EffectThreshold = 50f;
        public const float MinDamageMult = 0.7f;
        // Movement effect: same shape, gentler floor. Applied to the soldier speed cap in
        // Steering and to the formation anchor step in FormationSystem.
        public const float MinSpeedMult = 0.75f;

        public SoldierStore soldiers;
        public FormationSystem formationSystem;
        public UnitDefinition[] defs;
        public TerrainEffects servicesEffects = null;  // surface fatigue drain (nullable)
        public WeatherSystem servicesWeather = null;   // weather drain multiplier (nullable)

        public void Setup(SoldierStore store, FormationSystem fs, UnitDefinition[] unitDefs)
        {
            soldiers = store;
            formationSystem = fs;
            defs = unitDefs;
        }

        /// <summary>Melee damage multiplier for an attacker at the given fatigue (0..100).</summary>
        public static float MeleeDamageMult(float fatigue)
        {
            if (fatigue >= EffectThreshold) return 1f;
            return Mathf.Lerp(MinDamageMult, 1f, Mathf.Clamp01(fatigue / EffectThreshold));
        }

        /// <summary>March-speed multiplier for a soldier at the given fatigue (0..100).</summary>
        public static float MoveSpeedMult(float fatigue)
        {
            if (fatigue >= EffectThreshold) return 1f;
            return Mathf.Lerp(MinSpeedMult, 1f, Mathf.Clamp01(fatigue / EffectThreshold));
        }

        public void Tick(float dt)
        {
            if (dt <= 0f || soldiers == null) return;
            float weatherMult = servicesWeather != null
                ? servicesWeather.FatigueDrainMult() : 1f;
            for (int i = 0; i < soldiers.Count; i++)
            {
                int st = soldiers.States[i];
                if (st == (int)SoldierState.Dead) continue;

                int fid = soldiers.FormationIds[i];
                UnitDefinition def = (fid >= 0 && defs != null && fid < defs.Length) ? defs[fid] : null;
                float defSpeed = def != null && def.Speed > 0f ? def.Speed : 3f;
                Vector3 v = soldiers.Velocities[i];
                float speed = Mathf.Sqrt(v.x * v.x + v.z * v.z);

                float drain = 0f;
                float recover = 0f;
                if (st == (int)SoldierState.Fighting)
                {
                    drain = FightDrain;
                    // A charger swinging at commitment speed spends extra effort.
                    if (def != null && CombatSystem.IsCharger(def) && speed >= ChargeSpeedFraction * defSpeed)
                        drain += ChargeDrain;
                }
                else if (st == (int)SoldierState.Routing)
                {
                    drain = RunDrain;
                }
                else if (st == (int)SoldierState.Moving)
                {
                    drain = RunDrain * Mathf.Clamp01(speed / defSpeed);
                }
                else // Forming: idle / held
                {
                    recover = RecoverRate;
                    if (formationSystem != null && fid >= 0 && fid < formationSystem.Formations.Count
                        && formationSystem.Formations[fid].HoldFormation)
                        recover *= HeldRecoverMult;
                }

                float f = soldiers.Fatigue[i];
                if (drain > 0f)
                {
                    if (servicesEffects != null)
                        drain += servicesEffects.FatigueDrain(new Vector2(soldiers.Positions[i].x, soldiers.Positions[i].z)) * FatigueMax;
                    int rank = (fid >= 0 && formationSystem != null && fid < formationSystem.Formations.Count)
                        ? formationSystem.Formations[fid].Rank : 0;
                    f -= drain * weatherMult * Veterancy.FatigueDrainMult(rank) * dt;
                }
                else
                {
                    f += recover * dt;
                }
                soldiers.Fatigue[i] = Mathf.Clamp(f, 0f, FatigueMax);
            }
        }
    }
}