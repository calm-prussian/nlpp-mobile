using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original 35c2c8 MapParam label lookup and 3e846c's text slots.
    /// The shared TRB reader provides localized strings, never inferred map names.</summary>
    public sealed class LovePlusLoverDateTextScope : IDisposable
    {
        //code.bin7de222: twenty-two six-byte MapParam rows, field+4.
        private static readonly ushort[] SubmapCategories =
        {
            789, 790, 1283, 773, 1285, 774, 775, 779, 791, 780, 1290,
            777, 778, 792, 776, 782, 784, 783, 785, 786, 781, 793
        };
        private readonly LovePlusFriendMailTextCatalog text;
        private LovePlusDialogueTextResolver.DynamicScope scope;
        private LovePlusDialogueTextResolver resolver;
        private readonly LovePlusScriptTextBank bank;
        private readonly bool ownsBank;
        public bool UsesSharedNativeBank => !ownsBank;
        public bool IsDisposed => scope == null;
        public LovePlusLoverDateTextScope(LovePlusDialogueTextResolver resolver, LovePlusFriendMailTextCatalog text,
            LovePlusScriptTextBank sharedBank = null)
        {
            this.text = text ?? throw new ArgumentNullException(nameof(text));
            this.resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            bank = sharedBank ?? new LovePlusScriptTextBank();
            ownsBank = sharedBank == null;
            if (bank.IsRetired) throw new ObjectDisposedException(nameof(sharedBank));
            scope = resolver.CreateDynamicScope();
            try { BindValues(scope); }
            catch { scope.Dispose(); scope = null; throw; }
            bank.Changed += BindSlot;
            bank.Retired += Dispose;
        }
        public void Rebind(LovePlusDialogueTextResolver value)
        {
            if (scope == null) throw new ObjectDisposedException(nameof(LovePlusLoverDateTextScope));
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (ReferenceEquals(resolver, value)) return;
            var replacement = value.CreateDynamicScope();
            try
            {
                BindValues(replacement);
            }
            catch { replacement.Dispose(); throw; }
            scope.Dispose(); scope = replacement; resolver = value;
        }
        private void BindValues(LovePlusDialogueTextResolver.DynamicScope target)
        {
            var tokens = new string[LovePlusScriptTextBank.SlotCount];
            for (var slot = 0; slot < tokens.Length; slot++) tokens[slot] = text.Resolve(0x200, slot);
            target.SetNativeSlotOrder(tokens);
            for (var slot = 0; slot < LovePlusScriptTextBank.SlotCount; slot++)
                if (bank.TryReadObservation(slot, out var value)) BindSlot(target, slot, value);
            //The profile's current name is not evidence for an unobserved
            //proposal. Do not write this absence into the shared native bank.
            if (!ownsBank && !bank.TryReadObservation(5, out _)) target.SetUnavailable(text.Resolve(0x200, 5));
        }
        private void BindSlot(int slot)
        {
            if (scope != null && bank.TryReadObservation(slot, out var value)) BindSlot(scope, slot, value);
        }
        private void BindSlot(LovePlusDialogueTextResolver.DynamicScope target, int slot, string value)
        {
            if (slot == 0 || slot == 3) target.SetLiteral(text.Resolve(0x200, slot), value, value == null);
            else if (value == null) target.SetUnavailable(text.Resolve(0x200, slot));
            else target.Set(text.Resolve(0x200, slot), value);
        }
        public static bool TryMapResource(int map, out ushort category, out int index)
        {
            category = 0x301; index = -1;
            if (map >= 1 && map <= 21) index = map;
            else if (map >= 101 && map <= 117) index = map - 77;
            else if (map >= 201 && map <= 218) index = map - 158;
            else if (map >= 301 && map <= 318) index = map - 238;
            else if (map >= 401 && map <= 416) index = map - 318;
            else if (map >= 501 && map <= 507) index = map - 400;
            else if (map >= 601 && map <= 615) index = map - 491;
            else if (map >= 10000 && map < 12103 && map % 100 != 0)
            {
                category = SubmapCategories[(map - 10000) / 100];
                index = map % 100 - 1;
            }
            return index >= 0 && category != 0;
        }
        public string ResolveMap(int map)
        {
            if (!TryMapResource(map, out var category, out var index)) return string.Empty;
            return text.Resolve(category, index);
        }
        private void SetSlot(int slot, string value)
        {
            if (scope == null) throw new ObjectDisposedException(nameof(LovePlusLoverDateTextScope));
            bank.Write(slot, value);
        }
        public void SetNativeSlot(int slot, string value) => SetSlot(slot, value);
        public void SetNativeSlotUnavailable(int slot)
        {
            if (scope == null) throw new ObjectDisposedException(nameof(LovePlusLoverDateTextScope));
            bank.SetUnavailable(slot);
        }
        public void SetSpotLabels(IReadOnlyList<short> maps)
        {
            if (maps == null) throw new ArgumentNullException(nameof(maps));
            if (maps.Count > 6) throw new ArgumentOutOfRangeException(nameof(maps));
            //3ada7c writes only the selected count; later shorter menus retain
            //higher slots. Shared scopes retain only observed writes from the
            //same verified native text owner.
            for (var i = 0; i < maps.Count; i++) SetSlot(24 + i, ResolveMap(maps[i]));
        }
        //5d39b4/5d3200 read the appointment owner's +58 main map, not the
        //current background or the currently selected subspot.
        public void SetAppointmentMap(int map) => SetSlot(19, ResolveMap(map));
        //5d3ae0:364468 maps system10001/10015 to303/1 and303/15.
        //The proposal noun is independent of5d3200's ticket noun below.
        public void SetAppointmentProposal(int map)
        {
            var schoolArea = map >= short.MinValue && map <= short.MaxValue &&
                LovePlusMapAreaRules.Area(unchecked((uint)map)) == 0;
            SetSlot(18, text.Resolve(0x303, schoolArea ? 15 : 1));
            SetAppointmentMap(map);
        }
        //5d3200 publishes the destination noun, actual map and category2 ticket
        //name in that order. These are original text slots, not UI menu labels.
        public void SetExtraDateTicket(int ticket, int map)
        {
            if (map != LovePlusLoverExtraDateRules.Spot(ticket))
                throw new ArgumentException("Ticket and appointment map do not match.");
            SetSlot(18, text.Resolve(0x303, map >= 1 && map <= 21 ? 31 : 17));
            SetAppointmentMap(map);
            SetSlot(24, text.Resolve(0x400, ticket));
        }
        //3f46f8 case2 calls3f144c before VM start. Both current and non-current
        //date/time slots use ScriptProcess+50, with hour-only formatting.
        public void SetStageClock(LovePlusLoverDateStageRules.Clock clock)
        {
            var month = clock.month >= 1 && clock.month <= 12 ? clock.month : 1;
            var day = clock.day >= 1 && clock.day <= 31 ? clock.day : 1;
            var weekday = clock.weekday <= 6 ? clock.weekday : 0;
            var hour = clock.hour <= 23 ? clock.hour : 0;
            SetSlot(14, text.Resolve(0x103, month - 1));
            SetSlot(10, text.Resolve(0x103, month - 1));
            SetSlot(15, text.Resolve(0x102, day - 1));
            SetSlot(11, text.Resolve(0x102, day - 1));
            SetTime(17, hour, 0, 0);
            SetTime(13, hour, 0, 0);
            SetSlot(16, text.Resolve(0x104, weekday));
            SetSlot(12, text.Resolve(0x104, weekday));
            SetProgrammeTitles(clock);
        }

        private void SetProgrammeTitles(LovePlusLoverDateStageRules.Clock clock)
        {
            for (var channel = 0; channel < 2; channel++)
            {
                var value = LovePlusLoverSpotProgrammes.Raw(clock, channel + 2);
                SetSlot(20 + channel, (uint)value < 12 ? text.Resolve(0x207, value) : string.Empty);
            }
            var live = LovePlusLoverSpotProgrammes.Raw(clock, 1);
            var hall = LovePlusLoverSpotProgrammes.Raw(clock, 0);
            SetSlot(22, text.Resolve(0x206, (uint)live <= 13 ? live : 4));
            SetSlot(23, text.Resolve(0x205, (uint)hall <= 11 ? hall : 1));
        }
        //Native122 completion reads the appointment owner's +50 date and calls
        //3e834c(month,0)/3e6f18(day,0). It leaves weekday and current date alone.
        public void SetAppointmentDate(DateTime date)
        {
            SetSlot(10, text.Resolve(0x103, date.Month - 1));
            SetSlot(11, text.Resolve(0x102, date.Day - 1));
        }
        public void SetAppointmentTime(int hour, int minute, int format = 0) => SetTime(13, hour, minute, format);
        public void SetCurrentTime(int hour, int minute, int format = 0) => SetTime(17, hour, minute, format);
        private void SetTime(int slot, int hour, int minute, int format)
        {
            if (hour < 0 || hour >= 24 || minute < 0 || minute >= 60) throw new ArgumentOutOfRangeException();
            var result = text.Resolve(0x101, hour + (format == 1 ? 24 : format == 2 ? 48 : 0));
            if (minute > 0)
            {
                if (minute >= 10) result += text.Resolve(0x100, minute / 10);
                result += text.Resolve(0x100, minute % 10) + text.Resolve(0x102, 66);
            }
            SetSlot(slot, result);
        }
        public void Dispose()
        {
            bank.Changed -= BindSlot;
            bank.Retired -= Dispose;
            scope?.Dispose(); scope = null; resolver = null;
            if (ownsBank) bank.Dispose();
        }
    }
}
