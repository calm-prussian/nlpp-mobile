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
            var hadSwimsuitSunExposure = !IsReplay && travelExposureGate6d != 0 && travelExposureGate6e != 0 && travelExposureSelector50.HasValue;
            if (hadSwimsuitSunExposure)
            {
                Progression.LoverMode.Appearance?.CommitExposure(
                    LovePlusLoverDateOutfitCompletion.ExposureKind(travelExposureSelector50.Value),
                    loverMode: true);
            }
            travelExposureGate6d = 0;
            travelExposureGate6e = 0;
            travelExposureSelector50 = null;
            LovePlusLoverTravelReturn.Apply(State,Progression.LoverMode.Appearance,Archive,Progression.LoverMode.GirlId,
                ArchiveIndex,Kind,Departure,mailManagerPresent,mailRootPresent,alternateMailBank,playerDateOwnerPresent);
            if (hadSwimsuitSunExposure && Progression.LoverMode.Appearance != null)
                State.WriteSavedAppearance((uint)Progression.LoverMode.GirlId, Progression.LoverMode.Appearance.ToSavedAppearance());
            Story.CommitLoverTravel(Archive);
            ReturnNoticePending=false;ReturnCompleted=true;
            DisposeScriptResources();
        }
    }
}
