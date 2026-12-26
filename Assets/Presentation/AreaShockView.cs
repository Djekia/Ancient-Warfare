using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // v1.9 polish: expanding ground rings for area morale shock (heavy shot and scythed
    // chariots). Reads a bounded visual-only feed from MoraleSystem, so the deterministic sim
    // never allocates dictionaries or depends on presentation. Pooled LineRenderers, reused
    // point buffers, no per-frame allocation beyond the sim's capped pulse list.
    public sealed class AreaShockView : MonoBehaviour
    {
        private const int Segments = 40;
        private const int MaxPulses = 12;
        private const float Duration = 1.15f;

        private struct Pulse
        {
            public Vector3 Pos;
            public float Radius;
            public float Strength;
            public float Age;
        }

        private readonly Pulse[] _pulses = new Pulse[MaxPulses];
        private readonly List<LineRenderer> _pool = new List<LineRenderer>();
        private readonly Vector3[] _pts = new Vector3[Segments];
        private Material _lineMat;
        private BattleBootstrap _b;
        private int _active;

        private void Awake()
        {
            _b = GetComponentInParent<BattleBootstrap>();
        }

        private void LateUpdate()
        {
            if (_b == null || _b.Sim == null || _b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd())
            {
                HideAll();
                return;
            }

            var morale = _b.Sim.Morale;
            if (morale == null) { HideAll(); return; }

            if (morale.ShockPulses.Count > 0)
            {
                for (int i = 0; i < morale.ShockPulses.Count && _active < MaxPulses; i++)
                {
                    var p = morale.ShockPulses[i];
                    _pulses[_active++] = new Pulse
                    {
                        Pos = p.Pos, Radius = p.Radius, Strength = p.Strength, Age = 0f
                    };
                }
                morale.ShockPulses.Clear();
            }

            // Clamp visual time so a hitch (or the first frame after a menu transition) cannot
            // age a just-spawned pulse past its lifetime before a ring is ever created.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            BattleTerrain terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;
            for (int i = 0; i < _active; i++)
            {
                var p = _pulses[i];
                p.Age += dt;
                if (p.Age >= Duration)
                {
                    _active--;
                    _pulses[i] = _pulses[_active];
                    i--;
                    continue;
                }
                _pulses[i] = p;

                float t = p.Age / Duration;
                float radius = p.Radius * Mathf.Lerp(0.28f, 1f, t);
                float alpha = Mathf.Pow(1f - t, 1.3f) * 0.78f;
                float heat = Mathf.Clamp01(p.Strength / 0.18f);
                var color = new Color(1f, Mathf.Lerp(0.68f, 0.34f, heat),
                    Mathf.Lerp(0.36f, 0.16f, heat), alpha);

                var lr = GetRing(i);
                FillRing(lr, p.Pos, radius, terrain);
                lr.startColor = color;
                lr.endColor = color;
                lr.widthMultiplier = Mathf.Lerp(1.20f, 0.35f, t);
                lr.enabled = true;
            }

            HideFrom(_active);
        }

        private void FillRing(LineRenderer lr, Vector3 center, float radius, BattleTerrain terrain)
        {
            lr.positionCount = Segments;
            for (int k = 0; k < Segments; k++)
            {
                float a = k / (float)Segments * Mathf.PI * 2f;
                float x = center.x + Mathf.Cos(a) * radius;
                float z = center.z + Mathf.Sin(a) * radius;
                float y = (terrain != null ? terrain.SampleHeight(new Vector2(x, z)) : 0f) + 0.22f;
                _pts[k] = new Vector3(x, y, z);
            }
            lr.SetPositions(_pts);
        }

        private LineRenderer GetRing(int index)
        {
            while (_pool.Count <= index)
            {
                var go = new GameObject("ShockRing" + _pool.Count);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = true;
                lr.numCornerVertices = 4;
                lr.numCapVertices = 4;
                if (_lineMat == null) _lineMat = new Material(Shader.Find("Sprites/Default"));
                lr.sharedMaterial = _lineMat;
                lr.enabled = false;
                _pool.Add(lr);
            }
            return _pool[index];
        }

        private void HideAll()
        {
            _active = 0;
            HideFrom(0);
        }

        private void HideFrom(int count)
        {
            for (int i = count; i < _pool.Count; i++)
                if (_pool[i] != null) _pool[i].enabled = false;
        }

        private void OnDestroy()
        {
            if (_lineMat != null) Destroy(_lineMat);
            _lineMat = null;
        }
    }
}
