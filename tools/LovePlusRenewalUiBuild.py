#!/usr/bin/env python3
"""Stage original renewal feedback images and exact layout material evidence.

Output is ignored game content. Existing Unity meta files are preserved.
"""
from __future__ import annotations
import hashlib
import json
import shutil
import struct
import sys
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'tools'))
from LovePlusUiAnimationBuild import parse_tclyt
from LovePlusMailUiBuild import material_bindings
from LovePlusMailWebUiBuild import native_pane_origins
from LovePlusSdResultContract import OriginalArchive
from BclanBatchExtractor import parse_bclan

RELATIVE = Path('partition0/romfs/Image/Package_05644/Skinship')
LAYOUTS = ('romantic_pts_f_gauge', 'romantic_pts_time_gauge', 'sk_pts_heart',
           'sk_pts_gauge', 'sk_pts_kiss_icon')
FEEDBACK_LAYOUTS = ('sk_pts_heart', 'sk_pts_kiss_icon', 'sk_pts_kiss_touch',
                    'romantic_pts_touch_eff', 'romantic_pts_time_00', 'sk_mov_right_bonus',
                    'romantic_pts_bonus_num', 'manl_pts_btn19_0', 'manl_pts_btn23_0',
                    'sk_pts_t_num', 'sk_pts_gauge', 'sk_pts_gauge_mask', 'sk_pts_gauge_waku',
                    'romantic_pts_f_gauge', 'romantic_pts_time_gauge', 'romantic_pts_time_01',
                    'skinship_pts_cmn', 'kiss_pts_effect', 'kiss_pts_effect_l', 'sk_pts_shabon',
                    'skinship_mov_left', 'skinship_mov_right')
TRANSITION_LAYOUTS = ('skinship_mov_left', 'skinship_mov_right', 'kiss_pts_effect_l', 'kiss_pts_effect')
NATIVE_ORIGIN_LAYOUTS = TRANSITION_LAYOUTS + (
    'romantic_pts_f_gauge', 'romantic_pts_time_gauge', 'romantic_pts_time_01',
    'romantic_pts_time_00', 'romantic_pts_bonus_num', 'sk_mov_right_bonus', 'sk_pts_shabon',
)


def transition_slots(package: Path) -> list[dict]:
    slots = []
    for index, layout in enumerate(TRANSITION_LAYOUTS[:2], 1):
        binary = (package / f'MenuRenewalSkinship{index:02}.dmst').read_bytes()
        if binary[:4] != b'DMST':
            raise ValueError('Invalid original renewal transition table')
        strings, = struct.unpack_from('<I', binary, 4)
        acts = []
        cursor = 16
        while cursor + 10 <= strings:
            kind, flags, _, slot, tag, name = struct.unpack_from('<BBHHHH', binary, cursor)
            if (kind, flags) != (1, 2) or slot != len(acts):
                break
            name_start = strings + name
            end = binary.find(b'\0', name_start)
            act = binary[name_start:end].decode('ascii')
            if tag != 0x73 or end < 0 or not act.startswith(layout + '_tag_') or not act.endswith('.bclan'):
                raise ValueError(f'Unexpected original transition slot {layout}/{slot}: {act}')
            acts.append(Path(act).stem)
            cursor += 10
        if len(acts) != 10 or len(set(acts)) != len(acts):
            raise ValueError(f'Incomplete original transition table for {layout}')
        slots.append(dict(name=layout, acts=acts))
    return slots


