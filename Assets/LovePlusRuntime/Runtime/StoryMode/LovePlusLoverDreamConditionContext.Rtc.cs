using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDreamConditionContext
    {
        private static readonly int[] DownloadedEventSpots = { 201, 403, 204, 306, 402, 203 };

        private bool EvaluateRtc(short selector, uint argument, uint auxiliary, short operand)
        {
            switch (selector)
            {
                case 118:
                    return Compare(unchecked((int)Read(LovePlusLoverDreamField.Owner28ClockTotal10)), unchecked((int)argument), operand);
                case 191:
                    int count;
                    switch (auxiliary)
                    {
                        case 0: count = ByteFlag(0x04000886) + ByteFlag(0x04000887) + ByteFlag(0x04000888); break;
                        case 1: case 2: case 3: count = ByteFlag(0x04000885 + auxiliary); break;
                        case 4: count = Math.Max(0, ByteFlag(0x04000886) - ByteFlag(0x04000892)); break;
                        default: count = 0; break;
                    }
                    return Compare(unchecked((short)count), unchecked((short)argument), operand);
                case 193:
                    var status = Read(LovePlusLoverDreamField.AppointmentSlot3Status);
                    var match = argument == 0;
                    if (status >= 1 && status <= 3)
                    {
                        var now = Date(LovePlusLoverDreamField.CurrentDateTicks);
                        var appointment = Date(LovePlusLoverDreamField.AppointmentSlot3DateTicks);
                        var hours = (now.Date - appointment.Date).Days * 24 + now.Hour;
                        switch (argument)
                        {
                            case 0: match = hours < 0 || hours >= 45; break;
                            case 1: match = hours >= 0 && hours < 24; break;
                            case 2: match = hours >= 24 && hours < 45; break;
                            case 3: match = hours >= 0 && hours < 45; break;
                            default: match = false; break;
                        }
                    }
                    return Invert(match, operand);
                case 209: case 210: case 211:
                    var odd = (Date(LovePlusLoverDreamField.CurrentDateTicks).Year +
                        Read(LovePlusLoverDreamField.PlayerBirthdayMonthDaySum)) % 2 != 0;
                    var category = selector == 209 ? odd ? 1 : 2 : selector == 210 ? odd ? 2 : 0 : odd ? 0 : 1;
                    return Invert(argument == category, operand);
                case 218:
                    var hasEvent = argument < DownloadedEventSpots.Length &&
                        Read(LovePlusLoverDreamField.DownloadedSpotEventMatch, DownloadedEventSpots[argument]) != 0;
                    return Compare(hasEvent ? 1 : 0, auxiliary != 0 ? 1 : 0, operand);
                case 291:
                    var clock = Date(LovePlusLoverDreamField.CurrentDateTicks);
                    return Compare(clock.Hour * 100 + clock.Minute, unchecked((int)argument), operand);
                case 295:
                    if (Read(LovePlusLoverDreamField.StorageTaskPresent) == 0) return true;
                    var flag = unchecked((sbyte)Read(LovePlusLoverDreamField.StorageTaskError));
                    return (argument != 0 ? flag : flag ^ 1) != 0;
                case 298:
                    //40b7c0: owner+40 gates on accepted record3 activity,
                    //then reads the INDEPENDENT owner+50 draft timestamp.
                    if (Read(LovePlusLoverDreamField.AppointmentOwnerPresent) == 0) return false;
                    var fourthStatus = Read(LovePlusLoverDreamField.AppointmentSlot3Status);
                    if (fourthStatus < 1 || fourthStatus > 3) return false;
                    var draft = Date(LovePlusLoverDreamField.AppointmentDraftDateTicks);
                    var current = Date(LovePlusLoverDreamField.CurrentDateTicks);
                    //Original signed64 division truncates toward zero. The
                    //draft time survives; current time/weekday and aux do not.
                    //Native timestamps contain whole milliseconds. Preserve
                    //legacy DateTime precision in storage, but read each
                    //timestamp at the original precision before subtraction.
                    var days = (draft.Ticks / TimeSpan.TicksPerMillisecond -
                        current.Date.Ticks / TimeSpan.TicksPerMillisecond) / 86400000L;
                    return Compare(days, (long)argument, operand);
                default: throw new NotSupportedException("Not a recovered RTC predicate: " + selector);
            }
        }
    }
}
