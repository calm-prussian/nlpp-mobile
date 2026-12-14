using System;
using System.Linq;
using System.Text;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void OpenCasualRoom()
        {
            var session=persistentSession;
            var progress=session.Progression;
            var partner=progress.LoverMode;
            int girl=partner.GirlId;
            if ((uint)girl>=3 || !partner.IsActive || IsSkipHome || progress.IsRetrospectActive)
            {
                var notice=LovePlusInformationDialog.Create(loverInventoryRoot.transform,uiFont,"Game Notice",Vector2.zero);
                notice.ShowAcknowledgement("请从实时模式的恋人房间进入。",()=>Destroy(notice.gameObject));
                return;
            }
            var log=progress.GameJournal(girl);
            string name=new[]{"爱花","凛子","宁宁"}[girl];
            var random=new System.Random();
            Transform panel=null;
            bool Valid() => persistentSession==session && session.Progression==progress && partner.GirlId==girl;
            bool Persist()
            {
                if (!Valid() || profilePreviewOnly || IsMyroomDebugTest || dateTravelDebugOriginal!=null || !session.CanSave) return false;
                var revision=session.Revision;
                TryPersistBrowsingMutation("casual-room");
                return session.Revision!=revision;
            }
            void Page(string title)
            {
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
                var button=LovePlusOptionMenuItem.Create(panel,uiFont,label,label,new Vector2(x,y),
                    ()=>{ if (parent && parent.gameObject.activeInHierarchy && Valid()) action(); },
                    width,TextAnchor.MiddleCenter,34);
                button.Label.fontSize=width<100?10:12;
                button.Label.rectTransform.offsetMin=new Vector2(4,6);
                button.Label.rectTransform.offsetMax=new Vector2(-4,-1);
                return button;
            }
            void Home()
            {
                Page("更多游戏");
                Label("与"+name+"一起玩",159,16);
                Label("本机对战  ·  无需联网",134,10);
                var start=ButtonRow("五子棋",74,Invite);
                start.Label.fontSize=15;
                Label(log.brain.natural ? (log.brain.coach?"自然成长  ·  教练已开启":"自然成长") : "固定评分",41,10);
                Label("战绩与设置",-9,11);
                ButtonRow("共同战绩",-47,()=>History(0),-57,110);
                ButtonRow("棋力与教练",-47,()=>BrainSettings(),57,110);
                ButtonRow("游玩设置",-89,()=>Options(false),-57,110);
                ButtonRow("游玩记录设置",-89,()=>Options(true),57,110);
                ButtonRow("返回小游戏",-148,ShowLoverMinigames);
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
                ButtonRow("玩法说明",brain.natural?-70:-58,BrainHelp);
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
                Label("正常完局且未悔棋时，按胜负调整棋风。\n不要求保存棋谱。可额外学习教练建议。\n初始棋力可选，累计经验会影响落子。",99,10,68);
                Label("固定评分",38,14);
                Label("棋手按固定评分落子，暂停学习和教练。\n切回自然成长后可以继续使用原设置。",-10,11,52);
                Label("对局教练",-64,14);
                Label("提示只指方向，建议可拒绝。最佳模式\n采用教练在候选点中选出的落子。\n落点与推荐一致即计为采纳。",-111,10,56);
                ButtonRow("返回",-161,()=>BrainSettings());
            }
            void BrainHistory(string status="")
            {
                Page("成长记录");
                var brain=log.brain;
                Label(name+"  /  累计经验",150,15);
                Label($"学习对局 {brain.games}\n求助 {brain.requests} 次 · 采纳 {brain.accepted} 次",101,12,54);
                Label($"进攻 {brain.experience[0]}    防守 {brain.experience[1]}    活三 {brain.experience[2]}\n双威胁 {brain.experience[3]}    开局 {brain.experience[4]}",34,12,60);
                Label($"权重  进攻 {brain.weights[0]:0.00}  防守 {brain.weights[1]:0.00}\n中心 {brain.weights[2]:0.00}  双威胁 {brain.weights[3]:0.00}",-20,10,40);
                Label(status.Length>0?status:"经验按实战遇到的局面累计。",-61,10,35);
                ButtonRow("重置成长数据",-95,ConfirmLearningReset);
                ButtonRow("返回",-161,()=>BrainSettings());
            }
            void ConfirmLearningReset()
            {
                Page("重置成长数据");
                Label("要重置"+name+"的棋风和成长记录吗？\n此操作无法撤销。",70,12,60);
                ButtonRow("取消",0,()=>BrainHistory());
                ButtonRow("确认重置",-48,()=>
                {
                    log.brain.ResetLearning();
                    BrainHistory(Persist()?"成长数据已重置。":"重置尚未写盘，请保存设置或手动存档。");
                });
            }
            void History(int index)
            {
                Page("共同战绩");
                Label(name+"  /  五子棋",154,15);
                Label($"你赢 {log.wins}    对方赢 {log.losses}    和棋 {log.draws}",119);
                Label("最近的共同经历",76);
                var entries=log.recent.Skip(index).Take(4).Select(line=>line.Replace("  五子棋","\n五子棋"));
                Label(log.recent.Count==0?"暂无对局":string.Join("\n\n",entries),-18,10,162);
                if(index>0) ButtonRow("上一页",-118,()=>History(index-4),-57,110);
                if(index+4<log.recent.Count) ButtonRow("下一页",-118,()=>History(index+4),57,110);
                ButtonRow("返回",-160,Home);
            }
            void Options(bool records)
            {
                Page(records?"游玩记录设置":"游玩设置");
                float y=158;
                void Toggle(string title,bool on,Action update)
                {
                    ButtonRow(title+"    "+(on?"开启":"关闭"),y,()=>{update();Options(records);});
                    y-=34;
                }
                if(records)
                {
                    Toggle("保存基本战绩",log.stats,()=>log.stats=!log.stats);
                    Toggle("保存共同经历",log.memories,()=>log.memories=!log.memories);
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
                    Toggle("沉浸邀请（课时与夜间）",log.immersive,()=>log.immersive=!log.immersive);
                    Toggle("性格差异",log.personality,()=>log.personality=!log.personality);
                    Toggle("互动台词",log.chat,()=>log.chat=!log.chat);
                    ButtonRow("角色显示    "+(log.hideModel?"关闭":log.portrait?"静态头像":"二头身小人"),y,()=>
                    {
                        if (log.hideModel) log.hideModel=false;
                        else if (log.portrait) {log.hideModel=true; log.portrait=false;}
                        else log.portrait=true;
                        Options(false);
                    }); y-=34;
                    Toggle("允许悔棋",log.undo,()=>log.undo=!log.undo);
                    Toggle("结算消耗 1 行动点",log.cost,()=>log.cost=!log.cost);
                    Toggle("影响恋爱关系",log.friendship,()=>log.friendship=!log.friendship);
                    Label("自然结束每日最多增加 1 点亲密度。\n认输只计战绩，不增加亲密度。",-112,10,40);
                }
                ButtonRow("保存并返回",-161,()=>{bool saved=Persist(); Home(); if(!saved) Label("尚未写盘，请返回房间手动保存。",-182,10,20);});
            }
            void Invite()
            {
                Page("五子棋");
                Label(log.brain.natural?(log.brain.coach?"自然成长 · 教练可用":"自然成长"):"固定评分",96,10);
                Label("邀请"+name+"对局",127,16);
                Label("15 × 15  ·  自由规则\n你执黑先行，连成五子或以上获胜。\n轻触选点，再点同一处或按「落子」。",61,11,76);
                Label((log.cost?"结算消耗 1 行动点":"不消耗行动点")+"  /  "+(log.recordMoves?"保存棋谱":"不保存棋谱"),3,10);
                if (log.immersive)
                {
                    var now=LoverLocalNow;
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
                bool enough=!log.cost || (progress.PlayerActive?.Effective??0)>0;
                ButtonRow(enough?"开始对局":"行动点不足",-48,Play).interactable=enough;
                ButtonRow("返回",-99,Home);
            }
            Home();
            void Play()
            {
                Page("五子棋");
                var game=new LovePlusGomoku();
                var started=Time.realtimeSinceStartup;
                var level=log.brain.natural?2:log.difficulty!=0?log.difficulty:Math.Min(3,1+(log.wins+log.losses+log.draws)/10);
                var style=log.personality?girl:-1;
                int cursor=-1, takebacks=0;
                bool ended=false, confirming=false;
                var boardRoot=CreateRectObject("Gomoku Board",panel);
                SetRect((RectTransform)boardRoot.transform,new Vector2(0,4),new Vector2(230,230));
                boardRoot.AddComponent<RawImage>();
                var board=boardRoot.AddComponent<LovePlusGomokuBoard>();
                board.Draw(game,cursor);
                if (!log.hideModel && log.portrait)
                    LovePlusGalleryMenuStyle.Texture(panel,"Portrait",
                        new[]{"Gal_M_face01","Gal_R_face01","Gal_N_face01"}[girl],new Vector2(-88,156),new Vector2(58,58));
                else if (!log.hideModel && Application.isPlaying)
                {
                    var avatar=CreateRectObject("Partner",panel);
                    SetRect((RectTransform)avatar.transform,new Vector2(-88,156),new Vector2(60,65));
                    avatar.AddComponent<RawImage>().raycastTarget=false;
                    var sd=avatar.AddComponent<LovePlusHomeSdPresenter>();
                    sd.Configure(girl,()=>LovePlusHomeSdRules.Select(girl,LoverLocalNow,0,false,false,false,
                        limit=>(uint)random.Next((int)limit)),()=>LoverLocalNow,()=>false,()=>(float)random.NextDouble(),null);
                }
                var partnerText=Label(name+"  ·  白棋",172,13);
                var speech=Label(log.chat ? (style==1?"放马过来吧！":style==2?"慢慢来，不急哦。":"请多指教♪"):"你执黑先行",143,11);
                foreach (var text in new[]{partnerText,speech})
                {
                    text.rectTransform.sizeDelta=new Vector2(168,25);
                    text.rectTransform.anchoredPosition+=new Vector2(log.hideModel?0:28,0);
                }
                var status=Label("轮到你了  ·  轻触棋盘选点",-126,10);
                LovePlusOptionMenuItem undo=null, place=null, leave=null;
                undo=ButtonRow("悔棋",-162,Undo,-78,76);
                place=ButtonRow("落子",-162,Confirm,0,76);
                leave=ButtonRow("退出",-162,Leave,78,76);
                undo.interactable=place.interactable=false;
                board.Selected=i=>
                {
                    if (!Valid() || ended || confirming || game[i]!=0) return;
                    if(cursor==i) {Confirm();return;}
                    cursor=i;
                    board.Draw(game,cursor);
                    status.text=$"已选 {(char)('A'+i%15)}{1+i/15}  ·  再点一次确认";
                    place.interactable=true;
                };
                void Confirm()
                {
                    if (ended) {Invite();return;}
                    if (confirming) {Finish(true);return;}
                    if(cursor<0 || !game.Play(cursor)) return;
                    cursor=-1;
                    if(game.Result==0) game.Play(game.Reply(random,level,style,log.brain));
                    board.Draw(game,cursor);
                    if(game.Result!=0) {Finish(false);return;}
                    place.interactable=false;
                    undo.interactable=log.undo;
                    leave.Label.text="认输";
                    int last=game.Last;
                    status.text=$"白棋 {(char)('A'+last%15)}{1+last/15}  ·  第 {game.Count+1} 手";
                    if (game.Asked && log.brain.showHelp)
                        status.text+=game.Followed?" · 采纳教练建议":" · 已咨询教练";
                    speech.text=log.chat?(style==1?"看你怎么接这手！":style==2?"换你了哦。":"我下好了。"):"轮到你了";
                }
                void Undo()
                {
                    if(ended) {History(0);return;}
                    if(!log.undo || confirming || !game.UndoPair()) return;
                    takebacks++; cursor=-1;
                    board.Draw(game,cursor);
                    undo.interactable=game.Count>=2;
                    place.interactable=false;
                    leave.Label.text=game.Count==0?"退出":"认输";
                    status.text="已撤回双方各一手";
                    speech.text=log.chat?"那就再想想吧。":"轮到你了";
                }
                void Leave()
                {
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
                    var now=LoverLocalNow;
                    log.Finish(game,resigned,now,(int)(Time.realtimeSinceStartup-started),takebacks);
                    string effects="";
                    if(log.cost && progress.PlayerActive?.Effective>0)
                    {
                        progress.PlayerActive.Add(-1);
                        effects+="  行动点−1";
                    }
                    var date=now.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture);
                    if(!resigned && log.friendship && partner.IsActive && partner.Friendship.HasValue &&
                        partner.Friendship.Value<0x183b2 && string.CompareOrdinal(date,log.rewardDate)>0)
                    {
                        partner.AddFriendshipDelta(1);
                        log.rewardDate=date;
                        effects+="  亲密度+1";
                    }
                    bool saved=Persist();
                    partnerText.text=resigned?"你已认输":game.Result==1?"你赢了":game.Result==2?name+"赢了":"和棋";
                    speech.text=log.chat?"还要再来一局吗？":"对局结束";
                    status.text=(saved?"已保存":"未写盘，请手动保存")+effects;
                    undo.Label.text="战绩"; place.Label.text="再来一局"; leave.Label.text="返回";
                    undo.interactable=place.interactable=true;
                }
            }
        }
    }
}
