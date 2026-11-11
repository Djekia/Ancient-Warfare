using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Data
{
    // Data class mirroring battlefield_definition.gd plus the surface_region.gd /
    // structure_definition.gd sub-resources authored in the .tres files.
    public class BattlefieldDefinition
    {
        // Enum order matches the Godot source (int values stay identical).
        public enum SurfaceType { Grass, Road, Rock, Sand, Forest, Water, Ford, Dirt }
        public enum DaylightPreset { Dawn, Noon, Dusk, Night }

        public class SurfaceRegion
        {
            // Order matches surface_region.gd Shape (RECT=0, CIRCLE=1).
            public enum RegionShape { Rect, Circle }

            public SurfaceType Surface = SurfaceType.Grass;
            public RegionShape Shape = RegionShape.Circle;
            public Vector2 Center = Vector2.zero;
            public float Radius = 4f;
            public Vector2 HalfExtent = new Vector2(4f, 4f);
        }

        public class Structure
        {
            // Order matches structure_definition.gd (TREE=0..RUIN=8).
            public enum StructureKind { Tree, Rock, Wall, Fence, Tower, Bridge, Barricade, FordMarker, Ruin }
            // Order matches structure_definition.gd Shape (CIRCLE=0, RECT=1).
            public enum StructureShape { Circle, Rect }

            public StructureKind Kind = StructureKind.Tree;
            public StructureShape Shape = StructureShape.Circle;
            public Vector2 Position = Vector2.zero;
            public float Radius = 1f;
            public Vector2 RectHalfExtent = new Vector2(1f, 1f);
            public float Height = 2f;
            public bool BlocksPassability = true;
            public float CoverFactor = 0.5f;
            public float CoverRadius = 1.5f;
            public Color PlaceholderColor = new Color(0.30f, 0.22f, 0.14f);
        }

        public string Id = "";
        public string BattlefieldName = "Grassland";
        public int TerrainSeed = 12345;
        public float HeightAmplitude = 2f;
        public SurfaceType BaseSurface = SurfaceType.Grass;
        public List<SurfaceRegion> SurfaceRegions = new List<SurfaceRegion>();
        public List<Structure> Structures = new List<Structure>();
        public int WeatherPreset = 0;
        public DaylightPreset Daylight = DaylightPreset.Noon;
        public Vector2 DeploymentZoneA = new Vector2(-18f, 0f);
        public Vector2 DeploymentZoneB = new Vector2(18f, 0f);
        public Vector2 DeploymentHalfExtent = new Vector2(8f, 10f);
    }
}
