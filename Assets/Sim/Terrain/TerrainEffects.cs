using UnityEngine;

namespace AncientWarfare.Sim
{
    // Terrain effect layer: surface-type grid parallel to BattleTerrain's heightfield,
    // plus effect queries. Pure data + math (no scene nodes), headless-testable, deterministic.
    // Ported from terrain_effects.gd.
    public class TerrainEffects
    {
        // These MUST stay equal to BattleTerrain's defaults (HalfExtent 200 / GridSize 401):
        // StructureStore.StampFord indexes Effects.Surfaces with the terrain's grid size and
        // TerrainView.BuildMesh reads Surfaces[idx] for every terrain vertex.
        public const int GridSize = 401;
        public const float HalfExtent = 200f;
        public const float HighGroundThreshold = 3f;
        public const float HighGroundCombatBonus = 0.2f;
        public const float HighGroundMoraleBonus = 0.015f;
        public const float LowGroundMoralePenalty = -0.010f;

        // Per-surface tuning. Index = BattlefieldDefinition.SurfaceType id.
        public static readonly float[] SpeedMultTable =
        {
            1.0f,   // GRASS
            1.25f,  // ROAD
            0.85f,  // ROCK
            0.60f,  // SAND
            0.70f,  // FOREST
            0.0f,   // WATER
            0.50f,  // FORD
            1.0f,   // DIRT
        };

        public static readonly float[] FatigueDrainTable =
        {
            0.00f,  // GRASS
            0.00f,  // ROAD
            0.02f,  // ROCK
            0.08f,  // SAND
            0.01f,  // FOREST
            0.00f,  // WATER
            0.03f,  // FORD
            0.00f,  // DIRT
        };

        public static readonly float[] CoverFactorTable =
        {
            1.0f,   // GRASS
            1.0f,   // ROAD
            1.0f,   // ROCK
            1.0f,   // SAND
            0.5f,   // FOREST
            1.0f,   // WATER
            1.0f,   // FORD
            1.0f,   // DIRT
        };

        public byte[] Surfaces = new byte[GridSize * GridSize];
        public BattleTerrain Terrain = null;

        public TerrainEffects()
        {
            Surfaces = new byte[GridSize * GridSize];
            for (int i = 0; i < Surfaces.Length; i++) Surfaces[i] = 0; // GRASS
        }

        public float CellSize() => (2f * HalfExtent) / (GridSize - 1);

        public void FillSurface(int s)
        {
            for (int i = 0; i < Surfaces.Length; i++) Surfaces[i] = (byte)Mathf.Clamp(s, 0, 7);
        }

        public void StampRect(int s, Vector2 minWorld, Vector2 maxWorld)
        {
            var cs = CellSize();
            for (int gz = 0; gz < GridSize; gz++)
            {
                var wz = -HalfExtent + gz * cs;
                if (wz < minWorld.y || wz > maxWorld.y)
                    continue;
                for (int gx = 0; gx < GridSize; gx++)
                {
                    var wx = -HalfExtent + gx * cs;
                    if (wx >= minWorld.x && wx <= maxWorld.x)
                        Surfaces[gz * GridSize + gx] = (byte)Mathf.Clamp(s, 0, 7);
                }
            }
            if (s == 5 && Terrain != null) // WATER
                Terrain.BlockRect(minWorld, maxWorld);
        }

        public void StampCircle(int s, Vector2 center, float radius)
        {
            var cs = CellSize();
            for (int gz = 0; gz < GridSize; gz++)
            {
                var wz = -HalfExtent + gz * cs;
                for (int gx = 0; gx < GridSize; gx++)
                {
                    var wx = -HalfExtent + gx * cs;
                    if (Vector2.Distance(new Vector2(wx, wz), center) <= radius)
                        Surfaces[gz * GridSize + gx] = (byte)Mathf.Clamp(s, 0, 7);
                }
            }
            if (s == 5 && Terrain != null) // WATER
                Terrain.BlockCircle(center, radius);
        }

        private Vector2 _WorldToGrid(Vector2 world)
        {
            var cs = CellSize();
            return new Vector2((world.x + HalfExtent) / cs, (world.y + HalfExtent) / cs);
        }

        public int SurfaceAt(Vector2 world)
        {
            var g = _WorldToGrid(world);
            var gx = Mathf.Clamp(Mathf.FloorToInt(g.x), 0, GridSize - 1);
            var gz = Mathf.Clamp(Mathf.FloorToInt(g.y), 0, GridSize - 1);
            return Surfaces[gz * GridSize + gx];
        }

        public float SpeedMultiplier(Vector2 worldXZ)
        {
            return SpeedMultTable[SurfaceAt(worldXZ)];
        }

        public float FatigueDrain(Vector2 world)
        {
            return FatigueDrainTable[SurfaceAt(world)];
        }

        public float CoverFactor(Vector2 world)
        {
            return CoverFactorTable[SurfaceAt(world)];
        }

        public float HighGroundBonus(Vector2 aWorld, Vector2 dWorld)
        {
            if (Terrain == null)
                return 1f;
            var dh = Terrain.SampleHeight(aWorld) - Terrain.SampleHeight(dWorld);
            if (dh > HighGroundThreshold)
                return 1f + HighGroundCombatBonus;
            if (dh < -HighGroundThreshold)
                return 1f - HighGroundCombatBonus * 0.5f;
            return 1f;
        }

        public float HighGroundMorale(Vector2 world, float baseline = 0f)
        {
            if (Terrain == null)
                return 0f;
            var dh = Terrain.SampleHeight(world) - baseline;
            if (dh > HighGroundThreshold)
                return HighGroundMoraleBonus;
            if (dh < -HighGroundThreshold)
                return LowGroundMoralePenalty;
            return 0f;
        }
    }
}
