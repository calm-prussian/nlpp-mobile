import json
import re
import unittest

from tools.LovePlusNativeMotionRegions import RegionOracle, build_document, ROOT


class NativeMotionRegionTests(unittest.TestCase):
    def test_debug_names_match_original_nddc_registry(self):
        from tools.LovePlusScriptDisassembler import FunctionRegistry
        registry = FunctionRegistry.read(ROOT /
            'extracted/partition0/romfs/script/bin/script/lp2_scriptsys_funclist.bin')
        source = (ROOT / 'Assets/LovePlusRuntime/Runtime/LovePlusNativeCommandTextParser.cs').read_text()
        entries = dict((name, int(number)) for name, number in
                       re.findall(r'\{ "(\w+)", (\d+)u \}', source))
        for function_id in (594, 595):
            self.assertEqual(entries.get(registry.by_id[function_id].name), function_id)

    def test_shipped_resources_are_original_table_and_container_entries(self):
        data = build_document()
        self.assertEqual(data, json.loads((ROOT /
            'unity-assets/bootstrap/LovePlusDemo/NativeMotionRegions.json').read_text()))
        self.assertEqual([len(region) for region in data['regions']], [16, 14])
        for region in data['regions']:
            self.assertIsNone(region[0])
            # Several original regional MOTs are static frame-zero poses.
            self.assertTrue(all(row['duration'] >= 0 for row in region[1:]))
        self.assertTrue(any(row['duration'] == 0 for row in data['regions'][0][1:]))

    def test_every_original_selector_and_clear(self):
        data = build_document()
        for region, table in enumerate(data['regions']):
            for selector in range(1, len(table)):
                with self.subTest(region=region, selector=selector):
                    oracle = RegionOracle()
                    oracle.set_base(0x12340001, 2.75)
                    oracle.select(region, selector, 0)
                    state = oracle.tick(0)[region]
                    self.assertEqual(state['descriptors'][2]['first']['resource'], table[selector]['resource'])
                    oracle.select(region, 0, 0)
                    self.assertEqual(oracle.tick(0)[region]['descriptors'], [None, None, None])

    def test_body_blend_defers_region_and_same_selector_does_not_restart(self):
        oracle = RegionOracle()
        oracle.set_base(0x12340001, 2.75)
        oracle.select(0, 1, 100)
        state = oracle.tick(25, body_blending=True)[0]
        self.assertTrue(state['pending'])
        self.assertEqual(state['descriptors'], [None, None, None])
        state = oracle.tick(25)[0]
        self.assertFalse(state['pending'])
        self.assertAlmostEqual(state['descriptors'][2]['second']['frame'], 2.75)
        oracle.select(0, 1, 900)
        state = oracle.tick(25)[0]
        self.assertEqual(state['duration'], 100)
        self.assertEqual(state['elapsed'], 50)

    def test_clear_restarts_outgoing_clock_and_floors_base_frame(self):
        oracle = RegionOracle()
        oracle.set_base(0x12340001, 2.75)
        oracle.select(1, 1, 0)
        oracle.tick(100)
        oracle.select(1, 0, 100)
        descriptor = oracle.snapshot()[1]['descriptors'][2]
        self.assertEqual(descriptor['first']['frame'], 2)
        self.assertEqual(descriptor['second']['frame'], 0)
        self.assertEqual(descriptor['weight'], 1)
