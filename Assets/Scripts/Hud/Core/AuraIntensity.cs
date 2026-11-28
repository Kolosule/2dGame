using System;

namespace Game.Hud.Core
{
    /// <summary>
    /// Blends linear and squared carried-value growth equally, saturating at the cap.
    /// </summary>
    public static class AuraIntensity
    {
        public static float Resolve(int totalValue, int maxValue)
        {
            if (maxValue <= 0) throw new ArgumentOutOfRangeException(nameof(maxValue));
            if (totalValue <= 0) return 0f;
            if (totalValue >= maxValue) return 1f;

            float value = (float)totalValue / maxValue;
            return 0.5f * (value + value * value);
        }
    }
}
