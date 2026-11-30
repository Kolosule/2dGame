using System;

namespace Game.FogOfWar.Core
{
    /// <summary>
    /// Tileable fractal value noise for the fog mist texture. Periodic in u and v with period 1,
    /// so a texture baked from it repeats seamlessly when mapped in world space.
    /// </summary>
    public static class FogNoise
    {
        private const float Contrast = 1.8f;

        /// <summary>Noise in [0, 1] at texture coordinate (u, v).</summary>
        public static float Sample(float u, float v, int baseCells, int octaves, int seed)
        {
            if (baseCells < 1) throw new ArgumentOutOfRangeException(nameof(baseCells));
            if (octaves < 1) throw new ArgumentOutOfRangeException(nameof(octaves));

            float sum = 0f;
            float total = 0f;
            float amplitude = 1f;
            int cells = baseCells;
            for (int octave = 0; octave < octaves; octave++)
            {
                sum += amplitude * Lattice(u * cells, v * cells, cells, seed + octave * 7919);
                total += amplitude;
                amplitude *= 0.5f;
                cells *= 2;
            }
            return sum / total;
        }

        /// <summary>
        /// Mist density multiplier for a noise value: 1 at full strength 0 (flat fog), otherwise
        /// between 1 - strength (thin patches) and 1 (thick patches). Noise is contrast-stretched
        /// first because summed octaves cluster around 0.5.
        /// </summary>
        public static float Density(float noise, float strength)
        {
            float s = Clamp01(strength);
            float stretched = Clamp01((noise - 0.5f) * Contrast + 0.5f);
            return 1f - s * (1f - stretched);
        }

        private static float Lattice(float x, float y, int period, int seed)
        {
            int x0 = (int)Math.Floor(x);
            int y0 = (int)Math.Floor(y);
            float fx = x - x0;
            float fy = y - y0;
            float sx = fx * fx * (3f - 2f * fx);
            float sy = fy * fy * (3f - 2f * fy);

            float a = Hash(x0, y0, period, seed);
            float b = Hash(x0 + 1, y0, period, seed);
            float c = Hash(x0, y0 + 1, period, seed);
            float d = Hash(x0 + 1, y0 + 1, period, seed);
            float bottom = a + (b - a) * sx;
            float top = c + (d - c) * sx;
            return bottom + (top - bottom) * sy;
        }

        private static float Hash(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / (float)0xFFFFFF;
            }
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
