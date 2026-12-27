using System;
using UnityEngine;
using UnityEngine.UI;

namespace LluviaEnPantalla
{
    // Pinta dos marcas diminutas en las esquinas izquierdas y lee la pantalla para saber si se ven:
    // una magenta con malla propia y otra cian con una imagen normal, como en la 0.1.0.
    internal class SelfTest
    {
        private const int Mark = 8, MaxFrames = 45;

        public bool Done { get; private set; }
        public bool MeshSeen { get; private set; }
        public bool ImageSeen { get; private set; }

        private readonly int _order;
        private Canvas _canvas;
        private MeshLayer _layer;
        private Texture2D _readable;
        private int _frames;

        public SelfTest(int order) => _order = order;

        // Desde Update
        public void Prepare()
        {
            if (Done) return;
            float height = Screen.height;
            if (_canvas == null)
            {
                _canvas = MeshLayer.CreateCanvas("LluviaEnPantalla prueba", _order);
                _layer = new MeshLayer(_canvas.transform, "Malla", 8, new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 });
                _layer.Image.texture = Texture2D.whiteTexture;
                for (int i = 0; i < 2; i++)
                {
                    var image = MeshLayer.CreateImage(_canvas.transform, "Imagen");
                    image.texture = Texture2D.whiteTexture;
                    image.color = new Color { r = 0f, g = 1f, b = 1f, a = 1f };
                    image.rectTransform.sizeDelta = new Vector2 { x = Mark, y = Mark };
                    image.rectTransform.anchoredPosition = new Vector2 { x = Mark, y = i == 0 ? 0f : height - Mark };
                }
            }

            for (int i = 0; i < 8; i++)
            {
                int corner = i % 4;
                float x = corner >= 2 ? Mark : 0f, y = corner == 1 || corner == 2 ? Mark : 0f;
                _layer.Positions[i] = new Vector3 { x = x, y = y + (i < 4 ? 0f : height - Mark), z = 0f };
                _layer.Colors[i] = new Color32 { r = 255, g = 0, b = 255, a = 255 };
            }
            _layer.Upload();
        }

        // Desde OnGUI, cuando la pantalla ya está pintada
        public void Read()
        {
            if (Done || _canvas == null) return;
            if (_readable == null) _readable = new Texture2D(Mark * 2, Mark, TextureFormat.RGBA32, false);
            // Se miran las dos esquinas porque la imagen puede estar del revés
            for (int i = 0; i < 2; i++)
            {
                _readable.ReadPixels(new Rect(0f, i == 0 ? 0f : Screen.height - Mark, Mark * 2, Mark), 0, 0);
                var pixels = _readable.GetPixels32();
                var left = pixels[Mark / 2 * Mark * 2 + Mark / 2];
                var right = pixels[Mark / 2 * Mark * 2 + Mark + Mark / 2];
                MeshSeen |= left.r > 180 && left.g < 80 && left.b > 180;
                ImageSeen |= right.r < 80 && right.g > 180 && right.b > 180;
            }
            if (MeshSeen && ImageSeen || ++_frames >= MaxFrames) Finish();
        }

        public void Finish()
        {
            Done = true;
            if (_canvas == null) return;
            _layer?.Destroy();
            UnityEngine.Object.Destroy(_canvas.gameObject);
            if (_readable != null) UnityEngine.Object.Destroy(_readable);
            _canvas = null;
        }
    }
}
