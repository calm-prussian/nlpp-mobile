using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverMailCompatibilityHarness
{
    private const uint Received = 0x4c4d0800, Private = 0x4c4d0408, PrivateKnown = Received + 110;
    private const uint Bank = 0x4c4d0000, Delivery = 0x4c4d0400, Visits = 0x4c4d0080, Replies = 0x4c4d0100;
    private static readonly DateTime Now = new DateTime(2012, 4, 9, 8, 0, 0);
    private static int checks;
    private static LovePlusFriendMailNativeCatalog catalog;
    private static int[] Ids => Enumerable.Range(1, 1832).Where(id => LovePlusLoverMailNotificationState.TryResolveGlobalBit(id, out _)).ToArray();

    public static void Run(string root, bool native)
    {
        var output = AppDomain.CurrentDomain.BaseDirectory;
        catalog = LovePlusFriendMailNativeCatalog.Parse(File.ReadAllBytes(Path.Combine(output, "condition.mlp")),
            File.ReadAllBytes(Path.Combine(output, "sendinfo.mlp")));
        typeof(LovePlusMailRingtoneState).GetField("contract", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null,
            JsonConvert.DeserializeObject<LovePlusMailRingtoneState.Contract>(File.ReadAllText(Path.Combine(output, "ringtones.json"))));
        if (native) { VerifyNative(root); VerifyResultReceipts(root); VerifyReplies(root); }
        else { VerifyBits(); VerifyComposeBits(); VerifyInitialization(); VerifyRequestsAndPolling(); VerifyReplyIdentity(); }
        Console.WriteLine("MAIL_" + (native ? "NATIVE" : "PARTIAL") + " checks=" + checks);
    }

    private static ScenarioGameState Fresh()
    { var state = new ScenarioGameState(); LovePlusLoverDateMailRequests.InitializeNewSave(state); LovePlusLoverResultMailDelivery.InitializeNewSave(state); return state; }
    private static void VerifyBits()
    {
        foreach (var id in Ids)
        {
            LovePlusLoverMailNotificationState.TryResolveGlobalBit(id, out var bit);
            var valueKey = Received + 1 + (uint)(bit / 32); var knownKey = Received + 53 + (uint)(bit / 32); var mask = 1u << (bit % 32);
            var state = Without(Fresh(), valueKey); var flags = new LovePlusLoverMailNotificationState(state); var before = Snapshot(state);
            Need(!flags.TryReadReceived(id, out var received) && !received && before == Snapshot(state), "Missing received word became a known negative.");
            flags.ObserveReceived(id, true); state = RoundTrip(state); flags = new LovePlusLoverMailNotificationState(state);
            Need(flags.TryReadReceived(id, out received) && received && state.ReadNativeValue(knownKey) == mask,
                "Receipt promoted unobserved sibling bits to known zeros.");
            state = new ScenarioGameState(); state.WriteNativeValue(valueKey, 0xaaaaaaaa); flags = new LovePlusLoverMailNotificationState(state);
            flags.ObserveReceived(id, false);
            Need(state.ReadNativeValue(valueKey) == (0xaaaaaaaau & ~mask) && state.ReadNativeValue(knownKey) == mask,
                "Receipt erased an unmarked raw word or promoted its other bits.");
        }
        for (var bit = 6; bit < 63; bit++)
        {
            var word = (uint)(bit / 32); var mask = 1u << (bit % 32);
            var state = Without(Fresh(), Private + word); var flags = new LovePlusLoverMailNotificationState(state); var before = Snapshot(state);
            Need(!flags.TryReadPrivateFlag(bit, out var enabled) && !enabled && before == Snapshot(state), "Missing private word became known false.");
            flags.ObservePrivateFlag(bit, false);
            Need(flags.TryReadPrivateFlag(bit, out enabled) && !enabled && state.ReadNativeValue(PrivateKnown + word) == mask,
                "Private observation invented sibling history.");
        }
        var partial = Without(Fresh(), Private + 1); var owner = new LovePlusLoverMailNotificationState(partial);
        owner.ClearAfterSuccessfulInvitation();
        Need(owner.TryReadPrivateFlag(61, out var cleared) && !cleared && !owner.TryReadPrivateFlag(60, out _), "Invitation cleanup invented preserved bit60.");
    }

    private static void VerifyComposeBits()
    {
        var data = LovePlusMailRingtoneState.Catalog;
        for (var id = 1; id < data.globalBits.Length; id++)
        foreach (var girl in data.globalBits[id] < 0 ? new[] { 0, 1, 2 } : new[] { 0 })
        {
            var local = Array.IndexOf(data.perGirlIds, id);
            var bit = data.globalBits[id] >= 0 ? data.globalBits[id] : local;
            var value = data.globalBits[id] >= 0 ? Received + 1 + (uint)(bit / 32) : 0x4c4d0c00u + (uint)(girl * 6 + bit / 32);
            var known = data.globalBits[id] >= 0 ? Received + 53 + (uint)(bit / 32) : value + 18;
            var mask = 1u << (bit % 32);
            var state = new ScenarioGameState(); state.WriteNativeValue(known, uint.MaxValue);
            new LovePlusLoverMailNotificationState(state).ObserveComposeReceived(id, girl);
            Need(state.ReadNativeValue(value) == mask && state.ReadNativeValue(known) == mask,
                "Compose receipt promoted missing global/per-girl word: " + id + "/" + girl);
        }
    }

    private static void VerifyInitialization()
    {
        var keys = new[] { Received, Private, Private + 1, PrivateKnown, PrivateKnown + 1 }
            .Concat(Enumerable.Range(1, 104).Select(i => Received + (uint)i));
        foreach (var key in keys)
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state);
            Reject(() => new LovePlusLoverMailNotificationState(state).InitializeNewSave());
            Need(Snapshot(state) == before, "Notification initialization erased a residual field.");
            Reject(() => LovePlusLoverResultMailDelivery.InitializeNewSave(state));
            Need(Snapshot(state) == before, "Mail parent wrote clocks before detecting a partial notification owner.");
        }
        foreach (var key in Enumerable.Range(0, 6).Select(i => Delivery + (uint)i).Concat(new[] { Visits, Visits + 1 }))
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state);
            if (key >= Visits && key <= Visits + 1) Reject(() => new LovePlusLoverMailDateEffects(state).InitializeNewSave());
            else Reject(() => LovePlusLoverResultMailDelivery.InitializeNewSave(state));
            Need(Snapshot(state) == before, "Mail initializer erased a zero-valued residual.");
        }
    }

    private static void VerifyRequestsAndPolling()
    {
        for (uint offset = 0; offset < 7; offset++)
        {
            var state = Fresh();
            // Explicit serialized-capacity fixture, not a claim that these
            // simultaneous request kinds were naturally queued by a producer.
            new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
            { category = 3, requests = Enumerable.Range(0, 4).Select(i => new LovePlusLoverDateMailRequests.Request { girl = (byte)(i % 3), kind = (byte)(5 + i) }).ToArray() }).StoreInGameState(state);
            state = Without(state, Bank + offset); var before = Snapshot(state);
            Need(LovePlusLoverDateMailRequests.FromGameState(state) == null && Snapshot(state) == before, "Partial request bank became an empty or zero-filled queue.");
            state = new ScenarioGameState(); state.WriteNativeValue(Bank + offset, 0); before = Snapshot(state);
            Reject(() => LovePlusLoverDateMailRequests.InitializeNewSave(state));
            Need(Snapshot(state) == before, "Queue constructor erased residual fields.");
        }
        var unused = Without(Fresh(), Bank + 6);
        Need(LovePlusLoverDateMailRequests.FromGameState(unused)?.Count == 0, "Empty queue required an unused tail slot.");
        foreach (var key in Enumerable.Range(0, 6).Select(i => Delivery + (uint)i).Concat(new[] { Bank + 1, Bank + 2, Bank + 3 }))
        {
            var p = Create(0, 0, 240); var state = Fresh(); var bank = LovePlusLoverDateMailRequests.FromGameState(state);
            bank.Submit(5, 0); bank.StoreInGameState(state); state = Without(state, key);
            var delivery = new LovePlusLoverResultMailDelivery(state, p, catalog); var before = Fingerprint(state, p);
            Need(!delivery.IsAvailable && delivery.Poll(Now, false, false).Count == 0 && Fingerprint(state, p) == before,
                "Partial poll clock/queue consumed mail, clocks or RNG.");
        }
        foreach (var missingPending in new[] { true, false })
        {
            var p = Create(0, 0, 240); var state = Fresh();
            var delivery = new LovePlusLoverResultMailDelivery(state, p, catalog); delivery.Poll(Now, false, false);
            p.FriendMode.Communications.PendingMail.EnqueueRealTime(567, 0, 4, state);
            if (missingPending) state = Without(state, Private);
            else
            {
                new LovePlusLoverMailNotificationState(state).ObservePrivateFlag(10, true);
                delivery.ObserveMeetingHour(9); state = Without(state, 0x4c4d0a01);
            }
            delivery = new LovePlusLoverResultMailDelivery(state, p, catalog); var before = Fingerprint(state, p);
            Reject(() => delivery.Poll(Now.AddHours(2), false, false));
            Need(Fingerprint(state, p) == before, "Expiry discovered unknown inputs after advancing real delayed mail.");
        }
        var idle = Fresh(); idle.WriteNativeValue(0x4c4d0a00, 1);
        var quiet = new LovePlusLoverResultMailDelivery(idle, Create(0, 0, 240), catalog); var frozen = Snapshot(idle);
        Need(!quiet.TryReadMeetingHour(out _) && quiet.ExpireMeeting(Now, true, false, false).SelectedId == 0 && Snapshot(idle) == frozen,
            "Known nonpending expiry required or invented its unused hour.");
        quiet.ObserveMeetingHour(0); Need(quiet.TryReadMeetingHour(out var zero) && zero == 0, "Saved zero hour became unknown.");
    }

    private static void VerifyReplyIdentity()
    {
        var visits = new LovePlusLoverDateLocationVisits.Snapshot { roots = new short[] { 101, 102, 103, -1 } };
        var state = new ScenarioGameState(); state.WriteNativeValue(Visits, 1); var effects = new LovePlusLoverMailDateEffects(state); var before = Snapshot(state);
        Need(!effects.TryReadSpecialVisitCount(out _) && !effects.RecordDateVisits(visits) && Snapshot(state) == before,
            "Missing mail visit count became zero or was incremented.");
        effects.ObserveSpecialVisitCount(254); Need(effects.RecordDateVisits(visits) && effects.TryReadSpecialVisitCount(out var count) && count == 255, "Real visit count no longer saturates.");
        for (uint missing = 0; missing < 4; missing++)
        {
            var p = Create(0, 0, 240); state = Fresh(); var mail = p.FriendMode.Communications.TryReceiveNative(0, 545, 1, 0);
            effects = new LovePlusLoverMailDateEffects(state); effects.ObserveDateReplyEnabled(mail, true);
            state = Without(state, Replies + (uint)mail.NativeSlotIndex * 4 + missing); effects = new LovePlusLoverMailDateEffects(state); before = Snapshot(state);
            Need(!effects.TryReadDateReplyEnabled(mail, out var enabled) && !enabled && before == Snapshot(state), "Missing reply identity became a known current record.");
            var tx = new LovePlusLoverMeetingMailReplyTransaction(LovePlusSaveCodec.Capture(p, state, 0), catalog); var frozen = Fingerprint(tx.State, tx.Progression);
            Reject(() => tx.Send(mail.Id, 189, Now, false, false));
            Need(Fingerprint(tx.State, tx.Progression) == frozen && !tx.IsCompleted, "Unknown reply identity caused a partial send.");
            effects.ObserveDateReplyEnabled(mail, true); Need(effects.TryReadDateReplyEnabled(mail, out enabled) && enabled, "Real reply observation did not restore its exact identity.");
        }
    }

    private static void VerifyNative(string root)
    {
        var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_mail_notification_native.json")));
        foreach (var id in Ids)
        { LovePlusLoverMailNotificationState.TryResolveGlobalBit(id, out var bit); Need((int)proof["mapping"][id][0] == -1 && (int)proof["mapping"][id][1] == bit, "Original mapping differs."); }
        foreach (var row in proof["rows"].Where(row => (int)row["alternate"] == 0))
        {
            var state = Fresh(); var flags = new LovePlusLoverMailNotificationState(state);
            foreach (var id in Ids) flags.ObserveReceived(id, true);
            for (var bit = 6; bit < 63; bit++) flags.ObservePrivateFlag(bit, true);
            flags.ClearAfterSuccessfulInvitation(); var changed = row["changes"].ToDictionary(v => (int)v[0], v => (byte)v[1]);
            foreach (var id in Ids)
            {
                LovePlusLoverMailNotificationState.TryResolveGlobalBit(id, out var bit);
                var expected = changed.TryGetValue(0x4028 + bit / 8, out var b) ? b : (byte)255;
                Need(flags.TryReadReceived(id, out var actual) && actual == ((expected & 1 << (bit % 8)) != 0), "Original281aa0 receipt cleanup differs.");
            }
            for (var bit = 6; bit < 63; bit++) Need(flags.TryReadPrivateFlag(bit, out var value) && value == (((uint)row["flags"][bit / 32] & 1u << (bit % 32)) != 0), "Original281aa0 private cleanup differs.");
        }
        var cancellation = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_cancellation_native.json")));
        foreach (var row in cancellation["visits"])
        {
            var state = new ScenarioGameState(); var effects = new LovePlusLoverMailDateEffects(state); effects.ObserveSpecialVisitCount((byte)row["before"]);
            Need(effects.RecordDateVisits(new LovePlusLoverDateLocationVisits.Snapshot { roots = row["roots"].Values<short>().ToArray() }) &&
                effects.TryReadSpecialVisitCount(out var value) && value == (byte)row["after"], "Original3b09d4 visit result differs.");
        }
        var rows = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_mail_native.json")))["rows"];
        var index = 0;
        foreach (var row in rows)
        {
            // Original produced bank shapes, including retained unusual kinds;
            // this checks saved representation, not a second priority algorithm.
            var requests = row["after"]["requests"].Select(pair => new LovePlusLoverDateMailRequests.Request
                { girl = (byte)pair[0], kind = (byte)pair[1] }).ToArray();
            var state = new ScenarioGameState(); new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                { category = (byte)row["after"]["category"], requests = requests }).StoreInGameState(state);
            state = index++ % 100 == 0 ? RoundTrip(state) : ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            var restored = LovePlusLoverDateMailRequests.FromGameState(state);
            Need(restored != null && restored.Category == (byte)row["after"]["category"] &&
                restored.CaptureSnapshot().requests.Select(r => r.girl | r.kind << 8).SequenceEqual(requests.Select(r => r.girl | r.kind << 8)),
                "Original request bank shape changed on save/restore.");
        }
        Console.WriteLine("MAIL_REQUEST_NATIVE shapes=" + index);
    }

    private static void VerifyResultReceipts(string root)
    {
        var cases = 0;
        foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_result_mail_native.json")))["rows"])
        {
            if ((bool)row["full"]) continue;
            var p = Create((int)row["girl"], (int)row["character"], (int)row["feeling"]); p.LoverMode.AddFriendshipDelta((int)row["friendship"]);
            var state = Seed((uint)row["seed"]); var now = new DateTime(2012, 4, (int)row["day"], (int)row["hour"], (int)row["minute"], 0);
            var result = new LovePlusLoverResultMailDelivery(state, p, catalog).AttemptRequest(new LovePlusLoverDateMailRequests.Request
                { girl = (byte)row["girl"], kind = (byte)row["kind"] }, now, now.DayOfWeek == DayOfWeek.Sunday, false);
            Need(result.SelectedId == (int)row["selected"] && (result.Received != null) == ((int)row["received"] != 0) &&
                state.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()) && p.LoverMode.Feeling == (int)row["after_feeling"], "Original result receipt/RNG/feeling differs.");
            if (result.Received != null) Need(new LovePlusLoverMailDateEffects(RoundTrip(state)).TryReadDateReplyEnabled(result.Received, out var enabled) && enabled, "Receipt reply identity did not persist.");
            cases++;
        }
        Console.WriteLine("MAIL_RESULT_NATIVE cases=" + cases);
    }

    private static void VerifyReplies(string root)
    {
        foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_meeting_reply_native.json")))["sends"])
        {
            var girl = (int)row["girl"]; var p = Create(girl, 0, 240); var state = Seed(1);
            new LovePlusLoverStatisticsState(state).InitializeNewSave(); LovePlusLoverDateMailRequests.InitializeNewSave(state); LovePlusLoverResultMailDelivery.InitializeNewSave(state);
            new LovePlusLoverResultMailDelivery(state, p, catalog).Poll(Now, false, false);
            var mail = p.FriendMode.Communications.TryReceiveNative(girl, 545, 1, 0); new LovePlusLoverMailDateEffects(state).ObserveDateReplyEnabled(mail, true);
            var baseline = Fingerprint(state, p); var tx = new LovePlusLoverMeetingMailReplyTransaction(LovePlusSaveCodec.Capture(p, state, 0), catalog);
            tx.Send(mail.Id, (int)row["reply"], Now, false, false);
            var callbacks = tx.Progression.FriendMode.MailCallbacks;
            Need(tx.IsCompleted && Fingerprint(state, p) == baseline &&
                new[] { callbacks.Value10, callbacks.Previous10.Value, callbacks.Value1C, callbacks.Previous1C.Value }.SequenceEqual(row["callbacks"].Values<int>()), "Original reply transaction/callback differs.");
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(tx.Progression, tx.State, 0))));
            var delay = loaded.Progression.FriendMode.Communications.PendingMail.Capture()[0].remaining_ticks;
            var delivery = new LovePlusLoverResultMailDelivery(loaded.ScenarioState, loaded.Progression, catalog);
            Need(delivery.Poll(Now.AddSeconds(delay - 1), false, false).Count == 0 && !delivery.LastPollChangedDelivery, "Confirmation arrived early.");
            var arrived = delivery.Poll(Now.AddSeconds(delay), false, false);
            Need(arrived.Count == 1 && arrived[0].NativeMailId == tx.ConfirmationId && arrived[0].ParentSequence == tx.Outgoing.NativeSequence,
                "Saved reply lost its actual delayed confirmation.");
            Need(delivery.Poll(Now.AddSeconds(delay + 1), false, false).Count == 0, "Confirmation was duplicated.");
        }
        Console.WriteLine("MAIL_REPLY_TRANSACTION cases=6");
    }

    private static LovePlusProgressionState Create(int girl, int character, int feeling)
    {
        var p = new LovePlusProgressionState(); p.Relationship((uint)girl).SetCharacterType(character);
        p.LoverMode.CompleteConfession(girl, p.Relationship((uint)girl), new LovePlusOriginalCalendarDate(2012, 4, 8, LovePlusOriginalCalendarDateSeed.Id));
        p.LoverMode.ApplyClockFeeling(feeling); return p;
    }
    private static ScenarioGameState Seed(uint seed)
    { var state = new ScenarioGameState(); var snapshot = state.CaptureSnapshot(); snapshot.random_state_words = new uint[] { 123456789, 362436069, 521288629, seed }; state.RestoreSnapshot(snapshot); return state; }
    private static ScenarioGameState Without(ScenarioGameState state, uint key)
    { var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(v => v.id != key).ToArray(); return ScenarioGameState.FromSnapshot(snapshot); }
    private static ScenarioGameState RoundTrip(ScenarioGameState state) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0, DateTimeOffset.UnixEpoch)))).ScenarioState;
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static string Fingerprint(ScenarioGameState state, LovePlusProgressionState p) => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(p, state, 0, DateTimeOffset.UnixEpoch));
    private static void Reject(Action action)
    { var rejected = false; try { action(); } catch (InvalidOperationException) { rejected = true; } catch (NotSupportedException) { rejected = true; } Need(rejected, "Incomplete mail state was accepted."); }
    private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
}
