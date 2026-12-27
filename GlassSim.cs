using System;
using System.Collections.Generic;

namespace LluviaEnPantalla
{
    internal class Drop
    {
        public float X, Y;          // en alturas de pantalla: X de 0 a Aspect, Y de 0 (abajo) a 1
        public float R;             // radio real
        public float Speed;         // caída por el cristal (negativa si sube)
        public float SideSpeed;     // movimiento lateral
        public float LeanX, LeanY;  // hacia dónde apunta la punta gruesa (0, 1 = abajo)
        public float Age;
        public float Stretch;       // alargamiento al resbalar
        public float Wobble;        // temblor al chocar o fusionarse
        public float NextTrail;     // distancia hasta la siguiente gotita de la estela
        public float Hold;          // segundos que se queda parada antes de seguir
        public int Seed;
    }

    internal struct Bead
    {
        public float X, Y, R, Max;
    }

    // Simulación del agua en el visor. No usa nada de Unity: es matemática pura.
    internal class GlassSim
    {
        public const float ApproachTime = 0.10f;    // la gota llega volando y golpea el visor
        private float SlideRadius => 0.0150f * Size;  // por encima de este radio pesa y resbala
        private float MaxRadius => 0.042f * Size;

        public const int FogW = 96, FogH = 54;
        private float Cell => 0.08f * Size;       // algo más que dos gotas máximas en contacto

        public readonly List<Drop> Drops = new List<Drop>();
        public readonly List<Bead> Beads = new List<Bead>();
        public readonly float[] Fog = new float[FogW * FogH];
        public readonly float[] Veil = new float[FogW * FogH];     // lo que se dibuja: vaho + aliento + restos
        private readonly float[] _smear = new float[FogW * FogH];  // película de agua que deja la mano
        private readonly float[] _fogNoise = new float[FogW * FogH];

        public float Aspect = 16f / 9f;
        public float Size = 0.6f;           // tamaño general de las gotas
        public int MaxDrops = 1400;
        public int MaxBeads = 1800;
        public float FogAmount = 0.6f;
        public float BeadAmount = 1f;
        public float BreathAmount = 0.5f;
        public bool KeepWater = true;       // el agua no se seca sola: hay que limpiarla
        public float PushX, PushY, Gravity = 1f;    // movimiento de la cabeza
        public bool BeadsDirty = true;

        private readonly Random _random;
        private readonly Stack<Drop> _pool = new Stack<Drop>();
        private int[] _heads = new int[0], _next = new int[0];
        private float _mergeStep;
        private readonly List<Drop> _born = new List<Drop>();
        private float _spawn, _beadSpawn, _beadStep, _fogStep, _gust, _breath;

        public GlassSim(int seed)
        {
            _random = new Random(seed);
            for (int y = 0; y < FogH; y++)
            for (int x = 0; x < FogW; x++)
            {
                float gx = x * 64f / FogW, gy = y * 36f / FogH;
                float n = MathF.Sin(gx * 0.31f + 1.3f * MathF.Sin(gy * 0.23f)) * MathF.Sin(gy * 0.37f + 2f)
                        + 0.5f * MathF.Sin(gx * 0.83f + gy * 0.61f);
                float u = (x + 0.5f) / FogW * 2f - 1f, v = (y + 0.5f) / FogH * 2f - 1f;
                // El vaho se junta en los bordes y deja el centro más despejado
                float edge = Math.Min(u * u * 0.55f + v * v * 0.55f, 1f);
                _fogNoise[y * FogW + x] = Math.Clamp(0.38f + 0.62f * edge + 0.13f * n, 0f, 1f);
            }
        }

        public bool IsDry
        {
            get
            {
                if (Drops.Count > 0 || Beads.Count > 0) return false;
                foreach (float f in Fog) if (f > 0.01f) return false;
                foreach (float f in _smear) if (f > 0.01f) return false;
                return true;
            }
        }

        public void Clear()
        {
            foreach (var d in Drops) _pool.Push(d);
            Drops.Clear();
            Beads.Clear();
            Array.Clear(Fog, 0, Fog.Length);
            Array.Clear(Veil, 0, Veil.Length);
            Array.Clear(_smear, 0, _smear.Length);
            BeadsDirty = true;
        }

