using System;
using System.Globalization;
using System.IO;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo.Experiments
{
    internal sealed class PrismMobileArt : IDisposable
    {
        readonly LovePlusResources.Supplement resources;
        readonly string root;
        internal bool AllowFallback => !string.IsNullOrEmpty(root);
        public PrismMobileArt(string path, bool importing)
        {
            root=importing ? null : LovePlusResources.ActiveRomDirectoryPath;
            if (!File.Exists(path)) return;
            try { resources=new LovePlusResources.Supplement(path); }
            catch (Exception ex) when (!importing && (ex is IOException || ex is InvalidDataException))
            { Debug.LogWarning(ex.Message); }
        }

        long pixels;
        static uint ReadDimension(byte[] data,int offset) =>
            ((uint)data[offset]<<24) | ((uint)data[offset+1]<<16) | ((uint)data[offset+2]<<8) | data[offset+3];

        // Reject oversized images before asking Unity to allocate GPU memory.
        public Texture2D LoadTexture(int group, int id)
        {
            if (id < 0 || id > 999) throw new ArgumentOutOfRangeException(nameof(id));
            string key=GroupPath(group)+id.ToString("D3",CultureInfo.InvariantCulture);
            byte[] bytes=null;
            if (!string.IsNullOrEmpty(root))
            {
                try { bytes=LovePlusInventoryPanelUi.ReadPicture(root,"Package_"+key+".l2mgtex.png"); }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
            bytes ??= resources?.LoadBytes(key+".png");
            if (bytes == null) return null;

            if(bytes.Length<33 || bytes[0]!=137 || bytes[1]!=80 || bytes[2]!=78 || bytes[3]!=71 ||
                bytes[12]!=73 || bytes[13]!=72 || bytes[14]!=68 || bytes[15]!=82)
                throw new InvalidDataException("Invalid PNG header");
            uint width=ReadDimension(bytes,16), height=ReadDimension(bytes,20);
            if(width==0 || height==0 || width>2048 || height>2048 || (pixels+=(long)width*height)>32000000)
                throw new InvalidDataException("Texture budget exceeded");

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            try
            {
                bool isInstCard = id == 0 && (group == 116 || group == 134 || group == 140);
                bool keepReadable = (group == 94 && id == 4) || isInstCard;
                if (!texture.LoadImage(bytes, markNonReadable: !keepReadable))
                    throw new InvalidDataException("Invalid PNG in the texture archive.");
                if (isInstCard) StripInstCardOuterBlue(texture, markNonReadable: true);
                return texture;
            }
            catch
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
                else UnityEngine.Object.DestroyImmediate(texture);
                throw;
            }
        }

        public byte[] LoadLayout(int group,string name)
        {
            if (!string.IsNullOrEmpty(root))
            {
                var file=new FileInfo(Path.Combine(root,"ui/minigames/Package_"+GroupPath(group)+name+".l2rg"));
                if (file.Exists && file.Length>0 && file.Length<=1024*1024)
                    return File.ReadAllBytes(file.FullName);
            }
            return resources?.LoadBytes(GroupPath(group)+"layout.l2rg");
        }

        private static string GroupPath(int group)
        {
            if (group < 0 || group > 99999) throw new ArgumentOutOfRangeException(nameof(group));
            return group.ToString("D5", CultureInfo.InvariantCulture) + "/";
        }

        /// <summary>
        /// Strips the baked 3DS outer sky-blue matte RGB(97,197,249) outside the rounded card border
        /// and center V-notch of 512x256 InstCard textures (116/000, 134/000, 140/000) via exterior flood-fill.
        /// </summary>
        internal static void StripInstCardOuterBlue(Texture2D texture, bool markNonReadable)
        {
            if (texture == null || texture.width != 512 || texture.height != 256) return;
            const int w = 512, h = 256;
            const int x0 = 96, y0 = 8, x1 = 416, y1 = 248;
            Color32[] px = texture.GetPixels32();
            bool[] cleared = new bool[w * h];
            int[] queue = new int[w * h];
            int head = 0, tail = 0;

            static bool IsOuterSkyBlue(Color32 c) => c.b >= 170 && (c.b - c.r) >= 40 && c.g >= 150;

            void TrySeed(int x, int y)
            {
                int idx = y * w + x;
                if (cleared[idx] || !IsOuterSkyBlue(px[idx])) return;
                cleared[idx] = true;
                px[idx] = default;
                queue[tail++] = idx;
            }

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                bool yOut = y < y0 || y >= y1;
                for (int x = 0; x < w; x++)
                {
                    if (yOut || x < x0 || x >= x1)
                    {
                        cleared[row + x] = true;
                        px[row + x] = default;
                    }
                }
            }

            for (int x = x0; x < x1; x++) { TrySeed(x, y0); TrySeed(x, y1 - 1); }
            for (int y = y0; y < y1; y++) { TrySeed(x0, y); TrySeed(x1 - 1, y); }

            while (head < tail)
            {
                int cur = queue[head++];
                int cx = cur & 511, cy = cur >> 9;
                if (cx > x0) TrySeed(cx - 1, cy);
                if (cx + 1 < x1) TrySeed(cx + 1, cy);
                if (cy > y0) TrySeed(cx, cy - 1);
                if (cy + 1 < y1) TrySeed(cx, cy + 1);
            }

            // Defringe 1-pixel anti-aliased edge neighbors mixed with RGB(97, 197, 249).
            for (int y = y0; y < y1; y++)
            {
                int row = y * w;
                for (int x = x0; x < x1; x++)
                {
                    int idx = row + x;
                    if (cleared[idx]) continue;
                    bool touchesCleared =
                        (x > 0 && cleared[idx - 1]) || (x + 1 < w && cleared[idx + 1]) ||
                        (y > 0 && cleared[idx - w]) || (y + 1 < h && cleared[idx + w]);
                    if (!touchesCleared) continue;
                    Color32 c = px[idx];
                    if (c.b <= c.r) continue;
                    float skyMix = Mathf.Clamp01((c.b - c.r) / 152f);
                    float keep = Mathf.Max(0.05f, 1f - skyMix);
                    byte nr = (byte)Mathf.Clamp(Mathf.RoundToInt((c.r - 97f * skyMix) / keep), 0, 255);
                    byte ng = (byte)Mathf.Clamp(Mathf.RoundToInt((c.g - 197f * skyMix) / keep), 0, 255);
                    byte nb = (byte)Mathf.Clamp(Mathf.RoundToInt((c.b - 249f * skyMix) / keep), 0, 255);
                    byte na = (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * (1f - skyMix)), 0, 255);
                    px[idx] = new Color32(nr, ng, nb, na);
                }
            }

            texture.SetPixels32(px);
            texture.Apply(false, markNonReadable);
        }

        public void Dispose() => resources?.Dispose();
    }
}
