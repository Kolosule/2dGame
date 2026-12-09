using System;
using System.Globalization;

namespace Game.Hud.Core
{
    /// <summary>Pure wording for the death-screen respawn countdown. Engine-free so it is unit-testable.</summary>
    public static class RespawnReadout
    {
        /// <summary>Whole seconds shown on the big countdown (rounded up, never negative).</summary>
        public static int CountdownSeconds(float remainingSeconds) =>
            remainingSeconds > 0f ? (int)Math.Ceiling(remainingSeconds) : 0;

        /// <summary>
        /// "12.0s base - 3.8s life bonus", or just "12.0s base" when the bonus rounds to nothing.
        /// Invariant culture so a comma-decimal locale never changes the layout. ASCII hyphen on
        /// purpose: the default TMP font atlas has no U+2212 minus glyph.
        /// </summary>
        public static string Breakdown(float baseSeconds, float bonusSeconds)
        {
            string b = Seconds(baseSeconds) + " base";
            return bonusSeconds >= 0.05f ? b + " - " + Seconds(bonusSeconds) + " life bonus" : b;
        }

        private static string Seconds(float s) => s.ToString("0.0", CultureInfo.InvariantCulture) + "s";
    }
}
