using System;

namespace LovePlus.Scenario
{
    /// <summary>The mutable caption header at native892246 survives child disposal.</summary>
    public sealed class LovePlusStaffRollCaptionBank
    {
        private int headerGirl;

        public void ObserveInitialization(int girl)
        {
            if ((uint)girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            // 3b9504 writes ten shared U16s for girls1/2 only.
            if (girl != 0) headerGirl = girl;
        }

        public string Caption(int page, Func<ushort, int, string> resolve) =>
            LovePlusStaffRollContent.Caption(headerGirl, page, resolve);
    }
}
