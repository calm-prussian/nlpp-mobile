using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual Capsule private Context/Session for empty and associated
    /// portable fixtures. Master construction is separate from source loading.</summary>
    public static class CapsuleGiftItemMasterSmokeTest
    {
        private static int checks;
        private static readonly DateTime Clock = new DateTime(2030, 5, 17, 12, 23, 45, 678);
        public static void RunFromCommandLine() => Debug.Log(Run());
        public static string Run()
        {
            checks = 0;
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG") ??
                "unity-assets/content/LovePlusDemo/Runtime/CapsuleGallery/catalog.json";
            var catalog = LovePlusCapsuleGalleryCatalog.FromJson(File.ReadAllText(path));
            var text = LovePlusFriendMailTextCatalog.PrepareResourceData(
                File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"),
                File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_localized.bytes"));
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-gift-master-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                for (var girl = 0; girl < 3; girl++)
                {
                    var entry = catalog.RequireEntry("capsule:" + girl + ":0");
                    VerifySession(store.LoadCapsuleAssociatedSlot(girl), entry, text, null, null);
                    //Reuse the existing associated-slot fixture, including
                    //normal/shared selection, rather than inventing a save.
                    var persistent = CapsuleAssociationSmokeTest.BuildNormalSource(Path.GetFullPath("."), store,
                        "save" + (girl + 1).ToString("00"), girl);
                    var state = persistent.ScenarioState;
                    state.WriteNativeValue(LovePlusLoverPledgeState.KnownKey + 1, 1u << 9);
                    state.WriteNativeValue(LovePlusLoverPledgeState.KnownKey + 2, 9);
                    state.WriteNativeValue(LovePlusLoverReceivedGiftState.AvailabilityKey + 1, 4);
                    state.WriteNativeValue(LovePlusLoverReceivedGiftState.AvailabilityKey + 2, 1);
                    new LovePlusLoverReceivedGiftState(state).SetStatus(0, 17, false);
                    LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, 23, 17);
                    persistent.Progression.LoverMode.Inventory.owned[464] = true;
                    state.WriteNativeValue(0xdead0123, 0x3456789a);
                    state.WriteBitFlag(0x04000011, 1); state.WriteU8Flag(0x02000019, 3);
                    state.ReseedRandom(0x12345678);
                    persistent.Save();
                    var saved = File.ReadAllBytes(Path.Combine(directory, "save" + (girl + 1).ToString("00") + ".json"));
                    var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                        state, 0, DateTimeOffset.UnixEpoch));
                    var associated = store.LoadCapsuleAssociatedSlot(girl);
                    Need(associated.HasSave && !associated.BirthYear.HasValue, "Associated fixture lost its raw birthday-year unknown.");
                    VerifySession(associated, entry, text, state.CaptureRandomState(), () =>
                    {
                        Need(before == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                            state, 0, DateTimeOffset.UnixEpoch)) && saved.SequenceEqual(File.ReadAllBytes(
                                Path.Combine(directory, "save" + (girl + 1).ToString("00") + ".json"))),
                            "Capsule Master construction/acquisition changed the source save/player.");
                    });
                }
            }
            finally { Directory.Delete(directory, true); }
            return "LOVEPLUS_CAPSULE_GIFT_ITEM_MASTER_PASS contexts=6 checks=" + checks +
                " known-empty/real-associated-fixture/new-private-Master/not-copied-stock/Player-flags-RNG-preserved/890-913-replay2/345-972-1004/893-84-gated/no-Conversation/unknown-birthday-seed/guarded-before-text/retired/source-files-isolated; controlledBodies=1 naturalRoutes=0 UI=0 device=0";
        }

        private static void VerifySession(LovePlusCapsuleAssociatedSave associated,
            LovePlusCapsuleGalleryCatalog.Entry entry, LovePlusFriendMailTextCatalog text, uint[] expectedRandom, Action sourceUnchanged)
        {
            var stream = new ScenarioRandomStream(0x87654321);
            var liveProcess = new ScenarioGameState(); liveProcess.BindRandomStream(stream);
            var originalProcessRandom = liveProcess.CaptureRandomState();
            var session = new LovePlusCapsulePlaybackSession(entry, false, false, null, stream);
            try
            {
                var input = LovePlusCapsulePlaybackInputs.Prepare(entry, Clock,
                    LovePlusCapsulePlaybackInputs.OwnerPresence.Absent, null, associated.ProfileGirl);
                var projection = associated.CreateRelationship(entry.Girl, input.CaptureAppearance());
                if (associated.HasSave)
                    Need(projection.State.CaptureRandomState().SequenceEqual(expectedRandom),
                        "Master-only rebuilding advanced the copied associated RNG before actual Process binding.");
                session.Prepare(associated, input, true, null);
                var context = session.Context;
                Need(context.ItemInventory != null && context.Lover.Inventory == null && !context.ItemInventory.owned[464] &&
                    context.State.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 1) == 0 &&
                    context.State.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 2) == uint.MaxValue,
                    "Capsule borrowed associated/Lover stock instead of creating its new Process Master.");
                var received = new LovePlusLoverReceivedGiftState(context.State);
                Need(received.IsAvailable && received.ReadStatus(0) == 0 && received.ReadReceipt(0) == 0 &&
                    !received.TryReadFirstBirthdayGift(out _) && !received.TryReadAlternateFirstMeeting(out _) &&
                    LovePlusOriginalAbilityEffectResolver.GetModifierCount(context.State, 23) == 0,
                    "Associated Master/Conversation records survived the independent private constructor.");
                if (associated.HasSave)
                    Need(context.State.ReadNativeValue(0xdead0123) == 0x3456789a &&
                        context.State.ReadBitFlag(0x04000011) == 1 && context.State.ReadU8Flag(0x02000019) == 3 &&
                        context.State.CaptureRandomState().SequenceEqual(originalProcessRandom),
                        "Replacing copied Master keys erased unrelated Player/flags or advanced RNG.");
                Need(session.UsesSharedProcessRandom && context.State.CaptureRandomState().SequenceEqual(originalProcessRandom),
                    "Capsule did not bind the actual application RNG independently of its associated source.");
                sourceUnchanged?.Invoke();
                var vm = session.CreateRuntime(LovePlusNativeCommands.CreateDefault(null), globalInputs: new LovePlusScriptGlobalInputs());
                Need(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var bound) &&
                    ReferenceEquals(bound.Inventory, context.ItemInventory) && bound.Replay == 2 &&
                    bound.ContextMode == 0 && bound.ContextClockMode == 0 && bound.BirthdayRecordPresent == false,
                    "Capsule did not bind its actual Process/Master after script inputs.");
                Need(vm.Start(Program(Call(1004, 10, 36))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is InvalidOperationException, "Gift defaults escaped the outer incomplete-text guard.");
                foreach (var native in LovePlusFoodProgressionCommands.Ids)
                    Need(vm.Start(Program(Call((int)native, 10))) == ScenarioRuntimeStatus.Faulted &&
                        vm.Error is InvalidOperationException, "Cooking defaults escaped Capsule's incomplete-text guard.");
                foreach (var native in LovePlusFoodSelectionCommands.Ids.Concat(new uint[] { 570, 571, 660, 661 }))
                    Need(vm.Start(Program(Call((int)native, 10))) == ScenarioRuntimeStatus.Faulted &&
                        vm.Error is InvalidOperationException, "Food selection defaults escaped Capsule's incomplete-text guard.");
                var bank = new LovePlusScriptTextBank();
                using (var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(
                    LovePlusDialogueProfile.CreateDemo()), text, bank))
                {
                    session.InitializeText(scope, text);
                    if (associated.HasSave)
                    {
                        try { vm.UniqueRandomSeed(); throw new Exception("Unknown associated birthday seed was fabricated."); }
                        catch (NotSupportedException) { }
                    }
                    var beforeQuery = Snapshot(context);
                    for (uint girl = 0; girl < 3; girl++)
                    {
                        var type = girl == entry.Girl ? (uint)context.Lover.CharacterType.Value : (uint)context.OrdinaryRecord(girl).CharacterType;
                        var raw = LovePlusLoverGiftEffects.Score(girl, type, 0);
                        Need(Query(vm, 345, 0, girl) == (raw >= 7 ? 0u : raw >= 3 ? 1u : 2u) &&
                            Query(vm, 972, type, girl, 0) == (raw >= 7 ? 2u : raw >= 3 ? 1u : 0u),
                            "Capsule gift evaluation used the wrong actual relationship bank.");
                    }
                    Need(Query(vm, 1004, 36) == 2 && Query(vm, 399) == 0 && Query(vm, 893, 0) == 8 &&
                        Query(vm, 84, 8, (uint)entry.Girl) == 2 && beforeQuery == Snapshot(context),
                        "Capsule pure queries or replay2 feedback wrote relationship/stock/RNG.");
                    var control = ScenarioGameState.FromSnapshot(context.State.CaptureSnapshot());
                    var item = Query(vm, 890);
                    Need(item == 19 - control.NextRandom(20) && context.State.CaptureRandomState().SequenceEqual(control.CaptureRandomState()),
                        "Capsule pledge draw used copied stock or the wrong RNG count.");
                    Need(liveProcess.CaptureRandomState().SequenceEqual(control.CaptureRandomState()) &&
                        !liveProcess.CaptureRandomState().SequenceEqual(originalProcessRandom),
                        "Capsule890 failed to advance the actual shared Process stream exactly once.");
                    Need(Query(vm, 913, item, 5) == 2 &&
                        context.State.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 1) == 1u << (int)item &&
                        Query(vm, 913, 464, 6) == 2 && context.ItemInventory.owned[464] &&
                        Query(vm, 913, 0, 3) == 2 && context.ItemInventory.ReadDateAccessoryOwnership(0) &&
                        received.ReadReceipt(0) != 0 && !received.TryReadFirstBirthdayGift(out _),
                        "Capsule replay2 did not acquire into independent category3/5/6 Master banks.");
                    Need(Query(vm, 920, 19) == 0, "Fresh Capsule Master invented a pair dish.");
                    for (var dish = 418; dish <= 429; dish++) context.ItemInventory.status[dish] = 6;
                    Need(Query(vm, 920, 19) == 1, "920 borrowed the associated inventory instead of the private Master.");
                    var skill = context.State.ReadU8Flag(0x04000137);
                    Need(Query(vm, 901, 3, 0) == 2 &&
                        context.State.ReadU8Flag(0x04000137) == Math.Min(128u, skill + 3), "Capsule replay2 suppressed901.");
                    Need(Query(vm, 883, 1, 1) == 2 && context.State.ReadBitFlag(0x040000ef) == 1,
                        "Capsule replay2 did not record private feeding.");
                    Need(Query(vm, 879, 300, 1) == 2 && Query(vm, 885, 6, 2, 300) == 3 &&
                        Query(vm, 880) == 0 && LovePlusFriendTimeFlags.IsEnabled(context.State, 0x04000013, 30, 5, 0) &&
                        !LovePlusFriendTimeFlags.IsEnabled(context.State, 0x04000013, 31, 0, 0),
                        "Capsule cooking records lost private banks or the proved absent statistics=0.");
                    var breakfastControl = ScenarioGameState.FromSnapshot(context.State.CaptureSnapshot());
                    var breakfast = LovePlusLoverFoodRecord.SelectBreakfast(breakfastControl, uint.MaxValue, vm.ScriptInputClock.Value.Month);
                    Need(Query(vm, 930) == breakfast && context.State.CaptureRandomState().SequenceEqual(breakfastControl.CaptureRandomState()) &&
                        liveProcess.CaptureRandomState().SequenceEqual(breakfastControl.CaptureRandomState()),
                        "Capsule breakfast did not consume the same shared Process RNG.");
                    Need(vm.RegisteredAsyncCommands.Count == 0 && vm.PendingTicket == null && context.Lover.Inventory == null,
                        "Capsule Master writes created a UI task or populated Fashion inventory.");
                    VerifyFoodSelection(session, vm, liveProcess);
                    sourceUnchanged?.Invoke();
                }
                bank.Dispose();
                session.Stop(LovePlusCapsulePlaybackSession.ExitKind.End, () => { });
                session.Dispose();
                Need(vm.Start(Program(Call(1004, 10, 36))) == ScenarioRuntimeStatus.Faulted &&
                    (vm.Error is InvalidOperationException || vm.Error is ObjectDisposedException),
                    "A retired Capsule Master escaped the outer scene guard.");
                foreach (var native in LovePlusFoodProgressionCommands.Ids)
                    Need(vm.Start(Program(Call((int)native, 10))) == ScenarioRuntimeStatus.Faulted &&
                        (vm.Error is InvalidOperationException || vm.Error is ObjectDisposedException),
                        "A retired Capsule cooking body escaped its outer scene guard.");
                foreach (var native in LovePlusFoodSelectionCommands.Ids.Concat(new uint[] { 570, 571, 660, 661 }))
                    Need(vm.Start(Program(Call((int)native, 10))) == ScenarioRuntimeStatus.Faulted &&
                        vm.Error is InvalidOperationException, "A retired Capsule selection body escaped its outer scene guard.");
            }
            finally
            {
                if (!session.PresentationStopped)
                    session.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { });
                session.Dispose();
            }
        }
        private static void VerifyFoodSelection(LovePlusCapsulePlaybackSession session, ScenarioRuntime vm, ScenarioGameState liveProcess)
        {
            var elements = JObject.Parse(File.ReadAllText("tools/data/lover_food_element_native.json"));
            var menus = JObject.Parse(File.ReadAllText("tools/data/food_menu_opcode_native.json"));
            var choices = JObject.Parse(File.ReadAllText("tools/data/lover_food_choice_native.json"));
            const string hash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
            Need(new[] {elements, menus, choices}.All(p => (string)p["code_sha256"] == hash), "Capsule food proof identity differs.");
            var before = Snapshot(session.Context);
            uint Menu(int native, params uint[] args) => (uint)menus["rows"].First(r =>
                (int)r["native"] == native && (int)r["raw_month"] == Clock.Month && r["args"].Values<uint>().SequenceEqual(args))["result"];
            Need(Query(vm,605,316)==1 && Query(vm,606,316)==1 &&
                Query(vm,941,20,1)==(uint)elements["memberships"][1][20] &&
                Query(vm,1083,58,(uint)session.Entry.Girl)==(uint)elements["preferences"][58][session.Entry.Girl] &&
                Query(vm,1084,0)==(uint)elements["recipes"][0] && Query(vm,1179,0)==(uint)elements["portions"][0] &&
                Query(vm,701,26)==Menu(701,26) && Query(vm,702,2,26)==Menu(702,2,26),
                "Capsule food tables/arity-only commands depend on a missing UI owner or use generic cached values.");
            Need(before==Snapshot(session.Context), "Capsule independent food queries wrote its banks/RNG.");
            foreach (var native in new[] {611,612,613,740,570,571,661})
            {
                var args = native == 611 ? new uint[]{0,1} : native == 570 ? Array.Empty<uint>() : new uint[]{1};
                Need(vm.Start(Program(Call(native,10,args)))==ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException,
                    "Capsule inferred an unobserved global FoodDraw absence/presentation success: "+native);
                Need(before==Snapshot(session.Context), "Rejected private FoodDraw query changed flags/RNG.");
            }
            //May uses the same original spring candidate table as the retained
            //April full selection fixture;701/702 above directly verify May.
            var original=choices["rows"].First(r=>(int)r["menu"]==1&&(int)r["month"]==4&&
                (int)r["hunger"]==-1&&(int)r["seed"]==1&&(int)r["eaten"]==0);
            for(var food=1u;food<=630;food++) session.Context.State.WriteBitFlag(food+(food<=600?0x0400013cu:0x040003ebu),0);
            foreach(var native in new[]{603,604})
            {
                session.Context.State.ReseedRandom(1);
                Need(Query(vm,native,1)==(uint)original["result"] &&
                    session.Context.State.CaptureRandomState().SequenceEqual(original["random"].Values<uint>()) &&
                    liveProcess.CaptureRandomState().SequenceEqual(session.Context.State.CaptureRandomState()),
                    "Capsule automatic selection skipped the private Bit/current-clock or detached shared RNG: "+native);
            }
            Need(vm.PendingTicket==null && vm.RegisteredAsyncCommands.Count==0, "Pure Capsule food queries started UI/wait.");
        }
        private static uint Query(ScenarioRuntime vm, int native, params uint[] args)
        {
            Need(vm.Start(Program(Call(native, 10, args))) == ScenarioRuntimeStatus.Completed,
                "Capsule gift command failed: " + native + " " + vm.Error);
            return vm.ReturnValue;
        }
        private static string Snapshot(LovePlusCapsulePrivateRelationship context) => JsonConvert.SerializeObject(new
            { state = context.State.CaptureSnapshot(), inventory = context.ItemInventory, lover = context.Lover.CaptureSnapshot() });
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