        // rain: lluvia que cae sobre el visor (0-1). humid: humedad acumulada (0-1), crea vaho y condensación.
        public void Step(float dt, float rain, float humid, float dryTime)
        {
            dt = Math.Min(dt, 0.05f);
            _gust += dt;
            Rain(dt, rain);
            Condense(dt, humid, dryTime);
            Slide(dt, rain, dryTime);
            Merge(dt);
            Haze(dt, humid, dryTime);
        }

        // La mano ha pasado de 'from' a 'to' (en X): se lleva todo lo que hay en esa franja.
        public void Wipe(float from, float to)
        {
            for (int i = Drops.Count - 1; i >= 0; i--)
            {
                var d = Drops[i];
                float edge = to + Curve(d.Y);
                if (d.X <= edge) RemoveDrop(i);
                else if (d.X < edge + 0.09f) d.SideSpeed = Math.Max(d.SideSpeed, 0.6f);  // empujada por la mano
            }
            for (int i = Beads.Count - 1; i >= 0; i--)
                if (Beads[i].X <= to + Curve(Beads[i].Y)) RemoveBead(i);

            for (int y = 0; y < FogH; y++)
            {
                float edge = to + Curve((y + 0.5f) / FogH);
                for (int x = 0; x < FogW; x++)
                {
                    float px = (x + 0.5f) / FogW * Aspect;
                    if (px > edge) break;
                    int at = y * FogW + x;
                    Fog[at] = 0f;
                    if (px <= from + Curve((y + 0.5f) / FogH)) continue;
                    // Los dedos dejan vetas finas en la dirección del gesto, que se van solas enseguida
                    float gx = x * 64f / FogW, gy = y * 36f / FogH;
                    float streak = MathF.Sin(gy * 1.35f + 0.9f * MathF.Sin(gx * 0.13f)) * MathF.Sin(gy * 0.41f + 1f);
                    _smear[at] = Math.Max(0f, streak) * (0.72f + 0.22f * MathF.Sin(gx * 0.7f + gy));
                }
            }

            // El agua arrastrada se acumula en el canto de la mano
            if (to < Aspect && to > from && Next() < 0.55f && Drops.Count < MaxDrops)
            {
                float y = 0.1f + 0.85f * Next();
                var d = AddDrop(to + Curve(y) + 0.012f, y, (0.005f + 0.008f * Next()) * Size);
                d.Age = ApproachTime;
                d.Wobble = 0.6f;
            }
        }

        private static float Curve(float y) => 0.10f * (1f - 4f * (y - 0.5f) * (y - 0.5f));

        private void Rain(float dt, float rain)
        {
            if (rain <= 0f) return;
            // Rachas: la lluvia no golpea con un ritmo constante
            float gust = 0.75f + 0.45f * MathF.Sin(_gust * 0.9f) * MathF.Sin(_gust * 0.37f + 1f);
            _spawn += dt * rain * gust * 60f * (MaxDrops / 1000f);
            while (_spawn >= 1f)
            {
                _spawn -= 1f;
                if (Drops.Count >= MaxDrops && !MakeRoom()) { _spawn = 0f; break; }
                float k = Next();
                float r = k < 0.55f ? 0.0030f + 0.0045f * Next()
                        : k < 0.88f ? 0.0075f + 0.0065f * Next()
                        : 0.0150f + 0.0110f * Next();
                r *= Size;
                float x = Next() * Aspect, y = 0.02f + 1.0f * Next();
                var d = AddDrop(x, y, r);
                if (r > 0.013f * Size)
                {
                    // Las gordas salpican al chocar
                    int n = 2 + _random.Next(4);
                    for (int i = 0; i < n && Drops.Count < MaxDrops; i++)
                    {
                        float a = Next() * 6.283f, q = r * (1.7f + 1.6f * Next());
                        AddDrop(x + MathF.Cos(a) * q, y + MathF.Sin(a) * q, (0.0020f + 0.0024f * Next()) * Size).Seed = d.Seed + i + 1;
                    }
                }
            }
        }

