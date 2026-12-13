using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverItemSessionSmokeTest
    {
        private sealed class Fixture { public int[] groups; public bool gift_item_use_changes_owner; }

        public static void RunFromCommandLine()
        {
            var fixture = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_item_catalog_native.json")));
            Require(fixture.groups.Length == 513 && !fixture.gift_item_use_changes_owner, "Original fixture incomplete.");
            for (var i = 0; i < fixture.groups.Length; i++)
                Require(LovePlusLoverItemCatalog.Group((uint)i) == fixture.groups[i], "Gift group differs at " + i);
            CheckSession(false); CheckSession(true);
            CheckInvalidCategory();
            Debug.Log("LOVEPLUS_LOVER_ITEM_SESSION_OK groups=513 vm/status/owner-conflict/save/use-noop");
        }

        private static void CheckSession(bool conflict)
        {
            var live = new LovePlusLoverItemInventory();
            live.RecordPurchase(464, 2026, 10, 24);
            var session = new LovePlusLoverItemSession(live);
            Require(live.IsGiftNew(464) && session.Inventory.IsGiftNew(464), "First purchase lost its NEW record while cloning.");
            session.Inventory.MarkViewed(464, false);
            Require(live.IsGiftNew(464) && !session.Inventory.IsGiftNew(464), "Private item view changed live NEW state.");
            var registry = LovePlusNativeCommands.CreateDefault(null);
            LovePlusLoverItemSession.Register(registry);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
            LovePlusLoverItemSession.Attach(runtime, session);
            var rejected = false;
            try { session.Commit(runtime); } catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Unfinished gift script committed.");
            var status = runtime.Start(Script(
                Call(894, 0, 7, 464, 6), // native argument order: state, item, category
                Call(914, 4, 464, 6), // category6 use is a no-op
                Call(911, 8, 464, 6)));
            Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 1, "Gift VM failed: " + runtime.Error);
            Require(live.GetStatus(464) == 1 && live.selected7 == -1, "Pending session mutated live inventory.");
            Require(session.Inventory.GetStatus(464) == 7 && session.Inventory.selected7 == 464 &&
                session.Inventory.owned[464], "Original itemChangeState/use contract differs.");
            if (conflict)
            {
                live.SetStatus(464, 3);
                rejected = false;
                try { session.Commit(runtime); } catch (InvalidOperationException) { rejected = true; }
                Require(rejected && live.GetStatus(464) == 3 && live.selected7 == -1 && live.IsGiftNew(464),
                    "Conflict partially published gift state or cleared live NEW.");
                return;
            }
            session.Commit(runtime);
            var restored = JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(JsonConvert.SerializeObject(live));
            restored.Validate();
            Require(restored.GetStatus(464) == 7 && restored.selected7 == 464 &&
                LovePlusLoverItemCatalog.OwnedItems(restored).SequenceEqual(new[] { 464 }), "Gift state not restored.");
            Require(!live.IsGiftNew(464) && !restored.IsGiftNew(464), "Committed item view lost its cleared NEW on publication or reload.");
            rejected = false;
            try { session.Commit(runtime); } catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Gift transaction published twice.");
        }

        private static void CheckInvalidCategory()
        {
            var live = new LovePlusLoverItemInventory();
            live.RecordPurchase(4, 2026, 10, 24);
            var session = new LovePlusLoverItemSession(live);
            var registry = LovePlusNativeCommands.CreateDefault(null);
            LovePlusLoverItemSession.Register(registry);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
            LovePlusLoverItemSession.Attach(runtime, session);
            runtime.Start(Script(Call(894, 0, 7, 4, 3)));
            Require(runtime.Status != ScenarioRuntimeStatus.Completed && live.GetStatus(4) == 1,
                "Non-gift inventory silently aliased category6.");
        }

        private static ScenarioOperation Call(int id, int offset, params uint[] args) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = args.Length,
            source_offsets = new[] { offset, offset + 1 },
            arguments = args.Select((value, index) => new ScenarioArgument
            { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
        };

        private static ScenarioObjectIr Script(params ScenarioOperation[] operations)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native",
                source_offset = operations[operations.Length - 1].source_offsets[0] };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
