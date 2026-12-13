using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    //Real common shop factory and VM; explicit wallet/clock/stock fixtures.
    //Activity/GiftStore styles are not full outing/Skip/p939 journeys.
    public static class LovePlusShopSelectionWaitSmokeTest
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var onlyRebound = Environment.GetEnvironmentVariable("LOVEPLUS_SHOP_ONLY_REBOUND") == "1";
            var holder = new GameObject("Shop selection wait host"); holder.SetActive(false);
            var ui = new GameObject("Shop selection canvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(() => false);
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(background, "dynamicPresentation", dynamicBackground);
                Set(host, "allPresentationBarrier", barrier); Set(host, "safeAreaRoot", ui.GetComponent<RectTransform>());
                Set(host, "uiFont", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                foreach (var style in new[] { LovePlusShopMenuPanel.Style.Activity, LovePlusShopMenuPanel.Style.GiftStore })
                {
                    if (onlyRebound) { CheckReboundScope(host, sink, driver, dynamicBackground, barrier, style); continue; }
                    foreach (var prefix in new[] { 0, 1, 63, 64 })
                    foreach (var inputFirst in new[] { false, true })
                    foreach (var cancel in new[] { false, true })
                        Check(host, sink, driver, dynamicBackground, barrier, style, prefix, inputFirst, cancel, null);
                    foreach (var fault in new[] { false, true })
                    foreach (var ready in new[] { false, true })
                        Check(host, sink, driver, dynamicBackground, barrier, style, 64, ready, false, fault);
                    CheckEdges(host, sink, driver, dynamicBackground, barrier, style, false);
                    CheckEdges(host, sink, driver, dynamicBackground, barrier, style, true);
                    CheckLateEnd(host, sink, driver, dynamicBackground, style);
                    foreach (var replace in new[] { false, true })
                        CheckNextRequest(host, sink, driver, dynamicBackground, style, replace);
                    CheckReboundScope(host, sink, driver, dynamicBackground, barrier, style);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); UnityEngine.Object.DestroyImmediate(ui); }
            Debug.Log("LOVEPLUS_SHOP_SELECTION_WAIT_OK:" + (onlyRebound ? 2 : 52) + " common host/UI cases, checks=" + checks +
                ";0/1/63/64 bank, input after old wait retirement, frozen choice/cancel, original909/910 clear, " +
                "payment once, later zero-argument908, ready/unready END/fault, absent child, idle full bank, " +
                "late END, same-VM request/session replacement and old wait after process rebind; no graphical/full-journey claim.");
        }

        private static void Check(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink, ScenarioRuntimeDriver driver,
            LovePlusDynamicBackgroundPresentationController background, ScenarioAllPresentationBarrier barrier,
            LovePlusShopMenuPanel.Style style, int prefix, bool inputFirst, bool cancel, bool? retirement)
        {
            var game = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(game);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            var wallet = new LovePlusLoverWallet(); wallet.Add(5000); var initialBalance = wallet.balance;
            var showCount = 0;
            LovePlusShopMenuPanel panel = null;
            void Close() { panel?.Dispose(); panel = null; }
            var shop = new LovePlusLoverShopSession(inventory, new DateTime(2026, 10, 25, 12, 0, 0), 0, _ => 3,
                20, 1, wallet.TrySpend, value =>
                {
                    showCount++;
                    Close();
                    panel = (LovePlusShopMenuPanel)Call(host, "CreateShopMenu", "Shop wait UI", "QA Shop", "商店", value,
                        (Func<int>)(() => wallet.balance), (Func<bool>)(() => true), (Action)Close, style);
                }, new LovePlusLoverSharedStock(game, inventory));
            shop.BindRegisteredWait(value => (ScenarioAsyncTicket)Call(host, "CreateRegisteredShopWait", value));
            var commands = LovePlusNativeCommands.CreateDefault(sink,
                createAllWaitTicket: () => (ScenarioAsyncTicket)Call(host, "CreateScenarioAllWaitTicket"));
            LovePlusLoverShopSession.Register(commands);
            var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "Shop test checkpoint");
            commands.Register(2000, _ => ScenarioCommandResult.Suspended(checkpoint));
            driver.Initialize(game, commands); LovePlusLoverShopSession.Attach(driver.Runtime, shop);
            var queryValues = new List<uint>(); var commandReturns = new List<uint>();
            driver.Runtime.NativeCommandExecuted += (context, result) =>
            {
                if (context.Operation.function_id is 909 or 910) queryValues.Add(result.ReturnValue);
                if (context.Operation.function_id == 908) commandReturns.Add(result.ReturnValue);
            };
            var operations = Enumerable.Range(0, prefix).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                .Append(LoverDateScriptSmokeTest.Call(908, 17, 19, 9)).ToList();
            if (prefix == 64 && retirement == null)
            {
                operations.Add(LoverDateScriptSmokeTest.Call(1));
                operations.Add(LoverDateScriptSmokeTest.Call(910));
                operations.Add(LoverDateScriptSmokeTest.Call(910));
                operations.Add(LoverDateScriptSmokeTest.Call(909));
                operations.Add(LoverDateScriptSmokeTest.Call(2000));
                operations.Add(LoverDateScriptSmokeTest.Call(908));
            }
            foreach (var id in new[] { 910, 910, 909, 909 }) operations.Add(LoverDateScriptSmokeTest.Call(id));
            var program = NativeAsyncRegistrationSmokeTest.Program(operations.ToArray());
            Set(background, "loading", true);
            Need(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended, "Shop failed to suspend: " + driver.Runtime.Error);
            var runtime = driver.Runtime; var wait = runtime.PendingTicket;
            Need(panel != null && shop.IsPending && shop.Ticket != null && showCount == 1 &&
                barrier.OwnsScopedWait(runtime, wait), "Shop replaced the original retained wait with its own ticket.");
            Need(runtime.RegisteredAsyncCommands.Count == Math.Min(64, prefix + 1) &&
                runtime.RegisteredAsyncCommands.Last() == (prefix == 64 ? 55u : 908u), "Shop changed its retained bank.");
            var offer = shop.Offers[0]; var price = shop.Price(0); var visible = panel;
            var input = Button(visible, cancel ? "QA Shop Cancel" : "QA Shop Product 0").onClick;
            void Choose()
            {
                input.Invoke();
                if (!cancel)
                {
                    Need(shop.IsPending && wallet.balance == initialBalance, "Shop preview spent money.");
                    Button(visible, "QA Shop Confirm").onClick.Invoke();
                    Button(visible, "Information Confirm").onClick.Invoke();
                }
                Need(!shop.IsPending && shop.Ticket == null && panel == null &&
                    wallet.balance == initialBalance - (cancel ? 0 : price), "Shop input failed or used the wrong payment.");
                Need(runtime.ProcessKvs.Read(0x27ff18cc) == 0 && runtime.ProcessKvs.Read(0x05fea77b) == uint.MaxValue,
                    "Shop UI published KVS before its actual908 poll.");
                if (!cancel) Need(offer.Category == 6 && inventory.owned[offer.ItemId], "Shop input lost its actual purchase.");
                input.Invoke(); Need(wallet.balance == initialBalance - (cancel ? 0 : price), "Stale input purchased twice.");
            }
            if (inputFirst) Choose();
            if (prefix > 0) Need(!barrier.IsComplete(wait), "Shop skipped the busy background.");
            Set(background, "loading", false);
            if (retirement.HasValue)
            {
                if (retirement.Value) runtime.ReportExternalFailure(new OperationCanceledException("Shop wait fault fixture"));
                else Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Completed, "Unpolled shop END failed: " + runtime.Error);
                input.Invoke();
                Need(!shop.IsPending && shop.Ticket == null && (visible.Root == null || !visible.Root.activeSelf) &&
                    wallet.balance == initialBalance - (inputFirst ? price : 0), "Retired shop kept its page or accepted old input.");
                Need(queryValues.All(value => value == 0 || value == uint.MaxValue), "Unpolled END published a choice.");
                return;
            }
            if (prefix == 64)
            {
                Need(barrier.IsComplete(wait), "Unregistered shop blocked the full bank.");
                Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(runtime.PendingTicket, checkpoint),
                    "Full-bank shop or empty all-wait consumed its child: " + runtime.Error);
                Need(queryValues.SequenceEqual(new[] { uint.MaxValue, 0u, 0u }), "Unretained shop was published, or910 did not reset to0.");
                if (!inputFirst)
                {
                    //Queries consumed the initial values before this UI input.
                    input.Invoke();
                    if (!cancel)
                    {
                        Button(visible, "QA Shop Confirm").onClick.Invoke();
                        Button(visible, "Information Confirm").onClick.Invoke();
                    }
                    Need(!shop.IsPending && wallet.balance == initialBalance - (cancel ? 0 : price),
                        "Shop rejected input after the old ticket retired.");
                }
                Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Completed, "Later zero-argument908 failed: " + runtime.Error);
            }
            else
            {
                if (!inputFirst) { Need(!barrier.IsComplete(wait), "Unconfirmed shop was skipped."); Choose(); }
                Need(barrier.IsComplete(wait), "Ready shop did not finish its retained wait.");
                Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Completed, "Shop continuation failed: " + runtime.Error);
            }
            // The early queries in the saturated case deleted both KVS slots.
            // The later zero-argument 908 polls but cannot publish to absent keys.
            var expected = prefix == 64 ? new uint[4] :
                new[] { cancel ? uint.MaxValue : (uint)offer.ItemId, 0u, cancel ? 0u : (uint)offer.Category, 0u };
            Need(queryValues.Skip(prefix == 64 ? 3 : 0).SequenceEqual(expected), "Original909/910 publication/reset differs.");
            Need(commandReturns.SequenceEqual(prefix == 64 ? new[] { 3u, 0u } : new[] { 3u }) &&
                runtime.RegisteredAsyncCommands.Count == 0 && showCount == 1, "Shop lost arity, re-opened or repeated offers.");
            input.Invoke(); Need(wallet.balance == initialBalance - (cancel ? 0 : price), "Shop charged again after END.");
        }

        private static void CheckEdges(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink, ScenarioRuntimeDriver driver,
            LovePlusDynamicBackgroundPresentationController background, ScenarioAllPresentationBarrier barrier,
            LovePlusShopMenuPanel.Style style, bool idleFull)
        {
            var game = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(game);
            var inventory = LovePlusLoverItemInventory.CreateNew(); var balance = 5000;
            LovePlusShopMenuPanel panel = null;
            var shows = 0;
            var shop = new LovePlusLoverShopSession(inventory, new DateTime(2026, 10, 25), 0, _ => 3, 20, 1,
                price => { balance -= price; return true; }, value =>
                {
                    shows++;
                    panel = (LovePlusShopMenuPanel)Call(host, "CreateShopMenu", "Shop edge UI", "QA Edge", "商店", value,
                        (Func<int>)(() => balance), (Func<bool>)(() => true), (Action)(() => panel?.Dispose()), style);
                }, new LovePlusLoverSharedStock(game, inventory));
            shop.BindRegisteredWait(value => (ScenarioAsyncTicket)Call(host, "CreateRegisteredShopWait", value));
            var commands = LovePlusNativeCommands.CreateDefault(sink);
            LovePlusLoverShopSession.Register(commands);
            driver.Initialize(game, commands); LovePlusLoverShopSession.Attach(driver.Runtime, shop);
            var operations = idleFull ? Enumerable.Range(0, 64).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                .Append(LoverDateScriptSmokeTest.Call(908, 9)).ToArray() : new[] { LoverDateScriptSmokeTest.Call(908) };
            Set(background, "loading", false);
            var status = driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations));
            if (idleFull)
                Need(status == ScenarioRuntimeStatus.Completed && shows == 1 && !shop.IsPending && shop.Ticket == null &&
                    (panel.Root == null || !panel.Root.activeSelf) && balance == 5000,
                    "Idle full bank threw, waited for unretained input or retained its page.");
            else
            {
                var wait = driver.Runtime.PendingTicket;
                Need(status == ScenarioRuntimeStatus.Suspended && shows == 0 && shop.Ticket == null &&
                    barrier.OwnsScopedWait(driver.Runtime, wait) && !barrier.IsComplete(wait),
                    "Absent original908 child was treated as complete.");
                shop.Retire();
                Need(!shop.OwnsProcess(driver.Runtime) && balance == 5000, "Retired shop kept its owner or changed payment.");
                driver.Runtime.ReportExternalFailure(new OperationCanceledException("Absent shop fixture cleanup"));
            }
        }

        private static void CheckLateEnd(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink, ScenarioRuntimeDriver driver,
            LovePlusDynamicBackgroundPresentationController background, LovePlusShopMenuPanel.Style style)
        {
            LovePlusShopMenuPanel currentPanel = null;
            (LovePlusLoverShopSession Shop, ScenarioRuntime Runtime, LovePlusShopMenuPanel Panel) Start(ScenarioRuntimeDriver owner)
            {
                var game = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(game);
                var inventory = LovePlusLoverItemInventory.CreateNew();
                var shop = new LovePlusLoverShopSession(inventory, new DateTime(2026, 10, 25), 0, _ => 3, 20, 1, _ => true,
                    value =>
                    {
                        currentPanel?.Dispose();
                        currentPanel = (LovePlusShopMenuPanel)Call(host, "CreateShopMenu", "Shop late END", "QA Late", "商店", value,
                            (Func<int>)(() => 5000), (Func<bool>)(() => true),
                            (Action)(() => { currentPanel?.Dispose(); currentPanel = null; }), style);
                    }, new LovePlusLoverSharedStock(game, inventory));
                shop.BindRegisteredWait(value => (ScenarioAsyncTicket)Call(host, "CreateRegisteredShopWait", value));
                var commands = LovePlusNativeCommands.CreateDefault(sink); LovePlusLoverShopSession.Register(commands);
                owner.Initialize(game, commands); LovePlusLoverShopSession.Attach(owner.Runtime, shop);
                Set(background, "loading", true);
                Need(owner.StartScenario(NativeAsyncRegistrationSmokeTest.Program(Enumerable.Range(0, 64)
                    .Select(_ => LoverDateScriptSmokeTest.Call(55, 0)).Append(LoverDateScriptSmokeTest.Call(908, 9)).ToArray())) ==
                    ScenarioRuntimeStatus.Suspended, "Late shop fixture did not suspend.");
                return (shop, owner.Runtime, currentPanel);
            }
            var old = Start(driver);
            var stale = Button(old.Panel, "QA Late Cancel").onClick;
            var newDriver = driver.gameObject.AddComponent<ScenarioRuntimeDriver>(); Set(host, "scenarioDriver", newDriver);
            var next = Start(newDriver);
            try
            {
                //An explicit old transport delivery, not a natural root overlap.
                Need(old.Runtime.Resume(old.Runtime.PendingTicket, 999) == ScenarioRuntimeStatus.Completed, "Old shop END failed.");
                stale.Invoke();
                Need(!old.Shop.IsPending && next.Shop.IsPending && ReferenceEquals(currentPanel, next.Panel) &&
                    next.Panel.Root != null && next.Panel.Root.activeSelf, "Old shop END/input closed the new page.");
            }
            finally
            {
                next.Runtime.ReportExternalFailure(new OperationCanceledException("Shop late END fixture cleanup"));
                Set(host, "scenarioDriver", driver); UnityEngine.Object.DestroyImmediate(newDriver);
            }
        }

        private static void CheckNextRequest(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink, ScenarioRuntimeDriver driver,
            LovePlusDynamicBackgroundPresentationController background, LovePlusShopMenuPanel.Style style, bool replaceSession)
        {
            var game = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(game);
            var inventory = LovePlusLoverItemInventory.CreateNew(); var closes = 0;
            LovePlusShopMenuPanel panel = null;
            LovePlusLoverShopSession Create() => new LovePlusLoverShopSession(inventory, new DateTime(2026, 10, 25), 0,
                _ => 3, 20, 1, _ => true, value =>
                {
                    panel?.Dispose();
                    panel = (LovePlusShopMenuPanel)Call(host, "CreateShopMenu", "Shop request UI", "QA Request", "商店", value,
                        (Func<int>)(() => 5000), (Func<bool>)(() => true),
                        (Action)(() => { closes++; panel?.Dispose(); panel = null; }), style);
                }, new LovePlusLoverSharedStock(game, inventory));
            var shop = Create();
            shop.BindRegisteredWait(value => (ScenarioAsyncTicket)Call(host, "CreateRegisteredShopWait", value));
            var commands = LovePlusNativeCommands.CreateDefault(sink); LovePlusLoverShopSession.Register(commands);
            var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "Next shop request checkpoint");
            commands.Register(2000, _ => ScenarioCommandResult.Suspended(checkpoint));
            driver.Initialize(game, commands); LovePlusLoverShopSession.Attach(driver.Runtime, shop);
            var operations = Enumerable.Range(0, 64).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                .Append(LoverDateScriptSmokeTest.Call(908, 9)).Append(LoverDateScriptSmokeTest.Call(2000))
                .Concat(Enumerable.Range(0, 64).Select(_ => LoverDateScriptSmokeTest.Call(55, 0)))
                .Append(LoverDateScriptSmokeTest.Call(908, 9)).ToArray();
            Set(background, "loading", true);
            Need(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) == ScenarioRuntimeStatus.Suspended,
                "Next-request shop did not suspend.");
            Set(background, "loading", false);
            Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(driver.Runtime.PendingTicket, checkpoint),
                "Next-request shop did not reach its checkpoint.");
            var observed = false;
            //Registered between the first and second UI's END handlers. The
            //first handler must leave the current second request visible.
            driver.Runtime.ExecutionCompleted += (_, steps) =>
            {
                observed = true;
                Need(closes == 0 && panel != null && panel.Root != null && panel.Root.activeSelf,
                    "An old request/session END handler closed its replacement.");
            };
            if (replaceSession)
            {
                var next = Create(); next.BindRegisteredWait(value => (ScenarioAsyncTicket)Call(host, "CreateRegisteredShopWait", value));
                LovePlusLoverShopSession.Attach(driver.Runtime, next);
            }
            Need(driver.ResumePending() == ScenarioRuntimeStatus.Completed && observed && closes == 1 && panel == null,
                "The latest shop request did not retire its own page exactly once.");
        }

        private static void CheckReboundScope(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink, ScenarioRuntimeDriver driver,
            LovePlusDynamicBackgroundPresentationController background, ScenarioAllPresentationBarrier barrier, LovePlusShopMenuPanel.Style style)
        {
            var game = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(game);
            var inventory = LovePlusLoverItemInventory.CreateNew(); var balance = 5000;
            LovePlusShopMenuPanel panel = null;
            var shop = new LovePlusLoverShopSession(inventory, new DateTime(2026, 10, 25), 0, _ => 3, 20, 1,
                price => { balance -= price; return true; }, value =>
                {
                    panel?.Dispose();
                    panel = (LovePlusShopMenuPanel)Call(host, "CreateShopMenu", "Rebound shop", "QA Rebound", "商店", value,
                        (Func<int>)(() => balance), (Func<bool>)(() => true), (Action)(() => panel?.Dispose()), style);
                }, new LovePlusLoverSharedStock(game, inventory));
            shop.BindRegisteredWait(value => (ScenarioAsyncTicket)Call(host, "CreateRegisteredShopWait", value));
            NativeCommandRegistry Commands()
            {
                var commands = LovePlusNativeCommands.CreateDefault(sink); LovePlusLoverShopSession.Register(commands); return commands;
            }
            driver.Initialize(game, Commands()); LovePlusLoverShopSession.Attach(driver.Runtime, shop);
            Set(background, "loading", true);
            Need(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(55, 0),
                LoverDateScriptSmokeTest.Call(908, 9), LoverDateScriptSmokeTest.Call(910))) == ScenarioRuntimeStatus.Suspended,
                "Old rebound scope did not suspend.");
            var oldRuntime = driver.Runtime; var oldWait = oldRuntime.PendingTicket;
            var nextDriver = driver.gameObject.AddComponent<ScenarioRuntimeDriver>(); Set(host, "scenarioDriver", nextDriver);
            try
            {
                var commands = Commands();
                var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "New VM's independent checkpoint");
                commands.Register(2000, _ => ScenarioCommandResult.Suspended(checkpoint));
                nextDriver.Initialize(game, commands); LovePlusLoverShopSession.Attach(nextDriver.Runtime, shop);
                //A full bank ending20 selects a missing-audio immediate wait.
                //It leaves the old scoped barrier intact while the new VM
                //reaches a different platform ticket with an unretained shop.
                var operations = Enumerable.Range(0, 63).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                    .Append(LoverDateScriptSmokeTest.Call(20)).Append(LoverDateScriptSmokeTest.Call(908, 9))
                    .Append(LoverDateScriptSmokeTest.Call(2000)).ToArray();
                Need(nextDriver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) == ScenarioRuntimeStatus.Suspended &&
                    ReferenceEquals(nextDriver.Runtime.PendingTicket, checkpoint), "New rebound VM lost its actual special dispatch.");
                Button(panel, "QA Rebound Product 0").onClick.Invoke();
                Button(panel, "QA Rebound Confirm").onClick.Invoke();
                Button(panel, "Information Confirm").onClick.Invoke();
                Need(!shop.IsPending && nextDriver.Runtime.ProcessKvs.Read(0x05fea77b) == uint.MaxValue, "New unretained input published early.");
                var before = balance;
                barrier.IsComplete(oldWait);
                Need(nextDriver.Runtime.ProcessKvs.Read(0x05fea77b) == uint.MaxValue && !Get<bool>(shop, "resultPublished") && balance == before &&
                    ReferenceEquals(nextDriver.Runtime.PendingTicket, checkpoint), "Old908 wait published or consumed the rebound VM's choice.");
                Need(oldRuntime.Resume(oldWait, 999) == ScenarioRuntimeStatus.Faulted && shop.OwnsProcess(nextDriver.Runtime) &&
                    nextDriver.Runtime.ProcessKvs.Read(0x05fea77b) == uint.MaxValue && !Get<bool>(shop, "resultPublished") && balance == before,
                    "An explicit old transport delivery read or retired the rebound shop owner.");
            }
            finally
            {
                oldRuntime.ReportExternalFailure(new OperationCanceledException("Old rebound fixture cleanup"));
                nextDriver.Runtime.ReportExternalFailure(new OperationCanceledException("New rebound fixture cleanup"));
                Set(host, "scenarioDriver", driver); UnityEngine.Object.DestroyImmediate(nextDriver);
            }
        }

        private static Button Button(LovePlusShopMenuPanel panel, string name) => panel.Root.GetComponentsInChildren<Button>().Single(x => x.name == name);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Fields).GetValue(owner);
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Fields).SetValue(owner, value);
        private static object Call(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Fields).Invoke(owner, args);
    }
}
