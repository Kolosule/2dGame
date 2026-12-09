using System;

namespace Game.Match.Core
{
    /// <summary>Designer-tunable inputs to <see cref="RespawnFormula"/>. All times in seconds.</summary>
    public struct RespawnTuning
    {
        /// <summary>Base delay when Live begins.</summary>
        public float StartSeconds;
        /// <summary>Base delay at the end of Live and throughout Sudden Death.</summary>
        public float EndSeconds;
        /// <summary>Hard minimum. A maximal life bonus approaches (never undercuts) this.</summary>
        public float FloorSeconds;
        /// <summary>
        /// Life points that cut the discountable time (base − floor) to 1/e (~37%). Smaller = each
        /// point is worth more.
        /// </summary>
        public float PointsFalloff;
    }

    /// <summary>A computed respawn delay, split so the death screen can show where it came from.</summary>
    public readonly struct RespawnDelay
    {
        public readonly float BaseSeconds;
        public readonly float BonusSeconds;
        public float TotalSeconds => BaseSeconds - BonusSeconds;

        public RespawnDelay(float baseSeconds, float bonusSeconds)
        {
            BaseSeconds = baseSeconds;
            BonusSeconds = bonusSeconds;
        }
    }

    /// <summary>
    /// Time-scaled respawn delay with a reward for points earned during the life that just ended:
    ///   base  = lerp(Start, End, progress)       progress 0..1 across Live, 1 in Sudden Death
    ///   total = Floor + (base − Floor) × e^(−lifePoints / PointsFalloff)
    /// The bonus shrinks only the time above the floor, so it stays meaningful as the base grows
    /// and can never push the delay below the floor. Engine-free so it is unit-testable.
    /// </summary>
    public static class RespawnFormula
    {
        /// <summary>
        /// How far the match is through the base-delay ramp. Sudden Death is always the maximum;
        /// any non-play phase (and a non-positive duration) is the minimum.
        /// </summary>
        public static float Progress(MatchPhase phase, float liveElapsedSeconds, float liveDurationSeconds)
        {
            if (phase == MatchPhase.SuddenDeath) return 1f;
            if (phase != MatchPhase.Live || !(liveDurationSeconds > 0f)) return 0f;
            return Clamp01(liveElapsedSeconds / liveDurationSeconds);
        }

        public static RespawnDelay Compute(float progress, float lifePoints, RespawnTuning tuning)
        {
            float floor = Math.Max(0f, tuning.FloorSeconds);
            float start = Math.Max(floor, tuning.StartSeconds);
            float end = Math.Max(floor, tuning.EndSeconds);

            float baseSeconds = start + (end - start) * Clamp01(progress);

            float points = lifePoints > 0f ? lifePoints : 0f; // also maps NaN to 0
            float decay = tuning.PointsFalloff > 0f
                ? (float)Math.Exp(-points / tuning.PointsFalloff)
                : 1f;

            float total = floor + (baseSeconds - floor) * decay;
            return new RespawnDelay(baseSeconds, baseSeconds - total);
        }

        private static float Clamp01(float v) => v > 0f ? (v < 1f ? v : 1f) : 0f;
    }
}
