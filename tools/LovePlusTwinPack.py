"""Build the optional private minigame supplement from the player's ROM."""
import argparse
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
from tools.LovePlusRomImage import RomImage
from tools.LovePlus3dsTextures import decode_l2mgtex, image_to_png_bytes


def build(rom, output):
    if output.suffix.lower() != '.zip' or Path(__file__).resolve().parents[1] in output.resolve().parents:
        raise ValueError("Choose a new .zip outside the source tree")
    entries = {}
    with RomImage(rom) as source:
        archive = source.open_img_bin()
        for group in range(126, 137):
            for name in archive.files(group):
                ext = Path(name).suffix
                if ext not in ('.l2mgtex', '.l2rg', '.twbdat', '.twbpat'):
                    continue
                data = archive.read(group, name)
                key = Path(name).name
                if ext == '.l2mgtex' or name.startswith('Map'):
                    data = image_to_png_bytes(decode_l2mgtex(data))
                    key = Path(name).stem + '.png'
                entries[f'{group}/{key}'] = data
    for i in range(1, 6):
        for key in (f'132/EventTable_Stage{i}.twbdat', f'135/stage{i}.twbpat',
                    f'135/stage{i}.twbdat', f'{126+i}/EnemyStage{i}.l2rg'):
            if key not in entries:
                raise ValueError(f'Missing {key}')
    with ZipFile(output, 'x', compression=ZIP_DEFLATED) as dest:
        for key, data in entries.items():
            dest.writestr(key, data)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rom', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    build(args.rom, args.output)
