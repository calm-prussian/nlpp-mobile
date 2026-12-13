using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original food data plus actual manager replacement/release ownership.</summary>
    public static class FoodTemporaryLifecycleCompletionSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks;
        public static void RunFromCommandLine() => Run();
        public static void Run()
        {
            checks = 0;
            using (var stream = File.OpenRead("extracted/partition0/exefs/code.bin"))
            using (var sha = SHA256.Create())
                Require(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() == CodeHash,
                    "Original code.bin hash differs.");
            VerifyNativeData();
            VerifyOriginalReleaseSequence();
            VerifyReplacementAndLateCompletion();
            VerifyIndependentVisibilityAndRetirement();
            Console.WriteLine("FoodTemporaryLifecycleCompletionSmokeTest PASS " + checks);
        }
        private static JObject Native(string name)
        {
            var value = JObject.Parse(File.ReadAllText("tools/data/" + name + ".json"));
            Require((string)value["code_sha256"] == CodeHash, "Native fixture hash differs: " + name);
            return value;
        }
        private static void VerifyNativeData()
        {
            foreach (var row in Native("lover_food_temporary_models_native")["rows"])
            {
                var value = LovePlusLoverFoodManagerData.CreateTemporary((uint)row["element"], (uint)row["field"]);
                Require(value.ModelIds.SequenceEqual(row["models"].Values<uint>().Take((int)row["count"])) &&
                    value.ModelAuxiliaryValues.SequenceEqual(row["textures"].Values<uint>().Take((int)row["count"])) &&
                    value.PieceModelId == (uint)row["piece"] && value.MetadataId == (uint)row["metadata"] &&
                    value.Nodes.SequenceEqual(row["nodes"].Values<uint>()), "266ca4 descriptor differs.");
            }
            foreach (var row in Native("lover_food_temporary_portions_native")["rows"])
                Require(LovePlusLoverFoodManagerState.EvaluateTemporaryPortion((int)row["count"], (int)row["initial"],
                    (uint)row["amount"], (bool)row["present"]) == (int)row["result"], "266a14 portion differs.");
            foreach (var row in Native("lover_food_remaining_native")["rows"].Where(row =>
                (int)row["presence"] == 3 && (int)row["arity"] == 1 && (uint)row["selector"] == uint.MaxValue))
                Require(LovePlusLoverFoodManagerState.EvaluateRemainingPieces((int)row["count"], (int)row["consumed"], true) ==
                    (uint)row["publications"][0][1], "Full-wordFFFFFFFF temporary remaining/wrap differs.");
        }
        private static LovePlusLoverFoodManagerState Manager()
        {
            var value = new LovePlusLoverFoodManagerState(null, 0, _ => { }, _ => { }, () => { });
            value.ReceiveTableOffsetGirl(0);
            value.BeginInitialize(); Require(value.CompleteInitialLoad(value.PendingTicket), "Initial completion.");
            value.BeginFoodset(0); Require(value.CompleteFoodsetPresentation(value.PendingTicket), "Foodset completion.");
            value.TemporaryRequested += () => { };
            return value;
        }
        private static void VerifyOriginalReleaseSequence()
        {
            using (var value = Manager())
            {
                Require(value.ReadRemainingPieces(uint.MaxValue) == 0, "New child counters start zero.");
                //Complete opcode87 native623([2,0,1]) /573(FFFFFFFF) /623(0) /573(FFFFFFFF),
                //original six-presentation-opcode-native.json lifecycle:3,3 even after release.
                value.BeginTemporaryFood(true, 0, 2);
                var ticket = value.PendingTicket;
                Require(value.ReadRemainingPieces(uint.MaxValue) == 3, "Valid266ca4 publishes total before renderer completion.");
                value.BeginTemporaryFood(false);
                Require(value.TemporaryFood == null && value.ReadRemainingPieces(uint.MaxValue) == 3,
                    "2673a8 releases models while retaining child+78/+7c.");
                Require(!value.ObserveTemporaryFirstModel(ticket) && !value.CompleteTemporaryPresentation(ticket),
                    "Released request cannot restore the renderer.");
                value.BeginTemporaryFood(true, 0, 2); ticket = value.PendingTicket;
                value.Consume(0xffff, 1);
                Require(value.ReadRemainingPieces(uint.MaxValue) == 3, "No first model means no portion mutation.");
                Require(value.ObserveTemporaryFirstModel(ticket), "Actual first model observation.");
                value.Consume(0xffff, 1);
                Require(value.TemporaryFood.Consumed == 1 && !value.TemporaryFood.PresentationReady &&
                    value.ReadRemainingPieces(uint.MaxValue) == 2, "First actual model permits consumption before full completion.");
                Require(value.CompleteTemporaryPresentation(ticket), "Current presentation completes.");
                Require(value.ObserveTemporaryModelsReleased(value.TemporaryFood), "Actual renderer teardown observation.");
                value.Consume(0xffff, 1);
                Require(value.ReadRemainingPieces(uint.MaxValue) == 2, "Failed or cleared presentation cannot keep consuming absent models.");
                value.BeginTemporaryFood(false);
                Require(value.ReadRemainingPieces(uint.MaxValue) == 2, "Release retains nonzero consumed count too.");
                value.Consume(0xffff, 1);
                Require(value.ReadRemainingPieces(uint.MaxValue) == 2, "Released renderer cannot consume retained counters.");
                value.Release();
                Require(value.ReadRemainingPieces(uint.MaxValue) == 2, "267428 same-child model release retains counters.");
                value.BeginInitialize(); value.CompleteInitialLoad(value.PendingTicket);
                value.BeginFoodset(0); value.CompleteFoodsetPresentation(value.PendingTicket);
                Require(value.ReadRemainingPieces(uint.MaxValue) == 2, "Same child reload does not reconstruct counters.");
                value.BeginTemporaryFood(true, 0, 2);
                Require(value.ReadRemainingPieces(uint.MaxValue) == 3, "New valid source replaces retained pair.");
                Require(value.ReadRemainingPieces(0xffff) == 0, "0000FFFF is not the full-word temporary selector.");
            }
        }
        private static void VerifyReplacementAndLateCompletion()
        {
            using (var value = Manager())
            {
                var released = 0; var requested = 0;
                value.TemporaryReleased += () => released++;
                value.TemporaryRequested += () => requested++;
                value.BeginTemporaryFood(true, 0, 2);
                var descriptor = value.TemporaryFood; var first = value.PendingTicket;
                var initialReleased = released;
                Throws<ArgumentOutOfRangeException>(() => value.BeginTemporaryFood(true, 0, 3));
                Require(ReferenceEquals(value.TemporaryFood, descriptor) && ReferenceEquals(value.PendingTicket, first) &&
                    released == initialReleased && requested == 1, "Unsupported original raw field is rejected before destructive release.");
                value.BeginTemporaryFood(true, uint.MaxValue, 3);
                Require(ReferenceEquals(value.TemporaryFood, descriptor) && ReferenceEquals(value.PendingTicket, first),
                    "Invalid visible selector never reads unsafe metadata or releases old owner.");
                value.BeginTemporaryFood(true, 0, 2);
                var second = value.PendingTicket;
                Require(!ReferenceEquals(first, second) && requested == 2 && released == initialReleased + 1,
                    "Loading temporary request can be replaced synchronously.");
                Require(!value.ObserveTemporaryFirstModel(first) && !value.CompleteTemporaryPresentation(first) &&
                    value.IsTemporaryPresentationCurrent(second), "Late old callbacks preserve replacement.");
                Require(value.ObserveTemporaryFirstModel(second) && !value.ObserveTemporaryModelsReleased(descriptor),
                    "Old presentation cleanup cannot retire replacement's first model.");
                value.Consume(0xffff, 1);
                Require(value.TemporaryFood.Consumed == 1, "Replacement still has its own first model.");
                value.SetPieceVisible(true); value.SetPieceType(7); value.ChangePieceLength(45, 0);
                value.BeginTemporaryFood(false);
                Require(!value.PieceVisible && value.PieceType == 7 && value.PieceLength == 45 && value.PendingTicket == null,
                    "Release clears visible flag and ticket but preserves independent type/length.");
                Require(!value.CompleteTemporaryPresentation(second), "Cancelled callback stays retired.");
                value.BeginFoodset(0);
                var foodsetTicket = value.PendingTicket;
                Throws<InvalidOperationException>(() => value.BeginTemporaryFood(true, 0, 2));
                Require(ReferenceEquals(value.PendingTicket, foodsetTicket) && value.TemporaryFood == null,
                    "Temporary request does not steal unrelated foodset resource completion.");
            }
        }
        private static void VerifyIndependentVisibilityAndRetirement()
        {
            var value = Manager();
            var dish = value.Dishes.First(d => d.IsVisible);
            var count = value.VisibleCount; var remaining = value.ReadRemainingPieces(0);
            var changed = 0; value.FoodPartVisibilityChanged += () => changed++;
            value.SetFoodPartsVisible(0, false);
            Require(!value.AreFoodPartsVisible(dish) && value.VisibleCount == count &&
                value.ReadRemainingPieces(0) == remaining && changed == 1,
                "741 food-part visibility does not change selector eligibility, portions, or body state.");
            value.SetFoodPartsVisible(uint.MaxValue, true);
            Require(changed == 1, "Invalid visible index has no food-part event.");
            var bodyEvents = 0;
            value.BodyMeshVisibilityChanged += (source, token, visible) =>
            { Require(ReferenceEquals(source, dish) && token == 1271 && !visible, "754 raw token/visible propagation."); bodyEvents++; };
            value.SetBodyMeshVisible(0, 1271, false);
            Require(bodyEvents == 1 && dish.Consumed == 0 && !dish.FoodPartsVisible, "754 is independent of741 and portions.");
            value.Dispose();
            Throws<ObjectDisposedException>(() => value.ReadRemainingPieces(uint.MaxValue));
            Throws<ObjectDisposedException>(() => value.BeginTemporaryFood(false));
            Throws<ObjectDisposedException>(() => value.SetPieceVisible(true));
            Throws<ObjectDisposedException>(() => value.SetFoodPartsVisible(0, true));
            Throws<ObjectDisposedException>(() => value.AreFoodPartsVisible(dish));
            Throws<ObjectDisposedException>(() => value.SetBodyMeshVisible(0, 1271, true));
            Throws<ObjectDisposedException>(() => value.CreateBodyClone(0));
            Throws<ObjectDisposedException>(() => value.ReleaseBodyClone(0));
        }
        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { checks++; return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
        private static void Require(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
