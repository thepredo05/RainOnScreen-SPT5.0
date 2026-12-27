using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace LluviaEnPantalla
{
    // Una malla propia dentro de un Canvas. Los arrays se reutilizan en cada fotograma.
    internal class MeshLayer
    {
        public readonly RawImage Image;
        public readonly Il2CppStructArray<Vector3> Positions;
        public readonly Il2CppStructArray<Vector2> Uvs;
        public readonly Il2CppStructArray<Color32> Colors;

        private readonly Mesh _mesh;
        private readonly CanvasRenderer _renderer;

        public MeshLayer(Transform canvas, string name, int verts, int[] triangles)
        {
            // RawImage se encarga del material y la textura. Mide 0x0: la malla que se ve es la nuestra.
            Image = CreateImage(canvas, name);
            _renderer = Image.canvasRenderer;
            Positions = new Il2CppStructArray<Vector3>(verts);
            Uvs = new Il2CppStructArray<Vector2>(verts);
            Colors = new Il2CppStructArray<Color32>(verts);
            _mesh = new Mesh();
            _mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _mesh.vertices = Positions;
            _mesh.uv = Uvs;
            _mesh.colors32 = Colors;
            _mesh.triangles = triangles;
        }

        public void Upload()
        {
            _mesh.vertices = Positions;
            _mesh.uv = Uvs;
            _mesh.colors32 = Colors;
            // Imprescindible: Unity solo calcula los límites al asignar los triángulos, y en ese momento la
            // malla estaba vacía. Con límites de tamaño cero el Canvas da la malla por invisible.
            _mesh.RecalculateBounds();
            _renderer.SetMesh(_mesh);
        }

        public void Destroy()
        {
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
        }

        public static RawImage CreateImage(Transform canvas, string name)
        {
            var go = new GameObject(name);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(canvas, false);
            var zero = new Vector2 { x = 0f, y = 0f };
            rect.anchorMin = zero;
            rect.anchorMax = zero;
            rect.pivot = zero;
            rect.anchoredPosition = zero;
            rect.sizeDelta = zero;
            var image = go.AddComponent<RawImage>();
            image.raycastTarget = false;
            return image;
        }

        public static Canvas CreateCanvas(string name, int order)
        {
            var root = new GameObject(name);
            UnityEngine.Object.DontDestroyOnLoad(root);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            return canvas;
        }
    }

    internal interface IGlassView
    {
        void Show(GlassSim sim);
        void Draw(Camera camera, float time, int order);
        void Hide();
        void Destroy();
    }
}
