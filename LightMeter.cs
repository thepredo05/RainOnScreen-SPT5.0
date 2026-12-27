using System;

namespace LluviaEnPantalla
{
    // Matemática pura: de unos pocos píxeles RGBA saca el color de la luz del entorno
    internal static class LightMeter
    {
        // Media de la cuarta parte más clara, que suele ser el cielo. Devuelve false si todo es negro.
        public static bool Measure(byte[] rgba, out float r, out float g, out float b)
        {
            int count = rgba.Length / 4;
            var levels = new int[count];
            var order = new int[count];
            for (int i = 0; i < count; i++)
            {
                order[i] = i;
                levels[i] = -(rgba[i * 4] * 3 + rgba[i * 4 + 1] * 6 + rgba[i * 4 + 2]);
            }
            Array.Sort(levels, order);

            int used = Math.Max(count / 4, 1);
            r = g = b = 0f;
            for (int i = 0; i < used; i++)
            {
                int at = order[i] * 4;
                r += rgba[at];
                g += rgba[at + 1];
                b += rgba[at + 2];
            }
            r /= used;
            g /= used;
            b /= used;
            return levels[0] < 0;
        }
    }
}
