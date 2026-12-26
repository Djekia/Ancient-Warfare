using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Data
{
    // Static catalog of the 15 battlefields for the 400 m x 400 m field (HalfExtent 200):
    // the six Godot-derived maps (coast, desert, forest, grassland, mountain, river), the
    // authored crossroads, wooded valley and desert outpost, plus four walled city maps
    // that host the City Siege mode. Layouts are authored at the original 180 m extent and
    // scaled once in Get(); linear terrain features grow with the field while buildings keep
    // human-scale footprints (a house is a house on any map size). Extra
    // scenery is scattered with fixed per-map seeds, never inside deployment zones, the open
    // centre corridor, water, or on top of existing structures.
    public static class BattlefieldCatalog
    {
        // Authoring bridge: layouts below are written for the original 180 m field and scaled
        // once when Get() returns the definition. Keep in sync with BattleTerrain.HalfExtent.
        public const float FieldHalfExtent = 200f;
        private const float AuthoredHalfExtent = 90f;

        private static readonly Color TreeGreen = new Color(0.18f, 0.32f, 0.16f, 1f);
        private static readonly Color RockGray = new Color(0.45f, 0.42f, 0.38f, 1f);
        private static readonly Color StoneTan = new Color(0.5f, 0.48f, 0.44f, 1f);
        private static readonly Color WallBrown = new Color(0.55f, 0.52f, 0.46f, 1f);
        private static readonly Color BridgeBrown = new Color(0.4f, 0.3f, 0.18f, 1f);
        private static readonly Color FordSand = new Color(0.55f, 0.5f, 0.35f, 0.8f);

        // Deployment rectangles are authored at the 180 m extent and scaled with the field.
        // 21 x 38 authored becomes 93 x 169 m (15,750 m^2) per side on the 400 m field:
        // keeps the inner edge at +-77.8 m (clearing MountainPass stub walls) while opening
        // a ~26 m woodland perimeter along both west and east red playable borders.
        private static readonly Vector2 StandardZoneA = new Vector2(-56f, 0f);
        private static readonly Vector2 StandardZoneB = new Vector2(56f, 0f);
        private static readonly Vector2 StandardHalfExtent = new Vector2(21f, 38f);

        // City maps keep their armies outside the walls. Deepen the rectangles in Z only so the
        // enlarged footprint never reaches a gate: 67 x 167 m per side after scaling.
        private static readonly Vector2 CityZoneA = new Vector2(-66f, 0f);
        private static readonly Vector2 CityZoneB = new Vector2(66f, 0f);
        private static readonly Vector2 CityHalfExtent = new Vector2(20f, 50f);

        private static readonly string[] MapIds =
        {
            "desert", "forest", "grassland", "mountain", "river",
            "crossroads", "woodedvalley", "desertoutpost", "cannae", "zama", "gaugamela",
            "hillfort", "walledcity", "greatcity", "borderfort", "mountainpass"
        };

        public static List<BattlefieldDefinition> AllBattlefields()
        {
            var result = new List<BattlefieldDefinition>(MapIds.Length);
            foreach (string id in MapIds) result.Add(Get(id));
            return result;
        }

        public static BattlefieldDefinition Get(string id)
        {
            BattlefieldDefinition map = id switch
            {
                "desert" => Desert(),
                "forest" => Forest(),
                "grassland" => Grassland(),
                "mountain" => Mountain(),
                "river" => River(),
                "crossroads" => Crossroads(),
                "woodedvalley" => WoodedValley(),
                "desertoutpost" => DesertOutpost(),
                "cannae" => Cannae(),
                "zama" => Zama(),
                "gaugamela" => Gaugamela(),
                "hillfort" => Hillfort(),
                "walledcity" => WalledCity(),
                "greatcity" => GreatCity(),
                "borderfort" => BorderFortress(),
                "mountainpass" => MountainPass(),
                _ => null
            };
            if (map != null)
            {
                ScaleAuthoredLayout(map);
                Enrich(map);
                ReserveDeploymentGround(map);
            }
            return map;
        }

        // Scale one authored layout from the original 180 m field to the current playable
        // extent. Positions and surface regions always scale; long blockers scale with the
        // field, while buildings, towers and tents keep human-scale footprints.
        private static void ScaleAuthoredLayout(BattlefieldDefinition map)
        {
            float s = FieldHalfExtent / AuthoredHalfExtent;
            if (Mathf.Approximately(s, 1f)) return;
            map.ObjectivePosition *= s;
            map.DeploymentZoneA *= s;
            map.DeploymentZoneB *= s;
            map.DeploymentHalfExtent *= s;
            foreach (var region in map.SurfaceRegions)
            {
                region.Center *= s;
                region.HalfExtent *= s;
                region.Radius *= s;
            }
            foreach (var structure in map.Structures)
            {
                structure.Position *= s;
                switch (structure.Kind)
                {
                    case BattlefieldDefinition.Structure.StructureKind.Wall:
                    case BattlefieldDefinition.Structure.StructureKind.Fence:
                    case BattlefieldDefinition.Structure.StructureKind.Bridge:
                    case BattlefieldDefinition.Structure.StructureKind.Barricade:
                    case BattlefieldDefinition.Structure.StructureKind.FordMarker:
                    case BattlefieldDefinition.Structure.StructureKind.Palisade:
                    case BattlefieldDefinition.Structure.StructureKind.Rock:
                        structure.RectHalfExtent *= s;
                        structure.Radius *= s;
                        break;
                    case BattlefieldDefinition.Structure.StructureKind.Gate:
                        // Scale only the gate opening width with the wall gap; keep door/arch
                        // depth human-proportioned so gates never bloat into 3m-thick slabs.
                        if (structure.RectHalfExtent.x >= structure.RectHalfExtent.y)
                            structure.RectHalfExtent = new Vector2(structure.RectHalfExtent.x * s,
                                Mathf.Clamp(structure.RectHalfExtent.y * 1.15f, 0.85f, 1.15f));
                        else
                            structure.RectHalfExtent = new Vector2(
                                Mathf.Clamp(structure.RectHalfExtent.x * 1.15f, 0.85f, 1.15f),
                                structure.RectHalfExtent.y * s);
                        break;
                    case BattlefieldDefinition.Structure.StructureKind.Tree:
                        // Trees keep natural trunk radii instead of bloating 2.2x into fat stumps.
                        structure.Radius = Mathf.Clamp(structure.Radius, 0.35f, 0.65f);
                        break;
                }
            }
        }

        // Every battlefield gets the same family of man-made landmarks (camps, palisades,
        // farmhouses and tents), scattered deterministically in the north and south bands so the
        // deployment rectangles, the open meeting ground and the map edges stay clear. City maps
        // additionally keep the whole walled town (and its gates) free of random landmarks.
        // Additional in-place growth for walled cities before the global extent scale, so a
        // city reads as a settlement inside a much larger battlefield instead of a village.
        private static void ScaleCityInterior(BattlefieldDefinition map, float factor)
        {
            foreach (var region in map.SurfaceRegions)
            {
                region.Center *= factor;
                region.HalfExtent *= factor;
                region.Radius *= factor;
            }
            foreach (var structure in map.Structures)
            {
                structure.Position *= factor;
                switch (structure.Kind)
                {
                    case BattlefieldDefinition.Structure.StructureKind.Wall:
                    case BattlefieldDefinition.Structure.StructureKind.Fence:
                    case BattlefieldDefinition.Structure.StructureKind.Palisade:
                    case BattlefieldDefinition.Structure.StructureKind.Rock:
                        structure.RectHalfExtent *= factor;
                        structure.Radius *= factor;
                        break;
                    case BattlefieldDefinition.Structure.StructureKind.Gate:
                        if (structure.RectHalfExtent.x >= structure.RectHalfExtent.y)
                            structure.RectHalfExtent = new Vector2(structure.RectHalfExtent.x * factor, structure.RectHalfExtent.y);
                        else
                            structure.RectHalfExtent = new Vector2(structure.RectHalfExtent.x, structure.RectHalfExtent.y * factor);
                        break;
                }
            }
        }

        // Distance from the flag to the outermost authored wall/tower, plus a scenery margin.
        private static float CityKeepOut(BattlefieldDefinition map)
        {
            float keep = 40f;
            foreach (var s in map.Structures)
            {
                if (s.Kind != BattlefieldDefinition.Structure.StructureKind.Wall
                    && s.Kind != BattlefieldDefinition.Structure.StructureKind.Palisade
                    && s.Kind != BattlefieldDefinition.Structure.StructureKind.Gate
                    && s.Kind != BattlefieldDefinition.Structure.StructureKind.Tower) continue;
                Vector2 half = s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle
                    ? Vector2.one * s.Radius : s.RectHalfExtent;
                keep = Mathf.Max(keep,
                    Mathf.Abs(s.Position.x - map.ObjectivePosition.x) + half.x,
                    Mathf.Abs(s.Position.y - map.ObjectivePosition.y) + half.y);
            }
            return keep + 8f;
        }

        private static bool IsManMadeBuildingOrStructure(BattlefieldDefinition.Structure.StructureKind kind, bool keepPassWalls)
        {
            switch (kind)
            {
                case BattlefieldDefinition.Structure.StructureKind.Shrine:
                case BattlefieldDefinition.Structure.StructureKind.House:
                case BattlefieldDefinition.Structure.StructureKind.Shelter:
                case BattlefieldDefinition.Structure.StructureKind.Tower:
                case BattlefieldDefinition.Structure.StructureKind.Ruin:
                case BattlefieldDefinition.Structure.StructureKind.Camp:
                case BattlefieldDefinition.Structure.StructureKind.Tent:
                case BattlefieldDefinition.Structure.StructureKind.Palisade:
                case BattlefieldDefinition.Structure.StructureKind.Fence:
                case BattlefieldDefinition.Structure.StructureKind.Barricade:
                case BattlefieldDefinition.Structure.StructureKind.Gate:
                    return true;
                case BattlefieldDefinition.Structure.StructureKind.Wall:
                    return !keepPassWalls;
                default:
                    return false;
            }
        }

        private static void Enrich(BattlefieldDefinition map)
        {
            int seed = 9000;
            foreach (char c in map.Id) seed = seed * 31 + c;
            float edge = FieldHalfExtent - 7f;
            System.Func<Vector2, bool> band = p => Mathf.Abs(p.x) < edge && Mathf.Abs(p.y) > 32f && Mathf.Abs(p.y) < edge;
            float keepOut = CityKeepOut(map);
            System.Func<Vector2, bool> outsideCity = p => !map.HasObjective
                || Mathf.Abs(p.x - map.ObjectivePosition.x) > keepOut
                || Mathf.Abs(p.y - map.ObjectivePosition.y) > keepOut;
            bool isMountain = map.Id == "mountain" || map.Id == "mountainpass";

            // Non-siege field maps stay purely natural: strip temples & man-made buildings/structures
            // (Fort Siege dynamically adds its own fort via ApplyHoldGroundFort).
            if (!map.HasObjective)
            {
                bool keepPassWalls = map.Id == "mountainpass";
                map.Structures.RemoveAll(s => s != null && IsManMadeBuildingOrStructure(s.Kind, keepPassWalls));
            }
            else
            {
                // City Siege outskirts: siege camps, palisades, outlying cottages, tents, watchtowers, ruins & shrines.
                Scatter(map, seed + 1, 6, 4.5f, p => Camp(p, 4.5f),
                    p => band(p) && outsideCity(p) && !InWater(map, p, 7f) && !InRoad(map, p, 6f), FieldHalfExtent);
                Scatter(map, seed + 2, 10, 3.2f, p => Palisade(p, new Vector2(3.2f, 0.35f)),
                    p => Mathf.Abs(p.x) < edge && Mathf.Abs(p.y) > 36f && Mathf.Abs(p.y) < edge
                        && outsideCity(p) && !InWater(map, p, 4f) && !InRoad(map, p, 4f), FieldHalfExtent);
                Scatter(map, seed + 3, 12, 2.4f, p => House(p, new Vector2(2.2f, 1.8f)),
                    p => band(p) && outsideCity(p) && !InWater(map, p, 5f) && !InRoad(map, p, 4.5f), FieldHalfExtent);
                Scatter(map, seed + 4, 16, 1.4f, p => Tent(p, 1.4f),
                    p => band(p) && outsideCity(p) && !InWater(map, p, 4f) && !InRoad(map, p, 3.5f), FieldHalfExtent);
                Scatter(map, seed + 7, 3, 2.2f, p => Tower(p, new Vector2(1.4f, 1.4f), 6.2f, 0.35f),
                    p => Mathf.Abs(p.x) < edge - 10f && Mathf.Abs(p.y) > 48f && Mathf.Abs(p.y) < edge - 10f
                        && outsideCity(p) && !InWater(map, p, 8f), FieldHalfExtent);
                Scatter(map, seed + 8, 4, 2.5f, p => Ruin(p, new Vector2(2.4f, 1.8f), 2.8f, 0.3f),
                    p => Mathf.Abs(p.x) < edge - 8f && Mathf.Abs(p.y) > 42f && Mathf.Abs(p.y) < edge - 8f
                        && outsideCity(p) && !InWater(map, p, 7f), FieldHalfExtent);
                Scatter(map, seed + 9, 2, 2.8f, p => Shrine(p, new Vector2(2.6f, 2.0f), 4.2f),
                    p => Mathf.Abs(p.x) < edge - 12f && Mathf.Abs(p.y) > 52f && Mathf.Abs(p.y) < edge - 12f
                        && outsideCity(p) && !InWater(map, p, 8f), FieldHalfExtent);
            }

            // Mountain maps stay stark alpine rock with zero trees.
            if (isMountain)
            {
                map.Structures.RemoveAll(s => s != null && (s.Kind == BattlefieldDefinition.Structure.StructureKind.Tree
                    || s.Kind == BattlefieldDefinition.Structure.StructureKind.Palm));
            }
            else
            {
                // Full-playable-area woodland & treeline enrichment across the red playable arena.
                bool aridOrRocky = map.BaseSurface == BattlefieldDefinition.SurfaceType.Sand
                    || map.BaseSurface == BattlefieldDefinition.SurfaceType.Rock
                    || map.Id == "desert" || map.Id == "desertoutpost" || map.Id == "zama" || map.Id == "gaugamela";
                float treeEdge = FieldHalfExtent - 5f;
                int flankTrees = aridOrRocky ? 14 : 44;
                int borderTrees = aridOrRocky ? 10 : 48;
                Scatter(map, seed + 5, flankTrees, 0.55f, p => Tree(p, 0.50f, 7.6f),
                    p => Mathf.Abs(p.x) < treeEdge && Mathf.Abs(p.y) < treeEdge
                        && (Mathf.Abs(p.y) > 22f || Mathf.Abs(p.x) > 42f)
                        && outsideCity(p) && !InWater(map, p, 5f) && !InRoad(map, p, 3.5f), FieldHalfExtent);
                Scatter(map, seed + 15, borderTrees, 0.55f, p => Tree(p, 0.50f, 8.2f),
                    p => Mathf.Abs(p.x) < treeEdge && Mathf.Abs(p.y) < treeEdge
                        && (Mathf.Abs(p.x) > 171f || Mathf.Abs(p.y) > 95f)
                        && outsideCity(p) && !InWater(map, p, 5f) && !InRoad(map, p, 3.5f), FieldHalfExtent);
                Scatter(map, seed + 25, aridOrRocky ? 8 : 32, 0.55f, p => Tree(p, 0.50f, 8.4f),
                    p => Mathf.Abs(p.x) > 172f && Mathf.Abs(p.x) < treeEdge && Mathf.Abs(p.y) < treeEdge
                        && outsideCity(p) && !InWater(map, p, 5f) && !InRoad(map, p, 3.5f), FieldHalfExtent);
            }

            Scatter(map, seed + 6, 11, 0.95f, p => Rock(p, 0.9f, 1.6f),
                p => band(p) && outsideCity(p) && !InWater(map, p, 4f) && !InRoad(map, p, 3.5f), FieldHalfExtent);
        }

        private static void ReserveDeploymentGround(BattlefieldDefinition map)
        {
            // Keep the whole formation footprint plus pathfinding clearance free of scenery.
            map.Structures.RemoveAll(structure =>
            {
                if (!structure.BlocksPassability) return false;
                var half = structure.Shape == BattlefieldDefinition.Structure.StructureShape.Circle
                    ? Vector2.one * structure.Radius : structure.RectHalfExtent;
                var expanded = map.DeploymentHalfExtent + half;
                return InRect(structure.Position, map.DeploymentZoneA, expanded, 1.5f)
                    || InRect(structure.Position, map.DeploymentZoneB, expanded, 1.5f);
            });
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
                Position = pos, RectHalfExtent = half, Height = 5.4f,
                CoverFactor = 0.25f, CoverRadius = 2.2f, PlaceholderColor = WallBrown,
            };

        // A destructible gate fills a wall ring's authored opening. Its footprint blocks movement
        // until a formation ordered to assault it drains GateHealth; the siege system then clears
        // those cells from the authoritative blocked mask.
        private static BattlefieldDefinition.Structure Gate(Vector2 pos, Vector2 half, float health)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Gate,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = 5.4f,
                CoverFactor = 0.35f, CoverRadius = 2.2f,
                GateHealth = Mathf.Max(1f, health), PlaceholderColor = BridgeBrown,
            };

        // Split rail fence: a thin blocker that reads as cover without walling off ground.
        private static BattlefieldDefinition.Structure Fence(Vector2 pos, Vector2 half, float height)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Fence,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = height,
                CoverFactor = 0.2f, CoverRadius = 1.2f, PlaceholderColor = BridgeBrown,
            };

        // Sharpened timber barricade thrown across a track.
        private static BattlefieldDefinition.Structure Barricade(Vector2 pos, Vector2 half, float height)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Barricade,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = height,
                CoverFactor = 0.5f, CoverRadius = 1.6f, PlaceholderColor = BridgeBrown,
            };

        private static BattlefieldDefinition.Structure Bridge(Vector2 pos, Vector2 half, float height, bool masonry = false)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Bridge,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = height, Masonry = masonry,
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

        private static BattlefieldDefinition.Structure Shrine(Vector2 pos, Vector2 half, float height)
        {
            var shrine = Ruin(pos, half, height, 0.45f);
            shrine.Kind = BattlefieldDefinition.Structure.StructureKind.Shrine;
            return shrine;
        }

        private static BattlefieldDefinition.Structure Shelter(Vector2 pos, Vector2 half)
        {
            var shelter = Ruin(pos, half, 2.7f, 0.75f);
            shelter.Kind = BattlefieldDefinition.Structure.StructureKind.Shelter;
            return shelter;
        }

        private static BattlefieldDefinition.Structure Palm(Vector2 pos, float height)
        {
            var palm = Tree(pos, 0.38f, height);
            palm.Kind = BattlefieldDefinition.Structure.StructureKind.Palm;
            return palm;
        }

        // Fortified camp: palisade ring, tents, fire and standards inside one blocker circle.
        private static BattlefieldDefinition.Structure Camp(Vector2 pos, float radius)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Camp,
                Position = pos, Radius = radius, Height = 2.6f,
                CoverFactor = 0.6f, CoverRadius = 0f, PlaceholderColor = BridgeBrown,
            };

        // Row of sharpened stakes (default 2.3 m) or full fortified wooden city wall (height >= 3.4 m).
        private static BattlefieldDefinition.Structure Palisade(Vector2 pos, Vector2 half, float height = 2.3f)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Palisade,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = height,
                CoverFactor = height >= 3.4f ? 0.28f : 0.5f,
                CoverRadius = height >= 3.4f ? 2.2f : 1.8f,
                PlaceholderColor = BridgeBrown,
            };

        // Timber-and-plaster farmhouse with a pitched roof.
        private static BattlefieldDefinition.Structure House(Vector2 pos, Vector2 half)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.House,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos, RectHalfExtent = half, Height = 3.1f,
                CoverFactor = 0.75f, CoverRadius = 2f, PlaceholderColor = WallBrown,
            };

        private static BattlefieldDefinition.Structure Tent(Vector2 pos, float radius)
            => new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Tent,
                Position = pos, Radius = radius, Height = 2.0f,
                CoverFactor = 0.4f, CoverRadius = 0f, PlaceholderColor = StoneTan,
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

        // ---- deterministic scenery scatter --------------------------------
        // Fixed seed per call => identical catalog on every construction. Candidates are
        // rejected inside deployment zones (+2.5 m), the open centre meeting ground, water
        // (+2 m), or within 2.5 m of any existing structure footprint.

        private static bool InRect(Vector2 p, Vector2 c, Vector2 h, float m)
            => Mathf.Abs(p.x - c.x) <= h.x + m && Mathf.Abs(p.y - c.y) <= h.y + m;

        private static bool InZone(BattlefieldDefinition b, Vector2 p, float m)
            => InRect(p, b.DeploymentZoneA, b.DeploymentHalfExtent, m)
            || InRect(p, b.DeploymentZoneB, b.DeploymentHalfExtent, m);

        private static bool InWater(BattlefieldDefinition b, Vector2 p, float m)
        {
            foreach (var r in b.SurfaceRegions)
            {
                if (r == null || r.Surface != BattlefieldDefinition.SurfaceType.Water) continue;
                if (r.Shape == BattlefieldDefinition.SurfaceRegion.RegionShape.Rect)
                {
                    if (InRect(p, r.Center, r.HalfExtent, m)) return true;
                }
                else if (Vector2.Distance(p, r.Center) <= r.Radius + m) return true;
            }
            return false;
        }

        private static bool InRoad(BattlefieldDefinition b, Vector2 p, float m)
        {
            foreach (var r in b.SurfaceRegions)
            {
                if (r == null || r.Surface != BattlefieldDefinition.SurfaceType.Road) continue;
                if (r.Shape == BattlefieldDefinition.SurfaceRegion.RegionShape.Rect)
                {
                    if (InRect(p, r.Center, r.HalfExtent, m)) return true;
                }
                else if (Vector2.Distance(p, r.Center) <= r.Radius + m) return true;
            }
            return false;
        }

        private static float FootprintDistance(BattlefieldDefinition b, Vector2 p)
        {
            float best = float.MaxValue;
            foreach (var s in b.Structures)
            {
                float d;
                if (s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle)
                {
                    d = Vector2.Distance(p, s.Position) - s.Radius;
                }
                else
                {
                    float dx = Mathf.Max(Mathf.Abs(p.x - s.Position.x) - s.RectHalfExtent.x, 0f);
                    float dz = Mathf.Max(Mathf.Abs(p.y - s.Position.y) - s.RectHalfExtent.y, 0f);
                    d = Mathf.Sqrt(dx * dx + dz * dz);
                }
                if (d < best) best = d;
            }
            return best;
        }

        // Authored map builders scatter before Get() applies the layout scale, so they must keep
        // sampling the authored extent. Enrich() runs after scaling and passes FieldHalfExtent.
        private static void Scatter(BattlefieldDefinition b, int seed, int want, float radius,
            System.Func<Vector2, BattlefieldDefinition.Structure> make,
            System.Func<Vector2, bool> extraAllowed = null,
            float halfExtent = AuthoredHalfExtent)
        {
            var rng = new System.Random(seed);
            int added = 0;
            for (int i = 0; i < want * 40 && added < want; i++)
            {
                float span = (halfExtent - 3f) * 2f;
                var p = new Vector2(
                    (float)(rng.NextDouble() * span - (halfExtent - 3f)),
                    (float)(rng.NextDouble() * span - (halfExtent - 3f)));
                if (InZone(b, p, radius + 2.5f)) continue;
                if (Mathf.Abs(p.x) <= 22f && Mathf.Abs(p.y) <= 10f) continue; // open meeting ground
                if (InWater(b, p, 2f)) continue;
                if (extraAllowed != null && !extraAllowed(p)) continue;
                if (FootprintDistance(b, p) < radius + 2.5f) continue;
                b.Structures.Add(make(p));
                added++;
            }
        }

        // ---- walled-city ring builder --------------------------------------
        // A square curtain ring centred on `center`. Each side is split into segments no longer
        // than MaxWallSegment so no single structure spans the battlefield, and a side named in
        // `gates` ("west", "east", "south", "north") is left open by a `gapHalf * 2` gap in its
        // middle. `make` turns (position, half extent) into the authored structure kind.

        private const float MaxWallSegment = 20f;

        private static void AddRing(BattlefieldDefinition b, Vector2 center, float half, float gapHalf,
            System.Func<Vector2, Vector2, BattlefieldDefinition.Structure> make, params string[] gates)
        {
            bool west = HasGate(gates, "west"), east = HasGate(gates, "east");
            bool south = HasGate(gates, "south"), north = HasGate(gates, "north");
            AddRun(b, make, center.x - half, center.x + half, center.y + half, true, north, gapHalf);
            AddRun(b, make, center.x - half, center.x + half, center.y - half, true, south, gapHalf);
            AddRun(b, make, center.y - half, center.y + half, center.x - half, false, west, gapHalf);
            AddRun(b, make, center.y - half, center.y + half, center.x + half, false, east, gapHalf);
        }

        private static bool HasGate(string[] gates, string side)
        {
            if (gates == null) return false;
            for (int i = 0; i < gates.Length; i++)
                if (string.Equals(gates[i], side, System.StringComparison.Ordinal)) return true;
            return false;
        }

        // One wall side. `alongX` means the side runs east-west at z = fixedCoord.
        private static void AddRun(BattlefieldDefinition b,
            System.Func<Vector2, Vector2, BattlefieldDefinition.Structure> make,
            float start, float end, float fixedCoord, bool alongX, bool gated, float gapHalf)
        {
            if (gated)
            {
                float mid = (start + end) * 0.5f;
                AddSpan(b, make, alongX, fixedCoord, start, mid - gapHalf);
                AddSpan(b, make, alongX, fixedCoord, mid + gapHalf, end);
            }
            else AddSpan(b, make, alongX, fixedCoord, start, end);
        }

        private static void AddSpan(BattlefieldDefinition b,
            System.Func<Vector2, Vector2, BattlefieldDefinition.Structure> make,
            bool alongX, float fixedCoord, float lo, float hi)
        {
            float length = hi - lo;
            if (length <= 0.05f) return;
            int parts = Mathf.Max(1, Mathf.CeilToInt(length / MaxWallSegment));
            float segment = length / parts;
            for (int i = 0; i < parts; i++)
            {
                float mid = lo + (i + 0.5f) * segment;
                var position = alongX ? new Vector2(mid, fixedCoord) : new Vector2(fixedCoord, mid);
                var half = alongX
                    ? new Vector2(segment * 0.5f, 0.35f)
                    : new Vector2(0.35f, segment * 0.5f);
                b.Structures.Add(make(position, half));
            }
        }

        // Scatter helper for the city maps: keeps random scenery out of the walls, the gates and
        // the approach lanes that lead from the deployment rectangles to the flag.
        private static System.Func<Vector2, bool> CityScatterAllowed(float ringHalf)
        {
            float keepOut = ringHalf + 8f;
            // City interiors are grown 1.25x before the global 1.667x layout scale, so authored
            // scatter must stay inside 90/1.25 to land inside the final 400 m battlefield.
            float max = AuthoredHalfExtent / 1.25f - 3f;
            return p => (Mathf.Abs(p.x) > keepOut || Mathf.Abs(p.y) > keepOut)
                && Mathf.Abs(p.x) <= max && Mathf.Abs(p.y) <= max
                && !(Mathf.Abs(p.y) < 10f && Mathf.Abs(p.x) < keepOut + 12f)
                && !(Mathf.Abs(p.x) < 10f && p.y < 10f && p.y > -(keepOut + 12f));
        }

        // ---- battlefields ------------------------------------------------

        private static BattlefieldDefinition Coast()
        {
            var b = new BattlefieldDefinition
            {
                Id = "coast",
                BattlefieldName = "Coast",
                Description = "A seaward watch post overlooks a shingle beach and the old harbor road.",
                GroundTint = new Color(0.99f, 1.03f, 1.10f),
                HorizonRelief = 1.24f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dawn,
                TerrainSeed = 31,
                WeatherPreset = 1,
                DeploymentZoneA = new Vector2(-64f, 0f),
                DeploymentZoneB = new Vector2(-16f, 0f),
                // The sea fills everything east of x=14, so both armies deploy on the shore
                // strip: 48 m deep along the battle axis, 92 m wide along the beach.
                DeploymentHalfExtent = new Vector2(24f, 46f),
            };
            b.Structures.AddRange(new[]
            {
                Tower(new Vector2(12f, 0f), new Vector2(1f, 1f), 6f, 0.3f),
                Ruin(new Vector2(18f, 0f), new Vector2(0.6f, 2.6f), 1.6f, 0.4f),
                // Landmarks moved into the north/south bands so the bigger deployment
                // rectangles on the shore strip stay clear of blocking scenery.
                Rock(new Vector2(0f, 52f), 1.3f, 2.2f),
                Rock(new Vector2(0f, -52f), 1.3f, 2.2f),
                Rock(new Vector2(-32f, 52f), 1.3f, 2.2f),
                Rock(new Vector2(-32f, -52f), 1.3f, 2.2f),
                Tree(new Vector2(8f, 48f), 0.6f, 4f),
                Tree(new Vector2(8f, -48f), 0.6f, 4f),
                Tree(new Vector2(0f, 62f), 0.6f, 4f),
                Tree(new Vector2(0f, -62f), 0.6f, 4f),
                Tree(new Vector2(-40f, 50f), 0.6f, 4f),
                Tree(new Vector2(-40f, -50f), 0.6f, 4f),
                Tree(new Vector2(-24f, 52f), 0.6f, 4f),
                Tree(new Vector2(-24f, -52f), 0.6f, 4f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Water, new Vector2(52f, 0f), new Vector2(38f, 90f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-10f, 0f), new Vector2(4f, 90f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Sand, new Vector2(9f, 0f), new Vector2(5f, 90f)),
            });
            b.Structures.AddRange(new[]
            {
                Shrine(new Vector2(6f, 46f), new Vector2(2.6f, 1.8f), 4.4f),
                Wall(new Vector2(10f, 48f), new Vector2(0.35f, 3.5f)),
                Shelter(new Vector2(5f, -46f), new Vector2(1.8f, 2.2f)),
                Ruin(new Vector2(8f, -48f), new Vector2(2.5f, 0.4f), 1.8f, 0.45f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(9f, 52f), new Vector2(3.5f, 10f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-1f, 46f), new Vector2(10f, 1.4f)),
            });
            Scatter(b, 3101, 20, 0.6f, p => Tree(p, 0.6f, 4f));
            Scatter(b, 3102, 16, 1.3f, p => Rock(p, 1.3f, 2.2f));
            return b;
        }

        private static BattlefieldDefinition Desert()
        {
            var b = new BattlefieldDefinition
            {
                Id = "desert",
                BattlefieldName = "Desert",
                Description = "Palm groves and a caravan shelter mark the approaches to the oasis.",
                GroundTint = new Color(1.10f, 0.96f, 0.87f),
                HorizonRelief = 0.83f,
                Daylight = BattlefieldDefinition.DaylightPreset.Noon,
                TerrainSeed = 5,
                HeightAmplitude = 2.5f,
                BaseSurface = BattlefieldDefinition.SurfaceType.Sand,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                Tree(new Vector2(2.4f, -32f), 0.5f, 3.2f),
                Tree(new Vector2(-2.8f, -22.993336f), 0.5f, 3.2f),
                Tree(new Vector2(-13.2f, -22.993336f), 0.5f, 3.2f),
                Tree(new Vector2(-18.4f, -32f), 0.5f, 3.2f),
                Tree(new Vector2(-13.2f, -41.006664f), 0.5f, 3.2f),
                Tree(new Vector2(-2.8f, -41.006664f), 0.5f, 3.2f),
                Ruin(new Vector2(28f, 28f), new Vector2(1.6f, 0.7f), 2.6f, 0.4f),
                Ruin(new Vector2(30.8f, 29.6f), new Vector2(1.2f, 0.6f), 2f, 0.4f),
                Ruin(new Vector2(25.6f, 29.6f), new Vector2(1.1f, 0.6f), 1.8f, 0.4f),
                Tower(new Vector2(-44f, 24f), new Vector2(1.2f, 1.2f), 5.5f, 0.3f),
                Rock(new Vector2(36f, -36f), 1.2f),
                Rock(new Vector2(-36f, 36f), 1.2f),
                Rock(new Vector2(0f, 48f), 1.2f),
                Rock(new Vector2(0f, -48f), 1.2f),
                Rock(new Vector2(48f, -32f), 1.2f),
                Rock(new Vector2(-48f, -32f), 1.2f),
            });
            b.SurfaceRegions.Add(CircleSurface(
                BattlefieldDefinition.SurfaceType.Water, new Vector2(-8f, -32f), 6.4f));
            b.Structures.AddRange(new[]
            {
                Palm(new Vector2(-13f, -34f), 5.2f),
                Palm(new Vector2(-5f, -37f), 5.9f),
                Palm(new Vector2(-12f, -28f), 4.7f),
                Shelter(new Vector2(4f, -26f), new Vector2(2.1f, 1.7f)),
                Shelter(new Vector2(9f, -23f), new Vector2(1.6f, 2f)),
                Shrine(new Vector2(16f, 25f), new Vector2(2.4f, 2f), 3.9f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, -23f), new Vector2(17f, 1.6f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(16f, 25f), 5.3f),
            });
            Scatter(b, 501, 12, 0.5f, p => Tree(p, 0.5f, 3.2f));
            Scatter(b, 502, 20, 1.2f, p => Rock(p, 1.2f, 2f));
            return b;
        }

        private static BattlefieldDefinition Forest()
        {
            var b = new BattlefieldDefinition
            {
                Id = "forest",
                BattlefieldName = "Forest",
                Description = "A logging lane cuts through a dense forest past an abandoned woodland shrine.",
                GroundTint = new Color(0.90f, 1.02f, 0.91f),
                HorizonRelief = 1.21f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dusk,
                TerrainSeed = 42,
                HeightAmplitude = 1f,
                WeatherPreset = 1,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                Tree(new Vector2(0f, 32f), 0.57f, 4.54f),
                Tree(new Vector2(4f, 35f), 0.585f, 3.565f),
                Tree(new Vector2(-4f, 35f), 0.765f, 4.085f),
                Tree(new Vector2(2f, 28f), 0.56f, 4.53f),
                Tree(new Vector2(-2f, 28f), 0.65f, 3.79f),
                Tree(new Vector2(0f, -32f), 0.78f, 4.46f),
                Tree(new Vector2(4f, -29f), 0.795f, 5.485f),
                Tree(new Vector2(-4f, -29f), 0.625f, 4.005f),
                Tree(new Vector2(2f, -36f), 0.77f, 4.45f),
                Tree(new Vector2(-2f, -36f), 0.51f, 3.71f),
                Tree(new Vector2(32f, 28f), 0.76f, 4.08f),
                Tree(new Vector2(36f, 31f), 0.775f, 5.105f),
                Tree(new Vector2(28f, 31f), 0.605f, 3.625f),
                Tree(new Vector2(34f, 24f), 0.75f, 4.07f),
                Tree(new Vector2(30f, 24f), 0.84f, 5.33f),
                Tree(new Vector2(-32f, -28f), 0.59f, 4.92f),
                Tree(new Vector2(-28f, -25f), 0.605f, 3.945f),
                Tree(new Vector2(-36f, -25f), 0.785f, 4.465f),
                Tree(new Vector2(-30f, -32f), 0.58f, 4.91f),
                Tree(new Vector2(-34f, -32f), 0.67f, 4.17f),
                Tree(new Vector2(32f, -32f), 0.76f, 4.38f),
                Tree(new Vector2(36f, -29f), 0.775f, 5.405f),
                Tree(new Vector2(28f, -29f), 0.605f, 3.925f),
                Tree(new Vector2(34f, -36f), 0.75f, 4.37f),
                Tree(new Vector2(30f, -36f), 0.84f, 3.63f),
                Tree(new Vector2(-32f, 32f), 0.59f, 4.62f),
                Tree(new Vector2(-28f, 35f), 0.605f, 3.645f),
                Tree(new Vector2(-36f, 35f), 0.785f, 4.165f),
                Tree(new Vector2(-30f, 28f), 0.58f, 4.61f),
                Tree(new Vector2(-34f, 28f), 0.67f, 3.87f),
                Ruin(new Vector2(44f, 40f), new Vector2(1.8f, 0.7f), 3f, 0.4f),
                Ruin(new Vector2(47.2f, 41.2f), new Vector2(1.2f, 0.6f), 2.2f, 0.4f),
                Tower(new Vector2(44f, 37.2f), new Vector2(1f, 1f), 4f, 0.3f),
                Rock(new Vector2(16f, 28f), 1.1f, 1.8f),
                Rock(new Vector2(-16f, -28f), 1.1f, 1.8f),
                Rock(new Vector2(28f, 36f), 1.1f, 1.8f),
                Rock(new Vector2(-28f, -36f), 1.1f, 1.8f),
            });
            b.SurfaceRegions.Add(RectSurface(
                BattlefieldDefinition.SurfaceType.Forest, Vector2.zero, new Vector2(84f, 84f)));
            b.Structures.AddRange(new[]
            {
                Shrine(new Vector2(-10f, -20f), new Vector2(2.2f, 2.5f), 4.1f),
                Shelter(new Vector2(11f, 20f), new Vector2(2.4f, 1.8f)),
                Fence(new Vector2(10f, 24f), new Vector2(4.2f, 0.17f), 1.1f),
                Tree(new Vector2(-7f, -27f), 0.84f, 6.4f),
                Tree(new Vector2(-13f, -24f), 0.76f, 6.1f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(2f, -17f), new Vector2(3f, 16f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Grass, new Vector2(12f, 20f), 7f),
            });
            Scatter(b, 4201, 80, 0.65f, p => Tree(p, 0.65f, 4.3f));
            Scatter(b, 4202, 16, 1.1f, p => Rock(p, 1.1f, 1.8f));
            return b;
        }

        private static BattlefieldDefinition Grassland()
        {
            var b = new BattlefieldDefinition
            {
                Id = "grassland",
                BattlefieldName = "Plains",
                Description = "Farm lanes, pasture walls and a roadside sanctuary break up the open meadow.",
                GroundTint = new Color(1.03f, 1.04f, 0.96f),
                HorizonRelief = 1.05f,
                Daylight = BattlefieldDefinition.DaylightPreset.Noon,
                HeightAmplitude = 1.5f,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                Tree(new Vector2(0f, 40f), 0.6f, 4f),
                Tree(new Vector2(0f, -40f), 0.6f, 4f),
                Tree(new Vector2(44f, 32f), 0.6f, 4f),
                Tree(new Vector2(-44f, -32f), 0.6f, 4f),
                Tree(new Vector2(32f, 32f), 0.6f, 4f),
                Tree(new Vector2(-32f, 32f), 0.6f, 4f),
                Tree(new Vector2(32f, -32f), 0.6f, 4f),
                Tree(new Vector2(-32f, -32f), 0.6f, 4f),
                Rock(new Vector2(12f, 28f), 1.4f, 2.2f),
                Rock(new Vector2(-12f, -28f), 1.4f, 2.2f),
                Rock(new Vector2(24f, -44f), 1.4f, 2.2f),
                Rock(new Vector2(-24f, 44f), 1.4f, 2.2f),
                Ruin(new Vector2(-32f, -34f), new Vector2(1.6f, 0.7f), 2.8f, 0.4f),
                Ruin(new Vector2(-29.2f, -35.6f), new Vector2(1.2f, 0.6f), 2.2f, 0.4f),
                Ruin(new Vector2(-34.6f, -35.6f), new Vector2(1.2f, 0.6f), 2f, 0.4f),
                Tower(new Vector2(-32f, -31.2f), new Vector2(1.1f, 1.1f), 4.5f, 0.3f),
                // farmstead fences and a second ruined farm on the east plain
                Fence(new Vector2(-26f, -40f), new Vector2(2.5f, 0.15f), 1.2f),
                Fence(new Vector2(-38f, -28f), new Vector2(0.15f, 2.2f), 1.2f),
                Ruin(new Vector2(30f, -38f), new Vector2(1.5f, 0.7f), 2.4f, 0.4f),
                Tower(new Vector2(33f, -36f), new Vector2(1f, 1f), 4f, 0.3f),
            });
            b.Structures.AddRange(new[]
            {
                Shrine(new Vector2(5f, -18f), new Vector2(2.6f, 1.9f), 4f),
                Shelter(new Vector2(15f, 22f), new Vector2(2.3f, 2.1f)),
                Fence(new Vector2(10f, 25f), new Vector2(5f, 0.17f), 1.0f),
                Wall(new Vector2(-11f, -19f), new Vector2(3.8f, 0.32f)),
                Tree(new Vector2(18f, 19f), 0.68f, 5f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(2f, -15f), new Vector2(23f, 1.8f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(12f, 21f), new Vector2(8f, 4f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Grass, new Vector2(-15f, 25f), 9f),
            });
            Scatter(b, 1234501, 36, 0.6f, p => Tree(p, 0.6f, 4f));
            Scatter(b, 1234502, 20, 1.4f, p => Rock(p, 1.4f, 2.2f));
            return b;
        }

        private static BattlefieldDefinition Mountain()
        {
            var b = new BattlefieldDefinition
            {
                Id = "mountain",
                BattlefieldName = "Mountain Pass",
                Description = "A paved saddle threads between exposed scree and a pair of old customs posts.",
                GroundTint = new Color(0.96f, 0.98f, 1.09f),
                HorizonRelief = 1.85f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dusk,
                TerrainSeed = 7,
                HeightAmplitude = 6f,
                BaseSurface = BattlefieldDefinition.SurfaceType.Rock,
                WeatherPreset = 1,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                Tower(new Vector2(24f, 24f), new Vector2(1.4f, 1.4f), 6f, 0.3f),
                Tower(new Vector2(-24f, -24f), new Vector2(1.4f, 1.4f), 6f, 0.3f),
                Rock(new Vector2(16f, -16f), 1.2f),
                Rock(new Vector2(-16f, 16f), 1.4f, 2.9f),
                Rock(new Vector2(28f, -32f), 1.6f),
                Rock(new Vector2(-28f, 32f), 1.2f, 2.9f),
                Rock(new Vector2(48f, 28f), 1.4f),
                Rock(new Vector2(-48f, -28f), 1.6f, 2.9f),
                Rock(new Vector2(0f, 28f), 1.2f),
                Rock(new Vector2(0f, -28f), 1.4f, 2.9f),
                Rock(new Vector2(12f, 40f), 1.6f),
                Rock(new Vector2(-12f, -40f), 1.2f, 2.9f),
                Rock(new Vector2(36f, 40f), 1.4f),
                Rock(new Vector2(-36f, -40f), 1.6f, 2.9f),
                Wall(new Vector2(14f, 20f), new Vector2(0.5f, 4f)),
                Wall(new Vector2(-14f, -20f), new Vector2(0.5f, 4f)),
                Wall(new Vector2(14f, -20f), new Vector2(0.5f, 4f)),
                Wall(new Vector2(-14f, 20f), new Vector2(0.5f, 4f)),
            });
            b.SurfaceRegions.Add(RectSurface(
                BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(6f, 90f)));
            b.Structures.AddRange(new[]
            {
                Shrine(new Vector2(12f, 10.5f), new Vector2(2.1f, 1.6f), 4.3f),
                Shelter(new Vector2(-12f, -11.5f), new Vector2(1.9f, 2f)),
                Rock(new Vector2(21f, 13f), 2.0f, 4.1f),
                Rock(new Vector2(-19f, -13f), 2.1f, 4.5f),
                Wall(new Vector2(-9f, -15f), new Vector2(0.35f, 2f)),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(16f, 12f), 6f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(-16f, -12f), 6f),
            });
            Scatter(b, 701, 28, 1.3f, p => Rock(p, 1.3f, 2.4f), p => Mathf.Abs(p.x) > 9f);
            Scatter(b, 702, 8, 0.6f, p => Tree(p, 0.6f, 4f), p => Mathf.Abs(p.x) > 9f);
            return b;
        }

        // Wide river crossing the field east-west: a 16 m channel carved with gentle banks
        // (see BattlefieldBuilder), one timber bridge and four fords. The central ford at (0,0)
        // stays the meeting-point crossing; open water between crossings is impassable.
        private static BattlefieldDefinition River()
        {
            var b = new BattlefieldDefinition
            {
                Id = "river",
                BattlefieldName = "River Crossing",
                Description = "Exactly two crossings connect the banks: the western stone bridge and the central ford.",
                GroundTint = new Color(0.96f, 1.02f, 1.05f),
                HorizonRelief = 1.29f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dawn,
                TerrainSeed = 99,
                HeightAmplitude = 1.5f,
                WeatherPreset = 5,
                // Water spans z in [-8, 8] across the whole field, so both armies deploy on the
                // near/far banks: 127 m deep and 90 m wide, clear of the channel and the edge.
                DeploymentZoneA = new Vector2(-62f, -49f),
                DeploymentZoneB = new Vector2(62f, 49f),
                DeploymentHalfExtent = new Vector2(27f, 38f),
            };
            b.Structures.AddRange(new[]
            {
                Bridge(new Vector2(-32f, 0f), new Vector2(5f, 10.5f), 0.4f, masonry: true),
                Ford(new Vector2(0f, 0f), new Vector2(5.5f, 9.5f)),
                Tree(new Vector2(-8f, 16.5f), 0.6f, 4f),
                Tree(new Vector2(-8f, -16.5f), 0.6f, 4f),
                Tree(new Vector2(12f, 14f), 0.6f, 4f),
                Tree(new Vector2(-12f, 14f), 0.6f, 4f),
                Tree(new Vector2(12f, -14f), 0.6f, 4f),
                Tree(new Vector2(-12f, -14f), 0.6f, 4f),
                Tree(new Vector2(28f, -32f), 0.6f, 4f),
                Tree(new Vector2(-28f, 32f), 0.6f, 4f),
                Rock(new Vector2(24f, -24f), 1.3f, 2.2f),
                Rock(new Vector2(-24f, 24f), 1.3f, 2.2f),
                Rock(new Vector2(44f, -12f), 1.3f, 2.2f),
                Rock(new Vector2(-44f, 20f), 1.3f, 2.2f),
                Rock(new Vector2(0f, 40f), 1.3f, 2.2f),
                Rock(new Vector2(0f, -40f), 1.3f, 2.2f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Water, Vector2.zero, new Vector2(90f, 8f)),
                // trampled dirt banks along the waterline
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, 11f), new Vector2(90f, 3f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, -11f), new Vector2(90f, 3f)),
            });
            b.Structures.AddRange(new[]
            {
                Tower(new Vector2(-24f, 13.5f), new Vector2(1.2f, 1.2f), 5.5f, 0.4f),
                Shrine(new Vector2(10f, -15f), new Vector2(2.1f, 1.6f), 3.5f),
                Shelter(new Vector2(-13f, 17f), new Vector2(2.2f, 1.7f)),
                Wall(new Vector2(10f, -19f), new Vector2(2.5f, 0.35f)),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-32f, 14f), new Vector2(3.5f, 5f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-32f, -14f), new Vector2(3.5f, 5f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, -14f), new Vector2(4.5f, 5f)),
            });
            Scatter(b, 9901, 28, 0.6f, p => Tree(p, 0.6f, 4f), AwayFromCrossings);
            Scatter(b, 9902, 16, 1.3f, p => Rock(p, 1.3f, 2.2f), AwayFromCrossings);
            return b;
            bool AwayFromCrossings(Vector2 p)
                => Mathf.Abs(p.y) > 23f || (Mathf.Abs(p.x) > 8f && Mathf.Abs(p.x + 32f) > 8f);
        }

        // A ruined road junction. Two roads cross on open ground; the ruins, gate towers and
        // wall stubs sit off the crossing so both armies can still reach the middle.
        private static BattlefieldDefinition Crossroads()
        {
            var b = new BattlefieldDefinition
            {
                Id = "crossroads",
                BattlefieldName = "Ruined Crossroads",
                Description = "A ruined settlement surrounds the stone road junction, with courtyards on both flanks.",
                GroundTint = new Color(1.05f, 0.99f, 0.91f),
                HorizonRelief = 1.17f,
                Daylight = BattlefieldDefinition.DaylightPreset.Noon,
                TerrainSeed = 17,
                HeightAmplitude = 1.6f,
                WeatherPreset = 0,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                // ruined roadside buildings around the junction
                Ruin(new Vector2(-11f, 12.8f), new Vector2(1.5f, 0.7f), 2.6f, 0.4f),
                Ruin(new Vector2(12.8f, 13f), new Vector2(1.4f, 0.7f), 2.2f, 0.4f),
                Ruin(new Vector2(-12f, -12.8f), new Vector2(1.4f, 0.6f), 2f, 0.4f),
                Ruin(new Vector2(11.2f, -12.8f), new Vector2(1.6f, 0.7f), 2.4f, 0.4f),
                // broken gate towers flanking the north-south road, clear of both deployment zones
                Tower(new Vector2(-8f, 28f), new Vector2(1.1f, 1.1f), 5.2f, 0.3f),
                Tower(new Vector2(8f, -28f), new Vector2(1.1f, 1.1f), 4.8f, 0.3f),
                // wall stubs, never a continuous barricade across the field
                Wall(new Vector2(-12f, 27f), new Vector2(2.6f, 0.45f)),
                Wall(new Vector2(13f, 29.6f), new Vector2(2.4f, 0.45f)),
                Wall(new Vector2(-27f, 29f), new Vector2(0.45f, 2.8f)),
                // roadside fences
                Fence(new Vector2(-4f, 34f), new Vector2(2.2f, 0.15f), 1.2f),
                Fence(new Vector2(6f, -33f), new Vector2(0.15f, 2.4f), 1.2f),
                // timber barricades on the side tracks
                Barricade(new Vector2(-15f, -26f), new Vector2(1.6f, 0.45f), 1.3f),
                Barricade(new Vector2(14f, 33f), new Vector2(1.5f, 0.45f), 1.3f),
                // boulders
                Rock(new Vector2(14.6f, 17.6f), 1f, 2f),
                Rock(new Vector2(-14.2f, -16.8f), 1f, 2.2f),
                Rock(new Vector2(0f, 26f), 1.2f, 2f),
                Rock(new Vector2(-6f, -36f), 1.3f, 2.4f),
                Rock(new Vector2(7f, 40f), 1.2f, 2.2f),
                Rock(new Vector2(-36f, -32f), 1.4f, 2.6f),
                // olives
                Tree(new Vector2(-14f, 23f), 0.6f, 4.2f),
                Tree(new Vector2(-7f, 32f), 0.6f, 3.8f),
                Tree(new Vector2(5f, 28f), 0.6f, 4.4f),
                Tree(new Vector2(13f, 24f), 0.6f, 3.6f),
                Tree(new Vector2(-12f, -27f), 0.6f, 4f),
                Tree(new Vector2(3f, -35f), 0.6f, 4.5f),
                Tree(new Vector2(15f, -26f), 0.6f, 3.9f),
                Tree(new Vector2(-32f, 30f), 0.6f, 4.3f),
                Tree(new Vector2(33f, -33f), 0.6f, 3.7f),
                Tree(new Vector2(-38f, -27f), 0.6f, 4.1f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(90f, 4.8f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(4.8f, 90f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(-12f, 14f), new Vector2(8f, 6f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(11f, -14f), new Vector2(7f, 6f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(-15f, -15f), new Vector2(5f, 5f)),
            });
            b.Structures.AddRange(new[]
            {
                Shrine(new Vector2(-5f, 21f), new Vector2(2.8f, 2.1f), 4.6f),
                Shelter(new Vector2(19f, -21f), new Vector2(2.0f, 1.8f)),
                Wall(new Vector2(17f, -24f), new Vector2(3.1f, 0.38f)),
                Ruin(new Vector2(-7f, -25f), new Vector2(2.8f, 0.40f), 2.5f, 0.45f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(-5f, 22f), new Vector2(6f, 4.8f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(19f, -22f), new Vector2(5f, 5f)),
            });
            Scatter(b, 1701, 24, 0.6f, p => Tree(p, 0.6f, 4f));
            Scatter(b, 1702, 16, 1.2f, p => Rock(p, 1.2f, 2.2f));
            Scatter(b, 1703, 4, 1.5f, p => Ruin(p, new Vector2(1.4f, 0.6f), 2.2f, 0.4f));
            return b;
        }

        // A wooded valley with a stream cutting the field north-south. The stream is crossed by
        // a timber bridge in the north and a ford in the south; the open valley floor between
        // them stays clear so both armies can meet in the middle.
        private static BattlefieldDefinition WoodedValley()
        {
            var b = new BattlefieldDefinition
            {
                Id = "woodedvalley",
                BattlefieldName = "Wooded Valley",
                Description = "Low mist fills the valley below a riverside hamlet and watch towers.",
                GroundTint = new Color(0.91f, 1.02f, 1.04f),
                HorizonRelief = 1.66f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dawn,
                TerrainSeed = 73,
                HeightAmplitude = 2.4f,
                WeatherPreset = 1,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                // crossings over the two stream reaches
                Bridge(new Vector2(0f, 38f), new Vector2(5f, 4.2f), 0.5f),
                Ford(new Vector2(0f, -38f), new Vector2(5.2f, 3.6f)),
                // ridge watchtowers (outside the deployment rectangles)
                Tower(new Vector2(-48f, 52f), new Vector2(1.2f, 1.2f), 5f, 0.3f),
                Tower(new Vector2(48f, -52f), new Vector2(1.2f, 1.2f), 5f, 0.3f),
                // ruined mill, hut and woodland longhouse
                Ruin(new Vector2(-9.6f, 39.2f), new Vector2(1.4f, 0.6f), 2.4f, 0.4f),
                Ruin(new Vector2(9.2f, -37.2f), new Vector2(1.3f, 0.6f), 2.2f, 0.4f),
                Ruin(new Vector2(-42f, 42f), new Vector2(1.6f, 0.7f), 2.8f, 0.4f),
                // logging barricades across the dirt lane, clear of both deployment zones
                Barricade(new Vector2(-8f, 27f), new Vector2(1.6f, 0.45f), 1.3f),
                Barricade(new Vector2(8f, -27f), new Vector2(1.6f, 0.45f), 1.3f),
                // pasture fences
                Fence(new Vector2(-12f, -28f), new Vector2(2.5f, 0.15f), 1.2f),
                Fence(new Vector2(13f, 27f), new Vector2(0.15f, 2.2f), 1.2f),
                // boulders
                Rock(new Vector2(14.4f, 13.2f), 1f, 2f),
                Rock(new Vector2(-14.8f, -13.6f), 1f, 2.2f),
                Rock(new Vector2(13f, 50f), 1.2f, 2.2f),
                Rock(new Vector2(-13f, -50f), 1.2f, 2.4f),
                Rock(new Vector2(-32f, 31f), 1.3f, 2.4f),
                Rock(new Vector2(32f, -31f), 1.3f, 2.4f),
                Rock(new Vector2(25f, 27f), 1f, 2f),
                Rock(new Vector2(-25f, -27f), 1f, 2f),
                // scattered valley trees
                Tree(new Vector2(-13f, 16f), 0.6f, 4f),
                Tree(new Vector2(13f, -16f), 0.6f, 4.2f),
                Tree(new Vector2(-14f, -13.6f), 0.6f, 3.8f),
                Tree(new Vector2(15f, 13f), 0.6f, 4.1f),
                // north-west grove
                Tree(new Vector2(-23f, 27f), 0.6f, 4.4f),
                Tree(new Vector2(-27f, 31f), 0.6f, 4.8f),
                Tree(new Vector2(-21f, 33f), 0.6f, 4.1f),
                Tree(new Vector2(-31f, 29f), 0.6f, 4.6f),
                Tree(new Vector2(-25f, 37f), 0.6f, 4f),
                Tree(new Vector2(-35f, 35f), 0.6f, 4.3f),
                Tree(new Vector2(-29f, 43f), 0.6f, 4.7f),
                Tree(new Vector2(-41f, 39f), 0.6f, 4.2f),
                Tree(new Vector2(-20f, 49f), 0.6f, 4.5f),
                Tree(new Vector2(-32f, 51f), 0.6f, 4f),
                // north-east grove
                Tree(new Vector2(23f, 27f), 0.6f, 4.5f),
                Tree(new Vector2(27f, 31f), 0.6f, 4f),
                Tree(new Vector2(21f, 33f), 0.6f, 4.7f),
                Tree(new Vector2(31f, 29f), 0.6f, 4.3f),
                Tree(new Vector2(25f, 37f), 0.6f, 4.6f),
                Tree(new Vector2(35f, 35f), 0.6f, 4.1f),
                Tree(new Vector2(29f, 43f), 0.6f, 4.4f),
                Tree(new Vector2(41f, 39f), 0.6f, 4.8f),
                // south-west grove
                Tree(new Vector2(-23f, -27f), 0.6f, 4.2f),
                Tree(new Vector2(-27f, -31f), 0.6f, 4.6f),
                Tree(new Vector2(-21f, -33f), 0.6f, 4f),
                Tree(new Vector2(-31f, -29f), 0.6f, 4.8f),
                Tree(new Vector2(-25f, -37f), 0.6f, 4.3f),
                Tree(new Vector2(-35f, -35f), 0.6f, 4.1f),
                Tree(new Vector2(-29f, -43f), 0.6f, 4.5f),
                Tree(new Vector2(-41f, -39f), 0.6f, 4.7f),
                // south-east grove
                Tree(new Vector2(23f, -27f), 0.6f, 4.4f),
                Tree(new Vector2(27f, -31f), 0.6f, 4.8f),
                Tree(new Vector2(21f, -33f), 0.6f, 4.1f),
                Tree(new Vector2(31f, -29f), 0.6f, 4.6f),
                Tree(new Vector2(25f, -37f), 0.6f, 4.2f),
                // deep woods at the valley ends
                Tree(new Vector2(-48f, 48f), 0.6f, 4.3f),
                Tree(new Vector2(48f, 48f), 0.6f, 4.6f),
                Tree(new Vector2(-48f, -48f), 0.6f, 4.4f),
                Tree(new Vector2(48f, -48f), 0.6f, 4.1f),
                Tree(new Vector2(-16f, 54f), 0.6f, 4.5f),
                Tree(new Vector2(16f, -54f), 0.6f, 4.2f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, Vector2.zero, new Vector2(10f, 90f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Forest, new Vector2(-44f, 0f), new Vector2(16f, 90f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Forest, new Vector2(44f, 0f), new Vector2(16f, 90f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Forest, new Vector2(0f, 52f), new Vector2(90f, 8f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Forest, new Vector2(0f, -52f), new Vector2(90f, 8f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Water, new Vector2(0f, -38f), new Vector2(4.4f, 22f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Water, new Vector2(0f, 38f), new Vector2(4.4f, 22f)),
            });
            b.Structures.AddRange(new[]
            {
                Shelter(new Vector2(14.5f, 25f), new Vector2(2.2f, 1.9f)),
                Shelter(new Vector2(20f, 25f), new Vector2(1.8f, 2.0f)),
                Shrine(new Vector2(-15f, -24f), new Vector2(2.8f, 1.8f), 4.3f),
                Fence(new Vector2(17f, 30f), new Vector2(3.6f, 0.17f), 1.0f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                CircleSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(17f, 26f), 6f),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-15f, -33f), new Vector2(1.7f, 11f)),
            });
            Scatter(b, 7301, 48, 0.6f, p => Tree(p, 0.6f, 4.2f),
                p => !(Mathf.Abs(p.x) <= 8f && Mathf.Abs(p.y) >= 14f));
            Scatter(b, 7302, 16, 1.2f, p => Rock(p, 1.2f, 2.2f),
                p => !(Mathf.Abs(p.x) <= 8f && Mathf.Abs(p.y) >= 14f));
            return b;
        }

        // A caravan outpost on the sand: a broken curtain wall with a gate and a breach, ruined
        // barracks inside, an oasis with a stony inlet and palms on the verges. The camp keeps
        // its human-scale footprint and sits north of the road; the oasis and dunes scale out.
        private static BattlefieldDefinition DesertOutpost()
        {
            var b = new BattlefieldDefinition
            {
                Id = "desertoutpost",
                BattlefieldName = "Desert Outpost",
                Description = "A garrison, caravan tents and palms cluster around the fortified watering hole.",
                GroundTint = new Color(1.10f, 0.99f, 0.90f),
                HorizonRelief = 0.92f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dusk,
                TerrainSeed = 29,
                HeightAmplitude = 2f,
                BaseSurface = BattlefieldDefinition.SurfaceType.Sand,
                WeatherPreset = 1,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                // curtain wall: gate gap on the south, breach on the north
                Wall(new Vector2(-5.5f, 31.5f), new Vector2(0.45f, 3f)),
                Wall(new Vector2(5.5f, 31.5f), new Vector2(0.45f, 3f)),
                Wall(new Vector2(-3.6f, 28.1f), new Vector2(2f, 0.45f)),
                Wall(new Vector2(4.6f, 28.1f), new Vector2(1f, 0.45f)),
                Wall(new Vector2(-3f, 35.9f), new Vector2(1.5f, 0.45f)),
                Wall(new Vector2(3.4f, 35.9f), new Vector2(1.1f, 0.45f)),
                // corner towers
                Tower(new Vector2(-5.5f, 28.1f), new Vector2(1.1f, 1.1f), 4.6f, 0.3f),
                Tower(new Vector2(5.5f, 34.9f), new Vector2(1.1f, 1.1f), 4.4f, 0.3f),
                Tower(new Vector2(-5.5f, 34.9f), new Vector2(1.1f, 1.1f), 4.8f, 0.3f),
                // ruined caravanserai inside the walls
                Ruin(new Vector2(-2.6f, 31.1f), new Vector2(1.6f, 0.7f), 2.6f, 0.4f),
                Ruin(new Vector2(-2.9f, 33.7f), new Vector2(1.3f, 0.6f), 2f, 0.4f),
                Ruin(new Vector2(2.8f, 33.9f), new Vector2(1f, 0.5f), 1.6f, 0.4f),
                Ruin(new Vector2(2.6f, 32.3f), new Vector2(1.5f, 0.6f), 2.3f, 0.4f),
                // stony inlet into the oasis
                Ford(new Vector2(0f, 44.5f), new Vector2(2.4f, 1.6f)),
                // palisade fences
                Fence(new Vector2(-8f, 29.5f), new Vector2(0.15f, 2f), 1.2f),
                Fence(new Vector2(8f, 32.5f), new Vector2(0.15f, 2.2f), 1.2f),
                Fence(new Vector2(-6f, 24f), new Vector2(2f, 0.15f), 1.2f),
                // barricades on the caravan road
                Barricade(new Vector2(1.5f, 26f), new Vector2(1.2f, 0.45f), 1.3f),
                Barricade(new Vector2(-28f, 28.5f), new Vector2(1.5f, 0.45f), 1.3f),
                // palms and olives
                Tree(new Vector2(10f, 44f), 0.55f, 3.6f),
                Tree(new Vector2(-9f, 45f), 0.55f, 3.4f),
                Tree(new Vector2(13f, 49f), 0.55f, 3.8f),
                Tree(new Vector2(-13f, 51f), 0.55f, 3.2f),
                Tree(new Vector2(-17f, 40f), 0.6f, 4f),
                Tree(new Vector2(22f, 27f), 0.6f, 4.2f),
                Tree(new Vector2(-24f, 35f), 0.6f, 3.8f),
                Tree(new Vector2(31f, -30f), 0.6f, 4.4f),
                Tree(new Vector2(-32f, -33f), 0.6f, 3.6f),
                Tree(new Vector2(8f, -16f), 0.6f, 3.4f),
                // boulders
                Rock(new Vector2(-14.2f, -13.2f), 1f, 2f),
                Rock(new Vector2(14.2f, -13.6f), 1f, 2.2f),
                Rock(new Vector2(0f, -26f), 1.3f, 2.4f),
                Rock(new Vector2(-36f, 26f), 1.2f, 2.2f),
                Rock(new Vector2(36f, 28f), 1.2f, 2f),
                Rock(new Vector2(-26f, -38f), 1.4f, 2.6f),
                Rock(new Vector2(26f, 40f), 1.4f, 2.4f),
                Rock(new Vector2(-9f, 51.6f), 1f, 1.8f),
                Rock(new Vector2(18f, -36f), 1.2f, 2.2f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(90f, 5.2f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, 32f), new Vector2(16f, 16f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Sand, new Vector2(0f, 49f), new Vector2(16f, 11f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(36f, 40f), new Vector2(10f, 8f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(-28f, -36f), 8f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Water, new Vector2(0f, 49f), 6.8f),
            });
            b.Structures.AddRange(new[]
            {
                Shelter(new Vector2(15f, 31f), new Vector2(2.5f, 1.9f)),
                Shelter(new Vector2(19f, 35f), new Vector2(2.0f, 1.7f)),
                Palm(new Vector2(6f, 44f), 5.8f),
                Palm(new Vector2(-6f, 47f), 5.2f),
                Shrine(new Vector2(-13f, 35f), new Vector2(2.4f, 1.9f), 4.1f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(15f, 33f), new Vector2(7f, 5f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(-13f, 35f), new Vector2(4f, 3.7f)),
            });
            Scatter(b, 2901, 20, 0.55f, p => Tree(p, 0.55f, 3.5f),
                p => !(Mathf.Abs(p.x) <= 10f && p.y >= 22f && p.y <= 40f));
            Scatter(b, 2902, 16, 1.2f, p => Rock(p, 1.2f, 2.2f),
                p => !(Mathf.Abs(p.x) <= 10f && p.y >= 22f && p.y <= 40f));
            return b;
        }

        // The killing ground at Cannae: a broad, almost level wheat plain. Two river camps and
        // scattered command posts sit beyond the deployment bands so the centre stays a genuine
        // cavalry arena; the dry watercourse and trampled lanes are surface-only, never blockers.
        private static BattlefieldDefinition Cannae()
        {
            var b = new BattlefieldDefinition
            {
                Id = "cannae",
                BattlefieldName = "Cannae",
                Description = "An open wheat plain with dry watercourses and two fortified river camps. Space for cavalry to swing wide.",
                GroundTint = new Color(1.08f, 1.03f, 0.86f),
                HorizonRelief = 0.72f,
                Daylight = BattlefieldDefinition.DaylightPreset.Noon,
                TerrainSeed = 211,
                HeightAmplitude = 0.8f,
                WeatherPreset = 0,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                Tower(new Vector2(-18f, 62f), new Vector2(1.2f, 1.2f), 5.4f, 0.3f),
                Tower(new Vector2(18f, -62f), new Vector2(1.2f, 1.2f), 5.4f, 0.3f),
                Tower(new Vector2(-10f, 70f), new Vector2(1.0f, 1.0f), 4.8f, 0.3f),
                Tower(new Vector2(10f, -70f), new Vector2(1.0f, 1.0f), 4.8f, 0.3f),
                Ruin(new Vector2(-24f, 58f), new Vector2(1.5f, 0.7f), 2.5f, 0.4f),
                Ruin(new Vector2(24f, -58f), new Vector2(1.5f, 0.7f), 2.5f, 0.4f),
                Camp(new Vector2(-6f, 68f), 4.5f),
                Camp(new Vector2(6f, -68f), 4.5f),
                Tent(new Vector2(-14f, 64f), 1.4f),
                Tent(new Vector2(14f, -64f), 1.4f),
                Tent(new Vector2(0f, 72f), 1.4f),
                Tent(new Vector2(0f, -72f), 1.4f),
                Tree(new Vector2(-26f, 44f), 0.6f, 4.0f),
                Tree(new Vector2(26f, -44f), 0.6f, 4.0f),
                Tree(new Vector2(-20f, 52f), 0.6f, 4.2f),
                Tree(new Vector2(20f, -52f), 0.6f, 4.2f),
                Rock(new Vector2(0f, 50f), 1.2f, 2.0f),
                Rock(new Vector2(4f, -52f), 1.2f, 2.0f),
                Fence(new Vector2(-8f, 56f), new Vector2(2.2f, 0.15f), 1.1f),
                Fence(new Vector2(8f, -56f), new Vector2(2.2f, 0.15f), 1.1f),
                Barricade(new Vector2(0f, 58f), new Vector2(1.6f, 0.45f), 1.3f),
                Barricade(new Vector2(0f, -58f), new Vector2(1.6f, 0.45f), 1.3f),
                Wall(new Vector2(-18f, 58f), new Vector2(2.6f, 0.40f)),
                Wall(new Vector2(18f, -58f), new Vector2(2.6f, 0.40f)),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(90f, 5.0f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Sand, new Vector2(0f, 44f), new Vector2(34f, 6f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Sand, new Vector2(0f, -44f), new Vector2(34f, 6f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(-18f, 62f), 8f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(18f, -62f), 8f),
            });
            Scatter(b, 21101, 18, 0.6f, p => Tree(p, 0.6f, 4f),
                p => Mathf.Abs(p.y) > 42f || Mathf.Abs(p.x) < 14f);
            Scatter(b, 21102, 14, 1.2f, p => Rock(p, 1.2f, 2.2f),
                p => Mathf.Abs(p.y) > 42f || Mathf.Abs(p.x) < 14f);
            return b;
        }

        // Zama: broken semi-arid ground with a chain of wells and shallow earthworks. The wells
        // are surface regions (not walls), so the battleflows around them instead of jamming.
        private static BattlefieldDefinition Zama()
        {
            var b = new BattlefieldDefinition
            {
                Id = "zama",
                BattlefieldName = "Zama",
                Description = "Sun-scorched rolling ground, scattered wells and a line of hastily dug earthworks.",
                GroundTint = new Color(1.12f, 0.98f, 0.82f),
                HorizonRelief = 1.12f,
                Daylight = BattlefieldDefinition.DaylightPreset.Noon,
                TerrainSeed = 233,
                HeightAmplitude = 2.2f,
                BaseSurface = BattlefieldDefinition.SurfaceType.Sand,
                WeatherPreset = 0,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                Tower(new Vector2(-12f, 56f), new Vector2(1.1f, 1.1f), 5.0f, 0.3f),
                Tower(new Vector2(12f, -56f), new Vector2(1.1f, 1.1f), 5.0f, 0.3f),
                Ruin(new Vector2(-20f, 62f), new Vector2(1.6f, 0.7f), 2.8f, 0.45f),
                Ruin(new Vector2(20f, -62f), new Vector2(1.6f, 0.7f), 2.8f, 0.45f),
                Shrine(new Vector2(0f, 28f), new Vector2(2.4f, 1.8f), 4.0f),
                Shelter(new Vector2(0f, -28f), new Vector2(2.2f, 1.8f)),
                Camp(new Vector2(-4f, 66f), 4.2f),
                Camp(new Vector2(4f, -66f), 4.2f),
                Tent(new Vector2(-12f, 62f), 1.4f),
                Tent(new Vector2(12f, -62f), 1.4f),
                Palm(new Vector2(6f, 58f), 5.6f),
                Palm(new Vector2(-6f, 60f), 5.2f),
                Palm(new Vector2(-8f, -58f), 5.0f),
                Palm(new Vector2(8f, -60f), 5.4f),
                Rock(new Vector2(-18f, 34f), 1.3f, 2.4f),
                Rock(new Vector2(18f, -34f), 1.3f, 2.4f),
                Rock(new Vector2(0f, 46f), 1.4f, 2.6f),
                Rock(new Vector2(0f, -46f), 1.4f, 2.6f),
                Fence(new Vector2(-10f, 36f), new Vector2(2.4f, 0.15f), 1.2f),
                Fence(new Vector2(10f, -36f), new Vector2(2.4f, 0.15f), 1.2f),
                Barricade(new Vector2(-6f, 22f), new Vector2(1.6f, 0.45f), 1.3f),
                Barricade(new Vector2(6f, -22f), new Vector2(1.6f, 0.45f), 1.3f),
                Wall(new Vector2(-16f, 26f), new Vector2(2.8f, 0.40f)),
                Wall(new Vector2(16f, -26f), new Vector2(2.8f, 0.40f)),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(90f, 4.6f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, 30f), new Vector2(26f, 7f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, -30f), new Vector2(26f, 7f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Water, new Vector2(0f, 58f), 7.2f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Water, new Vector2(0f, -58f), 7.2f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(-18f, 34f), 6f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(18f, -34f), 6f),
            });
            Scatter(b, 23301, 16, 0.55f, p => Tree(p, 0.55f, 3.5f),
                p => Mathf.Abs(p.y) > 40f || Mathf.Abs(p.x) < 12f);
            Scatter(b, 23302, 18, 1.2f, p => Rock(p, 1.2f, 2.2f),
                p => Mathf.Abs(p.y) > 40f || Mathf.Abs(p.x) < 12f);
            return b;
        }

        // Gaugamela: the broad northern Mesopotamian plain. Dry irrigation cuts and trampled
        // mustering lanes are surface-only, so the flanks stay genuinely open for cavalry; the
        // royal camp and a line of earthworks give the centre some cover without walling it off.
        private static BattlefieldDefinition Gaugamela()
        {
            var b = new BattlefieldDefinition
            {
                Id = "gaugamela",
                BattlefieldName = "Gaugamela",
                Description = "A vast dusty plain crossed by dry canals, with a royal camp and trampled mustering grounds. Open ground for massed cavalry.",
                GroundTint = new Color(1.06f, 0.96f, 0.78f),
                HorizonRelief = 0.55f,
                Daylight = BattlefieldDefinition.DaylightPreset.Noon,
                TerrainSeed = 307,
                HeightAmplitude = 0.85f,
                BaseSurface = BattlefieldDefinition.SurfaceType.Sand,
                WeatherPreset = 0,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.Structures.AddRange(new[]
            {
                Camp(new Vector2(0f, 62f), 5.2f),
                Camp(new Vector2(0f, -62f), 4.4f),
                Tower(new Vector2(-16f, 56f), new Vector2(1.1f, 1.1f), 5.2f, 0.3f),
                Tower(new Vector2(16f, -56f), new Vector2(1.1f, 1.1f), 5.2f, 0.3f),
                Tower(new Vector2(-12f, 66f), new Vector2(0.9f, 0.9f), 4.6f, 0.3f),
                Tower(new Vector2(12f, -66f), new Vector2(0.9f, 0.9f), 4.6f, 0.3f),
                Ruin(new Vector2(-22f, 52f), new Vector2(1.7f, 0.8f), 2.6f, 0.45f),
                Ruin(new Vector2(22f, -52f), new Vector2(1.7f, 0.8f), 2.6f, 0.45f),
                Shrine(new Vector2(0f, 34f), new Vector2(2.2f, 1.6f), 3.6f),
                Shelter(new Vector2(0f, -34f), new Vector2(2.0f, 1.6f)),
                Tent(new Vector2(-10f, 60f), 1.5f),
                Tent(new Vector2(10f, -60f), 1.5f),
                Tent(new Vector2(6f, 66f), 1.4f),
                Tent(new Vector2(-6f, -66f), 1.4f),
                Palm(new Vector2(8f, 58f), 5.4f),
                Palm(new Vector2(-8f, -58f), 5.2f),
                Rock(new Vector2(-20f, 36f), 1.3f, 2.3f),
                Rock(new Vector2(20f, -36f), 1.3f, 2.3f),
                Rock(new Vector2(0f, 48f), 1.4f, 2.6f),
                Rock(new Vector2(0f, -48f), 1.4f, 2.6f),
                Fence(new Vector2(-10f, 44f), new Vector2(2.6f, 0.15f), 1.1f),
                Fence(new Vector2(10f, -44f), new Vector2(2.6f, 0.15f), 1.1f),
                Palisade(new Vector2(-24f, 42f), new Vector2(2.2f, 0.25f)),
                Palisade(new Vector2(24f, -42f), new Vector2(2.2f, 0.25f)),
                Barricade(new Vector2(-14f, 26f), new Vector2(1.7f, 0.45f), 1.3f),
                Barricade(new Vector2(14f, -26f), new Vector2(1.7f, 0.45f), 1.3f),
                Wall(new Vector2(-18f, 30f), new Vector2(2.8f, 0.40f)),
                Wall(new Vector2(18f, -30f), new Vector2(2.8f, 0.40f)),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(90f, 5.0f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(-32f, 18f), new Vector2(4f, 40f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(32f, -18f), new Vector2(4f, 40f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, 46f), new Vector2(30f, 6f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, -46f), new Vector2(30f, 6f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, 62f), 9f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Dirt, new Vector2(0f, -62f), 8f),
            });
            Scatter(b, 30701, 18, 0.55f, p => Tree(p, 0.55f, 3.4f),
                p => Mathf.Abs(p.y) > 42f || Mathf.Abs(p.x) < 14f);
            Scatter(b, 30702, 20, 1.2f, p => Rock(p, 1.2f, 2.1f),
                p => Mathf.Abs(p.y) > 42f || Mathf.Abs(p.x) < 14f);
            return b;
        }

        // Builds a medium 68 x 68 m stone fort around the battlefield centre for Hold Ground mode:
        // solid curtain walls on all four sides, 4 wide open entrances (N/S/E/W) flanked by
        // gatehouse towers, corner watchtowers, internal tents/shelters/barricades and cobbled
        // cross-avenues. Operates in post-scale world coordinates so any field map can host it.
        public static void ApplyHoldGroundFort(BattlefieldDefinition map)
        {
            if (map == null) return;
            const float half = 34f;
            const float gapHalf = 6.5f; // 13 m wide open entrances on all 4 sides
            const float clearRadius = half + 18f;

            // Clear random scenery and water inside the fort + approach apron.
            map.Structures.RemoveAll(s =>
                Mathf.Abs(s.Position.x) <= clearRadius && Mathf.Abs(s.Position.y) <= clearRadius);
            map.SurfaceRegions.RemoveAll(r =>
                r.Surface == BattlefieldDefinition.SurfaceType.Water
                && Mathf.Abs(r.Center.x) <= clearRadius + r.Radius + r.HalfExtent.x
                && Mathf.Abs(r.Center.y) <= clearRadius + r.Radius + r.HalfExtent.y);

            map.HasObjective = true;
            map.ObjectivePosition = Vector2.zero;

            // Stone walls on all 4 sides with 4 wide Rome II castrum entrances (west, east, north, south).
            AddWorldWallRun(map, -half, half, half, true, gapHalf, 1.4f, 5.2f);
            AddWorldWallRun(map, -half, half, -half, true, gapHalf, 1.4f, 5.2f);
            AddWorldWallRun(map, -half, half, -half, false, gapHalf, 1.4f, 5.2f);
            AddWorldWallRun(map, -half, half, half, false, gapHalf, 1.4f, 5.2f);

            map.Structures.AddRange(new[]
            {
                // 4 corner watchtowers + 4 mid-wall bastions (1 ranged unit per tower)
                Tower(new Vector2(-half, half), new Vector2(2.6f, 2.6f), 9.2f, 0.35f),
                Tower(new Vector2(half, half), new Vector2(2.6f, 2.6f), 9.2f, 0.35f),
                Tower(new Vector2(-half, -half), new Vector2(2.6f, 2.6f), 9.2f, 0.35f),
                Tower(new Vector2(half, -half), new Vector2(2.6f, 2.6f), 9.2f, 0.35f),
                Tower(new Vector2(-half, 21f), new Vector2(2.3f, 2.3f), 8.4f, 0.35f),
                Tower(new Vector2(half, -21f), new Vector2(2.3f, 2.3f), 8.4f, 0.35f),
                Tower(new Vector2(21f, half), new Vector2(2.3f, 2.3f), 8.4f, 0.35f),
                Tower(new Vector2(-21f, -half), new Vector2(2.3f, 2.3f), 8.4f, 0.35f),
                // 8 tall gatehouse towers framing the 4 castrum entrances
                Tower(new Vector2(-half, gapHalf + 2.1f), new Vector2(2.1f, 2.1f), 8.2f, 0.35f),
                Tower(new Vector2(-half, -gapHalf - 2.1f), new Vector2(2.1f, 2.1f), 8.2f, 0.35f),
                Tower(new Vector2(half, gapHalf + 2.1f), new Vector2(2.1f, 2.1f), 8.2f, 0.35f),
                Tower(new Vector2(half, -gapHalf - 2.1f), new Vector2(2.1f, 2.1f), 8.2f, 0.35f),
                Tower(new Vector2(-gapHalf - 2.1f, half), new Vector2(2.1f, 2.1f), 8.2f, 0.35f),
                Tower(new Vector2(gapHalf + 2.1f, half), new Vector2(2.1f, 2.1f), 8.2f, 0.35f),
                Tower(new Vector2(-gapHalf - 2.1f, -half), new Vector2(2.1f, 2.1f), 8.2f, 0.35f),
                Tower(new Vector2(gapHalf + 2.1f, -half), new Vector2(2.1f, 2.1f), 8.2f, 0.35f),
                // Exterior temple near the NE flank of the fort (clear of interior & all 4 entrances),
                // plus castrum interior barracks, praetorium tents & supply stalls.
                Shrine(new Vector2(46f, 44f), new Vector2(3.6f, 2.6f), 5.6f),
                Shelter(new Vector2(-21f, 20f), new Vector2(3.2f, 2.2f)),
                Shelter(new Vector2(21f, -20f), new Vector2(3.2f, 2.2f)),
                House(new Vector2(21f, 20f), new Vector2(3.4f, 2.4f)),
                House(new Vector2(-21f, -20f), new Vector2(2.4f, 3.4f)),
                Tent(new Vector2(-24f, 12f), 1.8f),
                Tent(new Vector2(24f, 12f), 1.8f),
                Tent(new Vector2(-24f, -12f), 1.8f),
                Tent(new Vector2(24f, -12f), 1.8f),
                Barricade(new Vector2(-18f, 10f), new Vector2(2.4f, 0.7f), 1.4f),
                Barricade(new Vector2(18f, -10f), new Vector2(2.4f, 0.7f), 1.4f),
                Fence(new Vector2(-16f, -16f), new Vector2(3.0f, 0.25f), 1.2f),
                Fence(new Vector2(16f, 16f), new Vector2(3.0f, 0.25f), 1.2f),
            });

            map.SurfaceRegions.AddRange(new[]
            {
                // Packed-earth Roman castrum interior ground + cobbled via principalis cross-roads
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, Vector2.zero, new Vector2(half - 1f, half - 1f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(half + 18f, 5.2f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(5.2f, half + 18f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, 14f),
            });
        }

        private static void AddWorldWallRun(BattlefieldDefinition b, float start, float end,
            float fixedCoord, bool alongX, float gapHalf, float wallHalfThick, float height)
        {
            float mid = (start + end) * 0.5f;
            AddWorldWallSpan(b, alongX, fixedCoord, start, mid - gapHalf, wallHalfThick, height);
            AddWorldWallSpan(b, alongX, fixedCoord, mid + gapHalf, end, wallHalfThick, height);
        }

        private static void AddWorldWallSpan(BattlefieldDefinition b, bool alongX, float fixedCoord,
            float lo, float hi, float wallHalfThick, float height)
        {
            float length = hi - lo;
            if (length <= 0.1f) return;
            int parts = Mathf.Max(1, Mathf.CeilToInt(length / 12f));
            float seg = length / parts;
            for (int i = 0; i < parts; i++)
            {
                float c = lo + (i + 0.5f) * seg;
                var pos = alongX ? new Vector2(c, fixedCoord) : new Vector2(fixedCoord, c);
                var he = alongX ? new Vector2(seg * 0.5f, wallHalfThick) : new Vector2(wallHalfThick, seg * 0.5f);
                var w = Wall(pos, he);
                w.Height = height;
                b.Structures.Add(w);
            }
        }

        // ---- walled cities (City Siege: Small, Medium, Big) ----------------
        // Every city map authors its flag at the origin, keeps a 12 m plaza free of blocking
        // structures, and leaves an 8 m gap (4 m half) in the wall for each gate.
        // Small City (Hillfort): 2 main entrances (west, east).
        // Medium City (Walled City): 3 main entrances (west, east, south).
        // Big City (Great City): 3 main entrances (west, east, south).

        private static BattlefieldDefinition Hillfort()
        {
            var b = new BattlefieldDefinition
            {
                Id = "hillfort",
                BattlefieldName = "Small City — Hillfort",
                Description = "Small fortified town: timber-and-stone walls with 2 main gates, houses, tents, market shelters and a hilltop shrine.",
                GroundTint = new Color(0.98f, 1.02f, 0.94f),
                HorizonRelief = 1.32f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dawn,
                TerrainSeed = 131,
                HeightAmplitude = 2.2f,
                WeatherPreset = 1,
                DeploymentZoneA = CityZoneA,
                DeploymentZoneB = CityZoneB,
                DeploymentHalfExtent = CityHalfExtent,
                HasObjective = true,
                ObjectivePosition = Vector2.zero,
            };
            // Small City: 44 x 44 m tall fortified wooden rampart walls (5.2 m) with 2 timber gatehouses (west & east).
            AddRing(b, Vector2.zero, 22f, 2.7f, (pos, half) => Palisade(pos, half, 5.2f), "west", "east");
            b.Structures.AddRange(new[]
            {
                Gate(new Vector2(-22f, 0f), new Vector2(0.85f, 2.55f), 160f),
                Gate(new Vector2(22f, 0f), new Vector2(0.85f, 2.55f), 160f),
            });
            b.Structures.AddRange(new[]
            {
                // corner watchtowers & gatehouse towers tightly flanking both timber gates
                Tower(new Vector2(-20f, 20f), new Vector2(1.9f, 1.9f), 8.6f, 0.35f),
                Tower(new Vector2(20f, 20f), new Vector2(1.9f, 1.9f), 8.6f, 0.35f),
                Tower(new Vector2(-20f, -20f), new Vector2(1.9f, 1.9f), 8.6f, 0.35f),
                Tower(new Vector2(20f, -20f), new Vector2(1.9f, 1.9f), 8.6f, 0.35f),
                Tower(new Vector2(-21.8f, 3.8f), new Vector2(1.75f, 1.75f), 8.0f, 0.35f),
                Tower(new Vector2(-21.8f, -3.8f), new Vector2(1.75f, 1.75f), 8.0f, 0.35f),
                Tower(new Vector2(21.8f, 3.8f), new Vector2(1.75f, 1.75f), 8.0f, 0.35f),
                Tower(new Vector2(21.8f, -3.8f), new Vector2(1.75f, 1.75f), 8.0f, 0.35f),
                // hilltop shrine overlooking the yard & market shelters
                Shrine(new Vector2(0f, 12f), new Vector2(3.4f, 2.5f), 5.4f),
                Shelter(new Vector2(-9f, -12f), new Vector2(2.8f, 2.1f)),
                Shelter(new Vector2(9f, -12f), new Vector2(2.8f, 2.1f)),
                // varied Celtic longhouses in the four quarters, well outside the 12 m plaza
                House(new Vector2(-14f, 13f), new Vector2(3.2f, 2.3f)),
                House(new Vector2(14f, 13f), new Vector2(2.3f, 3.2f)),
                House(new Vector2(-14f, -13f), new Vector2(2.3f, 3.2f)),
                House(new Vector2(14f, -13f), new Vector2(3.2f, 2.3f)),
                // garrison tent rows & south supply camp (south wall is solid)
                Tent(new Vector2(-16f, 8f), 1.6f),
                Tent(new Vector2(16f, 8f), 1.6f),
                Tent(new Vector2(-16f, -8f), 1.6f),
                Tent(new Vector2(16f, -8f), 1.6f),
                Tent(new Vector2(-5f, -18f), 1.5f),
                Tent(new Vector2(5f, -18f), 1.5f),
                Camp(new Vector2(0f, 17f), 4.5f),
                Camp(new Vector2(0f, -17f), 4.0f),
                // paddock rails & street barricades, off every gate lane
                Fence(new Vector2(-17f, 11f), new Vector2(0.15f, 2.2f), 1.1f),
                Fence(new Vector2(17f, -11f), new Vector2(0.15f, 2.2f), 1.1f),
                Barricade(new Vector2(-11f, 6f), new Vector2(1.4f, 0.45f), 1.2f),
                Barricade(new Vector2(11f, -6f), new Vector2(1.4f, 0.45f), 1.2f),
            });
            foreach (float z in new[] { -17f, -7f, 7f, 17f })
            foreach (float x in new[] { -17f, -10f, 10f, 17f })
            {
                bool flip = ((int)(Mathf.Abs(x) + Mathf.Abs(z)) % 2) == 1;
                b.Structures.Add(House(new Vector2(x, z), flip ? new Vector2(2.2f, 3.0f) : new Vector2(3.0f, 2.2f)));
            }
            b.SurfaceRegions.AddRange(new[]
            {
                // Packed-earth Celtic oppidum interior + gravel roads + central assembly yard
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, Vector2.zero, new Vector2(21.5f, 21.5f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(32f, 3.2f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(0f, 0f), new Vector2(2.8f, 19f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, 9.5f),
            });
            var allowed = CityScatterAllowed(22f);
            Scatter(b, 13101, 22, 0.6f, p => Tree(p, 0.6f, 4.2f), allowed);
            Scatter(b, 13102, 14, 1.2f, p => Rock(p, 1.2f, 2.2f), allowed);
            ScaleCityInterior(b, 1.25f);
            return b;
        }

        private static BattlefieldDefinition WalledCity()
        {
            var b = new BattlefieldDefinition
            {
                Id = "walledcity",
                BattlefieldName = "Medium City — Walled City",
                Description = "Medium stone city: crenellated curtain walls with 3 main gates, merchant quarters, forum temple, tents and towers.",
                GroundTint = new Color(1.04f, 1.01f, 0.95f),
                HorizonRelief = 1.18f,
                Daylight = BattlefieldDefinition.DaylightPreset.Noon,
                TerrainSeed = 137,
                HeightAmplitude = 1.6f,
                WeatherPreset = 0,
                DeploymentZoneA = CityZoneA,
                DeploymentZoneB = CityZoneB,
                DeploymentHalfExtent = CityHalfExtent,
                HasObjective = true,
                ObjectivePosition = Vector2.zero,
            };
            // Medium City: 56 x 56 m stone ring with 3 monumental arched gatehouses (west, east, south).
            AddRing(b, Vector2.zero, 28f, 2.7f, (pos, half) => Wall(pos, half), "west", "east", "south");
            b.Structures.AddRange(new[]
            {
                Gate(new Vector2(-28f, 0f), new Vector2(0.85f, 2.55f), 220f),
                Gate(new Vector2(28f, 0f), new Vector2(0.85f, 2.55f), 220f),
                Gate(new Vector2(0f, -28f), new Vector2(2.55f, 0.85f), 220f),
            });
            b.Structures.AddRange(new[]
            {
                Tower(new Vector2(-27.5f, 27.5f), new Vector2(2.2f, 2.2f), 9.0f, 0.35f),
                Tower(new Vector2(27.5f, 27.5f), new Vector2(2.2f, 2.2f), 9.0f, 0.35f),
                Tower(new Vector2(-27.5f, -27.5f), new Vector2(2.2f, 2.2f), 9.0f, 0.35f),
                Tower(new Vector2(27.5f, -27.5f), new Vector2(2.2f, 2.2f), 9.0f, 0.35f),
                // Twin fortified gatehouse towers tightly framing all 3 Roman city gates
                Tower(new Vector2(-27.8f, 3.8f), new Vector2(2.0f, 2.0f), 8.8f, 0.35f),
                Tower(new Vector2(-27.8f, -3.8f), new Vector2(2.0f, 2.0f), 8.8f, 0.35f),
                Tower(new Vector2(27.8f, 3.8f), new Vector2(2.0f, 2.0f), 8.8f, 0.35f),
                Tower(new Vector2(27.8f, -3.8f), new Vector2(2.0f, 2.0f), 8.8f, 0.35f),
                Tower(new Vector2(-3.8f, -27.8f), new Vector2(2.0f, 2.0f), 8.8f, 0.35f),
                Tower(new Vector2(3.8f, -27.8f), new Vector2(2.0f, 2.0f), 8.8f, 0.35f),
                // Capitolium marble temple on the north forum + flanking market colonnades
                Shrine(new Vector2(0f, 15.5f), new Vector2(4.2f, 3.0f), 6.4f),
                Shelter(new Vector2(-11f, 8f), new Vector2(3.2f, 2.2f)),
                Shelter(new Vector2(11f, 8f), new Vector2(3.2f, 2.2f)),
                // Rome II urban quarters: alternating insulae & domus facing avenues & side alleys
                House(new Vector2(-22f, 20f), new Vector2(3.6f, 2.6f)),
                House(new Vector2(-15f, 20f), new Vector2(2.6f, 3.6f)),
                House(new Vector2(-8f, 20f), new Vector2(3.4f, 2.4f)),
                House(new Vector2(8f, 20f), new Vector2(3.4f, 2.4f)),
                House(new Vector2(15f, 20f), new Vector2(2.6f, 3.6f)),
                House(new Vector2(22f, 20f), new Vector2(3.6f, 2.6f)),
                House(new Vector2(-22f, 13f), new Vector2(2.6f, 3.6f)),
                House(new Vector2(-15f, 13f), new Vector2(3.6f, 2.6f)),
                House(new Vector2(-8f, 13f), new Vector2(2.6f, 3.4f)),
                House(new Vector2(8f, 13f), new Vector2(2.6f, 3.4f)),
                House(new Vector2(15f, 13f), new Vector2(3.6f, 2.6f)),
                House(new Vector2(22f, 13f), new Vector2(2.6f, 3.6f)),
                House(new Vector2(-22f, -13f), new Vector2(3.6f, 2.6f)),
                House(new Vector2(-15f, -13f), new Vector2(2.6f, 3.6f)),
                House(new Vector2(-8f, -13f), new Vector2(3.4f, 2.6f)),
                House(new Vector2(8f, -13f), new Vector2(3.4f, 2.6f)),
                House(new Vector2(15f, -13f), new Vector2(2.6f, 3.6f)),
                House(new Vector2(22f, -13f), new Vector2(3.6f, 2.6f)),
                House(new Vector2(-22f, -20f), new Vector2(2.6f, 3.6f)),
                House(new Vector2(-15f, -20f), new Vector2(3.6f, 2.6f)),
                House(new Vector2(-8f, -20f), new Vector2(2.6f, 3.4f)),
                House(new Vector2(8f, -20f), new Vector2(2.6f, 3.4f)),
                House(new Vector2(15f, -20f), new Vector2(3.6f, 2.6f)),
                House(new Vector2(22f, -20f), new Vector2(2.6f, 3.6f)),
                // garrison camp & tents on the north side
                Camp(new Vector2(0f, 23f), 4.5f),
                Tent(new Vector2(-11f, -24f), 1.6f),
                Tent(new Vector2(11f, -24f), 1.6f),
                Tent(new Vector2(-18f, 7f), 1.6f),
                Tent(new Vector2(18f, 7f), 1.6f),
                Fence(new Vector2(-12f, -8f), new Vector2(2.4f, 0.15f), 1.1f),
                Fence(new Vector2(12f, -8f), new Vector2(2.4f, 0.15f), 1.1f),
                Barricade(new Vector2(-15f, -7f), new Vector2(1.5f, 0.45f), 1.3f),
                Barricade(new Vector2(15f, -7f), new Vector2(1.5f, 0.45f), 1.3f),
            });
            foreach (float z in new[] { -25f, 25f })
            foreach (float x in new[] { -22f, -15f, 15f, 22f })
                b.Structures.Add(House(new Vector2(x, z), new Vector2(3.2f, 2.4f)));
            foreach (float x in new[] { -25f, 25f })
            foreach (float z in new[] { -16f, -10f, 10f, 16f })
                b.Structures.Add(House(new Vector2(x, z), new Vector2(2.4f, 3.2f)));
            b.SurfaceRegions.AddRange(new[]
            {
                // Urban packed-earth / stone-paved Roman town interior + grand cobbled forum & avenues
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, Vector2.zero, new Vector2(27.5f, 27.5f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(38f, 3.6f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(0f, -6f), new Vector2(3.6f, 29f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-18f, 0f), new Vector2(1.8f, 25f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(18f, 0f), new Vector2(1.8f, 25f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(10.5f, 10.5f)),
            });
            var allowed = CityScatterAllowed(28f);
            Scatter(b, 13701, 26, 0.6f, p => Tree(p, 0.6f, 4.2f), allowed);
            Scatter(b, 13702, 16, 1.2f, p => Rock(p, 1.2f, 2.2f), allowed);
            ScaleCityInterior(b, 1.25f);
            return b;
        }

        private static BattlefieldDefinition GreatCity()
        {
            var b = new BattlefieldDefinition
            {
                Id = "greatcity",
                BattlefieldName = "Big City — Great City",
                Description = "Big imperial metropolis: towering stone walls, 3 monumental gates, bastion towers, dense urban quarters, temples and camps.",
                GroundTint = new Color(1.06f, 1.02f, 0.93f),
                HorizonRelief = 1.44f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dusk,
                TerrainSeed = 149,
                HeightAmplitude = 2.4f,
                WeatherPreset = 5,
                DeploymentZoneA = CityZoneA,
                DeploymentZoneB = CityZoneB,
                DeploymentHalfExtent = CityHalfExtent,
                HasObjective = true,
                ObjectivePosition = Vector2.zero,
            };
            // Big City: 68 x 68 m monumental stone ring with 3 grand vaulted gatehouses.
            AddRing(b, Vector2.zero, 34f, 2.7f, (pos, half) => { var w = Wall(pos, half); w.Height = 6.2f; return w; }, "west", "east", "south");
            b.Structures.AddRange(new[]
            {
                Gate(new Vector2(-34f, 0f), new Vector2(0.90f, 2.55f), 290f),
                Gate(new Vector2(34f, 0f), new Vector2(0.90f, 2.55f), 290f),
                Gate(new Vector2(0f, -34f), new Vector2(2.55f, 0.90f), 290f),
            });
            b.Structures.AddRange(new[]
            {
                // grand corner towers + mid-wall bastions
                Tower(new Vector2(-34f, 34f), new Vector2(2.5f, 2.5f), 10.4f, 0.35f),
                Tower(new Vector2(34f, 34f), new Vector2(2.5f, 2.5f), 10.4f, 0.35f),
                Tower(new Vector2(-34f, -34f), new Vector2(2.5f, 2.5f), 10.4f, 0.35f),
                Tower(new Vector2(34f, -34f), new Vector2(2.5f, 2.5f), 10.4f, 0.35f),
                Tower(new Vector2(-17f, 34f), new Vector2(2.1f, 2.1f), 9.4f, 0.35f),
                Tower(new Vector2(17f, 34f), new Vector2(2.1f, 2.1f), 9.4f, 0.35f),
                Tower(new Vector2(-34f, 18f), new Vector2(2.1f, 2.1f), 9.4f, 0.35f),
                Tower(new Vector2(34f, 18f), new Vector2(2.1f, 2.1f), 9.4f, 0.35f),
                // gatehouse towers tightly flanking all 3 monumental entrances
                Tower(new Vector2(-34f, 3.9f), new Vector2(2.2f, 2.2f), 9.8f, 0.35f),
                Tower(new Vector2(-34f, -3.9f), new Vector2(2.2f, 2.2f), 9.8f, 0.35f),
                Tower(new Vector2(34f, 3.9f), new Vector2(2.2f, 2.2f), 9.8f, 0.35f),
                Tower(new Vector2(34f, -3.9f), new Vector2(2.2f, 2.2f), 9.8f, 0.35f),
                Tower(new Vector2(3.9f, -34f), new Vector2(2.2f, 2.2f), 9.8f, 0.35f),
                Tower(new Vector2(-3.9f, -34f), new Vector2(2.2f, 2.2f), 9.8f, 0.35f),
                // grand marble Capitolium temple & flanking forum colonnade stoas
                Shrine(new Vector2(0f, 17f), new Vector2(4.6f, 3.2f), 7.0f),
                Shelter(new Vector2(-12f, 16f), new Vector2(3.4f, 2.2f)),
                Shelter(new Vector2(12f, 16f), new Vector2(3.4f, 2.2f)),
                Shelter(new Vector2(-13f, -15f), new Vector2(3.4f, 2.2f)),
                Shelter(new Vector2(13f, -15f), new Vector2(3.4f, 2.2f)),
            });

            // Dense Rome II urban insulae & domus grid with alternating street orientations.
            float[] columns = { -30f, -24f, -18f, -9f, 9f, 18f, 24f, 30f };
            float[] rows = { -30f, -24f, -18f, -9f, 9f, 18f, 24f, 30f };
            foreach (float z in rows)
            {
                foreach (float x in columns)
                {
                    if (Mathf.Abs(x) < 12f && Mathf.Abs(z) < 12f) continue; // flag plaza
                    bool flip = (((int)Mathf.Abs(x) + (int)Mathf.Abs(z)) % 2) == 1;
                    b.Structures.Add(House(new Vector2(x, z), flip ? new Vector2(2.6f, 3.8f) : new Vector2(3.8f, 2.6f)));
                }
            }

            foreach (float z in new[] { -27f, -21f, -15f, 15f, 21f, 27f })
            foreach (float x in new[] { -27f, -14f, 14f, 27f })
            {
                bool flip = (((int)Mathf.Abs(x) + (int)Mathf.Abs(z)) % 2) == 0;
                b.Structures.Add(House(new Vector2(x, z), flip ? new Vector2(2.5f, 3.4f) : new Vector2(3.4f, 2.5f)));
            }
            b.Structures.Add(Shrine(new Vector2(-18f, 28f), new Vector2(3.6f, 2.6f), 6.0f));
            b.Structures.Add(Shrine(new Vector2(18f, 28f), new Vector2(3.6f, 2.6f), 6.0f));

            b.Structures.AddRange(new[]
            {
                Camp(new Vector2(0f, 28f), 4.8f),
                Camp(new Vector2(-22f, -28f), 3.8f),
                Camp(new Vector2(22f, -28f), 3.8f),
                Tent(new Vector2(-5f, 23f), 1.6f),
                Tent(new Vector2(5f, 23f), 1.6f),
                Tent(new Vector2(-13f, 24f), 1.5f),
                Tent(new Vector2(13f, 24f), 1.5f),
                Ruin(new Vector2(-27f, 14f), new Vector2(2.2f, 1.5f), 3.2f, 0.4f),
                Ruin(new Vector2(27f, -14f), new Vector2(2.2f, 1.5f), 3.2f, 0.4f),
                Fence(new Vector2(-14f, 12f), new Vector2(0.15f, 2.2f), 1.1f),
                Fence(new Vector2(14f, -12f), new Vector2(0.15f, 2.2f), 1.1f),
                Barricade(new Vector2(-15f, 6f), new Vector2(1.6f, 0.45f), 1.3f),
                Barricade(new Vector2(15f, -6f), new Vector2(1.6f, 0.45f), 1.3f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                // Full paved imperial city interior + grand Roman marble/cobble forum & street grid
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, Vector2.zero, new Vector2(33.5f, 33.5f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(44f, 3.8f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(0f, -4f), new Vector2(3.8f, 38f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-22f, 0f), new Vector2(2.0f, 33f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(22f, 0f), new Vector2(2.0f, 33f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(0f, 16f), new Vector2(32f, 1.8f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(0f, -16f), new Vector2(32f, 1.8f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(12f, 12f)),
            });
            var allowed = CityScatterAllowed(34f);
            Scatter(b, 14901, 30, 0.6f, p => Tree(p, 0.6f, 4.2f), allowed);
            Scatter(b, 14902, 18, 1.2f, p => Rock(p, 1.2f, 2.2f), allowed);
            ScaleCityInterior(b, 1.25f);
            return b;
        }

        // A compact frontier fortress for night assaults: stone walls, two gates, a clear
        // courtyard and sparse barracks. Smaller than the Great City so siege assaults read
        // faster while the breach gate still matters.
        private static BattlefieldDefinition BorderFortress()
        {
            var b = new BattlefieldDefinition
            {
                Id = "borderfort",
                BattlefieldName = "Border Fortress",
                Description = "A frontier fortress on a windswept ridge. Break a gate, then hold the courtyard flag.",
                GroundTint = new Color(0.93f, 0.98f, 1.06f),
                HorizonRelief = 1.28f,
                Daylight = BattlefieldDefinition.DaylightPreset.Night,
                TerrainSeed = 163,
                HeightAmplitude = 2.8f,
                // Mist reads as a night assault without Fog's 0.6 density hiding the gates.
                WeatherPreset = 5,
                DeploymentZoneA = CityZoneA,
                DeploymentZoneB = CityZoneB,
                DeploymentHalfExtent = CityHalfExtent,
                HasObjective = true,
                ObjectivePosition = Vector2.zero,
            };
            AddRing(b, Vector2.zero, 26f, 2.7f, (pos, half) => Wall(pos, half), "west", "south");
            b.Structures.AddRange(new[]
            {
                Gate(new Vector2(-26f, 0f), new Vector2(0.85f, 2.55f), 220f),
                Gate(new Vector2(0f, -26f), new Vector2(2.55f, 0.85f), 220f),
                Tower(new Vector2(-26f, 26f), new Vector2(2.1f, 2.1f), 9.0f, 0.35f),
                Tower(new Vector2(26f, 26f), new Vector2(2.1f, 2.1f), 9.0f, 0.35f),
                Tower(new Vector2(-26f, -26f), new Vector2(2.1f, 2.1f), 9.0f, 0.35f),
                Tower(new Vector2(26f, -26f), new Vector2(2.1f, 2.1f), 9.0f, 0.35f),
                Tower(new Vector2(-26f, 3.8f), new Vector2(1.9f, 1.9f), 8.4f, 0.35f),
                Tower(new Vector2(-26f, -3.8f), new Vector2(1.9f, 1.9f), 8.4f, 0.35f),
                Tower(new Vector2(-3.8f, -26f), new Vector2(1.9f, 1.9f), 8.4f, 0.35f),
                Tower(new Vector2(3.8f, -26f), new Vector2(1.9f, 1.9f), 8.4f, 0.35f),
                Shrine(new Vector2(0f, 17f), new Vector2(3.4f, 2.5f), 5.6f),
            });
            float[] columns = { -22f, -16f, -10f, 10f, 16f, 22f };
            float[] rows = { -22f, -16f, -10f, 10f, 16f, 22f };
            foreach (float z in rows)
            foreach (float x in columns)
            {
                if (Mathf.Abs(x) < 12f && Mathf.Abs(z) < 12f) continue;
                bool flip = (((int)Mathf.Abs(x) + (int)Mathf.Abs(z)) % 2) == 1;
                b.Structures.Add(House(new Vector2(x, z), flip ? new Vector2(2.4f, 3.4f) : new Vector2(3.4f, 2.4f)));
            }
            b.Structures.AddRange(new[]
            {
                Camp(new Vector2(0f, 22f), 4.2f),
                Tent(new Vector2(-5f, 18f), 1.6f),
                Tent(new Vector2(5f, 18f), 1.6f),
                Fence(new Vector2(-12f, -8f), new Vector2(0.15f, 2.2f), 1.1f),
                Fence(new Vector2(12f, 8f), new Vector2(0.15f, 2.2f), 1.1f),
            });
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Dirt, Vector2.zero, new Vector2(25.5f, 25.5f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(34f, 3.6f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(3.6f, 28f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, new Vector2(-14f, 0f), new Vector2(1.8f, 25f)),
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(10f, 10f)),
            });
            var allowed = CityScatterAllowed(26f);
            Scatter(b, 16301, 24, 0.6f, p => Tree(p, 0.6f, 4.2f), allowed);
            Scatter(b, 16302, 20, 1.2f, p => Rock(p, 1.2f, 2.2f), allowed);
            ScaleCityInterior(b, 1.25f);
            return b;
        }

        // A true defile: twin rock massifs wall off the field north and south,
        // leaving one paved throat at the centre. Armies muster wide in their
        // zones, then funnel through the gap — wide formations squeeze
        // (FitCorridorWidth) and the mouths are the fight.
        private static BattlefieldDefinition MountainPass()
        {
            var b = new BattlefieldDefinition
            {
                Id = "mountainpass",
                BattlefieldName = "Mountain Pass",
                Description = "Twin scree massifs pinch the field to a single paved throat — hold the mouths or be squeezed.",
                GroundTint = new Color(0.95f, 0.97f, 1.08f),
                HorizonRelief = 2.1f,
                Daylight = BattlefieldDefinition.DaylightPreset.Dusk,
                TerrainSeed = 401,
                HeightAmplitude = 5f,
                BaseSurface = BattlefieldDefinition.SurfaceType.Rock,
                WeatherPreset = 1,
                DeploymentZoneA = StandardZoneA,
                DeploymentZoneB = StandardZoneB,
                DeploymentHalfExtent = StandardHalfExtent,
            };
            b.SurfaceRegions.AddRange(new[]
            {
                RectSurface(BattlefieldDefinition.SurfaceType.Road, Vector2.zero, new Vector2(90f, 7f)),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(0f, 44f), 30f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(0f, -44f), 30f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(-46f, 40f), 18f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(46f, 40f), 18f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(-46f, -40f), 18f),
                CircleSurface(BattlefieldDefinition.SurfaceType.Rock, new Vector2(46f, -40f), 18f),
            });
            b.Structures.AddRange(new[]
            {
                // Massif shoulders: ruined wall chains seal north/south (long
                // blockers scale with the field, unlike boulder radii), leaving
                // a +-10 m authored throat at the centre. The inner stubs stop
                // at the deployment-zone edge (structures inside zones are
                // stripped by ReserveDeploymentGround); the outer lines sit
                // beyond the zone band and seal the far flanks.
                Wall(new Vector2(-21.5f, 32f), new Vector2(11.5f, 1.2f)),
                Wall(new Vector2(21.5f, 32f), new Vector2(11.5f, 1.2f)),
                Wall(new Vector2(-21.5f, -32f), new Vector2(11.5f, 1.2f)),
                Wall(new Vector2(21.5f, -32f), new Vector2(11.5f, 1.2f)),
                // Outer massif lines, segmented to stay inside the per-structure
                // span cap (60 m actual == 13.5 m authored half-extent).
                Wall(new Vector2(-20f, 52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(-40.5f, 52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(-61f, 52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(-80.5f, 52f), new Vector2(9f, 1.2f)),
                Wall(new Vector2(20f, 52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(40.5f, 52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(61f, 52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(80.5f, 52f), new Vector2(9f, 1.2f)),
                Wall(new Vector2(-20f, -52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(-40.5f, -52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(-61f, -52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(-80.5f, -52f), new Vector2(9f, 1.2f)),
                Wall(new Vector2(20f, -52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(40.5f, -52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(61f, -52f), new Vector2(10f, 1.2f)),
                Wall(new Vector2(80.5f, -52f), new Vector2(9f, 1.2f)),
                Wall(new Vector2(-11f, 14f), new Vector2(4f, 0.6f)),
                Wall(new Vector2(11f, 14f), new Vector2(4f, 0.6f)),
                Wall(new Vector2(-11f, -14f), new Vector2(4f, 0.6f)),
                Wall(new Vector2(11f, -14f), new Vector2(4f, 0.6f)),
                // Boulders dressing the shoulders and throat mouths.
                Rock(new Vector2(-30f, 38f), 3.2f, 5.5f),
                Rock(new Vector2(-6f, 40f), 2.8f, 4.8f),
                Rock(new Vector2(20f, 39f), 3.0f, 5.2f),
                Rock(new Vector2(-30f, -38f), 3.2f, 5.5f),
                Rock(new Vector2(-6f, -40f), 2.8f, 4.8f),
                Rock(new Vector2(20f, -39f), 3.0f, 5.2f),
                // Watchtowers commanding the gap from both shoulders.
                Tower(new Vector2(-13f, 22f), new Vector2(1.5f, 1.5f), 7f, 0.35f),
                Tower(new Vector2(13f, -22f), new Vector2(1.5f, 1.5f), 7f, 0.35f),
                // Forward shrine and shelter beside the road.
                Shrine(new Vector2(-4f, 9f), new Vector2(2.2f, 1.7f), 4.4f),
                Shelter(new Vector2(24f, -10f), new Vector2(2.0f, 1.8f)),
                Shelter(new Vector2(-24f, 10f), new Vector2(2.0f, 1.8f)),
                Rock(new Vector2(-9f, -8f), 1.6f, 3.2f),
                Rock(new Vector2(9f, 8f), 1.6f, 3.2f),
            });
            Scatter(b, 21101, 36, 1.4f, p => Rock(p, 1.4f, 2.6f),
                p => Mathf.Abs(p.y) > 16f || Mathf.Abs(p.x) > 22f);
            Scatter(b, 21102, 10, 0.6f, p => Tree(p, 0.6f, 4f),
                p => Mathf.Abs(p.y) > 18f && Mathf.Abs(p.x) < 60f);
            return b;
        }
    }
}