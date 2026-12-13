using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class EventGalleryProgressSmokeTest
    {
        [MenuItem("LovePlus/Verify Event Gallery Progress")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Event gallery progress passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_EVENT_GALLERY_PROGRESS_OK");
        }

        public static void RunAll()
        {
            RunWithCatalog(LovePlusEventGalleryCatalog.LoadResource());
        }

        // Also runnable against the staged JSON in a standalone contract harness.
        public static void RunWithCatalog(LovePlusEventGalleryCatalog catalog)
        {
            Require(catalog.AllEntries.Count == 303, "all 243 memories and 60 mini dramas are loaded");
            Require(catalog.AllEntries.Count(entry => entry.Hidden) == 3, "the original hidden rows remain hidden");
            for (var girl = 0; girl < 3; girl++)
            {
                Require(catalog.Entries(LovePlusEventGalleryKind.Memory, girl).Count == 80,
                    "80 visible memory rows per heroine");
                Require(catalog.Entries(LovePlusEventGalleryKind.MiniDrama, girl).Count == 20,
                    "20 mini drama rows per heroine");
            }
            var memory = catalog.RequireEntry("memory:0:2");
            var miniDrama = catalog.RequireEntry("minidrama:1:0");
            Require(memory.Title == "邂逅（秋）", "Chinese patch original title");
            var progress = new LovePlusEventGalleryProgress(catalog);
            var state = new ScenarioGameState();
            Require(!progress.MergeFrom(state) && !progress.IsUnlocked(memory), "a new game unlocks nothing");
            state.ReadBitFlag(memory.UnlockHistoryId);
            Require(!progress.MergeFrom(state), "reading an absent history ID cannot unlock it");
            ExecuteHistoryCommand(state, memory.UnlockHistoryId, 0);
            Require(state.ReadBitFlag(memory.UnlockHistoryId) == 0 && progress.MergeFrom(state),
                "command 76 unlocks even when writing zero");
            Require(progress.IsUnlocked(memory) && progress.IsNew(memory), "first history write marks NEW");
            Require(!progress.IsUnlocked(miniDrama) && !progress.MarkRead(miniDrama), "locked entries cannot be marked read");
            Require(progress.MarkRead(memory) && !progress.IsNew(memory), "selecting clears NEW");
            ExecuteHistoryCommand(state, memory.UnlockHistoryId, 1);
            Require(!progress.MergeFrom(state) && !progress.IsNew(memory), "repeat history writes never rearm NEW");
            Require(!progress.ObserveHistoryId(uint.MaxValue), "unrelated IDs do not unlock rows");

            var replay = new ScenarioGameState();
            ExecuteHistoryCommand(replay, miniDrama.UnlockHistoryId, 1);
            Require(!progress.MergeFrom(replay, isReplay: true) && !progress.IsUnlocked(miniDrama),
                "replay history does not leak into gallery system progress");
            Require(!progress.ObserveHistoryId(miniDrama.UnlockHistoryId, isReplay: true),
                "replay direct observation is also suppressed");
            var oldSave = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1);
            var loadedSave = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(oldSave)));
            var migrated = new LovePlusEventGalleryProgress(catalog);
            Require(migrated.MergeFrom(loadedSave.ScenarioState) && migrated.IsNew(memory),
                "pre-gallery saves migrate written history IDs without a schema upgrade");
            Require(!migrated.IsUnlocked(miniDrama), "migration does not grant unobserved scripts");
            TestSystemPersistence(catalog, progress, memory, miniDrama);
            TestMalformedCatalog(catalog);
        }

        private static void TestSystemPersistence(
            LovePlusEventGalleryCatalog catalog, LovePlusEventGalleryProgress progress,
            LovePlusEventGalleryEntry memory, LovePlusEventGalleryEntry miniDrama)
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-event-gallery-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(root, "event-gallery.json");
            try
            {
                progress.Save(path);
                var restored = LovePlusEventGalleryProgress.Load(catalog, path);
                Require(restored.IsUnlocked(memory) && !restored.IsNew(memory), "unlock and read survive reload");
                var secondSlot = new ScenarioGameState();
                ExecuteHistoryCommand(secondSlot, miniDrama.UnlockHistoryId, 1);
                Require(restored.MergeFrom(secondSlot) && restored.IsNew(miniDrama), "a second slot contributes progress");
                Require(!restored.MergeFrom(new ScenarioGameState()) && restored.IsUnlocked(memory),
                    "a new playthrough does not erase global gallery progress");
                restored.Save();
                restored.Save();
                File.WriteAllText(path, "{truncated");
                var recovered = LovePlusEventGalleryProgress.Load(catalog, path);
                Require(recovered.IsUnlocked(memory) && !recovered.IsNew(memory) && recovered.IsNew(miniDrama),
                    "corrupt primary recovers the validated backup");
                recovered.Save();
                Require(LovePlusEventGalleryProgress.Load(catalog, path).IsNew(miniDrama),
                    "recovery preserves NEW through the next save");
                var invalid = new LovePlusEventGalleryProgressDocument { read = new[] { miniDrama.Id } };
                ExpectFormatException(() => recovered.RestoreSnapshot(invalid));
                Require(recovered.IsUnlocked(memory), "invalid restore is atomic");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void TestMalformedCatalog(LovePlusEventGalleryCatalog catalog)
        {
            var entry = catalog.AllEntries[0];
            ExpectFormatException(() => new LovePlusEventGalleryCatalog(new[] { entry, entry }));
            ExpectFormatException(() => LovePlusEventGalleryCatalog.FromJson("{\"schema\":\"unknown\",\"entries\":[]}"));
        }

        private static void ExecuteHistoryCommand(ScenarioGameState state, uint historyId, uint value)
        {
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
            var result = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0", code_offset = 0 } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0", offset = 0,
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "call_native", function_id = 76, function = "setBitFlag", argument_count = 2,
                                arguments = new[]
                                {
                                    new ScenarioArgument { push_index = 0, value = Constant(value) },
                                    new ScenarioArgument { push_index = 1, value = Constant(historyId) }
                                },
                                source_offsets = new[] { 0 }
                            }
                        },
                        state_out = new ScenarioBlockState { accumulator = Constant(0), condition_flag = Constant(0) },
                        terminator = new ScenarioTerminator { op = "end_stream" }
                    }
                }
            });
            Require(result == ScenarioRuntimeStatus.Completed, "history command executes: " + runtime.Error);
        }

        private static ScenarioExpression Constant(uint value) =>
            new ScenarioExpression { kind = "constant", value = new JValue((long)value) };

        private static void ExpectFormatException(Action action)
        {
            try { action(); }
            catch (FormatException) { return; }
            throw new InvalidOperationException("Expected a malformed gallery contract to be rejected.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Event gallery smoke failed: " + message);
        }
    }
}
