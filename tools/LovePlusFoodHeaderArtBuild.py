"""Stage approved food/shop header redraws without changing retail category rules."""
from pathlib import Path
import argparse
import hashlib
import json
import shutil
import uuid

ROOT = Path(__file__).resolve().parents[1]
PREFIX = 'LovePlusDemo/UI/FoodHeaderArt/'
OUTPUT = Path('unity-assets/bootstrap') / PREFIX
REDRAW_SOURCES = Path('unity-assets/redraw-sources/food-header-20261115-complete')
MANIFEST = Path('docs/learning/food-header-redraw-complete-20261115.json')


def meta(name, folder=False, text=False):
    guid = uuid.uuid5(uuid.NAMESPACE_URL, 'loveplus:' + PREFIX + name).hex
    head = f'fileFormatVersion: 2\nguid: {guid}\n'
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
  maxTextureSize: 4096
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 4096
    textureCompression: 0
    overridden: 0
'''


def build(root=ROOT, check=False):
    manifest = json.loads((root / MANIFEST).read_text())
    assets, mapping = manifest['assets'], manifest['mapping']
    if len(assets) != 47 or len({a['id'] for a in assets}) != 47 or sorted(m['resourceIndex'] for m in mapping) != list(range(40)):
        raise ValueError('Approved header set must cover all 40 original identities')
    rows = []
    for a in assets:
        source = root / REDRAW_SOURCES / Path(a['path']).name
        if not source.is_file():
            source = root / a['path']
        if hashlib.sha256(source.read_bytes()).hexdigest() != a['sha256']:
            raise ValueError('Approved redraw bytes changed: ' + a['id'])
        rows.append(dict(id=a['id'], resource=PREFIX + a['id'], width=a['size'][0], height=a['size'][1],
                         uv=a['uv'], sha256=a['sha256']))
    catalog = dict(schema='loveplus-food-header-art-v1', assets=rows,
                   mapping=[dict(index=m['resourceIndex'], panel=m['background'], title=m['title']) for m in mapping])
    encoded = json.dumps(catalog, ensure_ascii=False, separators=(',', ':')) + '\n'
    output = root / OUTPUT
    if check:
        if (output / 'catalog.json').read_text() != encoded:
            raise ValueError('Approved header catalog drift')
        for a in assets:
            p = output / (a['id'] + '.png')
            if hashlib.sha256(p.read_bytes()).hexdigest() != a['sha256'] or not p.with_suffix('.png.meta').is_file():
                raise ValueError('Missing/changed approved header import: ' + a['id'])
        return catalog
    output.mkdir(parents=True, exist_ok=True)
    for a in assets:
        p = output / (a['id'] + '.png')
        source = root / REDRAW_SOURCES / Path(a['path']).name
        if not source.is_file():
            source = root / a['path']
        shutil.copyfile(source, p)
        sidecar = p.with_suffix('.png.meta')
        if not sidecar.exists(): sidecar.write_text(meta(p.name))
    path = output / 'catalog.json'; path.write_text(encoded)
    for p, options in [(path, dict(text=True)), (output, dict(folder=True))]:
        sidecar = p.with_suffix(p.suffix + '.meta')
        if not sidecar.exists(): sidecar.write_text(meta(p.name, **options))
    return catalog


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    result = build(check=args.check)
    print(f"Food header art: {len(result['assets'])} PNGs / {len(result['mapping'])} original identities; checked={args.check}")
