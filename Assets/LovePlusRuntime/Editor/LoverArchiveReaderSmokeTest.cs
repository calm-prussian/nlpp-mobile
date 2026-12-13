using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverArchiveReaderSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Directory.GetParent(Application.dataPath).FullName;
            var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_archive_reader_native.json")));
            var count = 0;
            foreach (var row in (JArray)data["rows"])
            {
                var source = Create((int)row["count"], (ushort?)row["invalid_word_root"]);
                var before = JsonConvert.SerializeObject(source.CaptureSnapshot());
                using (var reader = new LovePlusLoverDateArchiveReader(source))
                {
                    foreach (var operation in (JArray)row["operations"])
                    {
                        uint actual;
                        switch ((string)operation["op"])
                        {
                            case "select":
                                actual = reader.Select((uint)operation["index"], (byte)operation["enabled"]) ? 1u : 0u;
                                break;
                            case "word":
                                var value = (ushort)operation["initial"];
                                actual = reader.ReadWord(ref value) ? 1u : 0u;
                                Require(value == (ushort)operation["value"], "Read value differs from original ARM: " + row["count"] + "/" + row["enabled"] + "/" + operation);
                                break;
                            case "next": actual = reader.NextEvent() ? 1u : 0u; break;
                            case "present": actual = reader.ReadPresent((uint)operation["index"]); break;
                            case "secondary": actual = reader.ReadSecondary((uint)operation["index"]); break;
                            default: throw new InvalidOperationException("Unknown oracle operation.");
                        }
                        Require(actual == (uint)operation["result"], "Archive reader differs from original ARM: " + operation);
                        count++;
                    }
                }
                Require(before == JsonConvert.SerializeObject(source.CaptureSnapshot()), "Replay changed the saved pools/cursors.");
                var disposed = new LovePlusLoverDateArchiveReader(source);
                disposed.Dispose();
                try { disposed.Select(0, 1); throw new Exception("Disposed archive accepted a stale callback."); }
                catch (ObjectDisposedException) { }
            }
            VerifyProcessBinding();
            Debug.Log("LoverArchiveReaderSmokeTest passed original operations=" + count);
        }

        private static void VerifyProcessBinding()
        {
            var state = new ScenarioGameState();
            var source = Create(10);
            LovePlusLoverDateArchiveStore.Store(state, source);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Require(LovePlusLoverDateArchiveStore.TryRead(state, out var saved), "Saved archive is unavailable.");
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0);
            appointments.SelectDate(new DateTime(2026, 10, 30, 12, 0, 0));
            appointments.SelectSpot(201);
            appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2026, 10, 30, 12, 0, 0));
            using (var reader = new LovePlusLoverDateArchiveReader(saved))
            {
                Require(reader.Select(0, 1), "Archive selection failed.");
                for (var processNumber = 0; processNumber < 2; processNumber++)
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var runtime = new ScenarioRuntime(state, commands);
                    using (var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(true), entry))
                    {
                        stage.Bind(runtime);
                        stage.BindProcess(commands, new LovePlusLoverScriptProcessState(1, archiveReplay: reader));
                        for (var index = 0; index < 7; index++)
                            Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1000, 999)) ==
                                reader.ReadPresent((uint)index), "VM1000 lost its archive/process cursor.");
                        Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1000)) == 464,
                            "Missing argument read a replay item.");
                    }
                }
                var standaloneCommands = LovePlusNativeCommands.CreateDefault(null);
                var standalone = new ScenarioRuntime(state, standaloneCommands);
                new LovePlusLoverScriptProcessState(1, archiveReplay: reader).Configure(standaloneCommands);
                Require(standalone.LoverDateStageContext == null &&
                    LoverDateScriptSmokeTest.Execute(standalone, LoverDateScriptSmokeTest.Call(1000, 999)) == reader.ReadPresent(0),
                    "Archive replay incorrectly requires a DatePlay stage.");
                var noArchiveCommands = LovePlusNativeCommands.CreateDefault(null);
                var noArchive = new ScenarioRuntime(state, noArchiveCommands);
                using (var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(true), entry))
                {
                    stage.Bind(noArchive);
                    stage.BindProcess(noArchiveCommands, new LovePlusLoverScriptProcessState(1));
                    Require(LoverDateScriptSmokeTest.Execute(noArchive, LoverDateScriptSmokeTest.Call(1000, 0)) == 464,
                        "A DatePlay stage fabricated an absent archive owner.");
                }
                //A real saved zero is a disabled recording, even if buffers
                //from the preceding selection still contain nonzero entries.
                Require(reader.Select(0, 0), "Archive reselection failed.");
                var disabledCommands = LovePlusNativeCommands.CreateDefault(null);
                var disabled = new ScenarioRuntime(state, disabledCommands);
                using (var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(true), entry))
                {
                    stage.Bind(disabled);
                    stage.BindProcess(disabledCommands, new LovePlusLoverScriptProcessState(1, archiveReplay: reader));
                    Require(LoverDateScriptSmokeTest.Execute(disabled, LoverDateScriptSmokeTest.Call(1000, 0)) == 464,
                        "Disabled recording substituted a stale buffer.");
                }
            }
            Require(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Replay VM changed the saved archive.");
        }

        private static LovePlusLoverDateArchive Create(int count, ushort? invalidWordRoot = null)
        {
            var state = LovePlusLoverDateArchive.CreateNew().CaptureSnapshot();
            state.events[0].used = 1;
            state.events[0].word = count == 0 ? ushort.MaxValue : (ushort)0;
            state.events[0].next = 1;
            state.events[1].used = 1;
            state.events[1].token = 0x1403840012345678;
            state.events[1].ordinal = 1;
            state.events[1].word = 100;
            for (var index = 0; index < count; index++)
                state.words[index] = new LovePlusLoverDateArchive.Word { sequence = (ushort)index,
                    value = (ushort)(index == 2 ? 0 : 1000 + index),
                    next = index + 1 < count ? (ushort)(index + 1) : ushort.MaxValue };
            state.words[100] = new LovePlusLoverDateArchive.Word { sequence = 0, value = 513 };
            if (invalidWordRoot.HasValue)
            {
                state.events[2].used = 1;
                state.events[2].word = invalidWordRoot.Value;
                state.words[101] = new LovePlusLoverDateArchive.Word { sequence = 1, value = 77 };
            }
            return LovePlusLoverDateArchive.FromSnapshot(state);
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
