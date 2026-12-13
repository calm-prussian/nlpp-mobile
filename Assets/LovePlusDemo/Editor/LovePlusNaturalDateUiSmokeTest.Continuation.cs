using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static string continuationSave, continuationSha256;
        private static bool requireAdvancedObento;
        private static uint advancedObentoExpectedMain;
        private static byte?[] advancedObentoInitialRecords;
        private static DateTime? requestedInvitationDate;
        private static int continuedPhoneRejections, continuedArrivalMinutes;
        private static bool advancedObentoGenerated, advancedObentoRecorded;
        private static bool preferPreviousRinkoHair, previousRinkoHairSelected;
        private static readonly List<object> advancedObentoCommands = new List<object>();
        private static void ReadContinuationInput()
        {
            continuationSave = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_SOURCE_SAVE");
            if (string.IsNullOrWhiteSpace(continuationSave)) continuationSave = null;
            else continuationSave = Path.GetFullPath(continuationSave);
            continuationSha256 = null;
            continuedPhoneRejections = 0;
            continuedArrivalMinutes = ReadFixtureInteger("LOVEPLUS_NATURAL_DATE_CONTINUED_ARRIVAL_MINUTES", IsExtraPhone ? 0 : -10, -10, 60);
            Require(continuedArrivalMinutes == -10 || continuationSave != null && phoneAppointment,
                "A custom arrival time requires an actual continued phone appointment.");
            preferPreviousRinkoHair = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_PREFER_PREVIOUS_RINKO_HAIR") == "1";
            previousRinkoHairSelected = false;
            Require(!preferPreviousRinkoHair || continuationSave != null && phoneAppointment && fixtureGirl == 1,
                "The previous hairstyle choice requires a continued Rinko phone route.");
            advancedObentoGenerated = advancedObentoRecorded = false;
            advancedObentoCommands.Clear();
            requireAdvancedObento = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_REQUIRE_ADVANCED_OBENTO") == "1";
            var main = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_ADVANCED_OBENTO_MAIN");
            advancedObentoExpectedMain = string.IsNullOrEmpty(main) ? 14u : uint.Parse(main, System.Globalization.CultureInfo.InvariantCulture);
            Require(advancedObentoExpectedMain >= 6 && advancedObentoExpectedMain <= 18, "Advanced obento main must be an original main6..18.");
            advancedObentoInitialRecords = null;
            var date = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_APPOINTMENT_DATE");
            requestedInvitationDate = string.IsNullOrEmpty(date) ? (DateTime?)null : DateTime.ParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Require(!requireAdvancedObento || continuationSave != null, "Advanced qualification proof requires a real continued save.");
            Require(!IsExtraPhone || continuationSave != null && fixtureGrades == null,
                "Extra-date proof requires an actual purchase save and actual available preparation grades.");
            if (continuationSave == null) return;
            Require(File.Exists(continuationSave) && phoneAppointment && fixtureDateType == 0 && fixtureCharacterType < 0 &&
                fixtureFreeTimeMenu < 12 && fixtureMedia.Length == 0 && !fixtureSeed.HasValue && !photographRoute,
                "Continued proof requires an existing save and ordinary phone entry without fixture overrides.");
        }
        private static void InitializeContinuation(LovePlusPersistentSession persistent)
        {
            Directory.CreateDirectory(Path.Combine(output, "saves"));
            var bytes = File.ReadAllBytes(continuationSave);
            using (var sha = SHA256.Create()) continuationSha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(output, "saves", persistent.SlotName + ".json"), bytes);
            var common = Path.Combine(Path.GetDirectoryName(continuationSave), "common-band-settings.json");
            if (File.Exists(common)) File.Copy(common, Path.Combine(output, "saves", Path.GetFileName(common)), true);
            Require(persistent.TryLoad() && persistent.CanSave && !persistent.HasScheduledEventCheckpoint &&
                persistent.Progression.LoverMode.GirlId == fixtureGirl && !persistent.Progression.LoverMode.Appointments.HasDate,
                "Continued save must be a completed matching-girl Home without a manufactured appointment.");
            Require(persistent.StoryMode.LoverCurrentDay.ObservedAt <= fixtureExecution,
                "Continuation may not rewind the actual source clock.");
            Require(IsExtraPhone || new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot().All(value => value >= 252),
                "Continued six-grade date needs four naturally cultivated abilities.");
            CaptureExtraTicketSource(persistent);
            advancedObentoInitialRecords = AdvancedObentoRecordShape(persistent.ScenarioState);
            Require(!requireAdvancedObento || persistent.ScenarioState.ReadU8Flag(0x040001ee + advancedObentoExpectedMain) == 0,
                "First acquisition proof must start without a prior acquisition of the requested advanced obento.");
            photographCountBefore = new LovePlusCameraWork(persistent.ScenarioState).ReadOriginalField(0x34);
            File.WriteAllText(Path.Combine(output, "continued-source.json"), CalendarSnapshot(persistent));
        }
        private static void ObserveAdvancedObento(NativeCommandContext context, ScenarioCommandResult result, LovePlusLoverDateSession session)
        {
            var id = context.Operation.function_id;
            var evaluationCommand = id == 137 || id == 138 || id == 140 || id == 804;
            if (continuationSave == null || !evaluationCommand && id != 660 && id != 884 &&
                id != 180 && id != 1068 && id != 586 && id != 838) return;
            if (phase == 4 && id == 660 && context.Arguments.Count == 0 && (result.ReturnValue >> 14 & 63) == advancedObentoExpectedMain)
                advancedObentoGenerated = true;
            if (phase == 4 && id == 884 && context.Arguments.Count == 3 && (context.RequireLastArgument() >> 14 & 63) == advancedObentoExpectedMain)
                advancedObentoRecorded = true;
            advancedObentoCommands.Add(new { id = context.Operation.function_id, phase, stage = session.Date.Stage,
                arguments = context.Arguments.ToArray(), result = result.ReturnValue, offsets = context.Operation.source_offsets,
                evaluation = evaluationCommand ? session.Evaluation.CaptureSnapshot() : null,
                feeling = session.Progression.LoverMode.Feeling, skills = session.Preparation.Power?.Skills,
                counts = Enumerable.Range(0, 13).Select(i => session.State.ReadU8Flag(0x040001f4u + (uint)i)).ToArray(),
                countRecords = AdvancedObentoRecordShape(session.State),
                snapshot = id == 660 || id == 884 ? session.State.CaptureSnapshot() : null });
        }
        private static void VerifyAdvancedObentoReturn(LovePlusPersistentSession persistent)
        {
            if (!requireAdvancedObento) return;
            Require(!preferPreviousRinkoHair || previousRinkoHairSelected,
                "The actual Rinko hairstyle choice was not exercised.");
            Require(advancedObentoGenerated && advancedObentoRecorded &&
                persistent.ScenarioState.ReadU8Flag(0x040001ee + advancedObentoExpectedMain) == 1,
                "The actual date did not generate/record its requested first advanced obento.");
            var records = AdvancedObentoRecordShape(persistent.ScenarioState);
            for (var index = 0; index < records.Length; index++)
                if ((uint)index != advancedObentoExpectedMain - 6)
                    Require(records[index] == advancedObentoInitialRecords[index],
                        "Acquiring one advanced obento changed another counter's presence or value.");
            File.WriteAllText(Path.Combine(output, "advanced-obento.json"), JsonConvert.SerializeObject(advancedObentoCommands, Formatting.Indented));
        }
        private static byte?[] AdvancedObentoRecordShape(ScenarioGameState state) => Enumerable.Range(0, 13)
            .Select(index => state.TryReadU8Flag(0x040001f4u + (uint)index, out var value) ? (byte?)value : null).ToArray();
        private static bool ContinueAfterRejectedInvitation(LovePlusPersistentSession persistent)
        {
            if (continuationSave == null || persistent.Progression.LoverMode.Appointments.HasDate) return false;
            Require(++continuedPhoneRejections <= 8, "Eight actual invitations were declined; qualification was not forced.");
            phoneNameProbe?.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
            phoneNameProbe = null; phoneTextScope = null;
            File.WriteAllText(Path.Combine(output, "declined-invitation-" + continuedPhoneRejections + ".json"), CalendarSnapshot(persistent));
            Capture("declined-invitation-" + continuedPhoneRejections);
            phase = 20;
            return true;
        }
    }
}
