"""Stage the retail meal-ordering title and food-detail art using actual ShopSequence skin rules.

35f504 classifies the signed16 restaurant category. Food mode1's4caeb8
selects the original7d9483 style byte;35c230 copies the89db44 resource triple.
The UI host may redraw its windows, but must keep this native title choice.
Requires tools/requirements-native-audit.txt and requirements-gallery-assets.txt.
This tool only writes bootstrap imports; it never edits extracted resources.
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
from pathlib import Path
import shutil
import struct
import uuid
import xml.etree.ElementTree as ET

from tools.LovePlusNativeMaterialState import CODE_HASH
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
PREFIX = 'LovePlusDemo/UI/FoodMenu/'
DIRECTORY = Path('unity-assets/bootstrap') / PREFIX
RESOURCE = PREFIX + 'catalog'
ORIGINAL = Path('extracted/partition0/romfs/Image/Package_05352')
SHOP = Path('extracted/partition0/romfs/Image/Package_05248/Shop')
CODE = Path('extracted/partition0/exefs/code.bin')
CATEGORY_TABLE = 0x7dfb7c
STYLE_TABLE = 0x7d9483
RESOURCE_TABLE = 0x89db44


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


class NativeSkinOracle:
    """Run three small original functions without service substitutions.

    A fresh food task's observed mode1/category and constructor-zero descriptor
    byte are explicit inputs. No full ShopSequence UI or game loop is emulated.
    """
    TASK = 0xb10000
    RESULT = 0xb11000
    STOP = 0xf00000

    def __init__(self, code: bytes):
        from unicorn import Uc, UC_ARCH_ARM, UC_MODE_ARM
        from unicorn.arm_const import UC_ARM_REG_C1_C0_2, UC_ARM_REG_FPEXC
        if digest(code) != CODE_HASH:
            raise ValueError('Food menu UI requires the locked retail code.bin')
        self.machine = Uc(UC_ARCH_ARM, UC_MODE_ARM)
        self.machine.mem_map(0x100000, 0xf00000)
        self.machine.mem_write(0x100000, code)
        self.machine.reg_write(UC_ARM_REG_C1_C0_2, 0xf00000)
        self.machine.reg_write(UC_ARM_REG_FPEXC, 0x40000000)

    def call(self, address: int, *arguments: int) -> int:
        from unicorn.arm_const import (UC_ARM_REG_R0, UC_ARM_REG_R1,
            UC_ARM_REG_R2, UC_ARM_REG_R3, UC_ARM_REG_SP, UC_ARM_REG_LR,
            UC_ARM_REG_PC)
        for register, value in zip((UC_ARM_REG_R0, UC_ARM_REG_R1,
                                   UC_ARM_REG_R2, UC_ARM_REG_R3), arguments):
            self.machine.reg_write(register, value & 0xffffffff)
        self.machine.reg_write(UC_ARM_REG_SP, 0xe00000)
        self.machine.reg_write(UC_ARM_REG_LR, self.STOP)
        self.machine.emu_start(address, self.STOP, count=2000)
        if self.machine.reg_read(UC_ARM_REG_PC) != self.STOP:
            raise ValueError(f'Original food UI function {address:x} did not return')
        return self.machine.reg_read(UC_ARM_REG_R0)

    def skin(self, category: int) -> dict:
        self.machine.mem_write(self.TASK, bytes(0xb0))
        self.machine.mem_write(self.TASK + 0x64, struct.pack('<I', 1))
        self.machine.mem_write(self.TASK + 0x68, struct.pack('<h', category))
        kind = self.call(0x35f504, category)
        style = self.call(0x4caeb8, self.TASK)
        self.call(0x35c230, self.RESULT, style)
        resource_ids = struct.unpack('<5I', self.machine.mem_read(self.RESULT, 20))
        texture_index = (resource_ids[0] & 65535) - 1
        if resource_ids[:3] != (0x14f20001 + texture_index,
                                0x14f20029 + texture_index,
                                0x14f20051 + texture_index):
            raise ValueError('Original ShopPanel texture triple no longer matches')
        return dict(category=category, restaurantKind=kind, style=style,
                    textureIndex=texture_index, resourceIds=list(resource_ids[:3]))


def original_catalog(root: Path = ROOT) -> dict:
    code = (root / CODE).read_bytes()
    oracle = NativeSkinOracle(code)
    # Exhaust the complete signed16 domain. This proves the finite mapping and
    # the fallback's boundary instead of inferring it from restaurant names.
    recognized = {}
    for category in range(-32768, 32768):
        kind = oracle.call(0x35f504, category)
        if kind < 20:
            recognized[category] = kind
        elif kind != 0xffffffff:
            raise ValueError('Unexpected original restaurant-kind sentinel')
    table = struct.unpack_from('<248h', code, CATEGORY_TABLE - 0x100000)
    declared = {table[i] for i in range(0, len(table), 4)}
    if len(recognized) != 62 or set(recognized) != declared:
        raise ValueError('Original restaurant classifier and62-row category table differ')
    rows = [oracle.skin(category) for category in sorted(recognized)]
    fallback = oracle.skin(-1)
    if fallback['restaurantKind'] != 0xffffffff or fallback['style'] != 0 or fallback['textureIndex'] != 1:
        raise ValueError('Original food-task descriptor-zero fallback changed')
    for category in (-32768, 0, 1, 100, 500, 32767):
        if oracle.skin(category)['textureIndex'] != fallback['textureIndex']:
            raise ValueError('Original invalid-category fallback differs')
    sources = [dict(path=CODE.as_posix(), sha256=digest(code))]
    skins = []
    for index in sorted({row['textureIndex'] for row in rows} | {fallback['textureIndex']}):
        def image(prefix: str) -> dict:
            name = f'{prefix}{index:02}'
            png = ORIGINAL / (name + '.png')
            xml = ORIGINAL / (name + '.texi.xml')
            data, metadata = (root / png).read_bytes(), (root / xml).read_bytes()
            if data[:8] != b'\x89PNG\r\n\x1a\n':
                raise ValueError('Food title must use an already-decoded original PNG')
            width, height = struct.unpack_from('>II', data, 16)
            values = {p.attrib['Name']: p.findtext('Value')
                      for p in ET.fromstring(metadata).findall('./Parameters/Parameter')}
            content_width, content_height = int(values['ow']), int(values['oh'])
            if (width, height) != (int(values['w']), int(values['h'])) or not (
                0 < content_width <= width and 0 < content_height <= height):
                raise ValueError('Food title PNG and original TEXI canvas differ')
            sources.extend(dict(path=p.as_posix(), sha256=digest(b))
                           for p, b in ((png, data), (xml, metadata)))
            return dict(name=name, resource=PREFIX + name, width=width, height=height,
                        contentWidth=content_width, contentHeight=content_height,
                        uv=[0, 1 - content_height / height, content_width / width, content_height / height],
                        alphaBounds=list(Image.open(io.BytesIO(data)).convert('RGBA').getchannel('A').getbbox()),
                        sha256=digest(data))
        skins.append(dict(textureIndex=index, title=image('Shop_TitTxt'), panel=image('Shop_TitPnl'),
                          detail=image('ShopPanel02_')))
    shared = []
    for name, width, height in [('ShopPanel02_line', 240, 144), ('ShopPanel_Dot', 176, 16)]:
        png = SHOP / 'timg' / (name + '.png')
        data = (root / png).read_bytes()
        actual_width, actual_height = struct.unpack_from('>II', data, 16)
        if (actual_width, actual_height) != (width, height):
            raise ValueError('Original food detail overlay canvas differs: ' + name)
        sources.append(dict(path=png.as_posix(), sha256=digest(data)))
        shared.append(dict(name=name, resource=PREFIX + name, width=width, height=height,
                           contentWidth=width, contentHeight=height, uv=[0, 0, 1, 1],
                           alphaBounds=list(Image.open(io.BytesIO(data)).convert('RGBA').getchannel('A').getbbox()), sha256=digest(data)))
    layout = SHOP / 'blyt/Pts_ShopPnl_o02.bclyt'
    from tools.LovePlusBclytPreview import parse_bclyt
    panes = {p['name']: p for p in parse_bclyt((root / layout).read_bytes())['panes']}
    expected = {'Pic_Panel02_base': (0, 0, 240, 144), 'Pic_Panel02_line': (0, 0, 240, 144),
                'Pic_Dot': (0, -28, 176, 16), 'Tex_Data00': (0, 47, 210, 14),
                'Tex_Data01': (0, 1, 168, 42)}
    for name, bounds in expected.items():
        if tuple(panes[name][k] for k in ('x', 'y', 'width', 'height')) != bounds:
            raise ValueError('Original food detail layout differs: ' + name)
    sources.append(dict(path=layout.as_posix(), sha256=digest((root / layout).read_bytes())))
    return dict(schema='loveplus-food-menu-ui-v1', codeSha256=CODE_HASH,
                functions=[0x35f504, 0x4caeb8, 0x35c230], categoryTable=CATEGORY_TABLE,
                styleTable=STYLE_TABLE, resourceTable=RESOURCE_TABLE,
                signedCategoryCases=65536, categories=rows, fallback=fallback,
                skins=skins, shared=shared, sources=sources,
                boundary='Explicit food mode1/category/descriptor0 inputs; original classification/style/resource '
                    'functions execute without substitutions. No full graphical UI or natural qualification claim.')


def meta_text(name: str, importer: str) -> str:
    guid = uuid.uuid5(uuid.NAMESPACE_URL, 'loveplus:' + PREFIX + name).hex
    header = f'fileFormatVersion: 2\nguid: {guid}\n'
    if importer == 'folder':
        return header + 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n'
    if importer == 'text':
        return header + 'TextScriptImporter:\n  externalObjects: {}\n  userData:\n'
    return header + '''TextureImporter:
  serializedVersion: 12
  mipmaps:
    enableMipMap: 0
  isReadable: 0
  textureSettings:
    filterMode: 1
    wrapU: 1
    wrapV: 1
  textureType: 8
  textureShape: 1
  spriteMode: 1
  spriteMeshType: 0
  spritePixelsToUnits: 100
  alphaIsTransparency: 1
  maxTextureSize: 2048
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    textureCompression: 0
    overridden: 0
'''


def build(root: Path = ROOT, check: bool = False) -> dict:
    catalog = original_catalog(root)  # Validate all original inputs before writes.
    output = root / DIRECTORY
    encoded = json.dumps(catalog, ensure_ascii=False, separators=(',', ':')) + '\n'
    records = [image for skin in catalog['skins'] for image in (skin['title'], skin['panel'], skin['detail'])] + catalog['shared']
    if check:
        if (output / 'catalog.json').read_text() != encoded:
            raise ValueError('Food menu UI catalog drifted from its original inputs')
        for row in records:
            target = output / (row['name'] + '.png')
            if digest(target.read_bytes()) != row['sha256'] or not target.with_suffix('.png.meta').is_file():
                raise ValueError('Food menu UI import missing or changed: ' + row['name'])
        return catalog
    output.mkdir(parents=True, exist_ok=True)
    for row in records:
        target = output / (row['name'] + '.png')
        source = ORIGINAL / target.name if (root / ORIGINAL / target.name).is_file() else SHOP / 'timg' / target.name
        shutil.copyfile(root / source, target)
        meta = target.with_suffix('.png.meta')
        if not meta.exists():
            meta.write_text(meta_text(target.name, 'texture'))
    path = output / 'catalog.json'
    path.write_text(encoded)
    for p, importer in ((output, 'folder'), (path, 'text')):
        meta = p.with_suffix(p.suffix + '.meta')
        if not meta.exists():
            meta.write_text(meta_text(p.name, importer))
    return catalog


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Read-only resource drift check')
    parser.add_argument('--root', type=Path, default=ROOT)
    args = parser.parse_args()
    result = build(args.root.resolve(), check=args.check)
    print(json.dumps(dict(resource=RESOURCE, categories=len(result['categories']),
                          skins=len(result['skins']), stagedPngs=len(result['skins']) * 3 + len(result['shared']),
                          signedCategoryCases=result['signedCategoryCases'], checked=args.check)))
