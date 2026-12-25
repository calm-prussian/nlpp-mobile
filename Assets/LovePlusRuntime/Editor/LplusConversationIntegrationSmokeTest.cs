using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Real task6c/keyword/shared/time-tool integration with controlled
    /// STAT qualification and explicit presentation/UI completion terminals.
    /// No microphone, natural qualification, model pixels or device proof.</summary>
    public static class LplusConversationIntegrationSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                TouchCaption(girl);
                foreach (var row in LovePlusLplusKeywordCatalog.ForGirl(girl).FeedbackRows)
                    if (row.Type == 31 || row.Type == 60 || row.Type == 61)
                        GameInvitation(girl, row.KeywordId, row.Type == 31 ? 0u : row.Type == 60 ? 1u : 2u);
                EndConversation(girl, false); EndConversation(girl, true);
                ConversationRequestCounter(girl);
                TimedMenuRequest(girl, 9, 0x161, 0x162);
                TimedMenuRequest(girl, 10, 0x155, 0x156);
            }
            InputTenSeconds(); AnswerTwentySeconds(); TimedAnswerWithoutFeedback(); AlternateAppearance(); Retirement();
            return "LOVEPLUS_LPLUS_CONVERSATION_INTEGRATION_PASS checks=" + checks +
                " task12-15/actual-keyword-catalog-and-feedback/menu-confirm/real-time-tools/modal-tick/VM-wait/frozen-clock/InfoPlate/10s20s-boundaries/answer-no-feedback/retirement" +
                " controlled-STAT-and-presentation-terminals; state16-natural-entry=unknown microphone=0 pixels=0 device=0";
        }
        private sealed class Wait : LovePlusLplusHomeSession.IWait
        { public bool Complete { get; set; } = true; }
        private static void EndConversation(int girl, bool special)
        {
            using var f = new Fixture(girl);
            f.Qualified = f.Catalog.Keywords.Where(x => (x.Flags & 0x46) == 0x46 && (x.Flags & 0x20) == 0 &&
                x.StringIndices.Any(i => i >= 0)).Select(x => (ushort)x.Id).Concat(new ushort[] {334,335,336}).ToArray();
            f.MenuRequest(9); f.ReleaseMenu(); f.WaitForPlayback(1);
            Need(!f.Session.RequestEndConversation(), "End-conversation bypassed an unfinished script wait.");
            f.CompletePlayback(); f.Pump(() => f.Session.CanEndConversation, "caption input for End");
            f.Session.Conversation.SetKeywordMode(special ? (byte)1 : (byte)0);
            Need(f.Session.RequestEndConversation() && !f.Session.Complete, "End-conversation exited the whole L+ task.");
            if (!special)
            {
                Need(f.Session.Conversation.CurrentId == 333, "Ordinary End did not select the original control word.");
                f.WaitForPlayback(2);
                Need(new short[] {334,335,336}.Contains(f.Session.Conversation.CurrentId) &&
                    (f.Shared.Flags & 0x40000) == 0, "End skipped its qualified057 script or committed feedback before END.");
                f.CompletePlayback();
            }
            f.Pump(() => f.Session.CanExit, "End returns to activity");
            Need(!f.Session.Complete && f.Session.Current.Mode == 0 && f.Session.Conversation.KeywordMode == 0,
                "End failed to restore the independent activity task.");
        }
        private static void TouchCaption(int girl)
        {
            using var f = new Fixture(girl);
            f.Qualified = f.Catalog.Keywords.Where(x => (x.Flags & 0x45) == 0x45 && (x.Flags & 0x20) == 0 &&
                x.ScriptToken != 0 && x.StringIndices.Any(i => i >= 0)).Select(x => (ushort)x.Id).ToArray();
            f.Session.Conversation.Prepare();
            f.Shared.ObserveBits(0x30, 0x1000000, 0);
            var choice = f.Session.Conversation.Choices.First(x => !string.IsNullOrWhiteSpace(x.Caption) && !x.Caption.StartsWith("NULL"));
            var revision = f.Session.Conversation.ChoiceRevision;
            Need(f.Session.CanTouchKeywords && !f.Session.Conversation.Choose(choice.Index), "Microphone gate or original touch window changed.");
            Need(!f.Session.RequestKeywordTouch(choice.Index, revision - 1, false), "Stale bubble selected a new candidate generation.");
            f.Shared.ObserveBits(0x30, 0x1000000, 0x1000000);
            Need(!f.Session.RequestKeywordTouch(choice.Index, revision, false), "Hidden keyword captions remained clickable.");
            f.Shared.ObserveBits(0x30, 0x1000000, 0);
            Need(f.Session.RequestKeywordTouch(choice.Index, revision, false) && !f.Session.CanExit && !f.Session.CanOpenTools,
                "Disabled-voice touch did not enter the original selection pulse wait.");
            Need(!f.Session.RequestKeywordTouch(choice.Index, revision, false), "Double click queued a second word.");
            f.Monotonic += 299000000; f.Session.Tick(0);
            Need(f.Session.HasPendingKeywordTouch && f.Host.Played.Count == 0 && f.Feedback.Count == 0,
                "Bubble submitted a word or feedback before its selection animation finished.");
            f.Monotonic += 1000001; f.Session.Tick(0); f.WaitForPlayback(1);
            Need(!f.Session.HasPendingKeywordTouch && f.Session.Conversation.IsPlaying &&
                choice.KeywordIds.Contains(f.Session.Conversation.CurrentId) && f.Feedback.Count == 0,
                "Touch failed to play an actually qualified word through the real wait boundary.");
        }
        private static void ConversationRequestCounter(int girl)
        {
            using var f = new Fixture(girl);
            var feedbackWords = new HashSet<short>(f.Catalog.FeedbackRows.Select(r => r.KeywordId));
            f.Qualified = f.Catalog.Keywords.Where(x => (x.Flags & 0x46) == 0x46 && (x.Flags & 0x20) == 0 &&
                !feedbackWords.Contains(x.Id) &&
                x.ScriptToken != 0 && x.StringIndices.Any(i => i >= 0)).Select(x => (ushort)x.Id)
                .Concat(new ushort[] { 334, 335, 336 }).ToArray();
            f.MenuRequest(9); f.ReleaseMenu(); f.WaitForPlayback(1);
            Need((f.Shared.ReadBits(0x38, 0x01e00000) >> 21) == 0,
                "State12 entry did not reset the conversation topic request counter.");
            f.CompletePlayback();
            f.Shared.ObserveBits(0x30, 0x1000000, 0);
            var played = 1;
            for (var turn = 1; turn <= 8; turn++)
            {
                f.Pump(() => f.Session.NativeState == 13 && f.Session.CanTouchKeywords &&
                    f.Session.Conversation.Choices.Any(x => !string.IsNullOrWhiteSpace(x.Caption) && !x.Caption.StartsWith("NULL")),
                    "state13 touch turn " + turn);
                f.Session.Conversation.SetKeywordMode(0);
                var choice = f.Session.Conversation.Choices.First(x => !string.IsNullOrWhiteSpace(x.Caption) && !x.Caption.StartsWith("NULL"));
                Need(f.Session.RequestKeywordTouch(choice.Index, f.Session.Conversation.ChoiceRevision, false),
                    "State13 topic touch rejected on turn " + turn);
                f.Monotonic += 300000001L; f.Session.Tick(0);
                Need((f.Shared.ReadBits(0x38, 0x01e00000) >> 21) == (uint)turn,
                    "State13 topic touch did not invoke native 0x1fb114 request counter on turn " + turn);
                f.WaitForPlayback(++played);
                f.CompletePlayback();
                f.Shared.ObserveBits(0x30, 0x1000000, 0);
            }
            f.Pump(() => f.Session.NativeState == 13 && f.Session.CanEndConversation, "state13 end after 8 topics");
            f.Session.Conversation.SetKeywordMode(0);
            Need(f.Session.RequestEndConversation(), "State13 end conversation rejected.");
            Need((f.Shared.ReadBits(0x38, 0x01e00000) >> 21) == 9u,
                "State13 end conversation did not invoke native 0x1fb114 request counter (expected 9).");
            var conditions = new LovePlusLplusSharedConditions(f.Shared, () => f.Now, () => 0u, () => 0L, () => 0);
            Need(conditions.TryEvaluate(124, 3, 0, 2, out var talkedLots) && talkedLots &&
                conditions.TryEvaluate(124, 4, 0, 2, out var barelyTalked) && !barelyTalked,
                "Selector 124 did not qualify the talked-a-lot farewell after 8 topics + End.");
        }
        private sealed class ToolWait : LovePlusLplusHomeSession.IToolWait
        {
            public LovePlusLplusToolMenu Menu;
            public bool PresentationClosed;
            public bool Complete => PresentationClosed && Menu.IsClosed;
            public int? PendingRequestItem => Menu.PendingRequestItem;
        }
        private sealed class Host : LovePlusLplusHomeSession.IHost, LovePlusLplusHomeSession.IToolHost, LovePlusLplusHomeSession.IContextAppearanceHost
        {
            private readonly Fixture fixture;
            public readonly List<LovePlusLplusHomeSession.Playback> Played = new();
            public Wait PlaybackWait;
            public ToolWait Tool;
            public int Releases, Preparations, ContextRefreshes;
            public Wait ContextWait;
            public Host(Fixture fixture) => this.fixture = fixture;
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context context) => new Wait();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context context) { Preparations++; return new Wait(); }
            public LovePlusLplusHomeSession.IWait RefreshContextAppearance(LovePlusLplusHomeSession.Context context)
            {
                Need(context.AlternateOutfit && fixture.Session.ContextChangeRequested, "Coordinate refresh lost78 or cleared79 before applying it.");
                ContextRefreshes++; return ContextWait = new Wait { Complete = false };
            }
            public LovePlusLplusHomeSession.IWait Fade(bool show) => new Wait();
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id, int buttons) => throw new InvalidOperationException("Controlled fixture has read its guide.");
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context context) => new Wait();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context context) => 0;
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context context, LovePlusLplusHomeSession.Playback playback)
            {
                Played.Add(playback);
                return PlaybackWait = new Wait { Complete = false };
            }
            public LovePlusLplusHomeSession.IToolWait ShowTools(LovePlusLplusSharedState shared, LovePlusLplusTimeTools tools) =>
                Tool = new ToolWait { Menu = new LovePlusLplusToolMenu(shared, tools, () => fixture.Now, validate: fixture.RequireActive) };
            public void Release(LovePlusLplusHomeSession.Context context)
            { Releases++; Tool?.Menu.Dispose(); }
        }
        private sealed class Fixture : IDisposable
        {
            public DateTime Now = new(2026, 11, 16, 12, 0, 0);
            public long Monotonic = 1000000000000L;
            public readonly ScenarioGameState State = new();
            public readonly LovePlusLplusSharedState Shared;
            public readonly LovePlusLplusHomeSession Session;
            public readonly LovePlusLplusTimeTools Tools;
            public readonly LovePlusLplusKeywordCatalog Catalog;
            public readonly Host Host;
            public readonly List<string> Feedback = new();
            public readonly List<(ushort group, DateTime clock)> Queries = new();
            public ushort[] Qualified = Array.Empty<ushort>();
            public int AfterFeedback;
            private bool retired;
            private static readonly MethodInfo QueryGroup = typeof(LovePlusLplusKeywordCatalog)
                .GetMethod("QueryGroup", BindingFlags.NonPublic | BindingFlags.Instance);
            public Fixture(int girl = 0, bool playerAbsent = false)
            {
                State.BindRandomStream(new ScenarioRandomStream(1701));
                LovePlusLplusHomeSession.InitializeNewSave(State);
                State.WriteNativeValue(LovePlusLplusHomeSession.GuideStateKey, 1);
                Shared = State.LplusShared; Shared.ObserveBits(0x30, 0x100000, 0x100000);
                Shared.WriteU8(0x58, 0x7f); //Controlled menu-feature qualification; no natural unlock claim.
                Host = new Host(this); Catalog = LovePlusLplusKeywordCatalog.ForGirl(girl);
                Session = new LovePlusLplusHomeSession(girl, State, Host, () => Now,
                    at => new LovePlusLplusTimetable(girl, at, 0, _ => 0),
                    _ => Array.Empty<ushort>(), bound => (int)State.NextRandom((uint)bound), _ => { }, () => (0u, (short)0));
                Session.ConversationMonotonicClock = () => Monotonic;
                Tools = new LovePlusLplusTimeTools(Shared, () => Now, () => (byte)Now.DayOfWeek, RequireActive);
                var feedback = new LovePlusLplusKeywordFeedback(new LovePlusLplusKeywordFeedback.Inputs
                {
                    Shared = Shared, TimeTools = Tools, Clock = () => Now, ActivePresent = playerAbsent ? (bool?)false : null,
                    SetInteractionStarted = Session.ObserveInteractionStarted,
                    SetLastInteraction = Session.ObserveLastTimedRequest,
                    AddResponseCount = Session.AddResponse, ClearResponseCount = Session.ClearResponse,
                    SetFeedbackKind = Session.ObserveFeedbackKind, RequestContextChange = Session.RequestContextChange,
                    Validate = RequireActive
                });
                var keyword = new LovePlusLplusKeywordSession(Catalog, new LovePlusLplusKeywordSession.Inputs
                {
                    ReadMode = () => Session.Current.Mode, ReadChannel = () => unchecked((sbyte)Session.Current.Keywords.Channel),
                    ReadSharedFlags = () => Shared.Flags, Clock = () => Now,
                    NextRandom = bound => (int)State.NextRandom((uint)bound),
                    Query = (group, captured) =>
                    {
                        //Explicit bounded qualification terminal. A result is
                        //returned only for the descriptor's actual query group.
                        Queries.Add((group, captured));
                        return Qualified.Where(id => (ushort)QueryGroup.Invoke(Catalog, new object[] { unchecked((short)id) }) == group).ToArray();
                    },
                    ApplyFeedback = (type, value) => { feedback.Apply(type, value); Feedback.Add(type + ":" + value); },
                    AfterFeedback = () => { AfterFeedback++; Tools.Tick(); }, Validate = RequireActive
                });
                Session.BindConversation(Shared, keyword, Tools);
                Pump(() => Session.NativeState == 9, "initial Home idle");
                Session.Tick(0); //Actual initial Prepare captures the Process query clock.
                Need(Session.CanOpenTools && Session.Conversation.CurrentId == -1 && Queries.Count > 0,
                    "Controlled empty STAT fixture did not preserve the actual idle owner.");
            }
            public void RequireActive()
            { if (retired || Session?.Complete == true) throw new InvalidOperationException("Controlled task has retired."); }
            public void Pump(Func<bool> done, string description)
            {
                for (var i = 0; i < 150 && !done(); i++) Session.Tick(0);
                Need(done(), "Task failed to reach " + description + "; nativeState=" + Session.NativeState);
            }
            public void MenuRequest(int raw)
            {
                Need(Session.RequestTools(), "Actual L+ task refused its tool menu.");
                var menu = Host.Tool.Menu;
                menu.Select(raw == 24 ? 2 : 1); menu.Select(raw);
                if (raw == 9) { menu.SetClockFields(0, 0, 10); menu.ConfirmClock(); }
                else if (raw == 10)
                {
                    menu.SetAlarmDay(LovePlusLplusTimeTools.AlarmDays.EveryDay, true); menu.ConfirmAlarmDays();
                    menu.SetClockFields(Now.Hour, Now.Minute, Now.Second + 10); menu.ConfirmClock();
                }
                Need(menu.IsClosed && Host.Tool.PendingRequestItem == raw && !Host.Tool.Complete,
                    "Actual menu did not queue its original raw request while waiting for presentation close.");
            }
            public void ReleaseMenu()
            { Host.Tool.PresentationClosed = true; Session.Tick(0); }
            public void WaitForPlayback(int count) => Pump(() => Host.Played.Count == count, "keyword playback " + count);
            public void CompletePlayback()
            { Need(Host.PlaybackWait?.Complete == false, "No pending actual presentation terminal."); Host.PlaybackWait.Complete = true; Session.Tick(0); }
            public void Dispose()
            { if (retired) return; Session.Dispose(); retired = true; }
        }

        private static void TimedMenuRequest(int girl, int raw, short requested, short response)
        {
            using var f = new Fixture(girl);
            var captured = f.Session.Conversation.SelectedPlayback?.Clock ?? f.Queries.Last().clock;
            f.MenuRequest(raw);
            var queuedAt = f.Now;
            f.Now = f.Now.AddSeconds(10); f.Monotonic += 10000000000L;
            f.Session.Tick(0);
            Need(f.Session.NativeState == 17 && f.Session.Conversation.CurrentId == -1 && f.Feedback.Count == 0 && f.Host.Played.Count == 0,
                "Unfinished modal menu selected/played a keyword or applied feedback.");
            Need(raw == 9 ? (f.Shared.Flags & 0x10) != 0 : (f.Shared.Flags & 0x1000) != 0,
                "Actual timer/alarm stopped ticking while the modal tool owner was pending.");
            f.ReleaseMenu();
            Need(f.Session.Conversation.CurrentId == requested && !f.Session.Conversation.IsPlaying && f.Feedback.Count == 0,
                "Tool completion skipped the original deferred request phase.");
            f.WaitForPlayback(1);
            Need(f.Session.Current.Mode == 2 && f.Session.ScriptState.Status.IsKnown && f.Session.ScriptState.Status.TextItem == null,
                "Actual state12 failed to install mode2/empty InfoPlate.");
            Need(f.Host.Played[0].ScriptToken == f.Catalog.Find(requested).ScriptToken && f.Host.Played[0].ScriptClock == captured && captured == queuedAt,
                "Menu wait recaptured the script clock or substituted a timer/alarm token.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(f.State, commands) { RejectGenericPortableCommands = true };
            f.Session.ScriptState.Configure(commands, vm, _ => f.RequireActive());
            Need(vm.Start(Program(Call(484, 10, 71))) == ScenarioRuntimeStatus.Completed && f.Session.ScriptState.Status.TextItem == 24,
                "Actual native484 could not publish temporary mode2 status.");
            for (var i = 0; i < 3; i++) f.Session.Tick(0);
            Need(f.Feedback.Count == 0 && f.AfterFeedback == 0 && f.Session.Conversation.IsPlaying &&
                f.Session.ScriptState.Status.TextItem == 24 && (f.Shared.NotificationFlags & 1) == 0,
                "Pending script committed feedback or lost its temporary status.");
            f.Qualified = new[] { unchecked((ushort)response) };
            f.CompletePlayback();
            Need(f.Feedback.SequenceEqual(OriginalFeedback(f.Catalog, requested)) && f.AfterFeedback == 1 &&
                (f.Shared.NotificationFlags & 1) != 0, "Actual requested-keyword feedback did not commit once after presentation completion.");
            f.WaitForPlayback(2);
            Need(f.Host.Played[1].ScriptToken == f.Catalog.Find(response).ScriptToken && f.Session.Conversation.IsPlaying &&
                (raw == 9 ? f.Tools.TimerEnabled : (f.Shared.Flags & 0x1000) != 0),
                "Original due-response playback was substituted or applied its effects before VM completion.");
            f.Qualified = Array.Empty<ushort>(); f.CompletePlayback();
            Need(f.Feedback.SequenceEqual(OriginalFeedback(f.Catalog, requested).Concat(OriginalFeedback(f.Catalog, response))) && f.AfterFeedback == 2,
                "Original response feedback order or completion count differs.");
            Need(raw == 9 ? !f.Tools.TimerEnabled : (f.Shared.Flags & 0x1000) == 0 &&
                ((f.Shared.PackedState >> 13) & 7) == 1 && ((f.Shared.PackedState >> 8) & 31) == f.Now.Day,
                "Actual timer stop/alarm response count/processed day did not reach the shared owner.");
            f.Pump(() => f.Session.Current.Mode == 0 && f.Session.NativeState == 9, "mode2 exit and original idle");
            Need(f.Session.ScriptState.Status.TextItem == f.Session.Current.ActivityLabel && f.AfterFeedback == 2,
                "Actual mode2 exit failed to restore base InfoPlate or repeated feedback.");
            Need(f.Session.RequestExit(), "Actual idle exit was unavailable.");
            f.Pump(() => f.Session.Complete, "real task exit");
            var saved = JsonConvert.SerializeObject(f.State.CaptureSnapshot());
            f.Host.PlaybackWait.Complete = true; f.Session.Tick(100);
            Need(saved == JsonConvert.SerializeObject(f.State.CaptureSnapshot()) && f.Host.Releases == 1 && f.AfterFeedback == 2,
                "Exited task accepted a late playback completion.");
        }

        private static void GameInvitation(int girl, short word, uint expected)
        {
            using var f = new Fixture(girl);
            short expectedPostWord = expected == 0u ? (short)0x295 : expected == 1u ? (short)0x9f9 : (short)0x9fb;
            short expectedRematchWord = expected == 0u ? (short)0x296 : expected == 1u ? (short)0x9fa : (short)0x9fc;
            short expectedDeclineWord = expected == 0u ? (short)0x297 : (short)0x560;
            f.Qualified = new ushort[] { 0x296, 0x297, 0x298, 0x299, 0x9fa, 0x9fc, 0x560 };

            Wait currentGame = null;
            var opens = 0;
            f.Session.OpenConversationMinigame = kind =>
            {
                Need(kind == expected, "Wrong L+ game for keyword " + word);
                opens++;
                currentGame = new Wait { Complete = false };
                return currentGame;
            };
            f.MenuRequest(9); f.ReleaseMenu();
            // Select a real invitation at the VM boundary, independent of random availability.
            typeof(LovePlusLplusKeywordSession).GetProperty(nameof(LovePlusLplusKeywordSession.CurrentId))
                .SetValue(f.Session.Conversation, word);
            f.WaitForPlayback(1);
            Need(opens == 0, "Game opened before invitation playback ended.");
            f.CompletePlayback();
            f.Session.Tick(0);
            Need(opens == 1 && currentGame != null && !f.Session.Conversation.MinigameRequested &&
                f.Session.NativeState == 14 && f.AfterFeedback == 1, "Invitation was not consumed exactly once.");

            // Returning from 0x6d -> 0x6c (FUN_004a8d60 -> FUN_001f89b0(24 + kind) -> state 12 -> state 14)
            currentGame.Complete = true;
            f.Session.Tick(0);
            Need(opens == 1 && f.AfterFeedback == 1 && !f.Session.Complete && f.Host.Releases == 0 &&
                f.Session.NativeState == 12 && f.Session.Conversation.CurrentId == expectedPostWord,
                "Game exit did not enter state12 with the post-minigame keyword.");
            f.WaitForPlayback(2);
            Need(f.Host.Played[1].ScriptToken == f.Catalog.Find(expectedPostWord).ScriptToken,
                "Post-minigame script token mismatch for kind " + expected);
            f.CompletePlayback();
            f.Shared.ObserveBits(0x30, 0x1000000, 0);
            f.Pump(() => f.Session.NativeState == 13 && f.Session.CanTouchKeywords, "post-minigame rematch choices");

            var rematchChoice = f.Session.Conversation.Choices.FirstOrDefault(
                c => c.KeywordIds.Contains(expectedRematchWord) && f.Session.Conversation.CanTouchChoice(c.Index));
            var declineChoice = f.Session.Conversation.Choices.FirstOrDefault(
                c => c.KeywordIds.Contains(expectedDeclineWord) && f.Session.Conversation.CanTouchChoice(c.Index));
            Need(rematchChoice != null && declineChoice != null, "Missing post-minigame rematch or decline choice.");

            // Select rematch -> plays rematch acceptance line -> launches minigame a 2nd time -> returns to post-game line again
            Need(f.Session.RequestKeywordTouch(rematchChoice.Index, f.Session.Conversation.ChoiceRevision, false),
                "Post-minigame rematch touch rejected.");
            f.Monotonic += 300000001L; f.Session.Tick(0);
            f.WaitForPlayback(3);
            Need(f.Host.Played[2].ScriptToken == f.Catalog.Find(expectedRematchWord).ScriptToken, "Rematch script token mismatch.");
            f.CompletePlayback();
            f.Session.Tick(0);
            Need(opens == 2 && currentGame != null && !currentGame.Complete, "Rematch did not launch minigame a second time.");

            currentGame.Complete = true;
            f.Session.Tick(0);
            f.WaitForPlayback(4);
            Need(f.Host.Played[3].ScriptToken == f.Catalog.Find(expectedPostWord).ScriptToken,
                "Second post-minigame script token mismatch.");
            f.CompletePlayback();
            f.Shared.ObserveBits(0x30, 0x1000000, 0);
            f.Pump(() => f.Session.NativeState == 13 && f.Session.CanTouchKeywords, "second post-minigame choices");

            declineChoice = f.Session.Conversation.Choices.FirstOrDefault(
                c => c.KeywordIds.Contains(expectedDeclineWord) && f.Session.Conversation.CanTouchChoice(c.Index));
            Need(declineChoice != null && f.Session.RequestKeywordTouch(declineChoice.Index, f.Session.Conversation.ChoiceRevision, false),
                "Post-minigame decline touch rejected.");
            f.Monotonic += 300000001L; f.Session.Tick(0);
            f.WaitForPlayback(5);
            Need(f.Host.Played[4].ScriptToken == f.Catalog.Find(expectedDeclineWord).ScriptToken && opens == 2,
                "Decline script token mismatch or reopened game.");
        }

        private static void AlternateAppearance()
        {
            using var f = new Fixture(playerAbsent: true);
            f.MenuRequest(9); f.ReleaseMenu();
            //Explicit already-selected native word boundary, not a natural
            //qualification/recognition claim.1469's real feedback is1 then8;
            //the fixture observes NULL Player, so1 skips and8 forces78/79.
            typeof(LovePlusLplusKeywordSession).GetProperty(nameof(LovePlusLplusKeywordSession.CurrentId))
                .SetValue(f.Session.Conversation, (short)1469);
            f.WaitForPlayback(1);
            Need(f.Host.Played[0].ScriptToken == f.Catalog.Find(1469).ScriptToken &&
                !f.Session.Current.AlternateOutfit && f.Host.ContextRefreshes == 0,
                "Alternate outfit was applied before the selected script's actual completion terminal.");
            var preparations = f.Host.Preparations;
            f.CompletePlayback();
            Need(f.Feedback.SequenceEqual(OriginalFeedback(f.Catalog,1469)) && f.Host.ContextRefreshes == 1 &&
                f.Host.Preparations == preparations && f.Session.Current.AlternateOutfit && !f.Session.ContextChangeRequested,
                "Feedback8 restarted full activity preparation or lost the one-shot alternate coordinate request.");
            for (var i=0;i<3;i++)f.Session.Tick(0);
            Need(f.Host.ContextRefreshes == 1 && f.AfterFeedback == 1 && f.Session.NativeState == 14,
                "Pending appearance reapplied feedback or completed the next keyword phase early.");
            f.Host.ContextWait.Complete = true;f.Session.Tick(0);
            Need(f.Host.ContextRefreshes == 1 && f.AfterFeedback == 1 && f.Session.NativeState != 14,
                "Appearance completion repeated feedback or its coordinate load.");
        }

        private static void InputTenSeconds()
        {
            using var f = new Fixture(); f.MenuRequest(9); f.ReleaseMenu(); f.WaitForPlayback(1);
            //Original12 is a mode2 normal caption group, not a fabricated
            //default answer or microphone result. It is not a forced word.
            Need(f.Catalog.Find(12).Flags == 0x56, "Original input fixture descriptor changed.");
            f.Qualified = new ushort[] { 12 }; f.CompletePlayback();
            f.Pump(() => f.Session.NativeState == 13 && f.Session.CanOpenTools, "normal keyword input wait");
            Need(f.Session.Conversation.CurrentId == -1 && f.Session.Conversation.HasNormalCandidates &&
                !f.Session.Conversation.Choose(0), "Disabled recognition manufactured an input choice.");
            var queries = f.Queries.Count;
            f.Monotonic += 10000000000L; f.Session.Tick(0);
            Need(f.Session.NativeState == 13 && f.Session.CanOpenTools && f.Queries.Count == queries && f.Host.Played.Count == 1,
                "State13 expired at exactly10 seconds instead of strict >10 seconds.");
            f.Monotonic++; f.Session.Tick(0);
            Need(f.Session.NativeState == 13 && !f.Session.CanOpenTools && f.Host.Played.Count == 1,
                "State13 did not enter its timeout phase after10 seconds.");
            f.Session.Tick(0);
            Need(f.Queries.Count > queries && f.Session.Conversation.CurrentId == -1 && f.Host.Played.Count == 1 && f.AfterFeedback == 1,
                "No-recognition default timeout fabricated a spoken/caption answer or repeated feedback.");
        }

        private static void AnswerTwentySeconds()
        {
            using var f = new Fixture(); f.MenuRequest(9); f.ReleaseMenu(); f.WaitForPlayback(1);
            //Original120 is a mode2 forced topic in category7. Its category
            //table offers regular answers and no automatic timed answer.
            Need(f.Catalog.Find(120).Flags == 0x26 && f.Catalog.Find(120).Category == 7, "Original category7 fixture changed.");
            f.Qualified = new ushort[] { 120 }; f.CompletePlayback(); f.WaitForPlayback(2);
            f.Qualified = Array.Empty<ushort>(); f.CompletePlayback();
            f.Pump(() => f.Session.NativeState == 15 && f.Session.CanOpenTools, "regular category answer wait");
            Need(f.Session.Conversation.AnswerCount > 0 && f.Session.Conversation.TimedAnswerCount == 0,
                "Original category7 no longer provides the intended regular-answer boundary.");
            var feedback = f.AfterFeedback;
            f.Monotonic += 20000000000L; f.Session.Tick(0);
            Need(f.Session.NativeState == 15 && f.Session.CanOpenTools && f.Host.Played.Count == 2,
                "State15 expired at exactly20 seconds instead of strict >20 seconds.");
            f.Monotonic++; f.Session.Tick(0);
            Need(f.Session.NativeState == 15 && !f.Session.CanOpenTools, "State15 did not enter retirement after20 seconds.");
            f.Session.Tick(0);
            Need(f.Session.NativeState == 13 && f.Host.Played.Count == 2 && f.AfterFeedback == feedback,
                "No-recognition category timeout played/committed a fabricated answer.");
        }

        private static void TimedAnswerWithoutFeedback()
        {
            using var f = new Fixture(); f.MenuRequest(9); f.ReleaseMenu(); f.WaitForPlayback(1);
            //Descriptor IDs are independent of physical LMB row positions.
            //1012 is an actual mode2 Prepare candidate for category48.
            Need(f.Catalog.Find(1012).Flags == 0x36 && f.Catalog.Find(1012).Category == 48 && f.Catalog.Find(1012).ScriptToken == 0,
                "Real category48 zero-token control descriptor changed.");
            f.Qualified = new ushort[] { 1012 }; f.CompletePlayback();
            f.Pump(() => f.Session.NativeState == 15 && f.Session.CanOpenTools && f.AfterFeedback == 2,
                "original category48 zero-token control/answer window");
            Need(f.Session.Conversation.History[0] == 1012 && f.Host.Played.Count == 1 &&
                f.Session.Conversation.TimedAnswerCount == 1, "Original zero-token control word was skipped or a VM was fabricated for it.");
            f.Qualified = new ushort[] { 1851 };
            Need(f.Catalog.Find(1851).Category == 107 && f.Catalog.Find(1851).ScriptToken != 0, "Original timed-response descriptor changed.");
            f.Monotonic += 9999999999L; f.Session.Tick(0);
            Need(f.Host.Played.Count == 1 && f.Session.CanOpenTools, "Original timed category responded before10 seconds.");
            f.Monotonic++; f.Session.Tick(0); f.WaitForPlayback(2);
            Need(f.Host.Played[1].ScriptToken == f.Catalog.Find(1851).ScriptToken && f.Session.Conversation.IsPlaying && f.AfterFeedback == 2,
                "Category response did not wait for the actual selected script.");
            var shared = f.Shared.ToNativePayload(); var feedback = f.Feedback.ToArray(); f.Qualified = Array.Empty<ushort>();
            f.CompletePlayback();
            Need(!f.Session.Conversation.IsPlaying && f.AfterFeedback == 2 && f.Feedback.SequenceEqual(feedback) &&
                shared.SequenceEqual(f.Shared.ToNativePayload()), "Answer VM END incorrectly reapplied normal feedback/successor effects.");
            f.Session.Tick(0);
            Need(f.Session.NativeState == 13 && f.AfterFeedback == 2, "Category response failed to restore its previous selection without feedback.");
        }

        private static void Retirement()
        {
            using (var f = new Fixture())
            {
                f.MenuRequest(9); var old = f.Host.Tool; var selected = f.Session.Conversation.CurrentId;
                var before = JsonConvert.SerializeObject(f.State.CaptureSnapshot());
                f.Dispose(); old.PresentationClosed = true; f.Now = f.Now.AddHours(1); f.Session.Tick(3600);
                Need(f.Host.Played.Count == 0 && f.Feedback.Count == 0 && f.AfterFeedback == 0 &&
                    before == JsonConvert.SerializeObject(f.State.CaptureSnapshot()) && f.Host.Releases == 1,
                    "Disposed task accepted a stale tool completion or ticked/committed tools.");
                Need(selected == -1, "Unfinished tool UI had already selected a keyword.");
            }
            using (var f = new Fixture())
            {
                f.MenuRequest(10); f.ReleaseMenu(); f.WaitForPlayback(1); var old = f.Host.PlaybackWait;
                Need(!f.Session.RequestExit(), "Fixture bypassed the existing idle-only exit contract.");
                var before = JsonConvert.SerializeObject(f.State.CaptureSnapshot()); f.Dispose(); old.Complete = true;
                f.Now = f.Now.AddHours(1); f.Session.Tick(3600);
                Need(f.AfterFeedback == 0 && f.Feedback.Count == 0 && before == JsonConvert.SerializeObject(f.State.CaptureSnapshot()) &&
                    f.Host.Releases == 1, "Disposed task published an old VM completion or modified its shared save.");
            }
        }
        private static IEnumerable<string> OriginalFeedback(LovePlusLplusKeywordCatalog catalog, short word) =>
            catalog.FeedbackRows.Where(row => row.KeywordId == word).Select(row => row.Type + ":" + row.Value);
        private static void Need(bool value, string reason)
        { checks++; if (!value) throw new InvalidOperationException(reason); }
    }
}
