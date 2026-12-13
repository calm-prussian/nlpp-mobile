"""Stage retail store skins, initialized colours and product classifications.

Runs the locked ARM initializer and the original small lookup/classifier blocks.
No game-loop, offers, RNG, wallet or saved inventory are changed.
"""
from pathlib import Path
import argparse
import hashlib
import json
import shutil
import struct
import uuid
import xml.etree.ElementTree as ET

from PIL import Image
from tools.LovePlusFoodMenuUiBuild import NativeSkinOracle, CODE, ORIGINAL, SHOP
from tools.LovePlusNativeMaterialState import CODE_HASH

ROOT = Path(__file__).resolve().parents[1]
PREFIX = 'LovePlusDemo/UI/Shop/'
OUTPUT = Path('unity-assets/bootstrap') / PREFIX
LABELS = Path('extracted/patch/Image/Package_05246/Shop/timg')


def original_catalog(root=ROOT):
    code = (root / CODE).read_bytes()
    oracle = NativeSkinOracle(code)
    # The last two descriptor words are zero in the file, not runtime colours.
    # Execute their real global initializer before calling the style lookup.
    oracle.call(0x750898)
    def skin(shop):
        oracle.machine.mem_write(oracle.TASK, bytes(0xb0))
        oracle.machine.mem_write(oracle.TASK + 0x88, bytes([shop]))
        style = oracle.call(0x4caeb8, oracle.TASK)
        oracle.call(0x35c230, oracle.RESULT, style)
        data = bytes(oracle.machine.mem_read(oracle.RESULT, 20))
        ids = struct.unpack_from('<3I', data)
        index = (ids[0] & 65535) - 1
        assert ids == (0x14f20001 + index, 0x14f20029 + index, 0x14f20051 + index)
        return dict(shop=shop, style=style, textureIndex=index,
                    tileColor=list(data[12:16]), titleColor=list(data[16:20]))
    shops = [skin(i) for i in range(21)]
    fallback = skin(255)
    assert all(skin(i) == dict(fallback, shop=i) for i in range(21, 256))
    from unicorn.arm_const import UC_ARM_REG_R4, UC_ARM_REG_R6, UC_ARM_REG_R8, UC_ARM_REG_R9, UC_ARM_REG_PC
    classifications = []
    for category, count in [(0, 64), (1, 36), (2, 30), (6, 513)]:
        for item in range(count):
            oracle.machine.mem_write(oracle.TASK, struct.pack('<Hh', category, item))
            oracle.machine.mem_write(oracle.RESULT, bytes(4))
            for reg, value in [(UC_ARM_REG_R4, oracle.RESULT), (UC_ARM_REG_R6, oracle.TASK),
                               (UC_ARM_REG_R8, 0), (UC_ARM_REG_R9, 0xffffffff)]:
                oracle.machine.reg_write(reg, value)
            # Exact category dispatch through the last classification write;
            # stop before unrelated inventory/name/price calls at4cb1b8.
            oracle.machine.emu_start(0x4cafd0, 0x4cb1b8, count=2000)
            assert oracle.machine.reg_read(UC_ARM_REG_PC) == 0x4cb1b8
            label = bytes(oracle.machine.mem_read(oracle.RESULT, 1))[0]
            assert 0 <= label < 10
            classifications.append(dict(category=category, item=item, label=label + 1))
    sources = [dict(path=CODE.as_posix(), sha256=CODE_HASH)]
    images = []
    def image(path, name, effective=None):
        data = (root / path).read_bytes()
        with Image.open(root / path) as png:
            width, height = png.size
            bounds = png.convert('RGBA').getchannel('A').getbbox()
        ow, oh = effective or (width, height)
        sources.append(dict(path=path.as_posix(), sha256=hashlib.sha256(data).hexdigest()))
        images.append(dict(name=name, resource=PREFIX + name, width=width, height=height,
                           uv=[0, 1 - oh / height, ow / width, oh / height],
                           alphaBounds=list(bounds), source=path.as_posix(), sha256=hashlib.sha256(data).hexdigest()))
    for index in sorted({s['textureIndex'] for s in shops}):
        name = f'ShopPanel02_{index:02}'
        xml = ORIGINAL / (name + '.texi.xml')
        metadata = (root / xml).read_bytes()
        values = {p.attrib['Name']: p.findtext('Value') for p in ET.fromstring(metadata).findall('./Parameters/Parameter')}
        assert (int(values['ow']), int(values['oh'])) == (240, 144)
        sources.append(dict(path=xml.as_posix(), sha256=hashlib.sha256(metadata).hexdigest()))
        image(ORIGINAL / (name + '.png'), name, (240, 144))
    for name in ['Shop_Pnl4_base', 'Shop_Pnl4_line', 'Shop_Cursor01', 'ShopPanel02_line', 'ShopPanel_Dot']:
        image(SHOP / 'timg' / (name + '.png'), name)
    for i in range(1, 11):
        name = f'Shop_Pnl4_category{i:02}'
        image(LABELS / (name + '.png'), name)
        assert images[-1]['width'] == 72 and images[-1]['height'] == 16
    from tools.LovePlusBclytPreview import parse_bclyt, parse_bclan
    layouts = {}
    for name in ['Pts_ShopPnl4', 'Pts_ShopCsr01', 'Pts_ShopPnl_o02']:
        path = SHOP / 'blyt' / (name + '.bclyt')
        data = (root / path).read_bytes()
        layouts[name] = [dict(name=p['name'], x=p['x'], y=p['y'], width=p['width'], height=p['height'])
                         for p in parse_bclyt(data)['panes'] if p['type'] == 'pic1']
        sources.append(dict(path=path.as_posix(), sha256=hashlib.sha256(data).hexdigest()))
    animations = []
    for i in range(7):
        path = SHOP / 'anim' / f'Pts_ShopPnl4_Tag_Act{i:02}.bclan'
        data = (root / path).read_bytes()
        animations.append(dict(action=i, data=parse_bclan(data)))
        sources.append(dict(path=path.as_posix(), sha256=hashlib.sha256(data).hexdigest()))
    return dict(schema='loveplus-shop-ui-v1', codeSha256=CODE_HASH, shops=shops, fallback=fallback,
                classifications=classifications, images=images, layouts=layouts, animations=animations,
                sources=sources, boundary='Original initialized colours,256 selector lookups and643 product classifications. '
                'line2 is sold/empty, not a store-specific selected frame. No full game loop emulation.')


