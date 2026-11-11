namespace AncientWarfare.Sim
{
    // Plain registry injected into systems. No autoload grab-bags in hot paths.
    // The battlefield layer (Effects + Structures + Weather) is nullable so callers that only
    // set Terrain keep working unchanged. Ported from sim_services.gd.
    public class SimServices
    {
        public GameClock Clock;
        public BattleTerrain Terrain;
        public TerrainEffects Effects = null;
        public StructureStore Structures = null;
        public WeatherSystem Weather = null;

        public SimServices()
        {
            Clock = new GameClock();
            Terrain = new BattleTerrain();
        }

        public bool HasBattlefield() => Effects != null && Structures != null && Weather != null;
    }
}