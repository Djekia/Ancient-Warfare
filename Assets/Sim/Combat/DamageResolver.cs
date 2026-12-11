using UnityEngine;
using AncientWarfare.Data;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AncientWarfare.Tests")]

namespace AncientWarfare.Sim
{
    /// <summary>
    /// Pure melee swing math (M04). Headless-testable, deterministic given a seeded RNG.
    /// Individual-soldier damage: hit chance, directional shield block, armor mitigation,
    /// flank/rear bonus, weapon modifiers. No "whole unit HP" abstraction.
    /// </summary>
    public static class DamageResolver
    {
        public const float FrontCos = 0.5f;    // cos(60deg): dot above => front
        public const float RearCos = -0.5f;    // cos(120deg): dot below => rear
        public const float HitMin = 0.15f;
        public const float HitMax = 0.95f;
        public const float ArmorK = 20.0f;

        /// <summary>
        /// Arc code for hot loops: 0 = front, 1 = side, 2 = rear.
        /// No string allocation — used by MoraleSystem's per-neighbor flank pass.
        /// </summary>
        public static int ArcIndex(Vector3 dPos, float dFacing, Vector3 aPos)
        {
            float dx = aPos.x - dPos.x;
            float dz = aPos.z - dPos.z;
            float lenSq = dx * dx + dz * dz;
            if (lenSq < 0.0001f) return 0;
            float invLen = 1.0f / Mathf.Sqrt(lenSq);
            float fwdX = Mathf.Sin(dFacing);
            float fwdZ = Mathf.Cos(dFacing);
            float dot = (fwdX * dx + fwdZ * dz) * invLen;
            if (dot > FrontCos) return 0;
            if (dot < RearCos) return 2;
            return 1;
        }

        /// <summary>Classify attacker direction relative to defender facing.</summary>
        public static string ArcFor(Vector3 dPos, float dFacing, Vector3 aPos)
        {
            return ArcIndex(dPos, dFacing, aPos) switch
            {
                1 => "side",
                2 => "rear",
                _ => "front"
            };
        }

        /// <summary>Directional shield block probability: front high, side low, rear none.</summary>
        public static float BlockChance(UnitDefinition d, int arc)
        {
            float baseBlock = d.Shield switch
            {
                ShieldType.Light => 0.25f,
                ShieldType.Heavy => 0.45f,
                _ => 0.0f
            };
            return arc switch
            {
                0 => baseBlock,
                1 => baseBlock * 0.4f,
                _ => 0.0f
            };
        }

        /// <summary>Damage for a landed, unblocked hit: weapon base x armor mitigation x flank.</summary>
        public static float DamageFor(UnitDefinition a, UnitDefinition d, int arc)
        {
            float baseDmg = a.Attack;
            float weaponMult = 1.0f;
            float armorEff = d.Armor;
            if (a.WeaponType == WeaponType.Axe)
            {
                weaponMult = 1.3f;
                armorEff *= 0.5f; // armor-piercing
            }
            if (a.WeaponType == WeaponType.Spear && d.UnitClass == UnitClass.Cavalry)
            {
                weaponMult *= 1.3f; // braced points and pike blocks stop horses
            }
            float armorFactor = 1.0f - armorEff / (armorEff + ArmorK);
            float flank = arc switch
            {
                1 => 1.25f,
                2 => 1.6f,
                _ => 1.0f
            };
            return baseDmg * weaponMult * armorFactor * flank;
        }

        /// <summary>Melee hit probability from attack vs defense, cohesion, experience. Clamped.</summary>
        public static float HitChance(UnitDefinition a, UnitDefinition d, float cohesion)
        {
            float hc = 0.55f + (a.Attack - d.Defense) * 0.02f
                + (cohesion - 0.5f) * 0.1f
                + a.Experience * 0.01f;
            return Mathf.Clamp(hc, HitMin, HitMax);
        }

        /// <summary>
        /// Resolve one swing. Hot-path version uses out params (no Dictionary allocation).
        /// RNG is consumed in source order: hit roll, then block roll only if hit.
        /// </summary>
        public static void Resolve(UnitDefinition a, UnitDefinition d, Vector3 aPos, Vector3 dPos,
            float dFacing, float cohesion, ref SimRandom rng,
            out bool hit, out bool blocked, out float damage, out int arc)
        {
            arc = ArcIndex(dPos, dFacing, aPos);
            hit = rng.NextFloat() < HitChance(a, d, cohesion);
            blocked = false;
            damage = 0.0f;
            if (hit)
            {
                blocked = rng.NextFloat() < BlockChance(d, arc);
                if (!blocked)
                {
                    damage = DamageFor(a, d, arc);
                }
            }
        }

        /// <summary>
        /// Formation-aware swing resolution. The RNG draw count and order are identical to the
        /// plain overload; only the thresholds and the landed damage are scaled by the two
        /// formations' drills. Keeps deterministic replay while making layout a real mechanic.
        /// </summary>
        public static void Resolve(UnitDefinition a, UnitDefinition d, Vector3 aPos, Vector3 dPos,
            float dFacing, float cohesion, Layout attackerLayout, Layout defenderLayout,
            ref SimRandom rng, out bool hit, out bool blocked, out float damage, out int arc)
        {
            arc = ArcIndex(dPos, dFacing, aPos);
            float hitChance = Mathf.Clamp(HitChance(a, d, cohesion)
                * FormationTactics.MeleeHitMult(attackerLayout, defenderLayout, arc), HitMin, HitMax);
            hit = rng.NextFloat() < hitChance;
            blocked = false;
            damage = 0.0f;
            if (!hit) return;

            float blockChance = Mathf.Clamp(BlockChance(d, arc)
                * FormationTactics.BlockChanceMult(defenderLayout, arc),
                FormationTactics.MinBlockChance, FormationTactics.MaxBlockChance);
            blocked = rng.NextFloat() < blockChance;
            if (blocked) return;

            damage = DamageFor(a, d, arc)
                * FormationTactics.MeleeDamageMult(attackerLayout, defenderLayout, a.WeaponType, arc);
        }
    }
}
