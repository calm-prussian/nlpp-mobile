using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusGomokuBoard : MonoBehaviour, IPointerClickHandler
    {
        private const int Side = LovePlusGomoku.Side, Width = 40 * Side;
        private const int Step = 38, Margin = (Width - Step * (Side - 1)) / 2;
        private static readonly int[] StarCells = { 48, 56, 112, 168, 176 };
        private static readonly Color32 Ink = new Color32(109, 70, 44, 255);
        private static readonly Color32 Accent = new Color32(157, 54, 50, 255);
        private static readonly Color32 Cream = new Color32(255, 240, 211, 255);
        private static readonly Vector2Int[] Axes =
        {
            Vector2Int.right, Vector2Int.up, Vector2Int.one, new Vector2Int(1, -1)
        };
        private static readonly string[] Digits =
        {
            "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
            "111100111001111", "111100111101111", "111001010010010", "111101111101111", "111101111001111"
        };
        private Texture2D texture;
        private readonly Color32[] pixels = new Color32[Width * Width];
        internal Action<int> Selected;
        internal bool Coordinates, Guides;

        public void OnPointerClick(PointerEventData e)
        {
            var rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, e.position, e.pressEventCamera, out var point))
                return;
            var uv = Rect.PointToNormalized(rect.rect, point);
            int x = Mathf.RoundToInt((uv.x * Width - Margin) / Step);
            int y = Mathf.RoundToInt((uv.y * Width - Margin) / Step);
            if ((uint)x < Side && (uint)y < Side) Selected?.Invoke(x + Side * y);
        }

        private static Vector2 Center(int cell) => new Vector2(Margin + cell % Side * Step, Margin + cell / Side * Step);

        private void Blend(int x, int y, Color32 color, float opacity)
        {
            int index = y * Width + x;
            pixels[index] = Color32.Lerp(pixels[index], color, opacity);
        }

        private void Stroke(Vector2 start, Vector2 end, float radius, Color32 color, float opacity = 1f)
        {
            Vector2 direction = end - start;
            float inverseLength = direction.sqrMagnitude > 0f ? 1f / direction.sqrMagnitude : 0f;
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(start.x, end.x) - radius));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(start.y, end.y) - radius));
            int maxX = Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(start.x, end.x) + radius));
            int maxY = Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(start.y, end.y) + radius));
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 offset = new Vector2(x, y) - start;
                    float along = Mathf.Clamp01(Vector2.Dot(offset, direction) * inverseLength);
                    float coverage = Mathf.Clamp01(radius + .5f - (offset - direction * along).magnitude);
                    if (coverage > 0f) Blend(x, y, color, opacity * coverage);
                }
        }

        private void Stone(Vector2 center, int color, float opacity)
        {
            Vector2 shadow = center + new Vector2(1, -2);
            Stroke(shadow, shadow, 17.5f, Ink, .26f * opacity);
            Color32 light = color == 1 ? new Color32(103, 114, 128, 255) : new Color32(255, 255, 253, 255);
            Color32 dark = color == 1 ? new Color32(21, 27, 36, 255) : new Color32(174, 150, 127, 255);
            for (int y = -17; y <= 17; y++)
                for (int x = -17; x <= 17; x++)
                {
                    float radius = Mathf.Sqrt(x * x + y * y);
                    if (radius >= 17.5f) continue;
                    float highlight = Mathf.Clamp01(1f - new Vector2(x + 6, y - 7).magnitude / 25f);
                    float shade = color == 1 ? highlight : .65f + .35f * highlight;
                    shade *= Mathf.Clamp01((18f - radius) / 3f);
                    Blend((int)center.x + x, (int)center.y + y, Color32.Lerp(dark, light, shade),
                        Mathf.Clamp01(17.5f - radius) * opacity);
                }
        }

        private void Coordinate(int value, int centerX, int centerY)
        {
            int x = centerX - (value < 10 ? 3 : 7);
            if (value >= 10)
            {
                Digit(value / 10, x, centerY + 4);
                x += 8;
            }
            Digit(value % 10, x, centerY + 4);
        }

        private void Digit(int value, int x, int y)
        {
            string glyph = Digits[value];
            for (int row = 0; row < 5; row++)
                for (int column = 0; column < 3; column++)
                {
                    if (glyph[row * 3 + column] != '1') continue;
                    int index = (y - 2 * row) * Width + x + 2 * column;
                    pixels[index] = pixels[index + 1] = pixels[index - Width] = pixels[index - Width + 1] = Ink;
                }
        }

        private static int WinEnd(LovePlusGomoku game, Vector2Int direction)
        {
            int cell = game.Last;
            var last = new Vector2Int(cell % Side, cell / Side);
            for (var next = last + direction; (uint)next.x < Side && (uint)next.y < Side; next += direction)
            {
                int index = next.x + next.y * Side;
                if (game[index] != game.Result) break;
                cell = index;
            }
            return cell;
        }

        private void DrawWin(LovePlusGomoku game)
        {
            foreach (var axis in Axes)
            {
                int start = WinEnd(game, -axis), end = WinEnd(game, axis);
                int distance = Mathf.Max(Mathf.Abs(end % Side - start % Side), Mathf.Abs(end / Side - start / Side));
                if (distance < 4) continue;
                Stroke(Center(start), Center(end), 3.5f, Cream);
                Stroke(Center(start), Center(end), 1.8f, Accent);
            }
        }

        internal void Draw(LovePlusGomoku game, int cursor, LovePlusGomoku diagnosis=null,int[] keyPoints=null)
        {
            if (!texture)
            {
                texture = new Texture2D(Width, Width, TextureFormat.RGBA32, false);
                texture.wrapMode = TextureWrapMode.Clamp;
                GetComponent<RawImage>().texture = texture;
            }
            for (int y = 0; y < Width; y++)
                for (int x = 0; x < Width; x++)
                {
                    bool inside = x >= Margin && x <= Width - Margin && y >= Margin && y <= Width - Margin;
                    bool line = inside && ((x - Margin) % Step == 0 || (y - Margin) % Step == 0);
                    int grain = ((y * 7 + (x >> 5) + (y >> 3) * 3) & 7) - 3;
                    pixels[y * Width + x] = line ? Ink : new Color32((byte)(235 + grain), (byte)(194 + grain), (byte)(141 + grain), 255);
                }
            foreach (int cell in StarCells)
            {
                Vector2 center = Center(cell);
                Stroke(center, center, 3.5f, Ink);
            }
            if (Coordinates)
                for (int i = 0; i < Side; i++)
                {
                    int position = Margin + i * Step;
                    Coordinate(i + 1, position, 8);
                    Coordinate(i + 1, 8, position);
                }
            bool selected = game.Result == 0 && (uint)cursor < Side * Side && game[cursor] == 0;
            if (selected && Guides)
            {
                Vector2 center = Center(cursor);
                Stroke(new Vector2(Margin, center.y), new Vector2(Width - Margin, center.y), 1.5f, Accent, .68f);
                Stroke(new Vector2(center.x, Margin), new Vector2(center.x, Width - Margin), 1.5f, Accent, .68f);
            }

            for (int cell = 0; cell < Side * Side; cell++)
                if (game[cell] != 0) Stone(Center(cell), game[cell], 1f);
            if (game.Last >= 0)
            {
                Vector2 last = Center(game.Last);
                Stroke(last, last, 4.5f, Cream);
                Stroke(last, last, 2.5f, Accent);
            }
            if (selected)
            {
                Vector2 center = Center(cursor);
                Stroke(center, center, 17.5f, Accent, .75f);
                Stroke(center, center, 15f, Cream);
                Stone(center, game.Turn, .55f);
            }
            if (game.Result == 1 || game.Result == 2) DrawWin(game);
            if(keyPoints!=null)
            {
                foreach(int point in keyPoints)
                {
                    var c=Center(point);
                    Stroke(c,c,14,new Color32(0,95,101,255));
                    Stroke(c,c,9,Cream);
                }
            }
            if(diagnosis!=null) DrawDiagnosis(diagnosis,game.Last);
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        private void DrawDiagnosis(LovePlusGomoku source,int played)
        {
            var blue=new Color32(16,83,175,255);
            var green=new Color32(0,113,72,255);
            for(int i=0;i<Math.Min(3,source.DecisionCandidates.Length);i++)
            {
                int cell=source.DecisionCandidates[i];
                if((uint)cell>=Side*Side) continue;
                var c=Center(cell);
                Stroke(c,c,10,Cream);
                Digit(i+1,(int)c.x-3,(int)c.y+4);
            }
            foreach(int cell in source.DecisionMisses)
            {
                if((uint)cell>=Side*Side) continue;
                var c=Center(cell)+new Vector2(10,10);
                foreach(int sign in new[]{-1,1})
                {
                    var v=new Vector2(5,sign*5);
                    Stroke(c-v,c+v,2,new Color32(188,26,30,255));
                }
            }
            if((uint)source.DecisionAdvice<Side*Side)
            {
                var c=Center(source.DecisionAdvice);
                foreach(int sign in new[]{-1,1})
                {
                    Stroke(c+new Vector2(-16,sign*16),c+new Vector2(16,sign*16),1.6f,green);
                    Stroke(c+new Vector2(sign*16,-16),c+new Vector2(sign*16,16),1.6f,green);
                }
            }
            var center=Center(played);
            for(int i=0;i<32;i++)
            {
                float t=i*Mathf.PI/16;
                var v=new Vector2(Mathf.Cos(t),Mathf.Sin(t))*12;
                Stroke(center+v,center+v,1.7f,blue);
            }
        }

        private void OnDestroy()
        {
            if (!texture) return;
            if (Application.isPlaying) Destroy(texture); else DestroyImmediate(texture);
        }
    }
}
