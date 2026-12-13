"""Original non-head MANM corpus and multi-material ARM publication fixtures.

Binding uses MDL matname symbols, never an assumed slot or texture filename.
This catalogue deliberately does not infer a scene owner for an unreferenced
animation: resource availability is not evidence that the game plays it.
"""
import base64
import json
import struct
import xml.etree.ElementTree as ET
from tools.LovePlusNativeManm import ManmOracle, head_bindings
from tools.LovePlusManmParser import ManmFile
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH
from tools.LovePlusSmatContract import parse_smat, one_chunk


def background_selection(scene_type):
    return background_layout(scene_type)[0]


def background_layout(scene_type):
    from tools.LovePlusNativePhysics import PhysicsOracle
    from unicorn.arm_const import UC_ARM_REG_R7, UC_ARM_REG_SP, UC_ARM_REG_PC, UC_ARM_REG_S16
    oracle = PhysicsOracle()
    oracle.uc.mem_write(0xb000a6, struct.pack('<h', scene_type))
    oracle.uc.reg_write(UC_ARM_REG_R7, 0xb00000)
    oracle.uc.reg_write(UC_ARM_REG_SP, 0xe00000)
    # Enter after package completion, leave before allocation/loading.
    oracle.uc.emu_start(0x1d0a44, 0x1d0e78, count=1000)
    if oracle.uc.reg_read(UC_ARM_REG_PC) != 0x1d0e78:
        raise ValueError('Original background selection did not reach its load boundary')
    return (struct.unpack('<7I', oracle.uc.mem_read(0xe00000, 28)),
            struct.unpack('<f', struct.pack('<I', oracle.uc.reg_read(UC_ARM_REG_S16)))[0])


def background_bindings():
    from tools.LovePlusCodeBinFashionMap import parse_package_log, resource_fields
    packages = parse_package_log(ROOT/'resource/metadata/extraction/nlpunpacker.log')
    image = (ROOT/'extracted/partition0/romfs/img.bin').read_bytes()
    result = {}
    for scene_type in range(300, 305):
        selection = background_selection(scene_type)
        for model, animation in zip(selection[1:4], selection[4:7]):
            if animation == 0:
                continue
            entries = [resource_fields(resource, packages, image) for resource in (model, animation)]
            paths = [f"Package_{entry['physical_package']:05d}/{entry['child_name']}" for entry in entries]
            result[paths[1]] = dict(model=paths[0].removesuffix('.mdl'),
                model_resource=model, animation_resource=animation, scene_type=scene_type)
    return result


def build_document(with_fixtures=False):
    image = ROOT / 'extracted/partition0/romfs/Image'
    heads = {row['animation'] for row in head_bindings()}
    owners = background_bindings()
    rows = []
    oracle = ManmOracle() if with_fixtures else None
    for path in sorted(image.glob('*/*.manm')):
        animation = path.relative_to(image).as_posix()
        if animation in heads:
            continue
        clip = ManmFile.read(path)
        bindings = []
        matcs = []
        for target in clip.targets:
            candidates = []
            for mdl in path.parent.glob('*.mdl.xml'):
                if animation in owners and mdl.relative_to(image).as_posix() != owners[animation]['model'] + '.mdl.xml':
                    continue
                symbols = [int(value.text) for value in ET.parse(mdl).getroot().findall(
                    "./Parameters/Parameter[@Name='matname']/Values/Value")]
                if target.target_id in symbols:
                    candidates.append((mdl, symbols.index(target.target_id)))
            if len(candidates) != 1:
                raise ValueError(f'Ambiguous MDL material symbol: {animation}/{target.target_id}')
            mdl, slot = candidates[0]
            smat = mdl.with_name(mdl.name.removesuffix('.mdl.xml') + '.smat')
            matc = one_chunk(parse_smat(smat)['materials'][slot], 'MATC')['payload']
            matcs.append(matc)
            colors = [list(matc[(5+i)*4:(6+i)*4][::-1]) for i in range(6)]
            colors += [list(matc[i*4:(i+1)*4][::-1]) for i in range(5)]
            bindings.append(dict(symbol=target.target_id, model=smat.relative_to(image).with_suffix('').as_posix(),
                                 slot=slot, colors=colors))
        row = dict(animation=animation, bindings=bindings, owner=owners.get(animation),
                   bytes=base64.b64encode(path.read_bytes()).decode())
        if oracle:
            # Fractional samples, exact end, end+epsilon, reset and large steps.
            deltas = [.5] * (clip.duration_frames * 2) + [0, .01, 0, 1000, 0, .5]
            row['samples'] = oracle.simulate_targets(path, matcs, deltas)
        rows.append(row)
    return dict(schema='loveplus-native-nonhead-manm-v1', code_sha256=CODE_HASH, animations=rows)


