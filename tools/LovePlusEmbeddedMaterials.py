"""Stage native material identity and original PNG/mips for embedded GLBs.

This reads the already verified native material contract and original images;
it does not rebuild external packs or select clothing. Output stays ignored
with the game's other staged character assets.
"""
import base64
import hashlib
import json
import struct
from pathlib import Path
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH


def build_document():
    state = json.loads((ROOT / 'unity-assets/bootstrap/LovePlusDemo/NativeMaterialState.json').read_text())
    identities, paths = {}, set()
    resource_root = ROOT / 'unity-assets/content'
    for path in sorted((resource_root / 'LovePlusDemo/Characters').glob('*.glb')):
        raw = path.read_bytes()
        gltf = json.loads(raw[20:20 + struct.unpack_from('<I', raw, 12)[0]])
        extra = gltf['extras']
        # The same story-girl domain used by sbin2 and the exported GLB.
        girl = ('manaka', 'rinko', 'nene').index(extra['character'])
        for component in extra.get('components', [extra]):
            bone = Path(component['sourceBone'])
            model = bone.parent.name + '/' + bone.stem
            for program in state['complex_programs'][model].values():
                for texture in program['textures']:
                    paths.update([texture['path']] + texture['mips'])
        identities[str(path.relative_to(resource_root).with_suffix(''))] = dict(
            sha256=hashlib.sha256(raw).hexdigest(), story_girl=girl,
            document=dict(extras=extra, nodes=[dict(name=node['name'], extras=node['extras'])
                for node in gltf['nodes'] if 'globalBoneId' in node.get('extras', {})]))
    textures = {}
    for path in sorted(paths):
        raw = (ROOT / 'extracted/partition0/romfs/Image' / path).read_bytes()
        textures[path] = dict(sha256=hashlib.sha256(raw).hexdigest(), data=base64.b64encode(raw).decode())
    return dict(schema='loveplus-embedded-native-materials-v1', code_sha256=CODE_HASH,
                material_contract_sha256=hashlib.sha256((resource_root / 'LovePlusDemo/NativeMaterialState.json').read_bytes()).hexdigest(),
                identities=identities, textures=textures)


if __name__ == '__main__':
    document = build_document()
    path = ROOT / 'unity-assets/content/LovePlusDemo/Characters/NativeMaterials.json'
    path.write_text(json.dumps(document, separators=(',', ':')) + '\n')
    print('Embedded native material identities/textures:', len(document['identities']), len(document['textures']))
