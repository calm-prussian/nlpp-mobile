"""Audit the actual native-component GLB store, not obsolete prebaked aliases."""
import hashlib
import json
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def component_id(path):
    path = Path(path)
    return path.parent.name + '/' + path.stem


class NativeModelStore:
    def __init__(self, directory=ROOT / 'build/model-debug-all/v2'):
        self.directory = directory
        self.catalog = json.loads((directory / 'catalog.json').read_text())
        self.entries = {entry['id']: entry for entry in self.catalog['entries']}
        self.cache = {}

    def model(self, model_id):
        if model_id in self.cache:
            return self.cache[model_id]
        entry = self.entries[model_id]
        if entry['status'] != 'previewable':
            raise ValueError(f'Native component is unavailable: {model_id}')
        with (self.directory / 'model-assets.pack').open('rb') as stream:
            stream.seek(entry['store_offset'])
            payload = stream.read(entry['store_length'])
        magic, version, length, json_length, kind = struct.unpack_from('<5I', payload)
        if (magic, version, length, kind) != (0x46546c67, 2, len(payload), 0x4e4f534a):
            raise ValueError(f'Invalid packed GLB: {model_id}')
        document = json.loads(payload[20:20 + json_length])
        original = document.get('extras', {}).get('sourceBone', '')
        if entry.get('kind') == 'component' and component_id(original) != model_id:
            raise ValueError(f'Packed model lost native source identity: {model_id}')
        ids = [node['extras']['globalBoneId'] for node in document.get('nodes', [])
               if 'globalBoneId' in node.get('extras', {})]
        if len(ids) != len(set(ids)):
            raise ValueError(f'Duplicate global BONE IDs: {model_id}')
        if not document.get('meshes'):
            raise ValueError(f'Empty native component: {model_id}')
        binary_offset = 20 + json_length + 8
        def vectors(accessor_index):
            accessor = document['accessors'][accessor_index]
            view = document['bufferViews'][accessor['bufferView']]
            code = {5121: 'B', 5123: 'H', 5126: 'f'}[accessor['componentType']]
            count = {'VEC4': 4, 'SCALAR': 1}[accessor['type']]
            size = struct.calcsize('<' + code * count)
            offset = binary_offset + view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
            return [struct.unpack_from('<' + code * count, payload, offset + i * view.get('byteStride', size))
                    for i in range(accessor['count'])]
        required = set()
        for node in document.get('nodes', []):
            if 'skin' not in node or 'mesh' not in node: continue
            skin = document['skins'][node['skin']]
            for primitive in document['meshes'][node['mesh']]['primitives']:
                attributes = primitive['attributes']
                for joints, weights in zip(vectors(attributes['JOINTS_0']), vectors(attributes['WEIGHTS_0'])):
                    required.update(document['nodes'][skin['joints'][joint]]['extras']['globalBoneId']
                                    for joint, weight in zip(joints, weights) if weight > 0)
        result = dict(id=model_id, sha256=hashlib.sha256(payload).hexdigest(),
                      bytes=len(payload), bone_ids=ids, required_skin_bone_ids=sorted(required), document=document)
        self.cache[model_id] = result
        return result

    def summary(self, model_id):
        return {key: value for key, value in self.model(model_id).items() if key != 'document'}
