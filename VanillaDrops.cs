using System;
using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using NewPlacer = RenderStackStructure.ImageEffects.RainScreenDropsStructure.RainScreenDropsPlacer;
using OldPlacer = RainScreenDropsPlacer;

namespace LluviaEnPantalla
{
    // Tarkov trae sus propias gotas en pantalla. Se le impide crear gotas nuevas y se deja intacto
    // el resto de su cadena de efectos, para no estropear la imagen. Hay dos versiones en el juego.
    internal class VanillaDropsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(NewPlacer), "SpawnDrop");

        [PatchPrefix]
        private static bool Prefix() => VanillaDrops.Allowed();
    }

    internal class OldVanillaDropsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(OldPlacer), "SpawnDrop");

        [PatchPrefix]
        private static bool Prefix() => VanillaDrops.Allowed();
    }

    internal static class VanillaDrops
    {
        private static int _blocked;

        public static bool Allowed()
        {
            // Sin nada delante de los ojos, la lluvia es la de Tarkov
            if (!Plugin.QuitarGotasTarkov.Value || !EyeCover.Covered)
            {
                Status.Vanilla = EyeCover.Covered ? "enabled" : "enabled, eyes not covered";
                return true;
            }
            _blocked++;
            Status.Vanilla = "disabled (" + _blocked + " blocked)";
            return false;
        }
    }
}
