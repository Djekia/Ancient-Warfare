using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Renders active siege battering rams (Roman aries): wheeled timber chassis with rotating
    // iron-rimmed wheels, sloped protective wet-hide penthouse roof, hanging chains, suspended
    // iron-headed battering log synced to gate impacts, pulsing golden pickup ring when uncrewed,
    // and dynamic wood-splinter / dust impact bursts on every ram smash.
    public sealed class SiegeRamView : MonoBehaviour
    {
        private BattleBootstrap _bootstrap;
        private Material _woodMat;
        private Material _ironMat;
        private Material _hideMat;
        private Material _bannerMat;
        private Material _ringMat;
        private readonly List<RamVisual> _visuals = new List<RamVisual>(2);

        private sealed class RamVisual
        {
            public GameObject Root;
            public Transform LogPivot;
            public readonly Transform[] Wheels = new Transform[4];
            public LineRenderer PickupRing;
            public int LastImpactCount;
            public float ImpactFlash;
            public Transform[] Splinters;
            public Vector3[] SplinterVel;
        }

        private void Awake()
        {
            _bootstrap = GetComponentInParent<BattleBootstrap>();
            var shader = Shader.Find("AncientWarfare/TerrainVertexColor")
                ?? Shader.Find("Legacy Shaders/Diffuse")
                ?? Shader.Find("Standard");
            if (shader != null)
            {
                _woodMat = MakeSceneryMat(shader, new Color(0.38f, 0.24f, 0.12f, 1f), 1f);
                _ironMat = MakeSceneryMat(shader, new Color(0.24f, 0.24f, 0.27f, 1f), 7f);
                _hideMat = MakeSceneryMat(shader, new Color(0.26f, 0.20f, 0.15f, 1f), 4f);
                _bannerMat = MakeSceneryMat(shader, new Color(0.68f, 0.14f, 0.12f, 1f), 4f);
            }
            var ringShader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            if (ringShader != null) _ringMat = new Material(ringShader);
        }

        private static Material MakeSceneryMat(Shader shader, Color col, float style)
        {
            var m = new Material(shader);
            if (m.HasProperty("_GroundDetail")) m.SetFloat("_GroundDetail", 0f);
            if (m.HasProperty("_SceneryStyle")) m.SetFloat("_SceneryStyle", style);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_FallbackColor")) m.SetColor("_FallbackColor", col);
            return m;
        }

        private void LateUpdate()
        {
            var sim = _bootstrap != null ? _bootstrap.Sim : null;
            bool show = _bootstrap != null && !_bootstrap.MenuVisible && sim != null && sim.Siege != null
                && sim.Siege.Rams.Count > 0;
            if (!show)
            {
                for (int i = 0; i < _visuals.Count; i++)
                    if (_visuals[i].Root != null) _visuals[i].Root.SetActive(false);
                return;
            }

            var weather = sim.Services?.Weather?.State;
            if (_woodMat != null) TerrainView.ApplyAtmosphere(_woodMat, weather);
            if (_ironMat != null) TerrainView.ApplyAtmosphere(_ironMat, weather);
            if (_hideMat != null) TerrainView.ApplyAtmosphere(_hideMat, weather);
            var rams = sim.Siege.Rams;
            if (_bannerMat != null)
            {
                TerrainView.ApplyAtmosphere(_bannerMat, weather);
                // Match ram pennant color to the besieging army's actual team color.
                int ramTeam = rams[0].Team;
                Color teamCol = new Color(0.68f, 0.14f, 0.12f, 1f);
                var forms = sim.FormationSystem?.Formations;
                if (forms != null)
                {
                    for (int f = 0; f < forms.Count; f++)
                    {
                        if (forms[f] != null && forms[f].Team == ramTeam) { teamCol = forms[f].Color; break; }
                    }
                }
                if (_bannerMat.HasProperty("_Color")) _bannerMat.SetColor("_Color", teamCol);
                if (_bannerMat.HasProperty("_FallbackColor")) _bannerMat.SetColor("_FallbackColor", teamCol);
            }

            float alpha = _bootstrap.Ticker != null ? _bootstrap.Ticker.InterpolationAlpha : 1f;
            var terrain = sim.Services?.Terrain;
            while (_visuals.Count < rams.Count) _visuals.Add(CreateRamVisual(_visuals.Count));

            for (int i = 0; i < _visuals.Count; i++)
            {
                bool active = i < rams.Count && rams[i].Active;
                _visuals[i].Root.SetActive(active);
                if (!active) continue;
                var ram = rams[i];
                var vis = _visuals[i];

                // Smoothly interpolate position & yaw between 20 Hz ticks.
                Vector3 pos = Vector3.Lerp(ram.PrevPosition, ram.Position, alpha);
                float yawDeg = Mathf.LerpAngle(ram.PrevYaw * Mathf.Rad2Deg, ram.Yaw * Mathf.Rad2Deg, alpha);
                vis.Root.transform.position = pos;

                // Align ram gently to local terrain slope so wheels rest naturally on hills/ramps.
                Quaternion yawRot = Quaternion.Euler(0f, yawDeg, 0f);
                if (terrain != null)
                {
                    Vector3 fwd = yawRot * Vector3.forward;
                    float hF = terrain.SampleHeight(new Vector2(pos.x + fwd.x * 1.6f, pos.z + fwd.z * 1.6f));
                    float hB = terrain.SampleHeight(new Vector2(pos.x - fwd.x * 1.6f, pos.z - fwd.z * 1.6f));
                    float pitchDeg = Mathf.Clamp(-Mathf.Atan2(hF - hB, 3.2f) * Mathf.Rad2Deg, -18f, 18f);
                    vis.Root.transform.rotation = yawRot * Quaternion.Euler(pitchDeg, 0f, 0f);
                }
                else
                {
                    vis.Root.transform.rotation = yawRot;
                }

                // Spin wooden spoked wheels proportional to rolled distance.
                float spinDeg = ram.WheelSpin * Mathf.Rad2Deg;
                for (int w = 0; w < 4; w++)
                    if (vis.Wheels[w] != null)
                        vis.Wheels[w].localRotation = Quaternion.Euler(spinDeg, 0f, 90f);

                // Swing heavy iron-capped battering beam forward on impacts.
                if (vis.LogPivot != null)
                {
                    float thrust = ram.Swinging ? Mathf.Sin(ram.SwingPhase) * 0.85f : 0f;
                    vis.LogPivot.localPosition = new Vector3(0f, 1.05f, thrust);
                }

                // Trigger flying wood-splinter & impact burst whenever the ram strikes a gate.
                if (ram.ImpactCount != vis.LastImpactCount)
                {
                    vis.LastImpactCount = ram.ImpactCount;
                    vis.ImpactFlash = 0.65f;
                    ResetSplinters(vis);
                }
                UpdateSplinters(vis, Time.deltaTime);

                // Show pulsing golden pickup ring beneath uncrewed friendly rams so players spot
                // usable siege engines immediately (hidden if abandoned next to a breached gate).
                if (vis.PickupRing != null)
                {
                    bool showRing = !ram.IsCrewed && ram.Team == _bootstrap.PlayerTeam
                        && !sim.Siege.IsNearBreachedGate(new Vector2(ram.Position.x, ram.Position.z), 8.5f);
                    vis.PickupRing.enabled = showRing;
                    if (showRing)
                    {
                        float pulse = 0.55f + 0.35f * Mathf.Sin(Time.unscaledTime * 3.8f);
                        Color rc = new Color(0.95f, 0.78f, 0.30f, pulse);
                        vis.PickupRing.startColor = rc;
                        vis.PickupRing.endColor = rc;
                    }
                }
            }
        }

        private void ResetSplinters(RamVisual vis)
        {
            if (vis.Splinters == null) return;
            for (int i = 0; i < vis.Splinters.Length; i++)
            {
                vis.Splinters[i].gameObject.SetActive(true);
                vis.Splinters[i].localPosition = new Vector3(0f, 1.25f, 3.1f);
                float ang = (i / (float)vis.Splinters.Length) * Mathf.PI * 2f + 0.3f;
                vis.SplinterVel[i] = new Vector3(Mathf.Cos(ang) * (2.6f + (i % 3)),
                    2.4f + (i % 2) * 1.4f, -1.2f - (i % 3) * 0.6f);
            }
        }

        private static void UpdateSplinters(RamVisual vis, float dt)
        {
            if (vis.Splinters == null) return;
            if (vis.ImpactFlash <= 0f)
            {
                for (int i = 0; i < vis.Splinters.Length; i++)
                    if (vis.Splinters[i].gameObject.activeSelf) vis.Splinters[i].gameObject.SetActive(false);
                return;
            }
            vis.ImpactFlash = Mathf.Max(0f, vis.ImpactFlash - dt);
            for (int i = 0; i < vis.Splinters.Length; i++)
            {
                vis.SplinterVel[i] += Vector3.down * (9.5f * dt);
                vis.Splinters[i].localPosition += vis.SplinterVel[i] * dt;
                vis.Splinters[i].Rotate(220f * dt, 180f * dt, 90f * dt);
            }
        }

        private RamVisual CreateRamVisual(int index)
        {
            var root = new GameObject("BatteringRam_" + index);
            root.transform.SetParent(transform, false);
            var vis = new RamVisual { Root = root };

            // Heavy timber chassis frame (2 side rails + 3 crossbars)
            AddPart(root.transform, "RailL", PrimitiveType.Cube, new Vector3(-0.98f, 0.48f, 0f), new Vector3(0.24f, 0.26f, 4.5f), Quaternion.identity, _woodMat);
            AddPart(root.transform, "RailR", PrimitiveType.Cube, new Vector3(0.98f, 0.48f, 0f), new Vector3(0.24f, 0.26f, 4.5f), Quaternion.identity, _woodMat);
            AddPart(root.transform, "CrossF", PrimitiveType.Cube, new Vector3(0f, 0.48f, 1.85f), new Vector3(2.2f, 0.24f, 0.28f), Quaternion.identity, _woodMat);
            AddPart(root.transform, "CrossB", PrimitiveType.Cube, new Vector3(0f, 0.48f, -1.85f), new Vector3(2.2f, 0.24f, 0.28f), Quaternion.identity, _woodMat);

            // 4 iron-rimmed sturdy wheels (stored for continuous rolling spin)
            float[] wx = { -1.16f, 1.16f };
            float[] wz = { -1.42f, 1.42f };
            int wi = 0;
            for (int ix = 0; ix < 2; ix++)
            for (int iz = 0; iz < 2; iz++)
            {
                var wheel = AddPart(root.transform, "Wheel_" + wi, PrimitiveType.Cylinder,
                    new Vector3(wx[ix], 0.48f, wz[iz]), new Vector3(0.96f, 0.16f, 0.96f),
                    Quaternion.Euler(0f, 0f, 90f), _woodMat);
                AddPart(wheel.transform, "Rim", PrimitiveType.Cylinder, Vector3.zero,
                    new Vector3(1.04f, 0.85f, 1.04f), Quaternion.identity, _ironMat);
                vis.Wheels[wi++] = wheel.transform;
            }

            // 4 corner roof posts + protective angled side skirts
            for (int ix = 0; ix < 2; ix++)
            for (int iz = 0; iz < 2; iz++)
                AddPart(root.transform, "Post", PrimitiveType.Cube,
                    new Vector3(wx[ix] * 0.82f, 1.38f, wz[iz] * 1.16f), new Vector3(0.20f, 1.85f, 0.20f),
                    Quaternion.identity, _woodMat);

            // Sloped wet-hide penthouse roof (Rome II testudo-aries fire-resistant hide tarp)
            AddPart(root.transform, "RoofL", PrimitiveType.Cube,
                new Vector3(-0.68f, 2.40f, 0f), new Vector3(1.70f, 0.16f, 4.9f),
                Quaternion.Euler(0f, 0f, 36f), _hideMat);
            AddPart(root.transform, "RoofR", PrimitiveType.Cube,
                new Vector3(0.68f, 2.40f, 0f), new Vector3(1.70f, 0.16f, 4.9f),
                Quaternion.Euler(0f, 0f, -36f), _hideMat);
            AddPart(root.transform, "Ridge", PrimitiveType.Cube,
                new Vector3(0f, 2.92f, 0f), new Vector3(0.26f, 0.22f, 5.0f),
                Quaternion.identity, _ironMat);

            // Faction siege pennant atop the penthouse ridge so rams read clearly from RTS altitude
            AddPart(root.transform, "FlagPole", PrimitiveType.Cylinder,
                new Vector3(0f, 3.85f, -1.6f), new Vector3(0.06f, 1.0f, 0.06f), Quaternion.identity, _woodMat);
            AddPart(root.transform, "FlagCloth", PrimitiveType.Cube,
                new Vector3(0f, 4.45f, -2.05f), new Vector3(0.05f, 0.65f, 0.92f), Quaternion.identity, _bannerMat);

            // Suspended iron-capped battering beam with hanging iron chains
            var logPivot = new GameObject("RamLog").transform;
            logPivot.SetParent(root.transform, false);
            logPivot.localPosition = new Vector3(0f, 1.05f, 0f);
            AddPart(logPivot, "LogShaft", PrimitiveType.Cylinder,
                new Vector3(0f, 0f, 0.30f), new Vector3(0.46f, 2.65f, 0.46f),
                Quaternion.Euler(90f, 0f, 0f), _woodMat);
            AddPart(logPivot, "IronHead", PrimitiveType.Cube,
                new Vector3(0f, 0f, 2.95f), new Vector3(0.64f, 0.64f, 0.78f),
                Quaternion.identity, _ironMat);
            AddPart(logPivot, "ChainF", PrimitiveType.Cylinder,
                new Vector3(0f, 0.90f, 1.15f), new Vector3(0.06f, 0.90f, 0.06f), Quaternion.identity, _ironMat);
            AddPart(logPivot, "ChainB", PrimitiveType.Cylinder,
                new Vector3(0f, 0.90f, -1.15f), new Vector3(0.06f, 0.90f, 0.06f), Quaternion.identity, _ironMat);
            vis.LogPivot = logPivot;

            // Pooled timber impact splinters
            const int nSplinters = 6;
            vis.Splinters = new Transform[nSplinters];
            vis.SplinterVel = new Vector3[nSplinters];
            for (int s = 0; s < nSplinters; s++)
            {
                var sp = AddPart(root.transform, "Splinter_" + s, PrimitiveType.Cube,
                    new Vector3(0f, 1.2f, 3.0f), new Vector3(0.16f, 0.14f, 0.52f),
                    Quaternion.identity, _woodMat);
                sp.SetActive(false);
                vis.Splinters[s] = sp.transform;
            }

            // Ground pickup ring beneath uncrewed rams
            if (_ringMat != null)
            {
                var ringGo = new GameObject("RamPickupRing");
                ringGo.transform.SetParent(root.transform, false);
                var lr = ringGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.loop = true;
                lr.sharedMaterial = _ringMat;
                lr.widthMultiplier = 0.18f;
                const int seg = 28;
                lr.positionCount = seg;
                for (int k = 0; k < seg; k++)
                {
                    float a = k / (float)seg * Mathf.PI * 2f;
                    lr.SetPosition(k, new Vector3(Mathf.Cos(a) * 3.2f, 0.22f, Mathf.Sin(a) * 3.2f));
                }
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                vis.PickupRing = lr;
            }

            return vis;
        }

        private static GameObject AddPart(Transform parent, string name, PrimitiveType kind,
            Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
        {
            var go = GameObject.CreatePrimitive(kind);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }
            return go;
        }

        private void OnDestroy()
        {
            if (_woodMat != null) Destroy(_woodMat);
            if (_ironMat != null) Destroy(_ironMat);
            if (_hideMat != null) Destroy(_hideMat);
            if (_bannerMat != null) Destroy(_bannerMat);
            if (_ringMat != null) Destroy(_ringMat);
        }
    }
}
