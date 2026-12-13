"""Stage the small retail ScdKareshi preparation icon/motion resource group.

The eighteen action-icon IDs come from the locked ARM table, not action names.
Daily already owns icons01..03. Keep those identities and import only missing
icons plus the four recommendation hearts. Allocation hearts are drawn by the
UI; their original BCLAN data is retained without copying their PNG frames.
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
import shutil
import struct
import uuid

from tools.LovePlusBclytPreview import parse_animation, parse_bclyt
from tools.LovePlusNativeMaterialState import CODE_HASH

ROOT = Path(__file__).resolve().parents[1]
PREFIX = 'LovePlusDemo/UI/DatePreparation/'
RESOURCE = PREFIX + 'catalog'
DIRECTORY = Path('unity-assets/bootstrap') / PREFIX
ORIGINAL = Path('extracted/partition0/romfs/Image/Package_05244/ScdKareshi')
AXES = ('Mv', 'Kw', 'Sn', 'Cm')
ICON_TABLE_ADDRESS = 0x7be1e4
ICON_COUNT = 18
EXTERNAL_RESOURCES = tuple(f'LovePlusDemo/UI/Daily/Scd_Kareshi_Acticon{i:02}' for i in range(1, 4))


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def png_size(data: bytes) -> tuple[int, int]:
    if len(data) < 24 or data[:8] != b'\x89PNG\r\n\x1a\n':
        raise ValueError('Preparation art must be an existing decoded PNG')
    return struct.unpack_from('>II', data, 16)


def original_catalog(root: Path = ROOT) -> dict:
    """Produce deterministic data without changing source/import files."""
    code = (root / 'extracted/partition0/exefs/code.bin').read_bytes()
    if digest(code) != CODE_HASH:
        raise ValueError('Date preparation icons require the locked retail code.bin')
    table = code[ICON_TABLE_ADDRESS - 0x100000:ICON_TABLE_ADDRESS - 0x100000 + ICON_COUNT * 4]
    icon_indices = struct.unpack('<18i', table)
    if len(set(icon_indices)) != ICON_COUNT or any(not 1 <= i <= 27 for i in icon_indices):
        raise ValueError('Unexpected original preparation icon selector table')
    sources = []

    def source(relative: Path) -> bytes:
        data = (root / relative).read_bytes()
        sources.append(dict(path=relative.as_posix(), sha256=digest(data)))
        return data

    def image(name: str, resource: str, **fields) -> dict:
        data = source(ORIGINAL / 'timg' / (name + '.png'))
        source(ORIGINAL / 'timg' / (name + '.bclim'))
        width, height = png_size(data)
        return dict(name=name, resource=resource, width=width, height=height,
                    sha256=digest(data), **fields)

    icons = []
    for index in icon_indices:
        name = f'Scd_Kareshi_Acticon{index:02}'
        reused = index <= 3
        resource = f'LovePlusDemo/UI/Daily/{name}' if reused else PREFIX + name
        record = image(name, resource, index=index, reused=reused)
        if reused:
            existing = root / 'unity-assets/content' / (resource + '.png')
            if digest(existing.read_bytes()) != record['sha256']:
                raise ValueError(f'Existing Daily preparation icon differs from original: {index}')
        icons.append(record)
    recommendations = [image(f'Scd_Kareshi_Heart_{axis}_S', PREFIX + f'Scd_Kareshi_Heart_{axis}_S',
                             axis=i, suffix=axis, action=i) for i, axis in enumerate(AXES)]
    animations = []

    def motion(name: str, kind: str, action: int, axis: int = -1) -> None:
        binary = source(ORIGINAL / 'anim' / (name + '.bclan'))
        animation = parse_animation(binary)
        pai, pat = animation['sections']['pai1'], animation['sections']['pat1']
        animations.append(dict(name=name, kind=kind, axis=axis, action=action,
                               frameCount=pai['frame_size'], loop=pai['loop'],
                               originalStartFrame=pat['start_frame'], originalEndFrame=pat['end_frame'],
                               textures=pai['textures'], entries=pai['entries'], sha256=digest(binary)))

    for action in range(4):
        motion(f'Pts_Kareshi_Heart_S_Tag_Act{action:02}', 'recommendation', action, action)
    for axis, suffix in enumerate(AXES):
        for action in range(5):
            motion(f'Pts_Status_Heart_{suffix}_Tag_Act{action:02}', 'allocation', action, axis)
    for action in range(2):
        motion(f'Pts_Kareshi_Help_Btn_Tag_Act{action:02}', 'detailButton', action)
    layouts = []
    for name in ('Pts_Kareshi_Acticon', 'Pts_Kareshi_Heart_S', 'Pts_Kareshi_HelpWin02',
                 *(f'Pts_Status_Heart_{axis}' for axis in AXES)):
        binary = source(ORIGINAL / 'blyt' / (name + '.bclyt'))
        layout = parse_bclyt(binary)
        layouts.append(dict(name=name, canvas=layout['canvas'], panes=layout['panes'], sha256=digest(binary)))
    return dict(schema='loveplus-date-preparation-ui-v1', codeSha256=CODE_HASH,
                nativeIconTableAddress=ICON_TABLE_ADDRESS, nativeIconTableSha256=digest(table),
                planIcons=icons, recommendedHearts=recommendations, externalResources=list(EXTERNAL_RESOURCES),
                allocationArtworkExcluded=True, animations=animations, layouts=layouts, sources=sources)


def meta_text(name: str, importer: str) -> str:
    guid = uuid.uuid5(uuid.NAMESPACE_URL, 'loveplus:' + PREFIX + name).hex
    header = f'fileFormatVersion: 2\nguid: {guid}\n'
    if importer == 'folder':
        return header + 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n'
    if importer == 'text':
        return header + 'TextScriptImporter:\n  externalObjects: {}\n  userData: \n'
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


def build(root: Path = ROOT) -> dict:
    catalog = original_catalog(root)  # Complete preflight before writing imports.
    output = root / DIRECTORY
    output.mkdir(parents=True, exist_ok=True)
    records = [row for row in catalog['planIcons'] if not row['reused']] + catalog['recommendedHearts']
    for row in records:
        target = output / (row['name'] + '.png')
        shutil.copyfile(root / ORIGINAL / 'timg' / target.name, target)
        meta = target.with_suffix('.png.meta')
        if not meta.exists():
            meta.write_text(meta_text(target.name, 'texture'))
    catalog_path = output / 'catalog.json'
    catalog_path.write_text(json.dumps(catalog, ensure_ascii=False, separators=(',', ':')) + '\n')
    for path, importer in ((output, 'folder'), (catalog_path, 'text')):
        meta = path.with_suffix(path.suffix + '.meta')
        if not meta.exists():
            meta.write_text(meta_text(path.name, importer))
    return catalog


if __name__ == '__main__':
    result = build()
    print(json.dumps(dict(resource=RESOURCE, planIcons=len(result['planIcons']),
                          reusedIcons=sum(row['reused'] for row in result['planIcons']),
                          stagedPngs=sum(not row['reused'] for row in result['planIcons']) + len(result['recommendedHearts']),
                          animations=len(result['animations'])), ensure_ascii=False))
