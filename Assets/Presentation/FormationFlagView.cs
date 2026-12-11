using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // World-space faction war banner above every living formation: tapered wooden pole with a
    // bronze finial plus a swallowtail-notched cloth banner driven by multi-harmonic travelling
    // wind waves and dynamic fold shading. Uses 4 phase-shifted shared waving meshes so an entire
    // army animates smoothly with near-zero CPU cost.
    public sealed class FormationFlagView : MonoBehaviour
    {
        private const float PoleHeight = 6.5f;
        private const float FlagWidth = 3.7f;
        private const float FlagHeight = 2.05f;
        private const float PoleWidth = 0.085f;

        private const int SegX = 10;
        private const int SegY = 5;
        private const int PhaseVariants = 4;

        private sealed class FlagSlot
        {
            public GameObject Root;
            public LineRenderer Pole;
            public MeshFilter ClothFilter;
            public MeshRenderer Cloth;
            public Transform ClothTransform;
        }

        private readonly List<FlagSlot> _slots = new List<FlagSlot>();
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        private BattleBootstrap _b;
        private Mesh[] _waveMeshes;
        private Vector3[] _baseVerts;
        private Vector3[] _workVerts;
        private Color[] _workColors;
        private Material _poleMaterial;

        private void Awake()
        {
            _b = GetComponentInParent<BattleBootstrap>();
            BuildWaveMeshes();
            var poleShader = Shader.Find("Sprites/Default");
            if (poleShader != null) _poleMaterial = new Material(poleShader);
        }

        private void LateUpdate()
        {
            if (_b == null || _b.Sim == null || _b.Sim.FormationSystem == null || _b.MenuVisible
                || _b.Flow == null || _b.Flow.IsEnd())
            {
                HideFrom(0);
                return;
            }

            // Modulate wave speed & amplitude gently with live battlefield wind.
            float wind = 1.0f;
            if (_b.Sim.Services != null && _b.Sim.Services.Weather != null)
                wind = Mathf.Clamp(0.85f + _b.Sim.Services.Weather.WindStrength() * 0.12f, 0.75f, 1.85f);

            UpdateWaveMeshes(Time.unscaledTime, wind);

            var forms = _b.Sim.FormationSystem.Formations;
            var terrain = _b.Sim.Services != null ? _b.Sim.Services.Terrain : null;
            Camera cam = _b.Camera != null ? _b.Camera.GetComponent<Camera>() : Camera.main;
            Vector3 viewFwd = cam != null ? cam.transform.forward : Vector3.forward;
            Quaternion faceCam = Quaternion.LookRotation(-viewFwd, Vector3.up);
            float t = Time.unscaledTime;

            int used = 0;
            for (int fid = 0; fid < forms.Count; fid++)
            {
                FormationData form = forms[fid];
                if (form == null) continue;
                LiveBounds bounds = _b.Sim.FormationLiveBounds(fid);
                if (bounds.Alive <= 0) continue;

                FlagSlot slot = GetSlot(used++);
                float ground = terrain != null
                    ? terrain.SampleHeight(new Vector2(bounds.Center.x, bounds.Center.z)) : 0f;
                Vector3 basePos = new Vector3(bounds.Center.x, ground + 0.05f, bounds.Center.z);
                Vector3 top = basePos + Vector3.up * PoleHeight;

                slot.Root.SetActive(true);
                slot.Pole.enabled = true;
                slot.Pole.SetPosition(0, basePos);
                slot.Pole.SetPosition(1, top);

                string factionId = _b.FactionForTeam(form.Team);
                Material mat = MaterialFor(factionId);
                slot.Cloth.sharedMaterial = mat;
                slot.Cloth.enabled = mat != null;
                slot.ClothFilter.sharedMesh = _waveMeshes[fid % PhaseVariants];

                float sway = Mathf.Sin(t * 1.9f * wind + fid * 1.3f) * 4.5f;
                slot.ClothTransform.position = top + Vector3.down * (FlagHeight * 0.5f + 0.16f);
                slot.ClothTransform.rotation = faceCam * Quaternion.Euler(0f, sway, 0f);
                slot.ClothTransform.localScale = new Vector3(FlagWidth, FlagHeight, 1f);
            }
            HideFrom(used);
        }

        private void BuildWaveMeshes()
        {
            int cols = SegX + 1;
            int rows = SegY + 1;
            int vCount = cols * rows;
            _baseVerts = new Vector3[vCount];
            _workVerts = new Vector3[vCount];
            _workColors = new Color[vCount];
            var uvs = new Vector2[vCount];

            // Swallowtail-tapered ancient banner form: pinned at x=0 (pole), gentle taper toward
            // the fly end, with a classic V-notch cut into the trailing edge.
            for (int r = 0; r < rows; r++)
            {
                float v = r / (float)SegY;             // 0 (bottom) .. 1 (top)
                float centered = v - 0.5f;             // -0.5 .. +0.5
                float centerProx = 1f - Mathf.Clamp01(Mathf.Abs(centered) * 2f); // 1 at midline, 0 at edges
                for (int c = 0; c < cols; c++)
                {
                    float u = c / (float)SegX;         // 0 (hoist/pole) .. 1 (fly tip)
                    // Swallowtail V-cut indents the trailing edge inward near the midline.
                    float notch = centerProx * 0.16f * Mathf.Pow(u, 3f);
                    float x = u - notch;
                    // Subtle graceful pennant taper toward the fly edge.
                    float taper = Mathf.Lerp(1.0f, 0.88f, u * u);
                    float y = centered * taper;
                    int idx = r * cols + c;
                    _baseVerts[idx] = new Vector3(x, y, 0f);
                    uvs[idx] = new Vector2(u, v);
                    _workColors[idx] = Color.white;
                }
            }

            // Double-sided triangles so flags remain visible from any camera angle.
            var tris = new List<int>(SegX * SegY * 12);
            for (int r = 0; r < SegY; r++)
            {
                for (int c = 0; c < SegX; c++)
                {
                    int a = r * cols + c;
                    int b = a + 1;
                    int d = a + cols;
                    int e = d + 1;
                    // Front
                    tris.Add(a); tris.Add(d); tris.Add(b);
                    tris.Add(b); tris.Add(d); tris.Add(e);
                    // Back
                    tris.Add(a); tris.Add(b); tris.Add(d);
                    tris.Add(b); tris.Add(e); tris.Add(d);
                }
            }
            int[] triArray = tris.ToArray();

            _waveMeshes = new Mesh[PhaseVariants];
            for (int p = 0; p < PhaseVariants; p++)
            {
                var m = new Mesh { name = "FormationFlagWave_" + p };
                m.MarkDynamic();
                m.vertices = (Vector3[])_baseVerts.Clone();
                m.uv = uvs;
                m.colors = (Color[])_workColors.Clone();
                m.triangles = triArray;
                m.RecalculateNormals();
                m.bounds = new Bounds(new Vector3(0.5f, 0f, 0f), new Vector3(1.4f, 1.4f, 1.2f));
                _waveMeshes[p] = m;
            }
        }

        private void UpdateWaveMeshes(float time, float wind)
        {
            int cols = SegX + 1;
            int rows = SegY + 1;
            float speed = 4.2f * wind;
            float amp = 0.22f * Mathf.Clamp(wind, 0.8f, 1.4f);

            for (int p = 0; p < PhaseVariants; p++)
            {
                float phase = p * (Mathf.PI * 0.5f) + 0.37f * p;
                for (int r = 0; r < rows; r++)
                {
                    float v = r / (float)SegY;
                    for (int c = 0; c < cols; c++)
                    {
                        int idx = r * cols + c;
                        Vector3 bv = _baseVerts[idx];
                        float u = c / (float)SegX;
                        float pin = Mathf.Pow(u, 1.35f);

                        // Primary travelling wind wave + secondary diagonal cloth ripple.
                        float primaryArg = u * 5.4f - time * speed + phase;
                        float rippleArg = u * 10.8f - time * (speed * 1.85f) + v * 2.8f + phase;
                        float z = (Mathf.Sin(primaryArg) * amp + Mathf.Sin(rippleArg) * (amp * 0.28f)) * pin;
                        float droop = -0.09f * (u * u) + Mathf.Cos(primaryArg) * 0.045f * pin;

                        _workVerts[idx] = new Vector3(bv.x, bv.y + droop, z);

                        // Subtle dynamic cloth-fold shading: crests brighten, troughs shade.
                        float fold = Mathf.Cos(primaryArg) * 0.14f + Mathf.Cos(rippleArg) * 0.05f;
                        float shade = Mathf.Clamp(0.92f + fold * pin, 0.72f, 1.06f);
                        // Slight gold-warmth trim along top/bottom hem.
                        bool hem = r == 0 || r == SegY;
                        _workColors[idx] = hem
                            ? new Color(shade * 0.96f, shade * 0.90f, shade * 0.74f, 1f)
                            : new Color(shade, shade, shade, 1f);
                    }
                }
                Mesh m = _waveMeshes[p];
                m.vertices = _workVerts;
                m.colors = _workColors;
            }
        }

        private Material MaterialFor(string factionId)
        {
            if (string.IsNullOrEmpty(factionId)) return null;
            if (_materials.TryGetValue(factionId, out Material mat)) return mat;
            Texture2D tex = FactionFlagTextures.Get(factionId);
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Texture");
            if (shader == null || tex == null) return null;
            mat = new Material(shader) { mainTexture = tex };
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            _materials[factionId] = mat;
            return mat;
        }

        private FlagSlot GetSlot(int index)
        {
            while (_slots.Count <= index)
            {
                var root = new GameObject("FormationFlag" + _slots.Count);
                root.transform.SetParent(transform, false);

                var pole = root.AddComponent<LineRenderer>();
                pole.useWorldSpace = true;
                pole.positionCount = 2;
                pole.widthMultiplier = PoleWidth;
                pole.numCapVertices = 2;
                pole.sharedMaterial = _poleMaterial;
                pole.startColor = new Color(0.28f, 0.18f, 0.09f, 1f);
                pole.endColor = new Color(0.78f, 0.62f, 0.28f, 1f); // bronze spear finial tip
                pole.shadowCastingMode = ShadowCastingMode.Off;
                pole.receiveShadows = false;

                var clothGo = new GameObject("Cloth");
                clothGo.transform.SetParent(root.transform, false);
                var filter = clothGo.AddComponent<MeshFilter>();
                filter.sharedMesh = _waveMeshes[0];
                var renderer = clothGo.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                _slots.Add(new FlagSlot
                {
                    Root = root, Pole = pole, ClothFilter = filter,
                    Cloth = renderer, ClothTransform = clothGo.transform
                });
            }
            return _slots[index];
        }

        private void HideFrom(int first)
        {
            for (int i = first; i < _slots.Count; i++)
            {
                if (_slots[i].Root != null) _slots[i].Root.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (_waveMeshes != null)
                for (int i = 0; i < _waveMeshes.Length; i++)
                    if (_waveMeshes[i] != null) Destroy(_waveMeshes[i]);
            if (_poleMaterial != null) Destroy(_poleMaterial);
            foreach (var mat in _materials.Values) if (mat != null) Destroy(mat);
            _materials.Clear();
        }
    }
}