        // Con el visor lleno, una gota pequeña y vieja deja su sitio a la nueva
        private bool MakeRoom()
        {
            for (int tries = 0; tries < 12; tries++)
            {
                int i = _random.Next(Drops.Count);
                if (Drops[i].R > 0.0065f * Size || Drops[i].Age < 1f) continue;
                RemoveDrop(i);
                return true;
            }
            return false;
        }

        private void Condense(float dt, float humid, float dryTime)
        {
            float target = MaxBeads * BeadAmount * humid;
            if (Beads.Count < target)
            {
                _beadSpawn += dt * MaxBeads * BeadAmount * humid / 14f;
                while (_beadSpawn >= 1f)
                {
                    _beadSpawn -= 1f;
                    if (Beads.Count >= MaxBeads) break;
                    // Nacen en regueros verticales y manchas, como en un cristal frío
                    float x = Next() * Aspect, y = Next();
                    if (Next() < 0.7f)
                    {
                        int column = _random.Next(22);
                        x = (column + 0.5f + 0.35f * MathF.Sin(column * 7.3f)) / 22f * Aspect
                            + (Next() + Next() - 1f) * 0.035f;
                        if (MathF.Sin(column * 3.1f + y * 5f) < -0.35f) continue;
                    }
                    Beads.Add(new Bead { X = x, Y = y, R = 0.0004f, Max = (0.0022f + 0.0040f * Next() * Next()) * (0.5f + 0.5f * Size) });
                }
            }

            _beadStep += dt;
            if (_beadStep < 0.1f) return;
            float t = _beadStep;
            _beadStep = 0f;
            for (int i = Beads.Count - 1; i >= 0; i--)
            {
                var b = Beads[i];
                if (humid > 0.02f) b.R = Math.Min(b.R + t * 0.0009f, b.Max);
                else b.R -= t * 0.0045f / Math.Max(dryTime, 0.5f);
                if (b.R < 0.0003f) { RemoveBead(i); continue; }
                Beads[i] = b;
            }
            BeadsDirty = true;
        }

        private void Slide(float dt, float rain, float dryTime)
        {
            _born.Clear();
            for (int i = Drops.Count - 1; i >= 0; i--)
            {
                var d = Drops[i];
                d.Age += dt;
                if (d.Age < ApproachTime) continue;
                d.Wobble = Math.Max(0f, d.Wobble - dt * 2.6f);

                // Se secan: muy despacio con lluvia, rápido a cubierto
                float dry = rain > 0f ? 0.00012f : KeepWater ? 0f : 0.022f / Math.Max(dryTime, 0.5f);
                dry *= Size;
                if (d.R < SlideRadius || rain <= 0f) d.R -= dry * dt;
                if (d.R < 0.0012f * Size || d.Y < -0.06f || d.Y > 1.12f || d.X < -0.06f || d.X > Aspect + 0.06f) { RemoveDrop(i); continue; }

                float ease = 1f - MathF.Exp(-9f * dt);
                // Cuanto más gorda, más fácil es que el movimiento de la cabeza la despegue
                float loose = Math.Clamp((d.R / Size - 0.0045f) / 0.012f, 0f, 1f);
                float push = MathF.Sqrt(PushX * PushX + PushY * PushY);
                bool pushed = push * loose > 0.10f;
                float down = pushed ? -PushY * (0.10f + 0.45f * loose) : 0f;
                float side = pushed ? PushX * (0.10f + 0.45f * loose) : 0f;

                if (d.R >= SlideRadius)
                {
                    if (d.Hold > 0f)
                    {
                        d.Hold -= pushed ? dt * 4f : dt;
                    }
                    else
                    {
                        down += (0.06f + (d.R - SlideRadius) / Size * 26f) * Gravity;
                        // Se enganchan un momento y vuelven a arrancar
                        if (!pushed && Next() < dt * 0.55f) d.Hold = 0.15f + 0.9f * Next();
                    }
                }
                d.Speed += (down - d.Speed) * ease * (pushed ? 1f : 0.5f);
                d.SideSpeed += (side - d.SideSpeed) * ease;

                float speed = MathF.Sqrt(d.Speed * d.Speed + d.SideSpeed * d.SideSpeed);
                d.Stretch += (Math.Min(speed * 2.6f, 0.9f) - d.Stretch) * (1f - MathF.Exp(-7f * dt));
                if (speed <= 0.004f) continue;

                // La gota se orienta poco a poco hacia donde va
                d.LeanX += (d.SideSpeed / speed - d.LeanX) * ease;
                d.LeanY += (d.Speed / speed - d.LeanY) * ease;

                float move = speed * dt;
                d.Y -= d.Speed * dt;
                d.X += d.SideSpeed * dt + MathF.Sin(d.Y * 23f + d.Seed) * d.Speed * dt * 0.28f;
                SweepTrail(d);

                d.NextTrail -= move;
                if (d.NextTrail <= 0f)
                {
                    d.NextTrail = (0.018f + 0.040f * Next()) * Size;
                    float r = d.R * (0.17f + 0.20f * Next());
                    if (r > 0.0016f * Size && Drops.Count + _born.Count < MaxDrops)
                    {
                        var t = Take();
                        float back = d.R * (1.6f + d.Stretch);
                        t.X = d.X - d.SideSpeed / speed * back + (Next() - 0.5f) * d.R * 0.5f;
                        t.Y = d.Y + d.Speed / speed * back;
                        t.R = r;
                        t.Age = ApproachTime;
                        _born.Add(t);
                    }
                    // La gota pierde el agua que va dejando
                    d.R = MathF.Cbrt(Math.Max(d.R * d.R * d.R - r * r * r * 2.2f, 1e-9f));
                }
            }
            Drops.AddRange(_born);
        }

