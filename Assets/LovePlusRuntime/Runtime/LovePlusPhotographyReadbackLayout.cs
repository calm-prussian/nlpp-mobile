using System;

namespace LovePlus.Models
{
    // Original 1784a0 -> 1daa58, AFTER 1db02c converts bytes to BGRA.
    // Coordinates use linear buffer row order. A Unity bottom-origin texture
    // must convert its V convention once at the adapter, not rotate twice.
    public static class LovePlusPhotographyReadbackLayout
    {
        public const int SourceWidth = 256;
        public const int SourceHeight = 512;
        public const int OutputWidth = 512;
        public const int OutputHeight = 256;
        public const int PhotoLeft = 96;
        public const int PhotoTop = 8;
        public const int PhotoWidth = 320;
        public const int PhotoHeight = 240;

        public static bool TryGetSourcePixel(int orientation, int outputX, int outputY,
            out int sourceX, out int sourceY)
        {
            if ((uint)orientation > 2) throw new ArgumentOutOfRangeException(nameof(orientation));
            if ((uint)outputX >= OutputWidth || (uint)outputY >= OutputHeight)
                throw new ArgumentOutOfRangeException(nameof(outputX));
            // Original reverse traversal starts at +0x7fc00, not +0x7fffc.
            // Its resulting one-pixel displacement is retained deliberately.
            var left = orientation == 2 ? 95 : PhotoLeft;
            var top = orientation == 2 ? 9 : PhotoTop;
            var x = outputX - left;
            var y = outputY - top;
            if ((uint)x >= PhotoWidth || (uint)y >= PhotoHeight)
            {
                sourceX = sourceY = 0;
                return false;
            }
            sourceX = orientation == 2 ? 255 - y : 16 + y;
            sourceY = orientation == 2 ? 319 - x : x + (orientation == 1 ? 40 : 0);
            return true;
        }

        // Maps a point inside the fixed original processing photo rectangle.
        // U/V are [0,1) in the same row order as the output byte array.
        // False means original transparent padding, including mode2's shifted
        // edge. This is not a request to fabricate a background/actor mask.
        public static bool TryGetPhotoSourceUv(int orientation, double u, double v,
            out double sourceU, out double sourceV)
        {
            if (!(u >= 0 && u < 1) || !(v >= 0 && v < 1))
                throw new ArgumentOutOfRangeException(nameof(u));
            var x = PhotoLeft + (int)(u * PhotoWidth);
            var y = PhotoTop + (int)(v * PhotoHeight);
            var found = TryGetSourcePixel(orientation, x, y, out var sourceX, out var sourceY);
            sourceU = found ? (sourceX + .5) / SourceWidth : 0;
            sourceV = found ? (sourceY + .5) / SourceHeight : 0;
            return found;
        }

        public static byte[] TransformBgraReadback(byte[] source, int orientation)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Length != SourceWidth * SourceHeight * 4)
                throw new ArgumentException("Original readback must be exactly 256 x 512 BGRA.", nameof(source));
            if ((uint)orientation > 2) throw new ArgumentOutOfRangeException(nameof(orientation));
            var output = new byte[OutputWidth * OutputHeight * 4];
            for (var y = 0; y < OutputHeight; y++)
            for (var x = 0; x < OutputWidth; x++)
            {
                if (!TryGetSourcePixel(orientation, x, y, out var sx, out var sy)) continue;
                var inputOffset = (sy * SourceWidth + sx) * 4;
                var outputOffset = (y * OutputWidth + x) * 4;
                Buffer.BlockCopy(source, inputOffset, output, outputOffset, 3);
                output[outputOffset + 3] = 255;
            }
            return output;
        }
    }
}
