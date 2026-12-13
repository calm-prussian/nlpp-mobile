using System;

namespace LovePlus.Scenario
{
    /// <summary>182/183/184's original 1c-byte FashionCheck owner, not skinship.
    /// The appearance owner is the real 423c28-selected record;
    /// callers must not manufacture them from the displayed model alone.</summary>
    public sealed class LovePlusLoverFashionCheckState
    {
        private Func<uint> appearanceFlags;
        public byte SelectableTypes { get; private set; }
        public bool WasConsumed { get; private set; }

        // A null field58 explicitly represents the native null appearance owner.
        // -1 means the record exists but has no selectable field58 descriptor.
        // 3f1c78 initializes context to0; other contexts require their own producer.
        public LovePlusLoverFashionCheckState(int[] currentAbilityGrades, short? appearanceField58,
            uint appearanceFlags70, int context = 0)
            : this(currentAbilityGrades, appearanceField58, () => appearanceFlags70, context) { }

        // A null grade array is the native missing scene owner, whose constructor
        // mask remains zero. Keep the selected appearance record live for queries.
        public LovePlusLoverFashionCheckState(int[] currentAbilityGrades, short? appearanceField58,
            Func<uint> appearanceFlags70, int context = 0)
        { Initialize(currentAbilityGrades,appearanceField58,appearanceFlags70,context); }

        //The native constructor publishes a zero-mask owner before this
        //initialization runs. Keep that same state object for global readers.
        internal void Initialize(int[] currentAbilityGrades, short? appearanceField58,
            Func<uint> appearanceFlags70, int context = 0, bool? appearancePresent = null)
        {
            SelectableTypes=0;WasConsumed=false;
            if (context < 0 || context > 3) throw new ArgumentOutOfRangeException(nameof(context));
            appearanceFlags = (appearancePresent ?? appearanceField58.HasValue) ? appearanceFlags70 ??
                throw new ArgumentNullException(nameof(appearanceFlags70)) : () => 0;
            if (currentAbilityGrades == null) return;
            SelectableTypes = 7;
            if (!LovePlusLoverDatePowerRules.HasAbilityEffect(0, currentAbilityGrades, context)) SelectableTypes &= 0xfe;
            if (!LovePlusLoverDatePowerRules.HasAbilityEffect(2, currentAbilityGrades, context)) SelectableTypes &= 0xfd;
            if (!appearanceField58.HasValue || appearanceField58 == -1 ||
                !LovePlusLoverDatePowerRules.HasAbilityEffect(1, currentAbilityGrades, context)) SelectableTypes &= 0xfb;
            // 3a51c4 clears +19 after construction, even if gates removed bits.
            WasConsumed = false;
        }

        public void Consume(uint mask) //184→3a501c
        {
            var bits = unchecked((byte)mask);
            if ((SelectableTypes & bits) == 0) return;
            WasConsumed = true;
            SelectableTypes = (byte)(SelectableTypes & ~bits);
        }

        public uint ReadAppearanceFlag(int bit)
        {
            if (bit != 0 && bit != 1 && bit != 2 && bit != 4) throw new ArgumentOutOfRangeException(nameof(bit));
            return (appearanceFlags() >> bit) & 1;
        }

        // Lifecycle owners bind queries to their current instance. This helper is
        // only for a fixed check; replacement/end must use FashionCheckContext.
        public void ConfigureQueries(NativeCommandRegistry commands)
        {
            commands.Register(183, c => ScenarioCommandResult.Completed(SelectableTypes), replace: true);
            commands.Register(184, c =>
            {
                if (c.Arguments.Count != 0) Consume(c.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(185, c => ScenarioCommandResult.Completed(ReadAppearanceFlag(0)), replace: true);
            commands.Register(187, c => ScenarioCommandResult.Completed(ReadAppearanceFlag(4)), replace: true);
            commands.Register(191, c => ScenarioCommandResult.Completed(ReadAppearanceFlag(1)), replace: true);
            commands.Register(193, c => ScenarioCommandResult.Completed(ReadAppearanceFlag(2)), replace: true);
        }
    }
}
