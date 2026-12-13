using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>ItemMaster category5: twenty pledge receipts and last item+50.
    /// Shared across modes, retained separately from category6 gift inventory.</summary>
    public sealed class LovePlusLoverPledgeState
    {
        public const uint KnownKey = 0x4c5e0000;
        private const uint OwnedKey = KnownKey + 1, LastKey = KnownKey + 2;
        private const uint All = (1u << 20) - 1;
        private readonly ScenarioGameState state;
        public LovePlusLoverPledgeState(ScenarioGameState state) =>
            this.state = state ?? throw new ArgumentNullException(nameof(state));

        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state.TryReadNativeValue(KnownKey, out _) || state.TryReadNativeValue(OwnedKey, out _) ||
                state.TryReadNativeValue(LastKey, out _))
                throw new InvalidOperationException("Pledge owner or partial history already exists.");
            state.WriteNativeValue(OwnedKey, 0); state.WriteNativeValue(LastKey, uint.MaxValue);
            state.WriteNativeValue(KnownKey, 1);
        }

        private void RequireKnown()
        {
            if (!state.TryReadNativeValue(KnownKey, out var known) || known != 1 ||
                !state.TryReadNativeValue(OwnedKey, out var owned) || !state.TryReadNativeValue(LastKey, out var rawLast))
                throw new NotSupportedException("Original pledge receipt history is unavailable in this save.");
            var last = unchecked((short)rawLast);
            if ((owned & ~All) != 0 || last < -1 || last >= 20)
                throw new NotSupportedException("Original pledge receipt history is incomplete or invalid in this save.");
        }

        public bool IsKnown =>
            state.TryReadNativeValue(KnownKey, out var known) && known == 1 &&
            state.TryReadNativeValue(OwnedKey, out _) && state.TryReadNativeValue(LastKey, out _);

        public bool IsOwned(int item)
        {
            if (item < 0 || item >= 20 || !IsKnown) return false;
            return (state.ReadNativeValue(OwnedKey) & (1u << item)) != 0;
        }

        public uint ReadOwnedMask() => IsKnown ? state.ReadNativeValue(OwnedKey) & All : 0u;

        internal void RestoreImported(uint ownedMask, short lastItem)
        {
            state.WriteNativeValue(OwnedKey, ownedMask & All);
            state.WriteNativeValue(LastKey, lastItem >= -1 && lastItem < 20 ? unchecked((uint)(short)lastItem) : uint.MaxValue);
            state.WriteNativeValue(KnownKey, 1);
        }

        public uint Select(Func<uint, uint> random)
        {
            RequireKnown();
            var owned = state.ReadNativeValue(OwnedKey);
            var last = unchecked((short)state.ReadNativeValue(LastKey));
            var candidates = new List<uint>();
            //48f608 visits descending IDs, then makes exactly one bounded draw.
            for (var item = 19; item >= 0; item--)
                if ((owned & (1u << item)) == 0 && last != item) candidates.Add((uint)item);
            var index = random((uint)candidates.Count);
            return candidates.Count == 0 || index >= candidates.Count ? 0 : candidates[(int)index];
        }

        public void Acquire(int item)
        {
            if (item < 0 || item >= 20) return;
            RequireKnown();
            var owned = state.ReadNativeValue(OwnedKey) | (1u << item);
            //48f730 clears only ownership after the twentieth distinct receipt;
            //the last received item still prevents an immediate repeat.
            state.WriteNativeValue(OwnedKey, owned == All ? 0u : owned);
            state.WriteNativeValue(LastKey, (uint)item);
        }

        /// <summary>913's category5 business tail, after the host's actual
        /// Process/Master/replay/arity gates. Check the COMPLETE item word
        /// before any signed16 conversion; a large ID must not wrap into0..19.
        /// Selection890 and reward893 remain separate operations.</summary>
        public void AcquireCategory5(uint item)
        {
            if (item >= 20) return;
            Acquire((int)item);
        }

        //7b78b4's final signed halfword. Text variants in the same twenty
        //eight-byte rows are item, item+20 and item+40 (TRB040c).
        public static uint Feeling(int item) => item < 0 || item >= 20 ? 0u : item < 5 ? 8u : item < 10 ? 5u : 3u;

        public static void ConfigureSelectionQuery(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(890, c => ScenarioCommandResult.Completed(
                new LovePlusLoverPledgeState(c.GameState).Select(c.GameState.NextRandom)), replace: true);
        }

        public static void Configure(NativeCommandRegistry commands, Action<int, string> setText,
            Func<int> currentGirl, LovePlusFriendMailTextCatalog text = null)
        {
            ConfigureSelectionQuery(commands);
            commands.Register(893, context => ScenarioCommandResult.Completed(context.Arguments.Count == 0 ? 0u :
                Feeling(unchecked((short)context.RequireLastArgument()))), replace: true);
            commands.TryGetHandler(913, out var otherAcquisition);
            commands.Register(913, context =>
            {
                var n = context.Arguments.Count;
                if (n < 2 || (context.RequireLastArgument() & 255) != 5) return otherAcquisition(context);
                new LovePlusLoverPledgeState(context.GameState).AcquireCategory5(context.RequireArgument(n - 2));
                return ScenarioCommandResult.Completed((uint)n);
            }, replace: true);
            commands.TryGetHandler(967, out var otherText);
            commands.Register(967, context =>
            {
                if (LovePlusItemNameTextCommands.TryGetBoundInputs(context.Runtime, out _))
                    return LovePlusItemNameTextCommands.Execute(context);
                var n = context.Arguments.Count;
                if (n < 3 || (context.RequireArgument(n - 2) & 255) != 5) return otherText(context);
                var item = unchecked((int)context.RequireArgument(n - 3));
                if (item < 0 || item >= 20) return ScenarioCommandResult.Completed((uint)n);
                var mode = n >= 4 ? unchecked((short)context.RequireArgument(n - 4)) : currentGirl();
                if (setText == null) throw new NotSupportedException("Pledge text requires its conversation owner.");
                //Invalid variants still write the original empty stack buffer.
                var value = mode < 0 || mode >= 3 ? string.Empty :
                    (text ?? LovePlusFriendMailTextCatalog.LoadFromResources()).Resolve(0x040c, item + mode * 20);
                setText(unchecked((byte)context.RequireLastArgument()), value);
                return ScenarioCommandResult.Completed((uint)n);
            }, replace: true);
        }
    }
}
