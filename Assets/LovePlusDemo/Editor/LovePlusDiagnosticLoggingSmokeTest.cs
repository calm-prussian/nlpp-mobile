using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using LovePlus.Diagnostics;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDiagnosticLoggingSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Run();
        }

        public static void Run()
        {
            var tempRoot = Path.GetFullPath(Path.Combine("Builds", "tmp", "diag-log-smoke-" + Guid.NewGuid().ToString("N").Substring(0, 8)));
            Directory.CreateDirectory(tempRoot);
            try
            {
                TestQuotaRotationAndSegmentSplitting(Path.Combine(tempRoot, "quota"));
                TestAbruptCrashRecoveryAndProtectedPool(Path.Combine(tempRoot, "crash-recovery"));
                TestDeduplicationAndPrivacyRedaction(Path.Combine(tempRoot, "dedup-redact"));
                TestMainThreadFreezeWatchdog(Path.Combine(tempRoot, "watchdog"));
                TestScenarioRuntimeVmInstrumentation(Path.Combine(tempRoot, "vm-trace"));
                TestAboutExportDialogProgressAndZipArchive(Path.Combine(tempRoot, "about-export"));
                Debug.Log("LOVEPLUS_DIAGNOSTIC_LOGGING_SMOKE_OK");
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempRoot))
                        Directory.Delete(tempRoot, recursive: true);
                }
                catch
                {
                    // Best-effort cleanup under Builds/tmp/.
                }
            }
        }

        private static void TestQuotaRotationAndSegmentSplitting(string dir)
        {
            var quotas = new LovePlusDiagnosticQuotaOptions
            {
                MaxTotalBytes = 120 * 1024,
                MaxNormalPoolBytes = 84 * 1024,
                MaxAbnormalPoolBytes = 36 * 1024,
                MaxSegmentBytes = 22 * 1024,
                FlushIntervalMs = 50,
                EnableWatchdog = false
            };

            using (var svc = new LovePlusDiagnosticLogService(dir, quotas, sessionHeaderBlock: "QuotaTest Session #1"))
            {
                for (var i = 0; i < 1600; i++)
                {
                    svc.Log("FLOW", DiagnosticLevel.Info, $"Quota stress entry #{i:D4} payload=0123456789abcdef0123456789abcdef");
                }
                svc.Flush(2000, flushToDisk: true);

                var stats = svc.GetStorageStats();
                Require(stats.TotalFileCount >= 2, "Segment rotation must split oversized session logs into multiple segment files.");
                Require(stats.TotalBytes <= quotas.MaxTotalBytes + 4096,
                    $"Total log bytes {stats.TotalBytes} exceeded quota cap {quotas.MaxTotalBytes}.");
                svc.ShutdownClean();
            }

            var filesAfterClose = Directory.GetFiles(dir, "*.log");
            var finalBytes = filesAfterClose.Sum(f => new FileInfo(f).Length);
            Require(finalBytes <= quotas.MaxTotalBytes,
                $"Final closed log directory size {finalBytes} must be strictly <= {quotas.MaxTotalBytes}.");
            var newestText = File.ReadAllText(filesAfterClose.OrderBy(f => f, StringComparer.Ordinal).Last(), Encoding.UTF8);
            Require(newestText.Contains("entry #1599"), "Latest log entries must be retained after rolling rotation.");
        }

        private static void TestAbruptCrashRecoveryAndProtectedPool(string dir)
        {
            var quotas = new LovePlusDiagnosticQuotaOptions
            {
                MaxTotalBytes = 100 * 1024,
                MaxNormalPoolBytes = 48 * 1024,
                MaxAbnormalPoolBytes = 48 * 1024,
                MaxSegmentBytes = 20 * 1024,
                FlushIntervalMs = 50,
                EnableWatchdog = false
            };

            // 1. Session A dies abruptly in foreground (clean=0, paused=0).
            var crashSession = new LovePlusDiagnosticLogService(dir, quotas);
            crashSession.Heartbeat(412, "LoverDate", "剧情演出画面", "0x140076057f000000#149@b07");
            crashSession.Log("FLOW", DiagnosticLevel.Info, "CRITICAL_BEFORE_CRASH_MARKER_7788");
            crashSession.SimulateAbruptCrashForTests();

            // 2. Session B starts, detects Session A's dirty foreground termination, promotes it to abnormal-*.log,
            //    and then exits while paused in background (clean=0, paused=1 -> normal mobile swipe, NOT abnormal!).
            var bgSwipeSession = new LovePlusDiagnosticLogService(dir, quotas);
            Require(bgSwipeSession.RecoveredPreviousAbnormalExit,
                "Next launch must detect abrupt foreground crash of previous session.");
            Require(bgSwipeSession.PreviousAbnormalSummary.Contains("0x140076057f000000#149@b07"),
                "Recovered abnormal summary must preserve the last active script location.");
            bgSwipeSession.SetApplicationPaused(true);
            bgSwipeSession.SimulateAbruptCrashForTests();

            // 3. Run 6 normal sessions generating enough volume to completely evict old normal logs,
            //    and verify Session B was NOT promoted to abnormal while Session A's abnormal-*.log survived!
            for (var s = 0; s < 6; s++)
            {
                using var normalSession = new LovePlusDiagnosticLogService(dir, quotas);
                if (s == 0)
                {
                    Require(!normalSession.RecoveredPreviousAbnormalExit,
                        "Swiping an already-paused background mobile session without errors must not trigger a false-positive crash report.");
                }
                for (var i = 0; i < 220; i++)
                {
                    normalSession.Log("FLOW", DiagnosticLevel.Info, $"Normal filler session={s} line={i} padding=abcdefghij0123456789");
                }
                normalSession.ShutdownClean();
            }

            var abnormalFiles = Directory.GetFiles(dir, "abnormal-*.log");
            Require(abnormalFiles.Length == 1, $"Expected exactly 1 protected abnormal log file, found {abnormalFiles.Length}.");
            var abnormalContent = File.ReadAllText(abnormalFiles[0], Encoding.UTF8);
            Require(abnormalContent.Contains("CRITICAL_BEFORE_CRASH_MARKER_7788") &&
                    abnormalContent.Contains("ABNORMAL_EXIT_RECOVERED"),
                "Protected abnormal log must preserve pre-crash trail and recovery footer across many subsequent restarts.");
        }

        private static void TestDeduplicationAndPrivacyRedaction(string dir)
        {
            var fakePersistent = Path.Combine(dir, "fake-persistent");
            var fakeHome = "/" + "Users" + "/secret_alice/Documents/save01.json";
            var quotas = new LovePlusDiagnosticQuotaOptions
            {
                FlushIntervalMs = 40,
                DeduplicateWindowMs = 2000,
                EnableWatchdog = false
            };

            using (var svc = new LovePlusDiagnosticLogService(dir, quotas, persistentDataPath: fakePersistent))
            {
                svc.SetPlayerNameRedaction("渡边测试姓", "太郎测试名", "阿太昵称");
                for (var i = 0; i < 120; i++)
                {
                    svc.Log("UNITY", DiagnosticLevel.Error, "NullReferenceException: Material shader missing in Update()");
                }
                svc.Log("SAVE", DiagnosticLevel.Info,
                    $"Loaded player=渡边测试姓/太郎测试名(阿太昵称) from {fakePersistent}/saves/save01.json and {fakeHome}");
                svc.ShutdownClean();
            }

            var logFiles = Directory.GetFiles(dir, "*.log");
            Require(logFiles.Length >= 1, "Expected log file output.");
            var text = string.Join("\n", logFiles.Select(f => File.ReadAllText(f, Encoding.UTF8)));

            var occurrences = text.Split(new[] { "NullReferenceException: Material shader missing" }, StringSplitOptions.None).Length - 1;
            Require(occurrences == 1 && text.Contains("重复了 119 次"),
                $"Log storm deduplication failed; expected 1 occurrence + repeat count 119, got occurrences={occurrences}.");
            Require(!text.Contains("secret_alice") && text.Contains("<redacted>"),
                "User home path segment was not redacted.");
            Require(!text.Contains("fake-persistent") && text.Contains("<persistentDataPath>"),
                "persistentDataPath was not redacted.");
            Require(!text.Contains("渡边测试姓") && !text.Contains("太郎测试名") && !text.Contains("阿太昵称") && text.Contains("<Player>"),
                "Player custom profile names were not redacted from logs.");
        }

        private static void TestMainThreadFreezeWatchdog(string dir)
        {
            var quotas = new LovePlusDiagnosticQuotaOptions
            {
                FlushIntervalMs = 50,
                WatchdogFreezeThresholdMs = 160,
                WatchdogEscalationThresholdMs = 5000,
                EnableWatchdog = true
            };

            using (var svc = new LovePlusDiagnosticLogService(dir, quotas))
            {
                svc.Heartbeat(901, "Story", "剧情演出画面", "0x01003d007c000000#15@b02");
                Thread.Sleep(320);

                // While main thread is still "frozen", verify the watchdog ALREADY flushed the stall record to disk!
                var liveFiles = Directory.GetFiles(dir, "*.log");
                Require(liveFiles.Length == 1, "Expected active log file during freeze.");
                string midFreezeText;
                using (var fs = new FileStream(liveFiles[0], FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(fs, Encoding.UTF8))
                {
                    midFreezeText = reader.ReadToEnd();
                }
                Require(midFreezeText.Contains("[WATCHDOG][FREEZE]") &&
                        midFreezeText.Contains("0x01003d007c000000#15@b02"),
                    "Watchdog must flush main-thread freeze context to disk while the freeze is active.");

                // Resume main-thread heartbeats and confirm recovery is logged and session is promoted to abnormal on exit.
                svc.Heartbeat(902, "Story", "剧情演出画面", "0x01003d007c000000#15@b03");
                Thread.Sleep(120);
                svc.ShutdownClean();
            }

            var abnormal = Directory.GetFiles(dir, "abnormal-*.log");
            Require(abnormal.Length == 1, "Session that experienced a watchdog freeze must be preserved in abnormal-*.log.");
            var finalText = File.ReadAllText(abnormal[0], Encoding.UTF8);
            Require(finalText.Contains("[WATCHDOG][RECOVER]"), "Watchdog recovery event must be recorded when main thread resumes.");
        }

        private static void TestScenarioRuntimeVmInstrumentation(string dir)
        {
            var quotas = new LovePlusDiagnosticQuotaOptions { FlushIntervalMs = 40, EnableWatchdog = false };
            using (var svc = new LovePlusDiagnosticLogService(dir, quotas))
            {
                using (LovePlusDiagnosticLogger.PushTestService(svc))
                {
                    var registry = new NativeCommandRegistry();
                    registry.Register(65510, ctx => ScenarioCommandResult.Completed(ctx.Arguments[0] + 5u));
                    registry.Register(65511, _ => ScenarioCommandResult.Suspended(
                        new ScenarioAsyncTicket(
                            ScenarioTicketKind.Choice,
                            payload: 3u,
                            label: "test-choice",
                            resumeValueBinding: ScenarioResumeValueBinding.ArgumentSlot0AndOperationResult)));

                    static ScenarioExpression Const(long v) => new ScenarioExpression { kind = "constant", value = new JValue(v) };

                    var obj = new ScenarioObjectIr
                    {
                        index = 3,
                        route = new ScenarioDispatchRoute { dispatch_route_high = 0x14007605u, dispatch_route_low = 0x7f000000u },
                        entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "b0", code_offset = 0 } },
                        blocks = new[]
                        {
                            new ScenarioBasicBlock
                            {
                                label = "b0",
                                offset = 0,
                                operations = new[]
                                {
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 65510,
                                        function = "testAddFive",
                                        argument_count = 1,
                                        arguments = new[] { new ScenarioArgument { push_index = 0, value = Const(10) } },
                                        source_offsets = new[] { 4 }
                                    },
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 65511,
                                        function = "testPromptChoice",
                                        argument_count = 0,
                                        arguments = Array.Empty<ScenarioArgument>(),
                                        source_offsets = new[] { 12 }
                                    }
                                },
                                state_out = new ScenarioBlockState
                                {
                                    accumulator = new ScenarioExpression { kind = "operation_result", source_offset = 4 },
                                    condition_flag = Const(1)
                                },
                                terminator = new ScenarioTerminator
                                {
                                    op = "jump_if",
                                    sense = "true",
                                    condition = Const(1),
                                    target = "b1",
                                    fallthrough = "b2"
                                }
                            },
                            new ScenarioBasicBlock
                            {
                                label = "b1",
                                offset = 24,
                                operations = Array.Empty<ScenarioOperation>(),
                                state_out = new ScenarioBlockState
                                {
                                    accumulator = new ScenarioExpression { kind = "block_input", name = "accumulator" },
                                    condition_flag = Const(0)
                                },
                                terminator = new ScenarioTerminator
                                {
                                    op = "return",
                                    value = new ScenarioExpression { kind = "block_input", name = "accumulator" }
                                }
                            },
                            new ScenarioBasicBlock
                            {
                                label = "b2",
                                offset = 32,
                                operations = Array.Empty<ScenarioOperation>(),
                                state_out = new ScenarioBlockState { accumulator = Const(0), condition_flag = Const(0) },
                                terminator = new ScenarioTerminator { op = "return", value = Const(0) }
                            }
                        }
                    };

                    var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                    var status = runtime.Start(obj, 0);
                    Require(status == ScenarioRuntimeStatus.Suspended,
                        $"VM should suspend on test choice ticket (got {status}, err={runtime.Error?.Message}).");
                    status = runtime.Resume(runtime.PendingTicket, 2u);
                    Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 15u,
                        "VM should resume choice and complete with accumulator 15.");
                }
                svc.ShutdownClean();
            }

            var logText = File.ReadAllText(Directory.GetFiles(dir, "*.log")[0], Encoding.UTF8);
            Require(logText.Contains("SCRIPT_START") &&
                    logText.Contains("fn=65510(testAddFive) args=[10] -> 15") &&
                    logText.Contains("VM_SUSPEND") &&
                    logText.Contains("CHOICE_PICK") &&
                    logText.Contains("selected=2") &&
                    logText.Contains("b0 -> b1 (cond=1 acc=15 taken)") &&
                    logText.Contains("SCRIPT_DONE"),
                "VM instrumentation log is missing expected lifecycle, native command, choice pick, or branch traces.");
        }

        private static void TestAboutExportDialogProgressAndZipArchive(string dir)
        {
            var logsDir = Path.Combine(dir, "logs");
            var savesDir = Path.Combine(dir, "saves");
            var outDir = Path.Combine(dir, "exported");
            Directory.CreateDirectory(logsDir);
            Directory.CreateDirectory(savesDir);
            Directory.CreateDirectory(outDir);

            // Populate save JSONs AND private media directories (photographs/ and save01.3ds/) that MUST be excluded.
            File.WriteAllText(Path.Combine(savesDir, "save01.json"), "{\"schema\":\"loveplus-save-v3\",\"revision\":7}", Encoding.UTF8);
            File.WriteAllText(Path.Combine(savesDir, "shared-band.json"), "{\"band\":1}", Encoding.UTF8);
            File.WriteAllText(Path.Combine(savesDir, "save-select-cache.json"), "{\"cache\":true}", Encoding.UTF8);
            Directory.CreateDirectory(Path.Combine(savesDir, "photographs", "save01"));
            File.WriteAllBytes(Path.Combine(savesDir, "photographs", "save01", "private-photo.png"), new byte[] { 1, 2, 3, 4 });
            Directory.CreateDirectory(Path.Combine(savesDir, "save01.3ds"));
            File.WriteAllBytes(Path.Combine(savesDir, "save01.3ds", "extdata.bin"), new byte[] { 5, 6, 7, 8 });

            GameObject canvasGo = null;
            try
            {
                using var svc = new LovePlusDiagnosticLogService(
                    logsDir,
                    new LovePlusDiagnosticQuotaOptions { FlushIntervalMs = 40, EnableWatchdog = false });
                svc.Log("FLOW", DiagnosticLevel.Info, "EXPORT_ARCHIVE_SMOKE_TRAIL_LINE");
                svc.Flush(1000, flushToDisk: true);

                canvasGo = new GameObject("DiagExportSmokeCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var settings = new LovePlusGameSettingsState();
                var overlay = canvasGo.AddComponent<LovePlusGameSettingsOverlay>();
                overlay.Initialize(canvasGo.transform, font, settings, _ => { });
                overlay.DiagnosticLogServiceProvider = () => svc;
                overlay.SaveDirectoryProvider = () => savesDir;
                overlay.ActiveSaveSlotProvider = () => "save01";
                overlay.BugReportProvider = () => "=== Smoke Summary Header ===";

                string exportedZip1 = null;
                overlay.DiagnosticArchiveSaveHandler = (tempZip, fileName, onSaved, _) =>
                {
                    exportedZip1 = Path.Combine(outDir, "with-save-" + fileName);
                    File.Copy(tempZip, exportedZip1, overwrite: true);
                    onSaved("ok");
                };

                overlay.ShowAbout(LovePlusGameSettingsHost.Title, null);
                RequireTransform(canvasGo.transform, "About Export Logs Item").GetComponent<LovePlusOptionMenuItem>().onClick.Invoke();
                Require(overlay.IsExportLogsDialogVisible && overlay.ExportLogsIncludeSaveData,
                    "Export Logs dialog must open with Include Save Data checked by default.");

                // Step the export coroutine frame-by-frame to verify the progress loading dialog & spinner stay visible without freezing.
                var routine = overlay.CreateExportDiagnosticLogsCoroutineForTests();
                Require(routine.MoveNext(), "Export coroutine must yield first frame after showing progress dialog.");
                Require(overlay.IsExportLogsProgressVisible, "Progress loading dialog must be visible while compressing.");
                var progressDialog = RequireTransform(canvasGo.transform, "About Log Export Progress Dialog").GetComponent<LovePlusInformationDialog>();
                Require(progressDialog != null && progressDialog.LoadingIndicator != null &&
                        progressDialog.LoadingIndicator.gameObject.activeSelf,
                    "Progress loading dialog must display an active LovePlusLoadingSpinner during compression.");

                // Back button must be blocked while export is in flight.
                overlay.Back();
                Require(overlay.IsExportLogsProgressVisible, "Back must not dismiss the progress dialog mid-compression.");

                var safetyTicks = 0;
                while (routine.MoveNext())
                {
                    if (++safetyTicks > 5000)
                        throw new TimeoutException("Export coroutine did not finish within expected iterations.");
                    Thread.Sleep(2);
                }

                Require(!string.IsNullOrEmpty(exportedZip1) && File.Exists(exportedZip1), "Export with save data did not produce a .zip file.");
                using (var zip = ZipFile.OpenRead(exportedZip1))
                {
                    var names = zip.Entries.Select(e => e.FullName).ToArray();
                    Require(names.Contains("diagnostic-summary.txt"), "ZIP missing diagnostic-summary.txt.");
                    Require(names.Any(n => n.StartsWith("logs/session-", StringComparison.Ordinal) && n.EndsWith(".log", StringComparison.Ordinal)),
                        "ZIP missing rolling log file.");
                    Require(names.Contains("saves/save01.json") && names.Contains("saves/shared-band.json") && names.Contains("saves/active-slot.txt"),
                        "ZIP with Include Save Data ON must include save01.json, shared-band.json, and active-slot.txt.");
                    Require(!names.Any(n => n.Contains("save-select-cache.json") || n.Contains("photographs/") || n.Contains(".3ds/")),
                        "ZIP must strictly exclude photographs/, *.3ds/ personal media, and save-select-cache.json.");

                    using var summaryReader = new StreamReader(zip.GetEntry("diagnostic-summary.txt").Open(), Encoding.UTF8);
                    var summaryText = summaryReader.ReadToEnd();
                    Require(summaryText.Contains("Smoke Summary Header") && summaryText.Contains("save01"),
                        "diagnostic-summary.txt did not include bug report header and active slot metadata.");
                }

                // Dismiss acknowledgement dialog, reopen Export Logs dialog, uncheck Include Save Data, and verify logs-only ZIP.
                progressDialog.ConfirmButton.onClick.Invoke();
                Require(!overlay.IsAboutModalVisible, "Confirming export acknowledgement must close the progress modal.");

                string exportedZip2 = null;
                overlay.DiagnosticArchiveSaveHandler = (tempZip, fileName, onSaved, _) =>
                {
                    exportedZip2 = Path.Combine(outDir, "logs-only-" + fileName);
                    File.Copy(tempZip, exportedZip2, overwrite: true);
                    onSaved("ok");
                };

                RequireTransform(canvasGo.transform, "About Export Logs Item").GetComponent<LovePlusOptionMenuItem>().onClick.Invoke();
                RequireTransform(canvasGo.transform, "About Export Include Save Toggle").GetComponent<LovePlusOptionMenuItem>().onClick.Invoke();
                Require(!overlay.ExportLogsIncludeSaveData, "Include Save Data toggle should now be OFF.");
                RequireTransform(canvasGo.transform, "About Export Logs Confirm").GetComponent<LovePlusStandardButton>().onClick.Invoke();

                Require(!string.IsNullOrEmpty(exportedZip2) && File.Exists(exportedZip2), "Logs-only export did not produce a .zip file.");
                using (var zip2 = ZipFile.OpenRead(exportedZip2))
                {
                    var names2 = zip2.Entries.Select(e => e.FullName).ToArray();
                    Require(names2.Contains("diagnostic-summary.txt") && names2.Any(n => n.StartsWith("logs/", StringComparison.Ordinal)),
                        "Logs-only ZIP must contain diagnostic-summary.txt and logs/*.log.");
                    Require(!names2.Any(n => n.StartsWith("saves/", StringComparison.Ordinal)),
                        "Logs-only ZIP (Include Save Data OFF) must not include any saves/ entries.");
                }
            }
            finally
            {
                if (canvasGo != null)
                    UnityEngine.Object.DestroyImmediate(canvasGo);
            }
        }

        private static Transform RequireTransform(Transform root, string exactName)
        {
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == exactName)
                    return child;
            }
            throw new InvalidOperationException($"Missing required UI transform '{exactName}'.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("LovePlusDiagnosticLoggingSmokeTest failed: " + message);
        }
    }
}
