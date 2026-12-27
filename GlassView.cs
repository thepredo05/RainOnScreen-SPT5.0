using System;
using UnityEngine;

namespace LluviaEnPantalla
{
    // Dibuja la simulación en un Canvas por debajo del HUD: vaho, condensación y gotas, en ese orden.
    internal class GlassView : IGlassView
    {
        private GlassSim _sim;
        private readonly AmbientLight _light = new AmbientLight();
        private readonly GlassMesh.Vert[] _dropVerts = new GlassMesh.Vert[GlassMesh.DropVerts];
        private readonly GlassMesh.Vert[] _beadVerts = new GlassMesh.Vert[GlassMesh.BeadVerts];
        private readonly int _maxDrops, _maxBeads;
        private GameObject _root;
        private MeshLayer _fog, _beads, _drops;
        private int _lastDrops, _lastBeads;
        private bool _textured, _lightFailed;
        private Canvas _canvas;
        private Vector2 _shake;
        private int _order;
        private float _width, _height, _opacity, _soft = -1f;

        public GlassView(GlassSim sim)
        {
            _sim = sim;
            _maxDrops = sim.MaxDrops;
            _maxBeads = sim.MaxBeads;
        }

        // Cambia de cristal: cada visor, máscara o gafas guarda su propia agua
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

            if (!_lightFailed)
            {
                try { _light.Update(camera); }
                catch (Exception e)
                {
                    // Se queda con el último color medido
                    _lightFailed = true;
                    Status.Error("ambient light", e);
                }
            }
            Status.Light = _lightFailed ? "failed, using a fixed light" : _light.Report;

            bool resized = _width != Screen.width || _height != Screen.height;
            bool changed = !_textured || resized;
            _width = Screen.width;
            _height = Screen.height;

            if (changed)
            {
                _textured = true;
                _sim.BeadsDirty = true;
                Texture light = _light.Color;
                _fog.Image.texture = light;
                _beads.Image.texture = light;
                _drops.Image.texture = light;
                PlaceFog();
            }

            if (_opacity != Plugin.Opacidad.Value || _soft != Plugin.Suavidad.Value)
            {
                _soft = Plugin.Suavidad.Value;
                _opacity = Plugin.Opacidad.Value;
                _sim.BeadsDirty = true;
            }

            // El agua también vibra cuando la mano frota el visor
            var shake = Shake.Glass();
            shake.x *= _height;
            shake.y *= _height;
            if (shake.x != _shake.x || shake.y != _shake.y)
            {
                _shake = shake;
                foreach (var layer in new[] { _fog, _beads, _drops }) layer.Image.rectTransform.anchoredPosition = shake;
            }

            DrawFog();
            if (_sim.BeadsDirty) DrawBeads();
            DrawDrops(time);
        }

        public void Hide()
        {
            _light.Detach();
            _textured = false;
            if (_root != null && _root.activeSelf) _root.SetActive(false);
        }

        public void Destroy()
        {
            _light.Destroy();
            if (_root == null) return;
            foreach (var layer in new[] { _fog, _beads, _drops })
                layer?.Destroy();
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        // Un velo liso con la luz media de la escena
        private void DrawFog()
        {
            const int w = GlassSim.FogW, h = GlassSim.FogH;
            Span<Color32> colors = _fog.Colors.AsSpan();
            for (int i = 0; i < w * h; i++)
                colors[i] = new Color32 { r = 255, g = 255, b = 255, a = (byte)(GlassMesh.FogMilk(_sim.Veil[i]) * 255f * VisionMask.Sample(i % w / (w - 1f), i / w / (h - 1f))) };
            _fog.Upload();
        }

        private void PlaceFog()
        {
            const int w = GlassSim.FogW, h = GlassSim.FogH;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                _fog.Positions[y * w + x] = new Vector3 { x = x / (w - 1f) * _width, y = y / (h - 1f) * _height, z = 0f };
        }

        private void DrawDrops(float time)
        {
            int count = Math.Min(_sim.Drops.Count, _maxDrops);
            // Acceso directo a la memoria: con tantas gotas, ir elemento a elemento es lento en IL2CPP
            Span<Vector3> positions = _drops.Positions.AsSpan();
            Span<Color32> colors = _drops.Colors.AsSpan();
            for (int i = 0; i < count; i++)
            {
                GlassMesh.WriteDrop(_dropVerts, _sim.Drops[i], _sim.Aspect, time, _soft);
                int at = i * GlassMesh.DropVerts;
                Copy(_dropVerts, positions.Slice(at), colors.Slice(at));
            }
            Finish(_drops, count, ref _lastDrops, GlassMesh.DropVerts);
        }

        private void DrawBeads()
        {
            _sim.BeadsDirty = false;
            int count = Math.Min(_sim.Beads.Count, _maxBeads);
            // Acceso directo a la memoria: con tantas gotas, ir elemento a elemento es lento en IL2CPP
            Span<Vector3> positions = _beads.Positions.AsSpan();
            Span<Color32> colors = _beads.Colors.AsSpan();
            for (int i = 0; i < count; i++)
            {
                GlassMesh.WriteBead(_beadVerts, _sim.Beads[i], _sim.Aspect, _soft);
                int at = i * GlassMesh.BeadVerts;
                Copy(_beadVerts, positions.Slice(at), colors.Slice(at));
            }
            Finish(_beads, count, ref _lastBeads, GlassMesh.BeadVerts);
        }

        private void Copy(GlassMesh.Vert[] from, Span<Vector3> positions, Span<Color32> colors)
        {
            bool limited = VisionMask.Active;     // en la zona negra del visor no hay gotas
            for (int i = 0; i < from.Length; i++)
            {
                ref var v = ref from[i];
                positions[i] = new Vector3 { x = v.X * _width, y = v.Y * _height, z = 0f };
                colors[i] = new Color32 { r = v.R, g = v.G, b = v.B, a = (byte)(v.A * _opacity * (limited ? VisionMask.Sample(v.X, v.Y) : 1f)) };
            }
        }

        // Los huecos que se han quedado sin gota se reducen a un punto y no se ven
        private static void Finish(MeshLayer layer, int count, ref int last, int vertsEach)
        {
            for (int i = count * vertsEach; i < last * vertsEach; i++)
                layer.Positions[i] = new Vector3 { x = 0f, y = 0f, z = 0f };
            last = count;
            layer.Upload();
        }

        private void Build(int order)
        {
            _canvas = MeshLayer.CreateCanvas("LluviaEnPantalla", order);
            _order = order;
            _root = _canvas.gameObject;

            const int w = GlassSim.FogW, h = GlassSim.FogH;
            var grid = new int[(w - 1) * (h - 1) * 6];
            int n = 0;
            for (int y = 0; y < h - 1; y++)
            for (int x = 0; x < w - 1; x++)
            {
                int a = y * w + x;
                grid[n++] = a; grid[n++] = a + w; grid[n++] = a + w + 1;
                grid[n++] = a; grid[n++] = a + w + 1; grid[n++] = a + 1;
            }

            _fog = new MeshLayer(_root.transform, "Vaho", w * h, grid);
            _beads = new MeshLayer(_root.transform, "Condensacion", _maxBeads * GlassMesh.BeadVerts, GlassMesh.BeadTriangles(_maxBeads));
            _drops = new MeshLayer(_root.transform, "Gotas", _maxDrops * GlassMesh.DropVerts, GlassMesh.DropTriangles(_maxDrops));
            _lastDrops = _lastBeads = 0;
            _textured = false;
        }
    }
}