def meta(name, kind='texture'):
    head = 'fileFormatVersion: 2\nguid: ' + uuid.uuid5(uuid.NAMESPACE_URL, 'loveplus:' + PREFIX + name).hex + '\n'
    if kind == 'folder': return head + 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n'
    if kind == 'text': return head + 'TextScriptImporter:\n  externalObjects: {}\n'
    return head + '''TextureImporter:
  serializedVersion: 12
  mipmaps:
    enableMipMap: 0
  textureSettings:
    filterMode: 1
    wrapU: 1
    wrapV: 1
  textureType: 0
  textureShape: 1
  alphaIsTransparency: 1
  nPOTScale: 0
  maxTextureSize: 2048
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    textureCompression: 0
    overridden: 0
'''


def build(root=ROOT, check=False):
    catalog = original_catalog(root)
    output = root / OUTPUT
    encoded = json.dumps(catalog, ensure_ascii=False, separators=(',', ':')) + '\n'
    if check:
        assert (output / 'catalog.json').read_text() == encoded, 'Shop UI catalog drift'
        for image in catalog['images']:
            path = output / (image['name'] + '.png')
            assert hashlib.sha256(path.read_bytes()).hexdigest() == image['sha256']
            assert path.with_suffix('.png.meta').is_file()
        return catalog
    output.mkdir(parents=True, exist_ok=True)
    for image in catalog['images']:
        path = output / (image['name'] + '.png')
        shutil.copyfile(root / image['source'], path)
        if not path.with_suffix('.png.meta').exists(): path.with_suffix('.png.meta').write_text(meta(path.name))
    (output / 'catalog.json').write_text(encoded)
    for path, kind in [(output, 'folder'), (output / 'catalog.json', 'text')]:
        sidecar = path.with_suffix(path.suffix + '.meta')
        if not sidecar.exists(): sidecar.write_text(meta(path.name, kind))
    return catalog


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    result = build(check=parser.parse_args().check)
    print(f"Shop UI: {len(result['shops'])} stores / {len(result['images'])} PNGs / {len(result['classifications'])} classifications")
