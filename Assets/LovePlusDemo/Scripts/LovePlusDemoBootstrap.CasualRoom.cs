using System;
using System.Linq;
using Cue = LovePlus.Demo.LovePlusGomokuAudio.Cue;
using Mood = LovePlus.Demo.LovePlusHomeSdPresenter.BoardMood;
using System.Text;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private sealed class PracticeRun
        {
            public LovePlusGameJournal Owner;
            public LovePlusGomokuTraining Match;
            public int Rounds, Speed=1;
            public int[] Start, End;
            public bool Watching, Paused, Stopped, Saved;
            public Action Refresh;
        }
        private PracticeRun practice;

        private void OpenCasualRoom()
        {
            var session=persistentSession;
            var progress=session.Progression;
            var skip=IsSkipHome ? skipSession : null;
            DateTime GameClock() => skip==null ? LoverLocalNow :
                skip.EntryClock.Date.AddDays((double)skip.Plan.Ordinal-1)+skip.ActionClock.TimeOfDay;
            var partner=progress.LoverMode;
            int girl=partner.GirlId;
            if ((uint)girl>=3 || !partner.IsActive || (skip!=null && !skip.IsAtHomeBoundary) || progress.IsRetrospectActive)
            {
                var notice=LovePlusInformationDialog.Create(loverInventoryRoot.transform,uiFont,"Game Notice",Vector2.zero);
                notice.ShowAcknowledgement("请从恋人房间的空闲时段进入。",()=>Destroy(notice.gameObject));
                return;
            }
            var log=progress.GameJournal(girl);
            string name=new[]{"爱花","凛子","宁宁"}[girl];
            var random=new System.Random();
            Transform panel=null;
            bool Valid() => persistentSession==session && session.Progression==progress && partner.GirlId==girl &&
                (skip==null ? !IsSkipHome : skip==skipSession && session.SkipHome==skip && skip.IsAtHomeBoundary);
            bool Persist()
            {
                if (!Valid() || profilePreviewOnly || IsMyroomDebugTest || dateTravelDebugOriginal!=null || !session.CanSave) return false;
                var revision=session.Revision;
                if (skip==null) TryPersistBrowsingMutation("casual-room");
                else
                {
                    try { session.Save(); }
                    catch (Exception error)
                    {
                        loverHomeSaveNeedsRetry=true;
                        Debug.LogWarning("小游戏保存失败："+error.Message);
                        return false;
                    }
                }
                return session.Revision!=revision;
            }
            PracticeRun CurrentRun() => practice?.Owner==log ? practice : null;
            bool Training() => CurrentRun() is PracticeRun run && !run.Stopped && !run.Match.Done;
            void Page(string title)
            {
                if(CurrentRun() is PracticeRun run) {run.Refresh=null;run.Watching=false;}
                StopLoverInventoryUi();
                loverInventoryRoot=CreateLoverRoomPage("Casual Room",title);
                var surface=CreateRectObject("Game Surface",loverInventoryRoot.transform);
                var rect=(RectTransform)surface.transform;
                SetRect(rect,new Vector2(0,-10),new Vector2(240,388));
                float available=((RectTransform)loverInventoryRoot.transform).rect.height;
                if (available>24) rect.localScale=Vector3.one*Mathf.Min(1,(available-24)/388);
                var bg=surface.AddComponent<Image>();
                bg.color=new Color32(241,250,249,246);
                panel=rect;
            }
            Text Label(string value,float y,int size=12,float height=24)
            {
                var text=AddText("Game Text",panel,value,size,Ink,new Vector2(0,y),new Vector2(228,height),TextAnchor.MiddleCenter);
                text.supportRichText=false;
                return text;
            }
            LovePlusOptionMenuItem ButtonRow(string label,float y,Action action,float x=0,float width=222)
            {
                var parent=panel;
                var key=label.Split(new[]{"    "},StringSplitOptions.None)[0];
                string explanation=GameHelp(key);
                if (explanation!=null)
                {
                    width-=34; x-=17;
                    var help=Box(panel,"说明 "+key,96,y,29,29,new Color32(57,129,133,255));
                    help.raycastTarget=true;
                    AddText("问号",help.transform,"?",15,Color.white,Vector2.zero,new Vector2(26,26),TextAnchor.MiddleCenter).raycastTarget=false;
                    var info=help.gameObject.AddComponent<Button>();
                    info.targetGraphic=help;
                    info.onClick.AddListener(()=>
                    {
                        var shade=Box(parent,"帮助背景",0,0,240,388,new Color32(13,45,55,165));
                        shade.raycastTarget=true;
                        var dialog=LovePlusInformationDialog.Create(shade.transform,uiFont,"设置说明",Vector2.zero);
                        dialog.ShowAcknowledgement(key+"\n"+explanation+"\n仅当前存档的"+name+"生效。",()=>Destroy(shade.gameObject));
                    });
                }
                var button=LovePlusOptionMenuItem.Create(panel,uiFont,label,label,new Vector2(x,y),
                    ()=>{ if (parent && parent.gameObject.activeInHierarchy && Valid()) action(); },
                    width,TextAnchor.MiddleCenter,34);
                button.Label.fontSize=width<100?10:12;
                button.Label.rectTransform.offsetMin=new Vector2(4,6);
                button.Label.rectTransform.offsetMax=new Vector2(-4,-1);
                return button;
            }
            string GameHelp(string key) => key switch
            {
                "难度"=>"默认自动成长，按累计战绩调整固定评分棋力。",
                "初始棋力"=>"默认初学者。切换起点保留已学经验。",
                "棋力模式"=>"默认固定评分。自然成长会在正常完局后学习。",
                "从教练建议中学习"=>"默认开。采纳建议后向教练的选点偏好学习。",
                "学习速度"=>"默认标准。调整每局学习的幅度。",
                "对局教练"=>"默认关。自然成长模式遇到难题可求助。",
                "求助频率"=>"默认偶尔。调整遇到难题时求助的概率。",
                "提示强度"=>"默认建议。越高越倾向教练的最佳落点。",
                "每局求助"=>"默认最多三次。不限时仍受频率限制。",
                "显示求助结果"=>"默认开。显示是否求助和采纳，不改变棋力。",
                "保存基本战绩"=>"默认开。统计胜负平，关闭后不再累计。",
                "保存共同经历"=>"默认开。保留最近100局摘要，供未来AI使用。",
                "五子棋 · 保存棋谱"=>"默认关。逐手保存在本机，可单独清除。",
                "沉浸邀请（课时与夜间）"=>"默认关。开启后上课及23点至次日7点不能邀约。",
                "性格差异"=>"默认开。影响下棋偏好和对局台词。",
                "互动台词"=>"默认开。关闭后仅保留必要提示及主动聊天回复。",
                "角色显示"=>"默认二头身。也可切换静态头像或隐藏。",
                "允许悔棋"=>"默认开。撤回双方各一手，仅保留有效落子的学习。",
                "结算消耗 1 行动点"=>"默认关。实时模式含认输扣一点，SKIP不扣。",
                "影响恋爱关系"=>"默认关。正常完局每天最多加一点亲密度。",
                "训练局数"=>"默认一局。点击切换一、五、十或二十局。",
                "教练水平"=>"默认标准。只改变训练中黑棋的选点能力。",
                "经验倍率"=>"默认四分之一。小数会累计，同时影响权重更新幅度。",
                "棋盘坐标"=>"默认关。显示与落子提示一致的行列编号。",
                "辅助线"=>"默认开。选点时高亮该点所在行和列。",
                "对局音量"=>"默认100%。按游戏音效音量的比例播放，0%静音。",
                _=>null
            };
            Image Box(Transform parent,string title,float x,float y,float w,float h,Color color)
            {
                var obj=CreateRectObject(title,parent);
                SetRect((RectTransform)obj.transform,new Vector2(x,y),new Vector2(w,h));
                var image=obj.AddComponent<Image>();
                image.color=color;
                image.raycastTarget=false;
                return image;
            }
            void Games()
            {
                Page("更多游戏");
                Label("与"+name+"一起玩",168,16);
                Label("本机对战  ·  无需联网",144,10);
                var window=Box(panel,"游戏列表",0,55,224,146,new Color32(218,239,237,255));
                window.raycastTarget=true;
                window.gameObject.AddComponent<RectMask2D>();
                var scroll=window.gameObject.AddComponent<ScrollRect>();
                scroll.horizontal=false;
                scroll.viewport=window.rectTransform;
                var grid=(RectTransform)CreateRectObject("游戏卡片",window.transform).transform;
                grid.anchorMin=new Vector2(0,1);
                grid.anchorMax=Vector2.one;
                grid.pivot=new Vector2(.5f,1);
                grid.sizeDelta=grid.anchoredPosition=Vector2.zero;
                scroll.content=grid;
                var layout=grid.gameObject.AddComponent<GridLayoutGroup>();
                layout.constraint=GridLayoutGroup.Constraint.FixedColumnCount;
                layout.constraintCount=2;
                layout.padding=new RectOffset(6,6,6,6);
                layout.spacing=new Vector2(8,8);
                layout.cellSize=new Vector2(102,130);
                grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
                void Card(string title,string subtitle,Action open)
                {
                    var tile=Box(grid,title,0,0,102,130,Color.white);
                    tile.raycastTarget=true;
                    var button=tile.gameObject.AddComponent<Button>();
                    button.targetGraphic=tile;
                    button.onClick.AddListener(()=>{if(Valid())open();});
                    var preview=Box(tile.transform,"棋盘",0,21,70,66,new Color32(247,214,161,255));
                    for(int n=-2;n<=2;n++)
                    {
                        Box(preview.transform,"横",0,n*12,57,.6f,Ink);
                        Box(preview.transform,"竖",n*12,0,.6f,57,Ink);
                    }
                    AddText("棋子",preview.transform,"●  ○  ●\n○  ●  ○\n●  ○  ●",10,Ink,Vector2.zero,new Vector2(66,50),TextAnchor.MiddleCenter).raycastTarget=false;
                    AddText("游戏",tile.transform,title,14,Ink,new Vector2(0,-29),new Vector2(100,22),TextAnchor.MiddleCenter).raycastTarget=false;
                    AddText("模式",tile.transform,subtitle,10,Ink,new Vector2(0,-49),new Vector2(100,18),TextAnchor.MiddleCenter).raycastTarget=false;
                }
                Card("五子棋",log.brain.natural?"自然成长":"固定评分",Home);
                ButtonRow("共同回忆",-51,()=>Memories(0));
                ButtonRow("通用设置",-96,()=>Options(false,true));
                ButtonRow("返回小游戏",-154,ShowLoverMinigames);
            }
            LovePlusHomeSdPresenter PartnerAvatar(float x,float y,System.Random effectsRandom)
            {
                LovePlusHomeSdPresenter sd=null;
                if (!log.hideModel)
                    LovePlusGalleryMenuStyle.Texture(panel,"Portrait",
                        new[]{"Gal_M_face01","Gal_R_face01","Gal_N_face01"}[girl],new Vector2(x,y),new Vector2(54,54));
                if (!log.hideModel && !log.portrait && Application.isPlaying)
                {
                    var avatar=CreateRectObject("Partner",panel);
                    SetRect((RectTransform)avatar.transform,new Vector2(x,y),new Vector2(56,60));
                    avatar.AddComponent<RawImage>().raycastTarget=false;
                    sd=avatar.AddComponent<LovePlusHomeSdPresenter>();
                    var fallback=panel.Find("Portrait");
                    sd.BoardReady=ready=>{ if (fallback) fallback.gameObject.SetActive(!ready); };
                    sd.SetBoardMood(Mood.Idle);
                    sd.Configure(girl,()=>LovePlusHomeSdRules.Select(girl,GameClock(),0,false,false,false,
                        limit=>(uint)effectsRandom.Next((int)limit)),GameClock,()=>false,()=>(float)effectsRandom.NextDouble(),null);
                }
                return sd;
            }
            void Home()
            {
                Page("五子棋");
                if(!log.hideModel)
                {
                    Box(panel,"头像框",0,148,68,68,new Color32(166,214,212,255));
                    Box(panel,"头像底",0,148,64,64,Color.white);
                    PartnerAvatar(0,148,new System.Random());
                }
                else Label("与"+name+"一起玩",145,16);
                Label(log.chat ? name+"：「今天也来一局吗？」" : "15 × 15  ·  自由规则",96,12);
                Label($"你赢 {log.wins}    {name}赢 {log.losses}    和棋 {log.draws}",68,11);
                var startGame=ButtonRow("开始对局",24,Invite);
                startGame.interactable=!Training();
                var practiceButton=ButtonRow(Training()?"训练中 · 查看进度":CurrentRun()!=null?"查看训练报告":"陪她练棋",-39,TrainingMenu,-57,110);
                practiceButton.Label.fontSize=11;
                if(Training())
                {
                    var pending=CurrentRun();
                    pending.Refresh=()=>
                    {
                        if(!Training() && practiceButton) {practiceButton.Label.text="查看训练报告";startGame.interactable=true;}
                    };
                }
                ButtonRow("共同战绩",-39,()=>History(0),57,110);
                ButtonRow("棋力与教练",-82,()=>BrainSettings(),-57,110);
                ButtonRow("对局设置",-82,()=>Options(false),57,110);
                ButtonRow("返回更多游戏",-154,Games);
            }
            void InitialTierButton(float y,Action refresh)
            {
                var brain=log.brain;
                var tiers=new[]{"零基础","初学者","入门","普通","熟练"};
                ButtonRow("初始棋力    "+tiers[brain.tier],y,()=>
                {
                    brain.tier=(brain.tier+1)%tiers.Length;
                    refresh();
                });
            }
            void BrainSettings(string status="")
            {
                Page("棋力与教练");
                var brain=log.brain;
                ButtonRow("棋力模式    "+(brain.natural?"自然成长":"固定评分"),152,()=>
                {
                    if(Training()) {PracticeScreen(false);return;}
                    brain.natural=!brain.natural;
                    BrainSettings();
                });
                if (brain.natural) InitialTierButton(115,()=>BrainSettings());
                ButtonRow("从教练建议中学习    "+(brain.imitate?"开启":"关闭"),brain.natural?78:110,()=>
                {
                    brain.imitate=!brain.imitate;
                    BrainSettings();
                }).interactable=brain.natural && brain.coach;
                ButtonRow("学习速度    "+new[]{"缓慢","标准","积极"}[brain.rate],brain.natural?41:68,()=>
                {
                    brain.rate=(brain.rate+1)%3;
                    BrainSettings();
                }).interactable=brain.natural;
                ButtonRow("教练设置",brain.natural?4:26,CoachSettings);
                ButtonRow("成长记录",brain.natural?-33:-16,()=>BrainHistory());
                ButtonRow("玩法说明",brain.natural?-70:-58,BrainHelp,-57,110);
                ButtonRow("动态陪玩",brain.natural?-70:-58,AdaptiveSettings,57,110);
                Label(status.Length>0?status:brain.natural?"成长与教练按当前设置生效。":"固定评分下暂停学习和教练。",-107,10,32);
                ButtonRow(status.Length==0?"保存并返回":"重试保存",-161,()=>
                {
                    if (Persist()) Home();
                    else BrainSettings("本次设置尚未写盘，请返回房间手动保存。");
                },status.Length==0?0:-39,status.Length==0?222:142);
                if (status.Length>0) ButtonRow("返回",-161,Home,78,72);
            }
            void CoachSettings()
            {
                Page("教练设置");
                var brain=log.brain;
                ButtonRow("对局教练    "+(brain.coach?"开启":"关闭"),150,()=>
                {
                    brain.coach=!brain.coach;
                    CoachSettings();
                }).interactable=brain.natural;
                bool editable=brain.natural && brain.coach;
                ButtonRow("求助频率    "+new[]{"极少","偶尔","经常"}[brain.frequency],107,()=>
                {
                    brain.frequency=(brain.frequency+1)%3;
                    CoachSettings();
                }).interactable=editable;
                ButtonRow("提示强度    "+new[]{"提示","建议","最佳"}[brain.strength],64,()=>
                {
                    brain.strength=(brain.strength+1)%3;
                    CoachSettings();
                }).interactable=editable;
                ButtonRow("每局求助    "+(brain.limit==0?"不限":brain.limit+" 次"),21,()=>
                {
                    brain.limit=brain.limit==1?3:brain.limit==3?5:brain.limit==5?0:1;
                    CoachSettings();
                }).interactable=editable;
                ButtonRow("显示求助结果    "+(brain.showHelp?"开启":"关闭"),-22,()=>
                {
                    brain.showHelp=!brain.showHelp;
                    CoachSettings();
                }).interactable=editable;
                Label(brain.natural?"局面接近或受到威胁时，角色可能求助。":"切回自然成长后，恢复这里保留的设置。",-90,10);
                ButtonRow("返回",-161,()=>BrainSettings());
            }
            void BrainHelp()
            {
                Page("玩法说明");
                Label("自然成长",148,14);
                Label("悔棋撤销对应经验，认输按局势折算。\n不要求保存棋谱。可额外学习教练建议。\n初始棋力可选，累计经验会影响落子。",99,10,68);
                Label("固定评分",38,14);
                Label("棋手按固定评分落子，暂停学习和教练。\n切回自然成长后可以继续使用原设置。",-10,11,52);
                Label("对局教练",-64,14);
                Label("提示只指方向，建议可拒绝。最佳模式\n采用教练在候选点中选出的落子。\n落点与推荐一致即计为采纳。",-111,10,56);
                ButtonRow("返回",-161,()=>BrainSettings());
            }
            void AdaptiveSettings()
            {
                Page("动态陪玩");
                var a=log.adaptation;
                var options=new[]{"关闭","温柔陪伴 · 70%","势均力敌 · 50%","挑战自我 · 35%"};
                Label("希望自己赢多少局？",149,14);
                for(int i=0;i<4;i++)
                {
                    int mode=i;
                    ButtonRow((mode==a.mode?"✓  ":"")+options[i],106-37*i,()=>{a.mode=mode;AdaptiveSettings();});
                }
                Label($"已记录 {a.Count}/20 局 · "+(a.mode==0?"关闭":a.Count<=3?"观察中":a.Adjustment<-.05f?"放松一点":a.Adjustment>.05f?"更认真":"维持当前棋力"),-40,11);
                Label("目标胜率仅供调节。开启后按近期胜负、认输、\n悔棋和聊天请求调整发挥，不削减已学经验。\n关闭后暂停记录，保留已有样本。",-85,10,54);
                ButtonRow("返回",-155,()=>BrainSettings());
            }

            void BrainHistory(string status="")
            {
                Page("成长记录");
                string[] skills={"进攻","防守","活三","双威胁","开局"};
                var b=log.brain;
                Label($"{name} · 实战学习 {b.games} 局 · 训练 {b.trainingGames} 局",161,12);
                Label("识别能力系数（非胜率）  /  最近一次经验",135,10);
                for(int i=0;i<5;i++)
                {
                    float y=106-i*29;
                    float value=LovePlusGomoku.Skill(b,i);
                    AddText("能力",panel,skills[i],11,Ink,new Vector2(-92,y),new Vector2(42,20),TextAnchor.MiddleCenter);
                    Box(panel,"经验底", -15,y,105,8,new Color32(206,225,224,255));
                    if(value>0) Box(panel,"经验",-67.5f+52.5f*value,y,105*value,8,new Color32(55,151,145,255));
                    AddText("数值",panel,$"{value:P0}  +{b.lastGain[i]}",10,Ink,new Vector2(78,y),new Vector2(76,22),TextAnchor.MiddleCenter);
                }
                Label(status.Length>0?status:$"训练战绩  {b.trainingWins}胜  {b.trainingGames-b.trainingWins-b.trainingDraws}负  {b.trainingDraws}和",-40,10,28);
                ButtonRow("成长详情",-77,BrainDetails,-57,110);
                ButtonRow("陪她练棋",-77,TrainingMenu,57,110);
                ButtonRow("重置成长数据",-116,ConfirmLearningReset).interactable=!Training();
                ButtonRow("返回",-158,()=>BrainSettings());
            }
            void TrainingMenu()
            {
                if(CurrentRun()!=null) { PracticeScreen(false);return; }
                PracticeSetup();
            }
            void PracticeSetup(int count=1,int level=2,int rate=0)
            {
                Page("陪她练棋");
                if(!log.brain.natural)
                {
                    Label("固定评分已暂停学习。\n切换为自然成长后可以与教练对练。",60,12,60);
                    ButtonRow("棋力与教练",0,()=>BrainSettings());
                    ButtonRow("返回",-156,Home);
                    return;
                }
                Label(name+"执白 · 教练执黑",163,14);
                int[] counts={1,5,10,20};
                float[] rates={.25f,.5f,1f};
                ButtonRow($"训练局数    {count} 局",121,()=>PracticeSetup(counts[(Array.IndexOf(counts,count)+1)%4],level,rate));
                ButtonRow("教练水平    "+new[]{"轻松","标准","认真"}[level-1],80,()=>PracticeSetup(count,level%3+1,rate));
                ButtonRow($"经验倍率    {rates[rate]:0.##}×",39,()=>PracticeSetup(count,level,(rate+1)%3));
                Label("训练独立结算，不消耗行动点，不影响亲密度。\n后台训练仅在应用前台、当前存档内进行。\n中途停止只保留已完成的棋局。",-22,10,58);
                void Begin(bool watch)
                {
                    if(Training() || !log.brain.natural) return;
                    var run=new PracticeRun {Owner=log,Rounds=count,Start=(int[])log.brain.experience.Clone(),
                        Match=new LovePlusGomokuTraining(log.brain,count,level,log.personality?girl:-1,random.Next(),rates[rate])};
                    practice=run;
                    PracticeScreen(watch);
                    StartCoroutine(Train(run));
                }
                ButtonRow("观战学习",-88,()=>Begin(true),-57,110);
                ButtonRow("后台训练",-88,()=>Begin(false),57,110);
                ButtonRow("返回",-156,Home);
            }
            float Speed(PracticeRun run) => new[]{.5f,1f,2f,4f,8f}[run.Speed];
            void TrainStep(PracticeRun run)
            {
                if(run!=CurrentRun() || !Training() || !Valid()) return;
                run.Match.Step();
                if(run.Match.Done)
                {
                    run.End=(int[])log.brain.experience.Clone();
                    run.Saved=Persist();
                }
                run.Refresh?.Invoke();
            }
            System.Collections.IEnumerator Train(PracticeRun run)
            {
                float wait=0;
                while(practice==run && !run.Stopped && !run.Match.Done)
                {
                    yield return null;
                    if(practice!=run || run.Stopped || run.Match.Done) yield break;
                    if(!Valid() || !partner.IsActive || !ReferenceEquals(progress.GameJournal(girl),run.Owner))
                    {
                        run.Refresh=null; practice=null; yield break;
                    }
                    if(applicationPaused || !Application.isFocused || run.Paused || !session.CanSave) continue;
                    if(run.Watching && (wait-=Time.unscaledDeltaTime)>0) continue;
                    TrainStep(run);
                    wait=run.Watching?(run.Match.Game.Result!=0?2f:1.15f)/Speed(run):0;
                }
            }
            void PracticeScreen(bool watch)
            {
                var run=CurrentRun();
                if(run==null) {Home();return;}
                var match=run.Match;
                if(!Training())
                {
                    Page("训练报告");
                    Label(name+" · "+(run.Stopped?"提前停止":"训练完成"),151,15);
                    Label($"完成 {match.Completed}/{run.Rounds} 局\n{match.Wins} 胜    {match.Losses} 负    {match.Draws} 和",103,13,56);
                    var names=new[]{"进攻","防守","活三","双威胁","开局"};
                    Label(string.Join("\n",names.Select((key,k)=>$"{key}    {run.Start[k]} → {run.End[k]}")),18,12,108);
                    Label(run.Saved?"成长已保存":match.Completed==0?"没有完成的棋局":"未写盘，请回房间保存。",-61,11);
                    ButtonRow("继续训练",-109,()=>{practice=null;PracticeSetup();});
                    ButtonRow("返回",-156,()=>{practice=null;Home();});
                    return;
                }
                Page(watch?"训练观战":"后台训练");
                run.Watching=watch;
                LovePlusGomokuBoard replay=null;
                if(watch)
                {
                    var obj=CreateRectObject("训练棋盘",panel);
                    SetRect((RectTransform)obj.transform,new Vector2(0,20),new Vector2(207,207));
                    obj.AddComponent<RawImage>().raycastTarget=false;
                    replay=obj.AddComponent<LovePlusGomokuBoard>();
                    replay.Coordinates=true;
                }
                var summary=Label("",162,11);
                var explanation=Label("",watch?-101:62,10,34);
                var pause=ButtonRow(run.Paused?"继续":"暂停",-131,()=>{run.Paused=!run.Paused;PracticeScreen(watch);},-76,72);
                ButtonRow("单步",-131,()=>{run.Paused=true;pause.Label.text="继续";TrainStep(run);},0,72);
                if(watch) ButtonRow($"{Speed(run):0.#}×",-131,()=>{run.Speed=(run.Speed+1)%5;PracticeScreen(true);},76,72);
                else ButtonRow("返回大厅",-131,Home,76,72);
                ButtonRow(watch?"转入后台":"切换观战",-169,()=>PracticeScreen(!watch),-57,110);
                ButtonRow("停止训练",-169,()=>
                {
                    run.Stopped=true;
                    run.End=(int[])log.brain.experience.Clone();
                    if(match.Completed>0) run.Saved=Persist();
                    PracticeScreen(false);
                },57,110);
                run.Refresh=()=>
                {
                    if(!summary || !summary.gameObject.activeInHierarchy) {run.Refresh=null;run.Watching=false;return;}
                    if(!Training())
                    {
                        if(!watch) {PracticeScreen(false);return;}
                        replay.Draw(match.Game,-1);
                        summary.text=$"已完成 {match.Completed} 局 · {match.Wins}胜 {match.Losses}负 {match.Draws}和";
                        explanation.text=match.Explanation;
                        run.Refresh=null;
                        ButtonRow("查看训练报告",138,()=>PracticeScreen(false),0,148);
                        return;
                    }
                    summary.text=$"{name}  {match.Wins}胜 {match.Losses}负 {match.Draws}和   已完成 {match.Completed}/{run.Rounds}";
                    explanation.text=watch?match.Explanation:$"正在训练 · 第 {match.Game.Count} 手\n可以返回大厅，稍后查看报告。";
                    if(watch) replay.Draw(match.Game,-1);
                };
                run.Refresh();
            }
            void BrainDetails()
            {
                Page("成长详情");
                var brain=log.brain;
                Label(name+"  /  累计经验",150,15);
                Label($"学习对局 {brain.games}\n求助 {brain.requests} 次 · 采纳 {brain.accepted} 次",101,12,54);
                Label($"进攻 {brain.experience[0]}    防守 {brain.experience[1]}    活三 {brain.experience[2]}\n双威胁 {brain.experience[3]}    开局 {brain.experience[4]}",34,12,60);
                Label($"权重  进攻 {brain.weights[0]:0.00}  防守 {brain.weights[1]:0.00}\n中心 {brain.weights[2]:0.00}  双威胁 {brain.weights[3]:0.00}",-20,10,40);
                Label("经验按实战和陪练中遇到的局面累计。",-61,10,35);

                ButtonRow("返回",-161,()=>BrainHistory());
            }
            void ConfirmLearningReset()
            {
                Page("重置成长数据");
                Label("要重置"+name+"的棋风和成长记录吗？\n此操作无法撤销。",70,12,60);
                ButtonRow("取消",0,()=>BrainHistory());
                ButtonRow("确认重置",-48,()=>
                {
                    if(Training()) return;
                    if(CurrentRun()!=null) practice=null;
                    log.brain.ResetLearning();
                    BrainHistory(Persist()?"成长数据已重置。":"重置尚未写盘，请保存设置或手动存档。");
                });
            }
            void Memories(int index,string notice="")
            {
                Page("共同回忆");
                var rows=log.History().Where(e=>e.HasSummary).ToList();
                const int size=4;
                index=Math.Min(index,Math.Max(0,(rows.Count-1)/size)*size);
                Label("和"+name+"一起玩的日子",162,15);
                if(rows.Count==0) Label("还没有共同经历，去玩一局吧。",22);
                for(int n=0;n<size && index+n<rows.Count;n++)
                {
                    var entry=rows[index+n];
                    float y=113-n*54;
                    Label(entry.Moment.Length>0?entry.Moment:entry.Details,y+24,10,18);
                    var date=entry.Time.Length>=16?entry.Time.Substring(0,16):"旧记录";
                    ButtonRow($"{date}  五子棋 · {entry.Outcome}",y,
                        ()=>MatchDetail(entry,index,0,false,true)).Label.fontSize=10;
                }
                Label(notice!=""?notice:$"第 {index/size+1} / {Math.Max(1,(rows.Count+size-1)/size)} 页",-88,10);
                ButtonRow("上一页",-119,()=>Memories(index-size),-57,110).interactable=index>0;
                ButtonRow("下一页",-119,()=>Memories(index+size),57,110).interactable=index+size<rows.Count;
                ButtonRow("返回",-164,Games);
            }
            void History(int index,int filter=0,bool sheetsOnly=false,string notice="")
            {
                Page("共同战绩");
                var filters=new[]{"全部","胜","负","和","认输","辅助"};
                var rows=log.History().Where(e=>(!sheetsOnly || e.HasSheet) &&
                    (filter==0 || (filter==5 ? e.Outcome.Contains("辅助") : e.Outcome.StartsWith(filters[filter])))).ToList();
                const int size=4;
                int pages=Math.Max(1,(rows.Count+size-1)/size);
                index=Math.Min(index,(pages-1)*size);
                Label($"与{name} · 五子棋",171,14);
                Label($"你赢 {log.wins}    她赢 {log.losses}    和棋 {log.draws}",146,11);
                ButtonRow("结果 · "+filters[filter],114,()=>History(0,(filter+1)%filters.Length,sheetsOnly),-57,110);
                ButtonRow(sheetsOnly?"只看有谱":"全部记录",114,()=>History(0,filter,!sheetsOnly),57,110);
                if(rows.Count==0) Label("暂无符合条件的对局",20,12);
                for(int n=0;n<size && index+n<rows.Count;n++)
                {
                    var entry=rows[index+n];
                    string stamp=entry.Time.Length>=16?entry.Time.Substring(5,11):"旧记录";
                    string kind=!entry.HasSummary?"独立棋谱":entry.HasSheet?"可回放":"摘要";
                    var b=ButtonRow($"{stamp}    {entry.Outcome}    {kind}",70-42*n,
                        ()=>MatchDetail(entry,index,filter,sheetsOnly));
                    b.Label.fontSize=10;
                }
                Label(notice!=""?notice:$"第 {index/size+1} / {pages} 页 · 共 {rows.Count} 条",-90,10);
                ButtonRow("上一页",-122,()=>History(index-size,filter,sheetsOnly),-57,110).interactable=index>0;
                ButtonRow("下一页",-122,()=>History(index+size,filter,sheetsOnly),57,110).interactable=index+size<rows.Count;
                ButtonRow("返回",-164,Home);
            }
            void MatchDetail(LovePlusGameJournal.Entry entry,int index,int filter,bool sheetsOnly,bool memories=false)
            {
                Page("对局回忆");
                void Back(){if(memories) Memories(index); else History(index,filter,sheetsOnly);}
                void Again()=>MatchDetail(entry,index,filter,sheetsOnly,memories);
                bool playable=entry.Open(out var replay);
                Label($"{name} · 你的结果 · {entry.Outcome}",164,14);
                Label(entry.Time.Replace(" SKIP ","\n游戏时间 · SKIP ").Replace(" RT ","\n游戏时间 · RT "),124,11,44);
                Label(entry.HasSummary?entry.Details:playable?$"独立棋谱 · {replay.Count} 手":"独立棋谱",83,11,30);
                Label(entry.Moment.Length>0?entry.Moment:"",49,11,32);
                Label(entry.Interaction,8,10,48);
                Label(entry.Legacy?"旧记录没有编号，摘要和棋谱分开显示。":
                    !entry.HasSheet?"本局未保留棋谱，可在游玩记录设置中开启。":
                    !playable?"棋谱无法校验，已保留原始记录。":"黑棋是你，白棋是"+name+"。",-37,10,33);
                ButtonRow("逐手回放",-78,()=>Playback(replay,0,Again),-57,110).interactable=playable;
                ButtonRow("关键一手",-78,()=>Playback(replay,replay.Highlight,Again),57,110).interactable=playable;
                ButtonRow("删除此条记录",-119,()=>
                {
                    Page("删除记录");
                    Label("确定删除这条记录"+(entry.HasSheet?"和对应棋谱":"")+"？\n累计战绩、棋力和亲密度不变。",66,12,68);
                    ButtonRow("取消",0,Again);
                    ButtonRow("确认删除",-48,()=>
                    {
                        if(!log.RemoveEntry(entry)) {Back();return;}
                        var message=Persist()?"记录已删除":"尚未写盘，请手动保存";
                        if(memories) Memories(index,message); else History(index,filter,sheetsOnly,message);
                    });
                });
                ButtonRow("返回",-161,Back);
            }
            void Playback(LovePlusGomokuReplay replay,int start,Action back)
            {
                Page("棋谱回放");
                var owner=panel;
                var obj=CreateRectObject("回放棋盘",panel);
                SetRect((RectTransform)obj.transform,new Vector2(0,48),new Vector2(194,194));
                obj.AddComponent<RawImage>().raycastTarget=false;
                var viewer=obj.AddComponent<LovePlusGomokuBoard>();
                viewer.Coordinates=true;
                var header=Label("",166,12);
                var note=Label("",-69,10,39);
                var rail=Box(panel,"回放进度",0,-98,208,19,new Color32(215,236,233,255));
                rail.raycastTarget=true;
                var thumb=Box(rail.transform,"拖动",0,0,12,18,new Color32(38,125,127,255));
                var slider=rail.gameObject.AddComponent<Slider>();
                slider.handleRect=thumb.rectTransform;
                slider.targetGraphic=thumb;
                slider.wholeNumbers=true;
                slider.maxValue=replay.Count;
                int ply=start,speed=1;
                float[] rates={.5f,1,2,4,8};
                bool running=false;
                float elapsed=0;
                LovePlusOptionMenuItem previous=null,auto=null,next=null,challenge=null;
                previous=ButtonRow("上一步",-129,()=>Seek(ply-1),-86,56);
                auto=ButtonRow("播放",-129,Toggle,-28,56);
                next=ButtonRow("下一步",-129,()=>Seek(ply+1),30,56);
                LovePlusOptionMenuItem rate=null;
                rate=ButtonRow("1×",-129,()=>{speed=(speed+1)%rates.Length;rate.Label.text=$"{rates[speed]:0.#}×";},87,54);
                ButtonRow("返回",-169,back,-76,72);
                ButtonRow("关键手",-169,()=>Seek(replay.Highlight),0,72);
                challenge=ButtonRow("从此练习",-169,()=>
                {
                    int position=ply;
                    running=false;
                    Play(replay.At(position),()=>Playback(replay,position,back));
                },76,72);
                void Seek(int value,bool manual=true)
                {
                    ply=Mathf.Clamp(value,0,replay.Count);
                    if(manual || ply==replay.Count) running=false;
                    elapsed=0;
                    slider.SetValueWithoutNotify(ply);
                    var position=replay.At(ply);
                    viewer.Draw(position,-1);
                    header.text=$"你执黑 · {name}执白    {ply} / {replay.Count} 手";
                    note.text=replay.Explain(ply);
                    previous.interactable=ply>0;
                    next.interactable=ply<replay.Count;
                    challenge.interactable=position.Result==0 && !Training();
                    auto.Label.text=running?"暂停":ply==replay.Count?"重播":"播放";
                }
                void Toggle()
                {
                    if(ply==replay.Count) Seek(0);
                    running=!running;
                    auto.Label.text=running?"暂停":"播放";
                }
                slider.onValueChanged.AddListener(value=>Seek(Mathf.RoundToInt(value)));
                Seek(start);
                if(Application.isPlaying) viewer.StartCoroutine(Animate());
                System.Collections.IEnumerator Animate()
                {
                    while(viewer && owner==panel && Valid())
                    {
                        yield return null;
                        if(!viewer || owner!=panel || !running || applicationPaused || !Application.isFocused) continue;
                        elapsed+=Time.unscaledDeltaTime*rates[speed];
                        if(elapsed>=1f) Seek(ply+1,false);
                    }
                }
            }
            void Options(bool records,bool common=false)
            {
                Page(common?"通用设置":records?"游玩记录设置":"对局设置");
                float y=158;
                void Toggle(string title,bool on,Action update)
                {
                    ButtonRow(title+"    "+(on?"开启":"关闭"),y,()=>{update();Options(records,common);});
                    y-=34;
                }
                if(common)
                {
                    Toggle("沉浸邀请（课时与夜间）",log.immersive,()=>log.immersive=!log.immersive);
                    Toggle("性格差异",log.personality,()=>log.personality=!log.personality);
                    Toggle("互动台词",log.chat,()=>log.chat=!log.chat);
                    ButtonRow("角色显示    "+(log.hideModel?"关闭":log.portrait?"静态头像":"二头身小人"),y,()=>
                    {
                        if (log.hideModel) log.hideModel=false;
                        else if (log.portrait) {log.hideModel=true; log.portrait=false;}
                        else log.portrait=true;
                        Options(false,true);
                    }); y-=34;
                    Toggle("结算消耗 1 行动点",log.cost,()=>log.cost=!log.cost);
                    Toggle("影响恋爱关系",log.friendship,()=>log.friendship=!log.friendship);
                    Toggle("保存共同经历",log.memories,()=>log.memories=!log.memories);
                ButtonRow("对局音量    "+(4-log.quietSteps)*25+"%",y,()=>{log.quietSteps=(log.quietSteps+1)%5;Options(false,true);});
                }
                else if(records)
                {
                    Toggle("保存基本战绩",log.stats,()=>log.stats=!log.stats);
                    Toggle("五子棋 · 保存棋谱",log.recordMoves,()=>log.recordMoves=!log.recordMoves);
                    long bytes=log.scoresheets.Sum(s=>(long)Encoding.UTF8.GetByteCount(s??""));
                    Label($"棋谱 {log.scoresheets.Count} 局 · 内容 {bytes:N0} 字节",31,11);
                    ButtonRow("清除详细记录",-7,()=>
                    {
                        Page("清除棋谱");
                        Label("清除此角色的全部棋谱？\n战绩与共同经历将保留。",48,12,62);
                        ButtonRow("取消",0,()=>Options(true));
                        ButtonRow("确认清除",-45,()=>{log.scoresheets.Clear();Options(true);});
                    }).interactable=log.scoresheets.Count>0;
                    Label("记录保存在当前存档中，不会自动上传。\n共同经历保留最近 100 局，棋谱可单独清除。\n为以后的 AI 陪伴功能做准备。",-81,10,72);
                }
                else
                {
                    if (log.brain.natural) InitialTierButton(y,()=>Options(false));
                    else ButtonRow("难度    "+new[]{"自动成长","轻松","普通","认真"}[log.difficulty],y,
                        ()=>{log.difficulty=(log.difficulty+1)%4;Options(false);});
                    y-=34;
                    Toggle("允许悔棋",log.undo,()=>log.undo=!log.undo);
                    ButtonRow("棋盘辅助",38,BoardOptions);
                    ButtonRow("游玩记录设置",-6,()=>Options(true));
                }
                ButtonRow("保存并返回",-161,()=>{bool saved=Persist(); if(common) Games(); else if(records) Options(false); else Home(); if(!saved) Label("尚未写盘，请返回房间手动保存。",-182,10,20);});
            }
            void BoardOptions()
            {
                Page("棋盘辅助");
                ButtonRow("棋盘坐标    "+(log.coordinates?"开启":"关闭"),104,()=>{log.coordinates=!log.coordinates;BoardOptions();});
                ButtonRow("辅助线    "+(log.noGuides?"关闭":"开启"),58,()=>{log.noGuides=!log.noGuides;BoardOptions();});
                ButtonRow("返回",-161,()=>Options(false));
            }
            void Invite()
            {
                if(Training()) {PracticeScreen(false);return;}
                Page("五子棋");
                Label(log.brain.natural?(log.brain.coach?"自然成长 · 教练可用":"自然成长"):"固定评分",96,10);
                Label("邀请"+name+"对局",127,16);
                Label("15 × 15  ·  自由规则\n你执黑先行，连成五子或以上获胜。\n轻触选点，再点同一处或按「落子」。",61,11,76);
                Label((skip!=null?"SKIP · 不消耗行动点":log.cost?"结算消耗 1 行动点":"不消耗行动点")+"  /  "+(log.recordMoves?"保存棋谱":"不保存棋谱"),3,10);
                if (log.immersive)
                {
                    var now=GameClock();
                    var calendar=new LovePlusLoverCalendar(session.StoryMode.Profile,
                        progress.ProfileConfessionDate, girl);
                    bool night=now.Hour>=23 || now.Hour<7;
                    bool school=now.Hour>=8 && now.Hour<16 && !calendar.IsSchoolHoliday(now);
                    if (night || school)
                    {
                        Label(night?"休息时间，明天再邀请吧。":"上课时间，放学后再邀请吧。",-47);
                        ButtonRow("返回",-99,Home);
                        return;
                    }
                }
                Label(log.chat ? name+"：「"+(girl==1?"这次我可不会输！":girl==2?"一起下盘棋吧。":"好呀，请多指教♪")+"」" : "对局准备就绪",-25,10);
                bool enough=skip!=null || !log.cost || (progress.PlayerActive?.Effective??0)>0;
                ButtonRow(enough?"确认邀请":"行动点不足",-61,()=>Play()).interactable=enough;
                ButtonRow("返回",-108,Home);
            }
            Games();
            void Play(LovePlusGomoku initial=null,Action returnToReplay=null)
            {
                bool exercise=initial!=null;
                Page(exercise?"复盘练习":"五子棋");
                var game=initial??new LovePlusGomoku();
                int floor=game.Count+(game.Turn==2?1:0);
                bool CanUndo()=>log.undo && game.Count>=floor+2;
                var started=Time.realtimeSinceStartup;
                var level=log.brain.natural?2:log.difficulty!=0?log.difficulty:Math.Min(3,1+(log.wins+log.losses+log.draws)/10);
                var style=log.personality?girl:-1;
                int cursor=-1, takebacks=0;
                bool ended=false, confirming=false, thinking=false, assisted=false;
                int nextStyle=0,hints=0,easy=0,serious=0,partnerUndos=0;
                bool undoOffer=false;
                float adjustment=log.adaptation.Adjustment;
                bool chatting=false, requestedUndo=false;
                var effectsRandom = new System.Random();
                var sounds = panel.gameObject.AddComponent<LovePlusGomokuAudio>();
                void Sound(Cue cue, float delay=0) => sounds.Play(cue, (gameSettings?.SoundEffectVolume ?? 1f)*(4-log.quietSteps)/4f, delay);
                LovePlusHomeSdPresenter sd = null;
                void MoodForTurn(Mood mood) { if (sd != null) sd.SetBoardMood(mood); }
                var boardRoot=CreateRectObject("Gomoku Board",panel);
                SetRect((RectTransform)boardRoot.transform,new Vector2(0,4),new Vector2(230,230));
                boardRoot.AddComponent<RawImage>();
                var board=boardRoot.AddComponent<LovePlusGomokuBoard>();
                board.Coordinates=log.coordinates;
                board.Guides=!log.noGuides;
                board.Draw(game,cursor);
                var teal=new Color32(46,112,120,255);
                float captionX=log.hideModel?0:31;
                if (!log.hideModel)
                {
                    Box(panel,"头像框",-86,156,60,65,teal);
                    Box(panel,"头像底",-86,156,57,62,Color.white);
                }
                Box(panel,"姓名牌",captionX,176,163,22,teal);
                Box(panel,"气泡边框",captionX,151,163,25,new Color32(172,211,209,255));
                Box(panel,"对话气泡",captionX,151,161,23,Color.white);
                Box(panel,"回合提示",0,-125,230,22,new Color32(210,234,232,255));
                sd=PartnerAvatar(-86,156,effectsRandom);
                var partnerText=Label(name+"  ·  白棋",176,12);
                partnerText.color=Color.white;
                var speech=Label(log.chat ? (style==1?"放马过来吧！":style==2?"慢慢来，不急哦。":"请多指教♪"):"你执黑先行",151,10);
                foreach (var text in new[]{partnerText,speech})
                {
                    text.rectTransform.sizeDelta=new Vector2(159,21);
                    text.rectTransform.anchoredPosition+=new Vector2(captionX,0);
                }
                var status=Label("轮到你了  ·  轻触棋盘选点",-126,10);
                string Cell(int i) => log.coordinates ? $"{i%15+1}列 {i/15+1}行" : $"{(char)('A'+i%15)}{1+i/15}";
                var chatButton=Box(panel,"聊天",captionX,129,90,18,teal);
                chatButton.raycastTarget=true;
                AddText("快捷聊天",chatButton.transform,"快捷聊天",11,Color.white,Vector2.zero,new Vector2(86,18),TextAnchor.MiddleCenter).raycastTarget=false;
                LovePlusOptionMenuItem undo=null, place=null, leave=null;
                undo=ButtonRow("悔棋",-162,Undo,-78,76);
                place=ButtonRow("落子",-162,Confirm,0,76);
                leave=ButtonRow("退出",-162,Leave,78,76);
                undo.interactable=place.interactable=false;
                var chatTap=chatButton.gameObject.AddComponent<Button>();
                chatTap.targetGraphic=chatButton;
                chatTap.onClick.AddListener(Chat);
                void Chat()
                {
                    if (!Valid() || thinking || confirming || chatting || ended) return;
                    chatting=true;
                    var overlay=Box(panel,"快捷聊天",0,0,240,388,new Color32(13,45,55,170));
                    overlay.raycastTarget=true;
                    var oldPanel=panel;
                    panel=overlay.transform;
                    Box(panel,"聊天卡片",0,0,229,274,new Color32(240,250,249,255));
                    Label("和"+name+"说句话",114,14);
                    Label(exercise?"练习不会改动原棋谱和学习记录。":"提示、点评或调整棋力会标为辅助局，不学习。",91,9);
                    void Say(string title,float y,Action action)
                    {
                        ButtonRow(title,y,()=>
                        {
                            chatting=false;
                            overlay.gameObject.SetActive(false);
                            Destroy(overlay.gameObject);
                            action();
                        });
                    }
                    Say("手下留情啊！",64,()=>{nextStyle=-1;easy++;assisted=true;speech.text="好吧，下一手让让你～";});
                    Say("下一手认真点！",28,()=>{nextStyle=1;serious++;assisted=true;speech.text="那我就不客气啦！";});
                    Say("给我个提示吧",-8,()=>
                    {
                        hints++; assisted=true;
                        cursor=game.Choose(effectsRandom,3,-1);
                        board.Draw(game,cursor);
                        place.interactable=true;
                        status.text=$"建议选点 {Cell(cursor)} · 点击落子确认";
                        speech.text=game.Comment(cursor);
                    });
                    Say("这一步怎么样？",-44,()=>
                    {
                        if (cursor<0) {speech.text="先在棋盘上选一个点吧。";return;}
                        hints++; assisted=true;
                        speech.text=game.Comment(cursor);
                    });
                    Say("请让我悔一步",-80,()=>{if(CanUndo()) Undo();else speech.text="现在还不能悔棋哦。";});
                    Say("关闭",-116,()=>{});
                    panel=oldPanel;
                }
                board.Selected=i=>
                {
                    if (!Valid() || chatting || ended || thinking || confirming || game[i]!=0) return;
                    if(cursor==i) {Confirm();return;}
                    undoOffer=false;
                    cursor=i;
                    board.Draw(game,cursor);
                    status.text=$"已选 {Cell(i)}  ·  再点一次确认";
                    place.interactable=true;
                };
                if(exercise)
                {
                    leave.Label.text="退出练习";
                    status.text="练习局 · 不计战绩和成长";
                    if(game.Turn==2) WhiteTurn();
                }
                void Confirm()
                {
                    if (!Valid() || chatting || thinking) return;
                    if (ended) {if(exercise) returnToReplay(); else Invite();return;}
                    if (confirming) {Finish(true);return;}
                    if(cursor<0 || !game.Play(cursor)) return;
                    cursor=-1;
                    Sound(Cue.Black);
                    board.Draw(game,cursor);
                    if(game.Result!=0) {Finish(false);return;}
                    WhiteTurn();
                }
                void WhiteTurn()
                {
                    undoOffer=false;
                    thinking=true;
                    place.interactable=undo.interactable=leave.interactable=false;
                    MoodForTurn(Mood.Thinking);
                    status.text=name+"正在思考…";
                    int move=nextStyle==0 ? game.Reply(random,level,style,log.brain,adjustment)
                        : game.RequestedReply(effectsRandom,nextStyle>0);
                    nextStyle=0;
                    float delay=game.ReplySeconds(move,effectsRandom.NextDouble());
                    bool hint=game.Asked && log.brain.showHelp;
                    if (hint) status.text=name+"正在请教教练…";
                    speech.text=log.chat && delay>=1.2f && effectsRandom.NextDouble()<.55
                        ? ThinkingLine(hint) : "…";
                    if (Application.isPlaying) board.StartCoroutine(WaitForReply(move,delay));
                    else Reply(move);
                }
                string ThinkingLine(bool hint)
                {
                    if (hint) return style==1?"我去问问看！":style==2?"听听教练怎么说吧。":"让我请教一下吧。";
                    bool alternate=effectsRandom.Next(2)==0;
                    return style switch
                    {
                        0 => alternate?"唔，这样下可以吗？":"让我再想一下好吗？",
                        1 => alternate?"等一下，我看到了！":"哼，别催嘛。",
                        2 => alternate?"这一步很有意思呢。":"让我猜猜你在想什么～",
                        _ => alternate?"再想一想…":"下在哪里好呢？"
                    };
                }
                System.Collections.IEnumerator WaitForReply(int move,float delay)
                {
                    // The board owns this coroutine. Closing the page cancels it.
                    yield return new WaitForSecondsRealtime(delay);
                    if (board && board.isActiveAndEnabled && Valid() && !ended && thinking) Reply(move);
                }
                void Reply(int move)
                {
                    if (!game.Play(move)) throw new InvalidOperationException("Invalid white move.");
                    thinking=false;
                    leave.interactable=true;
                    Sound(Cue.White);
                    MoodForTurn(Mood.Placed);
                    board.Draw(game,cursor);
                    if(game.Result!=0) {Finish(false);return;}
                    place.interactable=false;
                    undo.interactable=CanUndo();
                    leave.Label.text=exercise?"退出练习":"认输";
                    int last=game.Last;
                    status.text=$"白棋 {Cell(last)} · 第 {game.Count} 手";
                    if (game.Asked && log.brain.showHelp)
                        status.text+=game.Followed?" · 采纳教练建议":" · 已咨询教练";
                    if (log.chat && CanUndo() && !requestedUndo && game.Count>=8 && effectsRandom.Next(8)==0)
                    {
                        requestedUndo=undoOffer=true;
                        speech.text="这手没想好…能悔棋吗？";
                        status.text="点悔棋同意，继续选点则拒绝";
                        return;
                    }
                    if(log.chat && style==2 && adjustment<-.25f && game.Count==4)
                    {
                        speech.text="要不要点聊天看看提示？";
                        return;
                    }
                    speech.text=log.chat?(style==1?"看你怎么接这手！":style==2?"换你了哦。":"我下好了。"):"轮到你了";
                }
                void Undo()
                {
                    if(ended) {if(!exercise) History(0);return;}
                    if(thinking || chatting || !CanUndo() || confirming || !game.UndoPair()) return;
                    Sound(Cue.Undo);
                    MoodForTurn(Mood.Idle);
                    if(undoOffer) partnerUndos++;
                    undoOffer=false;
                    takebacks++; cursor=-1;
                    board.Draw(game,cursor);
                    undo.interactable=CanUndo();
                    place.interactable=false;
                    leave.Label.text=exercise?"退出练习":game.Count==0?"退出":"认输";
                    status.text="已撤回双方各一手";
                    speech.text=log.chat?"那就再想想吧。":"轮到你了";
                }
                void Leave()
                {
                    if (thinking || chatting) return;
                    if(exercise) {returnToReplay();return;}
                    if (ended || game.Count==0) {Home();return;}
                    confirming=!confirming;
                    status.text=confirming?"认输会记录为负局，确定吗？":"轮到你了";
                    place.Label.text=confirming?"确认认输":"落子";
                    place.interactable=confirming || cursor>=0;
                    leave.Label.text=confirming?"取消":"认输";
                    undo.interactable=!confirming && log.undo;
                }
                void Finish(bool resigned)
                {
                    if(ended || !Valid()) return;
                    ended=true;
                    chatButton.gameObject.SetActive(false);
                    bool lost=resigned || game.Result==2;
                    Sound(lost ? Cue.Loss : game.Result==1 ? Cue.Win : Cue.Draw, resigned ? 0f : .1f);
                    MoodForTurn(lost ? Mood.Won : game.Result==1 ? Mood.Lost : Mood.Draw);
                    if(exercise)
                    {
                        partnerText.text=game.Result==1?"练习获胜":game.Result==2?name+"获胜":"和棋";
                        speech.text="再试试别的走法吧。";
                        status.text="练习结束 · 未改变原对局";
                        undo.interactable=place.interactable=false;
                        leave.Label.text="回到棋谱";
                        leave.interactable=true;
                        return;
                    }
                    var now=GameClock();
                    var deviceTime=LoverDeviceNow;
                    var events=new System.Collections.Generic.List<string>();
                    if(easy>0) events.Add($"让棋请求 {easy} 次");
                    if(serious>0) events.Add($"认真请求 {serious} 次");
                    if(hints>0) events.Add($"提示或点评 {hints} 次");
                    if(requestedUndo) events.Add(partnerUndos>0?"同意她悔棋":"她请求过悔棋");
                    log.Finish(game,resigned,deviceTime,(int)(Time.realtimeSinceStartup-started),takebacks,assisted,now,skip!=null,string.Join(" · ",events));
                    if(log.adaptation.mode!=0)
                        log.adaptation.Record(resigned?2:game.Result,resigned,takebacks-partnerUndos,hints,easy,serious);
                    string effects=assisted?" · 辅助局":"";
                    if(skip==null && log.cost && progress.PlayerActive?.Effective>0)
                    {
                        progress.PlayerActive.Add(-1);
                        effects+="  行动点−1";
                    }
                    var date=deviceTime.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture);
                    if(!resigned && log.friendship && partner.IsActive && partner.Friendship.HasValue &&
                        partner.Friendship.Value<0x183b2 && string.CompareOrdinal(date,log.rewardDate)>0)
                    {
                        partner.AddFriendshipDelta(1);
                        log.rewardDate=date;
                        effects+="  亲密度+1";
                    }
                    bool saved=Persist();
                    partnerText.text=resigned?"你已认输":game.Result==1?"你赢了":game.Result==2?name+"赢了":"和棋";
                    speech.text=log.chat?(girl==1?"再来！这次我可要赢！":girl==2?"还想再陪我下一局吗？":"再一起下一局，好吗？"):"对局结束";
                    status.text=(saved?"已保存":"未写盘，请手动保存")+effects;
                    undo.Label.text="战绩"; place.Label.text="再来一局"; leave.Label.text="返回";
                    undo.interactable=place.interactable=true;
                }
            }
        }
    }
}
