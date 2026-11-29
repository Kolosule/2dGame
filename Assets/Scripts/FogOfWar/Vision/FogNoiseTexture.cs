using Game.FogOfWar.Core;
using UnityEngine;

namespace Game.FogOfWar.Vision
{
    /// <summary>
    /// Bakes the tileable mist texture at runtime (no texture asset needed). RGB is white so the fog
    /// color comes from the vertex colors; alpha carries the mist density.
    /// </summary>
    public static class FogNoiseTexture
    {
        public static Texture2D Create(int size, int baseCells, int octaves, int seed, float strength)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "FogOfWarMist",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float noise = FogNoise.Sample((x + 0.5f) / size, (y + 0.5f) / size, baseCells, octaves, seed);
                    byte alpha = (byte)Mathf.RoundToInt(FogNoise.Density(noise, strength) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
