#!/usr/bin/env python3
"""Stage original mail layouts/textures, retaining binary material bindings.

TCLYT material names are not texture names: Pts_MailBtn00's material named
mail_icon_shinki actually binds mail_icon_jyusin. Never guess using prefixes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import struct
import sys
from pathlib import Path

from LovePlusUiAnimationBuild import parse_tclyt

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from tools.LovePlusMailUiStyle import extract_styles
from tools.LovePlusNativePhysics import PhysicsOracle
RELATIVE = Path('partition0/romfs/Image/Package_05197/Mail')


def sections(data: bytes) -> dict[str, tuple[int, int]]:
    if data[:4] != b'CLYT' or data[4:6] != b'\xff\xfe':
        raise ValueError('Expected little-endian CLYT')
    offset = struct.unpack_from('<H', data, 6)[0]
    result = {}
    while offset < len(data):
        name = data[offset:offset + 4].decode('ascii')
        size = struct.unpack_from('<I', data, offset + 4)[0]
        if size < 8 or offset + size > len(data):
            raise ValueError(f'Invalid {name} section at {offset:x}')
        result[name] = (offset, size)
        offset += size
    return result


def material_bindings(data: bytes, textures: list[str]) -> dict[str, str]:
    blocks = sections(data)
    if 'mat1' not in blocks:
        return {}
    base, size = blocks['mat1']
    count = struct.unpack_from('<H', data, base + 8)[0]
    result = {}
    for index in range(count):
        offset = base + struct.unpack_from('<I', data, base + 12 + index * 4)[0]
        if not base <= offset < base + size - 52:
            raise ValueError('Material outside mat1')
        name = data[offset:offset + 20].split(b'\0')[0].decode('ascii')
        flags = struct.unpack_from('<I', data, offset + 48)[0]
        if flags & 3:
            texture_index = struct.unpack_from('<H', data, offset + 52)[0]
            if texture_index >= len(textures):
                raise ValueError(f'Invalid texture index for {name}')
            result[name] = textures[texture_index]
    return result


def load_layout(name: str) -> dict:
    layout = parse_tclyt(ROOT / 'resource/ui/layouts' / RELATIVE / 'blyt' / f'{name}.tclyt')
    binary = ROOT / 'extracted' / RELATIVE / 'blyt' / f'{name}.bclyt'
    data = binary.read_bytes()
    bindings = material_bindings(data, layout['textures'])
    for pane in layout['panes']:
        # Clear approximate matches produced by the generic legacy exporter.
        pane['default_texture'] = bindings.get(pane['material'], '')
    return {'name': name, 'sha256': hashlib.sha256(data).hexdigest(), 'layout': layout}


def send_footer_texture(oracle: PhysicsOracle) -> str:
    # 271c88 calls 2f57e0(slot=1, variant=2). The Common02 constructor
    # installs this slot's table from the literal at 2f63e8; each row has
    # three pane names followed by six runtime texture names.
    table = oracle.read(0x2f63e8, 'I')[0]
    pointer = oracle.read(table + (3 + 2) * 4, 'I')[0]
    return bytes(oracle.uc.mem_read(pointer, 64)).split(b'\0')[0].decode('ascii')


def build(output: Path) -> dict:
    layouts = [load_layout(path.stem) for path in sorted(
        (ROOT / 'resource/ui/layouts' / RELATIVE / 'blyt').glob('*.tclyt'))]
    if not layouts:
        raise ValueError('Original mail layouts are unavailable')
    # Runtime bindings (mail_obi/body styles/emoji/toolbar states) are not all
    # referenced by the default BCLYT material table. Preserve the package set.
    textures = sorted({name for item in layouts for name in item['layout']['textures']} |
                      {path.name for path in (ROOT / 'resource/textures/converted' /
                                             RELATIVE / 'timg').glob('*.png')})
    output.mkdir(parents=True, exist_ok=True)
    texture_records = []
    for name in textures:
        patched = ROOT / 'extracted/patch/Image/Package_05195/Mail/timg' / name
        original = ROOT / 'resource/textures/converted' / RELATIVE / 'timg' / name
        source = patched if patched.exists() else original
        if not source.exists():
            raise FileNotFoundError(source)
        shutil.copyfile(source, output / name)
        texture_records.append({'name': name, 'source': str(source.relative_to(ROOT)),
                                'sha256': hashlib.sha256(source.read_bytes()).hexdigest()})
    oracle = PhysicsOracle()
    send_footer = send_footer_texture(oracle)
    for name in (send_footer + '.png', send_footer + 'ON.png'):
        patched = ROOT / 'extracted/patch/Image/Package_04172/Common02Icon/timg' / name
        original = ROOT / 'resource/textures/converted/partition0/romfs/Image/Package_04174/Common02Icon/timg' / name
        source = patched if patched.exists() else original
        shutil.copyfile(source, output / name)
        texture_records.append({'name': name, 'source': str(source.relative_to(ROOT)),
                                'sha256': hashlib.sha256(source.read_bytes()).hexdigest()})
    catalog = {'schema': 'loveplus-mail-ui-v1', 'layouts': layouts, 'textures': texture_records,
               'sendFooterTexture': send_footer,
               'style_function': '0x002abd94', 'styles': extract_styles(),
               'sortGapFactor': oracle.read(0x26fa3c, 'f')[0],
               'undatedLabel': bytes(oracle.uc.mem_read(0x6d0f40, 32)).split(b'\0')[0].decode('utf-8')}
    (output / 'layouts.json').write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + '\n')
    return catalog


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path,
                        default=ROOT / 'unity-assets/content/LovePlusDemo/UI/Mail')
    args = parser.parse_args()
    catalog = build(args.output)
    from LovePlusMailWebUiBuild import build as build_web
    build_web()
    print(f"Staged {len(catalog['layouts'])} layouts, {len(catalog['textures'])} textures")
