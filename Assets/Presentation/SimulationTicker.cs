using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // The ONLY place that advances the simulation. Fixed 20 Hz accumulator driven by render
    // delta * clock speed, capped at 8 ticks/frame so a slow frame can't spiral. Exposes the
    // leftover accumulator as InterpolationAlpha for smooth prev->cur rendering.
    // Ported from simulation_ticker.gd.
    public class SimulationTicker : MonoBehaviour
    {
        public const int MAX_TICKS_PER_FRAME = 8;

        public GameClock Clock;
        public System.Func<bool> CanTick;
        public System.Action<float> OnTick;
        public float InterpolationAlpha { get; private set; }

        private float _accum;

        private void Update()
        {
            if (Clock == null) return;
            _accum += Time.deltaTime * Clock.GameSpeed;
            int steps = 0;
            while (_accum >= GameClock.FIXED_DT && steps < MAX_TICKS_PER_FRAME)
            {
                if (CanTick != null && !CanTick())
                {
                    _accum = Mathf.Min(_accum, GameClock.FIXED_DT);
                    break;
                }
                OnTick?.Invoke(GameClock.FIXED_DT);
                Clock.AdvanceTick();
                _accum -= GameClock.FIXED_DT;
                steps++;
            }
            if (steps == MAX_TICKS_PER_FRAME) _accum = 0f;
            InterpolationAlpha = Mathf.Clamp01(_accum / GameClock.FIXED_DT);
        }
    }
}