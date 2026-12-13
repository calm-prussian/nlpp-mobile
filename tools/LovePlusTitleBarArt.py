"""Stage the approved title-bar artwork in its original canvas; title text stays live."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import struct
import subprocess
import tempfile
import uuid

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'unity-assets/bootstrap/LovePlusDemo/UI/TitleBarRedraw'
SOURCE = ROOT / 'unity-assets/redraw-sources/title-bar/approved-sheet.png'
APPROVED_SHA = '1a54a052f82badf1e54708ca44566d564a2ca76955c0e0903dec3f3c9b1c221d'
ORIGINAL_SHA = '6218eac238629606ecaff6f48023ba55c536e1ce258c934c1e5b1d293e11df78'
NAME = 'Com_M_Sel_Plate_V_Base'
SIZE = (2016, 312)
CHROME = '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome'


def digest(data):
    return hashlib.sha256(data).hexdigest()


def meta(name, folder=False, text=False):
    value = 'fileFormatVersion: 2\nguid: ' + uuid.uuid5(uuid.NAMESPACE_URL, 'loveplus:title-bar-art/' + name).hex + '\n'
    if folder:
        return value + 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n'
    if text:
        return value + 'TextScriptImporter:\n  externalObjects: {}\n'
    return value + '''TextureImporter:
  serializedVersion: 12
  mipmaps:
    enableMipMap: 0
  isReadable: 0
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


def svg(source):
    # The approved sheet's upper bar is blank. Keep its decoration, exclude all
    # captions and the sample title, and restore the native 252x39 alpha canvas.
    embedded = base64.b64encode(source).decode('ascii')
    sx, sy = 240 / 1498, 27 / 153
    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="2016" height="312" viewBox="0 0 252 39">
<defs><clipPath id="face"><rect x="6" width="240" height="27"/></clipPath>
<linearGradient id="shadow" x1="0" y1="27" x2="0" y2="35" gradientUnits="userSpaceOnUse">
<stop stop-opacity=".2"/><stop offset=".5" stop-opacity=".2"/>
<stop offset=".75" stop-opacity=".133333"/><stop offset="1" stop-opacity="0"/>
</linearGradient></defs>
<path d="M4 26H248V29L244 35H8L4 29Z" fill="url(#shadow)"/>
<g clip-path="url(#face)"><image x="{6 - 138 * sx}" y="{-209 * sy}"
width="{1774 * sx}" height="{887 * sy}" preserveAspectRatio="none"
href="data:image/png;base64,{embedded}"/></g></svg>'''


def check():
    path = OUTPUT / (NAME + '.png')
    raw = path.read_bytes()
    catalog = json.loads((OUTPUT / 'catalog.json').read_text())
    original = ROOT / 'unity-assets/content/LovePlusDemo/UI/Gallery' / (NAME + '.png')
    if (raw[:8] != b'\x89PNG\r\n\x1a\n' or struct.unpack('>II', raw[16:24]) != SIZE or
            catalog.get('schema') != 'loveplus-title-bar-art-v1' or
            catalog.get('approvedSheetSha256') != APPROVED_SHA or
            catalog.get('sourceSha256') != ORIGINAL_SHA or
            catalog.get('sha256') != digest(raw) or catalog.get('width') != SIZE[0] or
            catalog.get('height') != SIZE[1] or catalog.get('id') != NAME):
        raise ValueError('Title bar art bytes, identity or canvas differ')
    if digest(original.read_bytes()) != ORIGINAL_SHA:
        raise ValueError('Original title bar source differs')
    for item in (OUTPUT, OUTPUT / 'catalog.json', path):
        if not Path(str(item) + '.meta').is_file():
            raise ValueError('Missing title bar meta: ' + str(item))
    return catalog


def build(source, chrome):
    raw = source.read_bytes()
    if digest(raw) != APPROVED_SHA:
        raise ValueError('Expected the approved, unchanged imagegen review sheet')
    original = ROOT / 'unity-assets/content/LovePlusDemo/UI/Gallery' / (NAME + '.png')
    if digest(original.read_bytes()) != ORIGINAL_SHA:
        raise ValueError('Original title bar source differs')
    work = ROOT / 'build/title-bar-art-20261117'
    work.mkdir(parents=True, exist_ok=True)
    vector = work / (NAME + '.svg')
    vector.write_text(svg(raw))
    page = work / 'render.html'
    page.write_text('<style>html,body{margin:0;width:2016px;height:312px;overflow:hidden;background:transparent}</style>' + svg(raw))
    rendered = work / (NAME + '.png')
    with tempfile.TemporaryDirectory(prefix='chrome-', dir=work) as profile:
        subprocess.run([str(chrome), '--headless', '--no-first-run', '--disable-background-networking',
                        '--disable-extensions', '--hide-scrollbars', '--force-device-scale-factor=1',
                        '--default-background-color=00000000', '--virtual-time-budget=1000',
                        '--user-data-dir=' + profile, '--window-size=2016,312',
                        '--screenshot=' + str(rendered), page.as_uri()], check=True, capture_output=True)
    png = rendered.read_bytes()
    if struct.unpack('>II', png[16:24]) != SIZE:
        raise ValueError('Renderer changed title bar dimensions')
    OUTPUT.mkdir(parents=True, exist_ok=True)
    (OUTPUT / (NAME + '.png')).write_bytes(png)
    catalog = dict(schema='loveplus-title-bar-art-v1', id=NAME, width=SIZE[0], height=SIZE[1],
                   sha256=digest(png), sourceSha256=ORIGINAL_SHA, approvedSheetSha256=APPROVED_SHA,
                   note='Approved imagegen decoration; original white-face geometry and shadow alpha range. No title pixels.')
    (OUTPUT / 'catalog.json').write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + '\n')
    for item in (OUTPUT, OUTPUT / 'catalog.json', OUTPUT / (NAME + '.png')):
        sidecar = Path(str(item) + '.meta')
        if not sidecar.exists():
            sidecar.write_text(meta(item.name, folder=item == OUTPUT, text=item.suffix == '.json'))
    return check()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, default=SOURCE)
    parser.add_argument('--chrome', type=Path, default=Path(CHROME))
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    print(json.dumps(check() if args.check else build(args.source.resolve(), args.chrome), ensure_ascii=False))
