"""Independent SMES -> native ARM matrices -> final vertex fixtures.

The exporter/runtime sampler are not used for expected poses. DAE is checked
against original triangle corners (including BONI's depth-first palette).
Fixtures are local generated evidence, not runtime clothing special cases.
"""
import json
import struct

from tools.LovePlusNativeSkirt import MotPoseOracle
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH
from tools.LovePlusMotParser import BoneFile, MotFile


class SkinningOracle(MotPoseOracle):
    def put(self, address, values):
        self.uc.mem_write(address, struct.pack('<' + 'f' * len(values), *values))

    def matrix(self, address, count=12):
        return list(struct.unpack('<' + 'f' * count, self.uc.mem_read(address, count * 4)))

    def reference(self, skeleton):
        worlds, inverses = [], []
        for bone in skeleton.bones:
            # This is the exact per-bone 0x68de24 constructor call sequence.
            self.call(0x69cac0, (0xb30000,))
            self.call(0x69b768, (0xb30000,))
            self.put(0xb30200, bone.scale)
            self.call(0x69c140, (0xb30000, 0xb30200))
            for address, angle in zip((0x69be48, 0x69bf20, 0x69bff8), bone.rotation_euler):
                self.call(address, (0xb30000,), (angle,))
            self.put(0xb30200, bone.translation)
            self.call(0x69ca90, (0xb30000, 0xb30200))
            if bone.parent_slot >= 0:
                self.put(0xb30100, worlds[bone.parent_slot])
                self.call(0x11006c, (0xb30000, 0xb30100))
            worlds.append(self.matrix(0xb30000, 16))
            self.call(0x69c158, (0xb30000,))
            inverses.append(self.matrix(0xb30000))
        return worlds, inverses

    def posed_worlds(self, skeleton, motions):
        poses = {}
        for path in motions:
            self.bind(path.read_bytes())
            for index, track in enumerate(MotFile.read(path).tracks):
                if track.bone_id in skeleton.by_id:
                    poses[track.bone_id] = self.sample(index, 0., skeleton.by_id[track.bone_id])
        worlds = []
        for bone in skeleton.bones:
            pose = poses.get(bone.bone_id)
            if pose is None:
                self.call(0x69b3ec, (0xb30200,), bone.rotation_euler)
                pose = (*bone.translation, *bone.scale, *bone.rotation_euler,
                        *self.matrix(0xb30200, 4))
            self.put(0xb30200, pose[9:13])
            self.call(0x69d110, (0xb30000, 0xb30200))
            self.put(0xb30200, pose[3:6])
            self.call(0x69d2c4, (0xb30000, 0xb30200))
            self.put(0xb30200, pose[:3])
            self.call(0x69d394, (0xb30000, 0xb30200))
            if bone.parent_slot >= 0:
                self.put(0xb30100, worlds[bone.parent_slot])
                self.call(0x69d2ac, (0xb30000, 0xb30100))
            worlds.append(self.matrix(0xb30000))
        return worlds

    def skin_matrices(self, worlds, inverses):
        result = []
        for world, inverse in zip(worlds, inverses):
            self.put(0xb30000, world)
            self.put(0xb30100, inverse)
            self.call(0x69d208, (0xb30000, 0xb30100))
            result.append(self.matrix(0xb30000))
        return result


def original_corners(path, skeleton):
    data = path.read_bytes()
    if data[:4] != b'SMES':
        raise ValueError('Expected original SMES')
    traversal = []

    def walk(parent):
        for bone in skeleton.bones:
            if bone.parent_slot == parent:
                traversal.append(bone.slot)
                walk(bone.slot)
    walk(-1)
    count, = struct.unpack_from('<I', data, 8)
    result = []
    for mesh in range(count):
        _, _, layout, vertex_count, vertices, cursor, _, _ = struct.unpack_from('<8I', data, 12 + mesh * 32)
        if layout != 7 or (cursor - vertices) != vertex_count * 64:
            raise ValueError('Unsupported SMES layout; do not guess a vertex stride')
        corners, palette = [], []
        while data[cursor:cursor + 4] != bytes(4):
            tag, size = struct.unpack_from('<4sI', data, cursor)
            if tag == b'BONI':
                n, = struct.unpack_from('<H', data, cursor + 8)
                palette = [traversal[i] for i in struct.unpack_from('<' + 'H' * n, data, cursor + 10)]
            elif tag == b'IDX ':
                mode, n = struct.unpack_from('<HH', data, cursor + 8)
                if mode != 0:
                    raise ValueError('Unsupported primitive mode')
                for index in struct.unpack_from('<' + 'H' * n, data, cursor + 12):
                    offset = vertices + index * 64
                    position = struct.unpack_from('<3f', data, offset)
                    joints = struct.unpack_from('<4B', data, offset + 44)
                    weights = struct.unpack_from('<4f', data, offset + 48)
                    influences = {palette[joint]: weight for joint, weight in zip(joints, weights) if weight > 0}
                    corners.append((position, influences))
            cursor += 8 + size
        result.append(corners)
    return result


