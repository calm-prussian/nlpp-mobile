using System;

namespace LovePlus.Scenario
{
    //178738 effect1/2 ->1779b8 op7 radius8/3 ->1dbc54.
    //The native worker averages the original pixel with its clipped box sum,
    //then truncates the positive integer division; alpha is copied unchanged.
    public static class LovePlusCameraSoftFocus
    {
        public static byte[] Apply(byte[] rgba, int width, int height, int radius)
        {
            if (rgba == null) throw new ArgumentNullException(nameof(rgba));
            if (width < 1 || height < 1 || rgba.Length != checked(width * height * 4))
                throw new ArgumentException("Invalid RGBA frame dimensions.");
            if (radius != 3 && radius != 8) throw new ArgumentOutOfRangeException(nameof(radius));
            var output = (byte[])rgba.Clone();
            var columns = new int[checked(width * 3)];
            void AccumulateRow(int row, int sign)
            {
                for (var x = 0; x < width; x++)
                {
                    var source = (row * width + x) * 4;
                    var column = x * 3;
                    columns[column] += sign * rgba[source];
                    columns[column + 1] += sign * rgba[source + 1];
                    columns[column + 2] += sign * rgba[source + 2];
                }
            }
            for (var y = 0; y <= Math.Min(radius, height - 1); y++) AccumulateRow(y, 1);
            for (var y = 0; y < height; y++)
            {
                var red = 0;
                var green = 0;
                var blue = 0;
                for (var x = 0; x <= Math.Min(radius, width - 1); x++)
                {
                    red += columns[x * 3]; green += columns[x * 3 + 1]; blue += columns[x * 3 + 2];
                }
                var rows = Math.Min(height - 1, y + radius) - Math.Max(0, y - radius) + 1;
                for (var x = 0; x < width; x++)
                {
                    var samples = rows * (Math.Min(width - 1, x + radius) - Math.Max(0, x - radius) + 1);
                    var pixel = (y * width + x) * 4;
                    output[pixel] = (byte)((rgba[pixel] * samples + red) / (samples * 2));
                    output[pixel + 1] = (byte)((rgba[pixel + 1] * samples + green) / (samples * 2));
                    output[pixel + 2] = (byte)((rgba[pixel + 2] * samples + blue) / (samples * 2));
                    var remove = x - radius;
                    if (remove >= 0)
                    {
                        red -= columns[remove * 3]; green -= columns[remove * 3 + 1]; blue -= columns[remove * 3 + 2];
                    }
                    var add = x + radius + 1;
                    if (add < width)
                    {
                        red += columns[add * 3]; green += columns[add * 3 + 1]; blue += columns[add * 3 + 2];
                    }
                }
                if (y - radius >= 0) AccumulateRow(y - radius, -1);
                if (y + radius + 1 < height) AccumulateRow(y + radius + 1, 1);
            }
            return output;
        }
    }
}
