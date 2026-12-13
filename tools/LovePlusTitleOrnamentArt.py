"""Reconstruct retail Title ornaments as exact colored rectangle geometry.

Hard artwork consists of rectangular grid cells, including the trees, reindeer,
hearts and firework frames. Soft common glows retain their continuous native
alpha field. Layout, tint, UV, texture-frame selection and BCLAN are untouched.
"""
from __future__ import annotations

import argparse
from collections import defaultdict
import hashlib
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

from tools.LovePlusTitleGridArt import meta

ROOT = Path(__file__).resolve().parents[1]
PACK = Path("unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json")
SOURCE = Path("unity-assets/content/LovePlusDemo/UI/Title/Backgrounds")
OUTPUT = Path("unity-assets/bootstrap/LovePlusDemo/UI/TitleOrnamentRedraw")
GEOMETRY = Path("resource/ui-redraw-previews/Title/20261116/geometry")
SCALE = 8
VARIANTS = (0, 2, 5, 7, 9, 10, 11, 12)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def references(pack):
    """Use real layout and CLTP tables, including frames absent from the layout."""
    components = [(f"BG{item['variant']:02}", item) for item in pack['backgrounds']]
    components += [('Common', item) for item in pack['common_background'].values()]
    paths = set()
    for folder, item in components:
        textures = list(item['layout']['textures'])
        acts = [item.get('animation')] + list(item.get('acts', {}).values())
        for act in acts:
            if act:
                textures += act['sections']['pai1'].get('textures', [])
        paths.update(f"{folder}/{Path(texture).stem}.png" for texture in textures)
    return sorted(paths)


def rectangles(image):
    """Merge equal RGBA horizontal runs vertically into lossless rectangles."""
    pixels = np.asarray(image.convert('RGBA'))
    active, result = {}, []
    for y, row in enumerate(pixels):
        edges = np.flatnonzero(np.any(row[1:] != row[:-1], axis=1)) + 1
        edges = [0, *edges.tolist(), image.width]
        current = {}
        for x0, x1 in zip(edges, edges[1:]):
            color = tuple(int(v) for v in row[x0])
            key = (x0, x1, color)
            start = active.pop(key, y)
            current[key] = start
        result.extend((x0, y0, x1, y, color) for (x0, x1, color), y0 in active.items())
        active = current
    result.extend((x0, y0, x1, image.height, color) for (x0, x1, color), y0 in active.items())
    return result


def draw_rectangles(image, scale=SCALE):
    if scale < 1:
        raise ValueError('Expected positive drawing scale')
    target = Image.new('RGBA', (image.width * scale, image.height * scale))
    draw = ImageDraw.Draw(target)
    for x0, y0, x1, y1, color in rectangles(image):
        draw.rectangle((x0 * scale, y0 * scale, x1 * scale - 1, y1 * scale - 1), fill=color)
    return target


def draw_glow(image, scale=SCALE):
    """Sample the original piecewise-linear soft alpha, with clamped edges.

    The 4-bit retail glow is intentionally soft. Adding sharper geometry or a
    different blur radius would change its animation/compositing appearance.
    RGB is uniformly white; interpolate alpha only, avoiding dark fringes.
    """
    source = np.asarray(image.convert('RGBA'))
    if not np.all(source[:, :, :3] == 255):
        raise ValueError('Common glow must remain a white alpha field')
    x = np.clip((np.arange(image.width * scale) + .5) / scale - .5, 0, image.width - 1)
    y = np.clip((np.arange(image.height * scale) + .5) / scale - .5, 0, image.height - 1)
    x0, y0 = x.astype(int), y.astype(int)
    x1, y1 = np.minimum(x0 + 1, image.width - 1), np.minimum(y0 + 1, image.height - 1)
    fx, fy = x - x0, y - y0
    a = source[:, :, 3].astype(float)
    horizontal = a[:, x0] * (1 - fx) + a[:, x1] * fx
    alpha = horizontal[y0] * (1 - fy[:, None]) + horizontal[y1] * fy[:, None]
    result = np.full((image.height * scale, image.width * scale, 4), 255, dtype=np.uint8)
    result[:, :, 3] = np.rint(alpha).astype(np.uint8)
    return Image.fromarray(result)


