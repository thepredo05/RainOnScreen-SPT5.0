using System;
using System.Collections.Generic;

namespace LluviaEnPantalla
{
    // Algunos visores y máscaras tapan parte de la pantalla de negro. Aquí se aprende qué parte se ve, mirando qué
    // píxeles de la imagen del juego se iluminan alguna vez. No usa Unity, para poder probarlo fuera del juego.
    internal static class VisionMask
    {
        public const int W = 64, H = 36;
        private const float Settle = 1.2f;      // lo que tarda el visor en bajar
        private const float Patience = 6f;      // sin medidas válidas en este tiempo, se usa una forma aproximada

        public static bool Active { get; private set; }
        public static bool Learning => Active && _reads < 12;
        public static string Kind { get; private set; } = "";

        // La copia de la imagen puede llegar del revés. Se averigua comparándola con la pantalla.
        public static bool Flipped = true;
        public static bool FlipKnown;

        private class View
        {
            public readonly float[] Shown = new float[W * H];
            public int Reads;
        }

        private static readonly Dictionary<string, View> Known = new Dictionary<string, View>();
        private static readonly byte[] Peak = new byte[W * H];
        private static readonly float[] Work = new float[W * H], Eroded = new float[W * H];
        private static readonly byte[] Sorted = new byte[W * H];
        private static View _view;
        private static int _reads;
        private static float _since;
        private static bool _approximate;

        public static void SetKind(string kind, float now)
        {
            if (kind == Kind) return;
            Kind = kind;
            Active = kind != "";
            _reads = 0;
            _since = now;
            _approximate = false;
            Array.Clear(Peak, 0, Peak.Length);
            if (!Active) return;
            // Lo aprendido la vez anterior sirve de punto de partida. Si no hay nada, no se dibuja hasta saberlo.
            if (!Known.TryGetValue(kind, out _view)) Known[kind] = _view = new View();
        }

        // Si la imagen no se puede medir (noche cerrada, captura negra), se usa un óvalo
        public static void Tick(float now)
        {
            if (!Active || _approximate || _view.Reads > 0 || now - _since < Patience) return;
            _approximate = true;
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = ((x + 0.5f) / W - 0.5f) / 0.40f, v = ((y + 0.5f) / H - 0.5f) / 0.34f;
                _view.Shown[y * W + x] = Math.Clamp((1.1f - MathF.Sqrt(u * u + v * v)) / 0.2f, 0f, 1f);
            }
        }

        public static void Add(byte[] rgba, float now)
        {
            if (!Active || now - _since < Settle) return;
            for (int i = 0; i < Sorted.Length; i++)
                Sorted[i] = Math.Max(rgba[i * 4], Math.Max(rgba[i * 4 + 1], rgba[i * 4 + 2]));
            for (int i = 0; i < Peak.Length; i++) Peak[i] = Math.Max(Peak[i], Sorted[i]);
            Array.Sort(Sorted);
            // Una imagen casi negra no enseña nada: puede ser un fundido
            if (Sorted[Sorted.Length * 9 / 10] < 6) return;

            Array.Copy(Peak, Sorted, Peak.Length);
            Array.Sort(Sorted);
            float limit = Math.Max(3f, Sorted[Sorted.Length * 9 / 10] * 0.07f);

            // Se recorta un poco el borde, porque la máscara se mueve al andar, y se difumina
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                bool all = true;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = Math.Clamp(x + dx, 0, W - 1), ny = Math.Clamp(y + dy, 0, H - 1);
                    all &= Peak[ny * W + nx] > limit;
                }
                Eroded[y * W + x] = all ? 1f : 0f;
            }
            Blur(Eroded, Work, 1, 0);
            Blur(Work, Eroded, 0, 1);

            float blend = _view.Reads == 0 ? 1f : 0.4f;
            for (int i = 0; i < Eroded.Length; i++)
            {
                // El difuminado no debe salirse a la zona negra
                float seen = Math.Max(0f, (Eroded[i] - 0.3f) / 0.7f);
                _view.Shown[i] += (seen - _view.Shown[i]) * blend;
            }
            _view.Reads++;
            _reads++;
        }

        private static void Blur(float[] from, float[] to, int dx, int dy)
        {
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float before = from[Math.Max(y - dy, 0) * W + Math.Max(x - dx, 0)];
                float after = from[Math.Min(y + dy, H - 1) * W + Math.Min(x + dx, W - 1)];
                to[y * W + x] = before * 0.25f + from[y * W + x] * 0.5f + after * 0.25f;
            }
        }

        // Cuánto se ve un punto de la pantalla (0-1). x e y van de 0 a 1, con y hacia arriba.
        public static float Sample(float x, float y)
        {
            if (!Active) return 1f;
            if (Flipped) y = 1f - y;
            float fx = Math.Clamp(x * W - 0.5f, 0f, W - 1f), fy = Math.Clamp(y * H - 0.5f, 0f, H - 1f);
            int ix = Math.Min((int)fx, W - 2), iy = Math.Min((int)fy, H - 2);
            float tx = fx - ix, ty = fy - iy;
            var shown = _view.Shown;
            int at = iy * W + ix;
            float low = shown[at] + (shown[at + 1] - shown[at]) * tx;
            float high = shown[at + W] + (shown[at + W + 1] - shown[at + W]) * tx;
            return low + (high - low) * ty;
        }

        // Compara unas columnas de la copia con las mismas de la pantalla, de abajo arriba
        public static void Compare(float[] copy, float[] screen, int columns)
        {
            float same = Likeness(copy, screen, columns, false), flipped = Likeness(copy, screen, columns, true);
            if (Math.Max(same, flipped) < 0.5f || Math.Abs(same - flipped) < 0.25f) return;
            Flipped = flipped > same;
            FlipKnown = true;
        }

        private static float Likeness(float[] a, float[] b, int columns, bool flip)
        {
            float meanA = 0f, meanB = 0f;
            for (int i = 0; i < a.Length; i++) { meanA += a[i]; meanB += b[i]; }
            meanA /= a.Length;
            meanB /= b.Length;
            float ab = 0f, aa = 0f, bb = 0f;
            for (int c = 0; c < columns; c++)
            for (int y = 0; y < H; y++)
            {
                float p = a[c * H + (flip ? H - 1 - y : y)] - meanA, q = b[c * H + y] - meanB;
                ab += p * q;
                aa += p * p;
                bb += q * q;
            }
            return aa < 1f || bb < 1f ? 0f : ab / MathF.Sqrt(aa * bb);
        }

        public static string Describe()
        {
            if (!Active) return "full";
            float sum = 0f;
            foreach (float f in _view.Shown) sum += f;
            return "limited (" + Kind.Trim() + "), " + (int)(sum / (W * H) * 100f) + " % visible"
                + (_approximate ? ", approximate" : _view.Reads == 0 ? ", measuring" : "")
                + (FlipKnown ? Flipped ? ", copy upside down" : ", copy upright" : ", checking which way is up");
        }
    }
}
