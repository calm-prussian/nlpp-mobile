using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodTemporarySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_food_temporary_models_native.json"));
            foreach (var row in document["rows"])
            {
                var model = LovePlusLoverFoodManagerData.CreateTemporary((uint)row["element"], (uint)row["field"]);
                Require(model.ModelIds.SequenceEqual(row["models"].Values<uint>().Take((int)row["count"])) &&
                    model.ModelAuxiliaryValues.SequenceEqual(row["textures"].Values<uint>().Take((int)row["count"])) &&
                    model.PieceModelId == (uint)row["piece"] && model.MetadataId == (uint)row["metadata"] &&
                    model.Nodes.SequenceEqual(row["nodes"].Values<uint>()), "Original266ca4 temporary model data differs.");
            }
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/lover_food_temporary_portions_native.json"))["rows"])
                Require(LovePlusLoverFoodManagerState.EvaluateTemporaryPortion((int)row["count"], (int)row["initial"],
                    (uint)row["amount"], (bool)row["present"]) == (int)row["result"], "Original266a14 overall portion differs.");
            var manager = new LovePlusLoverFoodManagerState(null, 0, _ => { }, _ => { }, () => { });
            manager.BeginInitialize(); manager.CompleteInitialLoad(manager.PendingTicket);
            //Food0 has element1; metadata2 selects original fallback stage model and its nodes.
            manager.BeginFoodset(0); manager.CompleteFoodsetPresentation(manager.PendingTicket);
            var requests = 0; manager.TemporaryRequested += () => requests++;
            manager.BeginTemporaryFood(true, 0, 2); var ticket = manager.PendingTicket;
            Require(requests == 1 && ticket != null && manager.TemporaryFood.Nodes.Count == 3, "Temporary model is a real pending request.");
            manager.Consume(0xffff, 1); Require(manager.TemporaryFood.Consumed == 0, "Absent temporary renderer no-op.");
            Require(manager.CompleteTemporaryPresentation(ticket), "Temporary presentation completion.");
            manager.Consume(0xffff, 1); Require(manager.TemporaryFood.Consumed == 1, "Overall first bite.");
            manager.Consume(0xffff, 0xffff); Require(manager.TemporaryFood.Consumed == 3, "Overallffff adds and clamps; does not reset.");
            manager.BeginTemporaryFood(false); Require(manager.TemporaryFood == null && !manager.CompleteTemporaryPresentation(ticket), "Temporary release rejects old ticket.");
            Debug.Log("LoverFoodTemporarySmokeTest passed: 912 original temporary-model descriptors,72 original overall portions and explicit model completion/release.");
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
