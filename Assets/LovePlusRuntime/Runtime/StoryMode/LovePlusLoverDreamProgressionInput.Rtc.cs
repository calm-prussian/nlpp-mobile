namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDreamProgressionInput
    {
        //Explicit storage adapter outcome. Null is unbound, not native absence.
        public bool? StorageTaskPresent { get; set; }
        public sbyte? StorageTaskError { get; set; }
        //Explicit known pointer absence is distinct from an incomplete save.
        //Null derives presence only from an actual available appointment owner.
        public bool? AppointmentOwnerPresent { get; set; }

        private bool TryReadRtc(LovePlusLoverDreamField field, int index, out long value)
        {
            value = 0;
            switch (field)
            {
                case LovePlusLoverDreamField.AppointmentOwnerPresent:
                    if (AppointmentOwnerPresent.HasValue)
                    { value = AppointmentOwnerPresent.Value ? 1 : 0; return true; }
                    if ((AppointmentOwner ?? progression.LoverMode.Appointments) == null) return false;
                    value = 1; return true;
                case LovePlusLoverDreamField.AppointmentDraftDateTicks:
                    var draftOwner = AppointmentOwner ?? progression.LoverMode.Appointments;
                    if (AppointmentOwnerPresent == false || draftOwner == null || !draftOwner.Draft.TryReadNativeDate(out var draftDate)) return false;
                    value = draftDate.Ticks; return true;
                case LovePlusLoverDreamField.Owner28ClockTotal10:
                    if (scenarioState == null || !new LovePlusLoverStatisticsState(scenarioState).TryReadClockTotal(0x10, out var total)) return false;
                    value = total; return true;
                case LovePlusLoverDreamField.AppointmentSlot3Status:
                case LovePlusLoverDreamField.AppointmentSlot3DateTicks:
                    var owner = AppointmentOwner ?? progression.LoverMode.Appointments;
                    if (AppointmentOwnerPresent == false || owner == null) return false;
                    var record = owner.Record(3);
                    if (field == LovePlusLoverDreamField.AppointmentSlot3Status)
                    {
                        if (!record.TryReadNativeStatus(out var status)) return false;
                        value = status; return true;
                    }
                    if (!record.Date.HasValue) return false;
                    value = record.Date.Value.Ticks; return true;
                case LovePlusLoverDreamField.PlayerBirthdayMonthDaySum:
                    if (playerProfile == null) return false;
                    value = playerProfile.BirthMonth + playerProfile.BirthDay; return true;
                case LovePlusLoverDreamField.DownloadedSpotEventMatch:
                    if (scenarioState == null || !new LovePlusDownloadedSpotEventState(scenarioState).TryHasEvent(index, out var hasEvent)) return false;
                    value = hasEvent ? 1 : 0; return true;
                case LovePlusLoverDreamField.StorageTaskPresent:
                    if (!StorageTaskPresent.HasValue) return false;
                    value = StorageTaskPresent.Value ? 1 : 0; return true;
                case LovePlusLoverDreamField.StorageTaskError:
                    if (!StorageTaskError.HasValue) return false;
                    value = StorageTaskError.Value; return true;
                default: return false;
            }
        }
    }
}
