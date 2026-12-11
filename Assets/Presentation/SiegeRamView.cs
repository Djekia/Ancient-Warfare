using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Renders active siege battering rams (Roman aries): wheeled timber chassis, sloped
    // protective plank shed roof, and a suspended iron-headed battering log that swings
    // dynamically during gate impacts.
    public sealed class SiegeRamView : MonoBehaviour
    {
        private BattleBootstrap _bootstrap;
        private Material _woodMat;
        private Material _ironMat;
        private readonly List<RamVisual> _visuals = new List<RamVisual>(2);

        private sealed class RamVisual
        {
            public GameObject Root;
            public Transform LogPivot;
        }

        private void Awake()
        {
            _bootstrap = GetComponentInParent<BattleBootstrap>();
            var shader = Shader.Find("AncientWarfare/TerrainVertexColor")
                ?? Shader.Find("Legacy Shaders/Diffuse")
                ?? Shader.Find("Standard");
            if (shader != null)
            {
                _woodMat = new Material(shader);
                if (_woodMat.HasProperty("_GroundDetail")) _woodMat.SetFloat("_GroundDetail", 0f);
                if (_woodMat.HasProperty("_Color")) _woodMat.SetColor("_Color", new Color(0.36f, 0.23f, 0.12f, 1f));
                if (_woodMat.HasProperty("_FallbackColor")) _woodMat.SetColor("_FallbackColor", new Color(0.36f, 0.23f, 0.12f, 1f));

                _ironMat = new Material(shader);
                if (_ironMat.HasProperty("_GroundDetail")) _ironMat.SetFloat("_GroundDetail", 0f);
                if (_ironMat.HasProperty("_Color")) _ironMat.SetColor("_Color", new Color(0.45f, 0.47f, 0.50f, 1f));
                if (_ironMat.HasProperty("_FallbackColor")) _ironMat.SetColor("_FallbackColor", new Color(0.45f, 0.47f, 0.50f, 1f));
            }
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

            var rams = sim.Siege.Rams;
            while (_visuals.Count < rams.Count) _visuals.Add(CreateRamVisual(_visuals.Count));

            for (int i = 0; i < _visuals.Count; i++)
            {
                bool active = i < rams.Count && rams[i].Active;
                _visuals[i].Root.SetActive(active);
                if (!active) continue;
                var ram = rams[i];
                _visuals[i].Root.transform.position = ram.Position;
                _visuals[i].Root.transform.rotation = Quaternion.Euler(0f, ram.Yaw * Mathf.Rad2Deg, 0f);
                if (_visuals[i].LogPivot != null)
                {
                    float thrust = ram.Swinging ? Mathf.Sin(ram.SwingPhase) * 0.65f : 0f;
                    _visuals[i].LogPivot.localPosition = new Vector3(0f, 1.05f, thrust);
                }
            }
        }

        private RamVisual CreateRamVisual(int index)
        {
            var root = new GameObject("BatteringRam_" + index);
            root.transform.SetParent(transform, false);

            // Base timber chassis frame (2 side rails + 2 crossbars)
            AddPart(root.transform, "RailL", PrimitiveType.Cube, new Vector3(-0.95f, 0.45f, 0f), new Vector3(0.22f, 0.24f, 4.2f), Quaternion.identity, _woodMat);
            AddPart(root.transform, "RailR", PrimitiveType.Cube, new Vector3(0.95f, 0.45f, 0f), new Vector3(0.22f, 0.24f, 4.2f), Quaternion.identity, _woodMat);
            AddPart(root.transform, "CrossF", PrimitiveType.Cube, new Vector3(0f, 0.45f, 1.75f), new Vector3(2.1f, 0.22f, 0.25f), Quaternion.identity, _woodMat);
            AddPart(root.transform, "CrossB", PrimitiveType.Cube, new Vector3(0f, 0.45f, -1.75f), new Vector3(2.1f, 0.22f, 0.25f), Quaternion.identity, _woodMat);

            // 4 sturdy spoked wooden wheels
            float[] wx = { -1.12f, 1.12f };
            float[] wz = { -1.35f, 1.35f };
            for (int ix = 0; ix < 2; ix++)
            for (int iz = 0; iz < 2; iz++)
                AddPart(root.transform, "Wheel", PrimitiveType.Cylinder,
                    new Vector3(wx[ix], 0.48f, wz[iz]), new Vector3(0.92f, 0.14f, 0.92f),
                    Quaternion.Euler(0f, 0f, 90f), _woodMat);

            // 4 corner roof posts
            for (int ix = 0; ix < 2; ix++)
            for (int iz = 0; iz < 2; iz++)
                AddPart(root.transform, "Post", PrimitiveType.Cube,
                    new Vector3(wx[ix] * 0.84f, 1.35f, wz[iz] * 1.15f), new Vector3(0.18f, 1.75f, 0.18f),
                    Quaternion.identity, _woodMat);

            // Sloped protective wooden penthouse roof (A-frame planks)
            AddPart(root.transform, "RoofL", PrimitiveType.Cube,
                new Vector3(-0.62f, 2.38f, 0f), new Vector3(1.55f, 0.14f, 4.6f),
                Quaternion.Euler(0f, 0f, 34f), _woodMat);
            AddPart(root.transform, "RoofR", PrimitiveType.Cube,
                new Vector3(0.62f, 2.38f, 0f), new Vector3(1.55f, 0.14f, 4.6f),
                Quaternion.Euler(0f, 0f, -34f), _woodMat);
            AddPart(root.transform, "Ridge", PrimitiveType.Cube,
                new Vector3(0f, 2.82f, 0f), new Vector3(0.24f, 0.20f, 4.7f),
                Quaternion.identity, _ironMat);

            // Suspended iron-capped battering log (swings along local Z)
            var logPivot = new GameObject("RamLog").transform;
            logPivot.SetParent(root.transform, false);
            logPivot.localPosition = new Vector3(0f, 1.05f, 0f);
            AddPart(logPivot, "LogShaft", PrimitiveType.Cylinder,
                new Vector3(0f, 0f, 0.25f), new Vector3(0.42f, 2.45f, 0.42f),
                Quaternion.Euler(90f, 0f, 0f), _woodMat);
            AddPart(logPivot, "IronHead", PrimitiveType.Cube,
                new Vector3(0f, 0f, 2.75f), new Vector3(0.56f, 0.56f, 0.68f),
                Quaternion.identity, _ironMat);

            return new RamVisual { Root = root, LogPivot = logPivot };
        }

        private static void AddPart(Transform parent, string name, PrimitiveType kind,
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
        }

        private void OnDestroy()
        {
            if (_woodMat != null) Destroy(_woodMat);
            if (_ironMat != null) Destroy(_ironMat);
        }
    }
}
