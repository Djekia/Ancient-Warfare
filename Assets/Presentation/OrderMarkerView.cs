using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // LineRenderer ring at each selected formation's order target (move = green, attack = red).
    // Attack targets get an extra larger red ring on the enemy so the order is readable for the
    // whole group, and each selected formation gets a short direction tick pointing from its
    // live center toward the target. Pooled rings/ticks, no per-soldier objects, no per-frame
    // allocation (shared, reused point buffers).
    public class OrderMarkerView : MonoBehaviour
    {
        private const int Segments = 32;
        private const int MaxRings = 24;
        private const int MaxTicks = 24;

        // Direction ticks read a notch thicker/brighter than the rings they point from.
        private static readonly Color MoveTickColor = new Color(0.42f, 0.85f, 0.48f, 0.85f);
        private static readonly Color AttackTickColor = new Color(0.92f, 0.42f, 0.36f, 0.85f);

        // Subtle shared breathing pulse so markers read as alive without shouting.
        private const float PulsePeriod = 1.5f;
        private const float PulseAmplitude = 0.10f;

        private readonly List<LineRenderer> _pool = new List<LineRenderer>();
        private readonly List<LineRenderer> _tickPool = new List<LineRenderer>();
        private readonly Vector3[] _pts = new Vector3[Segments];
        private readonly Vector3[] _tickPts = new Vector3[2];
        private readonly HashSet<int> _seenTargets = new HashSet<int>();
        private Material _lineMat;
        private BattleBootstrap _b;
        private bool _ready;

        void Awake()
        {
            _b = Object.FindAnyObjectByType<BattleBootstrap>();
            if (_b == null) return;
            _ready = true;
        }

        void LateUpdate()
        {
            if (!_ready || _b == null || _b.Sim == null || _b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd())
            {
                SetActive(0);
                SetTickActive(0);
                return;
            }

            var forms = _b.Sim.FormationSystem.Formations;
            var sel = _b.SelectedFormations;
            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;

            int used = 0;
            int ticks = 0;
            // One order ring + one direction tick per selected formation, plus one target ring
            // per distinct attack target.
            var seenTargets = _seenTargets;
            seenTargets.Clear();
            for (int i = 0; i < sel.Count; i++)
            {
                int fid = sel[i];
                if (fid < 0 || fid >= forms.Count) continue;
                FormationData f = forms[fid];

                bool isRamCrew = f.RamId >= 0 && _b.Sim.Siege != null && f.RamId < _b.Sim.Siege.Rams.Count;
                bool isPendingRam = f.PendingRamId >= 0 && _b.Sim.Siege != null && f.PendingRamId < _b.Sim.Siege.Rams.Count;
                bool isGateAssault = f.SiegeGateId >= 0;
                if (!f.HasOrder && !isRamCrew) continue;

                bool attack = f.AttackTargetId >= 0 || isGateAssault;
                bool siegeOrder = isRamCrew || isPendingRam || isGateAssault;
                Vector3 t = f.OrderTarget;
                if (isRamCrew)
                {
                    var ram = _b.Sim.Siege.Rams[f.RamId];
                    var st = _b.Sim.Services?.Structures;
                    if (st != null && st.IsGate(ram.TargetGateId) && !st.IsBreached(ram.TargetGateId))
                    {
                        Vector2 gp = st.GatePosition(ram.TargetGateId);
                        float gy = terrain != null ? terrain.SampleHeight(gp) : 0f;
                        t = new Vector3(gp.x, gy, gp.y);
                    }
                    else continue;
                }

                // Order ring at the destination.
                if (used < MaxRings)
                {
                    var lr = GetRing(used++);
                    float r = siegeOrder ? 2.4f : (attack ? 1.3f : 1.0f);
                    FillRing(lr, t, r, terrain);
                    Color c = siegeOrder ? Pulse(new Color(0.95f, 0.72f, 0.22f, 0.78f))
                            : attack ? Pulse(new Color(0.85f, 0.36f, 0.31f, 0.55f))
                                     : Pulse(new Color(0.40f, 0.80f, 0.45f, 0.55f));
                    lr.startColor = c;
                    lr.endColor = c;
                    lr.widthMultiplier = siegeOrder ? 0.16f : (attack ? 0.12f : 0.10f);
                    lr.enabled = true;
                }

                // Direction tick: short segment from the formation toward its target so the
                // order reads at a glance even when ring and formation overlap on screen.
                if (ticks < MaxTicks)
                {
                    LiveBounds b = _b.Sim.FormationLiveBounds(fid);
                    if (b.Alive > 0)
                    {
                        Vector3 c0 = b.Center;
                        Vector3 dir = new Vector3(t.x - c0.x, 0f, t.z - c0.z);
                        float len = dir.magnitude;
                        if (len > 0.05f)
                        {
                            dir /= len;
                            float tickLen = Mathf.Min(2.6f, Mathf.Max(0.7f, len * 0.22f));
                            float start = Mathf.Min(b.Radius + 0.6f, Mathf.Max(0.4f, len * 0.30f));
                            if (start + tickLen > len) tickLen = Mathf.Max(0.5f, len - start);
                            var lr = GetTick(ticks++);
                            lr.positionCount = 2;
                            for (int k = 0; k < 2; k++)
                            {
                                float d = start + k * tickLen;
                                float x = c0.x + dir.x * d;
                                float z = c0.z + dir.z * d;
                                float y = terrain != null ? terrain.SampleHeight(new Vector2(x, z)) : 0f;
                                _tickPts[k] = new Vector3(x, y + 0.18f, z);
                            }
                            lr.SetPositions(_tickPts);
                            Color tc = Pulse(attack ? AttackTickColor : MoveTickColor);
                            lr.startColor = tc;
                            lr.endColor = tc;
                            lr.widthMultiplier = attack ? 0.16f : 0.14f;
                            lr.enabled = true;
                        }
                    }
                }

                // Extra red ring on the attack target itself (once per target).
                if (attack && f.AttackTargetId >= 0 && f.AttackTargetId < forms.Count && seenTargets.Add(f.AttackTargetId))
                {
                    if (used < MaxRings)
                    {
                        var lr = GetRing(used++);
                        LiveBounds b = _b.Sim.FormationLiveBounds(f.AttackTargetId);
                        Vector3 c0 = b.Center;
                        float r = Mathf.Max(1.8f, b.Radius + 0.4f);
                        FillRing(lr, c0, r, terrain, 0.16f);
                        Color c = Pulse(new Color(0.88f, 0.34f, 0.28f, 0.55f));
                        lr.startColor = c;
                        lr.endColor = c;
                        lr.widthMultiplier = 0.13f;
                        lr.enabled = true;
                    }
                }
            }
            SetActive(used);
            SetTickActive(ticks);
        }

        private void FillRing(LineRenderer lr, Vector3 center, float radius, BattleTerrain terrain, float yOffset = 0.12f)
        {
            lr.positionCount = Segments;
            for (int k = 0; k < Segments; k++)
            {
                float a = k / (float)Segments * Mathf.PI * 2f;
                float x = center.x + Mathf.Cos(a) * radius;
                float z = center.z + Mathf.Sin(a) * radius;
                float y = terrain != null ? terrain.SampleHeight(new Vector2(x, z)) : 0f;
                _pts[k] = new Vector3(x, y + yOffset, z);
            }
            lr.SetPositions(_pts);
        }

        // Subtle slow breathing pulse: +/-10% alpha, ~1.5s period.
        private static Color Pulse(Color baseColor)
        {
            float t = Mathf.Sin(Time.unscaledTime * (Mathf.PI * 2f / PulsePeriod));
            baseColor.a = baseColor.a * (1f + PulseAmplitude * t);
            return baseColor;
        }

        private Material EnsureLineMaterial()
        {
            if (_lineMat == null) _lineMat = new Material(Shader.Find("Sprites/Default"));
            return _lineMat;
        }

        private LineRenderer GetRing(int index)
        {
            while (_pool.Count <= index)
            {
                var go = new GameObject("OrderRing" + _pool.Count);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = true;
                lr.numCornerVertices = 4;
                lr.numCapVertices = 4;
                lr.sharedMaterial = EnsureLineMaterial();
                lr.enabled = false;
                _pool.Add(lr);
            }
            return _pool[index];
        }

        private void SetActive(int count)
        {
            for (int i = 0; i < _pool.Count; i++)
                _pool[i].enabled = i < count;
        }

        // Direction-tick pool: one straight 2-point line per selected formation, created lazily
        // and reused (same pooling discipline as the rings; no per-frame allocation).
        private LineRenderer GetTick(int index)
        {
            while (_tickPool.Count <= index)
            {
                var go = new GameObject("OrderTick" + _tickPool.Count);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = false;
                lr.sharedMaterial = EnsureLineMaterial();
                lr.enabled = false;
                _tickPool.Add(lr);
            }
            return _tickPool[index];
        }

        private void SetTickActive(int count)
        {
            for (int i = 0; i < _tickPool.Count; i++)
                _tickPool[i].enabled = i < count;
        }

        void OnDestroy()
        {
            if (_lineMat != null) Destroy(_lineMat);
            _lineMat = null;
        }
    }
}
