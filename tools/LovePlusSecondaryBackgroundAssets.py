"""Stage the two supplied scene textures as built-in textures, preserving bytes."""

import argparse
import hashlib
from pathlib import Path
import struct


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'resource/textures/converted/partition0/romfs/Image/Package_05358'
TARGET = ROOT / 'unity-assets/bootstrap/LovePlusDemo/SceneEffects'
TEXTURES = {
    'Scr_Pettern.png': ((128, 128), 'c7f9278f5ab225606fac2627a9a38ad8e74da774d95bda9fb537c9b52489e831', 0),
    'BG_Grd_Parts_00.png': ((8, 256), 'da003efddfa6d4163454eff4e13bd6e632c4da3c8f1282e0c92ab7ab88f3ab72', 1),
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Verify staged assets without writing')
    options = parser.parse_args()
    for name, (size, expected, wrap) in TEXTURES.items():
        target = TARGET / name
        path = target if options.check else SOURCE / name
        try:
            source = path.read_bytes()
            importer = target.with_suffix('.png.meta').read_text()
        except OSError as error:
            parser.error(str(error))
        if (hashlib.sha256(source).hexdigest() != expected or
            source[:8] != b'\x89PNG\r\n\x1a\n' or struct.unpack_from('>II', source, 16) != size):
            parser.error(f'Texture identity or dimensions differ: {path}')
        if f'wrapU: {wrap}\n' not in importer or f'wrapV: {wrap}\n' not in importer:
            parser.error(f'Unexpected texture addressing mode: {target}')
        if not options.check:
            target.write_bytes(source)
    print(f'Verified {len(TEXTURES)} secondary background textures.')


if __name__ == '__main__':
    main()
