using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Pure managed geometry: no Unity Mesh is allocated until ToMesh() is called. Keeping the
    // vertex/triangle arrays separate from the native object lets the geometry invariants
    // (feet pivot, UV range, triangle budget, per-kit silhouette) be verified headless.
    public sealed class SoldierMeshDraft
    {
        public readonly Vector3[] Vertices;
        public readonly Vector3[] Normals;
        public readonly Vector2[] Uvs;
        public readonly int[] Triangles;

        internal SoldierMeshDraft(Vector3[] vertices, Vector3[] normals, Vector2[] uvs, int[] triangles)
        {
            Vertices = vertices;
            Normals = normals;
            Uvs = uvs;
            Triangles = triangles;
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.vertices = Vertices;
            m.normals = Normals;
            m.uv = Uvs;
            m.triangles = Triangles;
            m.RecalculateBounds();
            return m;
        }
    }

    // Builds the three low-poly class meshes (infantry / archer / cavalry) and the blob-shadow
    // disc entirely in code at startup — no imported assets. The local frame is unchanged: feet
    // at y = 0, ~2 units tall, forward +Z, so HeightOffset stays 0 and SoldierScale.y remains
    // the world-height multiplier. UVs stay inside 0..1 and are mapped into sub-windows of the
    // per-instance faction/class atlas cell: cloth, armour (cell centre detail), shield emblem
    // and trim. One mesh per class keeps the renderer at three instanced soldier draws.
    //
    // The equipment kit is chosen from the configured faction so Rome (scutum + pilum + gladius
    // + tall crest), Carthage (round shield + conical helm + spear), Gauls (oval shield + horned
    // helm + spear) and Greeks (hoplon + horsehair crest + dory) have different silhouettes; the
    // two armies in one battle keep the same kit but differ through their atlas/team colours.
    public static class SoldierMeshFactory
    {
        private enum Kit { Rome, Carthage, Gauls, Greeks, Epirote, Seleucid, Parthia, Egypt }

        // Pure managed orthonormal basis, used instead of Quaternion.Euler (which needs Unity's
        // native runtime) so the whole mesh can be built and inspected headless. Columns are the
        // rotated X/Y/Z axes for R = Ry * Rx * Rz; exact cosmetic order is not gameplay-critical.
        private struct Frame
        {
            public Vector3 X, Y, Z;

            private Frame(Vector3 x, Vector3 y, Vector3 z) { X = x; Y = y; Z = z; }

            public static readonly Frame Identity =
                new Frame(Vector3.right, Vector3.up, Vector3.forward);

            public static Frame Euler(float xDeg, float yDeg, float zDeg)
            {
                float x = xDeg * Mathf.Deg2Rad, y = yDeg * Mathf.Deg2Rad, z = zDeg * Mathf.Deg2Rad;
                float cx = Mathf.Cos(x), sx = Mathf.Sin(x);
                float cy = Mathf.Cos(y), sy = Mathf.Sin(y);
                float cz = Mathf.Cos(z), sz = Mathf.Sin(z);
                return new Frame(
                    new Vector3(cy * cz + sy * sx * sz, cx * sz, -sy * cz + cy * sx * sz),
                    new Vector3(-cy * sz + sy * sx * cz, cx * cz, sy * sz + cy * sx * cz),
                    new Vector3(sy * cx, -sx, cy * cx));
            }
        }

        // Atlas-cell UV windows (minU, minV, maxU, maxV). The shader folds these into _TexST,
        // so every window must stay inside 0..1 and away from the cell's transparent border.
        private static readonly Vector4 ClothUv = new Vector4(0.04f, 0.04f, 0.96f, 0.96f);
        private static readonly Vector4 ArmorUv = new Vector4(0.36f, 0.36f, 0.64f, 0.64f);
        private static readonly Vector4 ShieldUv = new Vector4(0.22f, 0.22f, 0.78f, 0.78f);
        private static readonly Vector4 TrimUv = new Vector4(0.10f, 0.78f, 0.90f, 0.93f);

        private static Kit KitFor(string factionId)
        {
            if (factionId == "carthage") return Kit.Carthage;
            if (factionId == "gauls") return Kit.Gauls;
            if (factionId == "greeks") return Kit.Greeks;
            if (factionId == "epirote") return Kit.Epirote;
            if (factionId == "seleucid") return Kit.Seleucid;
            if (factionId == "parthia") return Kit.Parthia;
            if (factionId == "egypt") return Kit.Egypt;
            return Kit.Rome;
        }

        // ---- public build API --------------------------------------------------------------

        public static Mesh BuildInfantry() => BuildInfantry(null);
        public static Mesh BuildArcher() => BuildArcher(null);
        public static Mesh BuildCavalry() => BuildCavalry(null);

        public static Mesh BuildInfantry(string factionId)
            => BuildDraft(factionId, (int)UnitClass.Infantry).ToMesh("SoldierInfantry");

        public static Mesh BuildArcher(string factionId)
            => BuildDraft(factionId, (int)UnitClass.Archer).ToMesh("SoldierArcher");

        public static Mesh BuildCavalry(string factionId)
            => BuildDraft(factionId, (int)UnitClass.Cavalry).ToMesh("SoldierCavalry");

        // Headless-inspectable geometry. unitClass matches UnitClass (0=Infantry, 1=Cavalry,
        // 2=Archer); an out-of-range value falls back to infantry.
        public static SoldierMeshDraft BuildDraft(string factionId, int unitClass)
        {
            Kit kit = KitFor(factionId);
            UnitClass cls = unitClass == (int)UnitClass.Cavalry ? UnitClass.Cavalry
                : unitClass == (int)UnitClass.Archer ? UnitClass.Archer
                : UnitClass.Infantry;

            var b = new Builder();
            if (cls == UnitClass.Cavalry)
            {
                AddHorse(b, kit);
                AddHumanoid(b, kit, UnitClass.Cavalry, true);
                AddWeapons(b, kit, UnitClass.Cavalry);
            }
            else
            {
                AddHumanoid(b, kit, cls, false);
                AddWeapons(b, kit, cls);
            }
            return b.ToDraft();
        }

        // Flat disc used as the blob-shadow quad; radius 0.5 so a ~0.6 scale gives a 0.6-unit
        // blob. 12 tris, up-facing, UV 0..1 centered so the shader can soften the rim.
        public static Mesh BuildShadowDisc()
            => BuildShadowDraft().ToMesh("SoldierBlobShadow");

        public static SoldierMeshDraft BuildShadowDraft()
        {
            var b = new Builder();
            const int seg = 12;
            const float r = 0.5f;
            int center = b.AddVert(Vector3.zero, Vector3.up, new Vector2(0.5f, 0.5f));
            var ring = new int[seg];
            for (int s = 0; s < seg; s++)
            {
                float phi = (float)s / seg * Mathf.PI * 2f;
                var p = new Vector3(Mathf.Cos(phi) * r, 0f, Mathf.Sin(phi) * r);
                ring[s] = b.AddVert(p, Vector3.up,
                    new Vector2(p.x / (2f * r) + 0.5f, p.z / (2f * r) + 0.5f));
            }
            for (int s = 0; s < seg; s++)
                b.AddTri(center, ring[(s + 1) % seg], ring[s]); // up-facing fan
            return b.ToDraft();
        }

        // ---- humanoid: legs, greaves, skirt, cuirass, pauldrons, helmet, crest ---------------

        private static void AddHumanoid(Builder b, Kit kit, UnitClass cls, bool mounted)
        {
            bool light = cls == UnitClass.Archer;
            // Mounted riders share the same parts at half scale, sitting on the saddle.
            b.SetTransform(mounted ? new Vector3(0f, 0.86f, -0.16f) : Vector3.zero,
                mounted ? 0.50f : 1f);

            if (!mounted)
            {
                // Two legs, feet and bronze greaves; the feet box bottoms at exactly y = 0.
                AddCylinder(b, new Vector3(-0.16f, 0f, 0f), 0.80f, 0.105f, 0.135f, 6, ClothUv);
                AddCylinder(b, new Vector3(0.16f, 0f, 0f), 0.80f, 0.105f, 0.135f, 6, ClothUv);
                b.AddBox(new Vector3(-0.16f, 0.055f, 0.10f), new Vector3(0.21f, 0.11f, 0.34f),
                    Frame.Identity, TrimUv);
                b.AddBox(new Vector3(0.16f, 0.055f, 0.10f), new Vector3(0.21f, 0.11f, 0.34f),
                    Frame.Identity, TrimUv);
                if (!light)
                {
                    AddCylinder(b, new Vector3(-0.16f, 0.06f, 0.02f), 0.44f, 0.140f, 0.150f, 6, ArmorUv);
                    AddCylinder(b, new Vector3(0.16f, 0.06f, 0.02f), 0.44f, 0.140f, 0.150f, 6, ArmorUv);
                }
                // Pteruges / tunic skirt, widening toward the hem.
                AddCylinder(b, new Vector3(0f, 0.68f, 0f), 0.40f, 0.40f, 0.30f, 8, ClothUv);
            }

            // Rounded torso (the original capsule body, kept as the chunky core).
            AddBody(b, 0.33f, 0.14f, 7, 1, new Vector3(0f, 1.32f, 0f), ClothUv);

            // Lorica / pectoral plate on the chest; Gauls wear a torque instead of a cuirass.
            if (kit == Kit.Gauls && !light)
                b.AddBox(new Vector3(0f, 1.58f, 0f), new Vector3(0.44f, 0.07f, 0.44f),
                    Frame.Identity, ArmorUv);
            else if (!light)
                b.AddBox(new Vector3(0f, 1.36f, 0.31f), new Vector3(0.44f, 0.40f, 0.07f),
                    Frame.Identity, ArmorUv);

            // Belt band, shoulder guards and short arms.
            AddCylinder(b, new Vector3(0f, 1.02f, 0f), 0.09f, 0.35f, 0.35f, 8, TrimUv);
            b.AddBox(new Vector3(-0.40f, 1.55f, 0.02f), new Vector3(0.26f, 0.20f, 0.36f),
                Frame.Euler(0f, 0f, 18f), ArmorUv);
            b.AddBox(new Vector3(0.40f, 1.55f, 0.02f), new Vector3(0.26f, 0.20f, 0.36f),
                Frame.Euler(0f, 0f, -18f), ArmorUv);
            b.AddBox(new Vector3(-0.44f, 1.22f, 0.06f), new Vector3(0.15f, 0.46f, 0.18f),
                Frame.Identity, ClothUv);
            b.AddBox(new Vector3(0.44f, 1.22f, 0.06f), new Vector3(0.15f, 0.46f, 0.18f),
                Frame.Identity, ClothUv);

            // Neck/head and faction helmet. Archers wear a soft leather cap with no crest.
            AddCylinder(b, new Vector3(0f, 1.66f, 0f), 0.22f, 0.19f, 0.19f, 6, ClothUv);
            if (light)
            {
                AddCylinder(b, new Vector3(0f, 1.80f, 0f), 0.16f, 0.25f, 0.10f, 7, ArmorUv);
                AddLightCrest(b, kit);
            }
            else
            {
                b.AddBox(new Vector3(0f, 1.81f, 0f), new Vector3(0.56f, 0.05f, 0.56f),
                    Frame.Identity, TrimUv);
                AddCylinder(b, new Vector3(0f, 1.80f, 0f), 0.22f, 0.27f, 0f, 8, ArmorUv);
                b.AddBox(new Vector3(-0.22f, 1.71f, 0.10f), new Vector3(0.07f, 0.20f, 0.18f),
                    Frame.Identity, ArmorUv);
                b.AddBox(new Vector3(0.22f, 1.71f, 0.10f), new Vector3(0.07f, 0.20f, 0.18f),
                    Frame.Identity, ArmorUv);
                AddCrest(b, kit);
            }

            b.ClearTransform();
        }

        // Light troops have no metal helmet, so the faction cue is a small cap ornament.
        private static void AddLightCrest(Builder b, Kit kit)
        {
            switch (kit)
            {
                case Kit.Carthage:
                    AddCylinder(b, new Vector3(0f, 1.95f, 0f), 0.13f, 0.07f, 0f, 4, TrimUv);
                    break;
                case Kit.Gauls:
                    b.AddBox(new Vector3(-0.22f, 1.93f, 0f), new Vector3(0.22f, 0.06f, 0.09f),
                        Frame.Euler(0f, 0f, 25f), TrimUv);
                    b.AddBox(new Vector3(0.22f, 1.93f, 0f), new Vector3(0.22f, 0.06f, 0.09f),
                        Frame.Euler(0f, 0f, -25f), TrimUv);
                    break;
                case Kit.Greeks:
                    b.AddBox(new Vector3(0f, 1.98f, 0f), new Vector3(0.06f, 0.10f, 0.30f),
                        Frame.Identity, TrimUv);
                    break;
                case Kit.Epirote:
                    AddCylinder(b, new Vector3(0f, 1.94f, 0f), 0.16f, 0.08f, 0.03f, 5, TrimUv);
                    b.AddBox(new Vector3(0f, 2.02f, -0.04f), new Vector3(0.08f, 0.16f, 0.28f),
                        Frame.Euler(-12f, 0f, 0f), TrimUv);
                    break;
                case Kit.Seleucid: // gold sun-disc cap badge on a soft Hellenistic beret
                    AddCylinder(b, new Vector3(0f, 1.92f, 0f), 0.07f, 0.19f, 0.15f, 8, TrimUv);
                    b.AddBox(new Vector3(0f, 2.01f, 0f), new Vector3(0.045f, 0.08f, 0.30f),
                        Frame.Identity, TrimUv);
                    break;
                case Kit.Parthia: // pointed steppe cap
                    AddCylinder(b, new Vector3(0f, 1.94f, 0f), 0.13f, 0.10f, 0.06f, 6, TrimUv);
                    break;
                case Kit.Egypt: // linen headband with a small royal uraeus at the brow
                    AddCylinder(b, new Vector3(0f, 1.92f, 0f), 0.06f, 0.16f, 0f, 8, TrimUv);
                    b.AddBox(new Vector3(0f, 2.02f, -0.10f), new Vector3(0.05f, 0.10f, 0.12f),
                        Frame.Identity, TrimUv);
                    break;
                default:
                    b.AddBox(new Vector3(0f, 1.98f, 0f), new Vector3(0.06f, 0.14f, 0.20f),
                        Frame.Identity, TrimUv);
                    break;
            }
        }

        private static void AddCrest(Builder b, Kit kit)
        {
            switch (kit)
            {
                case Kit.Carthage: // short Punic conical spike
                    AddCylinder(b, new Vector3(0f, 1.99f, 0f), 0.20f, 0.11f, 0f, 5, TrimUv);
                    break;
                case Kit.Gauls: // paired helmet wings / horns
                    b.AddBox(new Vector3(-0.30f, 1.98f, 0f), new Vector3(0.34f, 0.08f, 0.12f),
                        Frame.Euler(0f, 0f, 30f), TrimUv);
                    b.AddBox(new Vector3(0.30f, 1.98f, 0f), new Vector3(0.34f, 0.08f, 0.12f),
                        Frame.Euler(0f, 0f, -30f), TrimUv);
                    break;
                case Kit.Greeks: // broad horsehair crest, fore-and-aft
                    b.AddBox(new Vector3(0f, 2.02f, 0f), new Vector3(0.10f, 0.26f, 0.52f),
                        Frame.Identity, TrimUv);
                    break;
                case Kit.Epirote: // tall Illyrian hood crest with a forward plume
                    b.AddBox(new Vector3(0f, 2.05f, -0.03f), new Vector3(0.16f, 0.34f, 0.34f),
                        Frame.Euler(-12f, 0f, 0f), TrimUv);
                    AddCylinder(b, new Vector3(0f, 1.96f, 0.18f), 0.22f, 0.08f, 0.02f, 5, TrimUv);
                    break;
                case Kit.Seleucid: // oriental tiara: gold band and a slim forward spike
                    AddCylinder(b, new Vector3(0f, 1.94f, 0f), 0.18f, 0.22f, 0.13f, 7, TrimUv);
                    AddCylinder(b, new Vector3(0f, 2.12f, 0f), 0.20f, 0.07f, 0f, 5, TrimUv);
                    break;
                case Kit.Parthia: // tall conical tiara with a gold rim
                    AddCylinder(b, new Vector3(0f, 2.02f, 0f), 0.20f, 0.26f, 0.18f, 7, TrimUv);
                    AddCylinder(b, new Vector3(0f, 1.90f, 0f), 0.235f, 0.07f, 0f, 7, ArmorUv);
                    break;
                case Kit.Egypt: // Macedonian kausia with a Ptolemaic diadem
                    AddCylinder(b, new Vector3(0f, 1.98f, 0f), 0.22f, 0.13f, 0f, 8, TrimUv);
                    b.AddBox(new Vector3(0f, 1.99f, 0f), new Vector3(0.26f, 0.045f, 0.26f),
                        Frame.Identity, ArmorUv);
                    break;
                default: // Rome: tall Montefortino crest fin, as on the hastati reference
                    b.AddBox(new Vector3(0f, 2.02f, 0f), new Vector3(0.08f, 0.30f, 0.44f),
                        Frame.Identity, TrimUv);
                    break;
            }
        }

        // ---- weapons and shields ----------------------------------------------------------

        private static void AddWeapons(Builder b, Kit kit, UnitClass cls)
        {
            bool mounted = cls == UnitClass.Cavalry;
            // The rider's kit is built in the same scaled frame as the humanoid above.
            if (mounted) b.SetTransform(new Vector3(0f, 0.86f, -0.16f), 0.50f);

            if (cls == UnitClass.Archer)
            {
                AddBow(b);
                AddCylinder(b, new Vector3(0.24f, 1.18f, -0.30f), 0.44f, 0.11f, 0.10f, 6, TrimUv);
                b.AddBox(new Vector3(0.24f, 1.66f, -0.30f), new Vector3(0.045f, 0.28f, 0.045f),
                    Frame.Identity, ArmorUv);
                b.AddBox(new Vector3(0.29f, 1.66f, -0.30f), new Vector3(0.045f, 0.28f, 0.045f),
                    Frame.Identity, ArmorUv);
                b.AddBox(new Vector3(0.34f, 0.78f, 0.02f), new Vector3(0.06f, 0.30f, 0.10f),
                    Frame.Identity, ArmorUv); // short sidearm
            }
            else
            {
                AddShield(b, kit, mounted);
                AddHandWeapon(b, kit, mounted);
            }

            if (mounted) b.ClearTransform();
        }

        private static void AddShield(Builder b, Kit kit, bool mounted)
        {
            // Shield plane faces -X (soldier's left arm); U axis is Z, V axis is Y.
            var center = new Vector3(-0.62f, 1.12f, 0.04f);
            switch (kit)
            {
                case Kit.Rome:
                    // Scutum: tall rectangular slab with a raised spine and a central boss.
                    b.AddBox(new Vector3(-0.66f, 1.10f, 0.04f), new Vector3(0.12f, 1.00f, 0.64f),
                        Frame.Identity, ShieldUv);
                    b.AddBox(new Vector3(-0.73f, 1.10f, 0.04f), new Vector3(0.06f, 0.98f, 0.10f),
                        Frame.Identity, ArmorUv);
                    AddShieldFace(b, new Vector3(-0.77f, 1.10f, 0.04f), 0.14f, 0.14f, 8, ArmorUv);
                    break;
                case Kit.Gauls: // tall oval Celtic shield
                    AddShieldFace(b, center, 0.34f, 0.58f, 10, ShieldUv);
                    AddShieldFace(b, new Vector3(-0.68f, 1.12f, 0.04f), 0.11f, 0.11f, 8, ArmorUv);
                    break;
                case Kit.Greeks: // broad hoplon
                    AddShieldFace(b, center, 0.47f, 0.47f, 12, ShieldUv);
                    AddShieldFace(b, new Vector3(-0.68f, 1.12f, 0.04f), 0.13f, 0.13f, 8, ArmorUv);
                    break;
                case Kit.Epirote: // tall octagonal Macedonian shield
                    AddShieldFace(b, center, 0.34f, 0.52f, 8, ShieldUv);
                    AddShieldFace(b, new Vector3(-0.68f, 1.12f, 0.04f), 0.12f, 0.12f, 6, ArmorUv);
                    break;
                case Kit.Seleucid: // compact gold-rimmed round shield
                    AddShieldFace(b, center, 0.38f, 0.38f, 14, ShieldUv);
                    AddShieldFace(b, new Vector3(-0.68f, 1.12f, 0.04f), 0.15f, 0.15f, 7, TrimUv);
                    b.AddBox(new Vector3(-0.69f, 1.12f, 0.04f), new Vector3(0.05f, 0.30f, 0.30f),
                        Frame.Identity, TrimUv);
                    break;
                case Kit.Parthia: // small oval rider's shield with a gold boss
                    AddShieldFace(b, center, 0.30f, 0.44f, 10, ShieldUv);
                    AddShieldFace(b, new Vector3(-0.68f, 1.12f, 0.04f), 0.12f, 0.12f, 8, TrimUv);
                    break;
                case Kit.Egypt: // round thureos with a teal rim and gold spine
                    AddShieldFace(b, center, 0.42f, 0.42f, 12, ShieldUv);
                    AddShieldFace(b, new Vector3(-0.68f, 1.12f, 0.04f), 0.14f, 0.14f, 8, TrimUv);
                    b.AddBox(new Vector3(-0.70f, 1.12f, 0.04f), new Vector3(0.04f, 0.62f, 0.08f),
                        Frame.Identity, TrimUv);
                    break;
                default: // Carthage: smaller round shield
                    AddShieldFace(b, center, 0.40f, 0.40f, 10, ShieldUv);
                    AddShieldFace(b, new Vector3(-0.68f, 1.12f, 0.04f), 0.11f, 0.11f, 8, ArmorUv);
                    break;
            }
            if (mounted)
            {
                // Cavalry carry a small parma as well as the faction shield shape.
                b.AddBox(new Vector3(-0.70f, 0.96f, -0.34f), new Vector3(0.06f, 0.44f, 0.44f),
                    Frame.Identity, ArmorUv);
            }
        }

        // Double-sided disc in the YZ plane at x = center.x, facing -X / +X.
        private static void AddShieldFace(Builder b, Vector3 center, float rz, float ry,
            int seg, Vector4 uv)
        {
            int ci = b.AddVert(center, Vector3.left, new Vector2(0.5f, 0.5f));
            var ring = new int[seg];
            for (int s = 0; s < seg; s++)
            {
                float phi = (float)s / seg * Mathf.PI * 2f;
                float c = Mathf.Cos(phi), sn = Mathf.Sin(phi);
                var p = center + new Vector3(0f, sn * ry, c * rz);
                ring[s] = b.AddVert(p, Vector3.left,
                    new Vector2(uv.x + (uv.z - uv.x) * (0.5f + c * 0.5f),
                        uv.y + (uv.w - uv.y) * (0.5f + sn * 0.5f)));
            }
            for (int s = 0; s < seg; s++)
            {
                int s1 = (s + 1) % seg;
                b.AddTri(ci, ring[s1], ring[s]); // -X face
                b.AddTri(ci, ring[s], ring[s1]); // +X face
            }
        }

        private static void AddHandWeapon(Builder b, Kit kit, bool mounted)
        {
            // Long shaft (pilum / spear / dory / lance) with a metal shank and a pyramidal tip.
            b.AddBox(new Vector3(0.58f, 1.02f, 0.10f), new Vector3(0.055f, 1.70f, 0.055f),
                Frame.Identity, ClothUv);
            b.AddBox(new Vector3(0.58f, 1.94f, 0.10f), new Vector3(0.04f, 0.26f, 0.04f),
                Frame.Identity, ArmorUv);
            AddCylinder(b, new Vector3(0.58f, 2.06f, 0.10f), 0.12f, 0.05f, 0f, 4, ArmorUv);

            if (kit == Kit.Epirote && !mounted)
            {
                // Sarissa: a longer second shaft and leaf point make the phalanx readable at a
                // glance without a new draw call or a per-unit mesh.
                b.AddBox(new Vector3(0.58f, 1.94f, 0.10f), new Vector3(0.045f, 0.46f, 0.045f),
                    Frame.Identity, ClothUv);
                AddCylinder(b, new Vector3(0.58f, 2.32f, 0.10f), 0.18f, 0.045f, 0f, 4, ArmorUv);
            }

            if (kit == Kit.Seleucid)
            {
                // A longer royal sarissa with a gold binding near the grip. The binding sits at
                // the same height for mounted and foot troops so both silhouettes stay distinct.
                b.AddBox(new Vector3(0.58f, 1.92f, 0.10f), new Vector3(0.048f, 0.38f, 0.048f),
                    Frame.Identity, ClothUv);
                b.AddBox(new Vector3(0.58f, 1.55f, 0.10f), new Vector3(0.075f, 0.10f, 0.075f),
                    Frame.Identity, TrimUv);
                AddCylinder(b, new Vector3(0.58f, 2.30f, 0.10f), 0.14f, 0.065f, 0f, 6, ArmorUv);
            }

            if (kit == Kit.Rome && !mounted)
            {
                // Gladius at the right hip: short blade + crossguard.
                b.AddBox(new Vector3(0.36f, 0.78f, 0.02f), new Vector3(0.07f, 0.42f, 0.13f),
                    Frame.Identity, ArmorUv);
                b.AddBox(new Vector3(0.36f, 1.00f, 0.02f), new Vector3(0.16f, 0.06f, 0.10f),
                    Frame.Identity, TrimUv);
            }
        }

        // Bow: a thin curved strip in the left hand, bulging toward +Z, double-sided, with a
        // straight bowstring. Six segments keeps it legible at ~0.3 world units wide.
        private static void AddBow(Builder b)
        {
            const int seg = 6;
            const float r = 0.52f, yc = 1.16f, zc = 0.30f, w = 0.07f;
            const float tmax = 58f * Mathf.Deg2Rad;
            for (int i = 0; i < seg; i++)
            {
                float t0 = -tmax + 2f * tmax * i / seg;
                float t1 = -tmax + 2f * tmax * (i + 1) / seg;
                Vector3 p0 = new Vector3(-0.44f, yc + Mathf.Sin(t0) * r, zc - Mathf.Cos(t0) * r);
                Vector3 p1 = new Vector3(-0.44f, yc + Mathf.Sin(t1) * r, zc - Mathf.Cos(t1) * r);
                var n = new Vector3(-1f, 0f, 0f);
                int a0 = b.AddVert(p0 + new Vector3(0f, 0f, -w * 0.5f), n, new Vector2(0.1f, 0.1f));
                int a1 = b.AddVert(p1 + new Vector3(0f, 0f, -w * 0.5f), n, new Vector2(0.9f, 0.1f));
                int b1 = b.AddVert(p1 + new Vector3(0f, 0f, w * 0.5f), n, new Vector2(0.9f, 0.9f));
                int b0 = b.AddVert(p0 + new Vector3(0f, 0f, w * 0.5f), n, new Vector2(0.1f, 0.9f));
                b.AddTri(a0, b0, b1);
                b.AddTri(a0, b1, a1);
                b.AddTri(a1, b1, b0);
                b.AddTri(a1, b0, a0);
            }
            float yTop = yc + Mathf.Sin(tmax) * r;
            float yBot = yc - Mathf.Sin(tmax) * r;
            b.AddBox(new Vector3(-0.44f, (yTop + yBot) * 0.5f, zc - Mathf.Cos(tmax) * r),
                new Vector3(0.02f, yTop - yBot, 0.02f), Frame.Identity, TrimUv);
        }

        // ---- horse -------------------------------------------------------------------------

        private static void AddHorse(Builder b, Kit kit)
        {
            b.AddBox(new Vector3(0f, 0.86f, 0f), new Vector3(0.72f, 0.62f, 2.10f),
                Frame.Identity, ClothUv); // barrel
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -0.24f : 0.24f;
                float z = (i & 2) == 0 ? -0.72f : 0.72f;
                b.AddBox(new Vector3(x, 0.31f, z), new Vector3(0.16f, 0.62f, 0.18f),
                    Frame.Identity, ClothUv);
            }
            b.AddBox(new Vector3(0f, 1.30f, 0.92f), new Vector3(0.40f, 0.90f, 0.40f),
                Frame.Euler(50f, 0f, 0f), ClothUv); // angled neck
            b.AddBox(new Vector3(0f, 1.72f, 1.32f), new Vector3(0.30f, 0.34f, 0.56f),
                Frame.Identity, ClothUv); // head
            b.AddBox(new Vector3(0f, 1.20f, -0.10f), new Vector3(0.78f, 0.12f, 0.90f),
                Frame.Identity, ArmorUv); // saddle
            b.AddBox(new Vector3(0f, 1.48f, 0.84f), new Vector3(0.10f, 0.16f, 0.60f),
                Frame.Euler(50f, 0f, 0f), TrimUv); // mane
            b.AddBox(new Vector3(0f, 0.92f, -1.16f), new Vector3(0.16f, 0.44f, 0.16f),
                Frame.Euler(-28f, 0f, 0f), TrimUv); // tail
            b.AddBox(new Vector3(0f, 1.72f, 1.52f), new Vector3(0.32f, 0.06f, 0.10f),
                Frame.Identity, TrimUv); // bridle
            // A small faction-coloured saddle cloth hanging down the flank.
            b.AddBox(new Vector3(0f, 1.00f, -0.10f), new Vector3(0.80f, 0.26f, 0.62f),
                Frame.Identity, kit == Kit.Rome ? ArmorUv : ShieldUv);
        }

        // ---- primitive helpers -------------------------------------------------------------

        // Low-poly capsule body: rings from the bottom pole over both hemispheres and the
        // cylinder waist to the top pole. hemiRings = intermediate rings per hemisphere.
        private static void AddBody(Builder b, float radius, float cylHalf, int segments,
            int hemiRings, Vector3 center, Vector4 uv)
        {
            float yb = center.y - cylHalf;
            float yt = center.y + cylHalf;
            float yMin = yb - radius;
            float ySpan = 2f * (cylHalf + radius);

            var ys = new List<float> { yMin };
            var rs = new List<float> { 0f };
            var ns = new List<float> { -1f };
            for (int j = 1; j < hemiRings; j++)
            {
                float th = (-90f + 90f * j / hemiRings) * Mathf.Deg2Rad;
                ys.Add(yb + radius * Mathf.Sin(th));
                rs.Add(radius * Mathf.Cos(th));
                ns.Add(Mathf.Sin(th));
            }
            ys.Add(yb); rs.Add(radius); ns.Add(0f);
            ys.Add(yt); rs.Add(radius); ns.Add(0f);
            for (int j = 1; j < hemiRings; j++)
            {
                float th = (90f * j / hemiRings) * Mathf.Deg2Rad;
                ys.Add(yt + radius * Mathf.Sin(th));
                rs.Add(radius * Mathf.Cos(th));
                ns.Add(Mathf.Sin(th));
            }
            ys.Add(yt + radius); rs.Add(0f); ns.Add(1f);

            int rings = ys.Count;
            var ringVerts = new int[rings][];
            for (int r = 0; r < rings; r++)
            {
                ringVerts[r] = new int[segments];
                float nScale = radius > 0f ? rs[r] / radius : 0f;
                float v = uv.y + (uv.w - uv.y) * ((ys[r] - yMin) / ySpan);
                for (int s = 0; s < segments; s++)
                {
                    float phi = (float)s / segments * Mathf.PI * 2f;
                    float ux = Mathf.Cos(phi), uz = Mathf.Sin(phi);
                    var p = new Vector3(center.x + ux * rs[r], ys[r], center.z + uz * rs[r]);
                    var n = new Vector3(ux * nScale, ns[r], uz * nScale);
                    float u = uv.x + (uv.z - uv.x) * ((float)s / segments);
                    ringVerts[r][s] = b.AddVert(p, n, new Vector2(u, v));
                }
            }

            for (int r = 0; r < rings - 1; r++)
            {
                if (r == 0 && rs[0] == 0f)
                {
                    int pole = ringVerts[0][0];
                    for (int s = 0; s < segments; s++)
                        b.AddTri(pole, ringVerts[1][s], ringVerts[1][(s + 1) % segments]);
                }
                else if (r == rings - 2 && rs[rings - 1] == 0f)
                {
                    int pole = ringVerts[rings - 1][0];
                    for (int s = 0; s < segments; s++)
                        b.AddTri(pole, ringVerts[rings - 2][(s + 1) % segments], ringVerts[rings - 2][s]);
                }
                else
                {
                    for (int s = 0; s < segments; s++)
                    {
                        int s1 = (s + 1) % segments;
                        int a0 = ringVerts[r][s], a1 = ringVerts[r][s1];
                        int b0 = ringVerts[r + 1][s], b1 = ringVerts[r + 1][s1];
                        b.AddTri(a0, b0, b1);
                        b.AddTri(a0, b1, a1);
                    }
                }
            }
        }

        // Flat-shaded tapered cylinder (cone when rTop == 0). No end caps: open ends are hidden
        // inside neighbouring parts or face the ground, which keeps the triangle count low.
        private static void AddCylinder(Builder b, Vector3 baseCenter, float height,
            float rBottom, float rTop, int seg, Vector4 uv)
        {
            float y0 = baseCenter.y, y1 = baseCenter.y + height;
            if (rTop <= 0.0001f)
            {
                int apex = b.AddVert(new Vector3(baseCenter.x, y1, baseCenter.z), Vector3.up,
                    new Vector2(0.5f, uv.w));
                var rim = new int[seg];
                for (int s = 0; s < seg; s++)
                {
                    float phi = (float)s / seg * Mathf.PI * 2f;
                    var p = new Vector3(baseCenter.x + Mathf.Cos(phi) * rBottom, y0,
                        baseCenter.z + Mathf.Sin(phi) * rBottom);
                    rim[s] = b.AddVert(p, new Vector3(Mathf.Cos(phi), 0.5f, Mathf.Sin(phi)).normalized,
                        new Vector2(uv.x + (uv.z - uv.x) * ((float)s / seg), uv.y));
                }
                for (int s = 0; s < seg; s++) b.AddTri(rim[s], apex, rim[(s + 1) % seg]);
                return;
            }

            float slope = (rBottom - rTop) / Mathf.Max(0.0001f, height);
            for (int s = 0; s < seg; s++)
            {
                int s1 = (s + 1) % seg;
                float p0 = (float)s / seg * Mathf.PI * 2f;
                float p1 = (float)s1 / seg * Mathf.PI * 2f;
                float mid = (p0 + p1) * 0.5f;
                var n = new Vector3(Mathf.Cos(mid), slope, Mathf.Sin(mid)).normalized;
                Vector3 bot0 = new Vector3(baseCenter.x + Mathf.Cos(p0) * rBottom, y0,
                    baseCenter.z + Mathf.Sin(p0) * rBottom);
                Vector3 bot1 = new Vector3(baseCenter.x + Mathf.Cos(p1) * rBottom, y0,
                    baseCenter.z + Mathf.Sin(p1) * rBottom);
                Vector3 top0 = new Vector3(baseCenter.x + Mathf.Cos(p0) * rTop, y1,
                    baseCenter.z + Mathf.Sin(p0) * rTop);
                Vector3 top1 = new Vector3(baseCenter.x + Mathf.Cos(p1) * rTop, y1,
                    baseCenter.z + Mathf.Sin(p1) * rTop);
                float u0 = uv.x + (uv.z - uv.x) * ((float)s / seg);
                float u1 = uv.x + (uv.z - uv.x) * ((float)s1 / seg);
                int i0 = b.AddVert(bot0, n, new Vector2(u0, uv.y));
                int i1 = b.AddVert(top0, n, new Vector2(u0, uv.w));
                int i2 = b.AddVert(top1, n, new Vector2(u1, uv.w));
                int i3 = b.AddVert(bot1, n, new Vector2(u1, uv.y));
                b.AddTri(i0, i1, i2);
                b.AddTri(i0, i2, i3);
            }
        }

        // ---- mesh builder ------------------------------------------------------------------

        // Accumulates verts/normals/uvs/tris with flat shading (each face gets its own verts).
        // Winding convention: triangle (a, b, c) is front-facing with outward normal
        // Cross(b - a, c - a), matching Unity's left-handed clockwise-front rasterizer.
        // An optional uniform scale + offset lets the cavalry rider reuse the humanoid parts.
        private sealed class Builder
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector3> _n = new List<Vector3>();
            private readonly List<Vector2> _u = new List<Vector2>();
            private readonly List<int> _t = new List<int>();
            private Vector3 _offset = Vector3.zero;
            private float _scale = 1f;

            public void SetTransform(Vector3 offset, float scale)
            {
                _offset = offset;
                _scale = scale;
            }

            public void ClearTransform()
            {
                _offset = Vector3.zero;
                _scale = 1f;
            }

            public int AddVert(Vector3 p, Vector3 n, Vector2 uv)
            {
                _v.Add(p * _scale + _offset);
                _n.Add(n);
                _u.Add(uv);
                return _v.Count - 1;
            }

            public void AddTri(int a, int b, int c)
            {
                _t.Add(a);
                _t.Add(b);
                _t.Add(c);
            }

            // Flat-shaded box, optionally rotated (used for the horse neck and helmet wings).
            // The basis is pure managed math so the whole mesh can be built headless.
            public void AddBox(Vector3 center, Vector3 size, Frame rot, Vector4 uv)
            {
                Vector3 h = size * 0.5f;
                var c = new Vector3[8];
                for (int i = 0; i < 8; i++)
                {
                    float dx = (i & 1) == 0 ? -h.x : h.x;
                    float dy = (i & 2) == 0 ? -h.y : h.y;
                    float dz = (i & 4) == 0 ? -h.z : h.z;
                    c[i] = center + rot.X * dx + rot.Y * dy + rot.Z * dz;
                }
                AddQuad(c[1], c[3], c[7], c[5], rot.X, uv);    // +X
                AddQuad(c[4], c[6], c[2], c[0], -rot.X, uv);   // -X
                AddQuad(c[6], c[7], c[3], c[2], rot.Y, uv);    // +Y
                AddQuad(c[0], c[1], c[5], c[4], -rot.Y, uv);   // -Y
                AddQuad(c[4], c[5], c[7], c[6], rot.Z, uv);    // +Z
                AddQuad(c[1], c[0], c[2], c[3], -rot.Z, uv);   // -Z
            }

            private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector4 uv)
            {
                int ia = AddVert(a, n, new Vector2(uv.x, uv.y));
                int ib = AddVert(b, n, new Vector2(uv.z, uv.y));
                int ic = AddVert(c, n, new Vector2(uv.z, uv.w));
                int id = AddVert(d, n, new Vector2(uv.x, uv.w));
                AddTri(ia, ib, ic);
                AddTri(ia, ic, id);
            }

            public SoldierMeshDraft ToDraft()
                => new SoldierMeshDraft(_v.ToArray(), _n.ToArray(), _u.ToArray(), _t.ToArray());

            public Mesh ToMesh(string meshName) => ToDraft().ToMesh(meshName);
        }
    }
}
