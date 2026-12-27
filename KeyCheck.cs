using System;
using Comfort.Common;
using EFT.Settings;
using UnityEngine;

namespace LluviaEnPantalla
{
    // Mira en los controles del jugador si la tecla de limpiar ya hace otra cosa en Tarkov
    internal static class KeyCheck
    {
        private static KeyCode _checked = KeyCode.None;
        private static bool _wasInRaid;

        // Se comprueba al empezar cada raid y al cambiar la tecla
        public static void Update(bool inRaid)
        {
            var key = Plugin.TeclaLimpiar.Value;
            bool entered = inRaid && !_wasInRaid;
            _wasInRaid = inRaid;
            if (!inRaid || !entered && key == _checked) return;
            _checked = key;
            try
            {
                string used = FindUses(key);
                Status.Key = key + (used == "" ? ", free" : ", also used by Tarkov for: " + used);
                if (used != "") Plugin.Logger.LogWarning("Wipe key " + Status.Key);
            }
            catch (Exception e)
            {
                Status.Key = key + ", cannot check Tarkov's controls";
                Status.Error("key check", e);
            }
        }

        private static string FindUses(KeyCode key)
        {
            if (key == KeyCode.None) return "";
            var groups = Singleton<SettingsManager>.Instance.Control.Settings.UserKeyBindings.Value;
            string used = "";
            for (int i = 0; i < groups.Count; i++)
            {
                var variants = groups[i].variants;
                for (int j = 0; variants != null && j < variants.Count; j++)
                {
                    var keys = variants[j].keyCode;
                    if (keys == null || !keys.Contains(key)) continue;
                    used += (used == "" ? "" : ", ") + groups[i].keyName;
                    break;
                }
            }
            return used;
        }
    }
}
