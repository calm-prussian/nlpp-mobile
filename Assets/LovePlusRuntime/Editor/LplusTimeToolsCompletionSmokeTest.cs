using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusTimeToolsCompletionSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static readonly DateTime Epoch = new(2000, 1, 1);
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            using (var stream = File.OpenRead("extracted/partition0/exefs/code.bin"))
            using (var sha = SHA256.Create()) Need(Hex(sha.ComputeHash(stream)) == CodeHash, "Original code changed.");
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_time_tools_native.json"));
            Need((string)proof["code_sha256"] == CodeHash, "Wrong original fixture.");
            foreach (JObject row in proof["rows"]) OriginalLifecycle(row);
            foreach (JObject row in proof["predicates"])
            {
                var shared = LovePlusLplusSharedState.NativeConstructor();
                shared.WriteU32(0x30, (uint)row["flags"]); shared.WriteU32(0x38, (uint)row["packed"]);
                using var tools = new LovePlusLplusTimeTools(shared, () => throw new Exception("Condition read RTC."), () => 1);
                Need(tools.TryEvaluateCondition((short)row["selector"], (uint)row["argument"],
                    (uint)row["auxiliary"], 5, out var result) && result == ((uint)row["result"] != 0),
                    "Original128/129 differs: " + row);
            }
            foreach (JObject row in proof["menu"])
            {
                var shared = LovePlusLplusSharedState.NativeConstructor(); shared.WriteU8(0x58, (byte)row["features"]);
                using var tools = new LovePlusLplusTimeTools(shared, () => Epoch, () => 1);
                using var menu = new LovePlusLplusToolMenu(shared, tools, () => Epoch);
                Need(menu.ItemAvailable((int)row["item"]) == ((uint)row["available"] != 0), "Original menu availability differs.");
            }
            MenuTransactions(); UnknownAndRetirement(); NotificationCoordinatorContracts();
            return "LOVEPLUS_LPLUS_TIME_TOOLS_PASS checks=" + checks + " originalLifecycle=" + proof["rows"].Count() +
                " predicates=" + proof["predicates"].Count() + " menu=" + proof["menu"].Count() +
                " real-shared/RTC/day-windows/response-count/confirm-cancel/save-copy/unknown-retirement; UI=separate device=0";
        }
        private static void OriginalLifecycle(JObject row)
        {
            var shared = LovePlusLplusSharedState.FromNativePayload(Bytes((string)row["before"]));
            var at = Epoch.AddMilliseconds((long)row["now"]); var reads = 0;
            DateTime Clock() { reads++; return at; }
            using var tools = new LovePlusLplusTimeTools(shared, Clock, () => (byte)(row["weekday"] ?? 1));
            switch ((string)row["operation"])
            {
                case "alarm_configure": tools.ConfigureAlarm((LovePlusLplusTimeTools.AlarmDays)(uint)row["days"],
                    Epoch.AddMilliseconds((long)row["selected"])); break;
                case "timer_configure": tools.ConfigureTimer((sbyte)(int)row["fields"][0],
                    (sbyte)(int)row["fields"][1], (sbyte)(int)row["fields"][2]); break;
                case "tick": tools.Tick((int)row["multiplier"]); break;
                case "feedback": Need(tools.TryApplyFeedback((short)row["feedback"], 0, at), "Missing time feedback."); break;
                default: throw new InvalidOperationException("Unknown original operation.");
            }
            Need(Hex(shared.ToNativePayload()) == (string)row["after"], "Original shared bytes differ: " + row);
            Need(tools.RemainingMilliseconds == (long)row["remaining"], "Original remaining ms differs: " + row);
            if ((string)row["operation"] != "feedback")
                Need(reads == (int)row["clock_reads"], "Original RTC read order/count differs: " + row);
        }
        private static void MenuTransactions()
        {
            var now = new DateTime(2026, 11, 16, 8, 12, 34);
            var shared = LovePlusLplusSharedState.NativeConstructor(); shared.WriteU8(0x58, 127);
            using var tools = new LovePlusLplusTimeTools(shared, () => now, () => 1);
            using (var menu = new LovePlusLplusToolMenu(shared, tools, () => now))
            {
                var before = Hex(shared.ToNativePayload()); menu.Select(0);
                menu.SetSettingEnabled(1, false); menu.Cancel();
                Need(menu.Page == LovePlusLplusToolMenu.PageKind.Main && before == Hex(shared.ToNativePayload()), "Settings cancel wrote flags.");
                menu.Select(0); menu.SetSettingEnabled(1, false); menu.ConfirmSettings();
                Need((shared.Flags & 0x300000) == 0x200000 && !menu.IsClosed, "Settings confirm did not retain voice=enabled and effects=disabled.");
                menu.Select(0); menu.SetSettingEnabled(0, false); menu.ConfirmSettings();
                Need((shared.Flags & 0x300000) == 0x300000 && !menu.IsClosed, "Settings confirm did not apply voice-disable bit 0x100000.");
                menu.Select(1); menu.Select(10);
                menu.SetAlarmDay(LovePlusLplusTimeTools.AlarmDays.EveryDay, true); menu.ConfirmAlarmDays();
                Need(menu.Page == LovePlusLplusToolMenu.PageKind.AlarmClock && menu.DraftClock == now, "Alarm clock does not start from actual RTC.");
                menu.Back();
                Need(menu.Page == LovePlusLplusToolMenu.PageKind.Main && tools.SelectedAlarmDays == LovePlusLplusTimeTools.AlarmDays.EveryDay,
                    "Clock back rolled back already committed alarm-day boxes.");
                menu.Select(1); menu.Select(10); menu.ConfirmAlarmDays(); menu.SetClockFields(9, 0, 0); menu.ConfirmClock();
                Need(menu.IsClosed && menu.PendingRequestItem == 10 && tools.AlarmEnabled, "Alarm did not queue actual raw menu request.");
            }
            using (var menu = new LovePlusLplusToolMenu(shared, tools, () => now))
            {
                menu.Select(1); menu.Select(9); menu.SetClockFields(0, 0, 10); menu.ConfirmClock();
                Need(menu.PendingRequestItem == 9 && tools.TimerEnabled, "Timer menu did not write actual owner.");
            }
            now = now.AddSeconds(10);
            var restored = LovePlusLplusSharedState.Restore(shared.CaptureSnapshot());
            using (var resumed = new LovePlusLplusTimeTools(restored, () => now, () => 1))
            {
                resumed.Tick();
                Need(resumed.TryEvaluateCondition(128, 3, 0, 5, out var due) && due, "Saved shared timer did not reach original due condition.");
                Need((shared.Flags & 0x10) == 0, "Copy timer wrote original owner.");
            }
            foreach (var raw in new[] { 11, 12, 13, 24 })
            {
                using var menu = new LovePlusLplusToolMenu(shared, tools, () => now);
                menu.Select(raw == 24 ? 2 : 1); var before = Hex(shared.ToNativePayload()); menu.Select(raw);
                Need(menu.PendingRequestItem == raw && Hex(shared.ToNativePayload()) == before, "Request menu faked keyword feedback or results.");
            }
            using (var menu = new LovePlusLplusToolMenu(shared, tools, () => now))
            {
                menu.Select(2);
                Need(menu.Items().OrderBy(item => item).SequenceEqual(new[] { 24, 25, 26, 27 }) &&
                    menu.Items().OrderBy(item => item).Where(LovePlusLplusToolMenu.SupportsSelection).SequenceEqual(new[] { 24, 25, 26, 27 }),
                    "Unlocked game rows or their supported actions differ.");
            }
            using (var menu = new LovePlusLplusToolMenu(shared, tools, () => now))
            {
                menu.Select(4); menu.ConfirmSos(false); Need(!menu.IsClosed && (shared.ReadU8(0x58) & 1) != 0, "SOS cancel changed owner.");
                menu.Select(4); menu.ConfirmSos(true);
                Need(menu.PendingRequestItem == 4 && (shared.ReadU8(0x58) & 1) == 0 &&
                    shared.ReadI64(0x50) == (now.Ticks - Epoch.Ticks) / TimeSpan.TicksPerMillisecond, "SOS confirmation lost its original cooldown writer.");
            }
        }
        private static void UnknownAndRetirement()
        {
            var partial = LovePlusLplusSharedState.Restore(new LovePlusLplusSharedState.Snapshot
            { payload = new byte[200], observed_bits = new byte[200] });
            partial.ObserveBits(0x30, 0x108, 0); var reads = 0;
            var valid = true;
            using var tools = new LovePlusLplusTimeTools(partial, () => { reads++; return Epoch; }, () => 1,
                () => { if (!valid) throw new InvalidOperationException("Retired test owner."); });
            tools.Tick(); Need(reads == 0, "Inactive tools required unknown history/RTC.");
            partial.ObserveBits(0x30, 0x1000, 0);
            Need(tools.TryEvaluateCondition(128, 0, 0, 0, out var value) && !value, "Inactive alarm required unknown stage bits.");
            var before = partial.CaptureSnapshot(); tools.TryApplyFeedback(22, 0, Epoch);
            Need(partial.ReadBits(0x34, 1) == 1 && partial.CaptureSnapshot().observed_bits.Count(x => x != 0) ==
                before.observed_bits.Count(x => x != 0) + 1, "Feedback22 invented unrelated unknown notification bits.");
            valid = false; var retired = partial.CaptureSnapshot();
            Reject(() => tools.ConfigureTimer(TimeSpan.FromSeconds(1)));
            Need(retired.payload.SequenceEqual(partial.CaptureSnapshot().payload), "Retired tool changed shared storage.");
            valid = true; tools.Dispose(); Reject(() => tools.DisableAlarm());
        }
        private sealed class RecordingNotificationBackend : ILovePlusLocalNotificationBackend
        {
            public int PermissionRequests;
            public bool ForegroundActive;
            public readonly System.Collections.Generic.Dictionary<int, (string StringId, DateTime TriggerAt, double Delay, string Title, string Body)> Active =
                new System.Collections.Generic.Dictionary<int, (string, DateTime, double, string, string)>();
            public void RequestPermission() => PermissionRequests++;
            public void SetLplusForegroundActive(bool active) => ForegroundActive = active;
            public void Schedule(int numericId, string stringId, DateTime triggerLocalTime, double delaySeconds, string title, string body) =>
                Active[numericId] = (stringId, triggerLocalTime, delaySeconds, title, body);
            public void Cancel(int numericId, string stringId) => Active.Remove(numericId);
        }
        private static void NotificationCoordinatorContracts()
        {
            var backend = new RecordingNotificationBackend();
            var coordinator = new LovePlusLplusNotificationCoordinator(backend);
            var now = new DateTime(2026, 11, 20, 22, 0, 0); // Friday
            var shared = LovePlusLplusSharedState.NativeConstructor();
            using var tools = new LovePlusLplusTimeTools(shared, () => now, () => (byte)now.DayOfWeek);

            // Holiday-only alarm set for 08:30 on Friday night -> must schedule Saturday 2026-11-21 08:30:00.
            tools.ConfigureAlarm(LovePlusLplusTimeTools.AlarmDays.Holidays, new DateTime(2026, 11, 20, 8, 30, 0));
            tools.ConfigureTimer(0, 5, 0);
            coordinator.SetLplusForegroundActive(true);
            coordinator.Sync(shared, 1, now, d => (byte)d.DayOfWeek);
            Need(backend.PermissionRequests == 1 && backend.ForegroundActive, "Notification permission/foreground flag mismatch.");
            Need(backend.Active.TryGetValue(LovePlusLplusNotificationCoordinator.AlarmNumericId, out var alarm) &&
                 alarm.TriggerAt == new DateTime(2026, 11, 21, 8, 30, 0) &&
                 alarm.Title.Contains("凛子"),
                "Holiday alarm did not skip Friday to Saturday 08:30.");
            Need(backend.Active.TryGetValue(LovePlusLplusNotificationCoordinator.TimerNumericId, out var timer) &&
                 timer.TriggerAt == now.AddMinutes(5),
                "Timer notification did not schedule exact 5-minute deadline.");

            // Stopping timer (feedback 17) and disabling alarm must cancel both OS notifications.
            tools.TryApplyFeedback(17, 0, now);
            tools.DisableAlarm();
            coordinator.SetLplusForegroundActive(false);
            coordinator.Sync(shared, 1, now, d => (byte)d.DayOfWeek);
            Need(backend.Active.Count == 0 && !backend.ForegroundActive,
                "Disabling L+ alarm and timer did not cancel OS local notifications.");
        }
        private static void Reject(Action action)
        {
            try { action(); } catch (InvalidOperationException) { checks++; return; }
            throw new InvalidOperationException("Expected original-owner/retirement rejection.");
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        private static byte[] Bytes(string value) => Enumerable.Range(0, value.Length / 2).Select(i => Convert.ToByte(value.Substring(i * 2, 2), 16)).ToArray();
        private static string Hex(byte[] value) => BitConverter.ToString(value).Replace("-", "").ToLowerInvariant();
    }
}
