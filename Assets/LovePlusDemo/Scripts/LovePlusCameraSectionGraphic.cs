using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Resolution-independent redraw of the camera's clipped grid and five blue symbols.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusCameraSectionGraphic : MaskableGraphic
    {
        private int slot = -1;
        public void Configure(int equipmentSlot) { slot = equipmentSlot; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            if (slot < 0)
            {
                var h = rect.height;
                // Original heading has a diagonal right edge; clip each grid cell to the same edge.
                Polygon(mesh, new[] { rect.min, new Vector2(rect.xMin, rect.yMax), rect.max,
                    new Vector2(rect.xMax - h, rect.yMin) }, new Color32(224, 224, 224, 255));
                const float pitch = 3.6f;
                for (var y = rect.yMin + .8f; y < rect.yMax; y += pitch)
                {
                    var top = Mathf.Min(y + 2.1f, rect.yMax);
                    for (var x = rect.xMin + .8f; x < rect.xMax; x += pitch)
                    {
                        var rightBottom = Mathf.Min(x + 2.1f, rect.xMax - (rect.yMax - y));
                        var rightTop = Mathf.Min(x + 2.1f, rect.xMax - (rect.yMax - top));
                        if (rightBottom <= x) continue;
                        Polygon(mesh, new[] { new Vector2(x, y), new Vector2(x, top),
                            new Vector2(rightTop, top), new Vector2(rightBottom, y) }, new Color32(246, 246, 246, 255));
                    }
                }
                return;
            }
            // Icon coordinates are stable in a 20x20 logical square, independent of screen/HD pixel size.
            Vector2 P(float x, float y) => new Vector2(rect.xMin + x * rect.width / 20, rect.yMin + y * rect.height / 20);
            void Box(float x, float y, float w, float h, Color c) => Polygon(mesh,
                new[] { P(x,y), P(x,y+h), P(x+w,y+h), P(x+w,y) }, c);
            void Disk(float x, float y, float r, Color c)
            {
                var first = mesh.currentVertCount; mesh.AddVert(P(x,y), c, Vector2.zero);
                const int segments = 32;
                for (var i = 0; i <= segments; i++)
                { var a = i * Mathf.PI * 2 / segments; mesh.AddVert(P(x + Mathf.Cos(a)*r, y + Mathf.Sin(a)*r), c, Vector2.zero); }
                for (var i=0;i<segments;i++) mesh.AddTriangle(first,first+i+1,first+i+2);
            }
            var blue = new Color32(0, 158, 196, 255);
            var light = new Color32(125, 223, 238, 255);
            switch (slot)
            {
                case 3: // SD card and contacts.
                    Polygon(mesh, new[] { P(3,2), P(3,15), P(6,18), P(17,18), P(17,2) }, blue);
                    for (var x=7;x<16;x+=3) Box(x,13,1,5,light);
                    Box(6,4,8,6,new Color32(35,179,207,255)); break;
                case 1: // Lens barrel and front glass.
                    Box(3,5,10,10,blue); Box(3,4,2,12,light);
                    Disk(13,10,7,blue); Disk(13,10,5,light); Disk(13,10,3.5f,blue);
                    Box(7,5,1,10,light); break;
                case 4: // Stabilizing hand.
                    Box(6,3,10,9,blue);
                    for (var finger=0;finger<4;finger++) Box(5+finger*3,10,2.2f,5+(finger==1?3: finger==2?2:0),blue);
                    Polygon(mesh,new[]{P(6,4),P(1,10),P(2,12),P(9,8)},blue);
                    Box(9,1,6,4,blue); break;
                case 2: // Filter disc.
                    Disk(10,10,8,blue); Disk(7,13,2.1f,light);
                    Polygon(mesh,new[]{P(3,2),P(16,16),P(17,14),P(5,1)},light); break;
                default: // Camera body.
                    Box(1,4,18,12,blue); Box(5,15,7,3,blue); Box(15,16,3,1.5f,blue);
                    Disk(10,10,5.7f,light); Disk(10,10,3.7f,blue); Box(3,12,3,2,light); break;
            }
        }

        private static void Polygon(VertexHelper mesh, Vector2[] points, Color color)
        {
            var first = mesh.currentVertCount;
            foreach (var point in points) mesh.AddVert(point, color, Vector2.zero);
            for (var i = 1; i < points.Length - 1; i++) mesh.AddTriangle(first, first + i, first + i + 1);
        }
    }
}
