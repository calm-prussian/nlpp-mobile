"""Rebuild crisp gallery thumbnails from full CGs and native dream layers.

Pillow is required. Crop recipes are versioned metadata; OpenCV is only needed
for --fit when deliberately recalibrating recipes against the original previews.
Original thumbnails remain untouched, including all locked puzzle pieces.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from PIL import Image, ImageChops
from tools.LovePlusGalleryUiBuild import ROOT, load_layout, texture_source

RECIPES = ROOT / 'tools/data/gallery-thumbnail-crops.json'
OUTPUT = ROOT / 'unity-assets/content/LovePlusDemo/UI/Gallery/Thumbnails'
GIRLS = ('Manaka', 'Rinko', 'Nene')


def dream_image(package: int, root: Path = ROOT) -> Image.Image:
    """Compose the native BG, Eye and Mouth panes in their original draw order."""
    canvas = Image.new('RGBA', (1536, 1536), (255, 255, 255, 255))

    def render(folder: str, name: str, offset=(0., 0.)) -> None:
        relative = Path(f'partition0/romfs/Image/Package_{package:05d}/{folder}')
        source = root / 'resource/ui/layouts' / relative / 'blyt' / (name + '.tclyt')
        if not source.exists():
            return
        layout = load_layout(relative, name, root)['layout']
        positions = {}
        visibility = {}
        scales = {}
        for pane in layout['panes']:
            px, py = positions.get(pane['parent'], offset)
            sx, sy = scales.get(pane['parent'], (1., 1.))
            x, y = px + pane['x'] * sx, py + pane['y'] * sy
            scales[pane['name']] = (sx * pane['scale_x'], sy * pane['scale_y'])
            positions[pane['name']] = (x, y)
            visible = visibility.get(pane['parent'], True) and pane['visible'] and bool(pane['alpha'])
            visibility[pane['name']] = visible
            if not visible: continue
            if pane['type'] == 'pic1':
                source = texture_source(root, relative, package, folder, pane['default_texture'])
                layer = Image.open(source).convert('RGBA')
                size = (max(1, round(pane['width'] * abs(scales[pane['name']][0]))),
                        max(1, round(pane['height'] * abs(scales[pane['name']][1]))))
                layer = layer.resize(size, Image.Resampling.LANCZOS)
                if pane['scale_x'] < 0: layer = layer.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
                if pane['scale_y'] < 0: layer = layer.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                if pane['rotation_z']:
                    layer = layer.rotate(pane['rotation_z'], Image.Resampling.BICUBIC, expand=True)
                opacity = pane['alpha'] * pane['color_a'] / 65025
                if opacity < 1:
                    layer.putalpha(layer.getchannel('A').point(lambda value: round(value * opacity)))
                position = (round(768 + x - layer.width / 2), round(768 - y - layer.height / 2))
                # Original opaque-black light maps use additive material blending.
                if (package, pane['name']) in {(24, 'Pic_BG04'), (32, 'Pic_BG02'),
                                              (32, 'Pic_BG03'), (32, 'Pic_BG04'), (65, 'Pic_A_EF')}:
                    patch = canvas.crop((position[0], position[1], position[0] + layer.width, position[1] + layer.height))
                    canvas.paste(ImageChops.screen(patch.convert('RGB'), layer.convert('RGB')).convert('RGBA'), position)
                else:
                    canvas.alpha_composite(layer, position)
            if pane['name'].startswith(('Pos_Eye', 'Pos_Mouth')):
                part = pane['name'][4:]
                render('HV_' + part, part, (x, y))

    render('HV_BG', 'BG')
    return canvas.convert('RGB')


def sources(root: Path = ROOT):
    gallery = root / 'unity-assets/content/LovePlusDemo/UI/Gallery'
    special = json.loads((root / 'unity-assets/content/LovePlusDemo/Runtime/SpecialGallery/catalog.json').read_text())
    seen = set()
    for entry in special['entries']:
        if entry['hidden']: continue
        relative = entry['resourcePath'].split('/Gallery/')[1] + '.png'
        if relative in seen: continue
        seen.add(relative)
        source = gallery / 'Special/Images' / (entry['textureName'] + '.png')
        image = Image.open(source).convert('RGB').crop((0, 0, entry['displayWidth'], entry['displayHeight']))
        yield relative, image, dict(kind='cg', texture=entry['textureName'],
                                   width=entry['displayWidth'], height=entry['displayHeight'])
    for girl, start in zip(GIRLS, (13, 53, 33)):
        for index in range(20):
            relative = f'Dream/{girl}/LP2_Tm_Dream_{index:02d}.png'
            yield relative, dream_image(start + index, root), dict(kind='dream', package=start + index)


def fit_crop(image: Image.Image, thumbnail: Image.Image) -> tuple[list[int], float]:
    import cv2
    import numpy as np
    target = np.asarray(thumbnail.convert('RGB').resize((40, 40)), dtype=np.float32)
    source = np.asarray(image, dtype=np.float32)
    # Match the original field of view, rather than center-cropping every face.
    maximum = min(image.size)
    best = (float('inf'), None)
    for size in np.geomspace(96, maximum, 72):
        scale = 40 / size
        scaled = cv2.resize(source, None, fx=scale, fy=scale, interpolation=cv2.INTER_AREA)
        if min(scaled.shape[:2]) < 40: continue
        correlation = cv2.matchTemplate(scaled, target, cv2.TM_CCOEFF_NORMED)
        _, maximum_score, _, location = cv2.minMaxLoc(correlation)
        score = 1 - maximum_score
        if score < best[0]:
            x, y = location
            best = score, [round(x / scale), round(y / scale), round((x + 40) / scale), round((y + 40) / scale)]
    crop = best[1]
    crop[2] = min(crop[2], image.width)
    crop[3] = min(crop[3], image.height)
    return crop, best[0]


def build(output: Path = OUTPUT, root: Path = ROOT, fit: bool = False) -> dict:
    recipes = {} if fit else json.loads((root / 'tools/data/gallery-thumbnail-crops.json').read_text())['crops']
    records = {}
    for relative, image, identity in sources(root):
        if fit:
            target = Image.open(root / 'unity-assets/content/LovePlusDemo/UI/Gallery' / relative)
            rotations = (0, 90, 180, 270) if identity['kind'] == 'dream' else (0,)
            choices = []
            for rotation in rotations:
                candidate = image.rotate(rotation, expand=True)
                crop, error = fit_crop(candidate, target)
                choices.append((error, rotation, crop))
            error, rotation, crop = min(choices)
            recipe = dict(**identity, crop=crop, rotation=rotation, similarity=round(1 - error, 4))
        else:
            recipe = recipes[relative]
            if any(recipe[key] != value for key, value in identity.items()):
                raise ValueError('Thumbnail source identity changed: ' + relative)
        image = image.rotate(recipe.get('rotation', 0), expand=True)
        left, top, right, bottom = recipe['crop']
        if left < 0 or top < 0 or right > image.width or bottom > image.height or right <= left or bottom <= top:
            raise ValueError('Invalid thumbnail crop: ' + relative)
        result = image.crop((left, top, right, bottom)).resize((256, 256), Image.Resampling.LANCZOS)
        target = output / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        result.save(target)
        records[relative] = recipe
    document = dict(schema='loveplus-gallery-thumbnail-crops-v1', size=256, crops=records)
    if fit:
        RECIPES.parent.mkdir(parents=True, exist_ok=True)
        RECIPES.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n')
    return document


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--fit', action='store_true')
    parser.add_argument('--output', type=Path, default=OUTPUT)
    args = parser.parse_args()
    result = build(args.output, fit=args.fit)
    print(f"Staged {len(result['crops'])} full-resolution gallery crops")
