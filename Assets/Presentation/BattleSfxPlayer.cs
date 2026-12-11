using System;
using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Layered battle SFX: loads real recorded sword clangs, axe impacts, battle cries, and
    // ambient battle clamor from Resources/Audio (with procedural fallbacks and extras for
    // shield thuds, missile volleys, siege breaches, and brass war horns). Randomized pitch,
    // stereo pan, and intensity-driven cadence keep close combat alive without repetition.
    public sealed class BattleSfxPlayer : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private const int PoolSize = 10;

        private BattleBootstrap _bootstrap;
        private readonly AudioSource[] _pool = new AudioSource[PoolSize];
        private AudioSource _ambientSource;
        private int _poolCursor;

        // Real recorded clips from Resources/Audio
        private readonly List<AudioClip> _swordClangs = new List<AudioClip>(6);
        private AudioClip _axeImpact;
        private readonly List<AudioClip> _battleCries = new List<AudioClip>(4);
        private AudioClip _chargeCry;
        private AudioClip _ambientBattle;

        // Procedural complementary clips (always available even without external assets)
        private AudioClip _procMeleeClash;
        private AudioClip _shieldThud;
        private AudioClip _missileRelease;
        private AudioClip _chargeHorn;
        private AudioClip _routHorn;
        private AudioClip _gateBreach;

        private BattleSimulation _lastSim;
        private int _lastCasualties;
        private int _lastTotalFired;
        private int _lastChargeShocks;
        private int _lastBreachCount;
        private int _lastRamImpacts;
        private bool[] _wasRouting = Array.Empty<bool>();

        private float _nextMeleeTime;
        private float _nextClashTime;
        private float _nextCryTime;
        private float _nextMissileTime;
        private float _nextHornTime;
        private uint _rng = 0x9E3779B9u;

        private void Awake()
        {
            _bootstrap = GetComponentInParent<BattleBootstrap>();
            for (int i = 0; i < PoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                _pool[i] = src;
            }

            _ambientSource = gameObject.AddComponent<AudioSource>();
            _ambientSource.playOnAwake = false;
            _ambientSource.loop = true;
            _ambientSource.spatialBlend = 0f;
            _ambientSource.volume = 0f;

            LoadRecordedClips();

            _procMeleeClash = BuildClip("SfxMeleeClash", 0.18f, SynthesizeMeleeClash);
            _shieldThud = BuildClip("SfxShieldThud", 0.16f, SynthesizeShieldThud);
            _missileRelease = BuildClip("SfxMissileRelease", 0.14f, SynthesizeMissileRelease);
            _chargeHorn = BuildClip("SfxChargeHorn", 0.58f, SynthesizeChargeHorn);
            _routHorn = BuildClip("SfxRoutHorn", 0.62f, SynthesizeRoutHorn);
            _gateBreach = BuildClip("SfxGateBreach", 0.55f, SynthesizeGateBreach);
        }

        private void LoadRecordedClips()
        {
            for (int i = 1; i <= 6; i++)
            {
                var clip = Resources.Load<AudioClip>("Audio/sword_clang_" + i);
                if (clip != null) _swordClangs.Add(clip);
            }
            _axeImpact = Resources.Load<AudioClip>("Audio/axe_impact");
            _chargeCry = Resources.Load<AudioClip>("Audio/battle_cry_charge");
            var dieCry = Resources.Load<AudioClip>("Audio/battle_cry_die");
            var roarCry = Resources.Load<AudioClip>("Audio/battle_cry_roar");
            if (dieCry != null) _battleCries.Add(dieCry);
            if (roarCry != null) _battleCries.Add(roarCry);
            if (_chargeCry != null) _battleCries.Add(_chargeCry);
            _ambientBattle = Resources.Load<AudioClip>("Audio/battle_ambient");
            if (_ambientBattle != null) _ambientSource.clip = _ambientBattle;
        }

        private void LateUpdate()
        {
            bool battleActive = _bootstrap != null && !_bootstrap.MenuVisible && _bootstrap.Flow != null
                && _bootstrap.Flow.IsBattle() && _bootstrap.Clock != null && !_bootstrap.Clock.IsPaused();

            if (!battleActive)
            {
                FadeAmbient(0f);
                return;
            }

            var sim = _bootstrap.Sim;
            if (sim == null || sim.Soldiers == null)
            {
                FadeAmbient(0f);
                return;
            }

            if (!ReferenceEquals(sim, _lastSim))
            {
                ResetTracking(sim);
                return;
            }

            float now = Time.unscaledTime;
            float vol = Mathf.Clamp01(GameSettings.SfxVolume);
            if (vol <= 0.001f)
            {
                FadeAmbient(0f);
                return;
            }

            int fightingCount = CountFightingSoldiers(sim);

            // 0. Dynamic ambient battle bed (swords & shouting) scaled by live melee intensity
            float meleeIntensity = Mathf.Clamp01(fightingCount / 55f);
            float targetAmb = fightingCount > 2 ? vol * Mathf.Lerp(0.10f, 0.42f, meleeIntensity) : 0f;
            FadeAmbient(targetAmb);

            // 1. Live close-combat clashes (continuous randomized steel & wood while soldiers fight)
            if (fightingCount > 0 && now >= _nextClashTime)
            {
                float minDelay = Mathf.Lerp(0.32f, 0.085f, meleeIntensity);
                float maxDelay = Mathf.Lerp(0.68f, 0.21f, meleeIntensity);
                _nextClashTime = now + Mathf.Lerp(minDelay, maxDelay, NextRand01());
                PlayCloseCombatHit(vol * Mathf.Lerp(0.24f, 0.46f, meleeIntensity), heavy: false);
            }

            // 2. Casualties -> punchier steel/axe impact
            int totalCasualties = SumCasualties(sim);
            if (totalCasualties > _lastCasualties)
            {
                int delta = totalCasualties - _lastCasualties;
                _lastCasualties = totalCasualties;
                if (now >= _nextMeleeTime)
                {
                    _nextMeleeTime = now + 0.11f + NextRand01() * 0.07f;
                    PlayCloseCombatHit(vol * (delta >= 3 ? 0.54f : 0.44f), heavy: delta >= 2 || NextRand01() < 0.28f);
                }
            }

            // 3. Organic battle cries during intense close combat
            if (fightingCount >= 8 && _battleCries.Count > 0 && now >= _nextCryTime)
            {
                _nextCryTime = now + Mathf.Lerp(5.8f, 2.8f, meleeIntensity) + NextRand01() * 3.4f;
                var cry = _battleCries[(int)(NextRand01() * _battleCries.Count) % _battleCries.Count];
                Play(cry, vol * (0.34f + NextRand01() * 0.14f), 0.90f + NextRand01() * 0.20f, NextPan(0.45f));
            }

            // 4. Missile volley release
            if (sim.Projectiles != null)
            {
                int fired = sim.Projectiles.totalFired;
                if (fired > _lastTotalFired)
                {
                    _lastTotalFired = fired;
                    if (now >= _nextMissileTime)
                    {
                        _nextMissileTime = now + 0.18f + NextRand01() * 0.10f;
                        Play(_missileRelease, vol * 0.34f, 0.90f + NextRand01() * 0.22f, NextPan(0.35f));
                    }
                }
            }

            // 5. Charge shocks -> charge horn + "CHARGE!" battle cry
            if (sim.Combat != null && sim.Combat.chargeShocks != null)
            {
                int shocks = sim.Combat.chargeShocks.Count;
                if (shocks > _lastChargeShocks)
                {
                    _lastChargeShocks = shocks;
                    if (now >= _nextHornTime)
                    {
                        _nextHornTime = now + 2.4f;
                        Play(_chargeHorn, vol * 0.44f, 0.96f + NextRand01() * 0.07f, 0f);
                        if (_chargeCry != null)
                            Play(_chargeCry, vol * 0.52f, 0.94f + NextRand01() * 0.12f, NextPan(0.25f));
                    }
                }
                else if (shocks < _lastChargeShocks)
                {
                    _lastChargeShocks = shocks;
                }
            }

            // 6. Siege gate ramming & breach -> heavy timber ram boom + shatter crash
            if (sim.Siege != null)
            {
                if (sim.Siege.RamImpactCount > _lastRamImpacts)
                {
                    _lastRamImpacts = sim.Siege.RamImpactCount;
                    Play(_shieldThud, vol * 0.78f, 0.58f + NextRand01() * 0.12f, 0f);
                    if (_axeImpact != null) Play(_axeImpact, vol * 0.62f, 0.68f + NextRand01() * 0.10f, 0f);
                }
                if (sim.Siege.BreachEvents != null && sim.Siege.BreachEvents.Count > _lastBreachCount)
                {
                    _lastBreachCount = sim.Siege.BreachEvents.Count;
                    Play(_gateBreach, vol * 0.68f, 0.92f + NextRand01() * 0.12f, 0f);
                    if (_axeImpact != null) Play(_axeImpact, vol * 0.55f, 0.78f, 0f);
                }
            }

            // 7. Newly routing formations -> rout horn
            if (sim.Morale != null && sim.FormationSystem != null)
            {
                var forms = sim.FormationSystem.Formations;
                if (_wasRouting.Length != forms.Count)
                    Array.Resize(ref _wasRouting, forms.Count);

                bool anyNewRout = false;
                for (int i = 0; i < forms.Count; i++)
                {
                    bool routing = sim.Morale.IsRouting(i);
                    if (routing && !_wasRouting[i]) anyNewRout = true;
                    _wasRouting[i] = routing;
                }
                if (anyNewRout && now >= _nextHornTime)
                {
                    _nextHornTime = now + 2.5f;
                    Play(_routHorn, vol * 0.46f, 0.96f + NextRand01() * 0.06f, 0f);
                }
            }
        }

        private void PlayCloseCombatHit(float baseVol, bool heavy)
        {
            float pan = NextPan(0.40f);
            float jitterVol = baseVol * (0.78f + NextRand01() * 0.28f);
            float roll = NextRand01();

            if (heavy && _axeImpact != null && roll < 0.45f)
            {
                Play(_axeImpact, jitterVol * 0.95f, 0.85f + NextRand01() * 0.26f, pan);
                return;
            }
            if (_swordClangs.Count > 0 && roll < 0.78f)
            {
                int idx = (int)(NextRand01() * _swordClangs.Count) % _swordClangs.Count;
                Play(_swordClangs[idx], jitterVol, 0.86f + NextRand01() * 0.30f, pan);
                return;
            }
            var fallback = roll < 0.90f ? _shieldThud : _procMeleeClash;
            Play(fallback, jitterVol * 0.9f, 0.88f + NextRand01() * 0.26f, pan);
        }

        private void FadeAmbient(float targetVolume)
        {
            if (_ambientSource == null || _ambientBattle == null) return;
            if (targetVolume > 0.002f)
            {
                if (!_ambientSource.isPlaying)
                {
                    if (_ambientBattle.length > 5f)
                        _ambientSource.time = NextRand01() * (_ambientBattle.length - 4f);
                    _ambientSource.Play();
                }
                _ambientSource.volume = Mathf.MoveTowards(_ambientSource.volume, targetVolume, Time.unscaledDeltaTime * 0.45f);
            }
            else if (_ambientSource.isPlaying)
            {
                _ambientSource.volume = Mathf.MoveTowards(_ambientSource.volume, 0f, Time.unscaledDeltaTime * 0.85f);
                if (_ambientSource.volume <= 0.002f) _ambientSource.Pause();
            }
        }

        private void ResetTracking(BattleSimulation sim)
        {
            _lastSim = sim;
            _lastCasualties = SumCasualties(sim);
            _lastTotalFired = sim.Projectiles != null ? sim.Projectiles.totalFired : 0;
            _lastChargeShocks = sim.Combat?.chargeShocks?.Count ?? 0;
            _lastBreachCount = sim.Siege?.BreachEvents?.Count ?? 0;
            _lastRamImpacts = sim.Siege?.RamImpactCount ?? 0;
            int nf = sim.FormationSystem?.Formations.Count ?? 0;
            _wasRouting = new bool[nf];
            if (sim.Morale != null)
                for (int i = 0; i < nf; i++) _wasRouting[i] = sim.Morale.IsRouting(i);
            _nextCryTime = Time.unscaledTime + 1.5f;
        }

        private static int CountFightingSoldiers(BattleSimulation sim)
        {
            var states = sim.Soldiers.States;
            int fighting = 0;
            for (int i = 0; i < sim.Soldiers.Count; i++)
                if (states[i] == (int)SoldierState.Fighting) fighting++;
            return fighting;
        }

        private static int SumCasualties(BattleSimulation sim)
        {
            if (sim.Combat == null || sim.Combat.casualties == null) return 0;
            int sum = 0;
            var c = sim.Combat.casualties;
            for (int i = 0; i < c.Length; i++) sum += c[i];
            return sum;
        }

        private void Play(AudioClip clip, float volume, float pitch, float pan)
        {
            if (clip == null) return;
            var src = _pool[_poolCursor];
            _poolCursor = (_poolCursor + 1) % PoolSize;
            src.pitch = pitch;
            src.panStereo = pan;
            src.PlayOneShot(clip, volume);
        }

        private float NextPan(float range) => (NextRand01() * 2f - 1f) * range;

        private float NextRand01()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return (_rng & 0xFFFFu) / 65535f;
        }

        private static AudioClip BuildClip(string name, float seconds, Action<float[]> synth)
        {
            int samples = Mathf.Max(1, Mathf.RoundToInt(seconds * SampleRate));
            var data = new float[samples];
            synth(data);
            var clip = AudioClip.Create(name, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void SynthesizeMeleeClash(float[] data)
        {
            uint rng = 0x12345678u;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 24f);
                rng = rng * 1664525u + 1013904223u;
                float noise = ((rng >> 16) / 32768f) - 1f;
                float fm = Mathf.Sin(2f * Mathf.PI * 1420f * t + 3.2f * Mathf.Sin(2f * Mathf.PI * 610f * t));
                float ring = Mathf.Sin(2f * Mathf.PI * 2380f * t) * 0.4f;
                data[i] = Mathf.Clamp((noise * 0.45f + fm * 0.45f + ring * 0.25f) * env, -0.95f, 0.95f);
            }
        }

        private static void SynthesizeShieldThud(float[] data)
        {
            uint rng = 0x87654321u;
            float lp = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 25f);
                rng = rng * 1664525u + 1013904223u;
                float noise = ((rng >> 16) / 32768f) - 1f;
                lp += (noise - lp) * 0.16f;
                float body = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(145f, 52f, t / 0.16f) * t);
                data[i] = Mathf.Clamp((body * 0.68f + lp * 0.58f) * env, -0.95f, 0.95f);
            }
        }

        private static void SynthesizeMissileRelease(float[] data)
        {
            uint rng = 0xA5A55A5Au;
            float lp = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float u = t / 0.14f;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u)) * Mathf.Exp(-t * 13f);
                rng = rng * 1664525u + 1013904223u;
                float noise = ((rng >> 16) / 32768f) - 1f;
                lp += (noise - lp) * 0.34f;
                float twang = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(400f, 165f, u) * t) * 0.35f;
                data[i] = Mathf.Clamp((lp * 0.72f + twang) * env, -0.95f, 0.95f);
            }
        }

        private static void SynthesizeChargeHorn(float[] data)
        {
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float u = t / 0.58f;
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.12f))
                          * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.25f));
                float f0 = 196f;
                float f1 = 293.66f;
                float brass0 = (float)Math.Tanh(2.2f * (Mathf.Sin(2f * Mathf.PI * f0 * t) + 0.5f * Mathf.Sin(4f * Mathf.PI * f0 * t)));
                float brass1 = (float)Math.Tanh(2.0f * (Mathf.Sin(2f * Mathf.PI * f1 * t) + 0.4f * Mathf.Sin(4f * Mathf.PI * f1 * t)));
                float mix = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.30f) / 0.18f));
                data[i] = Mathf.Clamp(Mathf.Lerp(brass0, brass1, mix) * 0.55f * env, -0.95f, 0.95f);
            }
        }

        private static void SynthesizeRoutHorn(float[] data)
        {
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float u = t / 0.62f;
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.10f))
                          * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.30f));
                float freq = Mathf.Lerp(261.63f, 185f, Mathf.SmoothStep(0f, 1f, u));
                float brass = (float)Math.Tanh(2.1f * (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.45f * Mathf.Sin(4f * Mathf.PI * freq * t)));
                data[i] = Mathf.Clamp(brass * 0.55f * env, -0.95f, 0.95f);
            }
        }

        private static void SynthesizeGateBreach(float[] data)
        {
            uint rng = 0x517CC1B7u;
            float lp = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 6.5f);
                rng = rng * 1664525u + 1013904223u;
                float noise = ((rng >> 16) / 32768f) - 1f;
                lp += (noise - lp) * 0.12f;
                float crack = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 38f, t / 0.55f) * t);
                float splinter = noise * Mathf.Exp(-t * 14f) * 0.55f;
                data[i] = Mathf.Clamp((crack * 0.65f + lp * 0.65f + splinter) * env, -0.95f, 0.95f);
            }
        }
    }
}
