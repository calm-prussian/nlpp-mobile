using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;

public static class CameraPartialRecordsHarness
{
    private static int checks;
    private const uint Prefix = LovePlusCameraWork.KnownKey + 0x100u;
    private static readonly DateTime Clock = new DateTime(2012, 4, 15, 12, 0, 0);
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jF6kAAAAASUVORK5CYII=");
    private static void Need(bool value, string detail) { checks++; if (!value) throw new Exception(detail); }
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static ScenarioGameState Fresh()
    {
        var state = new ScenarioGameState(); LovePlusCameraWork.InitializeNewPlayer(state); return state;
    }
    private static ScenarioGameState Without(ScenarioGameState state, uint key)
    {
        var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(row => row.id != key).ToArray();
        return ScenarioGameState.FromSnapshot(snapshot);
    }
    private static void Reject<T>(ScenarioGameState state, Action action) where T : Exception
    {
        var before = Snapshot(state); var failed = false;
        try { action(); } catch (T) { failed = true; }
        Need(failed && before == Snapshot(state), "Missing camera dependency was accepted or changed state.");
    }
    private static LovePlusPhotographySession Ready(ScenarioGameState state, bool scene = false)
    {
        var owner = new LovePlusPhotographySession(state); owner.BindPoseOwners(_ => 2u, () => 201, null, false);
        if (scene) owner.InitializeSceneFilm(); else owner.Create();
        owner.Prepare2D(0, 180); owner.MarkPresentationReady(); return owner;
    }
    public static void Main()
    {
        var keys = LovePlusCameraWork.PlayerOwnerKeys().Skip(1).ToArray(); Need(keys.Length == 22, "Camera owner field list changed.");
        foreach (var key in keys)
        {
            var missing = Without(Fresh(), key); var work = new LovePlusCameraWork(missing);
            Reject<NotSupportedException>(missing, () => work.ReadOriginalField((int)(key - Prefix)));
            var codec = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), missing, 0));
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(codec)).ScenarioState;
            Need(!restored.TryReadNativeValue(key, out _) && Snapshot(restored) == Snapshot(missing), "Save migration filled missing camera data.");
            var retained = new ScenarioGameState(); retained.WriteNativeValue(key, 7);
            Reject<NotSupportedException>(retained, () => LovePlusCameraWork.InitializeNewPlayer(retained));
        }
        var markerZero = new ScenarioGameState(); markerZero.WriteNativeValue(LovePlusCameraWork.KnownKey, 0);
        Reject<InvalidOperationException>(markerZero, () => LovePlusCameraWork.InitializeNewPlayer(markerZero));
        foreach (var offset in new[] {0x34, 0x3c, 0x40})
        {
            var state = Without(Fresh(), Prefix + (uint)offset); var work = new LovePlusCameraWork(state);
            Reject<NotSupportedException>(state, work.RecordCompletedPhotograph);
            Reject<NotSupportedException>(state, work.RequireCanRecordCompletedPhotograph);
            var root = Path.Combine(Path.GetTempPath(), "camera-partial-" + Guid.NewGuid().ToString("N"));
            try
            {
                var owner = Ready(state); var before = owner.Remaining;
                Reject<NotSupportedException>(state, () => owner.Capture(new LovePlusPhotoAlbum(root), Png, Clock, 1, 1));
                Need(!Directory.Exists(root) && owner.CompletedPhotographs == 0 && owner.Remaining == before,
                    "Missing counter/clamp wrote an external photograph or consumed film.");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
        foreach (var offset in new[] {0x20, 0x28, 0x2c}) foreach (var emotion in new int?[] {null, 0, 255})
        {
            var state = Without(Fresh(), Prefix + (uint)offset);
            Reject<NotSupportedException>(state, () => new LovePlusCameraWork(state).CompletePhotography(emotion, false));
        }
        //A neutral result does not need either bound: it records its actual
        //interrupt outcome, without making the missing limit known.
        var neutral = Without(Fresh(), Prefix + 0x28); neutral.WriteNativeValue(Prefix + 0x58, 1);
        new LovePlusCameraWork(neutral).CompletePhotography(128, false);
        Need(!neutral.TryReadNativeValue(Prefix + 0x28, out _) && neutral.ReadNativeValue(Prefix + 0x58) == 0, "Neutral result invented a limit.");
        for (var slot = 0; slot < 5; slot++)
        {
            var state = Stock(out var inventory); state.WriteNativeValue(Prefix + 0x59, 1u << slot);
            state = Without(state, Prefix + 0xc + (uint)(slot * 2)); var copy = state;
            Reject<NotSupportedException>(state, () => new LovePlusCameraWork(copy).BuildLoadout(new LovePlusLoverSharedStock(copy, inventory)));
        }
        var stockMissing = Stock(out var stockInventory);
        stockMissing = Without(stockMissing, LovePlusLoverSharedStock.KnownKey + 0x100);
        Reject<NotSupportedException>(stockMissing, () => new LovePlusCameraWork(stockMissing).BuildLoadout(new LovePlusLoverSharedStock(stockMissing, stockInventory)));
        var disabled = Stock(out var disabledInventory); disabled = Without(disabled, Prefix + 0xc);
        new LovePlusCameraWork(disabled).BuildLoadout(new LovePlusLoverSharedStock(disabled, disabledInventory));
        Need(!disabled.TryReadNativeValue(Prefix + 0xc, out _), "Unused disabled slot was filled.");
        //Use the actual native907 adapter between two tasks. Preparing a new
        //task within the scene must not refill its already consumed film.
        var complete = Fresh(); var photo = Ready(complete, true);
        var albumRoot = Path.Combine(Path.GetTempPath(), "camera-complete-" + Guid.NewGuid().ToString("N"));
        try
        {
            photo.Capture(new LovePlusPhotoAlbum(albumRoot), Png, Clock, 1, 1); photo.Finish();
            var commands = LovePlusNativeCommands.CreateDefault(null); photo.Configure(commands, _ => {}, _ => {}, _ => throw new Exception("Unexpected wait"), () => {});
            var operation = new ScenarioOperation { op = "call_native", function_id = 907, argument_count = 0, arguments = Array.Empty<ScenarioArgument>(), source_offsets = new[] {0} };
            var value = new ScenarioExpression {kind = "constant", value = 0};
            var program = new ScenarioObjectIr {entry_points = new[] {new ScenarioEntryPoint {selector = 0, target = "main"}}, blocks = new[] {new ScenarioBasicBlock
            {label = "main", operations = new[] {operation}, state_out = new ScenarioBlockState {accumulator = value, condition_flag = value}, terminator = new ScenarioTerminator {op = "return", value = value}}}};
            var runtime = new ScenarioRuntime(complete, commands) {RejectGenericPortableCommands = true};
            Need(runtime.Start(program) == ScenarioRuntimeStatus.Completed, "Original907 cleanup failed: " + runtime.Error);
            photo.Prepare2D(0, 180);
            Need(photo.Remaining == 4 && new LovePlusCameraWork(complete).ReadOriginalField(0x34) == 1, "Task preparation refilled film or duplicated count.");
        }
        finally { if (Directory.Exists(albumRoot)) Directory.Delete(albumRoot, true); }
        Console.WriteLine("CAMERA_PARTIAL_RECORDS_OK checks=" + checks);
    }
    private static ScenarioGameState Stock(out LovePlusLoverItemInventory inventory)
    {
        var state = Fresh(); LovePlusLoverSharedStock.InitializeNewPlayer(state); inventory = LovePlusLoverItemInventory.CreateNew();
        new LovePlusLoverSharedStock(state, inventory).Acquire(0, 63, Clock); return state;
    }
}
