#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Production MailHost lifetime checks on genuine new Home roots.
    /// Transient fields and prequeued records are explicit component inputs;
    /// they do not assert natural receipt production or unlock conditions.</summary>
    public static class SkipMailHostSmokeTest
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private const uint Clock = 0x4c4d0400;
        private static readonly DateTime Now = new DateTime(2012, 4, 9, 12, 0, 0);
        private static readonly LovePlusSkipMailEventSources.AuxiliaryOwners Auxiliary =
            new LovePlusSkipMailEventSources.AuxiliaryOwners { calendar = (day, id) => false };

        public static void RunFromCommandLine()
        {
            VerifyFreezeAndOwners();
            VerifyFirstWorkAndCadence();
            VerifyPersistenceCadence();
            VerifyActiveEvent();
            VerifyEffectiveDayBeforeWork();
            VerifyBusyAppointment();
            VerifySlotFlushAndPause();
            VerifyUnknownIsolation();
            VerifySaveFailureAndRetirement();
            Debug.Log("LOVEPLUS_SKIP_MAIL_HOST_OK freeze/cadence/05day/busy/flush/unknown/save-retry/owner-identity");
        }

        public static void RunActiveEventFromCommandLine()
        {
            VerifyActiveEvent();
            Debug.Log("LOVEPLUS_SKIP_MAIL_ACTIVE_EVENT_OK");
        }

        private static void VerifyActiveEvent()
        {
            var skip = New(1);
            Queue(skip, 1);
            Set(skip.Mail, "previousSlot", 1);
            Set(skip.Mail, "elapsed", 970000000L);
            var progression = skip.Progression;
            typeof(LovePlusProgressionState).GetMethod("BeginEvent", Hidden).Invoke(progression,
                new object[] { "skip-active-mail" });
            var received = skip.Mail.Poll(Now, false, false, Auxiliary);
            Need(received.Count == 1 && received[0].NativeMailId == 729 && skip.Mail.NeedsPersistence &&
                ReferenceEquals(progression, skip.Progression) && progression.ActiveEventId == "skip-active-mail",
                "Concurrent mail lost the running script owner or did not receive its qualified reply.");
            var rejected = false;
            try { LovePlusSaveCodec.Capture(progression, skip.State, 0, storyMode: skip.Story); }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected && progression.ActiveEventId == "skip-active-mail",
                "Mail staging made an active VM saveable or completed its event marker.");
        }

        private static LovePlusSkipSession New(int slot = 0, DateTime? clock = null)
        {
            var now = clock ?? Now;
            var skip = SkipMailReplySmokeTest.CreateSkipBaseline(0, 0, 192, now);
            SetSlot(skip, slot);
            WriteTime(skip.State, Clock + 3, now);
            Set(skip.Mail, "previousClock", (DateTime?)now);
            return skip;
        }

        private static void VerifyFreezeAndOwners()
        {
            for (var slot = 0; slot < 5; slot++)
            {
                var skip = New(slot);
                Queue(skip, 1);
                Set(skip.Mail, "previousSlot", slot);
                Set(skip.Mail, "elapsed", 970000000L);
                var state = skip.State; var progression = skip.Progression;
                var lover = progression.LoverMode; var box = progression.FriendMode.Communications;
                var pending = box.PendingMail; var weather = state.NativeWeather;
                var band = state.SharedBandSettings; var appearance = lover.Appearance;
                var fashion = lover.FashionRelationship; var callbacks = progression.FriendMode.MailCallbacks;
                var weatherBefore = JsonConvert.SerializeObject(weather);
                var bandBefore = JsonConvert.SerializeObject(band);
                var globals = state.SnapshotGlobals();
                var rng = state.CaptureRandomState();
                var received = skip.Mail.Poll(Now, true, false, Auxiliary);
                Need(received.Count == (slot > 0 && slot < 4 ? 1 : 0), "Physical freeze bypass differs at slot " + slot);
                Need(pending.Count == (slot > 0 && slot < 4 ? 0 : 1), "Frozen owner consumed the wrong queue.");
                Need(rng.SequenceEqual(state.CaptureRandomState()), "Queue receipt reran selection RNG.");
                Need(ReferenceEquals(skip.State, state) && ReferenceEquals(skip.Progression, progression) &&
                    ReferenceEquals(skip.Progression.LoverMode, lover) &&
                    ReferenceEquals(skip.Progression.FriendMode.Communications, box) &&
                    ReferenceEquals(box.PendingMail, pending) && ReferenceEquals(state.NativeWeather, weather) &&
                    ReferenceEquals(state.SharedBandSettings, band) && ReferenceEquals(lover.Appearance, appearance) &&
                    ReferenceEquals(lover.FashionRelationship, fashion) &&
                    ReferenceEquals(progression.FriendMode.MailCallbacks, callbacks),
                    "Mail pulse replaced an owner held by the active ScriptProcess.");
                Need(weatherBefore == JsonConvert.SerializeObject(weather) && bandBefore == JsonConvert.SerializeObject(band) &&
                    globals.SequenceEqual(state.SnapshotGlobals()), "Mail pulse changed weather/Band/global state.");
            }
        }

        private static void VerifyFirstWorkAndCadence()
        {
            var immediate = New();
            WriteTime(immediate.State, Clock + 3, Now.AddMinutes(-5));
            Set(immediate.Mail, "elapsed", 970000000L);
            var rng = immediate.State.CaptureRandomState();
            immediate.Mail.Poll(Now, false, false, Auxiliary);
            Need(immediate.Mail.LastPollChanged && rng.SequenceEqual(immediate.State.CaptureRandomState()),
                "The actual first prev=-1 work did not suppress event/random.");
            Need(ReadTime(immediate.State, Clock + 3) == Now, "First work did not update Mail+10.");

            var delayed = New();
            WriteTime(delayed.State, Clock + 3, Now.AddMinutes(-5));
            rng = delayed.State.CaptureRandomState();
            for (var index = 0; index < 33; index++) delayed.Mail.Poll(Now, false, false, Auxiliary);
            Need(rng.SequenceEqual(delayed.State.CaptureRandomState()) && Get<long>(delayed.Mail, "elapsed") == 990000000L,
                "Skip host did not accumulate 33 fixed 30ms updates.");
            delayed.Mail.Poll(Now, false, false, Auxiliary);
            Need(!rng.SequenceEqual(delayed.State.CaptureRandomState()) && Get<long>(delayed.Mail, "elapsed") == 20000000L,
                "A first tick early return incorrectly suppressed the later 1-second work.");
        }

        private static void VerifyPersistenceCadence()
        {
            var idle=New(1);Set(idle.Mail,"previousSlot",1);Set(idle.Mail,"elapsed",970000000L);
            idle.Mail.Poll(Now,false,false,Auxiliary);
            Need(idle.Mail.LastPollChanged && !idle.Mail.NeedsPersistence,
                "Transient observation alone forced a Skip disk save.");
            var pending=New(1);Queue(pending,99);Set(pending.Mail,"previousSlot",1);Set(pending.Mail,"elapsed",970000000L);
            pending.Mail.Poll(Now,false,false,Auxiliary);
            Need(!pending.Mail.NeedsPersistence && pending.Progression.FriendMode.Communications.PendingMail.Capture()[0].remaining_ticks==98,
                "A countdown-only pulse forced a disk save or failed to advance.");
            Set(pending.Mail,"elapsed",970000000L);
            typeof(LovePlusFriendPendingMail).GetMethod("Restore",Hidden).Invoke(pending.Progression.FriendMode.Communications.PendingMail,
                new object[]{new[]{new LovePlusFriendPendingMailSnapshot{native_mail_id=729,girl_selector=0,remaining_ticks=1}},0L,false});
            pending.Mail.Poll(Now,false,false,Auxiliary);
            Need(pending.Mail.NeedsPersistence,"An actual receipt was not marked for persistence.");
        }

        private static void VerifyEffectiveDayBeforeWork()
        {
            var beforeFive = new DateTime(2012, 4, 9, 4, 59, 0);
            var skip = New(clock: beforeFive);
            skip.State.WriteU8Flag(0x0400088e, 8);
            var rng = skip.State.CaptureRandomState();
            skip.Mail.Poll(beforeFive.AddMinutes(1), false, false, Auxiliary);
            Need(skip.State.ReadU8Flag(0x0400088e) == 7 && skip.Mail.LastPollChanged,
                "05:00 effective day was lost at the <1-second early return.");
            skip.Mail.Poll(beforeFive.AddMinutes(1), false, false, Auxiliary);
            Need(skip.State.ReadU8Flag(0x0400088e) == 7 && rng.SequenceEqual(skip.State.CaptureRandomState()),
                "The same effective day decremented twice or consumed RNG.");
            var midnight = new DateTime(2012, 4, 9, 23, 59, 0);
            skip = New(clock: midnight); skip.State.WriteU8Flag(0x0400088e, 8);
            skip.Mail.Poll(midnight.AddMinutes(1), false, false, Auxiliary);
            Need(skip.State.ReadU8Flag(0x0400088e) == 8, "Raw midnight was treated as a 70d024 day.");
        }

        private static void VerifyBusyAppointment()
        {
            var skip = New(); Queue(skip, 1);
            Set(skip.Mail, "previousSlot", 0); Set(skip.Mail, "elapsed", 970000000L);
            WriteTime(skip.State, Clock + 3, Now.AddMinutes(-10));
            InstallTravel(skip, Now, 1);
            var rng = skip.State.CaptureRandomState();
            Need(skip.Mail.Poll(Now, false, false, Auxiliary).Count == 0 &&
                skip.Progression.FriendMode.Communications.PendingMail.Count == 1 &&
                Get<long>(skip.Mail, "elapsed") == 1000000000L && ReadTime(skip.State, Clock + 3) == Now,
                "731308 busy gate consumed the queue, elapsed units or failed to stamp Mail+10.");
            Need(rng.SequenceEqual(skip.State.CaptureRandomState()), "Busy appointment consumed mail RNG.");
            InstallTravel(skip, Now.AddDays(1), 1);
            Need(skip.Mail.Poll(Now, false, false, Auxiliary).Count == 1 &&
                skip.Progression.FriendMode.Communications.PendingMail.Count == 0 &&
                Get<long>(skip.Mail, "elapsed") == 30000000L,
                "Releasing raw-date busy did not consume the retained elapsed queue before throttle.");

            skip = New(); InstallTravel(skip, Now, 1);
            var bank = LovePlusLoverDateMailRequests.FromGameState(skip.State);
            bank.SubmitIncomingInvitation(0); bank.StoreInGameState(skip.State);
            Set(skip.Mail, "previousSlot", 4); Set(skip.Mail, "cachedRequestCount", 1);
            skip.Mail.Poll(Now, false, false, Auxiliary);
            Need(LovePlusLoverDateMailRequests.FromGameState(skip.State).Count == 0 &&
                Get<int>(skip.Mail, "cachedRequestCount") == 0,
                "Day reset before busy retained the old Host+a8 request count.");
            rng = skip.State.CaptureRandomState();
            InstallTravel(skip, Now.AddDays(1), 1);
            skip.Mail.Poll(Now, false, false, Auxiliary);
            Need(!skip.Mail.LastPollChanged && rng.SequenceEqual(skip.State.CaptureRandomState()),
                "Clearing busy manufactured a request-count change after day reset.");
        }

        private static void VerifySlotFlushAndPause()
        {
            var skip = New(1); Queue(skip, 99, zeroPlaceholder: true);
            Set(skip.Mail, "previousSlot", 0);
            new LovePlusLoverMailNotificationState(skip.State).ObservePrivateFlag(15, true);
            var received = skip.Mail.Poll(Now, true, false, Auxiliary);
            var pending = skip.Progression.FriendMode.Communications.PendingMail;
            Need(received.Any(mail => mail.NativeMailId == 729) && pending.Capture().Length == 1 &&
                pending.Capture()[0].remaining_ticks == 0 && pending.Capture()[0].native_mail_id == 1,
                "Slot flush lost its zero-delay placeholder or retained the positive delay.");
            var flags = new LovePlusLoverMailNotificationState(skip.State);
            //283e14 clears14 after queue receipt. Subsequent27e744 may
            //deliver a new event mail in this same full Host pulse.
            var newEventReceipt=received.Any(mail=>mail.NativeMailId!=729);
            Need(flags.TryReadPrivateFlag(14, out var bit14) && bit14==newEventReceipt &&
                flags.TryReadPrivateFlag(15, out var bit15) && !bit15,
                "Slot flush did not clear bit14 after receipt and bit15 at slot change.");
            var saved = Fingerprint(skip); var rng = skip.State.CaptureRandomState();
            skip.Mail.Poll(Now.AddMinutes(10), false, true, Auxiliary);
            Need(saved == Fingerprint(skip) && rng.SequenceEqual(skip.State.CaptureRandomState()),
                "Save58 pause advanced the MailHost.");
            skip.Mail.SetDatePaused(true);
            Need(pending.Count == 0, "Actual DatePlay pause retained the original delayed queue.");
            saved = Fingerprint(skip);
            skip.Mail.Poll(Now.AddMinutes(10), false, false, Auxiliary);
            Need(saved == Fingerprint(skip), "DatePlay fa pause continued polling.");
        }

        private static void VerifyUnknownIsolation()
        {
            var skip = New();
            Set(skip.Mail, "previousSlot", 0); Set(skip.Mail, "elapsed", 970000000L);
            WriteTime(skip.State, Clock + 3, Now.AddMinutes(-5));
            var snapshot = skip.State.CaptureSnapshot();
            snapshot.native_values = snapshot.native_values.Where(value => value.id != 0x4c4d086e).ToArray();
            skip.State.RestoreSnapshot(snapshot);
            var before = Fingerprint(skip); var rng = skip.State.CaptureRandomState();
            try { skip.Mail.Poll(Now, false, false, Auxiliary); throw new InvalidOperationException("Unknown private owner accepted."); }
            catch (NotSupportedException) { }
            Need(before == Fingerprint(skip) && rng.SequenceEqual(skip.State.CaptureRandomState()),
                "Unknown owner partly published flags/queue/Feeling/RNG.");
        }

        private static void VerifySaveFailureAndRetirement()
        {
            var folder = Path.Combine(Path.GetTempPath(), "skip-mail-host-" + Guid.NewGuid().ToString("N"));
            try
            {
                var source = New();
                var document = LovePlusSaveCodec.Capture(source.Progression, source.State, 0, storyMode: source.Story);
                foreach (var value in document.scenario_state.native_values)
                    if (value.id == 0x534b4950) value.value = 0;
                var store = new LovePlusJsonSaveStore(folder); store.Save("autosave", document);
                var parent = new LovePlusPersistentSession(store, localNowProvider: () => Now);
                Need(parent.TryLoad(), "Mail lifecycle baseline failed to reload.");
                var baseline = parent.Save();
                var skip = new LovePlusSkipSession(baseline, Now,
                    new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources()), () => Now);
                Queue(skip, 1); Set(skip.Mail, "elapsed", 970000000L);
                skip.Mail.Poll(Now, false, false, Auxiliary);
                var host = skip.Mail; var state = skip.State; var progression = skip.Progression;
                var ram = Fingerprint(skip); var disk = File.ReadAllText(Path.Combine(folder, "autosave.json"));
                parent.BeginEvent("lover-skip");
                Directory.CreateDirectory(Path.Combine(folder, "autosave.tmp"));
                try { parent.SaveSkipBoundary(skip, baseline); throw new InvalidOperationException("Blocked mail save accepted."); }
                catch (IOException) { }
                Need(ReferenceEquals(skip.Mail, host) && ReferenceEquals(skip.State, state) &&
                    ReferenceEquals(skip.Progression, progression) && ram == Fingerprint(skip) &&
                    File.ReadAllText(Path.Combine(folder, "autosave.json")) == disk,
                    "Failed save retired the live MailHost or lost its frozen committed mail.");
                Directory.Delete(Path.Combine(folder, "autosave.tmp"));
                parent.SaveSkipBoundary(skip, baseline);
                Need(ReferenceEquals(skip.Mail, host) && skip.State.ReadNativeValue(0x534b4950) == 1,
                    "Saving an active Skip host retired it or changed its mode.");
                host.Retire(); ram = Fingerprint(skip);
                host.Poll(Now.AddDays(1), false, false, Auxiliary);
                Need(ram == Fingerprint(skip), "A retired MailHost published a later callback.");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        private static void Queue(LovePlusSkipSession skip, int delay, bool zeroPlaceholder = false)
        {
            var entries = new[] { new LovePlusFriendPendingMailSnapshot
                { native_mail_id = 729, girl_selector = 0, remaining_ticks = delay, parent_sequence = 123 } };
            if (zeroPlaceholder) entries = new[] { new LovePlusFriendPendingMailSnapshot
                { native_mail_id = 1, girl_selector = 0, remaining_ticks = 0 }, entries[0] };
            typeof(LovePlusFriendPendingMail).GetMethod("Restore", Hidden).Invoke(
                skip.Progression.FriendMode.Communications.PendingMail, new object[] { entries, 0L, false });
        }
        private static void InstallTravel(LovePlusSkipSession skip, DateTime date, byte status)
        {
            var snapshot = skip.Appointments.CaptureSnapshot();
            snapshot.records[3].date = date.ToString("O"); snapshot.records[3].status = status;
            snapshot.records[3].native_empty_date_known = false;
            var restored = typeof(LovePlusLoverAppointmentState).GetMethod("Restore", BindingFlags.Static | BindingFlags.NonPublic,
                null, new[] { typeof(LovePlusLoverAppointmentSnapshot), typeof(bool) }, null)
                .Invoke(null, new object[] { snapshot, true });
            typeof(LovePlusSkipSession).GetProperty("Appointments").SetValue(skip, restored);
        }
        private static void SetSlot(LovePlusSkipSession skip, int slot)
        {
            var snapshot = skip.Plan.Capture(); snapshot.current_slot = (byte)slot;
            typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom", Hidden).Invoke(skip.Plan, new object[] { snapshot });
        }
        private static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Hidden).SetValue(owner, value);
        private static T Get<T>(object owner, string field) => (T)owner.GetType().GetField(field, Hidden).GetValue(owner);
        private static void WriteTime(ScenarioGameState state, uint key, DateTime clock)
        { state.WriteNativeValue(key, (uint)clock.Ticks); state.WriteNativeValue(key + 1, (uint)((ulong)clock.Ticks >> 32)); }
        private static DateTime ReadTime(ScenarioGameState state, uint key) =>
            new DateTime((long)(state.ReadNativeValue(key) | (ulong)state.ReadNativeValue(key + 1) << 32));
        private static string Fingerprint(LovePlusSkipSession skip) =>
            JsonConvert.SerializeObject(skip.State.CaptureSnapshot()) + JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(skip.Progression,skip.State,0,storyMode:skip.Story).progression);
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
