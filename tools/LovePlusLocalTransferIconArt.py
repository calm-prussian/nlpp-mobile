"""Draw a monochrome phone-and-save-card bidirectional transfer icon (80x48 at 8x)."""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path
import shutil

from PIL import Image, ImageDraw

from tools.LovePlusTitleGridArt import checksum, meta

ROOT = Path(__file__).resolve().parents[1]
REVIEW = Path("Builds/tmp/local-transfer-icon")
DESTINATION = Path("unity-assets/bootstrap/LovePlusDemo/UI/DataManagementRedraw")
NAME = "DD_Data_iconLocalTransfer"

GRAY_HEX = "#a5a5a5"
INSET_HEX = "#b4b4b4"
GRAY = (165, 165, 165, 255)
INSET = (180, 180, 180, 255)
WHITE = (255, 255, 255, 255)


def svg_document() -> str:
    body = (
        f'<rect x="4.8" y="6.0" width="22.0" height="36.0" rx="3.0" fill="white" stroke="{GRAY_HEX}" stroke-width="1.85"/>'
        f'<rect x="7.8" y="11.4" width="16.0" height="23.6" rx="0.9" fill="white" stroke="{GRAY_HEX}" stroke-width="0.95"/>'
        f'<path d="M13.4 8.7 H18.2" fill="none" stroke="{GRAY_HEX}" stroke-width="1.15" stroke-linecap="round"/>'
        f'<circle cx="15.8" cy="38.5" r="1.25" fill="none" stroke="{GRAY_HEX}" stroke-width="1.0"/>'
        f'<path d="M32.0 19.2 H45.8 M42.3 15.8 L45.8 19.2 L42.3 22.6" fill="none" stroke="{GRAY_HEX}" stroke-width="1.9" stroke-linejoin="round" stroke-linecap="round"/>'
        f'<path d="M45.8 28.8 H32.0 M35.5 25.4 L32.0 28.8 L35.5 32.2" fill="none" stroke="{GRAY_HEX}" stroke-width="1.9" stroke-linejoin="round" stroke-linecap="round"/>'
        '<g transform="translate(50 -3)">'
        f'<path d="M4 14 H27 Q28.7 14 28.7 15.8 V19.7 Q28.7 20.6 26.8 20.6 V38 Q26.8 39.9 25.2 39.9 H4 Q2.1 39.9 2.1 37.9 V15.9 Q2.1 14 4 14 Z" fill="white" stroke="{GRAY_HEX}" stroke-width="1.9" stroke-linejoin="round" stroke-linecap="round"/>'
        f'<path d="M6.0 18.0 H23.5 V35.6 H8.1 Q6 35.6 6 33.4 Z" fill="white" stroke="{INSET_HEX}" stroke-width="0.95" stroke-linejoin="round" stroke-linecap="round"/>'
        f'<path d="M13.7 32.5 H17.1 L15.4 34.4 Z" fill="{GRAY_HEX}"/>'
        "</g>"
    )
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="80" height="48" viewBox="0 0 80 48">{body}</svg>\n'


def _quad_bezier(p0, p1, p2, steps=24):
    pts = []
    for i in range(1, steps + 1):
        t = i / steps
        mt = 1.0 - t
        pts.append((
            mt * mt * p0[0] + 2 * mt * t * p1[0] + t * t * p2[0],
            mt * mt * p0[1] + 2 * mt * t * p1[1] + t * t * p2[1],
        ))
    return pts


def _draw_round_polyline(draw: ImageDraw.ImageDraw, pts, color, width: float, closed=False):
    r = width * 0.5
    count = len(pts) if closed else len(pts) - 1
    for i in range(count):
        a = pts[i]
        b = pts[(i + 1) % len(pts)]
        dx, dy = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dy)
        if length > 1e-6:
            nx, ny = -dy / length * r, dx / length * r
            draw.polygon([(a[0] + nx, a[1] + ny), (b[0] + nx, b[1] + ny),
                          (b[0] - nx, b[1] - ny), (a[0] - nx, a[1] - ny)], fill=color)
    for x, y in pts:
        draw.ellipse((x - r, y - r, x + r, y + r), fill=color)


def _rounded_rect_points(x: float, y: float, w: float, h: float, r: float, steps=16):
    r = min(r, w * 0.5, h * 0.5)
    corners = [
        (x + w - r, y + r, -math.pi * 0.5, 0.0),
        (x + w - r, y + h - r, 0.0, math.pi * 0.5),
        (x + r, y + h - r, math.pi * 0.5, math.pi),
        (x + r, y + r, math.pi, math.pi * 1.5),
    ]
    pts = []
    for cx, cy, a0, a1 in corners:
        for i in range(steps + 1):
            a = a0 + (a1 - a0) * (i / steps)
            pts.append((cx + math.cos(a) * r, cy + math.sin(a) * r))
    return pts


