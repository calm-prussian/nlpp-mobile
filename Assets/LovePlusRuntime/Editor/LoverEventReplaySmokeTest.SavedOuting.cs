using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateMeetingSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        /// <summary>Actual saved RTM roots and original route bodies, no selected
        /// token/query/qualification injection. Presentation tickets are CPU sink
        /// acknowledgements; Platform/Touch/native-menu are never synthesized.</summary>
        public static void RunSavedOutingFromCommandLine()
        {
            var inputs = Environment.GetEnvironmentVariable("LOVEPLUS_ORDINARY_REPLAY_SOURCES");
            if (string.IsNullOrWhiteSpace(inputs)) throw new InvalidOperationException(
                "Set LOVEPLUS_ORDINARY_REPLAY_SOURCES to a JSON array of completed original Outing save paths.");
            var paths = JArray.Parse(inputs).Values<string>().ToArray();
            Need(paths.Length > 0, "No original completed saves were supplied.");
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var backgrounds = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,
                "resource/animations/runtime/unity_backgrounds_v1.json")));
            var rows = new List<object>();
            foreach (var supplied in paths)
            {
                var path = Path.GetFullPath(supplied); var originalBytes = File.ReadAllBytes(path);
                var document = LovePlusSaveCodec.Deserialize(File.ReadAllText(path));
                var loaded = LovePlusSaveCodec.Restore(document);
                var originalRoots = SavedFingerprint(loaded);
                var day = loaded.StoryMode.LoverDiary.Current;
                Need(day != null, "Supplied original save has no current Diary owner.");
                Need(day.TryGetArchiveOwners(out var summaries, out var archive, out var indices),
                    "Supplied original save has no completed ordinary archive owners.");
                var count = 0;
                foreach (var index in indices)
                {
                    var entry = summaries.Get(index);
                    if (entry.subtype == 1 || !entry.flags.HasValue || (entry.flags.Value & 0x02000001) != 0x02000000) continue;
                    Need(entry.prefetch == 0 && entry.root.HasValue,
                        "Saved Outing fixture changed its actual known prefetch0 or root.");
                    using (var context = LovePlusLoverDiaryReplayContext.Apply(entry, loaded.ScenarioState,
                        loaded.Progression, loaded.StoryMode.Profile))
                    using (var reader = new LovePlusLoverDateArchiveReader(archive))
                    {
                        Need(reader.Select(entry.root.Value, entry.prefetch.Value), "Actual saved ordinary root is not selectable.");
                        //Explicit CPU Home-entry clock, independent of the recorded
                        //scene clock. Use the real loaded current-plan grade.
                        var homeDay = loaded.StoryMode.LoverCurrentDay ?? throw new NotSupportedException("Saved current Home day is unavailable.");
                        var homeEntryClock = homeDay.Date.AddHours(12);
                        var homeGrade = new LovePlusLoverHomeActionGrade().Observe(homeEntryClock, homeDay);
                        var homeMap = new LovePlusLoverHomeActionMap().Observe(homeEntryClock, homeDay);
                        using (var session = new LovePlusLoverEventReplaySession(context, reader, 2, homeGrade, homeMap))
                        {
                            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, session.RootToken);
                            var sink = new Presentation();
                            var background = new ResolvedBackground(backgrounds, session.Clock.Month, session.Clock.Hour, session.Progression);
                            var commands = LovePlusNativeCommands.CreateDefault(sink, background: background, sceneDataCatalog: route.Presentations);
                            commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException(
                                "Actual ordinary replay used compatibility fallback " + fallback.FunctionId);
                            var vm = new ScenarioRuntime(session.State, commands,
                                new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
                            vm.RejectGenericPortableCommands = true;
                            using var itemSprite = new LovePlusItemSpriteProcess();
                            itemSprite.Initialize(1, 0); itemSprite.SetBaseResourcesReady(true); itemSprite.SetGeometryReady(true); itemSprite.Tick(0);
                            itemSprite.ResourceRequested += (_, generation) => itemSprite.CompleteItemResource(generation, true);
                            var itemText = LovePlusFriendMailTextCatalog.LoadFromResources();
                            LovePlusItemSpriteCommands.Configure(commands, vm, itemSprite, (category, item) =>
                            {
                                if (item < 0) throw new NotSupportedException("Negative item metadata is unavailable.");
                                var metadata = LovePlusInventoryPresentationCatalog.Resolve(category, item);
                                return new LovePlusItemSpriteProcess.Request(category, item, metadata.IconSelector,
                                    itemText.Resolve((ushort)metadata.NameTable, metadata.NameEntry), category == 4 ? (bool?)null : category == 6);
                            }, 1);
                            session.Bind(commands, vm, (_, __) => { }, _ => { }, loadFood: _ => { }, showFood: _ => { });
                            session.FoodManager.TemporaryRequested += () => { };
                            long lastNative = -1; var queries = new List<uint>(); var selected = new List<uint>();
                            var trace = new List<string>();
                            vm.NativeCommandStarted += command =>
                            {
                                lastNative = command.Operation.function_id;
                                trace.Add("native=" + lastNative + " args=" + string.Join(",", command.Arguments) +
                                    " event=" + reader.CurrentEvent + " word=" + reader.HasReadableWord +
                                    " object=" + vm.ObjectIndex + " block=" + vm.CurrentBlockLabel);
                            };
                            vm.NativeCommandExecuted += (command, result) =>
                            {
                                if (LovePlusLoverEventArchiveQueries.Records(unchecked((uint)command.Operation.function_id)))
                                    queries.Add(result.ReturnValue);
                            };
                            var status = vm.Start(route.ScenarioObject, checked((int)(session.RootToken & 65535)));
                            var resumes = 0;
                            while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 20000)
                            {
                                var ticket = vm.PendingTicket; uint value = 0;
                                if (ticket.Kind == ScenarioTicketKind.Choice)
                                {
                                    Need(session.TryReadChoice(ticket, out value), "Actual replay requested an unsupported live native menu.");
                                    Need(session.TryReadChoice(ticket, out var repeat) && repeat == value,
                                        "Actual saved choice consumed its stream twice.");
                                    selected.Add(value);
                                }
                                else if (ReferenceEquals(ticket, session.FoodManager.PendingTicket))
                                {
                                    var ready = session.FoodManager.CompleteTemporaryPresentation(ticket) ||
                                        (session.FoodManager.State == 3 ? session.FoodManager.CompleteInitialLoad(ticket) :
                                        session.FoodManager.State == 6 && session.FoodManager.CompleteFoodsetPresentation(ticket));
                                    Need(ready, "CPU food resource acknowledgement does not match its actual manager request.");
                                    value = session.FoodManager.ResumeValue;
                                }
                                else if (ReferenceEquals(ticket, session.FoodKvs.Ticket))
                                {
                                    Need(session.FoodKvs.Advance(), "Actual Food KVS still needs its real producer.");
                                    value = session.FoodKvs.ResumeValue;
                                }
                                else if (ticket.Kind == ScenarioTicketKind.Platform || ticket.Kind == ScenarioTicketKind.Touch)
                                    throw new NotSupportedException("Actual ordinary replay has an unbound owner: " + ticket);
                                itemSprite.Tick(resumes * 16000000L);
                                status = vm.Resume(ticket, value);
                            }
                            if (status != ScenarioRuntimeStatus.Completed)
                            {
                                var failurePath = Path.Combine(root, "build/ordinary-replay-20261031/failed-trace.json");
                                Directory.CreateDirectory(Path.GetDirectoryName(failurePath));
                                File.WriteAllText(failurePath, JsonConvert.SerializeObject(new
                                    { source = path, token = session.RootToken.ToString("x16"), trace, queries, selected }, Formatting.Indented));
                            }
                            Need(status == ScenarioRuntimeStatus.Completed, "Actual original ordinary root did not END: token=" +
                                session.RootToken.ToString("x16") + " native=" + lastNative + " status=" + status + " error=" + vm.Error);
                            session.Complete(vm);
                            rows.Add(new { source = path, source_sha256 = Hash(originalBytes), girl = loaded.Progression.LoverMode.GirlId,
                                summary = index, token = session.RootToken.ToString("x16"), clock = session.Clock,
                                homeEntryClock, homeGrade,
                                dialogue = sink.DialogueCount, choices = selected, queries, resumes, trace,
                                last_event = reader.CurrentEvent, unread_words = reader.HasReadableWord,
                                scope = "Actual saved ordinary root and original IR; CPU presentation acknowledgement, no graphics/Android/natural qualification claim" });
                        }
                    }
                    Need(originalRoots == SavedFingerprint(loaded) && originalBytes.SequenceEqual(File.ReadAllBytes(path)),
                        "Actual saved replay changed source roots or durable input bytes.");
                    count++;
                }
                Need(count > 0, "Supplied original save contains no completed ordinary roots.");
            }
            var output = Environment.GetEnvironmentVariable("LOVEPLUS_ORDINARY_REPLAY_RESULT") ??
                Path.Combine(root, "build/ordinary-replay-tests-20261031/saved-outing-result.json");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            File.WriteAllText(output, JsonConvert.SerializeObject(rows, Formatting.Indented));
            Debug.Log("LOVEPLUS_ORDINARY_REPLAY_SAVED_OK roots=" + rows.Count + " inputs=" + paths.Length + " original-IR/source-isolation/disk-unchanged");
        }
        private static string SavedFingerprint(LovePlusLoadedSave loaded) => JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, loaded.Revision,
                DateTimeOffset.UnixEpoch, loaded.StoryMode));
        private static string Hash(byte[] bytes)
        { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    }
}
