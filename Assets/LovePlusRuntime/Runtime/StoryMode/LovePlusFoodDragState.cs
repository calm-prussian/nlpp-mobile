using System;

namespace LovePlus.Scenario
{
    // 57f884 / 6d67f0: task-local drag state, separate from meal ownership.
    public sealed class LovePlusFoodDragState
    {
        private readonly Action<uint, uint> notify;
        private bool fromMe;
        public int X { get; private set; } = -256;
        public int Y { get; private set; } = -256;
        public int Width { get; private set; } = 512;
        public int Height { get; private set; } = 512;
        public bool Selected { get; private set; }
        public bool ActiveReturn { get; private set; }
        public bool DragEnabled { get; private set; }
        public bool DropEnabled { get; private set; }
        public int OffsetX { get; private set; }
        public int OffsetY { get; private set; }
        public int ReturnStartX { get; private set; }
        public int ReturnStartY { get; private set; }
        public int ReleaseX { get; private set; }
        public int ReleaseY { get; private set; }
        public int ReturnFrames { get; private set; }
        public int TargetX => -64;
        public int TargetY => 64;
        public int TargetWidth => 256;
        public int TargetHeight => 256;

        public LovePlusFoodDragState(Action<uint, uint> notify)
        { this.notify = notify ?? throw new ArgumentNullException(nameof(notify)); }

        public void Send(uint message)
        {
            switch (message)
            {
                case 0x3bc76e1a: case 0xdaabcaf9: case 0x3bc75b51:
                case 0xd33eb472: case 0xa4c01313:
                    fromMe = false; DragEnabled = DropEnabled = false;
                    X = Y = -256; Width = Height = 512;
                    // Native reset leaves selection and return animation intact.
                    break;
                case 0x9344a8b7:
                    DragEnabled = true; X = Y = -256; Width = Height = 512;
                    break;
                case 0x8bbae42e:
                    fromMe = true; DropEnabled = true;
                    break;
            }
        }

        public void AdvanceRawTouch(bool held, bool pressed, int rawX, int rawY)
        { AdvanceNativeTouch(held, pressed, rawX - 160, 120 - rawY); }

        public void AdvanceNativeTouch(bool held, bool pressed, int nativeX, int nativeY)
        {
            var x = unchecked((short)nativeX);
            var y = unchecked((short)nativeY);
            if (fromMe && held && pressed)
            {
                DragEnabled = true; Width = Height = 256;
                X = x - 128; Y = y + 128;
            }
            if (!Selected)
            {
                if (pressed && DragEnabled && X <= x && x <= X + Width && Y - Height <= y && y <= Y)
                {
                    Selected = ActiveReturn = true;
                    OffsetX = x - X; OffsetY = y - Y;
                    ReturnStartX = X; ReturnStartY = Y; ReturnFrames = 0;
                }
            }
            else if (held)
            {
                X = x - OffsetX; Y = y - OffsetY;
            }
            else
            {
                // Original release overlap uses Y..Y+height, unlike pickup.
                if (DropEnabled && X < TargetX + TargetWidth && TargetX < X + Width &&
                    Y + Height > TargetY && TargetY + TargetHeight > Y)
                {
                    ActiveReturn = false;
                    notify(0x78047bb2, 1); notify(0x7a80111f, 1);
                }
                else
                {
                    ReleaseX = X; ReleaseY = Y; ReturnFrames = 10;
                }
                Selected = false;
            }
            if (ActiveReturn && ReturnFrames > 0)
            {
                ReturnFrames--;
                // 2ff06c divides integers BEFORE conversion to float.
                var fraction = ReturnFrames / 10;
                X = ReturnStartX + (ReleaseX - ReturnStartX) * fraction * fraction;
                Y = ReturnStartY + (ReleaseY - ReturnStartY) * fraction * fraction;
                if (ReturnFrames == 0) ActiveReturn = false;
            }
        }
    }
}
