#!/usr/bin/env python3
"""Stage original gallery/common menu parts with exact BCLYT material bindings.

The output is intentionally ignored game data. Re-running preserves Unity .meta
files, and localized PNGs take precedence over the converted base ROM textures.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'tools'))
from LovePlusUiAnimationBuild import parse_tclyt
from LovePlusMailUiBuild import material_bindings

# ROM package id, localized package id, folder, selected reusable parts.
PACKAGES = (
    (5143, 5141, 'Gallery_Common', (
        'Lyt_Gal_girl_select', 'Pts_Gal_girl_select', 'Lyt_Gal_list01',
        'Pts_Gal_list_Csr01', 'Pts_Gal_list_Pnl01', 'Pts_Gal_Txt_new',
        'Pts_Gal_ScrBar', 'Pts_Gal_plate02', 'Pts_Gal_Plate01',
        'Lyt_Thumbnail_btn', 'Pts_Thumbnail_frame', 'Pts_Thumbnail_flare',
        'Pts_Gal_btn_l01', 'Pts_Gal_btn_r01', 'Pts_Gal_num',
        'Lyt_Gal_special', 'Pts_Gal_special', 'Pts_Gal_icon_pre',
        'Pts_Gal_icon_slide', 'Lyt_Gal_slideshow')),
    (5229, 5227, 'NCommonMSel', (
        'Pts_Com_Btn_M_Sel', 'Lyt_Com_Btn_M_Sel', 'Pts_Com_M_Sel_Plate_V')),
    (5228, 5226, 'NCommonIcon', (
        'Pts_Com_btn_m', 'Pts_Com_btn_o', 'Pts_Com_btn_k')),
    (5518, 5516, 'Title_BG00', ('Pts_C_Title_Bg00',)),
    (5531, 5529, 'Title_BG', ('Pts_C_Title_Hline', 'Pts_C_Title_Vline')),
)
RUNTIME_TEXTURES = {
    'Gallery_Common': (
        'Gal_girl_selectM.png', 'Gal_girl_selectR.png', 'Gal_girl_selectN.png',
        'Gallery_icon_m.png', 'Gallery_icon_r.png', 'Gallery_icon_n.png',
        'common_icon_new_RGBA4.png', 'Gal_iconPlt2.png',
        *(f'Gallery_PageCount{index:02d}.png' for index in range(11))),
    'NCommonIcon': ('Com_btn_m01_bON.png', 'Com_btn_o01_bON.png', 'Com_btn_k01_bON.png'),
    'NCommonMSel': (
        'Com_M_Sel_Btn_Text02_01_00.png', 'Com_M_Sel_Btn_Text02_01_01.png',
        'Com_M_Sel_Btn_Text02_01_02.png', 'Com_M_Sel_Btn_Text02_01_04.png',
        'Com_M_Sel_Btn_Text02_02_00.png',
        'Com_M_Sel_Plate_Text02_00_00.png', 'Com_M_Sel_Plate_Text02_01_00.png',
        'Com_M_Sel_Plate_Text02_01_01.png', 'Com_M_Sel_Plate_Text02_01_02.png',
        'Com_M_Sel_Plate_Text02_01_04.png',
        'Com_M_Sel_Btn_Text02_02_01.png', 'Com_M_Sel_Btn_Text02_02_02.png',
        'Com_M_Sel_Plate_Text02_02_00.png', 'Com_M_Sel_Plate_Text02_02_01.png',
        'Com_M_Sel_Plate_Text02_02_02.png', 'Com_M_Sel_Plate_Text02_02_02_00.png'),
}


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def png_size(path: Path) -> tuple[int, int]:
    data = path.read_bytes()
    if data[:8] != b'\x89PNG\r\n\x1a\n' or data[12:16] != b'IHDR':
        raise ValueError(f'Invalid PNG: {path}')
    return struct.unpack_from('>II', data, 16)


def load_layout(relative: Path, name: str, root: Path = ROOT) -> dict:
    source = root / 'resource/ui/layouts' / relative / 'blyt' / f'{name}.tclyt'
    binary = root / 'extracted' / relative / 'blyt' / f'{name}.bclyt'
    layout = parse_tclyt(source)
    bindings = material_bindings(binary.read_bytes(), layout['textures'])
    for pane in layout['panes']:
        pane['default_texture'] = bindings.get(pane['material'], '')
    return {'name': name, 'sha256': digest(binary), 'layout': layout}


def texture_source(root: Path, relative: Path, patch_package: int, folder: str, name: str) -> Path:
    localized = root / 'extracted/patch/Image' / f'Package_{patch_package:05d}' / folder / 'timg' / name
    original = root / 'resource/textures/converted' / relative / 'timg' / name
    source = localized if localized.is_file() else original
    # NCommonMSel's geometry package binds labels supplied by a separate
    # context-specific package (05234 for Gallery). Resolve that exact filename,
    # not a material-name approximation, and reject conflicting candidates.
    if not source.is_file() and folder == 'NCommonMSel':
        candidates = sorted((root / 'resource/textures/converted/partition0/romfs/Image').glob(
            f'Package_*/NCommonMSel/timg/{name}'))
        if candidates:
            if len({digest(path) for path in candidates}) != 1:
                raise ValueError(f'Ambiguous common-menu texture: {name}')
            original = candidates[0]
            original_package = int(original.parents[2].name.removeprefix('Package_'))
            localized = root / 'extracted/patch/Image' / f'Package_{original_package - 2:05d}' / folder / 'timg' / name
            source = localized if localized.is_file() else original
    if not source.is_file():
        raise FileNotFoundError(source)
    return source


# Native packages reuse the same texture filenames for each heroine. Keep those
# identities in separate directories rather than silently overwriting a girl.
DREAM_PACKAGES = ((0, 'Manaka', 5144), (1, 'Rinko', 5148), (2, 'Nene', 5146))


def stage_dream_thumbnails(output: Path, root: Path) -> list[dict]:
    textures = []
    for heroine, girl, package in DREAM_PACKAGES:
        for blind in (False, True):
            folder = f'Gallery_Dream_Thumbnail_{girl}' + ('_Blind' if blind else '')
            package_id = package + int(blind)
            relative = Path('partition0/romfs/Image') / f'Package_{package_id:05d}' / folder
            names = ([f'Tm_Blind_Dream01_{index:02d}.png' for index in range(1, 10)]
                     if blind else [f'LP2_Tm_Dream_{index:02d}.png' for index in range(20)])
            for name in names:
                source = texture_source(root, relative, package_id - 2, folder, name)
                target = output / 'Dream' / girl / name
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source, target)
                width, height = png_size(source)
                textures.append(dict(name=str(target.relative_to(output)), heroine=heroine,
                                     width=width, height=height, source=str(source.relative_to(root)),
                                     sha256=digest(source)))
    return textures


# Native common thumbnails are shared by all three heroine catalogs. Full-size
# pictures are separate assets: callers load only the current image and release
# it on navigation. Do not create a SpriteAtlas that retains the entire gallery.
SPECIAL_PACKAGES = (('Common', 5150), ('Manaka', 5151), ('Rinko', 5169), ('Nene', 5160))


def stage_special_images(output: Path, root: Path) -> list[dict]:
    records = []
    image_names = set()

    def copy(source: Path, target: Path) -> None:
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, target)
        width, height = png_size(source)
        records.append(dict(name=str(target.relative_to(output)), width=width, height=height,
                            source=str(source.relative_to(root)), sha256=digest(source)))

    for girl, package in SPECIAL_PACKAGES:
        folder = f'Gallery_Special_Thumbnail_{girl}'
        relative = Path('partition0/romfs/Image') / f'Package_{package:05d}' / folder
        converted = root / 'resource/textures/converted' / relative / 'timg'
        for original in sorted(converted.glob('Tm_*.png')):
            if original.name in ('Tm_M_Base.png', 'Tm_M_Base_S.png'):
                continue
            source = texture_source(root, relative, package - 2, folder, original.name)
            copy(source, output / 'Special' / girl / original.name)
            image_names.add(original.name[3:])
        if girl == 'Common':
            continue
        for blind in range(1, 9):
            blind_folder = folder + f'_Blind_{blind:02d}'
            blind_relative = Path('partition0/romfs/Image') / f'Package_{package + blind:05d}' / blind_folder
            blind_root = root / 'resource/textures/converted' / blind_relative / 'timg'
            for original in sorted(blind_root.glob('Tm_Blind_*.png')):
                source = texture_source(root, blind_relative, package + blind - 2,
                                        blind_folder, original.name)
                copy(source, output / 'Special' / girl / original.name)
    for name in sorted(image_names):
        source = root / 'extracted/patch/Image/Package_00006' / name
        if not source.is_file():
            source = root / 'resource/textures/converted/partition0/romfs/Image/Package_00006' / name
        if not source.is_file():
            raise FileNotFoundError(f'Original special gallery image is missing: {source}')
        copy(source, output / 'Special/Images' / name)
    return records


def build(output: Path, root: Path = ROOT) -> dict:
    output.mkdir(parents=True, exist_ok=True)
    layouts, textures, animations = [], {}, []
    for package, patch_package, folder, names in PACKAGES:
        relative = Path('partition0/romfs/Image') / f'Package_{package:05d}' / folder
        package_layouts = [load_layout(relative, name, root) for name in names]
        layouts.extend(package_layouts)
        required = {texture for item in package_layouts for texture in item['layout']['textures']}
        required.update(RUNTIME_TEXTURES.get(folder, ()))
        for name in sorted(required):
            source = texture_source(root, relative, patch_package, folder, name)
            sha = digest(source)
            if name in textures:
                if textures[name]['sha256'] != sha:
                    raise ValueError(f'Conflicting original texture: {name}')
                continue
            shutil.copyfile(source, output / name)
            width, height = png_size(source)
            textures[name] = dict(name=name, width=width, height=height,
                                  source=str(source.relative_to(root)), sha256=sha)
        animation_root = root / 'resource/ui/animations' / relative / 'anim'
        for name in names:
            for source in sorted(animation_root.glob(name + '_Tag_*.bclan.json')):
                shutil.copyfile(source, output / source.name)
                animations.append(dict(name=source.name, source=str(source.relative_to(root)),
                                       sha256=digest(source)))
    catalog = dict(schema='loveplus-gallery-ui-v1', layouts=layouts,
                   textures=(list(textures.values()) + stage_dream_thumbnails(output, root) +
                             stage_special_images(output, root)), animations=animations)
    (output / 'layouts.json').write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + '\n')
    return catalog


def stage_runtime_textures(output: Path, names: list[str], root: Path = ROOT) -> dict:
    """Update declared runtime-only menu textures without restaging CG/layouts.

    Requires an existing complete gallery catalog. All requested sources and
    dimensions are checked before copying; unrelated records and .meta survive.
    """
    requested = sorted(set(names))
    if not requested:
        raise ValueError('Select at least one declared runtime texture')
    owners = {}
    for package, patch_package, folder, _ in PACKAGES:
        for name in RUNTIME_TEXTURES.get(folder, ()):
            if name in owners:
                raise ValueError(f'Ambiguous runtime texture declaration: {name}')
            owners[name] = (package, patch_package, folder)
    if any(Path(name).name != name or name not in owners for name in requested):
        raise ValueError('Only declared runtime texture filenames may be selected')
    catalog_path = output / 'layouts.json'
    catalog = json.loads(catalog_path.read_text())
    if catalog.get('schema') != 'loveplus-gallery-ui-v1' or any(not isinstance(catalog.get(field), list) for field in ('layouts', 'textures', 'animations')):
        raise ValueError('A complete existing gallery catalog is required')
    indices = {}
    for index, row in enumerate(catalog['textures']):
        if not isinstance(row, dict) or not isinstance(row.get('name'), str) or row['name'] in indices:
            raise ValueError('Invalid or duplicate existing gallery texture record')
        indices[row['name']] = index
    prepared = []
    for name in requested:
        package, patch_package, folder = owners[name]
        relative = Path('partition0/romfs/Image') / f'Package_{package:05d}' / folder
        source = texture_source(root, relative, patch_package, folder, name)
        width, height = png_size(source)
        prepared.append((source, dict(name=name, width=width, height=height,
                         source=str(source.relative_to(root)), sha256=digest(source))))
    # Avoid rewriting existing unchanged payloads or their importer identities.
    for source, row in prepared:
        target = output / row['name']
        if not target.is_file() or digest(target) != row['sha256']:
            shutil.copyfile(source, target)
        if row['name'] in indices:
            catalog['textures'][indices[row['name']]] = row
        else:
            catalog['textures'].append(row)
    encoded = json.dumps(catalog, ensure_ascii=False, indent=2) + '\n'
    if catalog_path.read_text() != encoded:
        catalog_path.write_text(encoded)
    return catalog


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=ROOT / 'unity-assets/content/LovePlusDemo/UI/Gallery')
    parser.add_argument('--runtime-texture', action='append', default=[],
                        help='Stage only a declared runtime texture; repeat to select more. Requires layouts.json.')
    args = parser.parse_args()
    result = stage_runtime_textures(args.output, args.runtime_texture) if args.runtime_texture else build(args.output)
    if args.runtime_texture:
        print(f"Updated {len(set(args.runtime_texture))} selected runtime texture records; kept existing layouts and animations")
    else:
        print(f"Staged {len(result['layouts'])} layouts, {len(result['textures'])} textures, "
              f"{len(result['animations'])} original animations")
