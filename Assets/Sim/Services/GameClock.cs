using UnityEngine;

namespace AncientWarfare.Sim
{
    // Fixed-timestep logic clock. 20 Hz logic, decoupled from render rate.
    // Ported from game_clock.gd. Pure data, headless-testable.
    public class GameClock
    {
        public const float FIXED_DT = 1f / 20f;
        public static readonly float[] SPEEDS = { 0.5f, 1f, 2f, 4f };

        public int TickCount = 0;
        public float GameSpeed = 1f;
        private int _speedIndex = 1;

        public bool IsPaused() => GameSpeed == 0f;

        public void AdvanceTick() => TickCount++;

        public void TogglePause()
        {
            if (IsPaused()) GameSpeed = SPEEDS[_speedIndex];
            else GameSpeed = 0f;
        }

        public void CycleSpeedUp()
        {
            _speedIndex = Mathf.Min(_speedIndex + 1, SPEEDS.Length - 1);
            GameSpeed = SPEEDS[_speedIndex];
        }

        public void CycleSpeedDown()
        {
            _speedIndex = Mathf.Max(_speedIndex - 1, 0);
            GameSpeed = SPEEDS[_speedIndex];
        }
    }
}