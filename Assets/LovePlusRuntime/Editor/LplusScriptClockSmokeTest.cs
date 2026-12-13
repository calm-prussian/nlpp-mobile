using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusScriptClockSmokeTest
    {
        private sealed class Wait : LovePlusLplusHomeSession.IDialog
        {
            public bool Complete { get; set; }
            public int Result => 1;
        }
        private sealed class Host : LovePlusLplusHomeSession.IHost
        {
            public Wait Pending;
            public DateTime SelectedAt, PlayedAt;
            public LovePlusLplusHomeSession.Playback Content;
            private Wait New() => Pending = new Wait();
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context context) => New();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context context) => New();
            public LovePlusLplusHomeSession.IWait Fade(bool show) => New();
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id, int kind) => New();
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context context) => New();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context context)
            {
                SelectedAt = context.Clock;
                return 0x1403b40000000000UL; //Opaque host token; no VM/result is executed by this lifecycle test.
            }
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context context, LovePlusLplusHomeSession.Playback content)
            {
                PlayedAt = context.Clock; Content = content;
                return New();
            }
            public void Release(LovePlusLplusHomeSession.Context context) { }
        }

        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            LplusHomeSessionSmokeTest.RunFromCommandLine();
            LplusConditionalVoiceSmokeTest.RunFromCommandLine();
            LplusTimetableSmokeTest.RunFromCommandLine();
            LovePlus.Runtime.Editor.LplusObjectSmokeTest.Run();
            LplusKeywordContextSmokeTest.RunFromCommandLine();
            LplusSettingsSmokeTest.RunFromCommandLine();
            NativeNameVoiceSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_LPLUS_SCRIPT_CONTEXT_REGRESSIONS_OK");
        }

        public static void RunFromCommandLine()
        {
            var property = typeof(LovePlusLplusHomeSession.Playback).GetProperty("ScriptClock");
            Require(property != null, "L+ playback lost the original selection-time ScriptProcess clock.");
            var rows = JObject.Parse(File.ReadAllText("tools/data/lplus_script_clock_native.json"))["rows"];
            var count = 0;
            foreach (var row in rows)
            {
                if (!(bool)row["process_present"] || (string)row["method"] == "object-cooldown") continue;
                var now = DateTime.Parse((string)row["selected_at"], System.Globalization.CultureInfo.InvariantCulture);
                var state = new ScenarioGameState();
                LovePlusLplusHomeSession.InitializeNewSave(state);
                state.WriteNativeValue(LovePlusLplusHomeSession.GuideStateKey, 1);
                var host = new Host();
                using (var session = new LovePlusLplusHomeSession((int)row["girl"], state, host, () => now,
                    at => new LovePlusLplusTimetable((int)row["girl"], at, 3, _ => 0),
                    _ => Array.Empty<ushort>(), _ => 0, _ => { }, () => (0u, (short)255)))
                {
                    for (var i = 0; i < 80 && !session.CanExit; i++)
                    { if (host.Pending != null) host.Pending.Complete = true; session.Tick(0); }
                    Require(session.CanExit, "L+ initialization did not reach idle.");
                    session.Tick(31); //Actual state9 starts the original fade/object wait.
                    Require(host.SelectedAt == now && host.Content == null, "Object bypassed its selection/fade wait.");
                    var selected = now;
                    now = now.AddMinutes(2);
                    for (var i = 0; i < 20 && host.Content == null; i++)
                    { if (host.Pending != null) host.Pending.Complete = true; session.Tick(0); }
                    Require(host.Content != null && (DateTime?)property.GetValue(host.Content) == selected && host.PlayedAt == now,
                        "L+ replay sampled the live clock after the original selection boundary.");
                }
                count++;
            }
            var voiceRows = JObject.Parse(File.ReadAllText("tools/data/lplus_conditional_voice_native.json"))["rows"];
            var greetings = 0;
            foreach (var row in rows)
            {
                if (!(bool)row["process_present"] || (string)row["method"] != "voice" || (int)row["eligible"] != 1) continue;
                var girl = (int)row["girl"];
                var now = DateTime.Parse((string)row["selected_at"], System.Globalization.CultureInfo.InvariantCulture);
                var state = new ScenarioGameState(); LovePlusLplusHomeSession.InitializeNewSave(state);
                state.WriteNativeValue(LovePlusLplusHomeSession.GuideStateKey, 1);
                var host = new Host(); DateTime? queried = null;
                var ids = new List<ushort>(); foreach (var item in voiceRows[girl]) ids.Add((ushort)item[0]);
                using (var session = new LovePlusLplusHomeSession(girl, state, host, () => now,
                    at => new LovePlusLplusTimetable(girl, at, 3, _ => 0),
                    context => { queried = context.Clock; return ids; }, _ => 0, _ => { }, () => (0u, (short)255)))
                {
                    for (var i = 0; i < 40 && !queried.HasValue; i++)
                    { if (host.Pending != null) host.Pending.Complete = true; session.Tick(0); }
                    Require(queried == now && host.Content == null, "Greeting did not capture the type2 query boundary.");
                    var selected = now; now = now.AddMinutes(2);
                    for (var i = 0; i < 40 && host.Content == null; i++)
                    { if (host.Pending != null) host.Pending.Complete = true; session.Tick(0); }
                    Require(host.Content != null && (DateTime?)property.GetValue(host.Content) == selected && host.PlayedAt == now,
                        "Greeting discarded its original query time during appearance/fade waits.");
                }
                greetings++;
            }
            Debug.Log("LOVEPLUS_LPLUS_GREETING_CLOCK_OK cases=" + greetings);
            Debug.Log("LOVEPLUS_LPLUS_SCRIPT_CLOCK_OK cases=" + count + " selection/fade/year/leap/day rollover; native writers audited separately.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
