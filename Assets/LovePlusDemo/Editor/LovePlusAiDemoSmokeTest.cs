using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.AI;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusAiDemoSmokeTest
    {
        private sealed class ControlledChat : ILovePlusAiChat
        {
            public readonly Queue<Task<LovePlusAiReply>> Replies = new Queue<Task<LovePlusAiReply>>();
            public IReadOnlyList<LovePlusAiMessage> Last;
            public Task<LovePlusAiReply> ReplyAsync(IReadOnlyList<LovePlusAiMessage> messages, CancellationToken cancellation)
            { Last = messages; return Replies.Dequeue(); }
        }
        public static async void RunContractsFromCommandLine()
        {
            try
            {
                SpeechContracts();
                await PerformanceCatalogContracts();
                var provider = new LovePlusAiChatSettings { base_url = "http://localhost:1234/v1", model = "another-model",
                    json_output = false, extra_body = JObject.Parse("{\"temperature\":0.4,\"max_completion_tokens\":200}") };
                new LovePlusAiSettings { chat = provider }.Validate();
                var request = LovePlusOpenAiChat.BuildRequest(provider, new[] { new LovePlusAiMessage("user", "test") });
                Need((string)request["model"] == "another-model" && request["thinking"] == null && request["response_format"] == null &&
                    (int)request["max_completion_tokens"] == 200 && request["max_tokens"] == null,
                    "Provider/model/extensions were hardcoded.");
                Need(LovePlusAiReply.Parse("{\"text_ja\":\"はい\",\"text_zh\":\"ok\",\"expression\":\"../../999\"}").expression == "neutral", "Unknown expression accepted.");
                Reject(() => LovePlusAiReply.Parse("{}"));
                Reject(() => LovePlusAiReply.Parse("{\"text_zh\":\"你好\"}"));
                Reject(() => LovePlusAiReply.Parse("{\"text_zh\":\"你好\",\"text_ja\":\" \"}"));
                var bilingual = LovePlusAiReply.Parse("{\"text_zh\":\"早上好\",\"text_ja\":\"おはよう\"}");
                Need(bilingual.text == "早上好" && bilingual.text_ja == "おはよう", "Display and speech texts were mixed.");
                Reject(() => LovePlusAiReply.Parse("{\"text_ja\":\"はい\",\"text_zh\":\" \"}"));
                Reject(() => LovePlusAiReply.Parse(" "));
                Reject(() => LovePlusAiReply.Parse("{\"text_ja\":\"はい\",\"text_zh\":\"" + new string('a', 401) + "\"}"));
                var pcm = LovePlusAiServices.DecodeSpeech("{\"code\":0,\"data\":\"AID/fw==\"}\n{\"code\":20000000}");
                Need(pcm.Length == 2 && pcm[0] == -1f && pcm[1] > .99f, "PCM16 sign or chunks changed.");
                Reject(() => LovePlusAiServices.DecodeSpeech("{\"code\":0,\"data\":\"AID/fw==\"}"));
                Reject(() => LovePlusAiServices.DecodeSpeech("{\"code\":50000000}"));
                Reject(() => LovePlusAiServices.DecodeSpeech("{\"code\":20000000}"));
                Need(LovePlusAiConversation.RequestedExpression("对着我笑一笑") == "smile", "Explicit smile was not resolved.");
                Need(LovePlusAiConversation.RequestedExpression("不要对着我笑一笑") == null &&
                    LovePlusAiConversation.RequestedExpression("她说让我笑一笑") == null, "Conversation/negation triggered an explicit command.");
                Need(LovePlusAiReply.Parse("{\"text_ja\":\"はい\",\"text_zh\":\"ok\",\"motion\":\"../../999\"}").motion == "idle", "Unknown motion accepted.");
                var diagnostics = new LovePlusAiDiagnostics("fixture-private-value");
                diagnostics.Add("request", new { api_key = "other-private-value", content = "fixture-private-value", Authorization = "Bearer secret-value" });
                Need(!diagnostics.Text.Contains("fixture-private-value") && !diagnostics.Text.Contains("other-private-value") &&
                    !diagnostics.Text.Contains("secret-value"), "Diagnostic secrets leaked.");
                for (var i = 0; i < 100; i++) diagnostics.Add("bounded", new string('x', 12000));
                Need(diagnostics.Text.Length < 50000, "Diagnostic session is not bounded.");
                var chat = new ControlledChat();
                var context = new LovePlusAiContext(1, null, "demo", "test player");
                using var conversation = new LovePlusAiConversation(context, chat);
                var late = new TaskCompletionSource<LovePlusAiReply>(); chat.Replies.Enqueue(late.Task);
                var old = conversation.SendAsync("old", DateTime.Now);
                Need(conversation.Busy, "Pending send not owned.");
                var doubleSend = conversation.SendAsync("double", DateTime.Now);
                try { await doubleSend; throw new Exception("Double send accepted."); } catch (InvalidOperationException) { }
                conversation.Cancel();
                chat.Replies.Enqueue(Task.FromResult(new LovePlusAiReply { text_ja = "返事だよ。", text = "new reply", expression = "smile" }));
                await conversation.SendAsync("new", DateTime.Now);
                late.SetResult(new LovePlusAiReply { text_ja = "返事だよ。", text = "stale reply" });
                try { await old; throw new Exception("Retired request published."); } catch (OperationCanceledException) { }
                Need(conversation.HistoryCount == 2 && !conversation.Busy, "Cancelled turn leaked into history.");
                Need(chat.Last[0].content.Contains("小早川凛子") && chat.Last[0].content.Contains("不能换衣服"), "Missing persona or capability limits.");
                for (var i = 0; i < 20; i++)
                {
                    chat.Replies.Enqueue(Task.FromResult(new LovePlusAiReply { text_ja = "返事だよ。", text = "reply" }));
                    await conversation.SendAsync("turn" + i, DateTime.Now);
                }
                Need(conversation.HistoryCount == 24 && chat.Last.Count <= 26, "Conversation budget exceeded.");
                var retired = new TaskCompletionSource<LovePlusAiReply>(); chat.Replies.Enqueue(retired.Task);
                var pending = conversation.SendAsync("exit", DateTime.Now); conversation.Dispose();
                retired.SetResult(new LovePlusAiReply { text_ja = "返事だよ。", text = "too late" });
                try { await pending; throw new Exception("Disposed conversation published."); } catch (OperationCanceledException) { }
                Need(conversation.HistoryCount == 0, "Disposed history retained.");
                Debug.Log("LOVEPLUS_AI_CONTRACTS_OK: parsing, PCM completion, bounded context, duplicate send, cancel/new turn, late reply and disposal");
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }
        private static async Task PerformanceCatalogContracts()
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusAiPerformanceCatalog");
            Need(asset != null, "The full performance catalogue was not imported.");
            var performance = LovePlusAiPerformanceCatalog.Load(asset.text);
            for (var girl = 0; girl < 3; girl++)
            {
                Need(performance.Face(girl, 63).use.Length > 0 && performance.Motion(girl, 1369).seconds > 0,
                    "The full face or body selector range is incomplete.");
                var gestures = performance.GetConversationMotions(girl);
                Need(gestures.Length == 21 && gestures.Distinct().Count() == 21 &&
                    gestures.All(LovePlusAiPerformanceCatalog.IsConversationMotion),
                    "The close-up whitelist is incomplete or allows a wide shot.");
            }
            Need(LovePlusAiReply.Parse("{\"text_zh\":\"好\",\"text_ja\":\"はい\",\"expression\":\"face_063\",\"motion\":\"motion_1369\"}").motion == "motion_1369",
                "Valid full-range selector failed JSON parsing.");
            Need(LovePlusAiPerformanceCatalog.RequestedId("请播放动作 1369", false) == "motion_1369" &&
                LovePlusAiPerformanceCatalog.RequestedId("我不想看你播放动作 1369", false) == null &&
                LovePlusAiPerformanceCatalog.RequestedId("表情 64", true) == null,
                "Explicit numbered selection bypassed the syntax or range check.");
            var chat = new ControlledChat();
            using var conversation = new LovePlusAiConversation(new LovePlusAiContext(2, null, "demo", "fixture", performance), chat);
            chat.Replies.Enqueue(Task.FromResult(new LovePlusAiReply { text = "好", text_ja = "うん", expression = "face_019" }));
            var explicitMotion = await conversation.SendAsync("播放动作 834", DateTime.Now);
            Need(explicitMotion.motion == "motion_0834" && explicitMotion.ExplicitMotion && explicitMotion.expression == "face_019" &&
                chat.Last[0].content.Contains("motion_0834") && chat.Last[0].content.Contains("face_009"),
                "The requested motion or contextual face choices did not make the round trip.");
            chat.Replies.Enqueue(Task.FromResult(new LovePlusAiReply { text = "好", text_ja = "うん", motion = "motion_1369" }));
            var rejected = await conversation.SendAsync("你好", DateTime.Now);
            Need(rejected.motion == "idle" && rejected.ModelMotion == "motion_1369",
                "A model request outside its per-turn motion candidates escaped validation.");
            chat.Replies.Enqueue(Task.FromResult(new LovePlusAiReply {
                text = "等一下，不是那个意思。", text_ja = "待って、そういう意味じゃないよ。", expression = "face_021", motion = "motion_0746"
            }));
            var ordinary = await conversation.SendAsync("嗯", DateTime.Now);
            Need(ordinary.motion == "motion_0746" && ordinary.expression == "face_021" &&
                !ordinary.ExplicitMotion && chat.Last[0].content.Contains("motion_0746"),
                "An ordinary turn with no motion keywords could not select an expanded expression and gesture.");
            chat.Replies.Enqueue(Task.FromResult(new LovePlusAiReply { text = "嗯。", text_ja = "うん。" }));
            var gesture = await conversation.SendAsync("请点点头", DateTime.Now);
            Need(gesture.motion == "motion_0700" && gesture.ExplicitMotion,
                "A direct gesture request was lost.");
            chat.Replies.Enqueue(Task.FromResult(new LovePlusAiReply { text = "嗯。", text_ja = "うん。" }));
            Need(!(await conversation.SendAsync("不要点点头", DateTime.Now)).ExplicitMotion,
                "Negated speech triggered a direct gesture.");
        }

        private static void Reject(Action action)
        { try { action(); } catch (FormatException) { return; } throw new Exception("Malformed result was accepted."); }
        private static void Need(bool value, string message) { if (!value) throw new Exception(message); }
    }
}
