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
    /// <summary>Unmodified retail object control flow with actual gift commands,
    /// flags, visit production, RNG, receipt/effects and SceneData waits.
    /// Actor/audio/touch/resource endpoints and unrelated nested conversations are
    /// declared terminals. Eligibility/graphics/device coverage is separate.</summary>
    public static class GiftInventoryScriptFlowSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private const string CatalogHash = "ccadc481f80219ea95d36f801dcbdecfe92445155dc2d4d274bf95a71f22c89b";
        private static readonly string[] Girls = { "t", "k", "a" };
        private static readonly DateTime At = new DateTime(2026, 11, 15, 16, 23, 41);
        private static int checks, routes;
        private static readonly HashSet<string> coverage = new HashSet<string>();
        private static readonly List<string> routeEvidence = new List<string>();
        public static string CoverageSummary => "checks=" + checks + " routes=" + routes + " executed_sites=" + coverage.Count +
            " sites=" + string.Join(",", coverage.OrderBy(value => value));
        public static string RouteEvidence => string.Join("\n", routeEvidence);
        private static readonly string[][] Sources =
        {
            new[] {"p086","090409a01a5cdf50e7a4863fa1f43de5bbf3e8c1cb4dca51b4492dc0b70c8974","bc2ced3b0e80aaf76d75333406f1fe170d9435768d1ece987040dd672730d5f0","1b8bcce82b8f806cd6a25cfa06a51cc6a1b97cde1b7c498f38409f5490be7e80"},
            new[] {"p936","17448f6f8cadf87494b18b5942666d45ab02a7c00077eb4617bd62e3d668b539","f18392b9790c71981236a5c1e95090aa0db11b070142d214545ca630661919a8","77ab8ae3ab0ff14d6524fb7f9b44196200bf5990a33ec8730a3ac40ea71b81d0"},
            new[] {"t956","67261a394c73d6734cce4f7f83cd0b6530ea7d9e24124e229adf1fe1eb55c2c4","e69ca66f6deee223b2dc6104712db12d19836306eb8c35c27c4fa7d1a539d841","e0d36dadb6e9c5010ffdf0d053acc77850ac567ec961afe763bb9843e39340aa"},
            new[] {"k956","4905401a7454a550df5013ae292f2a12d76de59099e18fb015c6327b9ebcd56a","ace6b3a36014a5058d8dd5a243acf110f2a8212ebd45833d1b5cbd28b2156b5c","75ab24c2d9bdffc95ca7fd2b399f9a63f8ff99f46b677039fa841d23a76f7ede"},
            new[] {"a956","0d69fe160d1021331ecb34738ebce898784d16e87576cf032b92d2e4906b772b","22088b29dd82ad9aa0ecd1542df530799f8ffc14d22ce34c04f39d1658d17c31","83bd04f770a941c10e02a5c04a05995b765ce84ec84fb09e876f9e409f5e94eb"},
            new[] {"t118","c5364482f951d137c08f8325d8972de2d64bb3aa84f8279e9e43381c98f340c4","085c685e635c858442c75047f0923c99e3548f89e3729a8cc8e9db696eaac52a","11e2a7eb5eca2525307a9c10d668a4191e2a75406261855d810615abcff9bd9c"},
            new[] {"k118","d9da3ddbf1ec394c766a8592e2e126627b874d62c35659a5b7909806ddf2e95a","eb65b83f186ba6ed3336ed6d42a36dee788e302fde302d02c74b6292b4805a59","a1b5ff5d40cce66129e8dfc6dc33059ff6d71692ea2dd8e03960d0c6797e770b"},
            new[] {"a118","74153afadfe6ef19416b67bbefd02f5a66d6d798e2d8ec358bae65e265927689","c522e56f06e68af03e7306431c7af4c938a6138eb62ae0e16fcabdcde4a0d658","eb5371834770c289153d680f98b05a044b6ed06102ca8265d36fa5621bfc5664"}
        };

        public static void RunFromCommandLine()
        {
            RunChecks(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_GIFT_INVENTORY_FORMAL_FLOW_PASS " + CoverageSummary +
                " original-p086/p936-130/three-girl956/118-event-receipt; actor-audio-touch-resource-and-unrelated-nested-terminals=1 natural-eligibility=0 pixels=0 device=0");
            Debug.Log(RouteEvidence);
        }

        public static int RunChecks(string root = null, string content = null)
        {
            checks = routes = 0; coverage.Clear(); routeEvidence.Clear(); root ??= Directory.GetCurrentDirectory();
            content ??= Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT") ?? Path.Combine(root, "build/LovePlusContentFull/v1");
            Need(Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) == CodeHash, "Original gift-flow code changed.");
            var raw = File.ReadAllBytes(Path.Combine(content, "catalog.json"));
            Need(Digest(raw) == CatalogHash, "Verified retail content catalog changed.");
            var declared = JObject.Parse(System.Text.Encoding.UTF8.GetString(raw))["packages"].SelectMany(package => package["files"])
                .ToDictionary(row => (string)row["path"]);
            var documents = new Dictionary<string, ScenarioIrDocument>();
            foreach (var source in Sources)
            {
                var original = Path.Combine(root, "extracted/partition0/romfs/script/bin/script", source[0]);
                Need(Digest(File.ReadAllBytes(original + ".sbin2")) == source[1] && Digest(File.ReadAllBytes(original + ".dbin2")) == source[2], "Original gift script changed: " + source[0]);
                var relative = "scenarios/script/" + source[0] + ".scenario.json.gz";
                var bytes = File.ReadAllBytes(Path.Combine(content, relative));
                Need(Digest(bytes) == source[3] && (string)declared[relative]["sha256"] == source[3] && bytes.Length == (int)declared[relative]["size"], "Original gift executable IR changed.");
                using var memory = new MemoryStream(bytes); using var gzip = new GZipStream(memory, CompressionMode.Decompress); using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + source[0] + ".sbin2", StringComparison.Ordinal), "A non-retail script entered the gift test.");
                documents.Add(source[0], document);
            }
            foreach (var relative in new[] { "scene-data/scene_data_index_v1.json", "scene-data/loveplus_scene_data_v1.pack" })
                Need(Digest(File.ReadAllBytes(Path.Combine(content, relative))) == (string)declared[relative]["sha256"], "Original gift SceneData changed.");
            var scenes = new SceneDataPresentationCatalog();
            using (var pack = new SceneDataPackReader(File.ReadAllText(Path.Combine(content, "scene-data/scene_data_index_v1.json")), Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack")))
                foreach (var source in documents) scenes.Add(source.Value, pack.ReadScene("lp2:script:" + source.Key));
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes")));
            for (var item = 0; item < 6; item++)
                using (var fixture = new Fixture(documents, scenes, text, "p086", item, 0)) fixture.Run(0);
            foreach (var owned in new[] { false, true })
                using (var fixture = new Fixture(documents, scenes, text, "p936", 1, 0, owned)) fixture.Run(1000);
            for (var girl = 0; girl < 3; girl++)
            {
                for (var variant = 0; variant < 3; variant++)
                    using (var fixture = new Fixture(documents, scenes, text, Girls[girl] + "956", variant, girl)) fixture.Run(0);
                foreach (var index in new[] { 19, 20, 21, 22 })
                    using (var fixture = new Fixture(documents, scenes, text, Girls[girl] + "118", index, girl)) fixture.Run(0);
            }
            Need(routes == 29 && coverage.Any(site => site.StartsWith("p936:130:")) && coverage.Any(site => site.StartsWith("a956:2:")) &&
                coverage.Any(site => site.StartsWith("t118:20:")), "Actual formal gift producer/receipt coverage is incomplete.");
            return checks;
        }

        private sealed class Fixture : IDisposable, IScenarioScriptResolver, IScenarioPresentationSink,
            IScenarioBackgroundSink, IScenarioBackgroundIdentitySource, IScenarioOriginalBackgroundIdentitySource
        {
            private readonly string script; private readonly int index, girl; private readonly bool initiallyOwned;
            private readonly ScenarioObjectIr root; private readonly ScenarioScriptCatalog scripts = new ScenarioScriptCatalog();
            private readonly Dictionary<ulong, string> names = new Dictionary<ulong, string>();
            private readonly SceneDataPresentationCatalog scenes; private readonly LovePlusFriendMailTextCatalog text;
            private readonly ScenarioGameState state = new ScenarioGameState(); private readonly LovePlusProgressionState progression = new LovePlusProgressionState();
            private readonly LovePlusLoverItemInventory live = LovePlusLoverItemInventory.CreateNew(); private readonly LovePlusLoverItemSession items;
            private readonly LovePlusItemSpriteProcess sprite = new LovePlusItemSpriteProcess(); private readonly ScenarioRuntime runtime;
            private readonly Dictionary<int, string> texts = new Dictionary<int, string>();
            private readonly List<(long Native, int Offset, uint[] Args, uint Result)> trace = new List<(long, int, uint[], uint)>();
            private readonly List<string> pages = new List<string>(), expectedPages = new List<string>();
            private long elapsed; private int dialogues, timers; private bool disposed;
            public int CurrentScriptBackground { get; private set; } = -1;
            public int CurrentRawBackground => CurrentScriptBackground;
            public int CurrentBackgroundOverride => -1;

            public Fixture(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes,
                LovePlusFriendMailTextCatalog text, string script, int index, int girl, bool initiallyOwned = false)
            {
                this.script = script; this.index = index; this.girl = girl; this.initiallyOwned = initiallyOwned; this.scenes = scenes; this.text = text;
                root = documents[script].RequireObject(index);
                var actual = new List<ScenarioObjectIr> { root };
                if (script == "p936") actual.Add(documents["p936"].RequireObject(130));
                foreach (var obj in actual) { scripts.Add(obj); names.Add(obj.route.Key, script); }
                foreach (var group in actual.SelectMany(obj => obj.blocks).SelectMany(block => block.operations).Where(op => op.op == "dispatch_token64")
                    .GroupBy(op => ((ulong)op.target_route_high << 32) | op.target_route_low))
                {
                    var op = group.First(); if (scripts.TryResolve(op.target_route_high, op.target_route_low, out _)) continue;
                    scripts.Add(Terminal(op.target_route_high, op.target_route_low, group.Select(value => value.entry_selector)));
                    names.Add(group.Key, "unrelated-nested-terminal");
                }
                state.ReseedRandom(1010); LovePlusSharedMapState.InitializeNewPlayer(state);
                LovePlusLoverCouponInventory.InitializeNewPlayer(state); LovePlusLoverSharedStock.InitializeNewPlayer(state);
                LovePlusLoverPledgeState.InitializeNewPlayer(state); new LovePlusLoverReceivedGiftState(state).InitializeNewSave();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                if (script == "p936")
                {
                    //The original constructor already seeds this spot at1.
                    //Advance the actual writer until the captured total is19.
                    while (LovePlusFriendSpotCounts.Read(state, 0, 11) < 19) LovePlusFriendSpotCounts.Increment(state, 0, 11);
                    if (initiallyOwned) new LovePlusLoverCouponInventory(state).AcquireAndApply(49, At);
                }
                var commands = LovePlusNativeCommands.CreateDefault(this, background: this, sceneDataCatalog: scenes, createAllWaitTicket: () => null);
                runtime = new ScenarioRuntime(state, commands, new SceneDataPresentationDispatchHandler(scenes, this), this)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(), RejectGenericPortableCommands = true };
                runtime.BindScriptInputs(At, new LovePlusPlayerProfile("姓", "名", "せい", "めい", 2, 29));
                runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(At.Year, At.Month, At.Day,
                    LovePlusOriginalCalendarDateSeed.Id), lover: progression.LoverMode, nativeDateContextPresent: false);
                var relationship = new LovePlusRelationshipParameterCommands.Inputs
                { ContextMode = 0, Lover = progression.LoverMode, Friends = progression.Relationship, PlayerState = state,
                    PlayerAxes = progression.FriendMode.MailCallbacks, Validate = Validate };
                LovePlusRelationshipParameterCommands.Bind(runtime, relationship);
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                { CalendarMode = 1, Clock = () => At, Weather = () => 0, ActionCategory = () => 2, Validate = Validate });
                LovePlusSharedFlagCommands.Bind(runtime, new LovePlusSharedFlagCommands.Inputs
                { BitOwnerPresent = true, U8OwnerPresent = true, TimeOwnerPresent = false, PlayerPresent = false,
                    BitState = state, U8State = state, ContextMode = 0, Validate = Validate });
                LovePlusScriptRandomCommands.Bind(runtime, new LovePlusScriptRandomCommands.Inputs { Validate = Validate });
                LovePlusUniqueRandomCommands.Bind(runtime, new LovePlusUniqueRandomCommands.Inputs { Validate = Validate });
                LovePlusLoverHomeActionGrade.ConfigureQuery(commands, 5);
                items = new LovePlusLoverItemSession(live); LovePlusLoverItemSession.Attach(runtime, items);
                LovePlusLoverPledgeState.Configure(commands, (slot, value) => texts[slot] = value, () => girl, text);
                LovePlusGiftInventoryCommands.Configure(commands, runtime, new LovePlusGiftInventoryCommands.Inputs
                { CategoryPresent = _ => true, Inventory = items.Inventory, Clock = () => At, Relationship = relationship,
                    ContextMode = 0, ContextClockMode = 1, ConfessionDate = () => progression.ProfileConfessionDate,
                    MapState = state, Validate = Validate });
                sprite.Initialize(0, 0); sprite.SetBaseResourcesReady(true); sprite.SetGeometryReady(true); sprite.Tick(0);
                sprite.ResourceRequested += (_, generation) => sprite.CompleteItemResource(generation, true);
                LovePlusItemSpriteCommands.Configure(commands, runtime, sprite, (category, item) =>
                {
                    var entry = LovePlusInventoryPresentationCatalog.Resolve(category, item);
                    return new LovePlusItemSpriteProcess.Request(category, item, entry.IconSelector, text.Resolve((ushort)entry.NameTable, entry.NameEntry), null);
                }, 0, _ => Validate());
                //The empty downloaded head-count source is an explicit input,
                //not a replacement for1077's native text-generation query.
                new LovePlusDownloadedSpotEventState(state).ImportOriginalSource(new byte[LovePlusDownloadedSpotEventState.SourceSize]);
                LovePlusGirlsRoomQueryCommands.Bind(runtime, new LovePlusGirlsRoomQueryCommands.Inputs { SharedMapPresent = true, SharedMapState = state, Validate = Validate });
                LovePlusPresentationControlCommands.Bind(runtime, new LovePlusPresentationControlCommands.Inputs
                { TextPresent = true, SetText = (slot, value) => texts[slot] = value, ResolveText = text.Resolve, Validate = Validate });
                var keep = LovePlusGiftInventoryCommands.Ids.Select(value => (long)value).Concat(new long[]
                    { 1, 2, 5, 55, 75, 76, 77, 78, 79, 80, 82, 84, 85, 90, 324, 395, 747, 748, 849, 967, 1077 }).ToHashSet();
                foreach (var native in actual.SelectMany(obj => obj.blocks).SelectMany(block => block.operations).Where(op => op.op == "call_native")
                    .Select(op => op.function_id).Distinct().Where(native => !keep.Contains(native)))
                    commands.Register((uint)native, context => ScenarioCommandResult.Completed((uint)context.Arguments.Count), replace: true);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Formal gift used fallback: " + fallback.FunctionId);
                runtime.OperationExecuting += op =>
                {
                    if (op.op == "dispatch_id") expectedPages.Add(scenes.RequireDispatchBinding(runtime.CurrentScenarioObject).Resolve(op).Records.Single().id);
                };
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    var native = context.Operation.function_id;
                    if (keep.Contains(native)) trace.Add((native, context.Operation.source_offsets[0], context.Arguments.ToArray(), result.ReturnValue));
                    if (LovePlusGiftInventoryCommands.Ids.Contains((uint)native))
                        coverage.Add(names[runtime.CurrentScenarioObject.route.Key] + ":" + runtime.ObjectIndex + ":" + context.Operation.source_offsets[0]);
                };
            }

            public void Run(int selector)
            {
                scenes.ResetPresentationCursors(); var before = JsonConvert.SerializeObject(live);
                var status = runtime.Start(root, selector); var budget = 0;
                while (status == ScenarioRuntimeStatus.Suspended && budget++ < 2048)
                {
                    var ticket = runtime.PendingTicket; Need(ticket != null, "Original gift wait lost its ticket.");
                    if (ticket.Kind == ScenarioTicketKind.Dialogue) { dialogues++; status = runtime.Resume(ticket, 0); }
                    else if (ticket.Kind == ScenarioTicketKind.Timer)
                    {
                        elapsed += ticket.Payload * 1000000L; sprite.Tick(elapsed); timers++; status = runtime.Resume(ticket, 0);
                    }
                    else throw new InvalidOperationException("Unproved formal gift UI endpoint: " + ticket.Kind + " " + ticket.Label);
                }
                Need(status == ScenarioRuntimeStatus.Completed, "Original gift object did not END: " + script + "/" + index + " selector=" + selector + " status=" + status + " " + runtime.Error + " trace=" + string.Join(";", trace.Select(row => row.Native + "(" + string.Join(",", row.Args) + ")=" + row.Result)));
                Need(pages.SequenceEqual(expectedPages) && dialogues == pages.Count, "Original gift SceneData order/resumption differs.");
                Need(JsonConvert.SerializeObject(live) == before, "Gift receipt escaped its uncommitted inventory transaction.");
                if (script == "p086") VerifyOutingItem();
                else if (script == "p936") VerifyOutingChain();
                else if (script.EndsWith("956", StringComparison.Ordinal)) VerifyPledge();
                else VerifyEventReceipt();
                items.Commit(runtime);
                Need(JsonConvert.SerializeObject(live) == JsonConvert.SerializeObject(items.Inventory), "Full formal END did not commit the actual receipt inventory.");
                var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(state.CaptureSnapshot())));
                Need(JsonConvert.SerializeObject(restored.CaptureSnapshot()) == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Formal gift shared records/RNG did not survive JSON.");
                var restoredInventory = JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(JsonConvert.SerializeObject(live));
                Need(JsonConvert.SerializeObject(restoredInventory) == JsonConvert.SerializeObject(live), "Formal gift inventory/date/NEW did not survive JSON.");
                routeEvidence.Add(script + "/" + index + " selector=" + selector + " initiallyOwned=" + initiallyOwned +
                    " dialogues=" + dialogues + " timers=" + timers + " gift=" + string.Join(";", trace
                        .Where(row => LovePlusGiftInventoryCommands.Ids.Contains((uint)row.Native))
                        .Select(row => row.Native + "@" + row.Offset + "(" + string.Join(",", row.Args) + ")=" + row.Result)));
                routes++;
            }

            private void VerifyOutingItem()
            {
                var item = new[] { 65, 70, 67, 68, 69, 66 }[index];
                Need(trace.Where(row => row.Native is 348 or 322 or 349).Select(row => row.Native).SequenceEqual(new long[] { 348, 322, 349 }), "p086 original display/acquire/close order changed.");
                var acquire = trace.Single(row => row.Native == 322);
                Need(acquire.Offset == 332 && acquire.Args.SequenceEqual(new[] { (uint)item }) && acquire.Result == 1 &&
                    new LovePlusLoverCouponInventory(state).IsOwned(item) && state.ReadBitFlag(0x04000699) == 1, "p086 actual322 did not acquire the original item with arity1.");
                Need(timers > 0 && pages.Count == 5 && texts.TryGetValue(32, out var headcount) && !string.IsNullOrEmpty(headcount), "p086 DBIN/timers/actual1077 text were skipped.");
                Need(LovePlusOriginalAbilityEffectResolver.GetModifierCount(state, item + 31) > 0, "p086 acquisition did not apply the original item ability duration.");
            }

            private void VerifyOutingChain()
            {
                var selection = trace.Single(row => row.Native == 320);
                Need(trace.Any(row => row.Native == 75 && row.Args.SequenceEqual(new[] { 5u })) && LovePlusFriendSpotCounts.Read(state, 0, 11) == 20,
                    "p936 actual75 did not produce the visit threshold used by320. visits=" + LovePlusFriendSpotCounts.Read(state, 0, 11) +
                    " trace=" + string.Join(";", trace.Select(row => row.Native + "(" + string.Join(",", row.Args) + ")=" + row.Result)));
                Need(selection.Offset == 2112 && selection.Args.SequenceEqual(new[] { 5u }) && selection.Result == (initiallyOwned ? 65535u : 49u), "p936320 did not use actual visits/prerequisites/ownership.");
                Need(new LovePlusLoverCouponInventory(state).IsOwned(49), "p936 query result never reached the actual category4 acquisition.");
                if (!initiallyOwned)
                    Need(trace.Any(row => row.Native == 322 && row.Offset == 2130 && row.Args.SequenceEqual(new[] { 49u }) && row.Result == 1) &&
                        new LovePlusLoverCouponInventory(state).TryReadCouponEffect(1, out var effect) && effect == 5,
                        "Actual p936→p936/130 local/global transfer did not execute322 and its coupon effect.");
            }

            private void VerifyPledge()
            {
                var selected = trace.Single(row => row.Native == 890).Result;
                var chain = trace.Where(row => row.Native is 890 or 913 or 893 or 967).ToArray();
                Need(chain.Select(row => row.Native).SequenceEqual(new long[] { 890, 913, 893, 967 }) && selected < 20 &&
                    chain[1].Args.SequenceEqual(new[] { selected, 5u }) && chain[1].Result == 2 && chain[2].Args.SequenceEqual(new[] { selected }),
                    "Formal956 did not carry the actual890 result into913/893/967.");
                Need((state.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 1) & (1u << (int)selected)) != 0 &&
                    state.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 2) == selected, "Formal956 did not record its actual small gift.");
                var reward = chain[2].Result;
                Need(reward == LovePlusLoverPledgeState.Feeling((int)selected) && trace.Any(row => row.Native == 84 && row.Args.SequenceEqual(new[] { reward, (uint)girl })) &&
                    progression.LoverMode.Friendship == trace.Where(row => row.Native == 84).Sum(row => (int)row.Args[0]), "Formal956893 did not feed the real84 long-term reward.");
                Need(texts.TryGetValue(38, out var name) && name == text.Resolve(0x040c, (int)selected + girl * 20) &&
                    state.ReadBitFlag(0x0400060b) == 1 && timers > 0, "Formal956 lost the original small-gift name/flag/timer flow.");
                var expectedRng = new ScenarioGameState(); expectedRng.ReseedRandom(1010); expectedRng.NextRandom(20);
                Need(state.CaptureRandomState().SequenceEqual(expectedRng.CaptureRandomState()),
                    "Formal956 component consumed more than890's actual shared draw.");
            }

            private void VerifyEventReceipt()
            {
                var selected = trace.Single(row => row.Native == 1009); var item = (int)selected.Result;
                var expectedKind = index == 19 ? 1u : index == 20 ? 4u : index == 21 ? 0u : 2u;
                Need(selected.Args.SequenceEqual(new[] { expectedKind, (uint)girl }) && item >= 0 && item < 60,
                    "Formal118 did not execute its original fixed/monthly event selection.");
                Need(trace.Any(row => row.Native == 352 && row.Args.SequenceEqual(new[] { (uint)item, (uint)girl }) && row.Result == 2) && items.Inventory.ReadDateAccessoryOwnership(item),
                    "Formal118 selected ID did not reach352's actual receipt bank.");
                var receipt = new LovePlusLoverReceivedGiftState(state); var status = new[] { 17, 19, 18, 21 }[index - 19];
                Need(trace.Any(row => row.Native == 894 && row.Args.SequenceEqual(new[] { (uint)status, (uint)item, 3u }) && row.Result == 3) &&
                    receipt.ReadStatus(item) == status && items.Inventory.newReceivedItems[item] == true && receipt.IsFirstReceiptMarked(item),
                    "Formal118 lost the distinct status/NEW/first-receipt chain.");
                var date = receipt.ReadReceipt(item);
                Need((date & 255) == unchecked((byte)(At.Year + 48)) && (date >> 8 & 255) == At.Month && (date >> 16 & 255) == At.Day,
                    "Formal118 used a different receipt clock.");
                if (index == 19) Need(receipt.FirstBirthdayGift == item, "Formal birthday status17 lost the actual first gift.");
                if (expectedKind is 1 or 4) Need(!runtime.UniqueRandom.HasOwner, "Formal random event selection retained the shared shuffle.");
                var expectedRng = new ScenarioGameState(); expectedRng.ReseedRandom(1010);
                Need(state.CaptureRandomState().SequenceEqual(expectedRng.CaptureRandomState()),
                    "Formal118 gift selection/receipt component consumed the shared RNG.");
            }

            private void Validate() { if (disposed) throw new ObjectDisposedException("Formal gift component"); }
            public bool TryResolve(uint high, uint low, out ScenarioObjectIr obj) => scripts.TryResolve(high, low, out obj);
            public void ShowDialogue(SceneDialogueLine line) { Need(!string.IsNullOrWhiteSpace(line.Text), "Formal gift DBIN page is empty."); pages.Add(line.RecordId); }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> values) => throw new InvalidOperationException("Unproved gift choice boundary.");
            public void SetBackground(uint selector, uint mask0, uint mask1) => CurrentScriptBackground = unchecked((short)selector);
            public void SetBackground(uint selector) { }
            public void PlayVoice(uint voice) { } public void PlayMotion(uint motion, bool queued) { } public void SetFace(uint face, bool queued) { }
            public void Dispose() { disposed = true; sprite.Dispose(); if (runtime.Status == ScenarioRuntimeStatus.Suspended) runtime.ReportExternalFailure(new OperationCanceledException("Formal gift component disposed.")); }
        }

        private static ScenarioObjectIr Terminal(uint high, uint low, IEnumerable<int> selectors) => new ScenarioObjectIr
        {
            route = new ScenarioDispatchRoute { dispatch_route_high = high, dispatch_route_low = low },
            entry_points = selectors.Distinct().Select(selector => new ScenarioEntryPoint { selector = selector, target = "terminal" }).ToArray(),
            blocks = new[] { new ScenarioBasicBlock { label = "terminal", operations = Array.Empty<ScenarioOperation>(),
                state_out = new ScenarioBlockState { accumulator = Constant(0), condition_flag = Constant(0) },
                terminator = new ScenarioTerminator { op = "return", value = Constant(0) } } }
        };
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static string Digest(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2"))); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
