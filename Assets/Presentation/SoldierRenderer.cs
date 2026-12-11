using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Presentation only: draws every living soldier with GPU instancing (no GameObject per
    // soldier). DrawMeshInstanced per mesh and pose, plus an extra
    // instanced blob-shadow draw; per-instance formation color and per-instance atlas window
    // (faction + class cloth). Reads the sim snapshot and interpolates prev->cur with the
    // ticker's alpha. Ported from soldier_multimesh_renderer.gd, but batched for arbitrarily
    // large armies. All per-frame buffers are preallocated and reused; the only per-class work
    // is an index bump and, at most, one flush per 1023 soldiers.
    public class SoldierRenderer : MonoBehaviour
    {
        private const int BATCH = 1023; // Unity instancing batch ceiling
        private const int CLASS_COUNT = 3; // UnitClass: Infantry, Cavalry, Archer

        // DrawMeshInstanced frustum-culls each batch against the MESH's own bounds, not the
        // instance positions. The class meshes are ~2-unit primitives at the origin, so without
        // this battlefield-sized override the whole army (and its shadows) vanishes the moment
        // the camera looks away from the origin — the "map goes flat/2D mid-battle" regression.
        private static readonly Bounds InstancedBounds = new Bounds(Vector3.zero, new Vector3(600f, 80f, 600f));

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int TexSTId = Shader.PropertyToID("_TexST");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int TeamTintId = Shader.PropertyToID("_TeamTint");

        private Mesh[] _meshes; // per UnitClass, built once by SoldierMeshFactory
        private Mesh _shadowMesh;
        private Material _mat;
        private Material _shadowMat;
        private UnitModelRenderer _unitModels;
        private readonly MaterialPropertyBlock[] _mpbs = new MaterialPropertyBlock[CLASS_COUNT];
        private readonly Matrix4x4[][] _matrices = NewBatchArrays<Matrix4x4>();
        private readonly Matrix4x4[] _shadowMatrices = new Matrix4x4[BATCH];
        private readonly Vector4[][] _colors = NewBatchArrays<Vector4>();
        private readonly Vector4[][] _uvst = NewBatchArrays<Vector4>();
        private readonly Vector4[][] _teamTint = NewBatchArrays<Vector4>();
        private readonly int[] _batchCount = new int[CLASS_COUNT]; // one cursor per class, isolated buffers
        private int _shadowCount;

        // Class cursors must never share writable instance buffers.
        private static T[][] NewBatchArrays<T>()
        {
            var a = new T[CLASS_COUNT][];
            for (int i = 0; i < CLASS_COUNT; i++) a[i] = new T[BATCH];
            return a;
        }
        private bool _ready;
        private bool _atlasReady;
        private BattleBootstrap _bootstrap;
        private string _meshFactionId = "";

        // The fallback meshes share the equipment kit from the
        // player's configured faction and is rebuilt only when the faction actually changes
        // (custom battle / restart), never per frame. Both armies share the silhouette; their
        // faction/class atlas windows and team colours keep the sides distinct.
        private void EnsureMeshes(string factionId)
        {
            string id = string.IsNullOrEmpty(factionId) ? "rome" : factionId;
            if (_meshes != null && _meshFactionId == id) return;
            if (_meshes != null)
                for (int i = 0; i < _meshes.Length; i++)
                    if (_meshes[i] != null) Destroy(_meshes[i]);
            _meshes = new Mesh[CLASS_COUNT];
            _meshes[(int)UnitClass.Infantry] = SoldierMeshFactory.BuildInfantry(id);
            _meshes[(int)UnitClass.Cavalry] = SoldierMeshFactory.BuildCavalry(id);
            _meshes[(int)UnitClass.Archer] = SoldierMeshFactory.BuildArcher(id);
            for (int i = 0; i < CLASS_COUNT; i++) _meshes[i].bounds = InstancedBounds;
            _meshFactionId = id;
        }

        // Per-formation style cache. Formation ids are stable and only grow, so this is filled
        // once per formation and reused every frame (no per-frame allocations). Also caches the
        // unit class so the per-soldier mesh pick is an array read.
        private Vector4[] _styleCache = new Vector4[0];
        private int[] _classCache = new int[0];
        private bool _styleValid;
        private int _styleDirtyCount = -1;

        public float ModelLodDistance = 75f;
        [Tooltip("Extra lift above the terrain sample; class meshes pivot at the feet, so 0.")]
        public float HeightOffset = 0f;
        // Larger than the original 0.32 x 0.85 silhouette so formations read as troops rather
        // than dots at the strategic camera distance. Purely visual: slot spacing and every
        // gameplay distance stay untouched.
        public Vector3 SoldierScale = new Vector3(0.60f, 1.42f, 0.60f);
        public Color RoutingTint = Color.white;
        [Range(0f, 1f)] public float RoutingBlend = 0.6f;
        [Tooltip("Grounded contact shadow disc: XZ diameter scale, lift above terrain, cool-dark tint.")]
        public Vector3 ShadowScale = new Vector3(0.84f, 1f, 0.84f);
        public Vector3 CavalryShadowScale = new Vector3(1.12f, 1f, 1.56f);
        public float ShadowLift = 0.025f;
        public Color ShadowColor = new Color(0.04f, 0.05f, 0.08f, 0.44f);
        public Color ContactShadowColor = new Color(0.04f, 0.05f, 0.08f, 0.34f);

        public void Initialize()
        {
            if (_ready) return;
            _bootstrap = GetComponentInParent<BattleBootstrap>();
            EnsureMeshes(_bootstrap != null ? _bootstrap.FactionA : null);
            _shadowMesh = SoldierMeshFactory.BuildShadowDisc();
            _shadowMesh.bounds = InstancedBounds;

            var shader = Shader.Find("AncientWarfare/InstancedSoldier");
            // Defensive chain: if the custom instanced shader is ever missing/stripped, fall back to
            // an instanced built-in so soldiers still render (flat-coloured) instead of vanishing.
            if (shader == null) shader = Shader.Find("Legacy Shaders/Diffuse");
            if (shader == null) shader = Shader.Find("Standard");
            _mat = new Material(shader);
            _mat.enableInstancing = true;
            if (_bootstrap != null) _unitModels = new UnitModelRenderer(shader, gameObject);
            var shadowShader = Shader.Find("AncientWarfare/SoldierBlobShadow");
            if (shadowShader == null) shadowShader = Shader.Find("Legacy Shaders/Transparent/Diffuse");
            if (shadowShader == null) shadowShader = shader;
            _shadowMat = new Material(shadowShader);
            _shadowMat.enableInstancing = true;
            _shadowMat.SetColor(ColorId, ShadowColor);
            for (int i = 0; i < CLASS_COUNT; i++) _mpbs[i] = new MaterialPropertyBlock();

            // The whole-atlas window keeps the flat-colour fallback intact when no atlas exists.
            _uvstAll = new Vector4(0f, 0f, 1f, 1f);
            _teamTintAtlas = new Vector4(SoldierVisualStyles.TeamTintStrength, 0f, 0f, 0f);
            _teamTintFull = new Vector4(1f, 0f, 0f, 0f);
            _atlasReady = ApplyAtlas();
            _ready = true;
        }

        private Vector4 _uvstAll;
        private Vector4 _teamTintAtlas;
        private Vector4 _teamTintFull;

        // Build/attach the procedural atlas when the shader exposes the property. Returns false
        // when the shader lacks the property or atlas creation failed, leaving flat colours.
        // NOTE: _TexST is declared as an instanced property (not in the shader Properties block),
        // so HasProperty("_TexST") is false even when the shader supports it. Gate on _MainTex,
        // which IS a declared property, and feed _TexST via the MaterialPropertyBlock regardless.
        private bool ApplyAtlas()
        {
            if (_mat == null || !_mat.HasProperty(MainTexId)) return false;
            Texture2D atlas = SoldierVisualStyles.Atlas;
            if (atlas == null) return false;
            _mat.SetTexture(MainTexId, atlas);
            return true;
        }

        // Called once per render frame (LateUpdate) after the sim has ticked.
        public void RenderSim(BattleSimulation sim, float alpha)
        {
            if (!_ready) Initialize();
            if (sim == null || sim.Soldiers == null || _meshes == null) return;

            var store = sim.Soldiers;
            var forms = sim.FormationSystem.Formations;
            RefreshStyleCache(sim, forms.Count);

            bool hasTerrain = sim.Services != null && sim.Services.Terrain != null;
            bool realUnitShadows = GameSettings.UnitShadows && GameSettings.ShadowQualityLevel > 0;
            // Always draw grounded contact AO shadows beneath boots/hooves so units look planted
            // on the terrain even when directional shadow-map bias offsets the cast shadow slightly.
            Color activeShadowColor = realUnitShadows ? ContactShadowColor : ShadowColor;
            bool drawShadows = activeShadowColor.a > 0f;
            if (_shadowMat != null) _shadowMat.SetColor(ColorId, activeShadowColor);

            float effectiveLod = GameSettings.UnitDetail == 0 ? 65f
                : GameSettings.UnitDetail == 1 ? 115f : 220f;
            float lodDist = ModelLodDistance > 0f ? Mathf.Max(ModelLodDistance, effectiveLod) : 0f;
            Camera cam = _bootstrap != null && _bootstrap.Camera != null
                ? _bootstrap.Camera.GetComponent<Camera>()
                : Camera.main;
            bool hasLodCam = cam != null && cam.isActiveAndEnabled && lodDist > 0f;
            Vector3 camPos = hasLodCam ? cam.transform.position : Vector3.zero;
            float lodDistSq = lodDist * lodDist;

            int count = store.Count;
            float t = Time.time;
            float animationTime = ((sim.Services?.Clock?.TickCount ?? 0) + alpha) * GameClock.FIXED_DT;
            for (int i = 0; i < count; i++)
            {
                if (store.States[i] == (int)SoldierState.Dead) continue;

                Vector3 pos = Vector3.Lerp(store.PrevPositions[i], store.Positions[i], alpha);
                float groundY = pos.y;
                float yawRad = RenderYaw(store, i, alpha);

                int fid = store.FormationIds[i];
                int cls = fid >= 0 && fid < _classCache.Length ? _classCache[fid] : (int)UnitClass.Infantry;
                if (cls < 0 || cls >= CLASS_COUNT) cls = (int)UnitClass.Infantry;

                Color c = sim.FormationColorFor(i);
                if (store.States[i] == (int)SoldierState.Routing)
                    c = Color.Lerp(c, RoutingTint, RoutingBlend);
                bool withinLod = !hasLodCam || (pos - camPos).sqrMagnitude <= lodDistSq;
                if (!withinLod || _unitModels == null || !_unitModels.Draw(sim, i, fid, pos, yawRad, c, animationTime, alpha))
                {
                    int idx = _batchCount[cls];
                    _matrices[cls][idx] = AnimatedMatrix(pos, yawRad, store.States[i], i, t, HeightOffset, SoldierScale);

                    if (_atlasReady)
                    {
                        // _Color is the team colour; _TexST selects the faction/class cloth and the
                        // shader lerps cloth -> team colour at reduced strength (see _TeamTint).
                        _uvst[cls][idx] = fid >= 0 && fid < _styleCache.Length ? _styleCache[fid] : _uvstAll;
                        _teamTint[cls][idx] = _teamTintAtlas;
                    }
                    else
                    {
                        // Flat-colour fallback: white texture + full tint reproduces the old look.
                        _uvst[cls][idx] = _uvstAll;
                        _teamTint[cls][idx] = _teamTintFull;
                    }

                    _colors[cls][idx] = c;

                    _batchCount[cls] = idx + 1;
                    if (idx + 1 == BATCH) { Flush(cls, BATCH); _batchCount[cls] = 0; }
                }

                if (!drawShadows) continue;

                // Grounded contact shadow: flush elliptical disc under feet/hooves.
                float gy = hasTerrain
                    ? sim.Services.Terrain.SampleHeight(new Vector2(pos.x, pos.z))
                    : groundY;
                bool isCav = cls == (int)UnitClass.Cavalry;
                Quaternion shadowRot = isCav ? Quaternion.Euler(0f, yawRad * Mathf.Rad2Deg, 0f) : Quaternion.identity;
                Vector3 shadowScale = isCav ? CavalryShadowScale : ShadowScale;
                _shadowMatrices[_shadowCount] = Matrix4x4.TRS(
                    new Vector3(pos.x, gy + ShadowLift, pos.z), shadowRot, shadowScale);
                _shadowCount++;
                if (_shadowCount == BATCH) { FlushShadow(BATCH); _shadowCount = 0; }
            }
            for (int cls = 0; cls < CLASS_COUNT; cls++)
                if (_batchCount[cls] > 0) { Flush(cls, _batchCount[cls]); _batchCount[cls] = 0; }
            _unitModels?.Flush();
            if (_shadowCount > 0) { FlushShadow(_shadowCount); _shadowCount = 0; }
        }

        // Rebuild the per-formation UV window + unit class when the formation count changes
        // (setup / new battle) or the simulation instance is replaced (Restart or a different
        // faction/preset with the same army size would otherwise keep stale cloth/class).
        private BattleSimulation _lastSim;
        private void RefreshStyleCache(BattleSimulation sim, int formationCount)
        {
            // A custom battle can swap FactionA without replacing the renderer component.
            EnsureMeshes(_bootstrap != null ? _bootstrap.FactionA : null);
            if (!ReferenceEquals(sim, _lastSim)) { _lastSim = sim; _styleValid = false; }
            if (_styleValid && formationCount == _styleDirtyCount) return;
            _styleDirtyCount = formationCount;
            _styleValid = true;
            if (_unitModels != null) _unitModels.Bind(sim, _bootstrap.FactionA, _bootstrap.FactionB);

            if (_styleCache.Length < formationCount)
            {
                _styleCache = new Vector4[Mathf.Max(formationCount, 8)];
                _classCache = new int[Mathf.Max(formationCount, 8)];
            }

            bool defsOk = sim.FormationDefs != null;
            bool atlas = _atlasReady && _bootstrap != null && defsOk;
            for (int fid = 0; fid < formationCount; fid++)
            {
                UnitDefinition def = defsOk && fid < sim.FormationDefs.Count ? sim.FormationDefs[fid] : null;
                UnitClass cls = def != null ? def.UnitClass : UnitClass.Infantry;
                _classCache[fid] = (int)cls;

                if (!atlas) { _styleCache[fid] = _uvstAll; continue; }
                int team = fid < sim.FormationSystem.Formations.Count
                    ? sim.FormationSystem.Formations[fid].Team : 0;
                string factionId = team == 1 ? _bootstrap.FactionB : _bootstrap.FactionA;
                _styleCache[fid] = SoldierVisualStyles.UvST(factionId, cls);
            }
        }

        // Interpolated facing (radians, shortest arc). The sim rate-limits soldier turning, so
        // presentation lerps prev->current to hide the 20 Hz steps.
        public static float RenderYaw(SoldierStore store, int i, float alpha)
        {
            float a = store.PrevFacings[i];
            float b = store.Facings[i];
            float delta = Mathf.Repeat(b - a + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
            return a + delta * alpha;
        }

        // Procedural locomotion/combat pose (presentation only; the sim snapshot is untouched).
        // A per-soldier phase keeps the ranks from moving in lockstep; meshes pivot at the feet so
        // a small local pitch reads as a march/attack lean. Shared with the rendering regression
        // tests so the expected matrix and the submitted matrix can never drift apart.
        public static Matrix4x4 AnimatedMatrix(Vector3 pos, float yawRad, int state, int soldierIndex,
            float time, float heightOffset, Vector3 scale)
        {
            Quaternion rot = Quaternion.Euler(0f, yawRad * Mathf.Rad2Deg, 0f);
            float phase = (soldierIndex % 16) * 0.73f;
            float bob = 0f, lean = 0f, lunge = 0f;
            if (state == (int)SoldierState.Moving || state == (int)SoldierState.Routing)
            {
                float freq = state == (int)SoldierState.Routing ? 11f : 8f;
                bob = (Mathf.Sin(time * freq + phase) * 0.5f + 0.5f) * 0.05f;
                lean = 4f;
            }
            else if (state == (int)SoldierState.Fighting)
            {
                float swing = Mathf.Sin(time * 6f + phase);
                float thrust = Mathf.Max(0f, swing);
                bob = (swing * 0.5f + 0.5f) * 0.03f;
                lunge = thrust * 0.10f;
                lean = thrust * 8f;
            }
            else
            {
                bob = (Mathf.Sin(time * 1.5f + phase) * 0.5f + 0.5f) * 0.012f; // idle breathing
            }
            if (lunge > 0f)
                pos += new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad)) * lunge;
            pos.y += heightOffset + bob;
            Quaternion animRot = lean != 0f ? rot * Quaternion.Euler(lean, 0f, 0f) : rot;
            return Matrix4x4.TRS(pos, animRot, scale);
        }

        private void Flush(int cls, int count)
        {
            var mpb = _mpbs[cls];
            mpb.SetVectorArray(ColorId, _colors[cls]);
            mpb.SetVectorArray(TexSTId, _uvst[cls]);
            mpb.SetVectorArray(TeamTintId, _teamTint[cls]);
            bool castReal = GameSettings.UnitShadows && GameSettings.ShadowQualityLevel > 0;
            Graphics.DrawMeshInstanced(_meshes[cls], 0, _mat, _matrices[cls], count, mpb,
                castReal ? ShadowCastingMode.On : ShadowCastingMode.Off, castReal,
                gameObject.layer, null, LightProbeUsage.Off);
        }

        private void FlushShadow(int count)
        {
            _shadowMat.SetColor(ColorId, ShadowColor);
            Graphics.DrawMeshInstanced(_shadowMesh, 0, _shadowMat, _shadowMatrices, count, null,
                ShadowCastingMode.Off, false, gameObject.layer, null, LightProbeUsage.Off);
        }

        internal bool TryGetCorpseMesh(int formation, out Mesh mesh)
        {
            if (_unitModels != null && _unitModels.TryGetCorpseMesh(formation, out mesh)) return true;
            mesh = null;
            return false;
        }

        private void OnDestroy()
        {
            _unitModels?.Dispose();
            if (_mat != null) Destroy(_mat);
            if (_shadowMat != null) Destroy(_shadowMat);
            if (_meshes != null)
                for (int i = 0; i < _meshes.Length; i++)
                    if (_meshes[i] != null) Destroy(_meshes[i]);
            if (_shadowMesh != null) Destroy(_shadowMesh);
        }
    }
}
