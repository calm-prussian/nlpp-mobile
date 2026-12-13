using System;
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        public bool ReturnNoticePending { get; private set; }
        public bool ReturnCompleted { get; private set; }
        public bool CanBeginReturn => !IsReplay && HomeOpened && !HasActiveScript && !ReturnNoticePending && !ReturnCompleted &&
            LovePlusLoverTravelReturn.CanReturn(State.ReadU8Flag(0x0400083c), Queue.FirstToken);
        public void BeginReturn()
        {
            if(!CanBeginReturn)throw new InvalidOperationException("Original travel return requires day2+ and an empty event queue.");
            ReturnNoticePending=true;
        }
        //The renderer calls only after the original4c6164(3) notice is dismissed.
        //No caller may substitute a VM result or skip a due event here.
        public void CompleteReturnNotice(bool mailManagerPresent,bool mailRootPresent,bool alternateMailBank,bool playerDateOwnerPresent)
        {
            if(!ReturnNoticePending || ReturnCompleted || HasActiveScript)throw new InvalidOperationException("Travel completion notice is not active.");
            LovePlusLoverTravelReturn.Apply(State,Progression.LoverMode.Appearance,Archive,Progression.LoverMode.GirlId,
                ArchiveIndex,Kind,Departure,mailManagerPresent,mailRootPresent,alternateMailBank,playerDateOwnerPresent);
            Story.CommitLoverTravel(Archive);
            ReturnNoticePending=false;ReturnCompleted=true;
            DisposeScriptResources();
        }
    }
}
