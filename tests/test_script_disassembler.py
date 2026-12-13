import importlib.util
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
TOOL = ROOT / "tools" / "LovePlusScriptDisassembler.py"
SCRIPT_ROOT = ROOT / "extracted" / "partition0" / "romfs" / "script" / "bin"
FUNCTIONS = SCRIPT_ROOT / "script" / "lp2_scriptsys_funclist.bin"
COMMON_SOBJ2 = SCRIPT_ROOT / "script" / "common.sobj2"
COMMAND_SCHEMA = ROOT / "resource" / "scripts" / "native_commands" / "native_command_schema_v1.json"


spec = importlib.util.spec_from_file_location("loveplus_script_disassembler", TOOL)
assert spec is not None and spec.loader is not None
module = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = module
spec.loader.exec_module(module)


class ScriptDisassemblerTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.registry = module.FunctionRegistry.read(FUNCTIONS)

    def test_reads_exact_nddc_function_registry(self) -> None:
        self.assertEqual(len(self.registry.functions), 1181)
        by_id = self.registry.by_id
        self.assertEqual(by_id[1].name, "cmdAllWait")
        self.assertEqual(by_id[8].name, "sdVoiceCall")
        self.assertEqual(by_id[50].name, "motion")
        self.assertEqual(by_id[90].name, "getLoverGirlId")
        self.assertEqual(by_id[1181].name, "clearTimeFlag")

    def test_disassembles_real_t000_container_and_native_call(self) -> None:
        container = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "t000.sbin2", self.registry
        )
        self.assertEqual(container.entry_count, 4)
        self.assertEqual(container.object_count, 4)

        sob2 = container.objects[0]
        self.assertEqual(sob2.code_start, 0x48)
        self.assertEqual(len(sob2.entry_points), 1)
        self.assertEqual(sob2.instructions[0].mnemonic, "LOAD_U16")
        self.assertEqual(sob2.instructions[0].operands["value"], 1)

        call = next(
            instruction
            for instruction in sob2.instructions
            if instruction.offset == 0x5C
        )
        self.assertEqual(call.mnemonic, "CALL_NATIVE")
        self.assertEqual(call.operands["function_id"], 76)
        self.assertEqual(call.operands["function"], "setBitFlag")
        self.assertEqual(call.operands["argument_count"], 2)
        self.assertEqual(call.operands["stack_cleanup_count"], 3)

    def test_sbn2_plaintext_route_and_token_entry_contract(self) -> None:
        container = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "t028.sbin2", self.registry
        )
        route = container.records[0]
        self.assertEqual(route.dispatch_route_high, 0x14001C00)
        self.assertEqual(route.dispatch_route_low, 0x00010000)
        self.assertEqual(route.dispatch_token(0), 0x14001C0000010000)

        source = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "t000.sbin2", self.registry
        )
        operation = next(
            instruction
            for instruction in source.objects[0].instructions
            if instruction.opcode == 0x16
        )
        self.assertEqual(operation.semantic_status, "verified-script-call")
        self.assertEqual(operation.operands["target_route_high"], 0x10038400)
        self.assertEqual(operation.operands["target_route_low"], 0)
        self.assertEqual(operation.operands["entry_selector"], 1)

        target = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "p900.sbin2", self.registry
        )
        self.assertEqual(target.records[0].dispatch_token(1), 0x1003840000000001)
        self.assertIn(1, [entry.selector for entry in target.objects[0].entry_points])

    def test_local_descriptor_table_selects_actual_code_start(self) -> None:
        container = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "a119.sbin2", self.registry
        )
        sob2 = container.objects[14]
        self.assertEqual(sob2.local_storage_size, 8)
        self.assertEqual(sob2.local_descriptor_count, 2)
        self.assertEqual([item.descriptor_type for item in sob2.local_descriptors], [0x44, 0x44])
        self.assertEqual([item.value for item in sob2.local_descriptors], [0, 4])
        self.assertEqual(sob2.code_start, 0x50)
        self.assertEqual(sob2.instructions[-1].mnemonic, "END_STREAM")

    def test_common_sobj2_is_a_global_descriptor_table_without_code(self) -> None:
        sob2 = module.Sob2Object.from_bytes(COMMON_SOBJ2.read_bytes(), COMMON_SOBJ2)
        self.assertEqual(sob2.entry_table_end, 0x40)
        self.assertEqual(sob2.auxiliary_size, 0x1D8)
        self.assertEqual(sob2.auxiliary_count, 118)
        self.assertEqual(sob2.local_descriptor_offset, 0x218)
        self.assertEqual(len(sob2.auxiliary_descriptors), 118)
        self.assertEqual(
            {item.descriptor_type for item in sob2.auxiliary_descriptors}, {0x44}
        )
        self.assertEqual(
            [item.value for item in sob2.auxiliary_descriptors],
            list(range(0, 118 * 4, 4)),
        )
        self.assertEqual(sob2.instructions, [])

    def test_minimal_object_has_zero_return_and_terminal(self) -> None:
        container = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "p082.sbin2", self.registry
        )
        sob2 = container.objects[14]
        self.assertEqual(len(sob2.encrypted), 77)
        self.assertEqual(
            [(item.opcode, item.mnemonic) for item in sob2.instructions],
            [(0x30, "LOAD_ZERO"), (0x13, "RETURN"), (0x00, "END_STREAM")],
        )

    def test_cli_emits_json_with_named_native_calls(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            output = Path(temporary_directory) / "t000.json"
            subprocess.run(
                [
                    sys.executable,
                    str(TOOL),
                    "disasm",
                    str(SCRIPT_ROOT / "NLP_01" / "t000.sbin2"),
                    "--object",
                    "0",
                    "--format",
                    "json",
                    "--output",
                    str(output),
                ],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            document = json.loads(output.read_text())
        self.assertEqual(document["schema"], "loveplus-sob2-disassembly-v1")
        self.assertEqual(len(document["objects"]), 1)
        calls = [
            item
            for item in document["objects"][0]["instructions"]
            if item["mnemonic"] == "CALL_NATIVE"
        ]
        self.assertEqual(calls[0]["operands"]["function"], "setBitFlag")

    def test_scenario_ir_folds_native_arguments_in_vm_push_order(self) -> None:
        container = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "t000.sbin2", self.registry
        )
        scenario = module.build_scenario_object_ir(container.objects[0])

        first_call = next(
            operation
            for block in scenario["blocks"]
            for operation in block["operations"]
            if operation["op"] == "call_native"
        )
        self.assertEqual(first_call["function_id"], 76)
        self.assertEqual(first_call["function"], "setBitFlag")
        self.assertEqual(first_call["argument_order"], "vm_push_order")
        self.assertEqual(
            [argument["value"]["value"] for argument in first_call["arguments"]],
            [1, 0x94000000],
        )
        self.assertEqual(
            [argument["push_index"] for argument in first_call["arguments"]],
            [0, 1],
        )
        self.assertEqual(
            [argument["stack_from_top"] for argument in first_call["arguments"]],
            [2, 1],
        )
        self.assertEqual(
            [argument["argument_from_top"] for argument in first_call["arguments"]],
            [1, 0],
        )
        self.assertEqual(first_call["argument_count"], 2)
        self.assertEqual(first_call["stack_cleanup_count"], 3)
        self.assertEqual(first_call["call_frame"]["role"], "arity_marker")
        self.assertEqual(first_call["call_frame"]["value"]["value"], 2)
        self.assertEqual(scenario["block_count"], 2)
        self.assertEqual(
            scenario["blocks"][0]["state_out"]["accumulator"]["kind"],
            "constant",
        )
        self.assertEqual(scenario["blocks"][0]["terminator"]["op"], "return")
        self.assertEqual(scenario["blocks"][1]["terminator"]["op"], "end_stream")

        local_container = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "a119.sbin2", self.registry
        )
        local_scenario = module.build_scenario_object_ir(local_container.objects[14])
        self.assertTrue(
            any(
                operation["op"] == "slot_snapshot"
                for block in local_scenario["blocks"]
                for operation in block["operations"]
            )
        )

    def test_cli_emits_scenario_ir_json(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            output = Path(temporary_directory) / "t000.ir.json"
            subprocess.run(
                [
                    sys.executable,
                    str(TOOL),
                    "ir",
                    str(SCRIPT_ROOT / "NLP_01" / "t000.sbin2"),
                    "--object",
                    "0",
                    "--output",
                    str(output),
                ],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            document = json.loads(output.read_text())

        self.assertEqual(document["schema"], "loveplus-scenario-ir-v6")
        self.assertEqual(document["source_format"], "SBN2")
        self.assertEqual(len(document["objects"]), 1)
        self.assertEqual(document["objects"][0]["block_count"], 2)

    def test_dispatch_ids_are_explicit_operations_not_common_calls(self) -> None:
        container = module.Sbn2File.read(
            SCRIPT_ROOT / "NLP_01" / "t000.sbin2", self.registry
        )
        scenario = module.build_scenario_object_ir(container.objects[0])
        dispatch = next(
            operation
            for block in scenario["blocks"]
            for operation in block["operations"]
            if operation["op"] == "dispatch_id"
        )
        self.assertEqual(dispatch["dispatch_id"], 0)
        self.assertEqual(dispatch["semantic_status"], "verified-structure")
        self.assertFalse(
            any(
                operation["op"] in ("call_common", "call_common_group")
                for block in scenario["blocks"]
                for operation in block["operations"]
            )
        )

    def test_cli_annotates_known_calls_without_dropping_unknown_calls(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            output = Path(temporary_directory) / "a035.annotated.json"
            subprocess.run(
                [
                    sys.executable,
                    str(TOOL),
                    "ir",
                    str(SCRIPT_ROOT / "NLP_01" / "a035.sbin2"),
                    "--object",
                    "12",
                    "--command-schema",
                    str(COMMAND_SCHEMA),
                    "--output",
                    str(output),
                ],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            document = json.loads(output.read_text())

        annotation = document["native_command_schema"]["annotation"]
        self.assertEqual(annotation["native_calls"], 19)
        self.assertEqual(annotation["annotated_calls"], 19)
        self.assertEqual(annotation.get("unannotated_calls", 0), 0)
        calls = [
            operation
            for block in document["objects"][0]["blocks"]
            for operation in block["operations"]
            if operation["op"] == "call_native"
        ]
        voice = next(item for item in calls if item.get("function") == "sdVoiceCall")
        self.assertEqual(voice["arguments"][-1]["parameter"]["name"], "voice_id")
        self.assertEqual(
            voice["arguments"][-1]["parameter"]["reference_domain"],
            "siren_voice",
        )
        self.assertTrue(all("command_contract" in item for item in calls))

    def test_validates_complete_extracted_corpus(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            output = Path(temporary_directory) / "validation.json"
            subprocess.run(
                [
                    sys.executable,
                    str(TOOL),
                    "validate",
                    str(SCRIPT_ROOT),
                    "--output",
                    str(output),
                ],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            report = json.loads(output.read_text())

        self.assertEqual(report["function_count"], 1181)
        self.assertEqual(report["totals"]["containers"], 1644)
        self.assertEqual(report["totals"]["objects"], 118518)
        self.assertEqual(report["totals"]["entry_points"], 146295)
        self.assertEqual(report["totals"]["instructions"], 15088423)
        self.assertEqual(report["totals"]["branches"], 443391)
        self.assertEqual(report["totals"]["native_calls"], 2063227)
        self.assertTrue(all(report["invariants"].values()))

    def test_validates_scenario_ir_for_complete_extracted_corpus(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            output = Path(temporary_directory) / "scenario_ir_validation.json"
            subprocess.run(
                [
                    sys.executable,
                    str(TOOL),
                    "validate-ir",
                    str(SCRIPT_ROOT),
                    "--command-schema",
                    str(COMMAND_SCHEMA),
                    "--output",
                    str(output),
                ],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            report = json.loads(output.read_text())

        self.assertEqual(report["schema"], "loveplus-scenario-ir-validation-v6")
        self.assertEqual(report["totals"]["containers"], 1644)
        self.assertEqual(report["totals"]["objects"], 118518)
        self.assertEqual(report["totals"]["blocks"], 770592)
        self.assertEqual(report["totals"]["source_instructions"], 15088423)
        self.assertEqual(report["totals"]["native_calls"], 2063227)
        self.assertEqual(
            report["totals"]["explicit_native_arguments"], 2247981
        )
        self.assertEqual(report["totals"]["native_arity_markers"], 2063227)
        self.assertEqual(report["totals"]["slot_snapshots"], 74143)
        self.assertEqual(
            report["totals"]["slot_read_expression_references"], 142458
        )
        self.assertEqual(
            report["totals"]["native_stack_cleanup_values"], 4311208
        )
        annotation = report["native_command_schema"]["annotation"]
        self.assertEqual(annotation["annotated_calls"], 2063227)
        self.assertEqual(annotation["annotated_arguments"], 2247981)
        self.assertEqual(annotation.get("unannotated_calls", 0), 0)
        self.assertEqual(report["operation_counts"].get("raw_instruction", 0), 0)
        self.assertEqual(report["operation_counts"]["dispatch_id"], 361031)
        self.assertEqual(report["operation_counts"]["dispatch_id_group"], 4866)
        self.assertNotIn("call_common", report["operation_counts"])
        self.assertTrue(all(report["invariants"].values()))


if __name__ == "__main__":
    unittest.main()
