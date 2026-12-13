"""Rebuild the retail Title grid from exact logical rectangles at 8x resolution."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import uuid

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = Path("unity-assets/bootstrap/LovePlusDemo/UI/TitleGridRedraw")
SOURCE = Path("unity-assets/content/LovePlusDemo/UI/Title/Backgrounds")
VARIANTS = (2, 5, 7, 9, 10, 11, 12)
SIZE, SCALE, PERIOD = 256, 8, 5
RGB = (238, 255, 255)
NAMESPACE = uuid.UUID("03d34ac8-8dc2-44cd-bcf2-2935ca4b8127")


def native_grid() -> Image.Image:
    image = Image.new("RGBA", (SIZE, SIZE), RGB + (0,))
    pixels = image.load()
    for y in range(SIZE):
        for x in range(SIZE):
            if x % PERIOD in (2, 3) or y % PERIOD in (3, 4):
                pixels[x, y] = RGB + (255,)
    return image


def draw_grid(scale: int = SCALE) -> Image.Image:
    if scale < 1:
        raise ValueError("Expected a positive drawing scale")
    image = Image.new("RGBA", (SIZE * scale, SIZE * scale), RGB + (0,))
    draw = ImageDraw.Draw(image)
    # The native 256px POT tile is intentionally retained: its final partial cell
    # and the phase reset at the tile edge are part of the original spacing.
    for start in range(2, SIZE, PERIOD):
        draw.rectangle((start * scale, 0, min(SIZE, start + 2) * scale - 1,
                        SIZE * scale - 1), fill=RGB + (255,))
    for start in range(3, SIZE, PERIOD):
        draw.rectangle((0, start * scale, SIZE * scale - 1,
                        min(SIZE, start + 2) * scale - 1), fill=RGB + (255,))
    return image


def checksum(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def draw_gray_grid(source: Image.Image, scale: int = SCALE) -> Image.Image:
    source = source.convert("RGBA")
    if source.size != (256, 512):
        raise ValueError("BG00 must retain its original 256x512 canvas")
    image = Image.new("RGBA", (256 * scale, 512 * scale))
    draw = ImageDraw.Draw(image)
    for y in range(512):
        rgb = source.getpixel((0, y))[:3]
        for x in range(256):
            expected = rgb + ((255 if x % 5 in (2, 3) or y % 5 in (3, 4) else 0),)
            if source.getpixel((x, y)) != expected:
                raise ValueError("BG00 differs from its native grid or row palette")
        draw.rectangle((0, y * scale, 256 * scale - 1, (y + 1) * scale - 1), fill=rgb + (0,))
    alpha = Image.new("L", image.size)
    mask = ImageDraw.Draw(alpha)
    for x in range(2, 256, 5):
        mask.rectangle((x * scale, 0, min(256, x + 2) * scale - 1, 512 * scale - 1), fill=255)
    for y in range(3, 512, 5):
        mask.rectangle((0, y * scale, 256 * scale - 1, min(512, y + 2) * scale - 1), fill=255)
    image.putalpha(alpha)
    return image


def meta(path: Path, texture: bool = False, folder: bool = False):
    if path.exists():
        return
    identity = "/".join(path.parts[path.parts.index("LovePlusDemo"):]) if "LovePlusDemo" in path.parts else path.name
    guid = uuid.uuid5(NAMESPACE, identity).hex
    text = f"fileFormatVersion: 2\nguid: {guid}\n"
    if folder:
        text += "folderAsset: yes\n"
    if texture:
        text += """TextureImporter:
  serializedVersion: 13
  externalObjects: {}
  mipmaps:
    enableMipMap: 0
    sRGBTexture: 1
  isReadable: 0
  maxTextureSize: 4096
  textureSettings:
    filterMode: 1
    aniso: 1
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  textureType: 0
  textureShape: 1
  spriteMode: 0
  alphaUsage: 1
  alphaIsTransparency: 1
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 4096
    textureFormat: 4
    textureCompression: 0
    overridden: 0
  - serializedVersion: 3
    buildTarget: Android
    maxTextureSize: 4096
    textureFormat: 4
    textureCompression: 0
    overridden: 1
  - serializedVersion: 3
    buildTarget: iPhone
    maxTextureSize: 4096
    textureFormat: 4
    textureCompression: 0
    overridden: 1
"""
    path.write_text(text)


def build(root: Path = ROOT) -> dict:
    original = native_grid()
    sources = []
    for variant in VARIANTS:
        name = "C_com_bg_11_01" if variant == 11 else "C_com_bg_07_01"
        source = root / SOURCE / f"BG{variant:02}" / (name + ".png")
        with Image.open(source) as image:
            if image.convert("RGBA").tobytes() != original.tobytes():
                raise ValueError(f"Original grid differs from the exact retail geometry/colors: {source}")
        sources.append(dict(resource=f"LovePlusDemo/UI/Title/Backgrounds/BG{variant:02}/{name}",
                            path=source.relative_to(root).as_posix(), sha256=checksum(source),
                            drawing="Grid", width=256, height=256))
    output = root / OUTPUT
    output.mkdir(parents=True, exist_ok=True)
    target = output / "Grid.png"
    draw_grid().save(target)
    gray_source = root / SOURCE / "BG00/C_com_bg_00_01.png"
    with Image.open(gray_source) as image:
        draw_gray_grid(image).save(output / "Grid00.png")
    sources.append(dict(resource="LovePlusDemo/UI/Title/Backgrounds/BG00/C_com_bg_00_01",
                        path=gray_source.relative_to(root).as_posix(), sha256=checksum(gray_source),
                        drawing="Grid00", width=256, height=512))
    meta(output.with_suffix(".meta"), folder=True)
    meta(target.with_suffix(".png.meta"), texture=True)
    meta(output / "Grid00.png.meta", texture=True)
    document = dict(schema="loveplus-title-grid-redraw-v1", logicalSize=SIZE, scale=SCALE,
                    width=SIZE * SCALE, height=SIZE * SCALE, period=PERIOD, square=3, gap=2,
                    rgba=list(RGB + (255,)), tilePhase=[2, 3], sources=sources,
                    outputs=[dict(file=name, sha256=checksum(output / name), width=2048,
                                  height=4096 if name == "Grid00.png" else 2048)
                             for name in ("Grid.png", "Grid00.png")],
                    note="Exact native 256px tile phase and partial edge cells; original tint, gradient, UV and BCLAN stay authoritative. Shared RGBA32 textures preserve colors without compression loss.")
    catalog = output / "catalog.json"
    catalog.write_text(json.dumps(document, indent=2) + "\n")
    meta(catalog.with_suffix(".json.meta"))
    return document


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT)
    args = parser.parse_args()
    print(json.dumps(build(args.root), indent=2))
