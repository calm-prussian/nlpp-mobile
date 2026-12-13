using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusHardwarePositionState nativeHardwarePosition;
        private LovePlusMessageControlState nativeMessageControl;
        private ScenarioRuntime nativeMessageRuntime;
        private Action nativePresentationValidateOwner;
        private LovePlusHardwarePositionState HardwarePosition
        {
            get
            {
                if(nativeHardwarePosition==null)
                {nativeHardwarePosition=new LovePlusHardwarePositionState();nativeHardwarePosition.Initialize();}
                return nativeHardwarePosition;
            }
        }
        private void RetirePresentationControls()
        {
            //VM retirement unbinds its view; the actual Process may survive a
            //Date-stage/root restart.3f0e90/3f4180 do not reset Message+dc3.
            nativeMessageControl=null;nativeMessageRuntime=null;nativePresentationValidateOwner=null;
            dialoguePresenter?.BindNativeMessageControl(null);
        }
        private void RefreshPresentationControlTextBinding()
        {
            //Some hosts construct their text scope after binding reviewed
            //commands. Rebind that exact scope without recreating Message or
            //dropping its original transaction/VM guard.
            if(nativeMessageRuntime!=null)
                ConfigurePresentationControlCommands(nativeMessageRuntime,nativePresentationValidateOwner);
        }
        private void ConfigurePresentationControlCommands(ScenarioRuntime runtime,Action validateOwner)
        {
            if(!ReferenceEquals(nativeMessageRuntime,runtime))
            {
                RetirePresentationControls();nativeMessageRuntime=runtime;
                nativeMessageControl=LovePlusMessageControlState.ForProcess((object)runtime.LoverScriptProcess??
                    runtime.LoverDateStageContext?.Process??(object)runtime);
                dialoguePresenter?.BindNativeMessageControl(nativeMessageControl);
            }
            nativePresentationValidateOwner=validateOwner;
            var message=nativeMessageControl;var text=sceneScriptText;
            var catalog=LovePlusFriendMailTextCatalog.LoadFromResources();
            LovePlusPresentationControlCommands.Bind(runtime,new LovePlusPresentationControlCommands.Inputs
            {
                MessagePresent=true,Message=message,HardwarePosition=HardwarePosition,
                StaffRoll=()=>
                {
                    var owner=capsuleStaffRoll??(loverTravelPreface?.OwnsTravel(runtime)==true?loverTravelPreface:
                        scenarioStaffRoll?.Owns(runtime)==true?scenarioStaffRoll:null);
                    return owner==null?new LovePlusStaffRollLcdObservation(false):owner.ReadNativeLcd(runtime);
                },
                TextPresent=text==null?(bool?)null:true,SetText=text==null?null:(Action<int,string>)text.SetNativeSlot,
                ResolveText=catalog.Resolve,
                Validate=()=>
                {
                    validateOwner?.Invoke();
                    if(!ReferenceEquals(nativeMessageRuntime,runtime)||message.IsRetired||text?.IsDisposed==true)
                        throw new InvalidOperationException("Presentation control belongs to a retired scene.");
                }
            });
        }
    }
}