def render_png() -> Image.Image:
    # Render at 8x8 = 64 px per logical unit (5120x3072) and box-filter 8x to 640x384
    # for exact 64-sample coverage anti-aliasing and pure grayscale pixels.
    ss = 64.0
    canvas = Image.new("RGBA", (int(80 * ss), int(48 * ss)), (0, 0, 0, 0))
    draw = ImageDraw.Draw(canvas)

    def S(pts):
        return [(x * ss, y * ss) for x, y in pts]

    # 1. Left smartphone
    phone_outer = S(_rounded_rect_points(4.8, 6.0, 22.0, 36.0, 3.0))
    draw.polygon(phone_outer, fill=WHITE)
    _draw_round_polyline(draw, phone_outer, GRAY, 1.85 * ss, closed=True)

    phone_screen = S(_rounded_rect_points(7.8, 11.4, 16.0, 23.6, 0.9))
    draw.polygon(phone_screen, fill=WHITE)
    _draw_round_polyline(draw, phone_screen, GRAY, 0.95 * ss, closed=True)

    # Earpiece slot & home circle
    _draw_round_polyline(draw, S([(13.4, 8.7), (18.2, 8.7)]), GRAY, 1.15 * ss)
    home_pts = [(15.8 + math.cos(a) * 1.25, 38.5 + math.sin(a) * 1.25)
                for a in (i * math.tau / 48 for i in range(48))]
    _draw_round_polyline(draw, S(home_pts), GRAY, 1.0 * ss, closed=True)

    # 2. Middle bidirectional horizontal transfer arrows
    _draw_round_polyline(draw, S([(32.0, 19.2), (45.8, 19.2)]), GRAY, 1.9 * ss)
    _draw_round_polyline(draw, S([(42.3, 15.8), (45.8, 19.2), (42.3, 22.6)]), GRAY, 1.9 * ss)

    _draw_round_polyline(draw, S([(45.8, 28.8), (32.0, 28.8)]), GRAY, 1.9 * ss)
    _draw_round_polyline(draw, S([(35.5, 25.4), (32.0, 28.8), (35.5, 32.2)]), GRAY, 1.9 * ss)

    # 3. Right save card: exact geometry of tools.LovePlusDataManagementArt.save_card(False) translated by (50, -3)
    tx, ty = 50.0, -3.0
    card_outer = [(4 + tx, 14 + ty), (27 + tx, 14 + ty)]
    card_outer += _quad_bezier((27 + tx, 14 + ty), (28.7 + tx, 14 + ty), (28.7 + tx, 15.8 + ty))
    card_outer.append((28.7 + tx, 19.7 + ty))
    card_outer += _quad_bezier((28.7 + tx, 19.7 + ty), (28.7 + tx, 20.6 + ty), (26.8 + tx, 20.6 + ty))
    card_outer.append((26.8 + tx, 38 + ty))
    card_outer += _quad_bezier((26.8 + tx, 38 + ty), (26.8 + tx, 39.9 + ty), (25.2 + tx, 39.9 + ty))
    card_outer.append((4 + tx, 39.9 + ty))
    card_outer += _quad_bezier((4 + tx, 39.9 + ty), (2.1 + tx, 39.9 + ty), (2.1 + tx, 37.9 + ty))
    card_outer.append((2.1 + tx, 15.9 + ty))
    card_outer += _quad_bezier((2.1 + tx, 15.9 + ty), (2.1 + tx, 14 + ty), (4 + tx, 14 + ty))
    card_outer_s = S(card_outer)
    draw.polygon(card_outer_s, fill=WHITE)
    _draw_round_polyline(draw, card_outer_s, GRAY, 1.9 * ss, closed=True)

    card_inset = [
        (6.0 + tx, 18.0 + ty),
        (23.5 + tx, 18.0 + ty),
        (23.5 + tx, 35.6 + ty),
        (8.1 + tx, 35.6 + ty),
    ]
    card_inset += _quad_bezier((8.1 + tx, 35.6 + ty), (6.0 + tx, 35.6 + ty), (6.0 + tx, 33.4 + ty))
    card_inset_s = S(card_inset)
    draw.polygon(card_inset_s, fill=WHITE)
    _draw_round_polyline(draw, card_inset_s, INSET, 0.95 * ss, closed=True)

    tri_s = S([(13.7 + tx, 32.5 + ty), (17.1 + tx, 32.5 + ty), (15.4 + tx, 34.4 + ty)])
    draw.polygon(tri_s, fill=GRAY)

    out = canvas.resize((640, 384), Image.Resampling.BOX)
    # Enforce exact monochrome RGB (r == g == b) for all non-transparent pixels.
    pixels = [
        (0, 0, 0, 0) if a == 0 else ((r + g + b) // 3, (r + g + b) // 3, (r + g + b) // 3, a)
        for r, g, b, a in out.getdata()
    ]
    out.putdata(pixels)
    return out


def build(stage: bool = False) -> dict:
    folder = ROOT / REVIEW
    folder.mkdir(parents=True, exist_ok=True)
    svg = folder / (NAME + ".svg")
    image_path = folder / (NAME + ".png")
    svg.write_text(svg_document(), encoding="utf-8")
    png = render_png()
    png.save(image_path, format="PNG")
    with Image.open(image_path) as check_im:
        assert check_im.mode == "RGBA" and check_im.size == (640, 384) and check_im.getbbox()
        assert all(r == g == b for r, g, b, a in check_im.getdata() if a)
    sha = checksum(image_path)
    if stage:
        output = ROOT / DESTINATION
        output.mkdir(parents=True, exist_ok=True)
        dest_png = output / image_path.name
        shutil.copyfile(image_path, dest_png)
        meta(dest_png.with_suffix(".png.meta"), texture=True)
    return dict(passed=True, candidate=str(image_path), staged=stage, sha256=sha)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--stage", action="store_true")
    print(json.dumps(build(parser.parse_args().stage), ensure_ascii=False, indent=2))
