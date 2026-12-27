using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace LluviaEnPantalla
{
    // Dibujo de reserva: una imagen por gota, como en la 0.1.0. Más sencillo, pero funciona en cualquier caso.
    internal class ClassicView : IGlassView
    {
        private const int MaxBeads = 300;

        private class Sprite
        {
            public RawImage Image;
            public Transform Place;
            public int Shape = -1;
            public bool Visible;
        }

        private GlassSim _sim;
        private readonly List<Sprite> _drops = new List<Sprite>();
        private readonly List<Sprite> _beads = new List<Sprite>();
        private Texture2D[] _shapes;
        private Texture2D _fogTexture;
        private Il2CppStructArray<Color32> _fogPixels;
        private RawImage _fog;
        private Canvas _canvas;
        private GameObject _root;
        private int _order;
        private float _opacity = -1f;

        public ClassicView(GlassSim sim) => _sim = sim;

        public void Show(GlassSim sim)
        {
            _sim = sim;
            _sim.BeadsDirty = true;
        }

        public void Draw(Camera camera, float time, int order)
        {
            if (_root == null) Build(order);
            if (!_root.activeSelf) _root.SetActive(true);
            if (order != _order) _canvas.sortingOrder = _order = order;
            Status.Light = "not used by this drawing method";

            float height = Screen.height;
            _fog.rectTransform.sizeDelta = new Vector2 { x = Screen.width, y = height };
            for (int i = 0; i < _sim.Fog.Length; i++)
                _fogPixels[i] = new Color32 { r = 95, g = 97, b = 100, a = (byte)(GlassMesh.FogMilk(_sim.Veil[i]) * 255f
                    * VisionMask.Sample((i % GlassSim.FogW + 0.5f) / GlassSim.FogW, (i / GlassSim.FogW + 0.5f) / GlassSim.FogH)) };
            _fogTexture.SetPixels32(_fogPixels);
            _fogTexture.Apply(false);

            // Este dibujo no mide la luz, así que la zona visible es aproximada
            VisionMask.Tick(Time.unscaledTime);
            if (_opacity != Plugin.Opacidad.Value)
            {
                _opacity = Plugin.Opacidad.Value;
                var tint = new Color { r = 1f, g = 1f, b = 1f, a = _opacity };
                foreach (var s in _drops) s.Image.color = tint;
                foreach (var s in _beads) s.Image.color = tint;
            }

            for (int i = 0; i < _drops.Count; i++)
            {
                if (i >= _sim.Drops.Count) { Put(_drops[i], 0f, 0f, 0f, 0f); continue; }
                var d = _sim.Drops[i];
                float r = d.R, y = d.Y;
                if (d.Age < GlassSim.ApproachTime)
                {
                    float k = d.Age / GlassSim.ApproachTime;
                    r *= 2.6f - 1.6f * k;
                    y += (1f - k) * 0.09f;
                }
                int shape = d.Seed & 3;
                if (_drops[i].Shape != shape)
                {
                    _drops[i].Shape = shape;
                    _drops[i].Image.texture = _shapes[shape];
                }
                float shake = d.Wobble * 0.22f * MathF.Sin(time * 38f + d.Seed);
                Put(_drops[i], d.X * height, y * height, r * height * (1f + shake) * (1f - 0.18f * d.Stretch),
                    r * height * (1f - shake) * (1f + 0.55f * d.Stretch));
            }

            if (!_sim.BeadsDirty) return;
            _sim.BeadsDirty = false;
            for (int i = 0; i < _beads.Count; i++)
            {
                if (i >= _sim.Beads.Count) { Put(_beads[i], 0f, 0f, 0f, 0f); continue; }
                var b = _sim.Beads[i];
                Put(_beads[i], b.X * height, b.Y * height, b.R * height, b.R * height);
            }
        }

        // Las imágenes miden 2x2 y se colocan por escala, que no obliga a rehacerlas
        private static void Put(Sprite s, float x, float y, float rx, float ry)
        {
            bool visible = rx > 0f && VisionMask.Sample(x / Screen.width, y / Screen.height) > 0.5f;
            if (!visible) rx = ry = 0f;
            if (!visible && !s.Visible) return;
            s.Visible = visible;
            if (visible) s.Place.localPosition = new Vector3 { x = x - Screen.width * 0.5f, y = y - Screen.height * 0.5f, z = 0f };
            s.Place.localScale = new Vector3 { x = rx, y = ry, z = 1f };
        }

        public void Hide()
        {
            if (_root != null && _root.activeSelf) _root.SetActive(false);
        }

        public void Destroy()
        {
            if (_root == null) return;
            UnityEngine.Object.Destroy(_root);
            UnityEngine.Object.Destroy(_fogTexture);
            foreach (var shape in _shapes) UnityEngine.Object.Destroy(shape);
            _root = null;
        }

        private void Build(int order)
        {
            _canvas = MeshLayer.CreateCanvas("LluviaEnPantalla", order);
            _order = order;
            _root = _canvas.gameObject;
            _drops.Clear();
            _beads.Clear();
            _opacity = -1f;

            _shapes = new Texture2D[4];
            for (int i = 0; i < _shapes.Length; i++) _shapes[i] = DropTextures.Create(i + 1);
            _fogTexture = new Texture2D(GlassSim.FogW, GlassSim.FogH, TextureFormat.RGBA32, false);
            _fogTexture.wrapMode = TextureWrapMode.Clamp;
            _fogTexture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _fogPixels = new Il2CppStructArray<Color32>(GlassSim.FogW * GlassSim.FogH);

            _fog = MeshLayer.CreateImage(_root.transform, "Vaho");
            _fog.texture = _fogTexture;
            for (int i = 0; i < MaxBeads; i++) _beads.Add(CreateSprite("Condensacion", i & 3));
            for (int i = 0; i < Math.Min(_sim.MaxDrops, 600); i++) _drops.Add(CreateSprite("Gota", i & 3));
            _sim.BeadsDirty = true;
        }

        private Sprite CreateSprite(string name, int shape)
        {
            var image = MeshLayer.CreateImage(_root.transform, name);
            image.texture = _shapes[shape];
            image.rectTransform.pivot = new Vector2 { x = 0.5f, y = 0.5f };
            image.rectTransform.sizeDelta = new Vector2 { x = 2f, y = 2f };
            var place = image.transform;
            place.localScale = new Vector3 { x = 0f, y = 0f, z = 1f };
            return new Sprite { Image = image, Place = place, Shape = shape };
        }
    }
}
