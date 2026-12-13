using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testMailV12;
        private static int mailV12Step,mailV12Category,mailV12ToneStep,mailV12Ap,mailV12Outgoing,mailV12ToneBefore;
        private static double mailV12ReadyAt;
        private static bool mailV12Loaded;

        public static void RunMailV12FromCommandLine()
        {
            testVersion12=false;testMailV12=true;mailV12Step=0;mailV12Category=0;mailV12ToneStep=0;
            mailV12ReadyAt=0;mailV12Loaded=false;
            Run(false);
        }

        private static void TickMailV12(LovePlusPersistentSession persistent)
        {
            if(EditorApplication.timeSinceStartup<mailV12ReadyAt)return;
            var home=Get<GameObject>("loverHomeRoot");
            if(!mailV12Loaded&&(home==null||!home.activeInHierarchy))
            {
                if(Get<bool>("titleLoading"))return;
                Require(Get<GameObject>("titleRoot").activeInHierarchy,"Confession must return through Title.");
                mailV12Loaded=true;Call("StartOrContinueStory",true,true);
                mailV12ReadyAt=EditorApplication.timeSinceStartup+.7;return;
            }
            var mail=Get<GameObject>("loverNativeMailRoot");
            var web=Get<GameObject>("loverWeatherWebRoot");
            bool Mail(string name)=>ClickMailV12Part(mail,name);
            bool Web(string name)=>ClickMailV12Part(web,name);
            bool Next(bool clicked,double delay=.3)
            {
                if(!clicked)return false;
                mailV12Step++;mailV12ReadyAt=EditorApplication.timeSinceStartup+delay;
                Debug.Log("MAIL_WEB_V12_STEP "+mailV12Step);return true;
            }
            switch(mailV12Step)
            {
                case 0:
                    Require(home?.activeInHierarchy==true,"Expected Home.");
                    mailV12Ap=persistent.Progression.PlayerActive.Current;
                    mailV12Outgoing=persistent.Progression.FriendMode.Communications.NativeOrder(LovePlusFriendMailDirection.Outgoing).Count();
                    var stock=new LovePlusLoverSpecialItemState(persistent.ScenarioState);stock.Acquire(148);stock.Enable(148);
                    Next(ClickVersion12Native(home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>().Single(x=>x.name=="Room Bar main_btn01")),1);break;
                case 1:
                    CaptureVersion12("v12-mail-menu");Next(Mail("Pts_MailBtn01"));break;
                case 2: Next(Mail("Compose Category 1"));break;
                case 3: Next(Mail("Compose Category 2"));break;
                case 4: CaptureVersion12("v12-mail-compose-categories");Next(Mail("Compose Category 0"));break;
                case 5: Next(Mail("Pts_Mail_Btn02"));break;
                case 6: Next(Mail("Emoji Button"));break;
                case 7: CaptureVersion12("v12-mail-emoji-picker");Next(Mail("Emoji 0"));break;
                case 8: CaptureVersion12("v12-mail-emoji-preview");Next(Mail("Emoji 0"));break;
                case 9: Next(Mail("发送"));break;
                case 10: CaptureVersion12("v12-mail-send-confirmation");Next(Mail("否"));break;
                case 11:
                    Require(persistent.Progression.PlayerActive.Current==mailV12Ap,"Preview/cancel charged AP.");
                    Require(persistent.Progression.FriendMode.Communications.NativeOrder(LovePlusFriendMailDirection.Outgoing).Count()==mailV12Outgoing,"Cancelled mail was sent.");
                    Next(Mail("返回"));break;
                case 12: Next(Mail("Pts_MailBtn03"));break;
                case 13:
                    if(mailV12ToneStep==0)
                    {
                        mailV12ToneBefore=new LovePlusMailRingtoneState(persistent.ScenarioState).Selected(mailV12Category);
                        if(!Mail("Ringtone Category "+mailV12Category))return;
                    }
                    else if(mailV12ToneStep==1)
                    {
                        if(!Mail("Ringtone 1"))return;
                        Require(new LovePlusMailRingtoneState(persistent.ScenarioState).Selected(mailV12Category)==mailV12ToneBefore,"Temporary tone selection was saved before confirmation.");
                    }
                    else if(mailV12ToneStep==2)
                    {
                        CaptureVersion12("v12-mail-ringtone-"+mailV12Category);
                        if(!Mail("Pts_BtnPlay"))return;
                    }
                    else
                    {
                        if(!Mail("确认"))return;
                        Require(new LovePlusMailRingtoneState(persistent.ScenarioState).Selected(mailV12Category)==1,"Confirmed tone category setting was not saved.");
                        mailV12Category++;mailV12ToneStep=-1;
                    }
                    mailV12ToneStep++;mailV12ReadyAt=EditorApplication.timeSinceStartup+.4;
                    if(mailV12Category==5)mailV12Step++;break;
                case 14: Next(Mail("返回"));break;
                case 15: Next(Mail("返回"));break;
                case 16:
                    Require(persistent.Progression.PlayerActive.Current==mailV12Ap,"Ringtone UI charged AP.");
                    Next(ClickVersion12Native(home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>().Single(x=>x.name=="Room Icon btn05")),1);break;
                case 17: CaptureVersion12("v12-web-first-guide");Next(Web("Information Confirm"));break;
                case 18: Next(Web("Information Confirm"));break;
                case 19: Next(Web("Information Confirm"));break;
                case 20:
                    Require(persistent.ScenarioState.ReadNativeValue(0x4c570110)==1,"Guide completion not persisted.");
                    CaptureVersion12("v12-web-services");Next(Web("TOWANO.NET"));break;
                case 21: CaptureVersion12("v12-web-top");Next(Web("Local Web Category 0"));break;
                case 22:
                    Require(web.GetComponentsInChildren<ScrollRect>().Any(),"Original news has no scroll view.");
                    CaptureVersion12("v12-web-news");
                    var scroll=web.GetComponentsInChildren<ScrollRect>().Single();
                    ExecuteEvents.Execute(scroll.gameObject,new PointerEventData(EventSystem.current){scrollDelta=new Vector2(0,-8)},ExecuteEvents.scrollHandler);
                    Next(Web("Local Web Tab 1"));break;
                case 23: CaptureVersion12("v12-web-programmes");Next(Web("Local Web Tab 2"));break;
                case 24:
                    for(var day=0;day<7;day++)
                    {
                        var weekday=web.GetComponentsInChildren<Text>().Single(x=>x.name=="Weather Weekday "+day);
                        Require(weekday.text.Length==1&&weekday.preferredWidth<=weekday.rectTransform.rect.width,"Weather weekday is clipped.");
                    }
                    //The controlled date has compound forecasts: authored alpha-zero
                    //outer panes must appear after their BCLAN reveals them.
                    var forecasts=web.GetComponentsInChildren<RectTransform>().Where(x=>x.name=="Pts_Wea_Week").ToArray();
                    Require(forecasts.Length==7,"Expected seven weather icons.");
                    Require(forecasts.All(x=>x.GetComponentsInChildren<Image>().Count(y=>y.color.a>.01f)>=1),"Weather icon vanished.");
                    var webLover=persistent.Progression.LoverMode;
                    var webCalendar=new LovePlusLoverCalendar(persistent.StoryMode.Profile,
                        persistent.Progression.ProfileConfessionDate??webLover.RelationshipStartedDate,webLover.GirlId);
                    for(var day=0;day<7;day++)
                    {
                        var date=persistent.StoryMode.LoverCurrentDay.Date.AddDays(day+1);
                        var summary=LovePlusLoverWeatherResolver.LocalWebSummary(date,webCalendar.ForcedSunny(date));
                        if(summary>=4)Require(forecasts[day].GetComponentsInChildren<Image>().Count(y=>y.color.a>.01f)>=3,
                            "Compound forecast only shows its separator at "+date);
                    }
                    CaptureVersion12("v12-web-weather");Next(Web("Local Web Tab 3"),6);break;
                case 25:
                    Require(web.GetComponentsInChildren<Text>().Any(x=>x.name=="Fortune Text"&&x.gameObject.activeInHierarchy),"Fortune animation never revealed text.");
                    CaptureVersion12("v12-web-fortune");Next(Web("Local Web Return"));break;
                case 26: Next(Web("Local Web Return"));break;
                case 27:
                    VerifyWatcherRow(web);
                    Next(true);break;
                case 28: CaptureVersion12("v12-web-watcher-unavailable");Next(true);break;
                case 29: Next(Web("Local Web Return"));break;
                case 30:
                    Next(ClickVersion12Native(home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>().Single(x=>x.name=="Room Icon btn05")),1);break;
                case 31:
                    Require(web.GetComponentsInChildren<Button>().Any(x=>x.name=="TOWANO.NET"),"Web guide repeated after completion.");
                    testMailV12=false;Debug.Log("LOVEPLUS_MAIL_WEB_V12_UI_OK");Finish();break;
            }
        }

        private static bool ClickMailV12Part(GameObject root,string name)
        {
            Require(root!=null&&root.activeInHierarchy,"Missing active Mail/Web page for "+name);
            var part=root.GetComponentsInChildren<Transform>().FirstOrDefault(x=>x.name==name && (x.GetComponent<Button>()!=null || x.GetComponentInChildren<Button>()!=null));
            Require(part!=null,"Mail/Web control not found: "+name);
            var button=part.GetComponent<Button>()??part.GetComponentInChildren<Button>();
            Require(button!=null&&button.interactable,"Mail/Web control unavailable: "+name);
            return TryClick(button);
        }
    }
}
