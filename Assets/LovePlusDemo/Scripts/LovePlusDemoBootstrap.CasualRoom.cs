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
        private static string GameHelp(string key) => key switch
        {
            "难度" => "想让她一直保持同一水平，选轻松、普通或认真，并关闭自动调节难度。越认真，越少随意落子。\n\n选「按局数升级」，她从轻松开始，累计战绩满 10 局升到普通，满 20 局升到认真。输赢都算，关闭基本战绩后局数不再增加。",
            "起始水平" => "想陪她从头学，选零基础或初学者。想一开始就有来有回，可以选入门或普通。\n\n调高后，她会立刻更容易发现机会和危险。调低也会立刻生效，之前攒的经验仍然保留。熟练档的能力条一开始就会满。",
            "棋力模式" => "经典模式像普通单机五子棋。她看棋盘决定下哪儿，不从输赢中学习。想自己选难度，去「对局设置」。\n\n成长模式让她从你选的水平起步。她会从实战和陪练中积累经验，逐渐学会进攻和防守。切回经典模式会暂停学习，再切回来能接着学。",
            "学习教练的下法" => "教练和她想下的位置不一样时，她可以在局后学习两种下法的差别。即使这次没听教练的，以后也可能换种下法。\n\n想让她自己摸索就关闭。她仍能在对局中求助。需要先选成长模式并开启「对局教练」。",
            "成长速度" => "想慢慢陪她进步，选缓慢。想早点看到变化，选积极。越积极，一局棋对她下棋习惯的影响越大。\n\n同样的经验也会换算出不同的水平，所以切换后能力条可能马上变化。已经攒下的经验不会丢。",
            "对局教练" => "你和她下棋时，教练帮的是她。几个落点看起来差不多，或你的攻势比较危险时，她可能请教练帮忙选。\n\n想看她独立发挥就关闭。成长模式下仍可去「陪她练棋」，让教练单独跟她对战。",
            "求助频率" => "遇到难题时，选「极少」让她多靠自己，选「经常」让她更常问教练。\n\n开局前五手她不会求助。之后也要看局面和本局剩余次数，不会每手都问。",
            "指导方式" => "提示：只提醒她该进攻还是防守，位置由她选。\n\n建议：教练指出具体位置，她可以不听。\n\n最佳：直接下在教练推荐的位置。想保留她自己的判断，推荐「建议」。",
            "每局求助" => "限制教练一盘棋里能帮她几次。问了就算一次，即使最后没照着下。用完后她要自己下完这局。\n\n下一局次数重新计算。选「不限」也要看局面和求助频率。",
            "显示求助结果" => "想知道她刚才那步好棋有没有人指点，就打开。落子和教练推荐的位置相同，会记作采纳。\n\n关闭只隐藏提示，她仍能求助，棋力也不受影响。",
            "保存基本战绩" => "决定大厅里的胜、负、和是否继续累计。认输算你输一局。关闭后保留原有数字，也会暂停按局数升级。\n\n成长模式仍可学习。回忆和棋谱是否保存，各有独立开关。",
            "保存共同经历" => "想回顾哪天和她下了多久、谁赢了、悔了几次棋，就打开。共同回忆保留最近 100 局摘要，仅存在本地。\n\n这些记录可供以后的 AI 陪伴功能使用。想逐步重看落子，还要打开「保存棋谱」。",
            "五子棋 · 保存棋谱" => "想回看关键一步，或从输掉前的某一步重新练习，就在开局前打开。只记录悔棋后保留的走法。\n\n棋谱会占用存档空间。关闭后旧棋谱还在，没录的棋局无法补录。换手机请用完整备份。",
            "沉浸邀请（课时与夜间）" => "想配合她的作息就打开。上学日 8 点到 16 点，以及每天 23 点到次日 7 点，她不会接局。\n\n实时模式看当前作息，SKIP 看游戏里的日期和时间。想随时开局就关闭。",
            "性格差异" => "开启后，爱花会更看重防守，凛子更喜欢主动进攻。她们的求助习惯和部分台词也会不同。\n\n关闭后使用相同的基础偏好，各自学到的经验和棋风仍然保留。",
            "互动台词" => "开启后，她会在思考和落子时说话，有时还会主动请求悔棋。\n\n想安静下棋就关闭。轮到谁、对局结果等提示仍会显示，你也可以主动找她聊天。",
            "角色显示" => "想看她思考和输赢时的动作，选二头身。手机发热或画面卡顿时，可以试试静态头像。\n\n隐藏后可以专心看棋盘，她照常下棋和学习。想让她少说话，请调整「互动台词」。",
            "允许悔棋" => "一次撤回双方各一手，由你重新选点。开启互动台词后，从第 8 手起，她发现自己漏防或错过胜机时可能请求悔棋，每局最多一次。点「悔棋」同意，继续选点就拒绝。\n\n撤回的走法不留在最终棋谱里。\n\n开了自动调节难度后，你频繁主动悔棋，她之后可能会放松一些。",
            "结算消耗 1 行动点" => "想把下棋当作当天的一项活动就打开。实时模式每局结算扣 1 点，认输也扣。行动点不够时不能开局。\n\nSKIP 模式、教练陪练和复盘练习都不扣。只想随时玩几局就关闭。",
            "影响恋爱关系" => "开启后，每天第一次正常下完一局，亲密度未满时加 1 点。赢、输、和都可以，认输不加，输棋也不扣。\n\n按手机日期计算，实时和 SKIP 共用这一次机会。陪练和复盘练习不计入。",
            "训练局数" => "她执白，教练执黑。选 5 局，她就和教练连下 5 盘。每下完一盘就学一次，下一盘能用上刚学到的经验。\n\n想看她怎么下，先选 1 局。想多练几盘，可以选 5 局以上。中途停止只保留下完的棋局。",
            "教练水平" => "这里选的是陪她练棋的对手有多强。轻松的教练更容易失误，认真的教练下得更稳，她可能得花更多心思防守。\n\n调高不会直接多给经验，也不改变你和她下棋时的教练提示。",
            "训练经验倍率" => "遇到同样的棋形，实战能攒 1 点经验，选 0.25× 的陪练就攒四分之一点。小数会留着，凑满 1 点才显示。\n\n想让实战占大头，选 0.25×。想让训练更快改变她的下法，选 1×。倍率不影响播放速度。",
            "棋盘坐标" => "打开后棋盘边上会显示行列号。她提示你下在第几列、第几行时，顺着编号就能找到那个交叉点。",
            "辅助线" => "点一下棋盘，先看亮起的横线和竖线在哪里相交，确认没有点偏再落子。辅助线不会替你选位置，也不影响她学习。",
            "对局音量" => "只调落子、悔棋和胜负音效。想让棋子声小一点又不影响音乐，可以把这里调低。\n\n100% 跟随游戏音效音量。游戏音效已经静音时，这里调到最大也听不到。",
            "成长记录" => "进攻和防守看她能否发现机会、及时堵住你。活三是两头都留有空间的三连，双威胁是一步同时制造两处危险。开局看前几手的布局。翻页可查看全部 11 项能力，包括连四、组合防守、注意力、全局观察、攻防兼顾和局势判断。\n\n百分比反映她判断这类局面的能力，不代表胜率。加号后是最近一次增加的整点经验。只要遇到能学的局面，输了也能有收获。",
            "落子诊断" => "在快捷聊天里打开「开发者诊断」，先看她为什么这样下，再点「看棋盘」对照候选位置、漏看的威胁和教练建议。评分用来比较同一手的候选点，不是胜率。只解释白棋已下完的一手，不会保存诊断。\n\n习惯可能改变首选位置，教练仍有可能让她改下别处。经典模式和主动让棋会单独说明。",
            "记录玩家习惯" => "默认关闭。在成长模式开启后，只统计你和她自然下完的正式对局。用过对局辅助、认输、教练训练和复盘练习都不计。只在本机保留最近 20 局的统计。满 4 局后，从下一局起，她会根据这些习惯轻微调整下法。关闭后暂停统计和调整。\n\n首手看你是否落在中央 5×5。从第二颗黑棋起，横、竖和两个斜向各看落点是否紧挨自己的棋子，一手可计多个方向。跟进看落点是否在你上一步两格内。\n\n主动造四按全部黑棋落子计算。堵白棋必胜点只看白棋下一手就能赢的黑棋回合。每项的分母是遇到这种判断机会的次数。",
            "重置成长数据" => "会清掉她学到的棋风、各项经验、实战学习局数、求助统计、玩家习惯样本和训练成绩，回到所选起始水平。\n\n你们的胜负记录、共同回忆、棋谱和自动调节难度的近期记录都会保留。确认后无法撤销。",
            "自动调节难度" => "百分比是希望你赢的比例。想轻松玩选 70%，想有来有回选 50%，想挑战自己选 35%。不保证十局恰好赢几局。\n\n先观察 3 局，再参考最近最多 20 局。你常输、认输或悔棋，她可能放松些。常赢或要求认真，她可能更认真。关闭后保留记录，不减少她的经验。",
            "下棋习惯" => "翻页可查看 11 项累计经验。下面的数字表示她挑选落点时，会给哪些走法额外加分或减分。\n\n例如中心为负，表示她不那么偏爱靠近棋盘中央的落点。负数不代表退步，零也不代表不会下。",
            "后台训练" => "你可以离开观战画面，在游戏里做别的事。切到其他应用或锁屏后，训练会暂停。\n\n回五子棋大厅可查看进度或继续观战。换存档前请先停止并保存。陪练不扣行动点，不影响亲密度和你们的战绩。",
            "训练报告" => "胜负从她的角度统计。翻页可查看 11 项经验，箭头前后是训练开始和结束时的经验。即使一局没赢，她也可能练到了防守。\n\n没遇到某类局面，或经验还没凑够 1 点，数字就可能不变。中途停止时，没下完的那盘不计入。",
            "辅助与认输" => "向她要提示、请她点评、放水或认真下，本局会标为「辅助」。胜负照算，她会跳过这局的棋力学习。\n\n普通对局中你认输算负。双方合计不足 8 手时她不拿经验，之后按局面折算。开启自动调节难度时，认输和求助也会影响她之后的发挥。",
            _ => null
        };

        private static readonly string[] GrowthSkills =
        {
            "进攻", "防守", "活三", "双威胁", "开局", "连四", "组合防守", "注意力", "全局观察", "攻防兼顾", "局势判断"
        };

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
            // A game page is disposable. Keep the live presenter (including any
            // in-flight import) under an active parent only during the page swap.
            LovePlusHomeSdPresenter partnerSd=null;
            void Page(string title,bool leaveGomoku=false)
            {
                if(CurrentRun() is PracticeRun run) {run.Refresh=null;run.Watching=false;}
                if(leaveGomoku || log.hideModel || log.portrait) partnerSd=null;
                if(partnerSd)
                {
                    partnerSd.BoardReady=null;
                    partnerSd.SetBoardVisible(false);
                    partnerSd.transform.SetParent(safeAreaRoot,false);
                }
                StopLoverInventoryUi();
                loverInventoryRoot=CreateLoverRoomPage("Casual Room",title);
                if(partnerSd) partnerSd.transform.SetParent(loverInventoryRoot.transform,false);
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
            void HelpIcon(string key,float y,float x=96)
            {
                var parent=panel;
                var help=Box(parent,"说明 "+key,x,y,29,29,new Color32(57,129,133,255));
                help.raycastTarget=true;
                AddText("问号",help.transform,"?",15,Color.white,Vector2.zero,new Vector2(26,26),TextAnchor.MiddleCenter).raycastTarget=false;
                var info=help.gameObject.AddComponent<Button>();
                info.targetGraphic=help;
                info.onClick.AddListener(()=>
                {
                    if (!parent || !parent.gameObject.activeInHierarchy || !Valid()) return;
                    var shade=Box(parent,"帮助背景",0,0,240,388,new Color32(13,45,55,165));
                    shade.raycastTarget=true;
                    var dialog=LovePlusInformationDialog.Create(shade.transform,uiFont,"设置说明",Vector2.zero,key+" · "+name);
                    dialog.ShowAcknowledgement(GameHelp(key),()=>Destroy(shade.gameObject),"知道了");
                });
            }
            LovePlusOptionMenuItem ButtonRow(string label,float y,Action action,float x=0,float width=222)
            {
                var parent=panel;
                var key=label.Split(new[]{"    "},StringSplitOptions.None)[0];
                if (GameHelp(key)!=null)
                {
                    HelpIcon(key,y,x+width/2-15);
                    width-=34;
                    x-=17;
                }
                var button=LovePlusOptionMenuItem.Create(panel,uiFont,label,label,new Vector2(x,y),
                    ()=>{ if (parent && parent.gameObject.activeInHierarchy && Valid()) action(); },
                    width,TextAnchor.MiddleCenter,34);
                button.Label.fontSize=width<100?10:12;
                button.Label.rectTransform.offsetMin=new Vector2(4,6);
                button.Label.rectTransform.offsetMax=new Vector2(-4,-1);
                return button;
            }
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
                Page("更多游戏",leaveGomoku:true);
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
                Card("五子棋",log.brain.natural?"成长模式":"经典模式",Home);
                ButtonRow("共同回忆",-51,()=>Memories(0));
                ButtonRow("通用设置",-96,()=>Options(false,true));
                ButtonRow("返回小游戏",-154,ShowLoverMinigames);
            }
            LovePlusHomeSdPresenter PartnerAvatar(float x,float y,System.Random effectsRandom)
            {
                if(log.hideModel) return null;
                var parent=panel;
                void Portrait()=>LovePlusGalleryMenuStyle.Texture(parent,"Portrait",
                    new[]{"Gal_M_face01","Gal_R_face01","Gal_N_face01"}[girl],new Vector2(x,y),new Vector2(54,54));
                if(log.portrait) {Portrait();return null;}
                bool create=!partnerSd;
                if(create)
                {
                    var avatar=CreateRectObject("Partner",parent);
                    SetRect((RectTransform)avatar.transform,new Vector2(x,y),new Vector2(56,60));
                    var image=avatar.AddComponent<RawImage>();
                    image.raycastTarget=false;
                    image.enabled=false;
                    partnerSd=avatar.AddComponent<LovePlusHomeSdPresenter>();
                }
                var sd=partnerSd;
                sd.transform.SetParent(parent,false);
                ((RectTransform)sd.transform).anchoredPosition=new Vector2(x,y);
                sd.SetBoardVisible(true);
                sd.SetBoardMood(Mood.Idle);
                // Edit-mode UI tests exercise the same ownership path without
                // importing an external model or running play-mode coroutines.
                if(!Application.isPlaying || sd.LoadError!=null) {Portrait();return sd;}
                if(sd.IsReady) return sd;
                var pending=AddText("头像加载中",parent,"…",15,Ink,new Vector2(x,y),new Vector2(50,24),TextAnchor.MiddleCenter);
                pending.raycastTarget=false;
                sd.BoardReady=ready=>
                {
                    if(!parent || !pending || !parent.gameObject.activeInHierarchy) return;
                    pending.gameObject.SetActive(false);
                    if(!ready) Portrait();
                };
                if(create)
                    sd.Configure(girl,()=>LovePlusHomeSdRules.Select(girl,GameClock(),0,false,false,false,
                        limit=>(uint)effectsRandom.Next((int)limit)),GameClock,()=>false,()=>(float)effectsRandom.NextDouble(),null);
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
                Label(log.chat ? name+"：「"+log.Welcome(log.personality?girl:-1)+"」" : "15 × 15  ·  自由规则",96,11);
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
                ButtonRow("她的棋风",-124,ShowForm);
                ButtonRow("返回更多游戏",-165,Games);
            }
            void ShowForm()
            {
                Page("她的棋风");
                var form=log.RecentForm();
                if(!log.memories)
                {
                    Label("共同经历已关闭",55,15);
                    Label("在通用设置开启「保存共同经历」后\n就能根据对局记录观察她的棋风。",0,11,50);
                }
                else
                {
                    Label(name+"  ·  "+form.Title,135,16);
                    Label($"最近 {form.Games} 局有效对局（最多 20 局）",104,11);
                    Label($"主动进攻    {form.Attacks} 次",64,14);
                    Label($"主动防守    {form.Guards} 次",35,14);
                    Label($"一手攻防    {form.Both} 次",6,14);
                    Label("白棋造活三或四算进攻，阻止你\n这样下算防守。两者同时做到，\n只记一次「一手攻防」。",-47,11,55);
                    Label("直接获胜、挡五和普通落子不计。\n满 3 局且有 6 次选择后给出评价。",-104,11,42);
                }
                ButtonRow("返回",-161,Home);
            }
            void InitialTierButton(float y,Action refresh)
            {
                var brain=log.brain;
                var tiers=new[]{"零基础","初学者","入门","普通","熟练"};
                ButtonRow("起始水平    "+tiers[brain.tier],y,()=>
                {
                    brain.tier=(brain.tier+1)%tiers.Length;
                    refresh();
                });
            }
            void BrainSettings(string status="")
            {
                Page("棋力与教练");
                var brain=log.brain;
                ButtonRow("棋力模式    "+(brain.natural?"成长模式":"经典模式"),152,()=>
                {
                    if(Training()) {PracticeScreen(false);return;}
                    brain.natural=!brain.natural;
                    BrainSettings();
                });
                if (brain.natural) InitialTierButton(115,()=>BrainSettings());
                ButtonRow("学习教练的下法    "+(brain.imitate?"开启":"关闭"),brain.natural?78:110,()=>
                {
                    brain.imitate=!brain.imitate;
                    BrainSettings();
                }).interactable=brain.natural && brain.coach;
                ButtonRow("成长速度    "+new[]{"缓慢","标准","积极"}[brain.rate],brain.natural?41:68,()=>
                {
                    brain.rate=(brain.rate+1)%3;
                    BrainSettings();
                }).interactable=brain.natural;
                if (brain.natural)
                {
                    ButtonRow("教练设置",4,CoachSettings,-57,110);
                    ButtonRow("玩家习惯",4,()=>PlayerHabits(),57,110);
                }
                else ButtonRow("教练设置",26,CoachSettings);
                ButtonRow("成长记录",brain.natural?-33:-16,()=>BrainHistory());
                ButtonRow("玩法说明",brain.natural?-70:-58,BrainHelp,-57,110);
                ButtonRow("自动调节难度",brain.natural?-70:-58,AdaptiveSettings,57,110);
                Label(status.Length>0?status:brain.natural?"她可以从实战和陪练中学习。":"经典模式下暂停学习和教练。",-107,10,32);
                ButtonRow(status.Length==0?"保存并返回":"重试保存",-161,()=>
                {
                    if (Persist()) Home();
                    else BrainSettings("本次设置尚未写盘，请返回房间手动保存。");
                },status.Length==0?0:-39,status.Length==0?222:142);
                if (status.Length>0) ButtonRow("返回",-161,Home,78,72);
            }
            void PlayerHabits(string notice="")
            {
                Page("玩家习惯");
                var habits=log.brain.habits;
                ButtonRow("记录玩家习惯    "+(habits.enabled?"开启":"关闭"),151,()=>
                {
                    habits.enabled=!habits.enabled;
                    PlayerHabits();
                });
                Label($"已记录 {habits.Games}/20 局 · "+(!habits.enabled?"已关闭":habits.Games<4?"观察中":"轻微调整已启用"),112,11);
                for(int i=0;i<8;i++) Label(habits.Describe(i),83-21*i,11,20);
                Label(notice,-96,10,22);
                ButtonRow("清除习惯统计",-124,ConfirmHabitReset).interactable=habits.Games>0;
                ButtonRow("返回",-161,()=>BrainSettings());
            }
            void ConfirmHabitReset()
            {
                Page("清除习惯统计");
                Label("要清除所有已记录的玩家习惯吗？\n清除后将从零重新累计。",65,12,54);
                ButtonRow("取消",0,()=>PlayerHabits());
                ButtonRow("确认清除",-44,()=>
                {
                    log.brain.habits.Clear();
                    PlayerHabits("已清除，选「保存并返回」写入存档。");
                });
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
                ButtonRow("指导方式    "+new[]{"提示","建议","最佳"}[brain.strength],64,()=>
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
                Label(brain.natural?"局面接近或受到威胁时，角色可能求助。":"切回成长模式后，恢复这里保留的设置。",-90,10);
                ButtonRow("返回",-161,()=>BrainSettings());
            }
            void BrainHelp()
            {
                Page("玩法说明");
                Label("想自己选对手有多强？",151,13);
                Label("选经典模式，再去「对局设置」挑难度。\n她会看棋盘选位置，不从输赢中学习。",110,11,52);
                Label("想陪她从新手慢慢进步？",57,13);
                Label("选成长模式，给她挑个起始水平。\n她可以跟你下，也能跟教练练习。\n切回经典模式，学过的东西会保留。",8,11,64);
                Label("她什么时候能学到东西？",-55,13);
                Label("正常下完一局，输了也可能有收获。\n悔棋撤回的走法不算，不用保存棋谱。\n认输和使用帮助的规则请点问号。",-104,10,58);
                HelpIcon("辅助与认输",-55);
                ButtonRow("返回",-161,()=>BrainSettings());
            }
            void AdaptiveSettings()
            {
                Page("自动调节难度");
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

            const int GrowthPageSize=4;
            // Keep both touch targets alive between taps. Only the rows change.
            void GrowthPageControls(int page,float y,Action<int> draw,Action<int> changed=null)
            {
                int pages=(GrowthSkills.Length+GrowthPageSize-1)/GrowthPageSize;
                var parent=panel;
                var groups=new GameObject[pages];
                for(int i=0;i<pages;i++)
                {
                    var rows=CreateRectObject("成长项目 "+i,parent);
                    groups[i]=rows;
                    panel=(RectTransform)rows.transform;
                    SetRect((RectTransform)panel,Vector2.zero,new Vector2(240,388));
                    draw(i);
                    panel=parent;
                }
                var indicator=Label("",y,11);
                indicator.raycastTarget=false;
                indicator.rectTransform.sizeDelta=new Vector2(56,24);
                LovePlusOptionMenuItem previous=null, next=null;
                previous=ButtonRow("上一页",y,()=>Show(page-1),-75,78);
                next=ButtonRow("下一页",y,()=>Show(page+1),75,78);
                void Show(int index)
                {
                    page=Mathf.Clamp(index,0,pages-1);
                    for(int i=0;i<pages;i++) groups[i].SetActive(i==page);
                    previous.interactable=page>0;
                    next.interactable=page<pages-1;
                    indicator.text=$"{page+1} / {pages}";
                    changed?.Invoke(page);
                }
                Show(page);
            }
            void GrowthValues(int page,float top,Func<int,string> value)
            {
                int start=page*GrowthPageSize;
                for(int i=start;i<Math.Min(start+GrowthPageSize,GrowthSkills.Length);i++)
                {
                    float y=top-21*(i-start);
                    AddText("项目",panel,GrowthSkills[i],12,Ink,new Vector2(-59,y),new Vector2(76,20),TextAnchor.MiddleCenter);
                    AddText("数值",panel,value(i),12,Ink,new Vector2(37,y),new Vector2(112,20),TextAnchor.MiddleCenter);
                }
            }
            void BrainHistory(string status="",int page=0)
            {
                Page("成长记录");
                var b=log.brain;
                Label($"{name} · 实战学习 {b.games} 局 · 训练 {b.trainingGames} 局",161,12);
                Label("判断水平（非胜率）  /  上次获得的经验",135,10);
                GrowthPageControls(page,-5,index=>
                {
                    int start=index*GrowthPageSize;
                    for(int i=start;i<Math.Min(start+GrowthPageSize,GrowthSkills.Length);i++)
                    {
                        float y=106-27*(i-start);
                        float value=LovePlusGomoku.Skill(b,i);
                        AddText("能力",panel,GrowthSkills[i],11,Ink,new Vector2(-85,y),new Vector2(62,20),TextAnchor.MiddleCenter);
                        Box(panel,"经验底",-7,y,85,8,new Color32(206,225,224,255));
                        if(value>0) Box(panel,"经验",-49.5f+42.5f*value,y,85*value,8,new Color32(55,151,145,255));
                        AddText("数值",panel,$"{value:P0}  +{b.lastGain[i]}",10,Ink,new Vector2(78,y),new Vector2(76,22),TextAnchor.MiddleCenter);
                    }
                },index=>page=index);
                Label(status.Length>0?status:$"训练战绩  {b.trainingWins}胜  {b.trainingGames-b.trainingWins-b.trainingDraws}负  {b.trainingDraws}和",-40,10,28);
                ButtonRow("成长详情",-77,()=>BrainDetails(page,page),-57,110);
                ButtonRow("陪她练棋",-77,TrainingMenu,57,110);
                ButtonRow("重置成长数据",-116,()=>ConfirmLearningReset(page)).interactable=!Training();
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
                    Label("经典模式下，她不会从对局中学习。\n切换为成长模式后可以与教练对练。",60,12,60);
                    ButtonRow("棋力与教练",0,()=>BrainSettings());
                    ButtonRow("返回",-156,Home);
                    return;
                }
                Label(name+"执白 · 教练执黑",163,14);
                int[] counts={1,5,10,20};
                float[] rates={.25f,.5f,1f};
                ButtonRow($"训练局数    {count} 局",121,()=>PracticeSetup(counts[(Array.IndexOf(counts,count)+1)%4],level,rate));
                ButtonRow("教练水平    "+new[]{"轻松","标准","认真"}[level-1],80,()=>PracticeSetup(count,level%3+1,rate));
                ButtonRow($"训练经验倍率    {rates[rate]:0.##}×",39,()=>PracticeSetup(count,level,(rate+1)%3));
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
            void PracticeScreen(bool watch,int page=0)
            {
                var run=CurrentRun();
                if(run==null) {Home();return;}
                var match=run.Match;
                if(!Training())
                {
                    Page("训练报告");
                    HelpIcon("训练报告",151);
                    Label(name+" · "+(run.Stopped?"提前停止":"训练完成"),151,15);
                    Label($"完成 {match.Completed}/{run.Rounds} 局\n{match.Wins} 胜    {match.Losses} 负    {match.Draws} 和",109,13,42);
                    GrowthPageControls(page,-29,p=>GrowthValues(p,63,i=>$"{run.Start[i]} → {run.End[i]}"));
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
            void BrainDetails(int page,int historyPage)
            {
                Page("成长详情");
                var brain=log.brain;
                Label(name+"  /  累计经验",150,15);
                Label($"学习对局 {brain.games}\n求助 {brain.requests} 次 · 采纳 {brain.accepted} 次",109,12,38);
                GrowthPageControls(page,-23,p=>GrowthValues(p,70,i=>brain.experience[i].ToString()));
                Label($"下棋习惯  进攻 {brain.weights[0]:0.00}  防守 {brain.weights[1]:0.00}\n中心 {brain.weights[2]:0.00}  双威胁 {brain.weights[3]:0.00}",-70,10,40);
                Label("这些数字会影响她偏爱哪些走法。",-105,10,24);
                HelpIcon("下棋习惯",-105);

                ButtonRow("返回",-161,()=>BrainHistory(page:historyPage));
            }
            void ConfirmLearningReset(int page)
            {
                Page("重置成长数据");
                Label("要重置"+name+"的棋风和成长记录吗？\n此操作无法撤销。",70,12,60);
                ButtonRow("取消",0,()=>BrainHistory(page:page));
                ButtonRow("确认重置",-48,()=>
                {
                    if(Training()) return;
                    if(CurrentRun()!=null) practice=null;
                    log.brain.ResetLearning();
                    BrainHistory(Persist()?"成长数据已重置。":"重置尚未写盘，请保存设置或手动存档。",page);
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
                HelpIcon("辅助与认输",165);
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
                Label(playable && replay.FinishReview!=null?replay.FinishReview.Moment:entry.Moment,49,11,32);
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
                    viewer.Draw(position,-1,keyPoints:ply==replay.Highlight?replay.FinishReview?.KeyPoints:null);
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
                    ButtonRow("清空共同战绩",-49,()=>
                    {
                        Page("清空共同战绩");
                        Label($"清空你和{name}的五子棋战绩？",132,14);
                        Label($"你赢 {log.wins}    她赢 {log.losses}    和棋 {log.draws}\n共同经历 {log.recent.Count} 条 · 棋谱 {log.scoresheets.Count} 局",87,11,44);
                        Label("胜负和局数、共同经历将清零。\n成长与习惯保留，其他角色不受影响。\n清除后无法撤销。",26,11,62);
                        bool eraseSheets=false;
                        if(log.scoresheets.Count>0)
                        {
                            LovePlusOptionMenuItem toggle=null;
                            toggle=ButtonRow("同时删除棋谱    关闭",-37,()=>
                            {
                                eraseSheets=!eraseSheets;
                                toggle.Label.text="同时删除棋谱    "+(eraseSheets?"开启":"关闭");
                            });
                            Label("保留的棋谱仍会在共同战绩中显示。",-70,10);
                        }
                        ButtonRow("确认清空",-111,()=>
                        {
                            log.wins=log.losses=log.draws=0;
                            log.recent.Clear();
                            if(eraseSheets) log.scoresheets.Clear();
                            bool saved=Persist();
                            Options(true);
                            if(!saved) Label("未写盘，请点保存并返回重试。",-130,10);
                        });
                        ButtonRow("取消",-157,()=>Options(true));
                    }).interactable=log.wins!=0 || log.losses!=0 || log.draws!=0 || log.recent.Count>0;
                    Label("详细记录只含棋谱。清空共同战绩可重置\n胜负和局数、共同经历及近期棋风评价。",-95,10,42);
                }
                else
                {
                    if (log.brain.natural) InitialTierButton(y,()=>Options(false));
                    else ButtonRow("难度    "+new[]{"按局数升级","轻松","普通","认真"}[log.difficulty],y,
                        ()=>{log.difficulty=(log.difficulty+1)%4;Options(false);});
                    y-=34;
                    Toggle("允许悔棋",log.undo,()=>log.undo=!log.undo);
                    ButtonRow("棋盘辅助",38,BoardOptions);
                    ButtonRow("游玩记录设置",-6,()=>Options(true));
                    y=-50;
                    Toggle("落子诊断",log.showDecision,()=>log.showDecision=!log.showDecision);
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
            void Invite()=>OpenMatch(false);
            void OpenMatch(bool rematch)
            {
                if(Training()) {PracticeScreen(false);return;}
                bool enough=skip!=null || !log.cost || (progress.PlayerActive?.Effective??0)>0;
                string blocked=null;
                if(log.immersive)
                {
                    var now=GameClock();
                    var calendar=new LovePlusLoverCalendar(session.StoryMode.Profile,
                        progress.ProfileConfessionDate,girl);
                    if(now.Hour>=23 || now.Hour<7) blocked="休息时间，明天再邀请吧。";
                    else if(now.Hour>=8 && now.Hour<16 && !calendar.IsSchoolHoliday(now))
                        blocked="上课时间，放学后再邀请吧。";
                }
                if(rematch && enough && blocked==null) {Play();return;}
                Page("五子棋");
                Label(log.brain.natural?(log.brain.coach?"成长模式 · 教练可用":"成长模式"):"经典模式",96,10);
                Label("邀请"+name+"对局",127,16);
                Label("15 × 15  ·  自由规则\n你执黑先行，连成五子或以上获胜。\n轻触选点，再点同一处或按「落子」。",61,11,76);
                Label((skip!=null?"SKIP · 不消耗行动点":log.cost?"结算消耗 1 行动点":"不消耗行动点")+"  /  "+(log.recordMoves?"保存棋谱":"不保存棋谱"),3,10);
                if(blocked!=null)
                {
                    Label(blocked,-47);
                    ButtonRow("返回",-99,Home);
                    return;
                }
                Label(log.chat ? name+"：「"+(girl==1?"这次我可不会输！":girl==2?"一起下盘棋吧。":"好呀，请多指教♪")+"」" : "对局准备就绪",-25,10);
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
                LovePlusGomoku.Regret regret=default;
                string undoReason=null;
                float adjustment=log.adaptation.Adjustment;
                bool chatting=false, requestedUndo=false;
                bool canInspectDecision=log.showDecision;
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
                    if (!Valid() || thinking || chatting || (ended ? !canInspectDecision : confirming)) return;
                    chatting=true;
                    var overlay=Box(panel,"快捷聊天",0,0,240,388,new Color32(13,45,55,170));
                    overlay.raycastTarget=true;
                    var oldPanel=panel;
                    panel=overlay.transform;
                    float height=ended?140:canInspectDecision?345:274;
                    Box(panel,"聊天卡片",0,0,229,height,new Color32(240,250,249,255));
                    Label(ended?"对局已结束":"和"+name+"说句话",ended?45:114,14);
                    if (!ended)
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
                    if (ended)
                    {
                        Say("开发者诊断",4,ShowDecision);
                        Say("关闭",-34,()=>{});
                        panel=oldPanel;
                        return;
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
                    if (canInspectDecision) Say("开发者诊断",-116,ShowDecision);
                    Say("关闭",canInspectDecision?-152:-116,()=>{});
                    panel=oldPanel;
                }
                void ShowDecision()
                {
                    chatting=true;
                    var shade=Box(panel,"诊断背景",0,0,240,388,new Color32(13,45,55,165));
                    shade.raycastTarget=true;
                    var dialog=LovePlusInformationDialog.Create(shade.transform,uiFont,"开发者诊断",Vector2.zero,"白棋最近一次落子");
                    void Close()
                    {
                        shade.gameObject.SetActive(false);
                        Destroy(shade.gameObject);
                        chatting=false;
                    }
                    if(game.DecisionPly<=0 || game.DecisionPly>game.Count)
                    {
                        dialog.ShowAcknowledgement(game.LastDecision,Close,"关闭");
                        return;
                    }
                    var detail=game.LastDecision;
                    if(regret.Chance>0)
                        detail+=$"\n\n悔棋判断 · {regret.Reason}。\n本手开口概率 {regret.Chance:P1}（已计入棋力和性格）。";
                    dialog.ShowConfirmation(detail,Close,ShowMap,"关闭","看棋盘");
                    void ShowMap()
                    {
                        dialog.gameObject.SetActive(false);
                        var map=Box(shade.transform,"落点图",0,0,240,388,new Color32(241,250,249,255));
                        void Caption(string text,float y,int size,int height)
                        {
                            AddText("标注",map.transform,text,size,Ink,new Vector2(0,y),new Vector2(230,height),TextAnchor.MiddleCenter).raycastTarget=false;
                        }
                        Caption(game.LastDecision.Split('\n')[0],154,11,72);
                        // A later black win must not cover an earlier candidate.
                        var position=new LovePlusGomoku();
                        var moves=Convert.FromBase64String(game.Encode());
                        for(int i=0;i<game.DecisionPly;i++) position.Play(moves[i]);
                        var view=CreateRectObject("诊断棋盘",map.transform);
                        SetRect((RectTransform)view.transform,new Vector2(0,7),new Vector2(220,220));
                        view.AddComponent<RawImage>().raycastTarget=false;
                        var preview=view.AddComponent<LovePlusGomokuBoard>();
                        preview.Coordinates=true;
                        preview.Draw(position,-1,game);
                        Caption("数字为候选排名，蓝圈是她的落点\n红叉为漏看的威胁，绿框为教练建议",-125,10,40);
                        var back=LovePlusOptionMenuItem.Create(map.transform,uiFont,"返回诊断","返回诊断",new Vector2(0,-166),()=>
                        {
                            map.gameObject.SetActive(false);
                            Destroy(map.gameObject);
                            dialog.gameObject.SetActive(true);
                        },180,TextAnchor.MiddleCenter,34);
                        back.Label.fontSize=12;
                    }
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
                    if (ended) {if(exercise) returnToReplay(); else OpenMatch(true);return;}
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
                    int move;
                    if (nextStyle==0)
                        move=game.Reply(random,level,style,log.brain,adjustment,allowHabits:!exercise,diagnose:canInspectDecision);
                    else
                    {
                        bool playSeriously=nextStyle>0;
                        move=game.RequestedReply(effectsRandom,playSeriously);
                        game.MarkRequested(playSeriously);
                    }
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
                    regret=log.chat && log.undo && !requestedUndo && game.Count+1>=floor+2
                        ? game.AssessRegret(move,log.brain,level,style) : default;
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
                    if (regret.Chance>0 && effectsRandom.NextDouble()<regret.Chance)
                    {
                        requestedUndo=undoOffer=true;
                        undoReason=regret.Reason;
                        speech.text=style==0?"啊…能让我重想一下吗？":
                            style==1?"等下！这步能重来吗？":
                            style==2?"哎呀，能让我悔一步吗？":"这手没想好…能悔棋吗？";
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
                    bool herRequest=undoOffer;
                    if(herRequest) partnerUndos++;
                    regret=default;
                    undoOffer=false;
                    takebacks++; cursor=-1;
                    board.Draw(game,cursor);
                    undo.interactable=CanUndo();
                    place.interactable=false;
                    leave.Label.text=exercise?"退出练习":game.Count==0?"退出":"认输";
                    status.text="已撤回双方各一手";
                    speech.text=herRequest?"谢谢！我再想想。":log.chat?"那就再想想吧。":"轮到你了";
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
                    chatButton.gameObject.SetActive(canInspectDecision);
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
                    if(requestedUndo) events.Add((partnerUndos>0?"同意她悔棋":"她请求过悔棋")+"（"+undoReason+"）");
                    var review=log.Finish(game,resigned,deviceTime,(int)(Time.realtimeSinceStartup-started),takebacks,assisted,now,skip!=null,string.Join(" · ",events),style);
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
                    speech.text=log.chat?review.Reply:"对局结束";
                    if(canInspectDecision)
                    {
                        chatButton.rectTransform.anchoredPosition=new Vector2(captionX-40,129);
                        chatButton.rectTransform.sizeDelta=new Vector2(74,18);
                    }
                    var recap=Box(panel,"赛后复盘",captionX+(canInspectDecision?40:0),129,74,18,teal);
                    recap.raycastTarget=true;
                    AddText("复盘标题",recap.transform,"赛后复盘",11,Color.white,Vector2.zero,new Vector2(72,18),TextAnchor.MiddleCenter).raycastTarget=false;
                    var tap=recap.gameObject.AddComponent<Button>();
                    tap.targetGraphic=recap;
                    tap.onClick.AddListener(()=>
                    {
                        if(!Valid() || chatting) return;
                        chatting=true;
                        var shade=Box(panel,"复盘背景",0,0,240,388,new Color32(13,45,55,165));
                        shade.raycastTarget=true;
                        var dialog=LovePlusInformationDialog.Create(shade.transform,uiFont,"复盘说明",Vector2.zero,"赛后复盘");
                        void CloseReview()
                        {
                            shade.gameObject.SetActive(false);
                            Destroy(shade.gameObject);
                            chatting=false;
                        }
                        string lesson=review.Lesson.Length==0?"":"\n\n复盘学习 · "+review.Lesson;
                        if(review.Guidance.Length>0) lesson+="\n\n你的指导 · "+review.Guidance;
                        if(review.KeyPly==0 && !review.CanTeach)
                        {
                            dialog.ShowAcknowledgement(review.Note+(review.Moment==""?"":"\n\n"+review.Moment)+lesson,CloseReview,"关闭");
                            return;
                        }
                        if(review.KeyPly==0)
                            dialog.ShowConfirmation(review.Note+lesson,CloseReview,ShowTeaching,"关闭","教她下棋");
                        else dialog.ShowConfirmation(review.Moment+"\n"+review.Note+lesson,CloseReview,ShowKey,"关闭","看关键手");
                        void ShowTeaching()
                        {
                            if(!Valid() || !review.CanTeach) return;
                            dialog.gameObject.SetActive(false);
                            var sheet=Box(shade.transform,"指导面板",0,0,240,388,new Color32(241,250,249,255));
                            Text Note(string title,float y,int h,int size)
                            {
                                var text=AddText(title,sheet.transform,"",size,Ink,new Vector2(0,y),new Vector2(228,h),TextAnchor.MiddleCenter);
                                text.raycastTarget=false;
                                return text;
                            }
                            var title=Note("指导手数",174,26,13);
                            var hint=Note("指导说明",150,23,10);
                            var message=Note("指导反馈",-98,48,10);
                            var view=CreateRectObject("指导棋盘",sheet.transform);
                            SetRect((RectTransform)view.transform,new Vector2(0,33),new Vector2(208,208));
                            view.AddComponent<RawImage>().raycastTarget=true;
                            var preview=view.AddComponent<LovePlusGomokuBoard>();
                            preview.Coordinates=true;
                            int ply=review.TeachingPly,selected=-1;
                            var moves=Convert.FromBase64String(game.Encode());
                            LovePlusGomoku position=null;
                            LovePlusOptionMenuItem prev=null,next=null,send=null;
                            LovePlusOptionMenuItem Control(string label,float x,float y,float width,Action click)
                            {
                                var button=LovePlusOptionMenuItem.Create(sheet.transform,uiFont,label,label,new Vector2(x,y),click,width,TextAnchor.MiddleCenter,32);
                                button.Label.fontSize=11;
                                button.Label.rectTransform.offsetMin=new Vector2(3,5);
                                button.Label.rectTransform.offsetMax=new Vector2(-3,-1);
                                return button;
                            }
                            void Refresh(int target)
                            {
                                ply=target;
                                selected=-1;
                                position=new LovePlusGomoku();
                                for(int i=0;i<ply-1;i++) position.Play(moves[i]);
                                title.text=$"教{name}下棋 · 第 {ply} 手";
                                hint.text="青圈是她原来的落点，点空位示范。";
                                message.text="每局可采纳一次。未采纳可以再试。";
                                preview.Draw(position,-1,keyPoints:new[]{(int)moves[ply-1]});
                                prev.interactable=ply>2;
                                next.interactable=ply+2<=moves.Length;
                                send.interactable=false;
                            }
                            prev=Control("前一手",-76,-136,72,()=>Refresh(ply-2));
                            next=Control("后一手",76,-136,72,()=>Refresh(ply+2));
                            send=Control("教她下这",0,-136,74,()=>
                            {
                                if(!Valid() || selected<0 || !review.CanTeach) return;
                                bool accepted=game.Teach(review,ply,selected,out string feedback);
                                message.text=feedback;
                                if(!accepted) return;
                                prev.interactable=next.interactable=send.interactable=false;
                                preview.Selected=null;
                                bool stored=Persist();
                                hint.text=stored?"已记住这类走法，原棋谱保持不变。":"尚未写盘，请回房间手动保存。";
                            });
                            Control("结束指导",0,-174,180,CloseReview);
                            preview.Selected=i=>
                            {
                                if(!review.CanTeach || position[i]!=0) return;
                                selected=i;
                                preview.Draw(position,i,keyPoints:new[]{(int)moves[ply-1]});
                                message.text=$"建议白棋下在 {i%15+1}列 {i/15+1}行";
                                send.interactable=true;
                            };
                            Refresh(ply);
                        }
                        void ShowKey()
                        {
                            dialog.gameObject.SetActive(false);
                            var map=Box(shade.transform,"关键局面",0,0,240,388,new Color32(241,250,249,255));
                            void Caption(string value,float y,int h)
                            {
                                AddText("解说",map.transform,value,11,Ink,new Vector2(0,y),new Vector2(228,h),TextAnchor.MiddleCenter).raycastTarget=false;
                            }
                            Caption(review.Moment,163,54);
                            var view=CreateRectObject("胜负手",map.transform);
                            SetRect((RectTransform)view.transform,new Vector2(0,22),new Vector2(218,218));
                            view.AddComponent<RawImage>().raycastTarget=false;
                            var preview=view.AddComponent<LovePlusGomokuBoard>();
                            preview.Coordinates=true;
                            var position=new LovePlusGomoku();
                            var moves=Convert.FromBase64String(game.Encode());
                            for(int i=0;i<review.KeyPly;i++) position.Play(moves[i]);
                            preview.Draw(position,-1,keyPoints:review.KeyPoints);
                            Caption("红点是实战落点，青圈是关键空位。\n"+review.KeyExplanation,-119,62);
                            if(review.CanTeach)
                                LovePlusOptionMenuItem.Create(map.transform,uiFont,"教她这一手","教她这一手",new Vector2(-55,-168),()=>
                                {
                                    map.gameObject.SetActive(false);
                                    ShowTeaching();
                                },118,TextAnchor.MiddleCenter,34).Label.fontSize=11;
                            LovePlusOptionMenuItem.Create(map.transform,uiFont,"关闭关键手","关闭",new Vector2(review.CanTeach?62:0,-168),CloseReview,review.CanTeach?98:180,TextAnchor.MiddleCenter,34).Label.fontSize=12;
                        }
                    });
                    status.text=(saved?"已保存":"未写盘，请手动保存")+effects;
                    undo.Label.text="战绩"; place.Label.text="再来一局"; leave.Label.text="返回";
                    undo.interactable=place.interactable=true;
                }
            }
        }
    }
}
