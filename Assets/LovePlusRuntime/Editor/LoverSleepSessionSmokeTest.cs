using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>SleepHome lifecycle tests with real refine/STAT data and explicit predicate fixtures.</summary>
    public static class LoverSleepSessionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_SLEEP_SESSION_OK");
        }

        public static void RunAll()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var resolver = new LovePlusLoverSleepEventResolver(
                LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                    "Assets/LovePlusContent/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"))),
                File.ReadAllBytes(Path.Combine(root,
                    "Assets/LovePlusContent/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes")));
            var date = new DateTime(2012, 4, 9, 23, 0, 0);
            var selectionCalls = new List<byte>();
            var randomCalls = 0;
            LovePlusLoverSleepEventResolver.Selection Resolve(byte request)
            {
                selectionCalls.Add(request);
                // All-true is deliberately synthetic and ONLY exercises dispatch
                // persistence when multiple real candidates need an RNG choice.
                return resolver.Resolve(_ => true, null, count => { randomCalls++; return count - 1; }, request);
            }
            Require(resolver.Collect(_ => true).Count > 1, "RNG regression needs multiple actual candidates.");
            var session = LovePlusLoverSleepSession.Create(date, 1);
            var pre = session.Advance(Resolve);
            Require(pre != null && pre.IsPreSleep && !pre.IsDream && pre.EventSubtype == 0x23 &&
                pre.NeedsScript && pre.Process == 0x39 && selectionCalls.SequenceEqual(new byte[] { 0x23 }),
                "Pre-sleep dispatch must finish before sleep is selected.");
            var draws = randomCalls;
            Require(draws == 1, "Multiple pre-sleep candidates draw once.");
            session.RecordInterruption("cancel");
            var restored = Roundtrip(session);
            var retry = restored.Advance(_ => throw new Exception("Pending must not reselect."));
            Require(retry.RequestId == pre.RequestId && retry.Token == pre.Token &&
                restored.LastInterruption == "cancel" && restored.Date == date && randomCalls == draws,
                "Cancel/reload preserves exact pre-sleep selection and date.");
            restored.RecordInterruption("fault");
            Require(restored.Pending.Token == pre.Token && restored.CurrentPhase == LovePlusLoverSleepPhase.AwaitPreSleep,
                "Fault keeps pending, not a newly selected result.");
            Reject(() => restored.CompletePending(pre.RequestId + "stale"), "Stale callback");
            restored.CompletePending(pre.RequestId);
            Require(restored.Pending == null && restored.CurrentPhase == LovePlusLoverSleepPhase.SelectSleep,
                "Normal pre-sleep completion allows a fresh sleep-condition evaluation.");
            Reject(() => restored.CompletePending(pre.RequestId), "Duplicate callback");
            Reject(() => restored.Advance(_ => throw new NotSupportedException("unknown owner")), "Unknown sleep owner");
            Require(restored.CurrentPhase == LovePlusLoverSleepPhase.SelectSleep && restored.Pending == null,
                "Unknown owner cannot finish or fabricate a pending event.");
            restored = Roundtrip(restored);
            var dream = restored.Advance(Resolve);
            Require(dream.IsDream && !dream.IsPreSleep && dream.Process == 0x6f && randomCalls == draws + 1 &&
                selectionCalls.SequenceEqual(new byte[] { 0x23, 3 }), "Only nonzero subtype3 dispatches Dream.");
            restored.RecordInterruption("destroyed during dream");
            restored = Roundtrip(restored);
            Require(restored.Advance(_ => throw new Exception("No repeat RNG")).RequestId == dream.RequestId,
                "Dream restart keeps the original dispatch.");
            restored.CompletePending(dream.RequestId);
            Require(restored.IsComplete && restored.Advance(null) == null && restored.Date == date,
                "Normal dream completion ends SleepHome without changing the date.");
            Require(Roundtrip(restored).IsComplete, "Completed session remains completed on reload.");

            var report = JObject.Parse(File.ReadAllText(Path.Combine(root, "build/lover-sleep-native-report.json")));
            var ordinaryFixture = report["priority"].First(value => (string)value["name"] == "ordinary_only");
            var allowed = new HashSet<string>(((JArray)ordinaryFixture["allowedPredicates"])
                .Select(value => string.Join(":", value.Select(part => (uint)part))));
            var ordinary = LovePlusLoverSleepSession.Create(date, 0);
            var ordinaryRequest = ordinary.Advance(request => request == 0x23 ? null :
                resolver.Resolve(predicate => allowed.Contains(Key(predicate)), null, _ => 0, request));
            Require(!ordinaryRequest.IsPreSleep && ordinaryRequest.EventSubtype == 4 && ordinaryRequest.NeedsScript &&
                !ordinaryRequest.IsDream && ordinaryRequest.Process == 0x39, "Subtype4 remains an ordinary event.");
            ordinary.CompletePending(ordinaryRequest.RequestId);
            Require(ordinary.IsComplete, "Ordinary completion ends the sleep session.");

            var empty = LovePlusLoverSleepSession.Create(date, 2);
            var requests = new List<byte>();
            var handoff = empty.Advance(request => { requests.Add(request); return null; });
            Require(requests.SequenceEqual(new byte[] { 0x23, 3 }) && !handoff.NeedsScript &&
                handoff.Process == 0x39 && !empty.IsComplete,
                "No candidate still performs the ordinary handoff, without launching a zero-token script.");
            var emptyRestored = Roundtrip(empty);
            Require(!emptyRestored.Advance(_ => throw new Exception("No reselect after empty result")).NeedsScript,
                "Zero-token handoff is also durable.");
            emptyRestored.CompletePending(handoff.RequestId);
            Require(emptyRestored.IsComplete, "Host acknowledges the empty normal handoff.");

            var unavailable = LovePlusLoverSleepSession.Create(date, 0);
            Reject(() => unavailable.Advance(_ => throw new NotSupportedException("no input owner")), "Unknown pre-sleep owner");
            Require(unavailable.CurrentPhase == LovePlusLoverSleepPhase.SelectPreSleep && unavailable.Pending == null,
                "Unavailable initial condition remains pending selection.");
            var malformed = empty.CreateSnapshot();
            malformed.pending_token = null;
            Reject(() => LovePlusLoverSleepSession.Restore(malformed), "Missing pending token");
            malformed = empty.CreateSnapshot();
            malformed.phase = (int)LovePlusLoverSleepPhase.Completed;
            Reject(() => LovePlusLoverSleepSession.Restore(malformed), "Pending token in completed state");
            malformed = session.CreateSnapshot();
            malformed.pending_subtype = 3;
            Reject(() => LovePlusLoverSleepSession.Restore(malformed), "Wrong pre-sleep subtype");
        }

        private static LovePlusLoverSleepSession Roundtrip(LovePlusLoverSleepSession session) =>
            LovePlusLoverSleepSession.Restore(JsonConvert.DeserializeObject<LovePlusLoverSleepSnapshot>(
                JsonConvert.SerializeObject(session.CreateSnapshot())));
        private static string Key(LovePlusFriendConditionPredicate p) =>
            string.Join(":", (uint)p.Selector, unchecked((uint)p.Operand), p.Argument, p.AuxiliaryArgument);
        private static void Reject(Action action, string message)
        {
            var rejected = false;
            try { action(); }
            catch (InvalidOperationException) { rejected = true; }
            catch (NotSupportedException) { rejected = true; }
            catch (FormatException) { rejected = true; }
            Require(rejected, message + " must be rejected.");
        }
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Lover SleepHome lifecycle: " + message);
        }
    }
}
