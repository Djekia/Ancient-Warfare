using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Data
{
    // Static catalog of the 6 battlefields (coast, desert, forest, grassland, mountain,
    // river) built from the Godot resources/battlefields/*.tres values verbatim.
    public static class BattlefieldCatalog
    {
        private static readonly Color TreeGreen = new Color(0.18f, 0.32f, 0.16f, 1f);
        private static readonly Color RockGray = new Color(0.45f, 0.42f, 0.38f, 1f);
        private static readonly Color StoneTan = new Color(0.5f, 0.48f, 0.44f, 1f);
        private static readonly Color WallBrown = new Color(0.55f, 0.52f, 0.46f, 1f);
        private static readonly Color BridgeBrown = new Color(0.4f, 0.3f, 0.18f, 1f);
        private static readonly Color FordSand = new Color(0.55f, 0.5f, 0.35f, 0.8f);

        public static List<BattlefieldDefinition> AllBattlefields()
            => new List<BattlefieldDefinition> { Coast(), Desert(), Forest(), Grassland(), Mountain(), River() };

        public static BattlefieldDefinition Get(string id)
        {
            foreach (var b in AllBattlefields())
                if (b.Id == id) return b;
            return null;
        }

        // ---- structure/surface builders ----------------------------------

        private static BattlefieldDefinition.Structure Tree(Vector2 pos, float radius, float height)
            => new BattlefieldDefinition.Structure
            {
                Position = pos, Radius = radius, Height = height,
                CoverRadius = 1.8f, PlaceholderColor = TreeGreen,
            };

        private static BattlefieldDefinition.Structure Rock(Vector2 pos, float radius, float height = 2f)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Rock,
                Position = pos, Radius = radius, Height = height,
                CoverFactor = 1f, CoverRadius = 0f, PlaceholderColor = RockGray,
            };

        private static BattlefieldDefinition.Structure Ruin(Vector2 pos, Vector2 half, float height, float coverFactor)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Ruin,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = height,
                CoverFactor = coverFactor, CoverRadius = 2f, PlaceholderColor = StoneTan,
            };

        private static BattlefieldDefinition.Structure Tower(Vector2 pos, Vector2 half, float height, float coverFactor)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Tower,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = height,
                CoverFactor = coverFactor, CoverRadius = 2.5f, PlaceholderColor = StoneTan,
            };

        private static BattlefieldDefinition.Structure Wall(Vector2 pos, Vector2 half)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Wall,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = 1.8f,
                CoverFactor = 0.2f, CoverRadius = 2f, PlaceholderColor = WallBrown,
            };

        private static BattlefieldDefinition.Structure Bridge(Vector2 pos, Vector2 half, float height)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Bridge,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = height,
                BlocksPassability = false, CoverFactor = 1f, CoverRadius = 0f,
                PlaceholderColor = BridgeBrown,
            };

        private static BattlefieldDefinition.Structure Ford(Vector2 pos, Vector2 half)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.FordMarker,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = 0f,
                BlocksPassability = false, CoverFactor = 1f, CoverRadius = 0f,
                PlaceholderColor = FordSand,
            };

        private static BattlefieldDefinition.SurfaceRegion RectSurface(
            BattlefieldDefinition.SurfaceType surface, Vector2 center, Vector2 half)
            => new BattlefieldDefinition.SurfaceRegion
            {
                Surface = surface,
                Shape = BattlefieldDefinition.SurfaceRegion.RegionShape.Rect,
                Center = center, HalfExtent = half,
            };

        private static BattlefieldDefinition.SurfaceRegion CircleSurface(
            BattlefieldDefinition.SurfaceType surface, Vector2 center, float radius)
            => new BattlefieldDefinition.SurfaceRegion
            {
                Surface = surface,
                Center = center, Radius = radius,
            };

        // ---- battlefields ------------------------------------------------

        private static BattlefieldDefinition Coast()
        {
            var b = new BattlefieldDefinition
            {
                Id = "coast",
                BattlefieldName = "Coast",
                TerrainSeed = 31,
                WeatherPreset = 1,
                DeploymentZoneB = new Vector2(-4f, 0f),
            };
            b.Structures.AddRange(new[]
            {
                Tower(new Vector2(6.5f, 0f), new Vector2(1f, 1f), 6f, 0.3f),
                Ruin(new Vector2(9f, 0f), new Vector2(0.6f, 2.6f), 1.6f, 0.4f),
                Rock(new Vector2(0f, 14f), 1.3f, 2.2f),
                Rock(new Vector2(0f, -14f), 1.3f, 2.2f),
                Rock(new Vector2(-16f, 14f), 1.3f, 2.2f),
                Rock(new Vector2(-16f, -14f), 1.3f, 2.2f),
                Tree(new Vector2(4f, 16f), 0.6f, 4f),
                Tree(new Vector2(4f, -16f), 0.6f, 4f),
                Tree(new Vector2(0f, 20f), 0.6f, 4f),
                Tree(new Vector2(0f, -20f), 0.6f, 4f),
                Tree(new Vector2(-20f, 18f), 0.6f, 4f),
                Tree(new Vector2(-20f, -18f), 0.6f, 4f),
                Tree(new Vector2(-12f, 16f), 0.6f, 4f),
                Tree(new Vector2(-12f, -16f), 0.6f, 4f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Water, new Vector2(18.5f, 0f), new Vector2(11.5f, 30f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-5f, 0f), new Vector2(2f, 30f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Sand, new Vector2(4.5f, 0f), new Vector2(2.5f, 30f)),
            });
            return b;
        }

        private static BattlefieldDefinition Desert()
        {
            var b = new BattlefieldDefinition
            {
                Id = "desert",
                BattlefieldName = "Desert",
                TerrainSeed = 5,
                HeightAmplitude = 2.5f,
                BaseSurface = BattlefieldDefinition.SurfaceType.Sand,
            };
            b.Structures.AddRange(new[]
            {
                Tree(new Vector2(1.2f, -16f), 0.5f, 3.2f),
                Tree(new Vector2(-1.4f, -11.496668f), 0.5f, 3.2f),
                Tree(new Vector2(-6.6f, -11.496668f), 0.5f, 3.2f),
                Tree(new Vector2(-9.2f, -16f), 0.5f, 3.2f),
                Tree(new Vector2(-6.6f, -20.503332f), 0.5f, 3.2f),
                Tree(new Vector2(-1.4f, -20.503332f), 0.5f, 3.2f),
                Ruin(new Vector2(14f, 14f), new Vector2(1.6f, 0.7f), 2.6f, 0.4f),
                Ruin(new Vector2(15.4f, 14.8f), new Vector2(1.2f, 0.6f), 2f, 0.4f),
                Ruin(new Vector2(12.8f, 14.8f), new Vector2(1.1f, 0.6f), 1.8f, 0.4f),
                Tower(new Vector2(-22f, 12f), new Vector2(1.2f, 1.2f), 5.5f, 0.3f),
                Rock(new Vector2(18f, -18f), 1.2f),
                Rock(new Vector2(-18f, 18f), 1.2f),
                Rock(new Vector2(0f, 24f), 1.2f),
                Rock(new Vector2(0f, -24f), 1.2f),
                Rock(new Vector2(24f, -16f), 1.2f),
                Rock(new Vector2(-24f, -16f), 1.2f),
            });
            b.SurfaceRegions.Add(CircleSurface(
                BattlefieldDefinition.SurfaceType.Water, new Vector2(-4f, -16f), 3.2f));
            return b;
        }

        private static BattlefieldDefinition Forest()
        {
            var b = new BattlefieldDefinition
            {
                Id = "forest",
                BattlefieldName = "Forest",
                TerrainSeed = 42,
                HeightAmplitude = 1f,
                WeatherPreset = 1,
            };
            b.Structures.AddRange(new[]
            {
                Tree(new Vector2(0f, 16f), 0.57f, 4.54f),
                Tree(new Vector2(2f, 17.5f), 0.585f, 3.565f),
                Tree(new Vector2(-2f, 17.5f), 0.765f, 4.085f),
                Tree(new Vector2(1f, 14f), 0.56f, 4.53f),
                Tree(new Vector2(-1f, 14f), 0.65f, 3.79f),
                Tree(new Vector2(0f, -16f), 0.78f, 4.46f),
                Tree(new Vector2(2f, -14.5f), 0.795f, 5.485f),
                Tree(new Vector2(-2f, -14.5f), 0.625f, 4.005f),
                Tree(new Vector2(1f, -18f), 0.77f, 4.45f),
                Tree(new Vector2(-1f, -18f), 0.51f, 3.71f),
                Tree(new Vector2(16f, 14f), 0.76f, 4.08f),
                Tree(new Vector2(18f, 15.5f), 0.775f, 5.105f),
                Tree(new Vector2(14f, 15.5f), 0.605f, 3.625f),
                Tree(new Vector2(17f, 12f), 0.75f, 4.07f),
                Tree(new Vector2(15f, 12f), 0.84f, 5.33f),
                Tree(new Vector2(-16f, -14f), 0.59f, 4.92f),
                Tree(new Vector2(-14f, -12.5f), 0.605f, 3.945f),
                Tree(new Vector2(-18f, -12.5f), 0.785f, 4.465f),
                Tree(new Vector2(-15f, -16f), 0.58f, 4.91f),
                Tree(new Vector2(-17f, -16f), 0.67f, 4.17f),
                Tree(new Vector2(16f, -16f), 0.76f, 4.38f),
                Tree(new Vector2(18f, -14.5f), 0.775f, 5.405f),
                Tree(new Vector2(14f, -14.5f), 0.605f, 3.925f),
                Tree(new Vector2(17f, -18f), 0.75f, 4.37f),
                Tree(new Vector2(15f, -18f), 0.84f, 3.63f),
                Tree(new Vector2(-16f, 16f), 0.59f, 4.62f),
                Tree(new Vector2(-14f, 17.5f), 0.605f, 3.645f),
                Tree(new Vector2(-18f, 17.5f), 0.785f, 4.165f),
                Tree(new Vector2(-15f, 14f), 0.58f, 4.61f),
                Tree(new Vector2(-17f, 14f), 0.67f, 3.87f),
                Ruin(new Vector2(22f, 20f), new Vector2(1.8f, 0.7f), 3f, 0.4f),
                Ruin(new Vector2(23.6f, 20.6f), new Vector2(1.2f, 0.6f), 2.2f, 0.4f),
                Tower(new Vector2(22f, 18.6f), new Vector2(1f, 1f), 4f, 0.3f),
                Rock(new Vector2(8f, 14f), 1.1f, 1.8f),
                Rock(new Vector2(-8f, -14f), 1.1f, 1.8f),
                Rock(new Vector2(14f, 18f), 1.1f, 1.8f),
                Rock(new Vector2(-14f, -18f), 1.1f, 1.8f),
            });
            b.SurfaceRegions.Add(RectSurface(
                BattlefieldDefinition.SurfaceType.Forest, Vector2.zero, new Vector2(28f, 28f)));
            return b;
        }

        private static BattlefieldDefinition Grassland()
        {
            var b = new BattlefieldDefinition
            {
                Id = "grassland",
                BattlefieldName = "Plains",
                HeightAmplitude = 1.5f,
            };
            b.Structures.AddRange(new[]
            {
                Tree(new Vector2(0f, 20f), 0.6f, 4f),
                Tree(new Vector2(0f, -20f), 0.6f, 4f),
                Tree(new Vector2(22f, 16f), 0.6f, 4f),
                Tree(new Vector2(-22f, -16f), 0.6f, 4f),
                Tree(new Vector2(16f, 16f), 0.6f, 4f),
                Tree(new Vector2(-16f, 16f), 0.6f, 4f),
                Tree(new Vector2(16f, -16f), 0.6f, 4f),
                Tree(new Vector2(-16f, -16f), 0.6f, 4f),
                Rock(new Vector2(6f, 14f), 1.4f, 2.2f),
                Rock(new Vector2(-6f, -14f), 1.4f, 2.2f),
                Rock(new Vector2(12f, -22f), 1.4f, 2.2f),
                Rock(new Vector2(-12f, 22f), 1.4f, 2.2f),
                Ruin(new Vector2(-16f, -17f), new Vector2(1.6f, 0.7f), 2.8f, 0.4f),
                Ruin(new Vector2(-14.6f, -17.8f), new Vector2(1.2f, 0.6f), 2.2f, 0.4f),
                Ruin(new Vector2(-17.3f, -17.8f), new Vector2(1.2f, 0.6f), 2f, 0.4f),
                Tower(new Vector2(-16f, -15.6f), new Vector2(1.1f, 1.1f), 4.5f, 0.3f),
            });
            return b;
        }

        private static BattlefieldDefinition Mountain()
        {
            var b = new BattlefieldDefinition
            {
                Id = "mountain",
                BattlefieldName = "Mountain Pass",
                TerrainSeed = 7,
                HeightAmplitude = 6f,
                BaseSurface = BattlefieldDefinition.SurfaceType.Rock,
                WeatherPreset = 1,
            };
            b.Structures.AddRange(new[]
            {
                Tower(new Vector2(12f, 12f), new Vector2(1.4f, 1.4f), 6f, 0.3f),
                Tower(new Vector2(-12f, -12f), new Vector2(1.4f, 1.4f), 6f, 0.3f),
                Rock(new Vector2(8f, -8f), 1.2f),
                Rock(new Vector2(-8f, 8f), 1.4f, 2.9f),
                Rock(new Vector2(14f, -16f), 1.6f),
                Rock(new Vector2(-14f, 16f), 1.2f, 2.9f),
                Rock(new Vector2(24f, 14f), 1.4f),
                Rock(new Vector2(-24f, -14f), 1.6f, 2.9f),
                Rock(new Vector2(0f, 14f), 1.2f),
                Rock(new Vector2(0f, -14f), 1.4f, 2.9f),
                Rock(new Vector2(6f, 20f), 1.6f),
                Rock(new Vector2(-6f, -20f), 1.2f, 2.9f),
                Rock(new Vector2(18f, 20f), 1.4f),
                Rock(new Vector2(-18f, -20f), 1.6f, 2.9f),
                Wall(new Vector2(7f, 10f), new Vector2(0.5f, 4f)),
                Wall(new Vector2(-7f, -10f), new Vector2(0.5f, 4f)),
                Wall(new Vector2(7f, -10f), new Vector2(0.5f, 4f)),
                Wall(new Vector2(-7f, 10f), new Vector2(0.5f, 4f)),
            });
            b.SurfaceRegions.Add(RectSurface(
                BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(3f, 30f)));
            return b;
        }

        private static BattlefieldDefinition River()
        {
            var b = new BattlefieldDefinition
            {
                Id = "river",
                BattlefieldName = "River Crossing",
                TerrainSeed = 99,
                HeightAmplitude = 1.5f,
                WeatherPreset = 5,
                DeploymentZoneA = new Vector2(-18f, -16f),
                DeploymentZoneB = new Vector2(18f, 16f),
            };
            b.Structures.AddRange(new[]
            {
                Bridge(new Vector2(-16f, 0f), new Vector2(3f, 4.2f), 0.4f),
                Ford(new Vector2(0f, 0f), new Vector2(4f, 4.2f)),
                Ford(new Vector2(16f, 0f), new Vector2(3.5f, 4.2f)),
                Ford(new Vector2(-22f, 0f), new Vector2(3.5f, 4.2f)),
                Ford(new Vector2(22f, 0f), new Vector2(3.5f, 4.2f)),
                Tree(new Vector2(0f, 8f), 0.6f, 4f),
                Tree(new Vector2(0f, -8f), 0.6f, 4f),
                Tree(new Vector2(6f, 7f), 0.6f, 4f),
                Tree(new Vector2(-6f, 7f), 0.6f, 4f),
                Tree(new Vector2(6f, -7f), 0.6f, 4f),
                Tree(new Vector2(-6f, -7f), 0.6f, 4f),
                Tree(new Vector2(14f, -16f), 0.6f, 4f),
                Tree(new Vector2(-14f, 16f), 0.6f, 4f),
                Rock(new Vector2(12f, -12f), 1.3f, 2.2f),
                Rock(new Vector2(-12f, 12f), 1.3f, 2.2f),
                Rock(new Vector2(22f, -6f), 1.3f, 2.2f),
                Rock(new Vector2(-22f, 10f), 1.3f, 2.2f),
                Rock(new Vector2(0f, 20f), 1.3f, 2.2f),
                Rock(new Vector2(0f, -20f), 1.3f, 2.2f),
            });
            b.SurfaceRegions.Add(RectSurface(
                BattlefieldDefinition.SurfaceType.Water, Vector2.zero, new Vector2(30f, 4f)));
            return b;
        }
    }
}
