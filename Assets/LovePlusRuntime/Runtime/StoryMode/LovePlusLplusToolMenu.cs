using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>1f2340/1f289c menu transaction. It commits original shared fields
    /// but only queues a raw menu request; the keyword task owns its playback.</summary>
    public sealed class LovePlusLplusToolMenu : IDisposable
    {
        public enum PageKind { Main = 3, Settings = 4, Requests = 5, Games = 6,
            AlarmDays = 10, AlarmClock = 11, TimerClock = 12 }
        private readonly LovePlusLplusSharedState shared;
        private readonly LovePlusLplusTimeTools tools;
        private readonly Func<DateTime> clock;
        private readonly Action validate, settingsApplied;
        private readonly Func<bool> lowBatteryReminderAvailable;
        private readonly Func<bool> speechRecognitionAvailable;
        public bool LowBatteryReminderAvailable => lowBatteryReminderAvailable?.Invoke() ?? true;
        public bool SpeechRecognitionAvailable => speechRecognitionAvailable?.Invoke() ?? true;
        private bool disposed;
        private uint draftFlags;
        public PageKind Page { get; private set; } = PageKind.Main;
        public bool IsClosed { get; private set; }
        public bool Cancelled { get; private set; }
        public int? PendingRequestItem { get; private set; }
        public bool SosConfirmationPending { get; private set; }
        public LovePlusLplusTimeTools.AlarmDays DraftAlarmDays { get; private set; }
        public DateTime DraftClock { get; private set; }
        public bool TimerEnabled { get { RequireOpen(); return tools.TimerEnabled; } }

        public LovePlusLplusToolMenu(LovePlusLplusSharedState shared, LovePlusLplusTimeTools tools,
            Func<DateTime> clock, Action settingsApplied = null, Action validate = null,
            Func<bool> lowBatteryReminderAvailable = null, Func<bool> speechRecognitionAvailable = null)
        {
            this.shared = shared ?? throw new ArgumentNullException(nameof(shared));
            this.tools = tools ?? throw new ArgumentNullException(nameof(tools));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.settingsApplied = settingsApplied; this.validate = validate;
            this.lowBatteryReminderAvailable = lowBatteryReminderAvailable;
            this.speechRecognitionAvailable = speechRecognitionAvailable;
        }
        public IReadOnlyList<int> Items()
        {
            RequireOpen();
            return LovePlusLplusToolRows.MenuRows.Where(row => row[0] == (int)Page &&
                ItemAvailable(row[1])).Select(row => row[1]).ToArray();
        }
        public bool ItemAvailable(int item)
        {
            RequireOpen();
            bool Feature(uint mask) => shared.ReadBits(0x58, mask, 1) != 0;
            return item switch
            {
                2 => ItemAvailable(24) || ItemAvailable(25) || ItemAvailable(26) || ItemAvailable(27),
                4 => Feature(1), 11 => Feature(2),
                12 => Feature(4), 13 => Feature(8),
                25 => Feature(0x10), 26 => Feature(0x20),
                27 => Feature(0x40), _ => true
            };
        }
        public static bool SupportsSelection(int item) => true;

        public void Select(int rawItem)
        {
            RequireOpen();
            if (!Items().Contains(rawItem) || !SupportsSelection(rawItem)) throw new InvalidOperationException("This L+ menu item is unavailable.");
            switch (Page)
            {
                case PageKind.Main:
                    switch (rawItem)
                    {
                        case 0: draftFlags = shared.ReadBits(0x30, 0x1f00000); Page = PageKind.Settings; break;
                        case 1: Page = PageKind.Requests; break;
                        case 2: Page = PageKind.Games; break;
                        case 4: SosConfirmationPending = true; break;
                        default: throw new ArgumentOutOfRangeException(nameof(rawItem));
                    }
                    break;
                case PageKind.Requests:
                    if (rawItem == 9)
                    { DraftClock = new DateTime(2000, 1, 1); Page = PageKind.TimerClock; }
                    else if (rawItem == 10)
                    { DraftAlarmDays = tools.SelectedAlarmDays; Page = PageKind.AlarmDays; }
                    else CloseWithRequest(rawItem);
                    break;
                case PageKind.Games: CloseWithRequest(rawItem); break;
                default: throw new InvalidOperationException("The current L+ page is not a menu.");
            }
        }
        public bool SettingEnabled(int index)
        {
            RequireOpen(); RequireSettings(index);
            return (index != 0 || SpeechRecognitionAvailable) &&
                   (index != 3 || LowBatteryReminderAvailable) &&
                   (draftFlags & (0x100000u << index)) == 0;
        }
        public void SetSettingEnabled(int index, bool enabled)
        {
            RequireOpen(); RequireSettings(index);
            if (index == 0 && enabled && !SpeechRecognitionAvailable) throw new NotSupportedException("Speech recognition is currently unavailable.");
            if (index == 3 && enabled && !LowBatteryReminderAvailable) throw new NotSupportedException("This device does not provide a battery observation.");
            var mask = 0x100000u << index;
            draftFlags = enabled ? draftFlags & ~mask : draftFlags | mask;
        }
        public void ConfirmSettings()
        {
            RequireOpen(); RequireSettings(0);
            var committed = draftFlags & 0x1f00000u;
            if (!SpeechRecognitionAvailable) committed |= 0x100000u;
            shared.ObserveBits(0x30, 0x1f00000, committed);
            settingsApplied?.Invoke(); Page = PageKind.Main;
        }
        public void SetAlarmDay(LovePlusLplusTimeTools.AlarmDays day, bool enabled)
        {
            RequireOpen(); RequirePage(PageKind.AlarmDays);
            if (day is not (LovePlusLplusTimeTools.AlarmDays.EveryDay or
                LovePlusLplusTimeTools.AlarmDays.Weekdays or LovePlusLplusTimeTools.AlarmDays.Holidays))
                throw new ArgumentOutOfRangeException(nameof(day));
            DraftAlarmDays = enabled ? DraftAlarmDays | day : DraftAlarmDays & ~day;
        }
        public void ConfirmAlarmDays()
        {
            RequireOpen(); RequirePage(PageKind.AlarmDays); tools.SetAlarmDays(DraftAlarmDays);
            if (DraftAlarmDays == LovePlusLplusTimeTools.AlarmDays.None) Page = PageKind.Requests;
            else { DraftClock = clock(); Page = PageKind.AlarmClock; }
        }
        public void SetClockFields(int hour, int minute, int second)
        {
            RequireOpen();
            if (Page != PageKind.AlarmClock && Page != PageKind.TimerClock) throw new InvalidOperationException("L+ clock page is absent.");
            DraftClock = new DateTime(DraftClock.Year, DraftClock.Month, DraftClock.Day, hour, minute, second, DraftClock.Kind);
        }
        public void ConfirmClock()
        {
            RequireOpen();
            if (Page == PageKind.AlarmClock) { tools.ConfirmAlarmTime(DraftClock); CloseWithRequest(10); }
            else if (Page == PageKind.TimerClock) { tools.ConfigureTimer(DraftClock.TimeOfDay); CloseWithRequest(9); }
            else throw new InvalidOperationException("L+ clock page is absent.");
        }
        public void ConfirmSos(bool confirmed)
        {
            RequireOpen();
            if (!SosConfirmationPending) throw new InvalidOperationException("L+ SOS confirmation is absent.");
            SosConfirmationPending = false;
            if (!confirmed) return;
            shared.ObserveBits(0x58, 1, 0, 1);
            shared.WriteI64(0x50, LovePlusLplusTimeTools.ToNative(clock()));
            CloseWithRequest(4);
        }
        public void Cancel()
        {
            RequireOpen();
            if (SosConfirmationPending) { SosConfirmationPending = false; return; }
            if (Page == PageKind.AlarmDays) { Page = PageKind.Requests; return; }
            Back();
        }
        //The common UI event param3=1 returns to state3. The clock widget does
        //not have an invented state11->state10 rollback on its cancel event.
        public void Back()
        {
            RequireOpen(); SosConfirmationPending = false;
            if (Page == PageKind.Main) { Cancelled = true; IsClosed = true; }
            else Page = PageKind.Main;
        }
        private void CloseWithRequest(int rawItem) { PendingRequestItem = rawItem; IsClosed = true; }
        private void RequireSettings(int index)
        { RequirePage(PageKind.Settings); if (index < 0 || index > 4) throw new ArgumentOutOfRangeException(nameof(index)); }
        private void RequirePage(PageKind page)
        { if (Page != page) throw new InvalidOperationException("Unexpected L+ menu page: " + Page); }
        private void RequireOpen()
        { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLplusToolMenu)); if (IsClosed) throw new InvalidOperationException("The L+ menu has closed."); validate?.Invoke(); }
        public void Dispose() => disposed = true;
    }
}
