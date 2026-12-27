using System;
using UnityEngine;

namespace LluviaEnPantalla
{
    // Decide cómo se dibuja: comprueba en la propia pantalla qué método se ve, y a qué altura entre las capas de la interfaz.
    internal static class Painter
    {
        public const int BelowHud = -100, OnTop = 20000;
        private const int TopMost = 32000;

        public static bool UseMesh { get; private set; }
        public static int Order { get; private set; } = BelowHud;
        public static bool MethodKnown { get; private set; }

        private static SelfTest _test;
        private static bool _canRead, _orderKnown, _testingOrder;
        private static float _nextOrderTest;
        private static int _orderFailures, _methodFailures;
        private static float _nextMethodTest = 5f;

        public static void Update(bool inRaid)
        {
            float now = Time.unscaledTime;
            if (!inRaid)
            {
                // El orden se vuelve a comprobar en cada raid
                _orderKnown = false;
                _orderFailures = 0;
                _nextOrderTest = now + 6f;
                Order = BelowHud;
                if (_testingOrder)
                {
                    _test.Finish();
                    _test = null;
                    _testingOrder = false;
                }
            }

            if (_test == null)
            {
                // Se espera un poco para no hacer la prueba durante la pantalla de arranque
                if (!MethodKnown && now >= _nextMethodTest) _test = new SelfTest(TopMost);
                else if (MethodKnown && _canRead && inRaid && !_orderKnown && now >= _nextOrderTest)
                {
                    _test = new SelfTest(BelowHud + 1);  // justo encima de nuestras propias gotas
                    _testingOrder = true;
                }
            }

            if (_test != null)
            {
                _test.Prepare();
                if (_test.Done) Conclude(now);
            }
            Describe();
        }

        // Desde OnGUI, en el repintado
        public static void Read()
        {
            if (_test == null) return;
            try { _test.Read(); }
            catch (Exception e)
            {
                _test.Finish();
                Status.Error("screen check", e);
            }
        }

        private static void Conclude(float now)
        {
            bool seen = _test.MeshSeen || _test.ImageSeen;
            if (_testingOrder)
            {
                _testingOrder = false;
                if (seen) _orderKnown = true;
                else if (++_orderFailures >= 3)
                {
                    // Algo opaco tapa las capas bajas de la interfaz: se dibuja por encima
                    _orderKnown = true;
                    Order = OnTop;
                }
                else _nextOrderTest = now + 4f;
            }
            else if (!seen && ++_methodFailures < 3)
            {
                _nextMethodTest = now + 4f;
            }
            else
            {
                MethodKnown = true;
                _canRead = seen;
                UseMesh = _test.MeshSeen;
            }
            _test = null;
        }

        private static void Describe()
        {
            if (!MethodKnown) { Status.Paint = "checking"; return; }
            Status.Paint = (UseMesh ? "mesh, seen on screen" : _canRead ? "images, mesh is not visible" : "images, screen cannot be read")
                + (Order == OnTop ? ", above the HUD" : _orderKnown ? ", visible below the HUD" : "");
        }
    }
}
