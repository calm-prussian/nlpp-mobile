using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Unmodified retail954/8 and072/183..215, actual SceneData
    /// dialogue dispatch/resume, task6c ScriptState queries and native76.
    /// Graphical/audio/camera native services are explicit terminal boundaries.
    /// The lifecycle cases control unrelated STAT branches and calendar inputs;
    /// they do not establish natural eligibility, pixels or device acceptance.</summary>
    public static class LplusAstrologyScriptFlowSmokeTest
    {
        private static int checks, cases, lifecycleCases;
        private static readonly uint[] TerminalNatives = { 1, 5, 7, 26, 33, 50, 52, 53, 54, 484 };
        private static readonly string[] Girls = { "t", "k", "a" };
        private static readonly int[] GirlSigns = { 6, 4, 0 };

        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }

        public static void RunFromCommandLine()
        {
            checks = cases = lifecycleCases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lplus_astrology_formal_flow.json")));
            Need((string)proof["schema"] == "loveplus-lplus-astrology-formal-flow-v1" && proof["calls"].Count() == 24 &&
                proof["dialogue_flags"].Count() == 99, "Wrong formal astrology proof scope.");
            Need(Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) == (string)proof["code_sha256"],
                "Original native input changed.");
            Need(Digest(File.ReadAllBytes(Path.Combine(content, "catalog.json"))) == (string)proof["catalog_sha256"],
                "Formal content catalog changed.");
            var documents = LoadDocuments(root, content, proof);
            foreach (var call in proof["calls"])
            {
                var operation = documents[(string)call["script"]].RequireObject(8).blocks.SelectMany(b => b.operations)
                    .Single(op => op.op == "call_native" && op.source_offsets[0] == (int)call["offset"]);
                Need(operation.function_id == (int)call["native"] && operation.argument_count == (int)call["argument_count"],
                    "Original astrology opcode87 site changed: " + call);
            }
            foreach (var row in proof["lmb"])
                Need(Digest(File.ReadAllBytes(Path.Combine(root, (string)row["source_path"]))) == (string)row["source_sha256"],
                    "Original interrupt-event LMB changed.");
            foreach (var row in proof["timetable_sources"])
                Need(Digest(File.ReadAllBytes(Path.Combine(root, (string)row["path"]))) == (string)row["sha256"],
                    "Original timetable LMB changed.");
            Need(Digest(File.ReadAllBytes(Path.Combine(root, (string)proof["lifecycle_calendar"]["path"]))) ==
                (string)proof["lifecycle_calendar"]["sha256"], "Original lifecycle calendar evidence changed.");
            var stat = File.ReadAllBytes(Path.Combine(root, (string)proof["stat_source"]["path"]));
            Need(Digest(stat) == (string)proof["stat_source"]["sha256"], "Original STAT changed.");
            var database = LovePlusFriendConditionDatabase.Parse(stat);
            foreach (var row in proof["qualification"])
            {
                var selector = (int)row["selector"];
                Need(database.Predicates.Any(p => p.Selector == selector && p.Operand == 2 && p.Argument == 2 && p.AuxiliaryArgument == 0),
                    "Original astrology Feeling>=2 predicate is absent.");
            }

            var scenes = new SceneDataPresentationCatalog();
            foreach (var row in proof["scene_data"])
            {
                var bytes = File.ReadAllBytes(Path.Combine(content, (string)row["path"]));
                Need(bytes.Length == (int)row["size"] && Digest(bytes) == (string)row["sha256"], "Formal SceneData changed.");
            }
            using (var pack = new SceneDataPackReader(File.ReadAllText(Path.Combine(content, "scene-data/scene_data_index_v1.json")),
                Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack")))
                foreach (var entry in documents)
                    scenes.Add(entry.Value, pack.ReadScene("lp2:script:" + entry.Key));

            var matrix = proof["native_matrix"];
            Need(matrix != null && matrix["dates"].Any() && matrix["birthdays"].Count() == 12,
                "Formal flow requires original native date/ranking and twelve-sign birthday witnesses.");
            Need(Digest(File.ReadAllBytes(Path.Combine(root, (string)matrix["source_path"]))) == (string)matrix["source_sha256"],
                "Original native astrology oracle changed; regenerate the formal matrix.");
            var rankCoverage = new HashSet<string>();
            var announcementCoverage = new HashSet<string>();
            foreach (var date in matrix["dates"])
            foreach (var birthday in matrix["birthdays"])
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var when = new DateTime((int)date["year"], (int)date["month"], (int)date["day"], 7, 32, 0);
                var signsByRank = date["ranking"].Values<int>().ToArray();
                Need(signsByRank.Length == 12 && signsByRank.OrderBy(x => x).SequenceEqual(Enumerable.Range(0, 12)),
                    "Original ranking witness is not a permutation.");
                var sign = (int)birthday["astrology"];
                var profile = Profile((int)birthday["month"], (int)birthday["day"]);
                using var fixture = new Fixture(documents, scenes, proof, girl, profile, when);
                fixture.Run(signsByRank, sign);
                var playerRank = Array.IndexOf(signsByRank, sign) + 1;
                rankCoverage.Add(sign + ":" + playerRank);
                foreach (var rank in new[] { 1, 2, 3, 12 }) announcementCoverage.Add(rank + ":" + signsByRank[rank - 1]);
                cases++;
            }
            Need(rankCoverage.Count == 144 && announcementCoverage.Count == 48,
                "Formal matrix missed an original zodiac/rank or announcement branch.");

            //Actual task6c initialization/idle/fade/object/play path for both
            //retail LMB rows. Only unrelated query branches/calendar/weather
            //inputs are controlled; no native query or final result is stubbed.
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var row in new[] { 11, 12 })
            {
                var when = FindLifecycleClock(girl, row);
                var daily = matrix["all_dates"].Single(d => (int)d["month"] == when.Month && (int)d["day"] == when.Day);
                var signsByRank = daily["ranking"].Values<int>().ToArray();
                var birthday = matrix["birthdays"].Single(b => (int)b["astrology"] == (girl + row) % 12);
                var host = new LifecycleHost(database, girl, row, signsByRank, (int)birthday["astrology"]);
                using var fixture = new Fixture(documents, scenes, proof, girl,
                    Profile((int)birthday["month"], (int)birthday["day"]), when, host);
                host.Fixture = fixture;
                var witness = proof["lifecycle_witnesses"].Single(w => (int)w["girl"] == girl && (int)w["row"] == row);
                var dateParts = witness["clock"].Values<int>().ToArray();
                Need(when == new DateTime(dateParts[0], dateParts[1], dateParts[2], dateParts[3], dateParts[4], 0) &&
                    DayKind(when, fixture.Calendar) == (int)witness["day_kind"] &&
                    CalendarDay(fixture.Calendar, when, 111) == (bool)witness["holiday111"] &&
                    CalendarDay(fixture.Calendar, when, 127) == (bool)witness["vacation127"],
                    "Calendar/timetable lifecycle witness differs: girl=" + girl + " row=" + row + " date=" + when.ToString("o"));
                fixture.Progression.LoverMode.ApplyDateFeelingLevel(1);
                Need(!host.QualifiedIds(when).Any(id => id == 11 || id == 12), "STAT threshold admitted Feeling level1.");
                fixture.Progression.LoverMode.ApplyDateFeelingLevel(2);
                Need(host.QualifiedIds(when).Contains((ushort)11) && host.QualifiedIds(when).Contains((ushort)12),
                    "Actual STAT did not produce astrology candidates11/12 at Feeling level2.");
                for (var tick = 0; tick < 80 && !fixture.Session.CanExit; tick++) fixture.Session.Tick(0);
                Need(fixture.Session.CanExit && host.Played == 0, "L+ did not reach idle before astrology selection.");
                var beforeSelection = fixture.State.CaptureRandomState();
                fixture.Session.Tick(31);
                Need(host.Selected != null && host.Selected.Row == row && host.Played == 0,
                    "Real idle selection did not enter its original fade wait.");
                Need(!beforeSelection.SequenceEqual(fixture.State.CaptureRandomState()), "Actual LMB selection did not consume Process RNG.");
                for (var tick = 0; tick < 80 && (host.Played == 0 || !fixture.Session.CanExit); tick++) fixture.Session.Tick(0);
                Need(host.Played == 1 && fixture.Session.CanExit && LovePlusLplusHomeSession.LastObjectTime(fixture.State) == when,
                    "L+ did not publish the actual script start or return to idle.");
                Need(fixture.Session.RequestExit(), "L+ did not accept exit after its original END.");
                for (var tick = 0; tick < 20 && !fixture.Session.Complete; tick++) fixture.Session.Tick(0);
                Need(fixture.Session.Complete && host.Released == 1, "L+ owner retirement did not complete exactly once.");
                lifecycleCases++;
            }
            Debug.Log("LOVEPLUS_LPLUS_ASTROLOGY_FORMAL_FLOW_PASS checks=" + checks + " cases=" + cases + " lifecycle=" + lifecycleCases +
                " original24-sites/954-8-0-2-3-4/072-183-215/real-dialogue-resume/native76/144-sign-rank/48-announcement; controlled_STAT_other_branches=1 graphics_audio_camera=0 natural_eligibility=0 device=0");
        }

        private static Dictionary<string, ScenarioIrDocument> LoadDocuments(string root, string content, JObject proof)
        {
            var output = new Dictionary<string, ScenarioIrDocument>();
            foreach (var source in proof["sources"])
            {
                foreach (var kind in new[] { "sbin", "dbin" })
                    Need(Digest(File.ReadAllBytes(Path.Combine(root, (string)source[kind + "_path"]))) == (string)source[kind + "_sha256"],
                        "Formal " + kind + " changed: " + source["script"]);
                var bytes = File.ReadAllBytes(Path.Combine(content, (string)source["ir_path"]));
                Need(bytes.Length == (int)source["ir_size"] && Digest(bytes) == (string)source["ir_sha256"], "Formal IR changed.");
                using var memory = new MemoryStream(bytes);
                using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + source["script"] + ".sbin2", StringComparison.Ordinal),
                    "Astrology mixed a non-retail script bank.");
                output.Add((string)source["script"], document);
            }
            return output;
        }

        private static LovePlusPlayerProfile Profile(int month, int day) => new LovePlusPlayerProfile("姓", "名", "せい", "めい", month, day);
        private static bool CalendarDay(LovePlusLoverCalendar calendar, DateTime at, int query)
        {
            if (!calendar.TryIsDay(at, query, out var result))
                throw new NotSupportedException("Original lifecycle calendar query unavailable: " + query + " at " + at.ToString("o"));
            return result;
        }
        private static int DayKind(DateTime at, LovePlusLoverCalendar calendar) => LovePlusLplusTimetable.ResolveDayKind(at,
            query => CalendarDay(calendar, at, query), false); //No scheduled-school-activity override owner.
        private static DateTime FindLifecycleClock(int girl, int row)
        {
            var calendar = new LovePlusLoverCalendar(null, null, girl);
            for (var date = new DateTime(2026, 1, 1); date.Year == 2026; date = date.AddDays(1))
            {
                if ((date.DayOfWeek == DayOfWeek.Sunday) != (row == 12)) continue;
                if (row == 11 && CalendarDay(calendar, date, 111)) continue;
                var at = date.AddHours(row == 11 ? 7 : 8).AddMinutes(32);
                var activity = new LovePlusLplusTimetable(girl, at, DayKind(at, calendar), _ => 0).ActivityAt(at);
                if (activity == 3 || row == 12 && activity == 18) return at;
            }
            throw new InvalidOperationException("No original calendar/timetable witness for astrology girl=" + girl + " row=" + row);
        }
        private static string Digest(byte[] bytes)
        { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }

        private sealed class Done : LovePlusLplusHomeSession.IDialog
        { public bool Complete => true; public int Result => 1; }
        private class Host : LovePlusLplusHomeSession.IHost
        {
            public virtual LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context context) => new Done();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context context) => new Done();
            public LovePlusLplusHomeSession.IWait Fade(bool show) => new Done();
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id, int kind) => new Done();
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context context) => new Done();
            public virtual ulong SelectObjectScript(LovePlusLplusHomeSession.Context context) => 0;
            public virtual LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context context, LovePlusLplusHomeSession.Playback content)
                => throw new InvalidOperationException("Unexpected L+ voice/script in the controlled astrology host.");
            public virtual void Release(LovePlusLplusHomeSession.Context context) { }
        }

        private sealed class LifecycleHost : Host
        {
            private readonly LovePlusFriendConditionDatabase database;
            private readonly int girl, row, playerSign;
            private readonly int[] ranking;
            public Fixture Fixture;
            public LovePlusLplusObjectSelector.Selection Selected;
            public int Played, Released;
            public LifecycleHost(LovePlusFriendConditionDatabase database, int girl, int row, int[] ranking, int playerSign)
            { this.database = database; this.girl = girl; this.row = row; this.ranking = ranking; this.playerSign = playerSign; }
            public IReadOnlyCollection<ushort> QualifiedIds(DateTime at)
            {
                var conditions = new LovePlusLplusObjectConditionContext(Fixture.State, Fixture.Progression, Fixture.Profile,
                    null, at, 255, () => LovePlusLplusHomeSession.ReadSharedLevel(Fixture.State), false);
                //Bounded policy: evaluate the real horoscope predicate with
                //its real Relationship owner; exclude unrelated STAT branches.
                return LovePlusLplusConditionQuery.QueryIds(database, girl, 1, 79,
                    p => p.Selector == 68 + girl && conditions.Evaluate(p)).Where(id => id == 11 || id == 12).ToArray();
            }
            public override ulong SelectObjectScript(LovePlusLplusHomeSession.Context context)
            {
                var eligible = QualifiedIds(context.Clock);
                var lover = Fixture.Progression.LoverMode;
                Selected = LovePlusLplusObjectSelector.Select(girl, context.Activity, context.Clock, context.Clock,
                    CalendarDay(Fixture.Calendar, context.Clock, 111), LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value),
                    LovePlusLplusHomeSession.LastObjectTime(Fixture.State), eligible,
                    before => LovePlusLplusObjectSelector.AppointmentTime(lover.Appointments, before), bound => (int)Fixture.State.NextRandom((uint)bound));
                Need(Selected?.Row == row && Selected.SegmentMinutes == 3 && Selected.ScriptToken == Fixture.Root.route.Key,
                    "Actual LMB produced a different astrology root/segment.");
                Fixture.Session.ScriptState.SelectObject(Selected.ScriptToken, Selected.SegmentMinutes);
                return Selected.ScriptToken;
            }
            public override LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context context, LovePlusLplusHomeSession.Playback content)
            {
                Need(context.Mode == 1 && content.ScriptToken == Selected.ScriptToken && content.ScriptClock == Fixture.Clock,
                    "L+ lost its actual object mode/token/captured script clock.");
                Played++;
                Fixture.Run(ranking, playerSign);
                LovePlusLplusHomeSession.RecordObjectStarted(Fixture.State, content.ScriptClock.Value);
                return new Done();
            }
            public override void Release(LovePlusLplusHomeSession.Context context) => Released++;
        }

        private sealed class Fixture : IDisposable, IScenarioScriptResolver, IScenarioPresentationSink
        {
            private readonly ScenarioScriptCatalog scripts = new ScenarioScriptCatalog();
            private readonly SceneDataPresentationCatalog scenes;
            private readonly Dictionary<int, uint> flags;
            private readonly LovePlusLoverScriptProcessState process;
            private readonly int girl;
            private readonly int girlSpokenSignObject;
            private readonly List<int> dialogue = new List<int>();
            private readonly List<(int Native, uint[] Arguments, uint Result)> queries = new List<(int, uint[], uint)>();
            private readonly List<int> selectors = new List<int>();
            public readonly ScenarioGameState State = new ScenarioGameState();
            public readonly LovePlusProgressionState Progression = new LovePlusProgressionState();
            public readonly LovePlusPlayerProfile Profile;
            public readonly LovePlusLoverCalendar Calendar;
            public readonly DateTime Clock;
            public readonly LovePlusLplusHomeSession Session;
            public readonly ScenarioRuntime Runtime;
            public readonly ScenarioObjectIr Root;

            public Fixture(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes, JObject proof,
                int girl, LovePlusPlayerProfile profile, DateTime clock, Host host = null)
            {
                this.scenes = scenes; this.girl = girl; Profile = profile; Clock = clock;
                Root = documents[Girls[girl] + "954"].RequireObject(8);
                var entry = proof["entries"].Single(e => (int)e["girl"] == girl);
                girlSpokenSignObject = (int)entry["girl_spoken_sign_object"];
                foreach (var call in entry["selector3_sign_calls"])
                {
                    var original = Root.blocks.SelectMany(b => b.operations).Single(op => op.op == "dispatch_token64" &&
                        op.source_offsets[0] == (int)call["offset"]);
                    Need(original.token_hex == (string)call["token"] && (int)call["dialogue_object"] == girlSpokenSignObject,
                        "Original selector3 spoken-sign token changed.");
                }
                scripts.Add(Root);
                foreach (var index in Enumerable.Range(183, 33)) scripts.Add(documents[Girls[girl] + "072"].RequireObject(index));
                flags = proof["dialogue_flags"].Where(x => (string)x["script"] == Girls[girl] + "072")
                    .ToDictionary(x => (int)x["object"], x => (uint)x["flag"]);
                new LovePlusLoverStatisticsState(State).InitializeNewSave();
                LovePlusLplusHomeSession.InitializeNewSave(State);
                State.WriteNativeValue(LovePlusLplusHomeSession.GuideStateKey, 1);
                State.BindRandomStream(new ScenarioRandomStream(0x19008000u + (uint)girl));
                Progression.FriendMode.Complete(girl);
                Progression.LoverMode.CompleteConfession(girl, Progression.Relationship(checked((uint)girl)), Progression.Calendar.OriginalDate);
                Calendar = new LovePlusLoverCalendar(profile, Progression.ProfileConfessionDate, girl);
                Session = new LovePlusLplusHomeSession(girl, State, host ?? new Host(), () => Clock,
                    at => new LovePlusLplusTimetable(girl, at, DayKind(at, Calendar), _ => 0), _ => Array.Empty<ushort>(),
                    bound => (int)State.NextRandom((uint)bound), seed => State.ReseedRandom(seed),
                    () => ((uint)Progression.LoverMode.CharacterType.Value, (short)Progression.LoverMode.Feeling.Value), profile);
                process = new LovePlusLoverScriptProcessState(0, contextClockMode: 0, launchResourceSelector: 2);
                var commands = LovePlusNativeCommands.CreateDefault(this, sceneDataCatalog: scenes);
                Runtime = new ScenarioRuntime(State, commands, new SceneDataPresentationDispatchHandler(scenes, this), this)
                    { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                Runtime.BindScriptInputs(clock, profile);
                //This fixture supplies a real typed Process. Its original76
                //dialogue writes must use that Process's explicit Bit owner.
                LovePlusSharedFlagCommands.Bind(Runtime, new LovePlusSharedFlagCommands.Inputs
                {
                    Replay = process.Replay, BitOwnerPresent = true, BitState = State,
                    Validate = () => Need(ReferenceEquals(Runtime.LoverScriptProcess, process),
                        "Astrology flag bank borrowed a replacement Process.")
                });
                Session.ScriptState.Configure(commands, Runtime, c =>
                    Need(ReferenceEquals(c.Runtime.LoverScriptProcess, process), "Nested astrology replaced its real Process owner."));
                foreach (var native in TerminalNatives)
                    commands.Register(native, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                commands.CompatibilityFallbackApplied += (_, fallback) =>
                    throw new InvalidOperationException("Astrology generic fallback: " + fallback.FunctionId);
                Runtime.NativeCommandExecuted += (c, result) =>
                {
                    if (c.Operation.function_id >= 478 && c.Operation.function_id <= 480)
                        queries.Add((checked((int)c.Operation.function_id), c.Arguments.ToArray(), result.ReturnValue));
                };
                Runtime.ScriptCallStarted += (op, target) =>
                {
                    Need(ReferenceEquals(Runtime.LoverScriptProcess, process), "Nested astrology changed its Process.");
                    if (target.route.Key == Root.route.Key) selectors.Add(op.entry_selector);
                    else Need(flags.ContainsKey(target.index), "Astrology called a leaf outside the proven retail closure.");
                };
            }

            public void Run(int[] ranking, int playerSign)
            {
                scenes.ResetPresentationCursors(); dialogue.Clear(); queries.Clear(); selectors.Clear();
                var before = JsonConvert.SerializeObject(State.CaptureSnapshot());
                var progressionBefore = ProgressionSnapshot();
                var status = Runtime.Start(Root, 0);
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 40)
                {
                    var ticket = Runtime.PendingTicket;
                    Need(ticket.Kind == ScenarioTicketKind.Dialogue, "Astrology opened an unproved UI instead of an original dialogue.");
                    status = Runtime.Resume(ticket, 0);
                }
                Need(status == ScenarioRuntimeStatus.Completed, "Original astrology CFG failed: " + Runtime.Error);
                Need(selectors.SequenceEqual(new[] { 2, 3, 4 }), "Original0 did not nest2->3->4 in order.");
                var expected = new List<int> { 183, 184, 188 + ranking[0], 185, 188 + ranking[1],
                    186, 188 + ranking[2], 187, 188 + ranking[11] };
                var girlRank = Array.IndexOf(ranking, GirlSigns[girl]) + 1;
                if (girlRank <= 3) expected.Add(209);
                else
                {
                    if (girlRank <= 11) { expected.Add(197 + girlRank); expected.Add(girlSpokenSignObject); }
                    expected.Add(girlRank <= 9 ? 210 : 211);
                }
                expected.Add(200); expected.Add(188 + playerSign);
                var playerRank = Array.IndexOf(ranking, playerSign) + 1;
                if (playerRank <= 3) expected.Add(playerRank == 1 ? 212 : 213);
                else
                {
                    if (playerRank <= 11) expected.Add(197 + playerRank);
                    expected.Add(playerRank <= 9 ? 214 : 215);
                }
                Need(dialogue.SequenceEqual(expected), "Original rank selected wrong dialogue leaves: girl=" + girl + " date=" + Clock.ToString("o") +
                    " sign=" + playerSign + " actual=" + string.Join(",", dialogue) + " expected=" + string.Join(",", expected));
                Need(resumes == expected.Count && queries.Count == 8, "Original dialogue waits or astrology query count changed.");
                var expectedNatives = new[] { 478, 478, 478, 478, 479, 480, 480, 479 };
                var expectedValues = new[] { ranking[0], ranking[1], ranking[2], ranking[11], girlRank, playerSign, playerSign, playerRank };
                for (var i = 0; i < queries.Count; i++)
                    Need(queries[i].Native == expectedNatives[i] && queries[i].Result == (uint)expectedValues[i], "Real astrology handler disagrees with original oracle.");
                Need(queries.Take(4).Select(q => q.Arguments.Single()).SequenceEqual(new uint[] { 1, 2, 3, 12 }) &&
                    queries[4].Arguments.SequenceEqual(new[] { (uint)GirlSigns[girl] }) && queries[5].Arguments.Length == 0 &&
                    queries[6].Arguments.Length == 0 && queries[7].Arguments.SequenceEqual(new[] { (uint)playerSign }),
                    "Original native parameter production changed.");
                var expectedFlags = expected.Select(i => flags[i]).Distinct().OrderBy(x => x).ToArray();
                Need(State.SnapshotBitFlags().Keys.OrderBy(x => x).SequenceEqual(expectedFlags) &&
                    expectedFlags.All(id => State.ReadBitFlag(id) == 1), "Original76 flags differ from the actually played dialogue.");
                var clean = State.CaptureSnapshot(); clean.bit_flags = Array.Empty<ScenarioStateValue>();
                Need(JsonConvert.SerializeObject(clean) == before, "Astrology altered saved state/RNG beyond actual dialogue flags.");
                Need(ProgressionSnapshot() == progressionBefore, "Astrology awarded or altered relationship/player progression.");
            }
            private string ProgressionSnapshot() => JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(Progression, State, 1,
                new DateTimeOffset(Clock, TimeSpan.Zero)).progression);
            public bool TryResolve(uint high, uint low, out ScenarioObjectIr obj) => scripts.TryResolve(high, low, out obj);
            public void ShowDialogue(SceneDialogueLine line)
            {
                var obj = Runtime.CurrentScenarioObject.index;
                Need(flags.TryGetValue(obj, out var flag) && State.ReadBitFlag(flag) == 1 && !string.IsNullOrWhiteSpace(line.Text),
                    "Original SceneData dialogue was empty or preceded its real76 flag write.");
                dialogue.Add(obj);
            }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) => throw new InvalidOperationException("Astrology invented a choice UI.");
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void Dispose() => Session.Dispose();
        }
    }
}
