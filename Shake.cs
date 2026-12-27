using System;
using System.Reflection;
using EFT.CameraControl;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace LluviaEnPantalla
{
    // Pequeña sacudida de la vista mientras la mano frota el visor. No afecta a dónde apuntas.
    internal static class Shake
    {
        private static bool _failed, _applied;
        private static Quaternion _before, _after;

        // Intensidad del roce ahora mismo (0-1)
        private static float Rub()
        {
            if (!WipeClock.Active) return 0f;
            float t = (WipeClock.Time - WipeClock.Raise + 0.05f) / (WipeClock.Sweep + 0.15f);
            return t <= 0f || t >= 1f ? 0f : MathF.Sin(t * MathF.PI);
        }

        // Desplazamiento del agua en alturas de pantalla
        public static Vector2 Glass()
        {
            float k = Rub() * Plugin.Temblor.Value * 0.0035f, t = WipeClock.Time;
            return new Vector2 { x = k * (0.8f + MathF.Sin(t * 47f)), y = k * MathF.Sin(t * 39f + 1f) };
        }

        public static void Apply(PlayerCameraController controller)
        {
            if (_failed) return;
            float k = Rub() * Plugin.Temblor.Value;
            if (k <= 0f && !_applied) return;
            var camera = controller.Camera;
            if (camera == null) return;
            var view = camera.transform;
            var now = view.localRotation;

            // Si el juego no ha recolocado la cámara, se deshace la sacudida anterior para que no se acumule
            if (_applied && Same(now, _after)) now = _before;
            if (k <= 0f)
            {
                view.localRotation = now;
                _applied = false;
                return;
            }

            float t = WipeClock.Time;
            // La cabeza acompaña a la mano, con una vibración fina encima
            float yaw = k * (0.55f * MathF.Sin((WipeClock.Progress - 0.5f) * MathF.PI) + 0.18f * MathF.Sin(t * 43f));
            float roll = k * (-0.75f * WipeClock.Progress + 0.20f * MathF.Sin(t * 37f + 2f));
            float pitch = k * (0.25f + 0.18f * MathF.Sin(t * 51f + 1f));
            _before = now;
            _after = now * Quaternion.Euler(pitch, yaw, roll);
            view.localRotation = _after;
            _applied = true;
        }

        private static bool Same(Quaternion a, Quaternion b) =>
            MathF.Abs(a.x - b.x) + MathF.Abs(a.y - b.y) + MathF.Abs(a.z - b.z) + MathF.Abs(a.w - b.w) < 1e-5f;

        public static void Fail(Exception e)
        {
            _failed = true;
            Status.Error("shake", e);
        }
    }

    internal class ShakePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(PlayerCameraController), "LateUpdate");

        [PatchPostfix]
        private static void Postfix(PlayerCameraController __instance)
        {
            try { Shake.Apply(__instance); }
            catch (Exception e) { Shake.Fail(e); }
        }
    }
}
