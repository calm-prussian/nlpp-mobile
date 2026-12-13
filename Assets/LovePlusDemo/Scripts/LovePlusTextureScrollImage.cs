using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Repeats translated BCLAN UVs inside the original/HD sprite bounds.
    /// Splitting at wrap seams avoids changing a shared texture's sampler or
    /// interpolating backwards across a seam. Unanimated images keep their mesh.</summary>
    public sealed class LovePlusTextureScrollImage : LovePlusHighDefinitionUiImage
    {
        private Vector2 textureOffset;
        private readonly UIVertex[] source = new UIVertex[4];
        private readonly List<float> xs = new List<float>();
        private readonly List<float> ys = new List<float>();
        private Rect nativeUv = new Rect(0, 0, 1, 1);
        public Rect NativeUv
        {
            get => nativeUv;
            set { if (nativeUv == value) return; nativeUv = value; SetVerticesDirty(); }
        }

        public Vector2 TextureOffset
        {
            get => textureOffset;
            set
            {
                if (textureOffset == value) return;
                textureOffset = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            if (mesh.currentVertCount != 4 || type != Type.Simple) return;
            var offset = new Vector2(Mathf.Repeat(textureOffset.x, 1), Mathf.Repeat(textureOffset.y, 1));
            if (offset == Vector2.zero && nativeUv == new Rect(0, 0, 1, 1)) return;
            for (var index = 0; index < 4; index++) mesh.PopulateUIVertex(ref source[index], index);
            var columns = Cuts(xs, nativeUv.x + offset.x, nativeUv.width);
            var rows = Cuts(ys, nativeUv.y + offset.y, nativeUv.height);
            mesh.Clear();
            for (var y = 0; y < rows; y++)
            for (var x = 0; x < columns; x++)
            {
                var tile = new Vector2(Mathf.Floor(nativeUv.x + (xs[x] + xs[x + 1]) / 2 * nativeUv.width + offset.x),
                    Mathf.Floor(nativeUv.y + (ys[y] + ys[y + 1]) / 2 * nativeUv.height + offset.y));
                var start = mesh.currentVertCount;
                Add(mesh, xs[x], ys[y], offset - tile);
                Add(mesh, xs[x], ys[y + 1], offset - tile);
                Add(mesh, xs[x + 1], ys[y + 1], offset - tile);
                Add(mesh, xs[x + 1], ys[y], offset - tile);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start + 2, start + 3, start);
            }
        }

        private static int Cuts(List<float> values, float start, float span)
        {
            values.Clear(); values.Add(0);
            if (Mathf.Abs(span) > .00001f)
            {
                var min = Mathf.Min(start, start + span);
                var max = Mathf.Max(start, start + span);
                for (var boundary = Mathf.FloorToInt(min) + 1; boundary < max; boundary++)
                {
                    var position = (boundary - start) / span;
                    if (position > .00001f && position < .99999f) values.Add(position);
                }
            }
            values.Add(1); values.Sort();
            return values.Count - 1;
        }

        private void Add(VertexHelper mesh, float x, float y, Vector2 offset)
        {
            var vertex = source[0];
            vertex.position = Vector3.Lerp(Vector3.Lerp(source[0].position, source[3].position, x),
                Vector3.Lerp(source[1].position, source[2].position, x), y);
            vertex.color = Color.Lerp(Color.Lerp(source[0].color, source[3].color, x),
                Color.Lerp(source[1].color, source[2].color, x), y);
            var u = nativeUv.x + x * nativeUv.width + offset.x;
            var v = nativeUv.y + y * nativeUv.height + offset.y;
            vertex.uv0 = Vector4.Lerp(Vector4.Lerp(source[0].uv0, source[3].uv0, u),
                Vector4.Lerp(source[1].uv0, source[2].uv0, u), v);
            mesh.AddVert(vertex);
        }
    }
}
