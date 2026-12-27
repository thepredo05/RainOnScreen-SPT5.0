using System;
using System.Collections.Generic;
using UnityEngine;

namespace LluviaEnPantalla
{
    public class RainRunner : MonoBehaviour
    {
        private readonly RainSensor _sensor = new RainSensor();
        private readonly Motion _motion = new Motion();
        private readonly Dictionary<string, VisorLogic> _visors = new Dictionary<string, VisorLogic>();    // agua de cada objeto
        private VisorLogic _visor;
        private string _worn;
        private int _maxDrops;
        private IGlassView _view;
        private bool _viewIsMesh;
        private float _nextGreeting = 8f;
        private int _greetings;

        public RainRunner(IntPtr pointer) : base(pointer) { }

        private void Update()
        {
            // Una excepción que escape de aquí puede cerrar el juego en IL2CPP
            try { Tick(Time.deltaTime); }
            catch (Exception e) { Status.Error("visor", e); }
        }

        private void Tick(float dt)
        {
            if (Plugin.TeclaForzar.Value != KeyCode.None && Input.GetKeyDown(Plugin.TeclaForzar.Value))
                Plugin.ForzarLluvia.Value = !Plugin.ForzarLluvia.Value;

            bool forced = Plugin.ForzarLluvia.Value;
            // El sensor captura sus propios fallos: con la lluvia forzada el efecto sale aunque no pueda leer el juego
            _sensor.Update();
            EyeCover.Update(_sensor.Player);
            KeyCheck.Update(_sensor.InRaid);
            Status.Forced = forced;
            try { Painter.Update(_sensor.InRaid); }
            catch (Exception e) { Status.Error("drawing check", e); }
            Greet();

            if (!_sensor.InRaid && !forced)
            {
                Clear();
                return;
            }

            // En la raid hace falta llevar algo delante de los ojos. Al quitárselo, el efecto desaparece al momento
            // y el agua se queda en ese objeto por si se lo vuelve a poner.
            if (_sensor.InRaid && !EyeCover.Covered)
            {
                WipeClock.Cancel();
                _motion.Reset();
                _view?.Hide();
                _worn = null;
                Status.Humid = 0f;
                Status.Drops = Status.Beads = 0;
                return;
            }
            string worn = _sensor.InRaid ? EyeCover.Key : "test";
            if (_visor == null || worn != _worn) PutOn(worn);

            // La comprobación de pantalla puede cambiar el método de dibujo a mitad de partida
            bool mesh = Plugin.Dibujo.Value == Plugin.Dibujos.Mesh
                || Plugin.Dibujo.Value == Plugin.Dibujos.Automatic && Painter.UseMesh;
            if (_view == null || mesh != _viewIsMesh)
            {
                _view?.Destroy();
                _viewIsMesh = mesh;
                _view = mesh ? new GlassView(_visor.Sim) : new ClassicView(_visor.Sim);
                _visor.Sim.BeadsDirty = true;
            }

            var glass = _visor.Sim;
            glass.Aspect = (float)Screen.width / Math.Max(Screen.height, 1);
            glass.Size = Plugin.Tamano.Value;
            glass.FogAmount = Plugin.Vaho.Value;
            glass.BeadAmount = Plugin.Condensacion.Value;
            glass.BreathAmount = Plugin.Aliento.Value;
            glass.KeepWater = !Plugin.SecarSolo.Value;
            ReadMotion(dt, glass);
            _visor.FillTime = Plugin.SegundosLlenar.Value;
            _visor.DryTime = Plugin.SegundosSecar.Value;
            _visor.CleanTime = Plugin.SegundosLimpio.Value;

            bool visible = _visor.Step(dt, _sensor.Rain, forced, Input.GetKeyDown(Plugin.TeclaLimpiar.Value));
            Status.Humid = _visor.Humid;
            Status.Drops = glass.Drops.Count;
            Status.Beads = glass.Beads.Count;
            Status.PushX = glass.PushX;
            Status.PushY = glass.PushY;

            if (visible) _view.Draw(_sensor.Camera, Time.time, _sensor.InRaid ? Painter.Order : Painter.OnTop);
            else _view.Hide();
        }

        private void PutOn(string worn)
        {
            _worn = worn;
            WipeClock.Cancel();
            if (_visors.Count == 0) _maxDrops = Plugin.CantidadGotas.Value;
            if (!_visors.TryGetValue(worn, out _visor))
            {
                if (_visors.Count >= 4) _visors.Clear();
                _visor = new VisorLogic(new GlassSim(System.Environment.TickCount) { MaxDrops = _maxDrops });
                _visors[worn] = _visor;
            }
            _view?.Show(_visor.Sim);
        }

        private void ReadMotion(float dt, GlassSim glass)
        {
            var camera = _sensor.Camera;
            if (camera == null || !_sensor.InRaid) _motion.Reset();
            else
            {
                var view = camera.transform;
                Vector3 forward = view.forward, at = view.position;
                const float degrees = 180f / MathF.PI;
                _motion.Update(dt, MathF.Atan2(forward.x, forward.z) * degrees,
                    MathF.Asin(Math.Clamp(forward.y, -1f, 1f)) * degrees, at.x, at.y, at.z, Plugin.Reaccion.Value);
            }
            glass.PushX = _motion.PushX;
            glass.PushY = _motion.PushY;
            glass.Gravity = _motion.Gravity;
        }

        // Aviso en la consola de SPT Server, una vez comprobado que todo ha cargado
        private void Greet()
        {
            if (_greetings < 0 || Time.unscaledTime < _nextGreeting) return;
            if (!Painter.MethodKnown && Time.unscaledTime < 30f) return;
            try
            {
                string text = "Version " + Plugin.Version + " loaded successfully. Drawing: " + Status.Paint
                    + ". Hand: " + Status.Arm + ". Tarkov drops: " + Status.Vanilla;
                bool trouble = Status.LastError != Status.NoError;
                if (trouble) text = "Version " + Plugin.Version + " loaded with warnings: " + Status.LastError;
                SPTushonka.Common.Http.ServerLog.Log(Plugin.Name, text, trouble ? 3 : 2);
                _greetings = -1;
            }
            catch (Exception e)
            {
                // Si el servidor no contesta se reintenta un par de veces
                _nextGreeting = Time.unscaledTime + 15f;
                if (++_greetings >= 3) _greetings = -1;
                Status.Error("server console", e);
            }
        }

        private void Clear()
        {
            if (_visor == null) return;
            WipeClock.Cancel();
            _motion.Reset();
            _view?.Destroy();
            _view = null;
            _visor = null;
            _worn = null;
            _visors.Clear();
            Status.Humid = 0f;
            Status.Drops = Status.Beads = 0;
        }
    }
}
