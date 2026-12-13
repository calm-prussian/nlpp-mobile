using System;

namespace LovePlus.Models
{
    // Original BackGround +98/+3cc..3d9; scene9 visibility is last-writer
    // state. Different original setters intentionally have different gates.
    public sealed class LovePlusRoomAuxiliaryState
    {
        private readonly bool[] loaded = new bool[2];
        private readonly bool[] visible = new bool[2];
        private readonly byte[] screens = { 1, 1 };
        public byte BackgroundVisible { get; private set; } = 1;
        public byte Mode { get; private set; } = 4;
        public byte Disabled { get; private set; }
        public int SceneType { get; private set; } = -1;
        public uint ModelResource { get; private set; }
        public uint TextureResource { get; private set; }
        public event Action Changed;
        public event Action<uint> ModeTransformRequested;
        public byte ScreenFlag(int route) => screens[RequireRoute(route)];
        public bool IsVisible(int route) => loaded[RequireRoute(route)] && visible[route];
        private static int RequireRoute(int route)
        {
            if ((uint)route >= 2) throw new ArgumentOutOfRangeException(nameof(route));
            return route;
        }
        public void Select(int sceneType)
        {
            SceneType = sceneType;
            if ((uint)sceneType < 9 && Disabled == 0)
            {
                ModelResource = new uint[] { 0x09c80001, 0x09cc0001, 0x09d00001 }[sceneType / 3];
                TextureResource = new uint[] { 0, 0x09c70000, 0x09c90000,
                    0, 0x09cb0000, 0x09cd0000, 0, 0x09cf0000, 0x09d10000 }[sceneType];
            }
        }
        public void CompleteClone(int route)
        {
            RequireRoute(route);
            loaded[route] = true;
            visible[route] = Mode == 1 && screens[route] != 0; //1d0100, no +98 check here.
            Changed?.Invoke();
        }
        public void Release()
        {
            Array.Clear(loaded, 0, 2); Array.Clear(visible, 0, 2);
            ModelResource = TextureResource = 0;
            Changed?.Invoke();
        }
        public void SetCameraMode(uint nativeCameraMode)
        {
            if ((uint)SceneType < 9)
                SetMode(nativeCameraMode == 1 ? 1u : nativeCameraMode == 14 ? 2u : Disabled == 0 ? 0u : 3u);
        }
        public void SetMode(uint value)
        {
            Mode = unchecked((byte)value);
            if (value < 4 && (uint)SceneType < 9)
            {
                ModeTransformRequested?.Invoke(value);
                for (var route = 0; route < 2; route++)
                    if (loaded[route]) visible[route] = value == 1 && BackgroundVisible != 0 && screens[route] != 0;
            }
            Changed?.Invoke();
        }
        public void SetBackgroundVisible(uint value)
        {
            for (var route = 0; route < 2; route++)
                if (loaded[route]) visible[route] = (screens[route] & value) != 0;
            BackgroundVisible = unchecked((byte)value);
            Changed?.Invoke();
        }
        public void SetScreenVisible(uint route, uint value)
        {
            if (route >= 2) return;
            screens[route] = unchecked((byte)value);
            if (loaded[route]) visible[route] = ((Disabled == 0 ? 1u : 0u) & BackgroundVisible & value) != 0;
            Changed?.Invoke();
        }
        public void SetSecondaryScreenMode(int value)
        {
            uint enabled = value == 0 || value == 2 ? 1u : value == 1 ? Disabled : 0u;
            SetScreenVisible(1, enabled); //1cf0d8 matches 1d0448 route1 writes.
        }
        public void SetDisabled(byte value)
        {
            Disabled = value;
            for (var route = 0; route < 2; route++)
                if (loaded[route]) visible[route] = Mode == 1 && BackgroundVisible != 0 && value == 0 && screens[route] != 0;
            Changed?.Invoke();
        }
    }
}
