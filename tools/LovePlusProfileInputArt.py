"""Stage the supplied school stationery as built-in profile art; preserve source bytes."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import struct
import uuid

ROOT = Path(__file__).resolve().parents[1]
PREFIX = 'LovePlusDemo/UI/ProfileInput/'
OUTPUT = Path('unity-assets/bootstrap') / PREFIX
ASSETS = {
    'desk': ('profile_input_bg__sprite.png', (1000, 1334)),
    'paper': ('profile_input_paper_bg__sprite.png', (746, 1023)),
    'pen': ('obj_profile_pen__sprite.png', (504, 120)),
    'eraser': ('obj_profile_eraser__sprite.png', (252, 172)),
    'highlighters': ('obj_profile_colorpen__sprite.png', (633, 281)),
    'title': ('headline_tennyu_todoke__sprite.png', (104, 34)),
}


def meta(name, folder=False, text=False):
    head = 'fileFormatVersion: 2\nguid: ' + uuid.uuid5(uuid.NAMESPACE_URL, 'loveplus:' + PREFIX + name).hex + '\n'
    if folder:
        return head + 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n'
    if text:
        return head + 'TextScriptImporter:\n  externalObjects: {}\n'
    return head + '''TextureImporter:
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
  nPOTScale: 0
  maxTextureSize: 2048
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    textureCompression: 0
    overridden: 0
'''


def build(source=None, root=ROOT, check=False):
    output = root / OUTPUT
    if not check and source is None:
        raise ValueError('Provide --source with the supplied profile_input_page directory')
    rows = []
    # Validate the complete input before staging anything.
    for name, (filename, size) in ASSETS.items():
        path = output / (name + '.png') if check else source / filename
        data = path.read_bytes()
        if data[:8] != b'\x89PNG\r\n\x1a\n' or struct.unpack('>II', data[16:24]) != size:
            raise ValueError('Unexpected profile art dimensions: ' + str(path))
        rows.append(dict(id=name, source=filename, width=size[0], height=size[1],
                         sha256=hashlib.sha256(data).hexdigest()))
    catalog = dict(schema='loveplus-profile-input-art-v1', assets=rows,
                   note='Supplied source bytes. Only the emblem region of paper is sampled; form geometry and labels are live UI.')
    encoded = json.dumps(catalog, ensure_ascii=False, indent=2) + '\n'
    if check:
        if (output / 'catalog.json').read_text() != encoded:
            raise ValueError('Profile art catalog drift')
        for path in [output, output / 'catalog.json', *(output / (name + '.png') for name in ASSETS)]:
            if not Path(str(path) + '.meta').is_file():
                raise ValueError('Missing profile import meta: ' + str(path))
        return catalog
    output.mkdir(parents=True, exist_ok=True)
    for name, (filename, _) in ASSETS.items():
        shutil.copyfile(source / filename, output / (name + '.png'))
    (output / 'catalog.json').write_text(encoded)
    for path in [output, output / 'catalog.json', *(output / (name + '.png') for name in ASSETS)]:
        sidecar = Path(str(path) + '.meta')
        if not sidecar.exists():
            sidecar.write_text(meta(path.name, folder=path == output, text=path.suffix == '.json'))
    return catalog


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    print('Profile art:', len(build(args.source, check=args.check)['assets']), 'assets')
