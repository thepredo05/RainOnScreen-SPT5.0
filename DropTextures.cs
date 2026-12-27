using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace LluviaEnPantalla
{
    // Genera las gotas por código: no hacen falta imágenes externas.
    internal static class DropTextures
    {
        private const int Size = 64;

        public static Texture2D Create(int seed)
        {
            var random = new System.Random(seed);
            float phase = (float)random.NextDouble() * 6.28f;
            float stretch = 0.8f + (float)random.NextDouble() * 0.2f;
            var pixels = new Il2CppStructArray<Color32>(Size * Size);

            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                // nx, ny van de -1 a 1; y = 0 es la fila de abajo
                float nx = ((x + 0.5f) / Size * 2f - 1f) / stretch;
                float ny = (y + 0.5f) / Size * 2f - 1f;
                float wobble = 1f + 0.06f * MathF.Sin(MathF.Atan2(ny, nx) * 3f + phase);
                float r = MathF.Sqrt(nx * nx + ny * ny) * 1.08f * wobble;
                if (r >= 1f) continue; // transparente

                float edge = Math.Min((1f - r) * 8f, 1f);
                float rim = r * r * r;
                // Borde oscuro arriba, reflejo claro abajo y un punto de brillo
                float light = Math.Max(0f, -ny) * MathF.Exp(-(r - 0.7f) * (r - 0.7f) * 30f);
                float dx = nx + 0.3f, dy = ny - 0.35f;
                float spark = MathF.Exp(-(dx * dx + dy * dy) * 45f);
                float shine = Math.Min(light + spark, 1f);

                float gray = 45f + 180f * shine;
                float alpha = Math.Min(0.18f + 0.55f * rim + 0.7f * shine, 1f) * edge;

                pixels[y * Size + x] = new Color32
                {
                    r = (byte)gray,
                    g = (byte)gray,
                    b = (byte)Math.Min(gray + 8f, 255f),
                    a = (byte)(alpha * 255f)
                };
            }

            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply();
            // Sin esto Unity la destruye al cambiar de escena
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return texture;
        }
    }
}
