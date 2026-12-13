using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    internal static class LovePlusWindowMotifs
    {
        // Positions and sizes in the source panels' coordinate space, measured from the upper-left.
        private static readonly (float x, float y, float size)[] TelephoneBlue =
        {
            (120, 5, 12), (138, 62, 12), (22, 69, 12), (40, 126, 12), (156, 128, 9)
        };
        private static readonly (float x, float y, float size)[] TelephoneDots =
        {
            (52, 25, 22), (181, 31, 22), (192, 85, 24), (83, 95, 22)
        };
        private static readonly (float x, float y, float size)[] PlayDataBlue =
        {
            (187, 60, 17), (202, 77, 16), (121.5f, 80, 16), (43, 97, 13),
            (157.5f, 132.5f, 10), (101.5f, 136, 13), (77.5f, 136, 10), (21.5f, 139, 13)
        };
        private static readonly (float x, float y, float size)[] PlayDataDots =
        {
            (15.5f, 79.5f, 25), (101, 153, 26), (181, 150, 26)
        };
        private static readonly (float x, float y, float size)[] PopupBlue =
        {
            (142, 24, 17), (209.5f, 40.5f, 16), (49.5f, 72, 12), (18.5f, 90.5f, 12),
            (155.5f, 107, 9), (96, 114, 9), (131, 134, 17), (30, 166, 17)
        };
        private static readonly (float x, float y, float size)[] PopupDots =
        {
            (24, 20.5f, 24), (153.5f, 65.5f, 25), (65, 129.5f, 24), (205, 129.5f, 24), (162.5f, 175.5f, 25)
        };
        private static readonly (float x, float y, float size, bool dark)[] MailBlue =
        {
            (64.5f, 31.5f, 17, false), (190, 54, 16, true), (50.5f, 81.5f, 12, true),
            (133, 99, 10, true), (22, 102.5f, 16, false), (182.5f, 116, 12, false),
            (90.5f, 127.5f, 12, true), (46, 139.5f, 9, false), (116.5f, 155.5f, 12, false),
            (206, 159.5f, 17, true)
        };
        private static readonly (float x, float y, float size, bool dark)[] MailDots =
        {
            (12, 68.5f, 25, true), (203.5f, 84.5f, 25, false),
            (164, 136.5f, 27, true), (23, 156, 27, false)
        };
        private static readonly string[] Heart =
        {
            "1110111",
            "1111111",
            "1111111",
            "0111110",
            "0011100",
            "0001000"
        };

        internal static bool Supports(LovePlusWindowStyle style) =>
            style is LovePlusWindowStyle.TelephonePlus or LovePlusWindowStyle.PlayData or
                LovePlusWindowStyle.ItemPopupPlus or LovePlusWindowStyle.MailPopup;

        internal static void Draw(VertexHelper mesh, LovePlusWindowStyle style, Rect rect, Rect clip, byte alpha)
        {
            var reference = LovePlusWindowFrame.ReferenceSize(style);
            if (style == LovePlusWindowStyle.MailPopup)
            {
                var lightBlue = new Color32(189, 229, 244, alpha);
                var darkBlue = new Color32(153, 199, 217, alpha);
                var lightDots = new Color32(235, 235, 235, alpha);
                var darkDots = new Color32(205, 205, 205, alpha);
                foreach (var (x, y, size, dark) in MailBlue)
                    DrawCross(Center(x, y), size, size * .082f, dark ? darkBlue : lightBlue);
                foreach (var (x, y, size, dark) in MailDots)
                    DrawDots(Center(x, y), size, .68f, dark ? darkDots : lightDots);
                DrawHeart(Center(146, 28.5f), darkDots);
                DrawHeart(Center(89, 80), lightDots);
                return;
            }

            var (blue, dots, blueTint) = style switch
            {
                LovePlusWindowStyle.TelephonePlus => (TelephoneBlue, TelephoneDots, new Color32(194, 235, 255, alpha)),
                LovePlusWindowStyle.PlayData => (PlayDataBlue, PlayDataDots, new Color32(119, 208, 255, alpha)),
                _ => (PopupBlue, PopupDots, new Color32(126, 216, 255, alpha))
            };
            var pale = style == LovePlusWindowStyle.TelephonePlus;
            var dotTint = pale ? new Color32(234, 234, 234, alpha) : new Color32(221, 221, 221, alpha);

            foreach (var (x, y, size) in blue)
                DrawCross(Center(x, y), size, size * (pale ? .075f : .082f), blueTint);

            foreach (var (x, y, size) in dots)
                DrawDots(Center(x, y), size, pale ? .36f : .62f, dotTint);

            if (style == LovePlusWindowStyle.PlayData)
            {
                DrawHeart(Center(79.5f, 48), dotTint);
                DrawHeart(Center(159.5f, 45), dotTint);
            }

            Vector2 Center(float x, float y) =>
                new Vector2(rect.xMin + rect.width * (x / reference.x), rect.yMax - rect.height * (y / reference.y));

            void DrawCross(Vector2 center, float size, float bar, Color32 tint)
            {
                var arm = size / 2;
                Quad(center.x - arm, center.y - bar, center.x + arm, center.y + bar, tint);
                Quad(center.x - bar, center.y - arm, center.x + bar, center.y - bar, tint);
                Quad(center.x - bar, center.y + bar, center.x + bar, center.y + arm, tint);
            }

            void DrawDots(Vector2 center, float size, float density, Color32 tint)
            {
                var step = size / 8;
                for (var row = 0; row < 8; row++)
                for (var col = 0; col < 8; col++)
                    if (row is 3 or 4 || col is 3 or 4)
                        Dot(center + new Vector2(col - 3.5f, 3.5f - row) * step, step * density, tint);
            }

            void DrawHeart(Vector2 center, Color32 tint)
            {
                const float step = 4.45f;
                for (var row = 0; row < Heart.Length; row++)
                for (var col = 0; col < Heart[row].Length; col++)
                    if (Heart[row][col] == '1')
                        Dot(center + new Vector2(col - 3, 2.5f - row) * step, 3.25f, tint);
            }

            void Dot(Vector2 center, float diameter, Color32 tint)
            {
                var half = diameter / 2;
                Quad(center.x - half, center.y - half, center.x + half, center.y + half, tint);
            }

            void Quad(float left, float bottom, float right, float top, Color32 tint)
            {
                left = Mathf.Max(left, clip.xMin);
                right = Mathf.Min(right, clip.xMax);
                bottom = Mathf.Max(bottom, clip.yMin);
                top = Mathf.Min(top, clip.yMax);
                if (left >= right || bottom >= top) return;
                var start = mesh.currentVertCount;
                mesh.AddVert(new Vector2(left, bottom), tint, Vector2.zero);
                mesh.AddVert(new Vector2(left, top), tint, Vector2.zero);
                mesh.AddVert(new Vector2(right, top), tint, Vector2.zero);
                mesh.AddVert(new Vector2(right, bottom), tint, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
    }
}
