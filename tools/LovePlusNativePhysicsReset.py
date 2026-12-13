"""Original 70bdc8 reference locals, selected from the controller hair BONE.

The matrices are produced by the original 68de24 construction/math sequence,
not by the composed GLB's per-mesh bind defaults.
"""
import json
from functools import lru_cache

from tools.LovePlusNativeMaterialState import ROOT
from tools.LovePlusNativeSkinningAudit import SkinningOracle
from tools.LovePlusMotParser import BoneFile


@lru_cache(maxsize=None)
def reference_locals(relative_path):
    skeleton = BoneFile.read(ROOT / 'extracted/partition0/romfs/Image' / relative_path)
    oracle = SkinningOracle()
    worlds, _ = oracle.reference(skeleton)
    result = []
    for bone in skeleton.bones:
        if bone.parent_slot < 0:
            continue
        # Exact 70bdc8 prefix: inverse(parent reference) * child reference.
        oracle.put(0xb30000, worlds[bone.parent_slot])
        oracle.call(0x69c158, (0xb30000,))
        oracle.put(0xb30100, worlds[bone.slot])
        oracle.call(0x69bd68, (0xb30000, 0xb30100))
        result.append(dict(id=bone.bone_id,
                           parent=skeleton.bones[bone.parent_slot].bone_id,
                           local=oracle.matrix(0xb30000)))
    return result


def controller_references(required_ids):
    catalog = json.loads((ROOT / 'resource/models/catalog/model_component_catalog.json').read_text())
    result = {}
    for model in catalog['models']:
        # This is the same source-role catalogue used to select the actual
        # production hair component, including the three default controllers.
        if model.get('component_role') != 'hair' or model.get('status') != 'valid':
            continue
        source = model['relative_path']
        result[source.removesuffix('.bone')] = [
            row for row in reference_locals(source) if row['id'] in required_ids]
    return result
