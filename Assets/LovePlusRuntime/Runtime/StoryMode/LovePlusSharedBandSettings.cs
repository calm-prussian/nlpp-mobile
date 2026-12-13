using System;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusSharedBandSettingsSnapshot
    {
        //Only the observed +6c byte of433710 is represented. The other
        //settings arrays are not reconstructed or initialized by this view.
        public byte? band;
        [Newtonsoft.Json.JsonIgnore] public bool pending_write;
    }

    public sealed class LovePlusSharedBandSettings
    {
        private byte? band;
        private bool pendingWrite;
        private LovePlusSharedBandSettings(byte? band, bool pending = false) { this.band = band; pendingWrite = pending; }
        public bool TryRead(out byte value) { value = band ?? 0; return band.HasValue; }
        public void ObserveWrite(byte value) { band = value; pendingWrite = true; }
        public void MarkSaved() { pendingWrite = false; }
        public LovePlusSharedBandSettingsSnapshot Capture() => new LovePlusSharedBandSettingsSnapshot { band = band, pending_write = pendingWrite };
        public static LovePlusSharedBandSettings Restore(LovePlusSharedBandSettingsSnapshot snapshot)
            => snapshot == null ? null : new LovePlusSharedBandSettings(snapshot.band, snapshot.pending_write);
        internal static LovePlusSharedBandSettings NativeConstructor() => new LovePlusSharedBandSettings(0);
        internal static LovePlusSharedBandSettings ObservedWrite(byte value) => new LovePlusSharedBandSettings(value, true);
    }
}
