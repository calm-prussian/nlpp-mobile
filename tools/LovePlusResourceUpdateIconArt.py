"""Draw a monochrome folder-to-phone resource update icon (80x48 at 8x, pure line art)."""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path
import shutil

from PIL import Image, ImageDraw

from tools.LovePlusTitleGridArt import checksum, meta

ROOT = Path(__file__).resolve().parents[1]
REVIEW = Path("Builds/tmp/resource-update-icon")
DESTINATION = Path("unity-assets/bootstrap/LovePlusDemo/UI/DataManagementRedraw")
NAME = "DD_Data_iconResourceUpdate"

GRAY_HEX = "#a5a5a5"
INSET_HEX = "#b4b4b4"
GRAY = (165, 165, 165, 255)
INSET = (180, 180, 180, 255)
WHITE = (255, 255, 255, 255)


def svg_document() -> str:
    # Left folder + center single arrow + right smartphone (exact phone geometry from DD_Data_iconLocalTransfer).
    body = (
        f'<path d="M5.0 11.2 H13.6 Q15.0 11.2 15.9 12.4 L17.3 14.4 H30.2 Q32.4 14.4 32.4 16.6 V35.8 Q32.4 38.0 30.2 38.0 H5.0 Q2.8 38.0 2.8 35.8 V13.4 Q2.8 11.2 5.0 11.2 Z" fill="white" stroke="{GRAY_HEX}" stroke-width="1.85" stroke-linejoin="round" stroke-linecap="round"/>'
        f'<path d="M3.4 18.8 H31.8" fill="none" stroke="{INSET_HEX}" stroke-width="1.0" stroke-linecap="round"/>'
        f'<path d="M37.0 24.0 H48.0 M44.4 20.4 L48.0 24.0 L44.4 27.6" fill="none" stroke="{GRAY_HEX}" stroke-width="1.9" stroke-linejoin="round" stroke-linecap="round"/>'
        '<g transform="translate(48.4 0)">'
        f'<rect x="4.8" y="6.0" width="22.0" height="36.0" rx="3.0" fill="white" stroke="{GRAY_HEX}" stroke-width="1.85"/>'
        f'<rect x="7.8" y="11.4" width="16.0" height="23.6" rx="0.9" fill="white" stroke="{GRAY_HEX}" stroke-width="0.95"/>'
        f'<path d="M13.4 8.7 H18.2" fill="none" stroke="{GRAY_HEX}" stroke-width="1.15" stroke-linecap="round"/>'
        f'<circle cx="15.8" cy="38.5" r="1.25" fill="none" stroke="{GRAY_HEX}" stroke-width="1.0"/>'
        "</g>"
    )
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="80" height="48" viewBox="0 0 80 48">{body}</svg>\n'


def _quad_bezier(p0, p1, p2, steps=20):
    pts = []
    for i in range(1, steps + 1):
        t = i / steps
        mt = 1.0 - t
        pts.append((
            mt * mt * p0[0] + 2 * mt * t * p1[0] + t * t * p2[0],
            mt * mt * p0[1] + 2 * mt * t * p1[1] + t * t * p2[1],
        ))
    return pts


def _draw_round_polyline(draw: ImageDraw.ImageDraw, pts, color, width: float, closed: bool = False):
    r = width * 0.5
    count = len(pts) if closed else len(pts) - 1
    for i in range(count):
        a = pts[i]
        b = pts[(i + 1) % len(pts)]
        dx, dy = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dy)
        if length > 1e-6:
            nx, ny = -dy / length * r, dx / length * r
            draw.polygon(
                [(a[0] + nx, a[1] + ny), (b[0] + nx, b[1] + ny),
                 (b[0] - nx, b[1] - ny), (a[0] - nx, a[1] - ny)],
                fill=color,
            )
    for x, y in pts:
        draw.ellipse((x - r, y - r, x + r, y + r), fill=color)


def _rounded_rect_points(x: float, y: float, w: float, h: float, r: float, steps: int = 16):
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
    # 64x supersampled monochrome rendering box-filtered to 640x384 (matching DD_Data_iconLocalTransfer).
    ss = 64.0
    canvas = Image.new("RGBA", (int(80 * ss), int(48 * ss)), (0, 0, 0, 0))
    draw = ImageDraw.Draw(canvas)

    def S(pts):
        return [(x * ss, y * ss) for x, y in pts]

    # 1. Left monochrome line-art folder (with clean top-left tab and subtle front-flap seam)
    folder = [(5.0, 11.2), (13.6, 11.2)]
    folder += _quad_bezier((13.6, 11.2), (15.0, 11.2), (15.9, 12.4))
    folder.append((17.3, 14.4))
    folder.append((30.2, 14.4))
    folder += _quad_bezier((30.2, 14.4), (32.4, 14.4), (32.4, 16.6))
    folder.append((32.4, 35.8))
    folder += _quad_bezier((32.4, 35.8), (32.4, 38.0), (30.2, 38.0))
    folder.append((5.0, 38.0))
    folder += _quad_bezier((5.0, 38.0), (2.8, 38.0), (2.8, 35.8))
    folder.append((2.8, 13.4))
    folder += _quad_bezier((2.8, 13.4), (2.8, 11.2), (5.0, 11.2))
    folder_s = S(folder)
    draw.polygon(folder_s, fill=WHITE)
    _draw_round_polyline(draw, folder_s, GRAY, 1.85 * ss, closed=True)
    _draw_round_polyline(draw, S([(3.6, 18.8), (31.6, 18.8)]), INSET, 1.0 * ss)

    # 2. Middle transfer arrow (folder -> phone)
    _draw_round_polyline(draw, S([(37.0, 24.0), (48.0, 24.0)]), GRAY, 1.9 * ss)
    _draw_round_polyline(draw, S([(44.4, 20.4), (48.0, 24.0), (44.4, 27.6)]), GRAY, 1.9 * ss)

    # 3. Right smartphone: exact geometry of DD_Data_iconLocalTransfer phone translated by tx = 48.4
    tx = 48.4
    phone_outer = S(_rounded_rect_points(4.8 + tx, 6.0, 22.0, 36.0, 3.0))
    draw.polygon(phone_outer, fill=WHITE)
    _draw_round_polyline(draw, phone_outer, GRAY, 1.85 * ss, closed=True)

    phone_screen = S(_rounded_rect_points(7.8 + tx, 11.4, 16.0, 23.6, 0.9))
    draw.polygon(phone_screen, fill=WHITE)
    _draw_round_polyline(draw, phone_screen, GRAY, 0.95 * ss, closed=True)

    _draw_round_polyline(draw, S([(13.4 + tx, 8.7), (18.2 + tx, 8.7)]), GRAY, 1.15 * ss)
    home_pts = [
        (15.8 + tx + math.cos(a) * 1.25, 38.5 + math.sin(a) * 1.25)
        for a in (i * math.tau / 48 for i in range(48))
    ]
    _draw_round_polyline(draw, S(home_pts), GRAY, 1.0 * ss, closed=True)

    out = canvas.resize((640, 384), Image.Resampling.BOX)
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