def runtime_document():
    from tools.LovePlusNativeBackgroundOwner import BackgroundOwnerOracle
    from tools.LovePlusBackgroundContract import verified_special_script_selectors
    from tools.LovePlusCodeBinFashionMap import parse_package_log, resource_fields
    document = build_document()
    image_root = ROOT / 'extracted/partition0/romfs/Image'
    for row in document['animations']:
        row.pop('bytes')
        clip = ManmFile.read(image_root / row['animation'])
        row['clip'] = dict(duration=clip.duration_frames, tracks=[
            dict(target=target.target_id, parameter=track.parameter_id,
                 keys=[[key.frame, key.value, key.incoming_tangent, key.outgoing_tangent]
                       for key in track.keys])
            for target in clip.targets for track in target.tracks])
    packages = parse_package_log(ROOT / 'resource/metadata/extraction/nlpunpacker.log')
    image = (ROOT / 'extracted/partition0/romfs/img.bin').read_bytes()
    generated = verified_special_script_selectors()
    oracle = BackgroundOwnerOracle()
    scenes = []
    # Preserve the existing registration order, including adjacent aliases
    # 477/482. Append newly recovered scenes after the old portable catalogue.
    for selector in (
        *range(467, 472), 474, 477, 482, 8003, 8004, 8005, 479,
        472, 473, 475, 476, 478, 480, 481, 8000, 8001, 8002,
    ):
        scene_type = oracle.select(selector)
        resources, offset = background_layout(scene_type)
        models = []
        for resource in resources[:4]:
            # Preserve the original slot numbers:307 has no fixed background,
            # while its three moving models still occupy slots1..3.
            if resource == 0:
                models.append(None)
                continue
            entry = resource_fields(resource, packages, image)
            models.append(f"Package_{entry['physical_package']:05d}/{entry['child_name']}".removesuffix('.mdl'))
        scenes.append(dict(selector=selector, background_id=generated[str(selector)]['background_id'],
                           scene_type=scene_type, models=models,
                           cycle=oracle.read(0x790dc4 + (scene_type - 300) * 4, 'f')[0],
                           translation_z=offset))
    document['background_scenes'] = scenes
    document['background_clock'] = dict(
        maximum_movement_ms=oracle.read(0x1d08b0, 'f')[0],
        frames_per_ms=oracle.read(0x1d08b4, 'f')[0],
        speed_scale=oracle.read(0x1d00d0, 'f')[0],
        milliseconds_scale=oracle.read(0x1d00d4, 'f')[0],
        default_speed=oracle.get(0x890eb4, 'f')[0],
        acceleration=oracle.read(0x1cf69c, 'f')[0],
        segment_factor=oracle.read(0x1cf6a4, 'f')[0])
    return document


if __name__ == '__main__':
    import sys
    fixtures = '--fixtures' in sys.argv
    runtime = '--runtime' in sys.argv
    document = runtime_document() if runtime else build_document(fixtures)
    # Contains original MANM bytes: keep this diagnostic artifact ignored.
    path = ROOT / ('unity-assets/bootstrap/LovePlusDemo/NativeNonHeadManm.json' if runtime else
                   'build/native-nonhead-manm/fixtures.json' if fixtures else
                   'build/native-nonhead-manm/catalog.json')
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(document, separators=(',', ':')) + '\n')
    print('Native non-head MANM:', len(document['animations']), path)
