"""Nine stationary room models from original5b119c/1d08cc and IMG lookup.

Separate from LovePlusRoomBackgroundNative, which implements native1114's
background classification and must not supply model-generation records.
"""
import json
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH
from tools.LovePlusNativeBackgroundOwner import BackgroundOwnerOracle
from tools.LovePlusNativeNonHeadManm import background_layout
from tools.LovePlusCodeBinFashionMap import parse_package_log, resource_fields


def build_document():
    oracle = BackgroundOwnerOracle()
    packages = parse_package_log(ROOT / 'resource/metadata/extraction/nlpunpacker.log')
    image = (ROOT / 'extracted/partition0/romfs/img.bin').read_bytes()
    rows = []
    for background in range(11094, 11103):
        scene = oracle.select(background)
        resources, offset = background_layout(scene)
        entry = resource_fields(resources[0], packages, image)
        model = f"Package_{entry['physical_package']:05d}/{entry['child_name']}".removesuffix('.mdl')
        rows.append(dict(background_id=background, scene_type=scene, resource=resources[0],
                         model=model, translation_z=offset, resources=list(resources)))
    return dict(code_sha256=CODE_HASH, rows=rows)


if __name__ == '__main__':
    data = build_document()
    (ROOT / 'tools/data/room_model_native.json').write_text(json.dumps(data, separators=(',', ':'))+'\n')
    print('ROOM_MODEL_ORIGINAL_PASS', len(data['rows']))
