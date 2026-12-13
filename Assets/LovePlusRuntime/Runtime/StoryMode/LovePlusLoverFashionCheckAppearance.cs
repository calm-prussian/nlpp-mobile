using System;

namespace LovePlus.Scenario
{
    /// <summary>View of the selected423c28 appearance record. The record identity
    /// is captured by182; its +70 flags remain live during subsequent queries.</summary>
    public sealed class LovePlusLoverFashionCheckAppearance
    {
        private readonly Func<short> field58;
        private readonly Func<uint> flags70;
        public LovePlusLoverFashionCheckAppearance(Func<short> field58, Func<uint> flags70)
        {
            this.field58 = field58 ?? throw new ArgumentNullException(nameof(field58));
            this.flags70 = flags70 ?? throw new ArgumentNullException(nameof(flags70));
        }
        public short Field58 => field58();
        public uint Flags70 => flags70();
    }
}
