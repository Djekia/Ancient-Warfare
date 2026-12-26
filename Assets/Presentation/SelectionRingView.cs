using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // LineRenderer rings around every selected living own formation. One pooled ring GameObject per
    // selection; no per-soldier objects.
    public class SelectionRingView : MonoBehaviour
    {
        private static readonly Color Gold = new Color(0.95f, 0.80f, 0.35f, 0.55f);
        private const int Segments = 48;
        private const float RadiusPad = 0.4f;
        private const float MinRadius = 0.9f;
        private const float BaseAlpha = 0.55f;
        private const float PulsePeriod = 1.5f;
        private const float RingWidth = 0.09f;

        private readonly List<LineRenderer> _pool = new List<LineRenderer>();
        private readonly Vector3[] _pts = new Vector3[Segments];
        private Material _lineMat;
        private BattleBootstrap _b;

        void Awake() => _b = GetComponentInParent<BattleBootstrap>();

        void LateUpdate()
        {
            if (_b == null || _b.Sim == null || _b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd()) { SetActiveCount(0); return; }

            int used = 0;
            var selected = _b.SelectedFormations;
            for (int s = 0; s < selected.Count; s++)
            {
                int fid = selected[s];
                LiveBounds b = _b.Sim.FormationLiveBounds(fid);
                if (b.Alive == 0) continue;
                LineRenderer lr = EnsureRing(used);
                DrawRing(lr, fid, b);
                used++;
            }
            SetActiveCount(used);
        }

        private void DrawRing(LineRenderer lr, int fid, LiveBounds b)
        {
            Vector3 center = b.Center;
            float r = Mathf.Max(MinRadius, b.Radius + RadiusPad);
            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;

            for (int k = 0; k < Segments; k++)
            {
                float a = k / (float)Segments * Mathf.PI * 2f;
                float x = center.x + Mathf.Cos(a) * r;
                float z = center.z + Mathf.Sin(a) * r;
                float y = terrain != null ? terrain.SampleHeight(new Vector2(x, z)) : 0f;
                _pts[k] = new Vector3(x, y + 0.12f, z);
            }

            lr.positionCount = Segments;
            lr.SetPositions(_pts);
            Color c = Pulse(Gold);
            lr.startColor = c;
            lr.endColor = c;
            lr.enabled = true;
        }

        // Very subtle slow breathing pulse: +/-10% alpha around the base.
        private static Color Pulse(Color baseColor)
        {
            float t = Mathf.Sin(Time.unscaledTime * (Mathf.PI * 2f / PulsePeriod));
            Color c = baseColor;
            c.a = BaseAlpha * (1f + 0.1f * t);
            return c;
        }

        private LineRenderer EnsureRing(int index)
        {
            while (_pool.Count <= index)
            {
                var go = new GameObject("SelectionRing_" + _pool.Count);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = true;
                lr.positionCount = Segments;
                lr.widthMultiplier = RingWidth;
                lr.numCornerVertices = 4;
                lr.numCapVertices = 4;
                if (_lineMat == null) _lineMat = new Material(Shader.Find("Sprites/Default"));
                lr.sharedMaterial = _lineMat;
                lr.startColor = Gold;
                lr.endColor = Gold;
                lr.enabled = false;
                _pool.Add(lr);
            }
            return _pool[index];
        }

        private void SetActiveCount(int count)
        {
            for (int i = 0; i < _pool.Count; i++) _pool[i].enabled = i < count;
        }

        void OnDestroy()
        {
            if (_lineMat != null) Destroy(_lineMat);
            _lineMat = null;
        }
    }
}
