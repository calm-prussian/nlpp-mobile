using System;
namespace LovePlus.Scenario
{
    /// <summary>4c71f0 after the original completion notice. This is only the
    /// transaction mutation; its caller still must complete task70 publication.</summary>
    public static class LovePlusLoverTravelReturn
    {
        //4c6164(3):295fa4's group is0x34;7d4e04 row3
        //contains layout1/item5. The item is not the group number.
        public const int CompletionNoticeDialogGroup = 0x34;
        public const int CompletionNoticeItem = 5;
        public const int CompletionNoticeLayout = 1;
        public static int CompletionNoticeTextIndex =>
            LovePlusLplusPresentation.DialogTextIndex(CompletionNoticeDialogGroup, CompletionNoticeItem);
        public const uint MailClockKnownKey = 0x4c4d0420;
        public const uint MailNormalClockKey = MailClockKnownKey + 1;
        public const uint MailAlternateClockKey = MailClockKnownKey + 3;
        public const uint PlayerClockKnownKey = 0x4c540020;
        public const uint PlayerClockValueKey = PlayerClockKnownKey + 1;
        private static readonly DateTime Epoch = new DateTime(2000,1,1);
        public static DateTime Deadline(DateTime departure) => departure.Date.AddDays(1).AddHours(21); //72e920
        public static bool CanReturn(uint day, ulong firstToken) => day >= 2 && firstToken == 0; //4c61e4
        public static bool TryReadMailClock(ScenarioGameState state, bool alternate, out DateTime clock) =>
            TryRead(state, MailClockKnownKey, alternate ? 2u : 1u, alternate ? MailAlternateClockKey : MailNormalClockKey, out clock);
        public static bool TryReadPlayerClock(ScenarioGameState state, out DateTime clock) =>
            TryRead(state, PlayerClockKnownKey, 1, PlayerClockValueKey, out clock);
        public static void Apply(ScenarioGameState state, LovePlusLoverAppearanceState appearance,
            LovePlusLoverTravelState archive, int girl, int index, int kind, DateTime departure,
            bool mailManagerPresent, bool mailRootPresent, bool alternateMailBank, bool playerDateOwnerPresent)
        {
            if(state == null || appearance == null || archive == null)throw new ArgumentNullException();
            //Validate all record identities before any part of the boundary is written.
            var record=archive.Record(girl,index);
            if(record.status != 1 || record.kind != kind)throw new InvalidOperationException("Travel completion has no matching active archive.");
            var clock=Deadline(departure);
            state.WriteBitFlag(0x0400069c,1);
            state.WriteU8Flag(0x0400083b,0);state.WriteU8Flag(0x0400088f,3);
            if(kind>=1 && kind<=3)
            {
                var key=0x04000885u+(uint)kind;
                state.WriteU8Flag(key,Math.Min(255u,state.ReadU8Flag(key)+1));
            }
            appearance.special_clothing_322=-1;appearance.special_clothing_variant_324=0;
            archive.MarkCompleted(girl,index);
            if(mailManagerPresent)
            {
                if (mailRootPresent)
                {
                    state.WriteU8Flag(0x0400088e,8);
                    Write(state,MailClockKnownKey,alternateMailBank?2u:1u,alternateMailBank?MailAlternateClockKey:MailNormalClockKey,clock);
                    if (!alternateMailBank) LovePlusLoverResultMailDelivery.ObserveTravelReturnClock(state, clock);
                }
                state.WriteBitFlag(0x0400069e,0);
            }
            if(playerDateOwnerPresent)Write(state,PlayerClockKnownKey,1,PlayerClockValueKey,clock);
        }
        private static void Write(ScenarioGameState state,uint known,uint mask,uint key,DateTime clock)
        {
            var raw=unchecked((ulong)((clock.Ticks-Epoch.Ticks)/TimeSpan.TicksPerMillisecond));
            state.WriteNativeValue(key,(uint)raw);state.WriteNativeValue(key+1,(uint)(raw>>32));
            state.WriteNativeValue(known,state.ReadNativeValue(known)|mask);
        }
        private static bool TryRead(ScenarioGameState state,uint known,uint mask,uint key,out DateTime clock)
        {
            clock=default;
            if((state.ReadNativeValue(known)&mask)==0 || !state.TryReadNativeValue(key,out var low) ||
                !state.TryReadNativeValue(key+1,out var high))return false;
            var raw=unchecked((long)((ulong)low|((ulong)high<<32)));
            clock=Epoch.AddTicks(checked(raw*TimeSpan.TicksPerMillisecond));return true;
        }
    }
}
