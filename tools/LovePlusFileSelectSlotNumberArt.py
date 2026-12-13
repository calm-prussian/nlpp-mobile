"""Draw review-only 04/05/06 number layers for the FileSelect SD card.

Retail D_Select_big_data01/02/03 each contain the ring, card and number in a
single 256px texture.  These new transparent layers replace only the old
runtime label on the white 48x38 badge; retail images are opened read-only.
The review board is an SVG composition, not a replacement retail texture.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
from pathlib import Path
import shutil

import cairosvg
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.ttLib import TTFont


ROOT = Path(__file__).resolve().parents[1]
SOURCE = Path("resource/textures/converted/partition0/romfs/Image/Package_05142/FileSelect/timg")
OUTPUT = Path("build/original-3ds-import-review-20261121/art/slot-numbers")
DEFAULT_FONT = Path("/System/Library/Fonts/Supplemental/Arial Rounded Bold.ttf")
CANVAS = (48, 38)
SCALE = 8
INK = "#949c9c"


def checksum(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def number_paths(value: str, font: TTFont) -> str:
    glyphs = font.getGlyphSet()
    cmap = font.getBestCmap()
    zero_bounds = BoundsPen(glyphs)
    glyphs[cmap[ord("0")]].draw(zero_bounds)
    # Native ink occupies about 29px vertically.  Keep a common font baseline
    # rather than independently stretching each number's width and height.
    zero_min_y, zero_max_y = zero_bounds.bounds[1], zero_bounds.bounds[3]
    scale = 28.5 / (zero_max_y - zero_min_y)
    baseline = 19 + (zero_max_y + zero_min_y) * .5 * scale
    pieces = []
    for letter, center in zip(value, (10.5, 33.5)):
        glyph = glyphs[cmap[ord(letter)]]
        pen, bounds = SVGPathPen(glyphs), BoundsPen(glyphs)
        glyph.draw(pen)
        glyph.draw(bounds)
        midpoint = (bounds.bounds[0] + bounds.bounds[2]) * .5
        pieces.append(
            f'<path fill="{INK}" d="{pen.getCommands()}" '
            f'transform="translate({center:g} {baseline:.8f}) '
            f'scale({scale:.10f} {-scale:.10f}) translate({-midpoint:g} 0)"/>'
        )
    return "".join(pieces)


def svg(body: str, width: int, height: int) -> str:
    return (f'<svg xmlns="http://www.w3.org/2000/svg" '
            f'xmlns:xlink="http://www.w3.org/1999/xlink" '
            f'width="{width}" height="{height}" viewBox="0 0 {width} {height}">'
            f'{body}</svg>')


def encoded_png(path: Path) -> str:
    return "data:image/png;base64," + base64.b64encode(path.read_bytes()).decode("ascii")


def build(output: Path, font_path: Path) -> dict:
    output.mkdir(parents=True, exist_ok=True)
    font = TTFont(font_path)
    rows = []
    for value in ("04", "05", "06"):
        name = "D_Select_slot_number" + value
        document = svg(number_paths(value, font), *CANVAS)
        (output / (name + ".svg")).write_text(document, encoding="utf-8")
        target = output / (name + ".png")
        target.write_bytes(cairosvg.svg2png(bytestring=document.encode("utf-8"),
            output_width=CANVAS[0] * SCALE, output_height=CANVAS[1] * SCALE))
        rows.append({"drawing": name, "number": value, "width": CANVAS[0] * SCALE,
                     "height": CANVAS[1] * SCALE, "sha256": checksum(target)})

    # Show unchanged retail references above the proposed badge layers.  This
    # board uses native image coordinates, including the original 256px canvas.
    board = '<rect width="1536" height="1140" fill="#e3e6e8"/>'
    board += ('<text x="28" y="38" font-family="Helvetica" font-size="26" '
              'fill="#445052">Retail 01 / 02 / 03 and proposed 04 / 05 / 06</text>')
    sources = []
    for index, value in enumerate(("01", "02", "03", "04", "05", "06")):
        old = value if index < 3 else "01"
        source = ROOT / SOURCE / ("D_Select_big_data" + old + ".png")
        x, y = (index % 3) * 512, 60 + (index // 3) * 530
        board += (f'<g transform="translate({x} {y})">'
                  f'<text x="256" y="31" text-anchor="middle" '
                  f'font-family="Helvetica" font-size="24" fill="#445052">'
                  f'{"Retail" if index < 3 else "New number layer"} {value}</text>'
                  f'<g transform="translate(0 30) scale(2)">'
                  f'<image width="256" height="256" xlink:href="{encoded_png(source)}"/>')
        if index >= 3:
            board += ('<rect x="104" y="105" width="48" height="38" fill="white"/>'
                      f'<g transform="translate(104 105)">{number_paths(value, font)}</g>')
        board += '</g></g>'
        sources.append({"path": str(source.relative_to(ROOT)), "sha256": checksum(source)})
    document = svg(board, 1536, 1140)
    (output / "slot-number-review.svg").write_text(document, encoding="utf-8")
    (output / "slot-number-review.png").write_bytes(cairosvg.svg2png(bytestring=document.encode("utf-8")))
    # A second export makes the new artwork easy to review without the reference
    # card.  Every glyph remains an outlined path in the retained SVG.
    strip = '<rect width="1152" height="364" fill="white"/>'
    for index, value in enumerate(("04", "05", "06")):
        strip += (f'<text x="{index * 384 + 192}" y="34" text-anchor="middle" '
                  f'font-family="Helvetica" font-size="24" fill="#445052">{value}</text>'
                  f'<g transform="translate({index * 384} 52) scale(8)">{number_paths(value, font)}</g>')
    (output / "number-layers-review.png").write_bytes(cairosvg.svg2png(bytestring=svg(strip, 1152, 364).encode()))
    result = {"schema": "loveplus-file-select-slot-number-review-v1", "review_only": True,
              "font": {"path": str(font_path), "sha256": checksum(font_path),
                       "family": "Arial Rounded MT Bold", "identity_recovered": False},
              "native_canvas": [256, 256], "logical_canvas": list(CANVAS),
              "scale": SCALE, "ink": INK,
              "runtime_badge_position": [0, 4], "runtime_badge_size": list(CANVAS),
              "native_overlay_rectangle": [104, 105, 48, 38],
              "sources": sources[:3], "drawings": rows}
    (output / "catalog-review.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return result


def stage(output: Path, review: dict):
    from tools.LovePlusTitleGridArt import meta
    destination = ROOT/'unity-assets/bootstrap/LovePlusDemo/UI/FileSelectRedraw'
    sources = []
    for row in review['drawings']:
        target = destination/(row['drawing']+'.png')
        shutil.copyfile(output/target.name, target)
        meta(target.with_suffix('.png.meta'), texture=True)
        sources.append(dict(drawing=row['drawing'], resource='LovePlusDemo/UI/FileSelectRedraw/'+row['drawing'],
            source=review['sources'][0]['path'], source_sha256=review['sources'][0]['sha256'],
            png_sha256=row['sha256'], width=row['width'], height=row['height']))
    catalog = destination/'slot-numbers-catalog.json'
    catalog.write_text(json.dumps(dict(schema='loveplus-file-select-slot-numbers-v1', sources=sources,
        font_sha256=review['font']['sha256'], font_family=review['font']['family'],
        original_font_identity_recovered=False, review_status='pending-user-review'), ensure_ascii=False, indent=2)+'\n')
    meta(catalog.with_suffix('.json.meta'))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT / OUTPUT)
    parser.add_argument("--font", type=Path, default=DEFAULT_FONT)
    parser.add_argument("--stage", action="store_true", help="Stage the review candidate for local game rendering")
    args = parser.parse_args()
    result = build(args.output.resolve(), args.font.resolve())
    if args.stage: stage(args.output.resolve(), result)
    print(json.dumps(result, ensure_ascii=False, indent=2))
