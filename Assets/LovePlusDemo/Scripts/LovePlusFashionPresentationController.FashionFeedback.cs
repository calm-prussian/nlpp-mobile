using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController
    {
        /// <summary>One actual logical Fashion record, independent of the
        /// committed Actor descriptor. Unknown producer fields stay unknown.</summary>
        public sealed class RawView
        {
            private readonly Func<LovePlusCoordinateAppearance> descriptor;
            private readonly Func<LovePlusCoordinateAppearance> temporary;
            private Action<bool> writePreferredStyle;
            internal short? field58;
            internal uint? flags70;
            internal byte? context;
            internal bool? preferredStyleSatisfied;

            internal RawView(Func<LovePlusCoordinateAppearance> descriptor,
                Func<LovePlusCoordinateAppearance> temporary)
            {
                this.descriptor = descriptor; this.temporary = temporary;
                //4223c8: these are observed constructor values, rather than
                //defaults inferred from a missing renderer or old save.
                field58 = -1; flags70 = 0; context = 0;
                preferredStyleSatisfied = false;
            }
            public LovePlusCoordinateAppearance Descriptor => descriptor();
            public LovePlusCoordinateAppearance Temporary => temporary()?.Copy();
            public short? Field58 => field58;
            public uint? Flags70 => flags70;
            public byte? Context => context;
            public bool? PreferredStyleSatisfied => preferredStyleSatisfied;
            public void SetPreferredStyleSatisfied(bool value)
            {
                if (!preferredStyleSatisfied.HasValue)
                    throw new NotSupportedException("Original Fashion+87 has no observed producer.");
                preferredStyleSatisfied = value;
                writePreferredStyle?.Invoke(value);
            }
            internal void BindPreferredStyle(bool value, Action<bool> write)
            { preferredStyleSatisfied = value; writePreferredStyle = write; }
        }

        //Observation alone never allocates the native423c28 child. A manager
        //whose real selector is called can use the explicit Ensure method.
        public RawView CaptureFashionFeedbackRaw(uint girl) => girl < states.Length
            ? states[girl].FashionFeedback : null;

        public RawView EnsureFashionFeedbackRaw(uint girl)
        {
            if (girl >= states.Length) return null;
            InitializeCharacter(girl);
            return states[girl].FashionFeedback;
        }

        //3ebb1c consumes Process+19c into its local descriptor and sends it
        //to C2, without413150/421060. The enclosing native33 still commits
        //once, using this publication view rather than changing raw Fashion.
        public void ApplyArchivedDatePresentation(uint girl, LovePlusCoordinateAppearance appearance)
        {
            if (appearance == null) throw new ArgumentNullException(nameof(appearance));
            InitializeCharacter(girl);
            RequireState(girl).PendingArchivedPresentation = appearance.Copy();
        }

        private static void InitializeFashionFeedbackRaw(CharacterState state)
        {
            state.FashionFeedback ??= new RawView(() => CaptureCoordinateDescriptor(state),
                () => state.CoordinateHistory.Temporary);
        }

        private static void ObservePreparedFashionFeedback(CharacterState state,
            LovePlusLoverDateCoordinate.Result result, uint context)
        {
            InitializeFashionFeedbackRaw(state);
            var raw = state.FashionFeedback;
            raw.context = unchecked((byte)context);
            //Only the real coordinate producer carries these fields. A
            //legacy Visible-only Prepared is insufficient evidence of zero.
            raw.field58 = result == null ? null : (short?)unchecked((short)result.AccessoryToCheck);
            raw.flags70 = result == null ? null : (uint?)result.ChangeFlags;
            //419320 only the Date3/22 branch writes+87 through41aef0.
            //Other contexts preserve that independent field.
        }

        private static void ObserveUntrackedFashionCoordinate(CharacterState state, uint context)
        {
            InitializeFashionFeedbackRaw(state);
            state.FashionFeedback.context = unchecked((byte)context);
            state.FashionFeedback.field58 = null;
            state.FashionFeedback.flags70 = null;
        }
    }
}
