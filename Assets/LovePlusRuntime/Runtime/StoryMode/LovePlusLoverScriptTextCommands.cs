using System;
using System.Text;

namespace LovePlus.Scenario
{
    /// <summary>Actual ScriptProcess text/data owners for102 and764/765.
    /// Null presence is unknown; false is proved native pointer absence.</summary>
    public sealed class LovePlusLoverScriptTextCommands : IDisposable
    {
        public const uint BandFlag = 0x02000019;
        private readonly ScenarioRuntime runtime;
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverDateTextScope scope;
        private readonly LovePlusFriendMailTextCatalog text;
        private readonly bool processPresent;
        private readonly bool? playerPresent, flagOwnerPresent, settingsPresent;
        private readonly bool flagStoragePresent;
        private readonly byte? replay;
        private readonly bool readOnlyReplay;
        private bool disposed;

        public LovePlusLoverScriptTextCommands(ScenarioRuntime runtime, LovePlusLoverDateTextScope scope,
            LovePlusFriendMailTextCatalog text, bool processPresent, bool? playerPresent, byte? replay,
            bool? flagOwnerPresent, bool? settingsPresent, bool flagStoragePresent = true, bool readOnlyReplay = false)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            state = runtime.GameState;
            this.scope = scope; this.text = text;
            this.processPresent = processPresent; this.playerPresent = playerPresent;
            this.replay = replay; this.flagOwnerPresent = flagOwnerPresent;
            this.settingsPresent = settingsPresent; this.flagStoragePresent = flagStoragePresent;
            this.readOnlyReplay = readOnlyReplay;
        }
        public bool CanWriteFirstPerson => !disposed && processPresent && !readOnlyReplay && replay == 0 && playerPresent == true;

        private void RequireAlive()
        {
            if (disposed || scope != null && scope.IsDisposed)
                throw new ObjectDisposedException(nameof(LovePlusLoverScriptTextCommands));
        }

        public bool TryReadBand(out byte band)
        {
            RequireAlive(); band = 0;
            if (!processPresent) return true;
            if (!flagOwnerPresent.HasValue) return false;
            if (flagOwnerPresent.Value)
                return !flagStoragePresent || state.TryReadU8Flag(BandFlag, out band);
            if (!settingsPresent.HasValue) return false;
            if (!settingsPresent.Value) return true;
            return state.SharedBandSettings != null && state.SharedBandSettings.TryRead(out band);
        }

        public void InitializeBandText()
        {
            RequireAlive();
            if (scope == null) return;
            if (TryReadBand(out var band))
            {
                if (band <= 3) PublishBand(band);
            }
            else scope.SetNativeSlotUnavailable(31);
        }

        private void PublishBand(byte band)
        {
            if (scope != null) scope.SetNativeSlot(31, text == null ? string.Empty : text.Resolve(0x208, band));
        }

        private void WriteBand(byte band)
        {
            if (!processPresent || band > 3) return;
            //Unknown owner attachment cannot be silently dropped. Old unknown
            //values are different: an actual complete write observes this byte.
            if (!flagOwnerPresent.HasValue || !settingsPresent.HasValue)
                throw new NotSupportedException("Band writer needs its actual flag and Shared settings attachment.");
            if (flagOwnerPresent.Value && flagStoragePresent) state.WriteU8Flag(BandFlag, band);
            try { PublishBand(band); }
            finally { if (settingsPresent.Value) state.ObserveSharedBandWrite(band); }
        }

        //Gallery state11 invokes3ee48c before starting the VM. Share its exact
        //0..3 gate with764; a saved255 must leave the private U8/text unchanged.
        internal void RestoreBand(byte band)
        {
            RequireAlive();
            WriteBand(band);
        }

        private void WriteFirstPerson(byte value)
        {
            if (!processPresent) return;
            if (readOnlyReplay) return;
            if (!replay.HasValue) throw new NotSupportedException("Original first-person replay gate is unavailable.");
            if (replay.Value != 0) return;
            if (!playerPresent.HasValue) throw new NotSupportedException("Original first-person Player owner is unavailable.");
            if (!playerPresent.Value) return;
            LovePlusLoverPlayerNameSession.WriteFirstPerson(state, value);
            if (scope == null) return;
            if (LovePlusLoverPlayerNameSession.TryReadFirstPerson(state, out var actual))
                scope.SetNativeSlot(3, text == null ? string.Empty : text.Resolve(0x201, actual));
            else scope.SetNativeSlotUnavailable(3);
        }

        public ScenarioCommandResult Execute(NativeCommandContext command)
        {
            RequireAlive();
            if (!ReferenceEquals(command.Runtime, runtime)) throw new InvalidOperationException("Text command belongs to another VM.");
            var count = (uint)command.Arguments.Count;
            switch (command.Operation.function_id)
            {
                case 703:
                    if (count != 3) return ScenarioCommandResult.Completed(count);
                    var slot = unchecked((byte)command.RequireLastArgument());
                    //3e846c ignores slots outside the actual44-entry bank.
                    if (slot >= 44) return ScenarioCommandResult.Completed(count);
                    if (scope == null || text == null)
                        throw new NotSupportedException("Native703 requires the actual TRB and replacement text bank.");
                    var category = unchecked((ushort)command.RequireArgument(1));
                    var item = unchecked((ushort)command.RequireArgument(0));
                    var replacement = text.Resolve(category, item);
                    //40fa88 owns a255-byte C string. The actual TRB decoder
                    //returns an empty string on insufficient capacity; it does
                    //not publish a truncated UTF8 sequence or an unbounded text.
                    if (Encoding.UTF8.GetByteCount(replacement) >= 255) replacement = string.Empty;
                    scope.SetNativeSlot(slot, replacement);
                    return ScenarioCommandResult.Completed(count);
                case 102:
                    if (count != 0) WriteFirstPerson(unchecked((byte)command.RequireLastArgument()));
                    return ScenarioCommandResult.Completed(count);
                case 764:
                    if (count != 0) WriteBand(unchecked((byte)command.RequireLastArgument()));
                    return ScenarioCommandResult.Completed(count);
                case 765:
                    if (!TryReadBand(out var band)) throw new NotSupportedException("Original Band query input is unavailable.");
                    return ScenarioCommandResult.Completed(band);
                default: throw new ArgumentOutOfRangeException(nameof(command));
            }
        }

        public static ScenarioCommandResult ExecuteBound(NativeCommandContext command)
        {
            var owner = command.Runtime.ScriptTextCommands;
            if (owner == null)
            {
                if (command.Operation.function_id != 765 && command.Arguments.Count == 0)
                    return ScenarioCommandResult.Completed();
                throw new NotSupportedException("Original script text/data context is not bound.");
            }
            return owner.Execute(command);
        }

        public void Dispose()
        {
            disposed = true;
            if (ReferenceEquals(runtime.ScriptTextCommands, this)) runtime.ScriptTextCommands = null;
        }
    }
}
