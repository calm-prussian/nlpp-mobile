import json
import unittest

from tools.LovePlusNativeSkirt import build_document, clock_policy, MotPoseOracle
from tools.LovePlusNativeMotionRegions import RegionOracle
from tools.LovePlusNativeMaterialState import ROOT
from tools.LovePlusMotParser import BoneFile, MotFile, apply_channels, collada_gltf_euler_to_quaternion


class NativeSkirtTests(unittest.TestCase):
    def test_native_matrix_and_original_smes_vertex_fixtures(self):
        from tools.LovePlusNativeSkinningAudit import build_document as build_skinning
        actual = build_skinning()
        self.assertEqual(len(actual['models']), 3)
        self.assertEqual(sum(len(mesh['vertices']) for model in actual['models']
                             for mesh in model['meshes']), 6155)
        for model in actual['models']:
            self.assertLess(model['source_position_error_cm'], .00005)
            self.assertLess(model['source_weight_error'], .000001)

    def test_original_lower_and_skirt_pose_sampling_for_three_reference_skeletons(self):
        oracle = MotPoseOracle()
        table = json.loads((ROOT / 'unity-assets/bootstrap/LovePlusDemo/NativeSkirt.json').read_text())
        resources = {row['resource']: row for row in table['resources']}
        lower = json.loads((ROOT / 'unity-assets/bootstrap/LovePlusDemo/NativeMotionRegions.json').read_text())['regions'][1]
        selected = {row['resource'] for row in lower if row is not None}
        selected.update(resources[key]['auxiliary'] for key in tuple(selected))
        image = ROOT / 'extracted/partition0/romfs/Image'
        count = 0
        for reference in ('Package_00314/m_01_001.bone', 'Package_01586/r_01_001.bone',
                          'Package_00985/n_01_010.bone'):
            bones = BoneFile.read(image / reference).by_id
            for key in sorted(selected):
                source = image / resources[key]['animation'][4:]
                motion = MotFile.read(source)
                oracle.bind(source.read_bytes())
                for index, track in enumerate(motion.tracks):
                    if track.bone_id not in bones:
                        continue
                    bone = bones[track.bone_id]
                    for frame in sorted({0., motion.frame_count * .5, float(motion.frame_count)}):
                        actual = oracle.sample(index, frame, bone)
                        expected = dict(translation=list(bone.translation),
                                        rotation_euler_radians=list(bone.rotation_euler), scale=list(bone.scale))
                        if track.frames:
                            apply_channels(expected, track.evaluate_channels(frame))
                        channels = expected['translation'] + expected['scale'] + expected['rotation_euler_radians']
                        with self.subTest(reference=reference, resource=key, bone=track.bone_id, frame=frame):
                            self.assertLess(max(abs(a - b) for a, b in zip(actual[:9], channels)), .0002)
                            # The original quaternion uses a linear trig LUT;
                            # do not treat its small nonunit norm as another axis convention.
                            quaternion = collada_gltf_euler_to_quaternion(expected['rotation_euler_radians'])
                            self.assertLess(max(abs(a - b) for a, b in zip(actual[9:], quaternion)), .0003)
                        count += 1
        self.assertGreater(count, 500)

    def test_all_pack_selections_and_clock_policies_match_original(self):
        actual = build_document()
        self.assertEqual(actual, json.loads((ROOT / 'unity-assets/bootstrap/LovePlusDemo/NativeSkirt.json').read_text()))
        self.assertEqual(len(actual['resources']), 2207)
        self.assertEqual(len(actual['auxiliaries']), 280)

    def test_fallback_guard_is_descriptor_wide_not_per_clock(self):
        self.assertEqual(clock_policy(0xe01000d), dict(hold=False, offset=0))
        oracle = RegionOracle()
        oracle.set_body(0xa710001, 0xa720001, (5.75, 3.75), .4)
        descriptor = oracle.descriptor(0xe01000d, 0xe010007)
        oracle.put(0xb000ac, 'I', descriptor)
        result = oracle.sync_auxiliary()
        self.assertFalse(result['animation_driven'])
        self.assertEqual(result['descriptor']['first']['frame'], 0)
        self.assertEqual(result['descriptor']['second']['frame'], 0)

    def test_original_release_predicate_does_not_clear_ordinary_package(self):
        for group in (0xa710000, 0xe020000, 0):
            oracle = RegionOracle()
            oracle.set_base(0xa710001, 3.75)
            oracle.select(1, 1, 0)
            oracle.select(1, 2, 100)
            expected = oracle.snapshot()
            self.assertEqual(oracle.release(group), expected)
