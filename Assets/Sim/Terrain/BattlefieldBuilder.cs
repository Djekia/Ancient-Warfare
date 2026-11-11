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
    }
}