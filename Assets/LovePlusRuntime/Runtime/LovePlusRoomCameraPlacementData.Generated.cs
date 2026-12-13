namespace LovePlus.Models
{
    public static class LovePlusRoomCameraPlacementData
    {
        public static readonly float[][] Positions = {
            new float[] { 27.132f, 0.0f, 0.0f },
            new float[] { 28.5550003f, 49.7260017f, 102.387001f },
            new float[] { 97.8099976f, 37.9199982f, 137.904999f },
            new float[] { 0.0f, 0.0f, 0.0f },
            new float[] { 53.4239998f, 0.0f, 42.7820015f },
            new float[] { 63.8429985f, 54.0110016f, 72.4720001f },
            new float[] { 0.0f, 24.0769997f, 71.2320023f },
            new float[] { 0.0f, 0.0f, 0.0f },
            new float[] { 59.3779984f, 0.0f, 59.0810013f },
            new float[] { 85.2429962f, 72.0100021f, -2.1400001f },
            new float[] { 119.428001f, 28.8640003f, 61.5579987f },
            new float[] { 0.0f, 0.0f, 0.0f },
        };
        public static readonly float[][] NativeMatrices = {
            new float[] { 0.383277088f, 0.0f, 0.923625052f, 27.132f, 0.0f, 1.0f, 0.0f, 0.0f, -0.923625052f, 0.0f, 0.383277088f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { 1.0f, 0.0f, 0.0f, 28.5550003f, 0.0f, 1.0f, 0.0f, 49.7260017f, 0.0f, 0.0f, 1.0f, 102.387001f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { -1.0f, 0.0f, 0.0f, 97.8099976f, 0.0f, 1.0f, 0.0f, 37.9199982f, 0.0f, 0.0f, -1.0f, 137.904999f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { 0.968565583f, 0.0f, -0.248540983f, 53.4239998f, 0.0f, 1.0f, 0.0f, 0.0f, 0.248540983f, 0.0f, 0.968565583f, 42.7820015f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { 1.0f, 0.0f, 0.0f, 63.8429985f, 0.0f, 1.0f, 0.0f, 54.0110016f, 0.0f, 0.0f, 1.0f, 72.4720001f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 1.0f, 0.0f, 24.0769997f, -1.0f, 0.0f, 0.0f, 71.2320023f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { 0.265839398f, 0.0f, 0.964006245f, 59.3779984f, 0.0f, 1.0f, 0.0f, 0.0f, -0.964006245f, 0.0f, 0.265839398f, 59.0810013f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { -1.0f, 0.0f, 0.0f, 85.2429962f, 0.0f, 1.0f, 0.0f, 72.0100021f, 0.0f, 0.0f, -1.0f, -2.1400001f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { -1.0f, 0.0f, 0.0f, 119.428001f, 0.0f, 1.0f, 0.0f, 28.8640003f, 0.0f, 0.0f, -1.0f, 61.5579987f, 0.0f, 0.0f, 0.0f, 1.0f },
            new float[] { 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f },
        };
        public static readonly float[] YawRadians = { 1.17745137f, 0.0f, 3.14159274f, 0.0f, -0.251187801f, 0.0f, 1.57079637f, 0.0f, 1.30171895f, 3.14159274f, 3.14159274f, 0.0f };
        public static bool TryGet(int scene, uint mode, out float[] position, out float yaw)
        {
            if ((uint)scene >= 9 || mode >= 4) { position = null; yaw = 0; return false; }
            var index = scene / 3 * 4 + (int)mode;
            position = (float[])Positions[index].Clone(); yaw = YawRadians[index]; return true;
        }
    }
}
