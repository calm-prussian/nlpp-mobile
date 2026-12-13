using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusFileSelectModeButton : Button
    {
        public Image Icon;
        public Image Caption;
        public bool Retrospect;
        public bool Locked;
        protected override void DoStateTransition(SelectionState state,bool instant)
        {
            if(Icon==null)return;
            var suffix=Locked?"d":state==SelectionState.Pressed?"b":Retrospect?"c":"a";
            Icon.sprite=LovePlusFileSelectArt.Load("D_Select_b_btn_r01_"+suffix);
            if(Caption!=null)Caption.sprite=LovePlusFileSelectArt.Load("D_Select_b_btn_r02"+(Locked?"d":"abc"));
        }
        public void RefreshIcon() => DoStateTransition(currentSelectionState,true);
    }
}
