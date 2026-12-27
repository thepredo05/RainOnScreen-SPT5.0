using System;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.Weather;
using UnityEngine;

namespace LluviaEnPantalla
{
    // Lee el estado del juego: si estás en una raid en marcha, si llueve y si tienes techo encima.
    internal class RainSensor
    {
        // Por encima de esto no se busca techo, para no chocar con límites invisibles del mapa
        private const float RoofHeight = 30f;

        private float _nextCheck;
        private bool _gameSeesRain;
        private bool _debugRain;
        private int _mask;

        public bool InRaid { get; private set; }
        public Camera Camera { get; private set; }
        public Player Player { get; private set; }
        public float Rain { get; private set; }     // lluvia que llega al visor (0-1)

        // Nunca lanza excepciones: si algo del juego no se puede leer, queda anotado en Status
        public void Update()
        {
            float now = Time.unscaledTime;
            if (now < _nextCheck && (Camera != null || !InRaid)) return;
            _nextCheck = now + 0.2f;

            try
            {
                Camera = CameraManager.Instance?.Camera;
                if (Camera == null) Camera = Camera.main;
            }
            catch (Exception e) { Camera = null; Status.Error("camera", e); }

            Player player = null;
            try { InRaid = CheckRaid(out player); }
            catch (Exception e)
            {
                InRaid = false;
                Status.Raid = "cannot be read";
                Status.Error("raid", e);
            }

            Player = InRaid ? player : null;
            if (!InRaid)
            {
                WipeArm.LocalPlayer = IntPtr.Zero;
                Rain = 0f;
                _gameSeesRain = _debugRain = false;
                Status.Rain = Status.Roof = "not in raid";
                return;
            }
            WipeArm.LocalPlayer = player.Pointer;
            WipeArm.View = Camera;

            float rain = 0f;
            try { rain = ReadRain(); }
            catch (Exception e)
            {
                Status.Rain = "cannot be read";
                Status.Error("rain", e);
            }

            bool roof = false;
            try { roof = UnderRoof(player); }
            catch (Exception e)
            {
                Status.Roof = "cannot be read";
                Status.Error("roof", e);
            }
            Rain = roof && Plugin.DetectarTecho.Value ? 0f : rain;
        }

        // Solo true cuando la raid ha empezado: ni menú, ni refugio, ni pantallas de carga
        private bool CheckRaid(out Player player)
        {
            player = null;
            var world = Singleton<GameWorld>.Instance;
            if (world == null) return Not("no (menu or loading)");
            if (world.TryCast<HideoutGameWorld>() != null) return Not("no (hideout)");
            player = world.MainPlayer;
            if (player == null) return Not("no (loading, no player)");
            var game = Singleton<AbstractGame>.Instance;
            if (game == null) return Not("no (loading, no game)");
            var status = game.Status;
            if (status != GameStatus.Started) return Not("no (state " + status + ")");
            if (Camera == null) return Not("no (no camera)");
            Status.Raid = "yes";
            return true;
        }

        private static bool Not(string reason)
        {
            Status.Raid = reason;
            return false;
        }

        private float ReadRain()
        {
            var weather = WeatherController.Instance;
            if (weather == null)
            {
                Status.Rain = "this map has no weather";
                return 0f;
            }

            ForceGameRain(weather);

            var curve = weather.WeatherCurve;
            float rain = curve == null ? 0f : curve.Rain;
            if (_debugRain) rain = 1f;
            Status.Rain = rain.ToString("0.00") + (_debugRain ? " (real, forced)" : "");
            // La lluvia de SPT suele ser 0.25 o 0.5 del máximo del juego
            return rain < 0.02f ? 0f : Math.Min(rain / 0.5f, 1f);
        }

        // Pone a llover de verdad con los controles de prueba del propio juego
        private void ForceGameRain(IWeatherController weather)
        {
            bool wanted = Plugin.LluviaReal.Value;
            if (!wanted && !_debugRain) return;
            var debug = weather.WeatherDebug;
            if (debug == null) return;

            if (wanted)
            {
                if (!_debugRain)
                {
                    var curve = weather.WeatherCurve;
                    if (curve != null) debug.CopyParams(curve);
                }
                debug.Enabled = true;
                debug.CloudDensity = 1f;
                debug.Rain = 1f;
                _debugRain = true;
            }
            else
            {
                debug.Enabled = false;
                _debugRain = false;
            }
        }

        private bool UnderRoof(Player player)
        {
            // 1. Lo que dice el propio juego: las zonas interiores ya vienen marcadas en los mapas
            if (player.Environment == EnvironmentType.Indoor)
            {
                Status.Roof = "YES, indoors according to the game";
                return true;
            }

            // 2. El juego también sabe si la cámara está bajo la lluvia. Solo se le hace caso cuando ya ha
            //    dicho que sí alguna vez en esta raid.
            var effects = CameraManager.Instance?.EffectsController;
            bool wet = effects != null && effects.IsCameraUnderRain;
            _gameSeesRain |= wet;
            if (_gameSeesRain && !wet)
            {
                Status.Roof = "YES, the game says no rain falls on you";
                return true;
            }

            // 3. Rayos, para porches, coberturas y todo lo que no está marcado. Se lanzan de arriba abajo
            //    porque Unity ignora las caras vistas por detrás: desde dentro, muchos techos son "invisibles".
            if (_mask == 0)
                _mask = Layer("HighPolyCollider") | Layer("LowPolyCollider") | Layer("Terrain");
            if (_mask == 0)
            {
                Status.Roof = "no, collision layers not found";
                return false;
            }

            var head = Camera.transform.position;
            int covered = 0;
            string hitName = null;
            for (int i = 0; i < 5; i++)
            {
                float dx = i == 1 ? 0.35f : i == 2 ? -0.35f : 0f;
                float dz = i == 3 ? 0.35f : i == 4 ? -0.35f : 0f;
                var low = new Vector3 { x = head.x + dx, y = head.y + 0.25f, z = head.z + dz };
                var high = new Vector3 { x = low.x, y = low.y + RoofHeight, z = low.z };
                if (Hits(high, -1f, ref hitName) || Hits(low, 1f, ref hitName)) covered++;
            }

            bool roof = covered >= 3;
            Status.Roof = (roof ? "YES, " : "no, ") + covered + "/5 rays" + (hitName == null ? "" : ", hits " + hitName);
            return roof;
        }

        private bool Hits(Vector3 from, float up, ref string name)
        {
            var direction = new Vector3 { x = 0f, y = up, z = 0f };
            if (!Physics.Raycast(from, direction, out RaycastHit hit, RoofHeight, _mask, QueryTriggerInteraction.Ignore))
                return false;
            if (name == null && hit.collider != null) name = hit.collider.name;
            return true;
        }

        private static int Layer(string name)
        {
            int layer = LayerMask.NameToLayer(name);
            return layer < 0 ? 0 : 1 << layer;
        }
    }
}