def svg(image):
    lines = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{image.width}" height="{image.height}" viewBox="0 0 {image.width} {image.height}">']
    for x0, y0, x1, y1, c in rectangles(image):
        if c[3] == 0:
            continue
        lines.append(f'<rect x="{x0}" y="{y0}" width="{x1-x0}" height="{y1-y0}" fill="rgb({c[0]},{c[1]},{c[2]})" fill-opacity="{c[3]/255:.8f}"/>')
    return '\n'.join(lines + ['</svg>\n'])


def build(root=ROOT):
    pack_path = root / PACK
    pack = json.loads(pack_path.read_text())
    output = root / OUTPUT
    output.mkdir(parents=True, exist_ok=True)
    geometry = root / GEOMETRY
    geometry.mkdir(parents=True, exist_ok=True)
    meta(output.with_suffix('.meta'), folder=True)
    groups = defaultdict(list)
    retained = []
    for reference in references(pack):
        path = root / SOURCE / reference
        name = path.stem
        # Existing exact 8x grid and resolution-independent flat surfaces.
        if name in ('C_com_bg_00_01', 'C_com_bg_07_01', 'C_com_bg_11_01'):
            retained.append(dict(resource='LovePlusDemo/UI/Title/Backgrounds/' + reference[:-4], reason='existing-grid-8x'))
        elif name in ('C_com_bg_00_00', 'C_com_bg_07_00', 'C_com_bg_11_00', 'Title_back_W_line'):
            retained.append(dict(resource='LovePlusDemo/UI/Title/Backgrounds/' + reference[:-4], reason='exact-flat-color-surface'))
        else:
            groups[digest(path)].append(reference)
    drawings, sources = [], []
    for sha, refs in sorted(groups.items(), key=lambda pair: pair[1][0]):
        reference = refs[0]
        path = root / SOURCE / reference
        original = Image.open(path).convert('RGBA')
        name = Path(reference).stem
        soft = reference.startswith('Common/Title_back_H_mark_')
        result = draw_glow(original) if soft else draw_rectangles(original)
        filename = name + '.png'
        result.save(output / filename)
        # White masks need only an exact 8-bit alpha channel, a quarter of RGBA32.
        visible = np.asarray(original)[np.asarray(original)[:, :, 3] > 0]
        mask = bool(np.all(visible[:, :3] == 255))
        meta_path = output / (filename + '.meta')
        new_meta = not meta_path.exists()
        meta(meta_path, texture=True)
        if new_meta and mask:
            meta_path.write_text(meta_path.read_text().replace('textureFormat: 4', 'textureFormat: 1'))
        if not soft:
            (geometry / (name + '.svg')).write_text(svg(original))
        drawings.append(dict(file=filename, sha256=digest(output / filename), width=result.width,
                             height=result.height, format='Alpha8' if mask else 'RGBA32',
                             method='continuous-native-alpha' if soft else 'colored-rectangles',
                             rectangles=len(rectangles(original))))
        for ref in refs:
            sources.append(dict(resource='LovePlusDemo/UI/Title/Backgrounds/' + ref[:-4],
                                source=(SOURCE / ref).as_posix(), sourceSha256=sha,
                                drawing=name, width=original.width, height=original.height))
    document = dict(schema='loveplus-title-ornament-redraw-v1', scale=SCALE,
                    pack=PACK.as_posix(), packSha256=digest(pack_path),
                    sources=sources, outputs=drawings, retained=retained,
                    textureBytes=sum(d['width']*d['height']*(1 if d['format']=='Alpha8' else 4) for d in drawings))
    catalog = output / 'catalog.json'
    catalog.write_text(json.dumps(document, indent=2) + '\n')
    meta(catalog.with_suffix('.json.meta'))
    return document


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=ROOT)
    args = parser.parse_args()
    document = build(args.root)
    print(json.dumps({k: (len(v) if isinstance(v, list) else v) for k, v in document.items()}, indent=2))
