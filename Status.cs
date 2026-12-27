using System;
using System.Collections.Generic;
using UnityEngine;

namespace LluviaEnPantalla
{
    // Lo que el mod sabe en cada momento. Se muestra en la ventana de debug.
    internal static class Status
    {
        public const string NoError = "none";
        public static bool Forced;
        public static string Raid = "not checked", Roof = "not checked", Eyes = "not checked", Key = "not checked", Rain = "not checked";
        public static string Light = "not used", Arm = "not ready", LastError = NoError;
        public static string Paint = "checking", Vanilla = "not ready";
        public static float Humid, PushX, PushY;
        public static int Drops, Beads;

        private static readonly HashSet<string> _logged = new HashSet<string>();

        // Cada fallo distinto se escribe una sola vez en el log
        public static void Error(string where, Exception e)
        {
            LastError = where + ": " + e.GetType().Name + ": " + e.Message.Split('\n')[0];
            if (_logged.Add(LastError)) Plugin.Logger.LogError("[" + where + "] " + e);
        }

        public static string Text() =>
            Plugin.Name + " " + Plugin.Version + "\n" +
            "Forced rain: " + (Forced ? "YES" : "no") +
            "   Real rain: " + (Plugin.LluviaReal.Value ? "YES" : "no") + "\n" +
            "Raid: " + Raid + "\n" +
            "Rain: " + Rain + "\n" +
            "Roof: " + Roof + "\n" +
            "Eyes: " + Eyes + "\n" +
            "View: " + VisionMask.Describe() + "\n" +
            "Visor: wetness " + (int)(Humid * 100f) + " %, " + Drops + " drops, " + Beads + " condensation\n" +
            "Movement: " + PushX.ToString("0.0") + " / " + PushY.ToString("0.0") + "\n" +
            "Drawing: " + Paint + "\n" +
            "Ambient light: " + Light + "\n" +
            "Hand: " + Arm + "\n" +
            "Wipe key: " + Key + "\n" +
            "Tarkov drops: " + Vanilla + "\n" +
            "Last error: " + LastError;
    }

    public class StatusPanel : MonoBehaviour
    {
        private string _text = "";
        private string _lastLogged = "";
        private float _next;
        private bool _failed;

        public StatusPanel(IntPtr pointer) : base(pointer) { }

        private void OnGUI()
        {
            if (_failed) return;
            try
            {
                if (Event.current.type != EventType.Repaint) return;
                Painter.Read();
                AmbientLight.CompareWithScreen();
                if (!Plugin.Diagnostico.Value) return;
                float now = Time.unscaledTime;
                if (now >= _next)
                {
                    _next = now + 0.25f;
                    _text = Status.Text();
                    string line = Status.Raid + " | " + Status.Roof + " | " + Status.Eyes + " | " + Status.Arm + " | " + Status.Paint + " | " + Status.Light;
                    if (line != _lastLogged)
                    {
                        _lastLogged = line;
                        Plugin.Logger.LogInfo("[Debug] " + line);
                    }
                }
                var area = new Rect(12f, 12f, 640f, 290f);
                GUI.Box(area, "");
                GUI.Label(new Rect(22f, 18f, 620f, 280f), _text);
            }
            catch (Exception e)
            {
                _failed = true;
                Status.Error("panel", e);
            }
        }
    }
}
