using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using RootMotion.FinalIK;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace LluviaEnPantalla
{
    // El gesto de limpiar: la mano sube, cruza la cara de izquierda a derecha y vuelve al arma.
    internal static class WipeArm
    {
        public static Camera View;
        public static IntPtr LocalPlayer;   // lo rellena RainSensor

        private static IntPtr _owner;
        private static Transform _upper, _fore, _palm;
        private static readonly List<Transform[]> _fingers = new List<Transform[]>();
        private static Vector3 _localFingers, _localNormal;
        private static bool _hasAxes, _failed;

        // Se ejecuta justo después de que el juego coloque los brazos
        public static void Pose(Player player)
        {
            if (_failed || !Plugin.AnimarMano.Value) return;
            var camera = View;
            if (camera == null) return;

            if (_owner != player.Pointer || _upper == null || _fore == null || _palm == null)
            {
                FindArm(player);
                _owner = player.Pointer;
            }

            float time = WipeClock.Time, lowering = time - WipeClock.Raise - WipeClock.Sweep;
            float weight = lowering > 0f ? 1f - WipeClock.Smooth(lowering / WipeClock.Lower)
                : WipeClock.Smooth(time / WipeClock.Raise);
            float sweep = WipeClock.Progress;

            var view = camera.transform;
            Vector3 right = view.right, up = view.up, forward = view.forward;

            // Pasada firme: entra alta por la izquierda, aprieta contra el visor y sale baja por la derecha
            float press = MathF.Sin(sweep * MathF.PI);
            float x = -0.27f + 0.54f * sweep;
            float y = Plugin.ManoAltura.Value + 0.05f - 0.10f * sweep + 0.025f * press;
            float z = Plugin.ManoDistancia.Value + 0.025f - 0.035f * press;
            Vector3 goal = view.position + right * x + up * y + forward * z;
            Vector3 target = Vector3.Lerp(_palm.position, goal, weight);
            Quaternion gripped = _palm.rotation;

            // El codo cae hacia abajo y a la izquierda
            Vector3 elbow = right * -0.5f - up;
            Vector3 reach = target - _upper.position;
            IKSolverTrigonometric.Solve(_upper, _fore, _palm, target, Vector3.Cross(elbow, reach), 1f);

            if (_hasAxes)
            {
                // Palma hacia la cara; los dedos apuntan arriba a la derecha y giran con el barrido
                float lean = 0.45f + 0.55f * sweep;
                Vector3 fingers = (right * lean + up * (1.05f - 0.6f * sweep)).normalized;
                Quaternion local = Quaternion.LookRotation(_localNormal, _localFingers);
                Quaternion wiping = Quaternion.LookRotation(-forward, fingers) * Quaternion.Inverse(local);
                _palm.rotation = Quaternion.Slerp(gripped, wiping, weight);
                Straighten(_palm.rotation * _localFingers, weight * 0.8f);
            }
            else
            {
                _palm.rotation = gripped;
            }

            Status.Arm = "animated, " + _fingers.Count + " fingers" + (_hasAxes ? "" : ", palm not rotated");
        }

        public static void Fail(Exception e)
        {
            _failed = true;
            Status.Arm = "disabled by an error";
            Status.Error("hand", e);
        }

        private static void FindArm(Player player)
        {
            // El primer LimbIK del jugador es el brazo izquierdo
            var solver = player._limbs[0].solver;
            _upper = solver.bone1.transform;
            _fore = solver.bone2.transform;
            _palm = solver.bone3.transform;

            _fingers.Clear();
            Transform index = null, middle = null, pinky = null;
            for (int i = 0; i < _palm.childCount; i++)
            {
                // Base HumanLDigit11, 21, 31, 41, 51: del pulgar al meñique
                var child = _palm.GetChild(i);
                string name = child.name;
                int at = name.IndexOf("LDigit", StringComparison.Ordinal);
                if (at < 0 || at + 6 >= name.Length) continue;
                char digit = name[at + 6];
                if (digit == '2') index = child;
                if (digit == '3') middle = child;
                if (digit == '5') pinky = child;
                if (digit == '1') continue; // el pulgar se queda como está

                var chain = new List<Transform>();
                for (var bone = child; bone != null; bone = bone.childCount > 0 ? bone.GetChild(0) : null) chain.Add(bone);
                _fingers.Add(chain.ToArray());
            }

            _hasAxes = index != null && middle != null && pinky != null;
            if (!_hasAxes)
            {
                Plugin.Logger.LogWarning("Fingers not found: the hand will wipe without rotating the palm");
                return;
            }
            // Los ejes del hueso no son conocidos: se deducen de la posición de los nudillos
            _localFingers = middle.localPosition.normalized;
            Vector3 across = index.localPosition - pinky.localPosition;
            _localNormal = Vector3.Cross(across, _localFingers).normalized;
        }

        private static void Straighten(Vector3 direction, float weight)
        {
            foreach (var chain in _fingers)
            for (int i = 0; i < chain.Length - 1; i++)
            {
                Vector3 bone = chain[i + 1].position - chain[i].position;
                Quaternion turn = Quaternion.FromToRotation(bone, direction);
                chain[i].rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * chain[i].rotation;
            }
        }
    }

    // SPT 5.0 resuelve los brazos en bloque y luego llama a IkApply: es el último momento para moverlos.
    internal class WipeArmPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), "IkApply");

        [PatchPostfix]
        private static void Postfix(Player __instance)
        {
            if (!WipeClock.Active || __instance.Pointer != WipeArm.LocalPlayer) return;
            try { WipeArm.Pose(__instance); }
            catch (Exception e) { WipeArm.Fail(e); }
        }
    }
}
