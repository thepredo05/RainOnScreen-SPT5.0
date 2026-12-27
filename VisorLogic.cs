using System;

namespace LluviaEnPantalla
{
    // Tiempos del gesto de limpiar. Lo comparten la simulación y el brazo.
    internal static class WipeClock
    {
        public const float Raise = 0.24f, Sweep = 0.44f, Lower = 0.36f;

        public static bool Active { get; private set; }
        public static float Time { get; private set; }

        // 0 = borde izquierdo, 1 = borde derecho
        public static float Progress => Smooth((Time - Raise) / Sweep);

        public static void Start()
        {
            Active = true;
            Time = 0f;
        }

        public static void Cancel() => Active = false;

        public static void Advance(float dt)
        {
            Time += dt;
            if (Time >= Raise + Sweep + Lower) Active = false;
        }

        public static float Smooth(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }

    // Decide cuánto se moja el visor. No usa Unity, así que se puede probar fuera del juego.
    internal class VisorLogic
    {
        private const float ForcedFill = 6f;    // al forzar, se llena rápido para no tener que esperar

        public readonly GlassSim Sim;
        public float Humid { get; private set; }    // humedad acumulada (0-1)

        public float FillTime = 25f, DryTime = 12f, CleanTime = 4f;

        private float _cleanTimer;  // tiempo que sigue limpio tras pasar la mano
        private float _wiped;       // hasta dónde ha llegado la mano (0-1)

        public VisorLogic(GlassSim sim) => Sim = sim;

        // rain: lluvia que llega al visor (0-1), ya descontado el techo.
        // Devuelve true si hay algo que dibujar.
        public bool Step(float dt, float rain, bool forced, bool wipeKey)
        {
            if (forced) rain = 1f;
            bool dry = Sim.IsDry;

            if (wipeKey && !dry && !WipeClock.Active)
            {
                WipeClock.Start();
                _wiped = 0f;
            }

            float falling = 0f;
            if (WipeClock.Active)
            {
                WipeClock.Advance(dt);
                float now = WipeClock.Progress;
                if (now > _wiped)
                {
                    // El margen compensa la curva del canto de la mano en las esquinas
                    float span = Sim.Aspect + 0.1f;
                    Sim.Wipe(_wiped * span - 0.1f, now >= 1f ? span : now * span - 0.1f);
                    _wiped = now;
                }
                if (_wiped >= 1f)
                {
                    Humid = 0f;
                    _cleanTimer = CleanTime;
                }
            }
            else if (_cleanTimer > 0f)
            {
                _cleanTimer -= dt;
            }
            else
            {
                // Con lluvia floja se llena más despacio y menos
                float target = rain > 0f ? 0.35f + 0.65f * rain : 0f;
                // El agua ya caída no se va por ponerse a cubierto: hay que limpiarla
                if (Sim.KeepWater) target = Math.Max(target, Humid);
                float seconds = target <= Humid ? DryTime
                    : forced ? Math.Min(ForcedFill, FillTime)
                    : FillTime / Math.Max(rain, 0.4f);
                float step = dt / Math.Max(seconds, 0.1f);
                Humid += Math.Clamp(target - Humid, -step, step);
                falling = rain * (0.25f + 0.75f * Humid);
            }

            if (dry && falling <= 0f && Humid <= 0f) return false;
            Sim.Step(dt, falling, Humid, DryTime);
            return true;
        }
    }
}
