using System;

namespace LovePlus.Scenario
{
    /// <summary>Child timing and strip rotation used by the retail StaffRoll.</summary>
    public sealed class LovePlusStaffRollPlayback
    {
        private readonly float[] positions = new float[4];
        private readonly int[] pages = new int[4];
        private readonly float speed;
        private double deadline;
        private int nextPage;
        private int nextStrip;
        private int rotations;
        private bool tailDelay;
        private bool paused;

        public LovePlusStaffRollPlayback(int girl, int mode, bool alternate, double start)
        {
            if ((uint)girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if ((uint)mode >= 3) throw new ArgumentOutOfRangeException(nameof(mode));
            Girl = girl;
            Mode = mode;
            deadline = start + (mode == 0 ? 10 : mode == 1 ? 3 : 0);
            CaptionPage = -1;
            speed = alternate ? 2.4f : girl == 0 ? 1.4f : girl == 1 ? 1.45f : 1.5f;
            for (var strip = 0; strip < positions.Length; strip++)
            {
                positions[strip] = -400 - strip * 320;
                pages[strip] = strip;
            }
            nextPage = positions.Length;
        }

        public int Girl { get; }
        public int Mode { get; }
        public int CaptionPage { get; private set; }
        public bool IsComplete { get; private set; }

        public int StripPage(int strip) => pages[strip];
        public float StripPosition(int strip) => positions[strip];

        public void TogglePause()
        {
            if (!IsComplete) paused = !paused;
        }

        public bool Tick(double now)
        {
            if (IsComplete || paused || now <= deadline) return false;
            if (Mode != 1)
            {
                deadline = now + 3;
                CaptionPage++;
                var count = Mode == 0 ? LovePlusStaffRollContent.CaptionCount : LovePlusStaffRollContent.TravelCaptionCount;
                IsComplete = CaptionPage == count - 1;
                return true;
            }

            deadline = now + .025;
            TickScroll(now);
            return true;
        }

        private void TickScroll(double now)
        {
            for (var strip = 0; strip < positions.Length; strip++)
            {
                if (strip != 1 || rotations < 30 ||
                    unchecked((uint)BitConverter.SingleToInt32Bits(positions[strip])) > 0xc30c0000u)
                    positions[strip] += speed;
            }

            if (!ReadyToRotate()) return;

            var stripToReplace = nextStrip;
            nextStrip = (nextStrip + 1) & 3;
            rotations++;
            pages[stripToReplace] = nextPage++;
            if (nextPage >= LovePlusStaffRollContent.ScrollPageCount - 1)
            {
                if (!tailDelay)
                {
                    tailDelay = true;
                    deadline = now + 3;
                    return;
                }
                IsComplete = true;
            }
            positions[stripToReplace] = positions[(stripToReplace + 3) & 3] - 320;
        }

        private bool ReadyToRotate()
        {
            if (rotations <= 29) return positions[nextStrip] >= 800;
            foreach (var position in positions)
                if (position >= 800) return true;
            return false;
        }
    }
}
