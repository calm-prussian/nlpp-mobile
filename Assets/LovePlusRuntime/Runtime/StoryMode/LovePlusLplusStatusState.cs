using System;

namespace LovePlus.Scenario
{
    /// <summary>The single LoveplusModeUI+3e8 InfoPlate text source.</summary>
    public sealed class LovePlusLplusStatusState
    {
        public int? TextItem { get; private set; }
        public bool IsKnown { get; private set; }

        public void SetScriptSelector(uint selector)
        {
            if (LovePlusLpmStatusTextCatalog.TryMapCommandSelector(selector, out var item))
                SetTextItem(item);
        }

        public void SetTextItem(int item)
        {
            if ((uint)item >= LovePlusLpmStatusTextCatalog.TextItemCount)
                throw new ArgumentOutOfRangeException(nameof(item));
            TextItem = item;
            IsKnown = true;
        }

        //1f4e20/1f4e78 publish the current base label, or the mode2 empty text.
        //Call at the actual task boundary, never from the view's frame refresh.
        public void RestoreActivity(ushort activityLabel, byte mode)
        {
            if (mode == 2) { TextItem = null; IsKnown = true; }
            else SetTextItem(activityLabel);
        }
    }
}
