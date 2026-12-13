using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class CapsuleHomeGallerySmokeTest
    {
        private static int checks;
        private static LovePlusCapsuleGalleryCatalog catalog;
        private static readonly DateTime At = new DateTime(2027, 5, 17, 12, 0, 0);

        public static void RunFromCommandLine()
        {
            checks = 0; catalog = LovePlusCapsuleGalleryCatalog.LoadResource();
            Need(catalog.AllEntries.Count == 123, "formal source catalog is available through normal resources");
            VerifyRamAndModes(); VerifyActualHistoryCommands(); VerifySaveBoundary();
            Debug.Log("LOVEPLUS_CAPSULE_HOME_GALLERY_OK: " + checks + " public RAM/actual76/return/common-batch checks");
        }

        private static LovePlusEventState Entry(int girl, int index, long? clock = 1000, int heroine = -1) =>
            new LovePlusEventState(2, 0x2c, catalog.RequireEntry($"capsule:{girl}:{index}").Token,
                heroine, nativeClock: clock);
        private static LovePlusCapsuleHistory History(LovePlusCapsuleHomeGallery root) => LovePlusCapsuleHistory.Restore(root.CaptureHistory());
        private static LovePlusCapsuleGalleryProgress Progress(LovePlusCapsuleHomeGallery root) => LovePlusCapsuleGalleryProgress.Restore(catalog, root.CaptureProgress());

        private static void VerifyRamAndModes()
        {
            for (var girl = 0; girl < 3; girl++)
            foreach (var valid in new[] { true, false })
            foreach (var starts in new[] { true, false })
            {
                using var root = LovePlusCapsuleHomeGallery.CreateNativeEmpty(catalog);
                var entry = Entry(girl, 0, LovePlusCapsuleHistory.EncodeClock(At), (girl + 1) % 3);
                var mode = new LovePlusFashionActivityMode(); var prepares = 0; var captures = 0;
                var descriptor = LovePlusCapsuleHistory.CreateNativeDefaultAppearance(girl);
                if (!valid) descriptor.Cloth[0] = -1;
                using var capture = new LovePlusCapsuleYouthCapture(root, entry, (uint)girl);
                Func<uint, long?, IDisposable> prepare = (axis, clock) =>
                {
                    prepares++; Need(axis == girl && clock == entry.NativeClock, "active Profile selects owner, not event heroine");
                    return mode.Begin(1);
                };
                Func<uint, LovePlusCoordinateAppearance> view = axis => { captures++; return descriptor; };
                capture.Prepare(prepare, view); capture.Prepare(prepare, view);
                var history = root.CaptureHistory().records[girl * 42];
                Need(prepares == 1 && captures == 1 && mode.Value == 1 && root.HasUnsavedChanges, "single prelaunch writer before task preparation");
                Need(history.clock == entry.NativeClock && history.used == (valid ? 1 : 0), "invalid appearance still writes clock independently");
                Need(root.CaptureHistory().records[((girl + 1) % 3) * 42].used == 0, "other heroine row not borrowed");
                if (starts) { capture.MarkProcessStarted(); capture.CompleteReturn(); Need(mode.Value == 0, "actual ready-return clears own activity mode"); }
                else { capture.Dispose(); Need(mode.Value == 1, "preparation failure does not invent a ready-return"); }
                Need(root.CaptureHistory().records[girl * 42].clock == entry.NativeClock, "task return/failure preserves public RAM");
                Expect<ObjectDisposedException>(() => capture.Prepare(prepare, view));
            }
            using (var root = new LovePlusCapsuleHomeGallery(catalog, null, null, true))
            {
                using (var unknown = new LovePlusCapsuleYouthCapture(root, Entry(0, 0), null))
                {
                    unknown.Prepare((_, __) => throw new Exception("Unknown Profile cannot select Fashion"),
                        _ => throw new Exception("Unknown Profile cannot capture appearance"));
                    unknown.MarkProcessStarted();
                    unknown.CompleteReturn();
                    Need(unknown.HasStartedProcess && unknown.IsRetired && !root.HasUnsavedChanges,
                        "old Profile allows the Youth task without writing an unobserved gallery descriptor");
                }
                var absent = new LovePlusCapsuleYouthCapture(root, Entry(0, 0, null), uint.MaxValue);
                absent.Prepare(null, null); Need(absent.IsPrepared && !root.HasUnsavedChanges, "known no-girl does not read unknown clock/Fashion"); absent.Dispose();
                var clock = new LovePlusCapsuleYouthCapture(root, Entry(0, 0, null), 0);
                Expect<NotSupportedException>(() => clock.Prepare((_, __) => throw new Exception("unexpected Fashion"), _ => throw new Exception("unexpected view"))); clock.Dispose();
                var unmapped = new LovePlusCapsuleYouthCapture(root, Entry(1, 0, null), 0);
                var mode = new LovePlusFashionActivityMode();
                unmapped.Prepare((_, __) => mode.Begin(1), _ => LovePlusCapsuleHistory.CreateNativeDefaultAppearance(0));
                Need(!root.HasUnsavedChanges, "unmapped token does not read history clock or write another girl's index"); unmapped.Dispose();
                var active = new LovePlusCapsuleYouthCapture(root, Entry(0, 0), 0);
                active.Prepare((_, __) => mode.Begin(1), _ => LovePlusCapsuleHistory.CreateNativeDefaultAppearance(0)); active.MarkProcessStarted();
                using var later = mode.Begin(2); active.CompleteReturn(); Need(mode.Value == 2, "old return cannot clear a later L+ mode owner");
            }
        }

        private static void VerifyActualHistoryCommands()
        {
            using var root = LovePlusCapsuleHomeGallery.CreateNativeEmpty(catalog);
            var game = new ScenarioGameState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var process = new LovePlusLoverScriptProcessState(0);
            var vm = new ScenarioRuntime(game, commands) { LoverScriptProcess = process };
            using var capture = new LovePlusCapsuleYouthCapture(root, Entry(0, 0), 0);
            capture.Prepare((_, __) => null, _ => LovePlusCapsuleHistory.CreateNativeDefaultAppearance(0));
            root.BindHistoryCommand(commands, vm, process, capture.ValidateCommand);
            var entry = catalog.RequireEntry("capsule:0:0");
            game.WriteBitFlag(entry.UnlockHistoryId, 0);
            Need(Progress(root).TryReadUnlocked(entry, out var unlocked) && !unlocked, "constructor/direct bit writes are not actual76 events");
            Execute(vm, Call(76, 0, entry.UnlockHistoryId));
            Need(Progress(root).TryReadUnlocked(entry, out unlocked) && unlocked && Progress(root).TryReadNew(entry, out var fresh) && fresh, "actual76 zero value first unlocks and marks NEW");
            Execute(vm, Call(76, 1, entry.UnlockHistoryId));
            Need(Progress(root).TryReadNew(entry, out fresh) && fresh, "repeat actual76 retains NEW");
            Execute(vm, Call(76, entry.UnlockHistoryId));
            Need(!game.SnapshotBitFlags().ContainsKey(0), "short arity never fabricates a history write");
            capture.RetireCommands();
            var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
            Expect<InvalidOperationException>(() => Execute(vm, Call(76, 0, catalog.RequireEntry("capsule:0:1").UnlockHistoryId)));
            Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "retired native76 callback fails before player/public writes");

            foreach (var oldNew in new bool?[] { null, false, true })
            {
                var snapshot = new LovePlusCapsuleGalleryProgress.Snapshot { schema = LovePlusCapsuleGalleryProgress.Schema,
                    new_markers = new bool?[LovePlusCapsuleGalleryProgress.BankBits] };
                snapshot.new_markers[0] = oldNew;
                var partial = LovePlusCapsuleGalleryProgress.Restore(catalog, snapshot);
                Need(partial.ObserveHistoryOccurrence(entry.UnlockHistoryId, false), "actual write observes previously unknown unlock postcondition");
                Need(partial.TryReadUnlocked(entry, out unlocked) && unlocked &&
                    partial.TryReadNew(entry, out fresh) == (oldNew == true) && (oldNew != true || fresh), "NEW union preserves only a certain true, never invents false/first");
                Need(!partial.ObserveHistoryOccurrence(entry.UnlockHistoryId, true), "replay does not update public banks");
            }
        }

        private static void VerifySaveBoundary()
        {
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-capsule-home-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                var persistent = CapsuleAssociationSmokeTest.BuildNormalSource(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), store, "save01", 0);
                persistent.Save(); using var root = LovePlusCapsuleHomeGallery.CreateNativeEmpty(catalog);
                using var capture = new LovePlusCapsuleYouthCapture(root, Entry(0, 0), 0);
                var source = Files(directory); var mode = new LovePlusFashionActivityMode();
                capture.Prepare((_, __) => mode.Begin(1), _ => LovePlusCapsuleHistory.CreateNativeDefaultAppearance(0));
                Need(Files(directory) == source && !File.Exists(Path.Combine(directory, "common-capsule-history.json")), "capture never writes disk");
                persistent.Save(); Need(!File.Exists(Path.Combine(directory, "common-capsule-history.json")), "ordinary player save/END does not masquerade as Save70");
                var document = persistent.SaveHomeCommon(root);
                Need(!root.HasUnsavedChanges && store.Load("save01").revision == document.revision &&
                    store.LoadCapsuleHistory().TryReadClock(0, 0, out var raw) && raw == 1000, "actual current player/common batch readback");
                Need(store.LoadCapsuleProgress(catalog).TryReadUnlocked(catalog.RequireEntry("capsule:0:0"), out var unlocked) && !unlocked, "history appearance alone did not unlock");

                using var later = new LovePlusCapsuleYouthCapture(root, Entry(0, 0, 2000), 0);
                later.Prepare((_, __) => mode.Begin(1), _ => LovePlusCapsuleHistory.CreateNativeDefaultAppearance(0));
                source = Files(directory); var revision = persistent.Revision;
                //An actual OS share violation after common files were written
                //exercises the outer rollback rather than only prevalidation.
                var temp = Path.Combine(directory, "save01.tmp");
                using (var blocker = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                    Expect<IOException>(() => persistent.SaveHomeCommon(root));
                if (File.Exists(temp)) File.Delete(temp);
                Need(Files(directory) == source && persistent.Revision == revision && root.HasUnsavedChanges, "failed player write restores both common primaries/backups and revision");
                Need(History(root).TryReadClock(0, 0, out raw) && raw == 2000, "failed batch retains same working history");
                persistent.SaveHomeCommon(root);
                Need(!root.HasUnsavedChanges && store.LoadCapsuleHistory().TryReadClock(0, 0, out raw) && raw == 2000, "retry publishes existing result without recapture");
                source = Files(directory); root.Dispose(); Need(Files(directory) == source, "Home retirement does not automatically save");
                Expect<ObjectDisposedException>(() => persistent.SaveHomeCommon(root));
                using var restored = new LovePlusCapsuleHomeGallery(catalog, store.LoadCapsuleHistory(), store.LoadCapsuleProgress(catalog), true);
                Need(History(restored).TryReadClock(0, 0, out raw) && raw == 2000, "next Home reads saved source rather than retired working RAM");
                using var unsaved = new LovePlusCapsuleYouthCapture(restored, Entry(0, 0, 3000), 0);
                unsaved.Prepare((_, __) => mode.Begin(1), _ => LovePlusCapsuleHistory.CreateNativeDefaultAppearance(0));
                restored.Dispose(); Need(store.LoadCapsuleHistory().TryReadClock(0, 0, out raw) && raw == 2000, "unsaved retired history is not resurrected across Home roots");
            }
            finally { Directory.Delete(directory, true); }
        }

        private static string Files(string path) => string.Join("\n", Directory.GetFiles(path).Where(p => !p.EndsWith(".tmp", StringComparison.Ordinal)).OrderBy(p => p)
            .Select(p => Path.GetFileName(p) + ":" + Convert.ToBase64String(File.ReadAllBytes(p))));
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Expect<T>(Action action) where T : Exception
        { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
