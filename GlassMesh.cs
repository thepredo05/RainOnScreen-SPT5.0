using System;

namespace LluviaEnPantalla
{
    // Convierte la simulación en vértices. Tampoco usa Unity, para poder probarlo fuera del juego.
    // Las gotas son agua translúcida: sombra arriba, brillo abajo y el centro casi transparente. No deforman la escena.
    internal class GlassMesh
    {
        public const int Segments = 10;
        public const int DropVerts = 1 + Segments * 3;
        public const int DropTris = Segments * 5 * 3;
        public const int BeadSegments = 6;
        public const int BeadVerts = 1 + BeadSegments;
        public const int BeadTris = BeadSegments * 3;

        // x, y (0-1 en pantalla) y color por vértice
        public struct Vert
        {
            public float X, Y;
            public byte R, G, B, A;
        }

        private static readonly float[] Cos = new float[Segments], Sin = new float[Segments];
        private static readonly float[] BeadCos = new float[BeadSegments], BeadSin = new float[BeadSegments];

        static GlassMesh()
        {
            for (int i = 0; i < Segments; i++)
            {
                Cos[i] = MathF.Cos(i * 2f * MathF.PI / Segments);
                Sin[i] = MathF.Sin(i * 2f * MathF.PI / Segments);
            }
            for (int i = 0; i < BeadSegments; i++)
            {
                BeadCos[i] = MathF.Cos(i * 2f * MathF.PI / BeadSegments);
                BeadSin[i] = MathF.Sin(i * 2f * MathF.PI / BeadSegments);
            }
        }

        public static int[] DropTriangles(int count)
        {
            var t = new int[count * DropTris];
            int n = 0;
            for (int d = 0; d < count; d++)
            {
                int c = d * DropVerts;
                for (int s = 0; s < Segments; s++)
                {
                    int s2 = (s + 1) % Segments;
                    int a = c + 1 + s, b = c + 1 + s2;
                    t[n++] = c; t[n++] = b; t[n++] = a;
                    for (int ring = 0; ring < 2; ring++)
                    {
                        int a2 = a + Segments, b2 = b + Segments;
                        t[n++] = a; t[n++] = b; t[n++] = b2;
                        t[n++] = a; t[n++] = b2; t[n++] = a2;
                        a = a2; b = b2;
                    }
                }
            }
            return t;
        }

        public static int[] BeadTriangles(int count)
        {
            var t = new int[count * BeadTris];
            int n = 0;
            for (int d = 0; d < count; d++)
            {
                int c = d * BeadVerts;
                for (int s = 0; s < BeadSegments; s++)
                {
                    t[n++] = c; t[n++] = c + 1 + (s + 1) % BeadSegments; t[n++] = c + 1 + s;
                }
            }
            return t;
        }

        // Escribe una gota a partir de v[at].
        public static void WriteDrop(Span<Vert> v, Drop d, float aspect, float time, float soft)
        {
            float x = d.X, y = d.Y, r = d.R, alpha = 1f;
            if (d.Age < GlassSim.ApproachTime)
            {
                // Aún en el aire: grande, borrosa y cayendo hacia el punto de impacto
                float k = d.Age / GlassSim.ApproachTime;
                r *= 2.6f - 1.6f * k;
                y += (1f - k) * 0.09f;
                alpha = 0.15f + 0.45f * k;
            }

            // Al chocar se aplasta y tiembla
            float shake = d.Wobble * 0.22f * MathF.Sin(time * 38f + d.Seed);
            float rx = r * (1f + shake) * (1f - 0.18f * d.Stretch);
            float ry = r * (1f - shake) * (1f + 0.55f * d.Stretch);
            float phase = d.Seed * 0.71f;
            // Giro que lleva la parte gruesa hacia donde se mueve la gota
            float length = MathF.Sqrt(d.LeanX * d.LeanX + d.LeanY * d.LeanY);
            float sin = length > 0.05f ? d.LeanX / length : 0f, cos = length > 0.05f ? d.LeanY / length : 1f;

            // Cuanto más suave, más ancho y transparente es el borde y menos contraste tiene el contorno
            float middle = 0.58f - 0.16f * soft, edge = 0.90f - 0.16f * soft, outer = 1.08f + 0.34f * soft;
            float contrast = 1f - 0.35f * soft;

            v[0] = Shade(aspect, x, y, 0.80f, alpha * 0.16f);
            for (int s = 0; s < Segments; s++)
            {
                float c = Cos[s], n = Sin[s];
                // Contorno irregular; al resbalar, la parte de arriba se afila
                float irregular = 1f + 0.09f * MathF.Sin(s * 2f * MathF.PI / Segments * 2f + phase)
                                     + 0.05f * MathF.Sin(s * 2f * MathF.PI / Segments * 3f + phase * 1.7f);
                float taper = n > 0f ? 1f - 0.45f * d.Stretch * n : 1f;
                float lx = c * rx * irregular * taper, ly = n * ry * irregular;
                float ex = lx * cos - ly * sin, ey = lx * sin + ly * cos;

                // La luz viene siempre de arriba, aunque la gota esté girada
                float lc = c * cos - n * sin, ln = c * sin + n * cos;
                c = lc;
                n = ln;
                // Arriba el borde queda en sombra; abajo recoge la luz del cielo
                float up = Math.Max(n, 0f), low = Math.Max(-n, 0f);
                float light = 0.45f - 0.33f * up + 0.55f * low;
                float strength = (0.42f + 0.22f * up + 0.34f * low) * contrast;
                // Reflejo pequeño arriba a la izquierda, por dentro de la sombra
                float glint = Math.Max(0f, n * 0.80f - c * 0.60f);
                glint *= glint * glint;

                v[1 + s] = Shade(aspect, x + ex * middle, y + ey * middle,
                    0.55f + 0.45f * Math.Max(glint, low), alpha * (0.18f + 0.45f * glint + 0.20f * low));
                v[1 + Segments + s] = Shade(aspect, x + ex * edge, y + ey * edge, light, alpha * strength);
                v[1 + Segments * 2 + s] = Shade(aspect, x + ex * outer, y + ey * outer, light, 0f);
            }
        }

        // Opacidad del velo para una cantidad de vaho
        public static float FogMilk(float fog) => Math.Min(0.72f * fog, 0.6f);

        public static void WriteBead(Span<Vert> v, in Bead b, float aspect, float soft)
        {
            float r = b.R * (1f + 0.45f * soft), edge = 0.60f * (1f - 0.80f * soft);
            v[0] = Shade(aspect, b.X, b.Y, 0.62f, 0.50f);
            for (int s = 0; s < BeadSegments; s++)
            {
                float c = BeadCos[s], n = BeadSin[s];
                v[1 + s] = Shade(aspect, b.X + c * r, b.Y + n * r, n > 0f ? 0.15f : 1f, edge);
            }
        }

        // light multiplica el color de la luz del entorno, que pone la textura
        private static Vert Shade(float aspect, float x, float y, float light, float alpha)
        {
            byte l = (byte)(Math.Clamp(light, 0f, 1f) * 255f);
            return new Vert
            {
                X = x / aspect, Y = y,
                R = l, G = l, B = l, A = (byte)(Math.Clamp(alpha, 0f, 1f) * 255f)
            };
        }
    }
}
