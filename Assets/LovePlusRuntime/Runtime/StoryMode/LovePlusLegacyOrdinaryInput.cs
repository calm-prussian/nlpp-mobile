using System;

namespace LovePlus.Scenario
{
    /// <summary>D2/AnyTimeSkinshipProcess callbacks566de4/567098 and child55fe50.
    /// Gesture recognition and scene ownership are supplied by the caller.
    /// A request is an input, never permission to bypass the ScriptProcess interrupt.</summary>
    public sealed class LovePlusLegacyOrdinaryInput
    {
        private static readonly byte[] Regions = { 0, 1, 2, 15, 15, 15, 8, 11, 12, 4, 4, 4, 3, 3, 9, 9, 5, 5, 10, 10, 6, 6, 7, 7 };
        public byte Action { get; private set; }
        public byte Axis { get; private set; }
        public bool GestureReset { get; private set; }
        public byte Mode { get; private set; }
        public byte PreviousMode { get; private set; }
        public byte EntryResult { get; private set; }
        public byte EntryCountdown { get; private set; }

        public readonly struct Request
        {
            public readonly byte Mode, Action, Axis, Region, Variant;
            public Request(byte mode, byte action, byte axis, byte region, byte variant)
            { Mode = mode; Action = action; Axis = axis; Region = region; Variant = variant; }
        }

        // The constructor also supports a captured original child. No points
        // are seeded by this input controller.
        public LovePlusLegacyOrdinaryInput(byte mode = 0, byte previousMode = 0, byte countdown = 0,
            byte entryResult = 0, byte action = 0, byte axis = 0)
        {
            Mode = mode; PreviousMode = previousMode; EntryCountdown = countdown;
            EntryResult = entryResult; Action = action; Axis = axis;
        }
        public bool Tap(int rawRegion, short nativeY, byte mode19, out Request request)
        {
            GestureReset = false;
            request = default;
            if (mode19 == 0)
            {
                if (nativeY < -50) return false;
                Action = 3; Axis = 1;
            }
            else if (mode19 == 2 || mode19 == 3) { Action = 3; Axis = 0; }
            else return false;
            request = Capture(rawRegion, mode19);
            return true;
        }
        public bool Held(int rawRegion, byte gesture, bool enabled, bool active, byte mode19, out Request request)
        {
            GestureReset = false;
            request = default;
            if (!enabled || !active) return false;
            switch (gesture)
            {
                case 2: Action = 7; Axis = 0; break;
                case 7: Action = 11; Axis = 3; break;
                case 8: Action = 5; Axis = TouchAxis(rawRegion); break;
                case 9: Action = 4; Axis = TouchAxis(rawRegion); break;
                default: return false;
            }
            if (mode19 == 1 || mode19 > 3) return false;
            if (mode19 == 2 || mode19 == 3) Axis = 0;
            request = Capture(rawRegion, mode19);
            GestureReset = true;
            return true;
        }
        // Capture is the start of566378, after the virtual input callback.
        // Mode19 changes the FEE request type without changing child+1.
        public Request Capture(int rawRegion, byte mode19)
        {
            var action = Action;
            if (rawRegion == 8 || rawRegion == 16 || rawRegion == 17)
            {
                if (action == 3) action = 10;
                else if (action == 4 || action == 5) action = 11;
            }
            var mode = mode19 == 1 ? (byte)6 : mode19 == 2 || mode19 == 3 ? (byte)7 : Mode;
            return new Request(mode, action, Axis, MapRegion(rawRegion), Variant(rawRegion));
        }
        public bool TryEnter(bool liveOwner, byte inputMode, byte mode19)
        {
            //55fe50 is called only after selection and the parent scene gates.
            //A true result requests the ordinary interaction script; it does
            //not mean a kiss or that its startup has finished.
            if (Mode >= 1 && Mode <= 4) { EntryResult = 0; return false; }
            if (Axis == 3) return false;
            if (PreviousMode != inputMode) { Mode = 0; EntryCountdown = 0; }
            PreviousMode = inputMode;
            EntryResult = 1;
            if (mode19 != 0 || Action == 2 || Action >= 14 && Action <= 37) return false;
            EntryCountdown = 12;
            if (!liveOwner) return false;
            Mode = inputMode;
            return true;
        }
        //5602b4 consumes one draw even when the preferred mode is retained.
        //72fadc supplies person-eyes0 when the downloaded-map override is active.
        public static byte SelectInputMode(byte mappedRegion, uint personEyes, bool mapEyeOverride,
            Func<ushort, uint> randomBelow)
        {
            if (randomBelow == null) throw new ArgumentNullException(nameof(randomBelow));
            if (mapEyeOverride) personEyes = 0;
            var inner = mappedRegion >= 1 && mappedRegion <= 4;
            uint penalty = personEyes == 1 ? 10u : inner ? (personEyes == 0 ? 5u : 20u) : (personEyes == 0 ? 20u : 5u);
            var change = 100u - penalty < randomBelow(100);
            return inner != change ? (byte)2 : (byte)1;
        }
        public static byte MapRegion(int rawRegion) => rawRegion > 0 && rawRegion < Regions.Length ? Regions[rawRegion] : (byte)0;
        public static byte Variant(int region) => region == 7 ? (byte)1 : region >= 10 && region <= 23 ? (byte)(region % 2 == 0 ? 2 : 3) : (byte)0;
        private static byte TouchAxis(int region) => region == 8 || region == 16 || region == 17 ? (byte)3 : (byte)1;
    }
}
