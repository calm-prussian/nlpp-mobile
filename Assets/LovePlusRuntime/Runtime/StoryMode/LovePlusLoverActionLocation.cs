using System;

namespace LovePlus.Scenario
{
    /// <summary>200e78 ->35ed94. The native context stores the converted
    /// location at+74 separately from the raw action variant at+78.</summary>
    public static partial class LovePlusLoverActionLocation
    {
        public static short Resolve(LovePlusScheduleAction action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (action.Category != 2)
                return action.Category < CategoryLocations.Length ? CategoryLocations[action.Category] : (short)-1;
            var destination = LovePlusLoverOutingMap.Find(action);
            if (destination == null)
                throw new NotSupportedException("Original action location needs a supported full outing tuple.");
            return checked((short)destination.Spot);
        }
    }
}
