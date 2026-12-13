using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverResultMailDelivery
    {
        //288058: both ARM branches pass r2=1 to28013c/280190, so even
        //the across-group letters must run the original receive qualification.
        public Attempt DeliverPersonalityChange(int oldType, int newType, DateTime now, bool holiday, bool calendarBusy)
        {
            if (!IsAvailable || progression.LoverMode?.IsActive != true)
                throw new InvalidOperationException("Original personality mail host is unavailable.");
            var across = oldType >= 0 && oldType < 2 && (newType == 2 || newType == 3) ||
                (oldType == 2 || oldType == 3) && newType >= 0 && newType < 2;
            var alternate = state.NextRandom(2) != 0;
            var id = across ? alternate ? 477 : 488 : alternate ? 478 : 489;
            var row = catalog.Condition(id);
            return new Attempt
            {
                SelectedId = id,
                Received = ReceiveSelected(row, 0, now, holiday, calendarBusy)
            };
        }
    }
}