def build_feedback(output: Path = ROOT / 'unity-assets/bootstrap/LovePlusDemo/UI/RenewalFeedback') -> None:
    source = ROOT / 'extracted' / RELATIVE
    layout_root = ROOT / 'resource/ui/layouts' / RELATIVE / 'blyt'
    texture_root = ROOT / 'resource/textures/converted' / RELATIVE / 'timg'
    output.mkdir(parents=True, exist_ok=True)
    layouts = []
    textures = set()
    existing_textures = set()
    for name in LAYOUTS:
        existing_textures.update(parse_tclyt(layout_root / (name + '.tclyt'))['textures'])
    art_root = ROOT / 'unity-assets/bootstrap/LovePlusDemo/UI/RenewalArt'
    animations = sorted((source / 'anim').glob('*.bclan'))
    for name in FEEDBACK_LAYOUTS:
        layout = parse_tclyt(layout_root / (name + '.tclyt'))
        binary = (source / 'blyt' / (name + '.bclyt')).read_bytes()
        bindings = material_bindings(binary, layout['textures'])
        origins = native_pane_origins(binary) if name in NATIVE_ORIGIN_LAYOUTS else None
        for pane in layout['panes']:
            pane['default_texture'] = bindings.get(pane['material'], '')
            if origins is not None:
                pane['origin_x'], pane['origin_y'] = origins[pane['name']]
        layouts.append(dict(name=name, layout=layout))
        textures.update(layout['textures'])
        for path in animations:
            if not path.stem.lower().startswith(name.lower() + '_tag_'):
                continue
            act = parse_bclan(path.read_bytes())
            textures.update(Path(tex).with_suffix('.png').name for tex in act['sections']['pai1']['textures'])
            target = output / (path.name.lower() + '.json')
            target.write_text(json.dumps(act, separators=(',', ':')) + '\n')
            meta = target.with_name(target.name + '.meta')
            if not meta.exists():
                guid = uuid.uuid5(uuid.NAMESPACE_URL, 'loveplus:LovePlusDemo/UI/RenewalFeedback/' + target.name).hex
                meta.write_text(f'fileFormatVersion: 2\nguid: {guid}\nTextScriptImporter:\n'
                                '  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    for name in sorted(textures - existing_textures):
        if (art_root / name).is_file():
            continue
        shutil.copyfile(texture_root / name, output / name)
    (output / 'layouts.json').write_text(json.dumps(dict(
        native_base_positions=True, layouts=layouts, animation_slots=transition_slots(source.parent))) + '\n')


def build_tutorial(output: Path) -> dict:
    """Resolve the native PACK ID, rather than treating it as an extraction ID."""
    archive = OriginalArchive(ROOT)
    native_source = ROOT / archive.resolve(0x169f0001)
    source = native_source.with_suffix('.png')
    data = source.read_bytes()
    if data[:8] != b'\x89PNG\r\n\x1a\n':
        raise ValueError('Tutorial arrow is not a converted PNG')
    width, height = struct.unpack_from('>II', data, 16)
    if (width, height) != (32, 32):
        raise ValueError('Tutorial arrow differs from original 32 x 32 texture')
    output.mkdir(parents=True, exist_ok=True)
    target = output / source.name
    shutil.copyfile(source, target)
    meta = target.with_name(target.name + '.meta')
    if not meta.exists():
        # Explicit 2D shape is required: Unity can infer a cubemap from a small
        # square image when a minimal importer record omits this field.
        guid = uuid.uuid5(uuid.NAMESPACE_URL, 'loveplus:LovePlusDemo/UI/Renewal/' + source.name).hex
        meta.write_text('fileFormatVersion: 2\nguid: ' + guid +
                        '\nTextureImporter:\n  externalObjects: {}\n  textureType: 8\n'
                        '  textureShape: 1\n  spriteMode: 1\n')
    return dict(
        package_resource_id=0x169f0000, texture_resource_id=0x169f0001,
        native_source=str(native_source.relative_to(ROOT)),
        native_sha256=hashlib.sha256(native_source.read_bytes()).hexdigest(),
        source=str(source.relative_to(ROOT)), sha256=hashlib.sha256(data).hexdigest(),
        texture=source.name, resource='LovePlusDemo/UI/Renewal/' + source.stem,
        size=[width, height], pivot=[16, 16], amplitude=4, phase_step=0.7,
        groups=[dict(group=0, screen=1, position=[108, 72], rotation_degrees=-45),
                dict(group=1, screen=1, position=[108, 56], rotation_degrees=-45),
                dict(group=2, screen=0, position=[84, -56], rotation_degrees=-135)],
        motion='Constructor: x=base+4*cos(phase), y=base+4*sin(phase). '
               'Update: x=base+sign*4*cos(phase), y=base+4*cos(phase), '
               'then phase+=0.7; sign=-1 only for group 2. '
               'Native trig uses its original lookup table; hidden groups also advance.',
        native_functions=['005753f0', '005752e0', '005756d0'])


def build(output: Path = ROOT / 'unity-assets/content/LovePlusDemo/UI/Renewal') -> dict:
    output.mkdir(parents=True, exist_ok=True)
    layouts = []
    names = set()
    for name in LAYOUTS:
        layout = parse_tclyt(ROOT / 'resource/ui/layouts' / RELATIVE / 'blyt' / (name + '.tclyt'))
        data = (ROOT / 'extracted' / RELATIVE / 'blyt' / (name + '.bclyt')).read_bytes()
        bindings = material_bindings(data, layout['textures'])
        for pane in layout['panes']:
            pane['default_texture'] = bindings.get(pane['material'], '')
        names.update(layout['textures'])
        layouts.append(dict(name=name, sha256=hashlib.sha256(data).hexdigest(), layout=layout))
    textures = []
    for name in sorted(names):
        source = ROOT / 'resource/textures/converted' / RELATIVE / 'timg' / name
        if not source.is_file():
            raise FileNotFoundError(source)
        shutil.copyfile(source, output / name)
        textures.append(dict(name=name, source=str(source.relative_to(ROOT)),
                             sha256=hashlib.sha256(source.read_bytes()).hexdigest()))
    result = dict(schema='loveplus-renewal-ui-v1', layouts=layouts, textures=textures,
                  tutorial=build_tutorial(output),
                  presentation='Original texture art; compact portrait feedback placement. Full BCLAN effects remain separate.')
    (output / 'layouts.json').write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n')
    return result


if __name__ == '__main__':
    result = build()
    build_feedback()
    print(f"Staged {len(result['layouts'])} layouts and {len(result['textures'])} textures")