def build_document():
    # Imports support the existing exporter tools' flat-module dependencies.
    import sys
    tool_directory = str(ROOT / 'tools')
    if tool_directory not in sys.path:
        sys.path.insert(0, tool_directory)
    from LovePlusGltfExporter import read_dae
    from tools.LovePlusNativeModelAudit import NativeModelStore
    image = ROOT / 'extracted/partition0/romfs/Image'
    store = NativeModelStore()
    oracle = SkinningOracle()
    models = []
    motions = ['Package_03558/m_lower000.mot', 'Package_03577/m_skirt_100__m_skirt_100.mot']
    for model_id in ('Package_00314/m_01_001', 'Package_01586/r_01_001', 'Package_00985/n_01_010'):
        base = image / model_id
        skeleton = BoneFile.read(base.with_suffix('.bone'))
        dae = read_dae(base.with_suffix('.dae'), skeleton, False)
        corners = original_corners(base.with_suffix('.smes'), skeleton)
        _, inverses = oracle.reference(skeleton)
        worlds = oracle.posed_worlds(skeleton, [image / path for path in motions])
        matrices = oracle.skin_matrices(worlds, inverses)
        meshes = []
        assert len(dae.primitives) == len(corners)
        max_position_error = max_weight_error = 0.
        for primitive, native in zip(dae.primitives, corners):
            assert len(primitive.indices) == len(native)
            expected = [None] * len(primitive.positions)
            for index, (position, influences) in zip(primitive.indices, native):
                error = max(abs(a - b) for a, b in zip(primitive.positions[index], position))
                max_position_error = max(error, max_position_error)
                assert error < .001, (model_id, primitive.name, error)
                imported = {joint: weight for joint, weight in zip(primitive.joints[index], primitive.weights[index]) if weight > 0}
                assert imported.keys() == influences.keys(), (model_id, primitive.name, imported, influences)
                error = max(abs(imported[key] - value) for key, value in influences.items())
                max_weight_error = max(error, max_weight_error)
                assert error < .00001
                vertex = [sum(weight * (sum(matrices[joint][axis * 4 + k] * position[k] for k in range(3))
                          + matrices[joint][axis * 4 + 3]) for joint, weight in influences.items()) for axis in range(3)]
                expected[index] = [-vertex[0] * .01, vertex[1] * .01, vertex[2] * .01]
            assert all(vertex is not None for vertex in expected)
            meshes.append(dict(name=primitive.name, vertices=expected))
        gltf = store.model(model_id)['document']
        for mesh_index, mesh in enumerate(meshes):
            mesh['node'] = next(node['name'] for node in gltf['nodes'] if node.get('mesh') == mesh_index)
        entry = store.entries[model_id]
        models.append(dict(id=model_id, offset=entry['store_offset'], length=entry['store_length'],
                           ids=[bone.bone_id for bone in skeleton.bones], meshes=meshes,
                           source_position_error_cm=max_position_error, source_weight_error=max_weight_error))
    return dict(code_sha256=CODE_HASH, motions=motions, models=models)


if __name__ == '__main__':
    document = build_document()
    target = ROOT / 'build/native-motion/skinning-fixtures.json'
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(json.dumps(document, separators=(',', ':')) + '\n')
    print([(row['id'], sum(len(mesh['vertices']) for mesh in row['meshes']),
            row['source_position_error_cm'], row['source_weight_error']) for row in document['models']])
