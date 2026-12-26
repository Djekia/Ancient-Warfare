using System.Collections.Generic;
using System.IO;
using AncientWarfare.Data;
using AncientWarfare.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace AncientWarfare.Presentation
{
    // The supplied rigs are sampled offline. Each pose is a shared GPU-instanced mesh,
    // so an army doesn't need a SkinnedMeshRenderer or an Animator per soldier.
    // Every faction's units are served from here; units without a baked model fall back to
    // the procedural class meshes in SoldierRenderer.
    public sealed class UnitModelRenderer
    {
        private const int BatchLimit = 1023;
        private const uint MagicAwm1 = 0x314D5741u;
        private const uint MagicAwm2 = 0x324D5741u;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int PaletteId = Shader.PropertyToID("_VertexPalette");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int TexSTId = Shader.PropertyToID("_TexST");
        private static readonly Vector3 Scale = Vector3.one * 0.87f;

        // "faction/unit name" -> baked asset name under Resources/Units.
        private static readonly Dictionary<string, string> ModelNames = new Dictionary<string, string>
        {
            { "rome/Legionary", "legionary" },
            { "rome/Principes", "principes" },
            { "rome/Hastati", "hastati" },
            { "rome/Triarii", "triarii" },
            { "rome/Velites", "velites" },
            { "rome/Auxilia", "auxilia" },
            { "rome/Consul", "centurion" },
            { "rome/Militia", "militia" },
            { "rome/Equites", "equites" },
            { "rome/Sagittarii", "sagittarii" },
            { "carthage/Libyan Spearmen", "libyan_spearmen" },
            { "carthage/Sacred Band", "sacred_band" },
            { "carthage/Numidian Cavalry", "numidian_cavalry" },
            { "carthage/Carthaginian Cavalry", "carthaginian_cavalry" },
            { "carthage/Balearic Slingers", "balearic_slingers" },
            { "carthage/Phoenician Archers", "phoenician_archers" },
            { "carthage/Iberian Swordsmen", "iberian_swordsmen" },
            { "carthage/Hannibal", "hannibal" },
            { "gauls/Gallic Warrior", "gallic_warrior" },
            { "gauls/Gaesatae", "gaesatae" },
            { "gauls/Gallic Cavalry", "gallic_cavalry" },
            { "gauls/Gallic Noble Cavalry", "gallic_noble_cavalry" },
            { "gauls/Gallic Spearmen", "gallic_spearmen" },
            { "gauls/Gallic Archers", "gallic_archers" },
            { "gauls/Gallic Slingers", "gallic_slingers" },
            { "gauls/Chieftain", "chieftain" },
            { "greeks/Hoplite", "hoplite" },
            { "greeks/Spartan Royal Guard", "spartan_royal_guard" },
            { "greeks/Peltast", "peltast" },
            { "greeks/Companion Cavalry", "companion_cavalry" },
            { "greeks/Thessalian Cavalry", "thessalian_cavalry" },
            { "greeks/Greek Heavy Cavalry", "greek_heavy_cavalry" },
            { "greeks/Greek Archers", "greek_archers" },
            { "greeks/Strategos", "strategos" },
            { "parthia/Parthian Horse Archer", "parthian_horse_archer" },
            { "parthia/Parthian Cataphract", "parthian_cataphract" },
            { "parthia/Parthian Noble Cavalry", "parthian_noble_cavalry" },
            { "parthia/Median Spearmen", "median_spearmen" },
            { "parthia/Eastern Hillman", "eastern_hillman" },
            { "parthia/Parthian Foot Archers", "parthian_foot_archers" },
            { "parthia/Surena", "surena" },
            { "epirote/Epirote Phalangite", "epirote_phalangite" },
            { "epirote/Molossian Guard", "molossian_guard" },
            { "epirote/Corinthian Hoplite", "corinthian_hoplite" },
            { "epirote/Tarentine Cavalry", "tarentine_cavalry" },
            { "epirote/Molossian Cavalry", "molossian_cavalry" },
            { "epirote/Cretan Archers", "cretan_archers" },
            { "epirote/Acarnanian Javelinmen", "acarnanian_javelinmen" },
            { "epirote/War Elephant", "war_elephant" },
            { "epirote/Pyrrhus", "pyrrhus" },
            { "epirote/Torsion Ballista", "torsion_ballista" },
            { "seleucid/Seleucid Phalangite", "seleucid_phalangite" },
            { "seleucid/Silver Shield", "silver_shield" },
            { "seleucid/Antiochian Hoplite", "antiochian_hoplite" },
            { "seleucid/Cataphract", "seleucid_cataphract" },
            { "seleucid/Companion Lancer", "companion_lancer" },
            { "seleucid/Cretan Bowmen", "cretan_bowmen" },
            { "seleucid/Javelin Skirmisher", "javelin_skirmisher" },
            { "seleucid/Camel Archer", "camel_archer" },
            { "seleucid/Scythed Chariot", "scythed_chariot" },
            { "seleucid/Antiochus", "antiochus" },
            { "seleucid/Seleucid Ballista", "seleucid_ballista" },
            { "egypt/Ptolemaic Phalangite", "ptolemaic_phalangite" },
            { "egypt/Machimoi", "machimoi" },
            { "egypt/Galatian Mercenary", "galatian_mercenary" },
            { "egypt/Ptolemaic Companion Cavalry", "ptolemaic_companion_cavalry" },
            { "egypt/Egyptian Archers", "egyptian_archers" },
            { "egypt/Egyptian Slingers", "egyptian_slingers" },
            { "egypt/African Elephant", "african_elephant" },
            { "egypt/Ptolemy", "ptolemy" },
        };

        private sealed class Pose
        {
            public Mesh Mesh;
            public Material Material;
            public readonly List<Matrix4x4> Transforms = new List<Matrix4x4>(32);
            public readonly List<Vector4> Colors = new List<Vector4>(32);
            public readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
        }

        private sealed class Model
        {
            public Pose[] Idle;
            public Pose[] Walk;
            public Pose[] Attack;
            public Material CustomMaterial;
        }

        private readonly Dictionary<string, Model> _models = new Dictionary<string, Model>();
        private readonly List<Pose> _active = new List<Pose>();
        private readonly Shader _shader;
        private readonly Material _material;
        private readonly GameObject _owner;
        private Model[] _formationModels = System.Array.Empty<Model>();
        private float[] _missileCooldown = System.Array.Empty<float>();
        // Per-soldier walk phase, integrated from ground speed so a cadence change never makes
        // a soldier's legs jump (deriving the phase from absolute time would).
        private float[] _walkPhase = System.Array.Empty<float>();
        private BattleSimulation _walkPhaseSim;

        public UnitModelRenderer(Shader shader, GameObject owner)
        {
            _shader = shader;
            _material = new Material(shader) { enableInstancing = true };
            _material.SetFloat(PaletteId, 1f);
            _owner = owner;
        }

        public void Bind(BattleSimulation sim, string factionA, string factionB)
        {
            var forms = sim.FormationSystem.Formations;
            if (_formationModels.Length != forms.Count)
            {
                _formationModels = new Model[forms.Count];
                _missileCooldown = new float[forms.Count];
            }
            // Grow without re-seeding every soldier: rebuilding the array on a roster change
            // made the whole army's legs snap to a new phase. A different sim with the same
            // soldier count keeps its existing phases instead of silently inheriting stale ones.
            if (!ReferenceEquals(_walkPhaseSim, sim) || _walkPhase.Length < sim.Soldiers.Count)
            {
                int oldLen = _walkPhase.Length;
                int newLen = Mathf.Max(oldLen, sim.Soldiers.Count);
                if (newLen != oldLen)
                {
                    var next = new float[newLen];
                    for (int i = 0; i < oldLen; i++) next[i] = _walkPhase[i];
                    for (int i = oldLen; i < newLen; i++) next[i] = Mathf.Repeat(i * 0.137f, 1f);
                    _walkPhase = next;
                }
                _walkPhaseSim = sim;
            }
            for (int i = 0; i < forms.Count; i++)
            {
                string faction = forms[i].Team == 1 ? factionB : factionA;
                UnitDefinition unit = i < sim.FormationDefs.Count ? sim.FormationDefs[i] : null;
                string asset = ModelName(unit, faction);
                _formationModels[i] = asset == null ? null : Load(asset);
                _missileCooldown[i] = unit != null && unit.WeaponType == WeaponType.Missile
                    ? Mathf.Max(0.1f, unit.FireCooldown) : 0f;
            }
        }

        public bool TryGetCorpseMesh(int formation, out Mesh mesh)
        {
            if ((uint)formation < (uint)_formationModels.Length)
            {
                var model = _formationModels[formation];
                if (model != null && model.Idle != null && model.Idle.Length > 0 && model.Idle[0].Mesh != null)
                {
                    mesh = model.Idle[0].Mesh;
                    return true;
                }
            }
            mesh = null;
            return false;
        }

        private static string ModelName(UnitDefinition unit, string faction)
            => unit != null && faction != null
               && ModelNames.TryGetValue(faction + "/" + unit.UnitName, out var name) ? name : null;

        private Model Load(string name)
        {
            if (_models.TryGetValue(name, out var cached)) return cached;
            var asset = Resources.Load<TextAsset>("Units/" + name);
            if (asset == null) return null;

            using var data = new BinaryReader(new MemoryStream(asset.bytes, false));
            uint magic = data.ReadUInt32();
            bool textured = magic == MagicAwm2;
            if (!textured && magic != MagicAwm1) throw new InvalidDataException(name);
            int idle = data.ReadByte();
            int walk = data.ReadByte();
            int attack = data.ReadByte();
            if (idle == 0 || walk == 0 || attack == 0) throw new InvalidDataException(name);

            Material customMat = null;
            if (textured)
            {
                var tex = Resources.Load<Texture2D>("Units/" + name + "_tex");
                if (tex != null)
                {
                    customMat = new Material(_shader) { enableInstancing = true };
                    customMat.SetFloat(PaletteId, 2f);
                    customMat.SetTexture(MainTexId, tex);
                    customMat.SetVector(TexSTId, new Vector4(0f, 0f, 1f, 1f));
                }
            }
            Material poseMat = customMat != null ? customMat : _material;

            float groundOffset = 0f;
            var idlePoses = ReadClip(data, name + " idle", idle, textured, poseMat, true, ref groundOffset);
            var model = new Model
            {
                Idle = idlePoses,
                Walk = ReadClip(data, name + " walk", walk, textured, poseMat, false, ref groundOffset),
                Attack = ReadClip(data, name + " attack", attack, textured, poseMat, false, ref groundOffset),
                CustomMaterial = customMat,
            };
            _models.Add(name, model);
            Resources.UnloadAsset(asset);
            return model;
        }

        private static Pose[] ReadClip(BinaryReader data, string name, int count, bool textured, Material mat,
            bool detectGroundOffset, ref float groundOffset)
        {
            var poses = new Pose[count];
            for (int i = 0; i < count; i++)
                poses[i] = ReadPose(data, name + " " + i, textured, mat, detectGroundOffset && i == 0, ref groundOffset);
            return poses;
        }

        private static Pose ReadPose(BinaryReader data, string name, bool textured, Material mat,
            bool detectGroundOffset, ref float groundOffset)
        {
            int count = data.ReadUInt16();
            int indexCount = data.ReadInt32();
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var uvs = textured ? new Vector2[count] : null;
            var palette = new Color32[count];
            for (int i = 0; i < count; i++)
            {
                positions[i] = new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
                normals[i] = new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
                if (textured) uvs[i] = new Vector2(data.ReadSingle(), data.ReadSingle());
                palette[i] = new Color32(data.ReadByte(), data.ReadByte(), data.ReadByte(), data.ReadByte());
            }

            if (detectGroundOffset)
                groundOffset = ComputeGroundOffset(positions, normals);

            if (groundOffset > 0.001f)
            {
                for (int i = 0; i < count; i++)
                    positions[i].y -= groundOffset;
            }

            var indices = new int[indexCount];
            for (int i = 0; i < indexCount; i++) indices[i] = data.ReadUInt16();
            var mesh = new Mesh { name = name, vertices = positions, normals = normals, colors32 = palette };
            if (textured) mesh.uv = uvs;
            mesh.SetTriangles(indices, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(600f, 80f, 600f));
            mesh.UploadMeshData(true);
            return new Pose { Mesh = mesh, Material = mat };
        }

        // Baked spear/sarissa models had minY normalized to the dangling butt spike at y=0,
        // lifting the soldier's flat sandal soles 12-20cm off the ground. Detect that single-spike
        // lift from Idle[0] and shift all clips down so soles sit flush on y=0.
        public static float ComputeGroundOffset(Vector3[] positions, Vector3[] normals)
        {
            if (positions == null || normals == null || positions.Length != normals.Length) return 0f;
            int groundVerts = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                if (positions[i].y < 0.025f) groundVerts++;
            }
            if (groundVerts >= 10) return 0f;

            var downYs = new List<float>(32);
            for (int i = 0; i < positions.Length; i++)
            {
                float y = positions[i].y;
                if (normals[i].y < -0.85f && y > 0.025f && y < 0.35f)
                    downYs.Add(y);
            }
            if (downYs.Count == 0) return 0f;
            downYs.Sort();
            return downYs[Mathf.Min(3, downYs.Count - 1)];
        }

        public bool Draw(BattleSimulation sim, int soldier, int formation, Vector3 position, float yaw,
            Color color, float time, float alpha)
        {
            if ((uint)formation >= (uint)_formationModels.Length) return false;
            var model = _formationModels[formation];
            if (model == null) return false;

            Pose pose = model.Idle[0];
            var store = sim.Soldiers;
            float speed = store.Velocities[soldier].magnitude;
            float sinceSwing = sim.Combat != null
                ? 1f - sim.Combat.cooldowns[soldier] + alpha * GameClock.FIXED_DT : 1f;
            bool fighting = store.States[soldier] == (int)SoldierState.Fighting;
            if (_missileCooldown[formation] > 0f && sim.Projectiles != null)
            {
                float cooldown = sim.Projectiles.cooldowns[soldier];
                if (cooldown > 0f)
                {
                    fighting = true;
                    sinceSwing = _missileCooldown[formation] - cooldown + alpha * GameClock.FIXED_DT;
                }
            }
            if (fighting && sinceSwing < 0.52f)
            {
                int frame = Mathf.Clamp(Mathf.FloorToInt(sinceSwing * model.Attack.Length / 0.52f),
                    0, model.Attack.Length - 1);
                pose = model.Attack[frame];
            }
            else if (fighting)
            {
                // Between swings a fighting soldier holds the guard pose instead of relaxing.
                pose = model.Attack[0];
            }
            else if (speed > 0.35f)
            {
                // Cadence follows ground speed and sim speed: paused stays still, 2x/4x scales cleanly.
                float cadence = 1.75f * Mathf.Clamp(speed / 3f, 0.55f, 1.7f);
                float speedScale = sim.Services?.Clock?.GameSpeed ?? 1f;
                float phase = Mathf.Repeat(time * 1.75f + soldier * 0.137f, 1f);
                if ((uint)soldier < (uint)_walkPhase.Length)
                {
                    if (speedScale > 0f)
                        _walkPhase[soldier] = Mathf.Repeat(_walkPhase[soldier] + Time.deltaTime * speedScale * cadence, 1f);
                    phase = _walkPhase[soldier];
                }
                pose = model.Walk[(int)(phase * model.Walk.Length)];
            }
            else if (model.Idle.Length > 1)
            {
                // Slow breathing loop; the per-soldier phase keeps a formation from moving in unison.
                float cycle = Mathf.Repeat(time * 0.4f + soldier * 0.137f, 1f);
                pose = model.Idle[(int)(cycle * model.Idle.Length)];
            }

            if (pose.Transforms.Count == 0 && !_active.Contains(pose)) _active.Add(pose);
            pose.Transforms.Add(Matrix4x4.TRS(position, Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f), Scale));
            pose.Colors.Add(color);
            if (pose.Transforms.Count == BatchLimit) Flush(pose);
            return true;
        }

        private void Flush(Pose pose)
        {
            if (pose.Transforms.Count == 0) return;
            pose.Properties.Clear();
            pose.Properties.SetVectorArray(ColorId, pose.Colors);
            bool castReal = GameSettings.UnitShadows && GameSettings.ShadowQualityLevel > 0;
            Graphics.DrawMeshInstanced(pose.Mesh, 0, pose.Material != null ? pose.Material : _material,
                pose.Transforms, pose.Properties,
                castReal ? ShadowCastingMode.On : ShadowCastingMode.Off, castReal,
                _owner.layer, null, LightProbeUsage.Off);
            pose.Transforms.Clear();
            pose.Colors.Clear();
        }

        public void Flush()
        {
            for (int i = 0; i < _active.Count; i++) Flush(_active[i]);
            _active.Clear();
        }

        public void Dispose()
        {
            foreach (var model in _models.Values)
            {
                foreach (var pose in model.Idle) Object.Destroy(pose.Mesh);
                foreach (var pose in model.Walk) Object.Destroy(pose.Mesh);
                foreach (var pose in model.Attack) Object.Destroy(pose.Mesh);
                if (model.CustomMaterial != null) Object.Destroy(model.CustomMaterial);
            }
            Object.Destroy(_material);
        }
    }
}