        // Una gota que baja se come la condensación y abre un surco limpio en el vaho
        private void SweepTrail(Drop d)
        {
            float w = d.R * 0.95f;
            for (int i = Beads.Count - 1; i >= 0; i--)
            {
                var b = Beads[i];
                float dx = b.X - d.X;
                if (dx > w || dx < -w) continue;
                float dy = b.Y - d.Y;
                if (dy > d.R || dy < -d.R) continue;
                d.R = Math.Min(MathF.Cbrt(d.R * d.R * d.R + b.R * b.R * b.R), MaxRadius);
                RemoveBead(i);
            }

            float cw = Aspect / FogW, ch = 1f / FogH;
            int fy = (int)(d.Y / ch);
            if (fy < 0 || fy >= FogH) return;
            float fx = d.X / cw - 0.5f;
            int x0 = (int)MathF.Floor(fx);
            float reach = Math.Max(d.R * 1.3f / cw, 0.8f);
            for (int x = x0 - 1; x <= x0 + 2; x++)
            {
                if (x < 0 || x >= FogW) continue;
                float near = 1f - Math.Min(MathF.Abs(x - fx) / (reach + 0.6f), 1f);
                int at = fy * FogW + x;
                Fog[at] = Math.Min(Fog[at], _fogNoise[at] * FogAmount * (1f - near));
            }
        }

