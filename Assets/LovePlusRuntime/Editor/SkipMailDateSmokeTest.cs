using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original non-picker mail destinations enter the shared ordinary
    /// DatePlay preparation. CPU fields compare with actual ARM; p900 uses a
    /// genuine Home/Skip owner and headless presentation acknowledgements.</summary>
    public static class SkipMailDateSmokeTest
    {
        private static readonly int[] MailSpots = { 11, 12, 501, 505 };
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo RestorePlan = typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom", Hidden);
        private static readonly MethodInfo RestoreAppointments = typeof(LovePlusLoverAppointmentState).GetMethod("Restore",
            BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(LovePlusLoverAppointmentSnapshot), typeof(bool) }, null);
        private static readonly FieldInfo Biorhythm = typeof(LovePlusLoverDatePreparation).GetField("biorhythm", Hidden);

        public static void RunFromCommandLine() => RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));

        public static void RunAll(string root)
        {
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_mail_date_native.json")));
            Need((string)fixture["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" &&
                (string)fixture["schema"] == "loveplus-skip-mail-date-native-v1", "Mail Date ARM fixture changed its source contract.");
            Need(LovePlusLoverAppointmentCatalog.OriginalMapEntries.Length == 112 &&
                LovePlusLoverAppointmentCatalog.Entries.Length == 29 &&
                LovePlusLoverAppointmentCatalog.SuggestionEntries.Length == 29,
                "Original root-map table and picker/suggestion input domains were conflated.");
            foreach (var row in fixture["maps"])
            {
                var map = LovePlusLoverAppointmentCatalog.FindOriginalMap((int)row["spot"]);
                Need(map.Background == (int)row["background"] && map.Cost == (int)row["cost"] &&
                    map.AbilityAxis == (int)row["axis"], "Original MapParam root row differs: " + row["spot"]);
                var congestion = row["congestion"].Values<int>().ToArray();
                for (var month = 1; month <= 12; month++)
                    for (var hour = 0; hour < 24; hour++)
                        Need(LovePlusLoverDateEnvironment.CongestionFor(map.Spot, month, hour) == congestion[(month - 1) * 24 + hour],
                            "Original Date congestion differs: " + map.Spot + "/" + month + "/" + hour);
            }
            foreach (var spot in MailSpots)
            {
                var rejected = false;
                try { LovePlusLoverAppointmentCatalog.Find(spot); }
                catch (ArgumentOutOfRangeException) { rejected = true; }
                Need(rejected, "Mail-only Date destination leaked into the ordinary picker: " + spot);
            }
            var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
            var confession = new DateTime(2012, 4, 9);
            var calendar = new LovePlusLoverCalendar(profile, confession, 0);
            var powers = 0;
            foreach (var row in fixture["power"])
            {
                var selected = row["selected"].Values<int>().ToArray();
                var rhythm = row["rhythm"].Values<int>().ToArray();
                var clock = row["clock"].Values<int>().ToArray();
                var execution = new DateTime(clock[0], clock[1], clock[2], clock[4], clock[5], clock[6], clock[7]);
                var scheduled = row["scheduled"].Values<int>().ToArray();
                var entry = LovePlusLoverDateEntryContext.FromArchive((int)row["date_type"], (short)row["spot"],
                    execution, (byte)scheduled[0], (byte)scheduled[1]);
                var state = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
                var place = LovePlusLoverAppointmentCatalog.FindOriginalMap(entry.MainMap);
                var required = place.RequiredGradeWithoutReputation(entry.RequirementClock,
                    _ => throw new InvalidOperationException("Mail destination without an axis read Calendar."), false);
                var requirements = Enumerable.Range(0, 4).Select(axis => axis == place.AbilityAxisAt(entry.RequirementClock) ? required : -1);
                Need(requirements.SequenceEqual(row["requirements"].Values<int>()), "Mail Date requirement axes differ: " + row);
                LovePlusLoverDatePreparation preparation;
                if ((int)row["version"] >= 16)
                {
                    preparation = LovePlusLoverDatePreparation.CreateOrdinary(state, new LovePlusLoverItemInventory(),
                        profile, confession, entry, calendar);
                    //The fixture supplies the already-computed native four-word
                    //biorhythm owner. No production override API is introduced.
                    Array.Copy(rhythm, (int[])Biorhythm.GetValue(preparation), 4);
                }
                else
                    preparation = new LovePlusLoverDatePreparation(state, new LovePlusLoverItemInventory(),
                        entry.DateType, rhythm, _ => place.AbilityAxisAt(entry.RequirementClock) < 0, true);
                preparation.SelectAbility(selected);
                Need(preparation.Power.Effects == (uint)row["effects"] &&
                    preparation.Power.Skills.SequenceEqual(row["skills"].Values<int>()), "Mail Date selected effects/skills differ: " + row);
                if ((int)row["version"] >= 16)
                    Need(preparation.ScriptState.MainMap == (int)row["main_map"], "Mail Date preparation replaced its main map.");
                powers++;
            }
            foreach (var row in fixture["entry"])
            {
                var date = new LovePlusLoverDateScriptState();
                date.InitializeEntryLocationAndHunger((int)row["spot"],
                    new DateTime(2026, 10, 25, (int)row["hour"], (int)row["minute"], 22, 123));
                var actual = date.CaptureSnapshot();
                Need(actual.main_map == (int)row["main_map"] && actual.hunger == (int)row["hunger"], "Mail Date map/hunger entry differs.");
            }
            VerifyAdmission(root, fixture);
            var scripts = RunPreparations(root);
            Need(powers == 768, "Mail Date power matrix lost rows.");
            Debug.Log("LOVEPLUS_SKIP_MAIL_DATE_OK maps=112 picker=29 admission=768 entry=96 power=" + powers +
                " p900=" + scripts + " mail-destinations11,12,501,505 retained; CPU/headless preparation only");
        }

        private static void VerifyAdmission(string root, JObject fixture)
        {
            var now = new DateTime(2012, 4, 15, 8, 0, 0);
            var source = SkipMailReplySmokeTest.CreateSkipBaseline(0, 0, 128, now);
            var baseline = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(source.Progression, source.State, 0, storyMode: source.Story));
            var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            foreach (var row in fixture["admission"])
            {
                var skip = new LovePlusSkipSession(JsonConvert.DeserializeObject<LovePlusSaveDocument>(baseline), now, resolver, () => now);
                InstallDraft(skip, (int)row["spot"], new DateTime(2026, 10, 25, (int)row["hour"], 37, 22, 123),
                    (byte)row["weekday"], (byte)row["status"], (byte)row["flags"], 0);
                var expected = row["reserved"].Select(value => (int)value["slot"]).ToArray();
                var actual = Enumerable.Range(0, 4).Where(skip.IsDateSlotLocked).ToArray();
                Need(actual.SequenceEqual(expected), "Mail Date reserved-slot gate differs: " + row);
                if (expected.Length == 0) continue;
                var plan = skip.Plan.Capture(); plan.current_slot = (byte)expected[0]; RestorePlan.Invoke(skip.Plan, new object[] { plan });
                var entry = skip.CaptureDateEntry(); var context = row["context"];
                Need(entry.IsSkip && entry.MainMap == (int)context["main_map"] && entry.DateType == (int)context["date_type"] &&
                    entry.ScheduledAt.Hour == (int)context["scheduled"][0] && entry.ScheduledAt.Minute == (int)context["scheduled"][1] &&
                    entry.SkipWeekday == (byte)context["clock"][3], "Original Skip Date context copy differs: " + row);
            }
        }

        private static int RunPreparations(string root)
        {
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "resource/runtime-content/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var backgrounds = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,
                "resource/animations/runtime/unity_backgrounds_v1.json")));
            var count = 0;
            foreach (var spot in MailSpots)
                foreach (var type in new[] { 0, 1, 2 })
                    foreach (var gift in type == 0 ? new[] { false, true } : new[] { false })
                    {
                        var now = new DateTime(2012, 4, 15, type == 1 ? 15 : 12, 0, 0);
                        var skip = SkipMailReplySmokeTest.CreateSkipBaseline(0, 0, 192, now);
                        //The helper constructs Lover/Home, not a played Profile
                        //coda. Supply its explicit original writer as fixture input.
                        typeof(LovePlusProgressionState).GetMethod("RecordProfileConfessionDate",Hidden)
                            .Invoke(skip.Progression,new object[]{0u,now});
                        var slot = type == 1 ? 2 : 1;
                        InstallDraft(skip, spot, now, type == 0 ? (byte)0 : (byte)1, 1, type == 0 ? (byte)0 : (byte)1, slot);
                        if (gift) skip.Progression.LoverMode.Inventory.RecordPurchase(4, now.Year, now.Month, now.Day);
                        var abilities = new LovePlusPlayerAbilityState(skip.State);
                        for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
                        using (var date = skip.BeginReservedDate(database, (_, __) => false))
                        using (var freeTime = new LovePlusLoverFreeTimeSession((_, __) => { }, _ => { }))
                        {
                            Need(skip.Appointments.DraftKind == 2 && date.Entry.DateType == type &&
                                date.Entry.MainMap == spot && date.Date.MainMap == spot, "Skip draft was not retained through ordinary DatePlay entry.");
                            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, date.ResolveNextToken());
                            var sink = new LoverDateMeetingSmokeTest.Presentation();
                            var background = new LoverDateMeetingSmokeTest.ResolvedBackground(backgrounds, now.Month, now.Hour, date.Progression);
                            var commands = LovePlusNativeCommands.CreateDefault(sink, background: background, sceneDataCatalog: route.Presentations);
                            commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Mail Date preparation fallback: " + fallback.FunctionId);
                            var runtime = new ScenarioRuntime(date.State, commands,
                                new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
                            var selected = 0; var gifts = 0;
                            date.BindStage(commands, runtime, id =>
                            {
                                if (id == 135) { date.Preparation.SelectAbility(new[] { 0, 2, 4, 6 }); selected++; }
                                else if (id == 968) { date.Preparation.SelectGift(4); gifts++; }
                                else throw new InvalidOperationException("Unexpected p900 selector: " + id);
                                return ScenarioCommandResult.Completed();
                            }, _ => throw new InvalidOperationException("p900 unexpectedly requested a rainy map."), _ => { }, freeTime,
                                currentDay: skip.Story.LoverCurrentDay);
                            LoverDateMeetingSmokeTest.Run(runtime, runtime.Start(route.ScenarioObject, 0), false, sink);
                            Need(selected == 1 && gifts == (gift ? 1 : 0) && date.Preparation.PresentToTake == (gift ? 4 : 513),
                                "Actual p900 ability/gift preparation differs for mail destination " + spot + " type=" + type);
                            date.CompleteStage(runtime);
                            Need(date.CompletedStages == 1 && date.Date.MainMap == spot && date.Date.Stage == (type == 1 ? 31u : 2u),
                                "Actual p900 END lost the original main map or next stage.");
                        }
                        count++;
                    }
            Need(count == 16, "Mail Date p900 matrix lost cases.");
            return count;
        }

        private static void InstallDraft(LovePlusSkipSession skip, int spot, DateTime date,
            byte weekday, byte status, byte flags, int slot)
        {
            var appointment = skip.Appointments.CaptureSnapshot();
            appointment.draft = new LovePlusLoverAppointmentRecordSnapshot
            { date = date.ToString("O", CultureInfo.InvariantCulture), spot = spot, status = status, flags = flags, native_empty_date_known = false };
            appointment.draft_kind = 2; appointment.draft_committed = status >= 1 && status <= 3;
            typeof(LovePlusSkipSession).GetProperty("Appointments").SetValue(skip,
                RestoreAppointments.Invoke(null, new object[] { appointment, true }));
            var plan = skip.Plan.Capture(); plan.weekday = weekday; plan.current_slot = (byte)slot;
            //The category directory follows the simulated weekday, so install
            //legal current actions before restoring that explicit fixture plan.
            for (var index = 0; index < 4; index++) plan.current[index].category = LovePlusSkipPlanState.Categories(weekday, index)[0];
            RestorePlan.Invoke(skip.Plan, new object[] { plan });
        }

        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
