using System;
namespace LovePlus.Scenario
{
    /// <summary>Task BB/KissCountWindowProcess, not an interaction or a minigame.
    /// Original 246c60/246430/246c98; display advances one point per update.</summary>
    public sealed class LovePlusLegacyKissCountWindow
    {
        public ushort Current { get; private set; }
        public ushort Target { get; private set; }
        public byte Phase { get; private set; }
        public float Alpha { get; private set; }
        public float GaugeWidth { get; private set; }
        public float EndX { get; private set; }
        public byte Flip { get; private set; }
        public bool FlipEnabled { get; private set; }
        public bool[] Hearts { get; } = new bool[5];
        public float[] HeartScales { get; } = { 1, 1, 1, 1, 1 };
        public LovePlusLegacyKissCountWindow(ushort current = 0, ushort target = 0, byte phase = 0, float alpha = 0)
        { Current = current; Target = target; Phase = phase; Alpha = alpha; }
        public void BeginLoad() { Phase = 1; }
        public void CompleteLoad()
        {
            if (Phase != 1) throw new InvalidOperationException("Count-window resource completion has no matching load.");
            Current = Target; UpdateGauge(Current >= 500 ? 100 : Current % 100);
            for (var i = 1; i <= Current / 100; i++) SetHeart((byte)i, true, true);
            Phase = 2;
        }
        public void Reveal()
        {
            if (Alpha < 1 && Phase > 1 && Phase != 3) Phase = 3;
        }
        public void SetTarget(ushort value) { Target = value; Reveal(); }
        public void Tick(float milliseconds)
        {
            if (Phase == 3 || Phase == 4)
            {
                var step = milliseconds * .001f * .5f;
                if (step >= 1) step = .5f;
                if (Phase == 3) { Alpha += step; if (Alpha >= 1) { Alpha = 1; Phase = 2; } }
                else { Alpha -= step; if (Alpha <= 0) { Alpha = 0; Phase = 2; } }
            }
            if (Current != Target)
            {
                var previousHearts = Current / 100;
                if (Current < Target)
                {
                    Current = (ushort)Math.Min(500, Current + 1);
                    UpdateGauge(Current >= 500 ? 100 : Current % 100);
                    if (previousHearts != Current / 100) SetHeart((byte)(Current / 100), true, false);
                }
                else
                {
                    if (Current != 0) Current--;
                    UpdateGauge(Current % 100);
                    if (previousHearts != Current / 100) SetHeart((byte)previousHearts, false, false);
                }
            }
            if (Flip == 0 || Flip > 5) return;
            var index = Flip - 1; var scale = HeartScales[index];
            if (Hearts[index] != FlipEnabled)
            {
                scale -= .2f;
                if (scale < 0) { scale = 0; Hearts[index] = FlipEnabled; }
            }
            else
            {
                scale += .2f;
                if (scale > 1) { Flip = 0; scale = 1; }
            }
            HeartScales[index] = scale;
        }
        private void UpdateGauge(int amount) { GaugeWidth = amount * 80f * .01f; EndX = GaugeWidth + 1; }
        private void SetHeart(byte index, bool enabled, bool immediate)
        {
            Flip = index; FlipEnabled = enabled;
            if (immediate && enabled && index >= 1 && index <= 5) { Hearts[index - 1] = true; HeartScales[index - 1] = 1; }
        }
    }
}
