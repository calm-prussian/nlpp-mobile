using System;
using System.Collections.Generic;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverDateTextScope loverDateText;
        private LovePlusLoverDateSession loverDateTextOwner;

        private void BindLoverDateText()
        {
            if (ReferenceEquals(loverDateTextOwner, loverDateSession) && loverDateText != null)
            {
                loverDateText.Rebind(dialogueTextResolver);
                return;
            }
            DisposeLoverDateText();
            if (loverDateSession == null) return;
            loverDateTextOwner = loverDateSession;
            loverDateText = CreateLoverHomeTextScope();
            loverDateText.SetAppointmentMap(loverDateSession.Entry.MainMap);
            BindLoverCallingNameText(loverDateText, loverDateSession.State, loverDateSession.Progression.LoverMode,
                persistentSession.StoryMode.Profile);
        }
        private void RefreshLoverDateStageText()
        {
            BindLoverDateText();
            if (loverDateSession?.CurrentStage == null) throw new InvalidOperationException("Date stage clock is absent.");
            BindLoverCallingNameText(loverDateText, loverDateSession.State, loverDateSession.Progression.LoverMode,
                persistentSession.StoryMode.Profile, false);
            loverDateText.SetStageClock(loverDateSession.CurrentStage.Clock);
        }
        private void SetLoverDateSpotLabels(IReadOnlyList<short> maps)
        {
            BindLoverDateText();
            if (loverDateText == null) throw new InvalidOperationException("Date text owner is absent.");
            loverDateText.SetSpotLabels(maps);
        }
        //Original4513fc selects icon IDs14f30007..0a, not TRB text entries.
        //These accessible labels replace the four already recovered actions.
        private string ResolveLoverDateMenuText(int menu)
        {
            switch (menu)
            {
                case 6: case 7: return "去吃点东西";
                case 8: case 9: return "再去一个地方";
                //t900 objects30..34/37, reached by original end types22..27.
                case 12: return "聊聊发型";
                case 13: return "头发的长度";
                case 14: return "聊聊饰品";
                case 15: return "聊聊穿搭";
                case 16: return "她对你的称呼";
                case 17: return "你对她的称呼";
                default: throw new NotSupportedException("Unknown Date menu icon: " + menu);
            }
        }
        private void DisposeLoverDateText()
        {
            loverDateText?.Dispose();
            loverDateText = null;
            loverDateTextOwner = null;
        }
    }
}