        // Junta las gotas que se tocan. Basta con hacerlo 30 veces por segundo.
        private void Merge(float dt)
        {
            _mergeStep += dt;
            if (_mergeStep < 1f / 30f) return;
            _mergeStep = 0f;

            // Rejilla: cada celda guarda la primera gota y cada gota la siguiente de su celda
            float cell = Cell, max = MaxRadius;
            int columns = (int)((Aspect + 0.2f) / cell) + 3, rows = (int)(1.4f / cell) + 3;
            int count = Drops.Count;
            if (_heads.Length < columns * rows) _heads = new int[columns * rows];
            if (_next.Length < count) _next = new int[count + 256];
            Array.Fill(_heads, -1);
            for (int i = 0; i < count; i++)
            {
                var d = Drops[i];
                if (d.Age < ApproachTime) continue;
                int at = Row(d.Y, cell, rows) * columns + Column(d.X, cell, columns);
                _next[i] = _heads[at];
                _heads[at] = i;
            }

            bool merged = false;
            for (int i = 0; i < count; i++)
            {
                var d = Drops[i];
                if (d.Age < ApproachTime || d.R <= 0f) continue;
                int cx = Column(d.X, cell, columns), cy = Row(d.Y, cell, rows);
                for (int gy = Math.Max(cy - 1, 0); gy <= Math.Min(cy + 1, rows - 1); gy++)
                for (int gx = Math.Max(cx - 1, 0); gx <= Math.Min(cx + 1, columns - 1); gx++)
                for (int j = _heads[gy * columns + gx]; j >= 0; j = _next[j])
                {
                    // Solo la mayor absorbe, así cada pareja se trata una vez
                    var o = Drops[j];
                    if (j == i || o.R <= 0f || o.R > d.R) continue;
                    float dx = o.X - d.X, dy = (o.Y - d.Y) / (1f + d.Stretch * 0.6f);
                    float reach = (d.R + o.R) * 0.88f;
                    if (dx * dx + dy * dy > reach * reach) continue;
                    float vd = d.R * d.R * d.R, vo = o.R * o.R * o.R, share = vo / (vd + vo);
                    d.X += dx * share;
                    d.Y += (o.Y - d.Y) * share;
                    d.R = Math.Min(MathF.Cbrt(vd + vo), max);
                    d.Wobble = Math.Min(1f, d.Wobble + 0.25f + 1.5f * share);
                    if (share > 0.1f) d.Hold = Math.Min(d.Hold, 0.08f);
                    o.R = 0f;
                    merged = true;
                }
            }
            if (!merged) return;
            for (int i = Drops.Count - 1; i >= 0; i--)
                if (Drops[i].R <= 0f) RemoveDrop(i);
        }

        private static int Column(float x, float cell, int columns) => Math.Clamp((int)((x + 0.1f) / cell), 0, columns - 1);
        private static int Row(float y, float cell, int rows) => Math.Clamp((int)((y + 0.1f) / cell), 0, rows - 1);

        private void Haze(float dt, float humid, float dryTime)
        {
            _fogStep += dt;
            if (_fogStep < 0.05f) return;
            float up = _fogStep / 16f, down = _fogStep / Math.Max(dryTime, 0.5f);
            _breath += _fogStep;
            // Las vetas nacen muy marcadas y se apagan en unos 2,3 s
            float fade = MathF.Exp(-_fogStep * 1.95f);
            _fogStep = 0f;
            // Aliento: sube rápido al exhalar y se va despacio
            float phase = _breath % 3.8f;
            float exhale = phase < 0.9f ? phase / 0.9f : MathF.Exp(-(phase - 0.9f) * 1.3f);
            exhale *= BreathAmount * Math.Min(humid * 3f, 1f);
            for (int i = 0; i < Fog.Length; i++)
            {
                float target = _fogNoise[i] * humid * FogAmount;
                Fog[i] += Math.Clamp(target - Fog[i], -down, up);
                _smear[i] *= fade;
                float u = (i % FogW + 0.5f) / FogW - 0.5f, v = (i / FogW + 0.5f) / FogH + 0.12f;
                float breath = exhale * 0.75f * MathF.Exp(-(u * u * 9f + v * v * 7f));
                Veil[i] = Math.Min(Math.Max(Fog[i], _smear[i]) + breath * (1f - Fog[i]), 1f);
            }
        }

        private Drop AddDrop(float x, float y, float r)
        {
            var d = Take();
            d.X = x;
            d.Y = y;
            d.R = r;
            Drops.Add(d);
            return d;
        }

        private Drop Take()
        {
            var d = _pool.Count > 0 ? _pool.Pop() : new Drop();
            d.Age = d.Speed = d.SideSpeed = d.Stretch = d.Hold = d.LeanX = 0f;
            d.LeanY = 1f;
            d.Wobble = 1f;
            d.NextTrail = (0.02f + 0.03f * Next()) * Size;
            d.Seed = _random.Next(1024);
            return d;
        }

        private void RemoveDrop(int i)
        {
            _pool.Push(Drops[i]);
            Drops[i] = Drops[Drops.Count - 1];
            Drops.RemoveAt(Drops.Count - 1);
        }

        private void RemoveBead(int i)
        {
            Beads[i] = Beads[Beads.Count - 1];
            Beads.RemoveAt(Beads.Count - 1);
            BeadsDirty = true;
        }

        private float Next() => (float)_random.NextDouble();
    }
}
