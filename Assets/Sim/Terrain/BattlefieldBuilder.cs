using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // The runtime objects produced from a BattlefieldDefinition. Pure data — the presentation
    // layer reads the same definition to build meshes (kept out of the sim).
    public class BattlefieldBundle
    {
        public BattleTerrain Terrain;
        public TerrainEffects Effects;
        public StructureStore Structures;
        public WeatherSystem Weather;
    }

    // Factory: turns a BattlefieldDefinition into the runtime objects the sim uses.
    // Pure data construction — no scene nodes, no rendering. Ported from battlefield_builder.gd.
    public static class BattlefieldBuilder
    {
        public static BattlefieldBundle Build(BattlefieldDefinition def)
        {
            var bundle = new BattlefieldBundle();
            if (def == null) def = BattlefieldCatalog.Get("grassland");

            // 1) Terrain heightfield (structures + fords stamp the blocked mask below).
            var t = new BattleTerrain();
            t.GenerateHills(def.TerrainSeed, def.HeightAmplitude);
            ShapeHeightfield(t, def);
            bundle.Terrain = t;

            // 2) Surface grid + terrain effects. Bind before structures so fords can stamp surface.
            var e = new TerrainEffects { Terrain = t };
            e.FillSurface((int)def.BaseSurface);
            foreach (var region in def.SurfaceRegions)
            {
                if (region == null) continue;
                int s = (int)region.Surface;
                if (region.Shape == BattlefieldDefinition.SurfaceRegion.RegionShape.Rect)
                    e.StampRect(s, region.Center - region.HalfExtent, region.Center + region.HalfExtent);
                else
                    e.StampCircle(s, region.Center, region.Radius);
            }
            bundle.Effects = e;

            // 3) Structures (SoA). Bind terrain+effects so blocking + ford stamping happens here.
            var st = new StructureStore();
            st.Bind(t, e);
            foreach (var sd in def.Structures)
                st.Add(sd);
            bundle.Structures = st;

            // 4) Weather (preset from definition).
            var w = new WeatherSystem();
            w.Setup((WeatherState.Preset)def.WeatherPreset);
            bundle.Weather = w;

            return bundle;
        }

        // Quick factory for the 6 catalog maps (grassland/mountain/forest/river/desert/coast).
        public static BattlefieldDefinition MakePreset(string mapName)
            => BattlefieldCatalog.Get(mapName);

        // ---- heightfield shaping -------------------------------------------
        // Build-time only, deterministic from TerrainSeed (independent System.Random stream;
        // the sim's combat/projectile SimRandom streams are untouched). Order matters:
        // detail first, then per-map character, then deployment zones last so the zones end
        // up flat and fully passable whatever the hills did.

        private static void ShapeHeightfield(BattleTerrain t, BattlefieldDefinition def)
        {
            AddDetailOctave(t, def);
            // Authored shape parameters were tuned for the 180 m field. Scale them with the
            // authoritative extent so rivers, passes and city flats grow with the battlefield.
            float s = t.HalfExtent / 90f;
            switch (def.Id)
            {
                case "river":
                    // Wide believable channel with gentle banks; fords/bridge stay shallow.
                    CarveChannelZ(t, 0f, 8f * s, 18f * s, 2.2f);
                    FlattenCrossings(t, def, -0.45f, 4.5f * s);
                    break;
                case "woodedvalley":
                    AddValleyRims(t, 26f * s, 52f * s, 1.6f);
                    CarveStreamX(t, 0f, 4.4f * s, 9f * s, 1.3f, 14f * s, 20f * s);
                    FlattenCrossings(t, def, -0.25f, 4.5f * s);
                    break;
                case "coast":
                    CarveCoast(t, 8f * s, 20f * s, 2.8f);
                    break;
                case "mountain":
                    LevelPassCorridor(t, 6f * s, 16f * s);
                    break;
                case "desert":
                    AddDunes(t, def.TerrainSeed);
                    DipCircle(t, new Vector2(-8f, -32f) * s, 6.4f * s, 0.8f);
                    break;
                case "crossroads":
                    LevelJunction(t, 10f * s, 20f * s);
                    break;
                case "desertoutpost":
                    LevelRect(t, new Vector2(0f, 32f) * s, new Vector2(9f, 6f) * s, 4f * s, 0.85f);
                    DipCircle(t, new Vector2(0f, 49f) * s, 6.8f * s, 0.8f);
                    break;
                case "hillfort":
                    LevelRect(t, Vector2.zero, new Vector2(28.5f, 28.5f) * s, 9f * s, 1f);
                    break;
                case "walledcity":
                    LevelRect(t, Vector2.zero, new Vector2(36.5f, 36.5f) * s, 9f * s, 1f);
                    break;
                case "greatcity":
                    LevelRect(t, Vector2.zero, new Vector2(44f, 44f) * s, 10f * s, 1f);
                    break;
                case "borderfort":
                    LevelRect(t, Vector2.zero, new Vector2(34f, 34f) * s, 9f * s, 1f);
                    break;
                default:
                    // Hold Ground fort sits on a level central castrum terrace when injected onto field maps.
                    if (def.HasObjective && def.ObjectivePosition == Vector2.zero)
                        LevelRect(t, Vector2.zero, new Vector2(36f, 36f), 14f, 0.92f);
                    break;
            }
            FlattenDeploymentZones(t, def);
        }

        // Small secondary sine octave so the doubled field keeps ~1 m relief detail instead of
        // only long waves. Amplitude is capped so added slope stays far below MaxPassableSlope.
        private static void AddDetailOctave(BattleTerrain t, BattlefieldDefinition def)
        {
            var rng = new System.Random(def.TerrainSeed * 7919 + 17);
            float amp = Mathf.Min(0.5f, def.HeightAmplitude * 0.10f);
            float f1 = 0.21f + (float)rng.NextDouble() * 0.12f;
            float f2 = 0.21f + (float)rng.NextDouble() * 0.12f;
            float f3 = 0.21f + (float)rng.NextDouble() * 0.12f;
            float f4 = 0.21f + (float)rng.NextDouble() * 0.12f;
            float p1 = (float)(rng.NextDouble() * System.Math.PI * 2);
            float p2 = (float)(rng.NextDouble() * System.Math.PI * 2);
            float p3 = (float)(rng.NextDouble() * System.Math.PI * 2);
            float p4 = (float)(rng.NextDouble() * System.Math.PI * 2);
            float cs = t.CellSize();
            for (int gz = 0; gz < t.GridSize; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                for (int gx = 0; gx < t.GridSize; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    float h = 0.7f * Mathf.Sin(wx * f1 + p1) * Mathf.Cos(wz * f2 + p2)
                            + 0.3f * Mathf.Sin(wx * f3 + p3) * Mathf.Cos(wz * f4 + p4);
                    t.Heights[gz * t.GridSize + gx] += amp * h;
                }
            }
        }

        // River channel running along X: depth profile depends on |z - center|.
        private static void CarveChannelZ(BattleTerrain t, float center, float channelHalf, float bankHalf, float depth)
        {
            float cs = t.CellSize();
            for (int gz = 0; gz < t.GridSize; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                float d = Mathf.Abs(wz - center);
                if (d >= bankHalf) continue;
                float falloff = d <= channelHalf ? 1f : 1f - Smooth(channelHalf, bankHalf, d);
                for (int gx = 0; gx < t.GridSize; gx++)
                    t.Heights[gz * t.GridSize + gx] -= depth * falloff;
            }
        }

        // Stream channel running along Z (profile depends on |x - center|), fading in beyond
        // |z| = gate0 so the middle valley floor stays open and walkable.
        private static void CarveStreamX(BattleTerrain t, float center, float channelHalf, float bankHalf,
            float depth, float gate0, float gate1)
        {
            float cs = t.CellSize();
            for (int gz = 0; gz < t.GridSize; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                float strength = Smooth(gate0, gate1, Mathf.Abs(wz));
                if (strength <= 0f) continue;
                for (int gx = 0; gx < t.GridSize; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    float d = Mathf.Abs(wx - center);
                    if (d >= bankHalf) continue;
                    float falloff = d <= channelHalf ? 1f : 1f - Smooth(channelHalf, bankHalf, d);
                    t.Heights[gz * t.GridSize + gx] -= depth * falloff * strength;
                }
            }
        }

        // Sea bed east of the beach: smooth ramp down so the shoreline reads as a gentle slope.
        private static void CarveCoast(BattleTerrain t, float x0, float x1, float depth)
        {
            float cs = t.CellSize();
            for (int gz = 0; gz < t.GridSize; gz++)
            {
                for (int gx = 0; gx < t.GridSize; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    float w = Smooth(x0, x1, wx);
                    if (w > 0f) t.Heights[gz * t.GridSize + gx] -= depth * w;
                }
            }
        }

        private static void AddValleyRims(BattleTerrain t, float x0, float x1, float rise)
        {
            float cs = t.CellSize();
            for (int gz = 0; gz < t.GridSize; gz++)
            {
                for (int gx = 0; gx < t.GridSize; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    float w = Smooth(x0, x1, Mathf.Abs(wx));
                    if (w > 0f) t.Heights[gz * t.GridSize + gx] += rise * w;
                }
            }
        }

        // Mountain pass: blend the road corridor toward each row's corridor-average height so
        // the north-south road stays walkable while the ridges keep their relief.
        private static void LevelPassCorridor(BattleTerrain t, float coreHalf, float blendHalf)
        {
            float cs = t.CellSize();
            int n = t.GridSize;
            var rowAvg = new float[n];
            for (int gz = 0; gz < n; gz++)
            {
                float sum = 0f; int count = 0;
                for (int gx = 0; gx < n; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    if (Mathf.Abs(wx) > coreHalf) continue;
                    sum += t.Heights[gz * n + gx]; count++;
                }
                rowAvg[gz] = count > 0 ? sum / count : 0f;
            }
            for (int gz = 0; gz < n; gz++)
            {
                for (int gx = 0; gx < n; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    float w = 1f - Smooth(coreHalf, blendHalf, Mathf.Abs(wx));
                    if (w <= 0f) continue;
                    int idx = gz * n + gx;
                    t.Heights[idx] = Mathf.Lerp(t.Heights[idx], rowAvg[gz], w);
                }
            }
        }

        // Long low dune ridges with a seeded phase; slope contribution stays tiny.
        private static void AddDunes(BattleTerrain t, int seed)
        {
            var rng = new System.Random(seed * 104729 + 7);
            float p1 = (float)(rng.NextDouble() * System.Math.PI * 2);
            float p2 = (float)(rng.NextDouble() * System.Math.PI * 2);
            float cs = t.CellSize();
            for (int gz = 0; gz < t.GridSize; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                for (int gx = 0; gx < t.GridSize; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    t.Heights[gz * t.GridSize + gx] +=
                        0.4f * Mathf.Sin(wx * 0.16f + wz * 0.045f + p1) +
                        0.25f * Mathf.Sin(wz * 0.11f - wx * 0.03f + p2);
                }
            }
        }

        // Ruined crossroads: the junction itself reads as level ground.
        private static void LevelJunction(BattleTerrain t, float coreHalf, float blendHalf)
        {
            float cs = t.CellSize();
            for (int gz = 0; gz < t.GridSize; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                for (int gx = 0; gx < t.GridSize; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    float r = Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz));
                    float w = 1f - Smooth(coreHalf, blendHalf, r);
                    if (w <= 0f) continue;
                    int idx = gz * t.GridSize + gx;
                    t.Heights[idx] = Mathf.Lerp(t.Heights[idx], 0f, w);
                }
            }
        }

        // Shallow bowl under an oasis/pool so the water sits in a depression, not on a hill.
        private static void DipCircle(BattleTerrain t, Vector2 center, float radius, float depth)
        {
            float cs = t.CellSize();
            for (int gz = 0; gz < t.GridSize; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                for (int gx = 0; gx < t.GridSize; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    float d = Vector2.Distance(new Vector2(wx, wz), center);
                    if (d >= radius) continue;
                    t.Heights[gz * t.GridSize + gx] -= depth * (1f - Smooth(0f, radius, d));
                }
            }
        }

        // Fords/bridges: flatten the crossing footprint to a shallow wading height with a wide
        // smooth apron so troops never face a step at the water's edge.
        private static void FlattenCrossings(BattleTerrain t, BattlefieldDefinition def, float height, float apron)
        {
            foreach (var s in def.Structures)
            {
                if (s == null) continue;
                if (s.Kind != BattlefieldDefinition.Structure.StructureKind.FordMarker &&
                    s.Kind != BattlefieldDefinition.Structure.StructureKind.Bridge) continue;
                Vector2 half = s.Shape == BattlefieldDefinition.Structure.StructureShape.Rect
                    ? s.RectHalfExtent : new Vector2(s.Radius, s.Radius);
                BlendRect(t, s.Position, half, height, apron, 1f);
            }
        }

        private static void FlattenDeploymentZones(BattleTerrain t, BattlefieldDefinition def)
        {
            FlattenZone(t, def.DeploymentZoneA, def.DeploymentHalfExtent);
            FlattenZone(t, def.DeploymentZoneB, def.DeploymentHalfExtent);
        }

        private static void FlattenZone(BattleTerrain t, Vector2 center, Vector2 half)
        {
            float cs = t.CellSize();
            int n = t.GridSize;
            float sum = 0f; int count = 0;
            for (int gz = 0; gz < n; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                if (Mathf.Abs(wz - center.y) > half.y) continue;
                for (int gx = 0; gx < n; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    if (Mathf.Abs(wx - center.x) > half.x) continue;
                    sum += t.Heights[gz * n + gx]; count++;
                }
            }
            float avg = count > 0 ? sum / count : 0f;
            BlendRect(t, center, half, avg, 6f, 1f);
        }

        private static void LevelRect(BattleTerrain t, Vector2 center, Vector2 half, float apron, float weight)
        {
            float cs = t.CellSize();
            int n = t.GridSize;
            float sum = 0f; int count = 0;
            for (int gz = 0; gz < n; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                if (Mathf.Abs(wz - center.y) > half.y) continue;
                for (int gx = 0; gx < n; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    if (Mathf.Abs(wx - center.x) > half.x) continue;
                    sum += t.Heights[gz * n + gx]; count++;
                }
            }
            float avg = count > 0 ? sum / count : 0f;
            BlendRect(t, center, half, avg, apron, weight);
        }

        // Blend heights toward target inside a rect, with a smooth apron outside it.
        private static void BlendRect(BattleTerrain t, Vector2 center, Vector2 half, float target, float apron, float weight)
        {
            float cs = t.CellSize();
            int n = t.GridSize;
            for (int gz = 0; gz < n; gz++)
            {
                float wz = -t.HalfExtent + gz * cs;
                float dz = Mathf.Max(Mathf.Abs(wz - center.y) - half.y, 0f);
                if (dz >= apron) continue;
                for (int gx = 0; gx < n; gx++)
                {
                    float wx = -t.HalfExtent + gx * cs;
                    float dx = Mathf.Max(Mathf.Abs(wx - center.x) - half.x, 0f);
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d >= apron) continue;
                    float w = weight * (d <= 0f ? 1f : 1f - Smooth(0f, apron, d));
                    int idx = gz * n + gx;
                    t.Heights[idx] = Mathf.Lerp(t.Heights[idx], target, w);
                }
            }
        }

        private static float Smooth(float e0, float e1, float x)
        {
            float u = Mathf.Clamp01((x - e0) / Mathf.Max(1e-5f, e1 - e0));
            return u * u * (3f - 2f * u);
        }
    }
}