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
            // Gate is appended so every pre-existing kind keeps its authored integer value.
            public enum StructureKind { Tree, Rock, Wall, Fence, Tower, Bridge, Barricade, FordMarker, Ruin, Shrine, Shelter, Palm, Camp, Palisade, House, Tent, Gate }
            // Order matches structure_definition.gd Shape (CIRCLE=0, RECT=1).
            public enum StructureShape { Circle, Rect }

            public StructureKind Kind = StructureKind.Tree;
            public StructureShape Shape = StructureShape.Circle;
            public Vector2 Position = Vector2.zero;
            public float Radius = 1f;
            public Vector2 RectHalfExtent = new Vector2(1f, 1f);
            public float Height = 2f;
            public bool Masonry; // bridge construction style
            public bool BlocksPassability = true;
            public float CoverFactor = 0.5f;
            public float CoverRadius = 1.5f;
            // Siege gates only: integrity drained by formations ordered to attack the gate.
            // Clearing this breach re-opens the blocked cells in the footprint.
            public float GateHealth = 0f;
            public Color PlaceholderColor = new Color(0.30f, 0.22f, 0.14f);
        }

        public string Id = "";
        public string BattlefieldName = "Grassland";
        public string Description = "";
        public Color GroundTint = Color.white;
        public float HorizonRelief = 1f;
        public int TerrainSeed = 12345;
        public float HeightAmplitude = 2f;
        public SurfaceType BaseSurface = SurfaceType.Grass;
        public List<SurfaceRegion> SurfaceRegions = new List<SurfaceRegion>();
        public List<Structure> Structures = new List<Structure>();
        public int WeatherPreset = 0;
        public DaylightPreset Daylight = DaylightPreset.Noon;
        public Vector2 DeploymentZoneA = new Vector2(-36f, 0f);
        public Vector2 DeploymentZoneB = new Vector2(36f, 0f);
        // 48 x 48 m per side: an army of 14 formations can be laid out with real depth
        // instead of being stacked into a strip.
        public Vector2 DeploymentHalfExtent = new Vector2(24f, 24f);
        // City siege objective: the map authors a flag the armies fight over. Only the three
        // city battlefields set these; every other map leaves HasObjective false.
        public bool HasObjective;              // city siege flag
        public Vector2 ObjectivePosition;      // world XZ of the flag
    }
}
