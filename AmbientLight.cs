using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace LluviaEnPantalla
{
    // Mide de qué color es la luz del entorno para teñir el vaho y las gotas, y qué parte de la pantalla se ve. Reduce cada fotograma a unos pocos
    // píxeles, los lee y se queda con un solo color. En pantalla nunca se dibuja una copia de la imagen.
    internal class AmbientLight
    {
        // Un único color, que cambia poco a poco
        public Texture2D Color { get; private set; }
        public string Report { get; private set; } = "checking";

        // Tarkov compone la imagen con varias cámaras, así que se prueban varios puntos de captura hasta dar con uno válido:
        // 0 = la última cámara que pinta en pantalla, 1 = la del jugador al terminar, 2 = la del jugador tras los efectos
        private const int Points = 3;
        private const int ProbeW = VisionMask.W, ProbeH = VisionMask.H;
        private const float Fixed = 105f;       // gris para cuando no se puede medir

        private readonly List<RenderTexture> _steps = new List<RenderTexture>();
        private readonly byte[] _bytes = new byte[ProbeW * ProbeH * 4];
        private readonly Il2CppStructArray<Color32> _pixel = new Il2CppStructArray<Color32>(1);
        private RenderTexture _probe;
        private Texture2D _readable;
        private CommandBuffer _buffer;
        private Camera _camera, _player;
        private CameraEvent _event;
        private bool _measured, _dead;
        private Texture2D _column;
        private float _nextRead, _nextCompare;
        private int _compares;
        private static AmbientLight _active;
        private int _blackReads, _point, _attachedPoint, _width, _height;
        private float _r = Fixed, _g = Fixed, _b = Fixed, _toR = Fixed, _toG = Fixed, _toB = Fixed;

        public void Update(Camera player)
        {
            if (Color == null)
            {
                Color = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                Color.hideFlags = HideFlags.DontUnloadUnusedAsset;
                Paint();
            }
            _active = this;
            VisionMask.Tick(Time.unscaledTime);
            if (_dead) return;
            if (player == null)
            {
                Detach();
                return;
            }

            Attach(player);
            Read();

            // Cambios suaves: ni un fogonazo ni un giro rápido hacen parpadear el vaho
            float ease = 1f - MathF.Exp(-Time.unscaledDeltaTime * 1.5f);
            float dr = (_toR - _r) * ease, dg = (_toG - _g) * ease, db = (_toB - _b) * ease;
            if (Math.Abs(dr) + Math.Abs(dg) + Math.Abs(db) < 0.01f) return;
            _r += dr;
            _g += dg;
            _b += db;
            Paint();
        }

        private void Paint()
        {
            _pixel[0] = new Color32 { r = (byte)_r, g = (byte)_g, b = (byte)_b, a = 255 };
            Color.SetPixels32(_pixel);
            Color.Apply(false);
        }

        private void Attach(Camera player)
        {
            int width = Screen.width, height = Screen.height;
            if (_camera != null && _player == player && _attachedPoint == _point
                && _width == width && _height == height) return;

            var camera = _point == 0 ? LastCamera(player) : player;
            var moment = _point == 2 ? CameraEvent.AfterImageEffects : CameraEvent.AfterEverything;
            var source = _point == 2 ? BuiltinRenderTextureType.CurrentActive : BuiltinRenderTextureType.CameraTarget;
            Detach();
            _width = width;
            _height = height;

            // Cada paso mide la mitad que el anterior, para que cuenten todos los píxeles
            _buffer = new CommandBuffer();
            _buffer.name = "LluviaEnPantalla";
            var from = new RenderTargetIdentifier(source);
            for (int w = width / 2, h = height / 2; w > ProbeW && h > ProbeH; w /= 2, h /= 2)
            {
                var step = Create(w, h, RenderTextureFormat.RGB111110Float);
                var to = new RenderTargetIdentifier(step);
                _buffer.Blit(from, to);
                _steps.Add(step);
                from = to;
            }
            _probe = Create(ProbeW, ProbeH, RenderTextureFormat.ARGB32);
            _buffer.Blit(from, new RenderTargetIdentifier(_probe));

            camera.AddCommandBuffer(moment, _buffer);
            _camera = camera;
            _player = player;
            _attachedPoint = _point;
            _event = moment;
            _nextRead = Time.unscaledTime + 0.3f;
            _blackReads = 0;
        }

        // Leer la gráfica la obliga a esperar un instante, así que se hace muy de vez en cuando.
        // (AsyncGPUReadback no esperaría, pero el juego no lo usa y puede faltar en su versión de Unity.)
        private void Read()
        {
            float now = Time.unscaledTime;
            if (now < _nextRead) return;
            _nextRead = now + (_measured && !VisionMask.Learning ? 2f : 0.3f);
            ReadProbe();
            Measure();
            VisionMask.Add(_bytes, now);
        }

        private void ReadProbe()
        {

            if (_readable == null)
            {
                _readable = new Texture2D(ProbeW, ProbeH, TextureFormat.RGBA32, false);
                _readable.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            var previous = RenderTexture.active;
            RenderTexture.active = _probe;
            try { _readable.ReadPixels(new Rect(0f, 0f, ProbeW, ProbeH), 0, 0); }
            finally { RenderTexture.active = previous; }
            Span<Color32> pixels = _readable.GetPixels32().AsSpan();
            for (int i = 0; i < pixels.Length && i * 4 < _bytes.Length; i++)
            {
                var p = pixels[i];
                _bytes[i * 4] = p.r;
                _bytes[i * 4 + 1] = p.g;
                _bytes[i * 4 + 2] = p.b;
            }
        }

        // Desde OnGUI, en el repintado: averigua si la copia está del revés comparando unas columnas con la pantalla
        public static void CompareWithScreen()
        {
            if (VisionMask.FlipKnown || !VisionMask.Active || _active == null) return;
            try { _active.CompareNow(); }
            catch (Exception e)
            {
                _active._compares = int.MaxValue;
                Status.Error("screen comparison", e);
            }
        }

        private void CompareNow()
        {
            float now = Time.unscaledTime;
            if (!_measured || _probe == null || _compares >= 40 || now < _nextCompare) return;
            _nextCompare = now + 0.7f;
            _compares++;

            ReadProbe();
            const int columns = 5;
            int height = Screen.height;
            var copy = new float[columns * ProbeH];
            var screen = new float[columns * ProbeH];
            if (_column == null || _column.height != height)
            {
                if (_column != null) UnityEngine.Object.Destroy(_column);
                _column = new Texture2D(1, height, TextureFormat.RGBA32, false);
                _column.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            for (int c = 0; c < columns; c++)
            {
                float u = 0.3f + 0.1f * c;
                int from = (int)(u * ProbeW);
                _column.ReadPixels(new Rect((int)(u * Screen.width), 0f, 1f, height), 0, 0);
                Span<Color32> pixels = _column.GetPixels32().AsSpan();
                for (int y = 0; y < ProbeH; y++)
                {
                    int at = (y * ProbeW + from) * 4;
                    copy[c * ProbeH + y] = _bytes[at] + _bytes[at + 1] + _bytes[at + 2];
                    int start = y * height / ProbeH, end = Math.Max((y + 1) * height / ProbeH, start + 1);
                    float sum = 0f;
                    for (int i = start; i < end; i++) sum += pixels[i].r + pixels[i].g + pixels[i].b;
                    screen[c * ProbeH + y] = sum / (end - start);
                }
            }
            VisionMask.Compare(copy, screen, columns);
        }

        // Si la medida sale negra prueba el siguiente punto, y si no queda ninguno usa un gris fijo
        private void Measure()
        {
            if (LightMeter.Measure(_bytes, out _toR, out _toG, out _toB))
            {
                if (!_measured)
                {
                    _measured = true;
                    _r = _toR;
                    _g = _toG;
                    _b = _toB;
                    Paint();
                }
                _blackReads = 0;
                Report = "active (source " + (_point + 1) + ", " + (int)_toR + "/" + (int)_toG + "/" + (int)_toB + ")";
                return;
            }
            // Una vez ha funcionado, el negro es negro de verdad: una pantalla fundida o noche cerrada
            if (_measured || ++_blackReads < 4) return;
            if (_point + 1 < Points)
            {
                _point++;    // Attach lo aplica en el siguiente fotograma
                return;
            }
            _dead = true;
            _r = _g = _b = Fixed;
            Paint();
            Report = "capture is black, using a fixed light";
            Detach();
        }

        private static Camera LastCamera(Camera player)
        {
            Camera last = player;
            var cameras = new Il2CppReferenceArray<Camera>(Camera.allCamerasCount);
            Camera.GetAllCameras(cameras);
            for (int i = 0; i < cameras.Length; i++)
            {
                var camera = cameras[i];
                if (camera != null && camera.targetTexture == null && camera.depth > last.depth) last = camera;
            }
            return last;
        }

        public void Detach()
        {
            if (_buffer != null)
            {
                if (_camera != null) _camera.RemoveCommandBuffer(_event, _buffer);
                _buffer.Release();
                _buffer = null;
            }
            _camera = null;
            Free(_probe);
            _probe = null;
            foreach (var step in _steps) Free(step);
            _steps.Clear();
        }

        public void Destroy()
        {
            Detach();
            if (Color != null) UnityEngine.Object.Destroy(Color);
            if (_readable != null) UnityEngine.Object.Destroy(_readable);
            if (_column != null) UnityEngine.Object.Destroy(_column);
            Color = _readable = _column = null;
            if (_active == this) _active = null;
        }

        private static RenderTexture Create(int width, int height, RenderTextureFormat format)
        {
            var texture = new RenderTexture(Mathf.Max(width, 1), Mathf.Max(height, 1), 0, format);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            texture.Create();
            return texture;
        }

        private static void Free(RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
    }
}
