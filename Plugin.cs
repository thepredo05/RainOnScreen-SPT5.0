using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace LluviaEnPantalla
{
    [BepInPlugin("com.lluviaenpantalla.client", Name, Number)]
    public class Plugin : BasePlugin
    {
        internal const string Name = "Rain on Screen";
        internal const string Version = "1.0";
        private const string Number = "1.0.0";     // lo que lee BepInEx, sin sufijos
        internal static ManualLogSource Logger;

        public enum Dibujos { Automatic, Mesh, Images }

        internal static ConfigEntry<KeyCode> TeclaLimpiar;
        internal static ConfigEntry<KeyCode> TeclaForzar;
        internal static ConfigEntry<bool> AnimarMano;
        internal static ConfigEntry<float> ManoDistancia;
        internal static ConfigEntry<float> ManoAltura;
        internal static ConfigEntry<float> SegundosLimpio;
        internal static ConfigEntry<float> SegundosLlenar;
        internal static ConfigEntry<float> SegundosSecar;
        internal static ConfigEntry<float> Opacidad;
        internal static ConfigEntry<int> CantidadGotas;
        internal static ConfigEntry<float> Tamano;
        internal static ConfigEntry<float> Suavidad;
        internal static ConfigEntry<float> Vaho;
        internal static ConfigEntry<float> Condensacion;
        internal static ConfigEntry<float> Aliento;
        internal static ConfigEntry<float> Reaccion;
        internal static ConfigEntry<float> Temblor;
        internal static ConfigEntry<bool> SecarSolo;
        internal static ConfigEntry<Dibujos> Dibujo;
        internal static ConfigEntry<bool> QuitarGotasTarkov;
        internal static ConfigEntry<bool> DetectarTecho;
        internal static ConfigEntry<bool> ForzarLluvia;
        internal static ConfigEntry<bool> LluviaReal;
        internal static ConfigEntry<bool> Diagnostico;

        public override void Load()
        {
            Logger = Log;

            // BepInEx no admite comillas, apóstrofos, corchetes, barras invertidas ni = en los nombres de sección y opción: lanza un error y el mod no carga
            TeclaLimpiar = Config.Bind("Controls", "Wipe visor key", KeyCode.J, "Wipes the visor with your hand. J is not used by Tarkov's default controls.");
            TeclaForzar = Config.Bind("DEBUG", "Force rain shortcut", KeyCode.None,
                "Toggles \"Force rain\" without opening this menu. Not assigned by default.");

            AnimarMano = Config.Bind("Hand", "Animate left hand", true,
                "If disabled, the visor is still wiped but the arm does not move.");
            ManoDistancia = Bind("Hand", "Distance from face", 0.27f, 0.12f, 0.5f, "In meters.");
            ManoAltura = Bind("Hand", "Height", -0.03f, -0.25f, 0.2f, "In meters, relative to your eyes.");

            SegundosLimpio = Bind("Timing", "Seconds clean after wiping", 4f, 0f, 30f, "How long the visor stays clean before it gets wet again.");
            SegundosLlenar = Bind("Timing", "Seconds to get fully wet", 25f, 3f, 120f, "How long the rain takes to cover the visor.");
            SegundosSecar = Bind("Timing", "Seconds to dry", 12f, 1f, 60f,
                "Only used with \"Dry without wiping\".");

            Opacidad = Bind("Appearance", "Drop opacity", 0.83f, 0.1f, 1f, "How visible the drops are.");
            CantidadGotas = Config.Bind("Appearance", "Maximum number of drops", 1400,
                new ConfigDescription("Applied on the next raid. Lower it if you lose FPS.", new AcceptableValueRange<int>(200, 1600)));
            Tamano = Bind("Appearance", "Drop size", 0.6f, 0.3f, 1.5f, "Size multiplier.");
            Suavidad = Bind("Appearance", "Drop softness", 0.65f, 0f, 1f, "0 = sharp edges.");
            Vaho = Bind("Appearance", "Fog", 0.53f, 0f, 1f, "Mist that builds up on the visor. 0 = none.");
            Condensacion = Bind("Appearance", "Condensation", 0.69f, 0f, 1f, "Tiny droplets that build up on the visor. 0 = none.");
            Aliento = Bind("Appearance", "Breath fog", 0.69f, 0f, 1f, "Your breath fogs the lower part of the visor while it is wet. 0 = none.");
            Dibujo = Config.Bind("Appearance", "Drawing method", Dibujos.Automatic,
                "Automatic checks which one works on your system. Mesh looks better; Images is the fallback.");
            Reaccion = Bind("Movement", "Camera reaction", 0.12f, 0f, 1f,
                "How much the drops react when you move. 0 = they ignore it.");
            Temblor = Bind("Movement", "Wipe shake", 0.6f, 0f, 3f, "Camera shake while wiping. 0 = none.");

            QuitarGotasTarkov = Config.Bind("General", "Disable vanilla Tarkov drops", true,
                "Hides the game's own screen drops while your eyes are covered. Without eye protection they always show.");
            SecarSolo = Config.Bind("General", "Dry without wiping", false,
                "If enabled, the water goes away by itself under a roof or when the rain stops.");
            DetectarTecho = Config.Bind("General", "Stay dry under a roof", true, "The visor does not get wet while you are under cover.");
            ForzarLluvia = Config.Bind("DEBUG", "Force rain", false,
                "Always wets the visor, even under a roof. In raid you still need a visor, mask or glasses on. It also works in the menu and hideout.");
            LluviaReal = Config.Bind("DEBUG", "Real rain in raid", false,
                "Makes it actually rain in the raid. Useful to test roofs.");
            Diagnostico = Config.Bind("DEBUG", "Debug window", false,
                "Shows a window with what the mod detects and writes it to LogOutput.log.");

            ClassInjector.RegisterTypeInIl2Cpp<RainRunner>();
            ClassInjector.RegisterTypeInIl2Cpp<StatusPanel>();
            AddComponent<RainRunner>();
            AddComponent<StatusPanel>();

            try
            {
                EnableArm();
                Status.Arm = "ready";
            }
            catch (Exception e)
            {
                // Sin el brazo, el resto del mod sigue funcionando
                Status.Arm = "not available";
                Status.Error("hand", e);
            }
            try { EnableShake(); }
            catch (Exception e) { Status.Error("shake", e); }

            Status.Vanilla = "ready to block";
            if (!TryVanilla(EnableNewVanilla) & !TryVanilla(EnableOldVanilla)) Status.Vanilla = "could not be disabled";
            Log.LogInfo(Name + " " + Version + " loaded");
        }

        private static void EnableArm() => new WipeArmPatch().Enable();
        private static void EnableShake() => new ShakePatch().Enable();
        private static void EnableNewVanilla() => new VanillaDropsPatch().Enable();
        private static void EnableOldVanilla() => new OldVanillaDropsPatch().Enable();

        private static bool TryVanilla(Action enable)
        {
            try
            {
                enable();
                return true;
            }
            catch (Exception e)
            {
                Status.Error("Tarkov drops", e);
                return false;
            }
        }

        private ConfigEntry<float> Bind(string section, string key, float value, float min, float max, string text)
        {
            return Config.Bind(section, key, value,
                new ConfigDescription(text, new AcceptableValueRange<float>(min, max)));
        }
    }
}
