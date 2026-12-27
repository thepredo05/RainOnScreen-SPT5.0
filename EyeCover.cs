using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace LluviaEnPantalla
{
    // Sabe si llevas algo delante de los ojos donde pueda caer la lluvia: visor bajado, máscara con lentes o gafas
    internal static class EyeCover
    {
        // Máscaras con lentes o cristal. Los pasamontañas, pañuelos y máscaras con los ojos al aire no cuentan.
        private static readonly HashSet<string> Masks = new HashSet<string>
        {
            "62963c18dbc8ab5f0d382d0b",  // DEATH_KNIGHT_MASK
            "60a7ad3a0c5cb24b0134664a",  // TAGILLAS_WELDING_GORILLA
            "60a7ad2a2198820d95707a2e",  // TAGILLAS_WELDING_UBEY
            "678f84bb9e85556ca60f0362",  // TAGILLAS_WELDING_ZABEY
            "689b880fff8b4adc420f5b56",  // AVON_M53A1_GAS_MASK
            "5b432c305acfc40019478128",  // GP5_GAS_MASK
            "60363c0c92ec1c31037959f5",  // GP7_GAS_MASK
            "6a83168651cfbe231b091a0f",  // MSA_MILLENNIUM_RIOT_CONTROL_GAS_MASK
            "6570aead4d84f81fd002a033",  // DEATH_SHADOW
            "68a9b821cdf661cc5a0626c6",  // DEATH_SHADOW_LIGHTWEIGHT_ARMORED_MASK_GOLD
            "68a9b873a4b28d56c80a1818",  // DEATH_SHADOW_LIGHTWEIGHT_ARMORED_MASK_WHITE
            "68a9b852cdf661cc5a0626c9",  // DEATH_SHADOW_MASK_GRAY
            "62a09e08de7ac81993580532",  // GLORIOUS_E
            "5e54f79686f7744022011103",  // PESTILY_PLAGUE
            "5b432b2f5acfc4771e1c6622",  // SHATTERED
        };

        // Cascos con el visor fijo
        private static readonly HashSet<string> Helmets = new HashSet<string>
        {
            "66bdc28a0b603c26902b2011",  // DEVTAC_RONIN
            "6a8462325494d3719f000824",  // DEVTAC_RONIN_BALLISTIC_HELMET_OLIVE
            "6a84624507f6c3032e00c65d",  // DEVTAC_RONIN_BALLISTIC_HELMET_OLIVE_DRAB
            "6a846223460e01329005b720",  // DEVTAC_RONIN_BALLISTIC_HELMET_PROTOTYPE
            "6a84620eb9a884488e00094c",  // DEVTAC_RONIN_BALLISTIC_HELMET_RAPTOR
            "5b4329f05acfc47a86086aa1",  // DEVTAC_RONIN_RESPIRATOR
            "68a9a85c3e1ee5a70504c12e",  // DEVTAC_RONIN_RESPIRATOR_BEAST
            "68a9a92b838d65bcb3050176",  // DEVTAC_RONIN_RESPIRATOR_ETERNAL_GREEN
            "6a670ae11ab6ac490a0b9a99",  // DEVTAC_RONIN_RESPIRATOR_LABS_SECURITY
        };

        // Son de tipo "máscara de gas", pero solo tapan la boca
        private static readonly HashSet<string> MouthOnly = new HashSet<string>
        {
            "689b404db49f27df1c0873f6",  // GENTEX_OPSCORE_SOTR_RESPIRATOR
            "59e7715586f7742ee5789605",  // RESPIRATOR
        };

        public static bool Covered { get; private set; }
        public static string Key { get; private set; } = "";    // el objeto que se moja

        private static float _next;

        public static void Update(Player player)
        {
            if (player == null)
            {
                Set(null, "", "not in raid");
                _next = 0f;
                return;
            }
            float now = Time.unscaledTime;
            if (now < _next) return;
            _next = now + 0.1f;
            try { Read(player); }
            catch (Exception e)
            {
                Set(null, "", "cannot be read");
                Status.Error("eye protection", e);
            }
        }

        private static void Read(Player player)
        {
            var equipment = player.Equipment;
            var helmet = Worn(equipment, EquipmentSlot.Headwear);
            var face = Worn(equipment, EquipmentSlot.FaceCover);
            var glasses = Worn(equipment, EquipmentSlot.Eyewear);

            var shield = player.FaceShieldObserver?.Component;
            bool shieldDown = shield != null && IsOn(shield.Togglable);
            var faceShield = player.FaceCoverShieldObserver?.Component;
            bool faceShieldDown = faceShield != null && IsOn(faceShield.Togglable);
            var faceMask = player.FaceCoverMaskObserver?.Component;
            var faceView = faceMask == null ? FaceCoverMaskComponent.EFaceCoverMask.None : faceMask.Template.Mask;

            // Todo lo que recorta la visión con una zona negra
            string view = "";
            if (shieldDown && shield.Mask != FaceShieldComponent.EMask.NoMask) view += "helmet " + shield.Mask + " ";
            if (faceShieldDown && faceShield.Mask != FaceShieldComponent.EMask.NoMask) view += "mask " + faceShield.Mask + " ";
            if (faceView != FaceCoverMaskComponent.EFaceCoverMask.None) view += "mask " + faceView + " ";
            var night = player.NightVisionObserver?.Component;
            if (night != null && IsOn(night.Togglable)) view += "night vision " + night.Template.Mask + " ";
            var thermal = player.ThermalVisionObserver?.Component;
            if (thermal != null && IsOn(thermal.Togglable)) view += "thermal ";

            // La lluvia cae en lo que está más por fuera
            if (shieldDown) Set(shield.Item, view, "helmet visor down");
            else if (helmet != null && Helmets.Contains(helmet.StringTemplateId)) Set(helmet, view, "helmet with fixed visor");
            else if (face != null && (faceShieldDown || faceView != FaceCoverMaskComponent.EFaceCoverMask.None || HasLenses(face)))
                Set(face, view, "mask with lenses");
            else if (glasses != null) Set(glasses, view, "glasses");
            else Set(null, "", shield != null ? "no, visor is up" : "no");
        }

        // Las máscaras de gas que añadan otros mods también cuentan
        private static bool HasLenses(Item face)
        {
            string id = face.StringTemplateId;
            if (Masks.Contains(id)) return true;
            if (MouthOnly.Contains(id) || face.TryCast<GasMask>() == null) return false;
            var template = face.Template.TryCast<FaceCoverTemplate>();
            return template == null || !template.IsHalfMask;
        }

        private static Item Worn(InventoryEquipment equipment, EquipmentSlot slot) => equipment?.GetSlot(slot)?.ContainedItem;

        private static bool IsOn(TogglableComponent toggle) => toggle == null || toggle.On;

        private static void Set(Item item, string view, string text)
        {
            Covered = item != null;
            Key = Covered ? item.Id : "";
            VisionMask.SetKind(Covered ? view : "", Time.unscaledTime);
            Status.Eyes = Covered ? "covered, " + text : text;
        }
    }
}
