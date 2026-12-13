"""Stage original Myroom subpage titles and WEB service labels.

The WEB service picker belongs to Myroom, not the TOWANO.NET package. Keep
the recovered art under one external Unity import path, prefer the matching
translation patch, and preserve existing Unity .meta files on every run.
Generated textures and their manifest remain part of the resource handoff.
"""

from __future__ import annotations

import hashlib
import json
import shutil
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
TEXTURES = Path("resource/textures/converted/partition0/romfs/Image")
PATCH = Path("extracted/patch/Image")
OUTPUT = Path("unity-assets/content/LovePlusDemo/UI/MyroomSubpages")
RESOURCE = "LovePlusDemo/UI/MyroomSubpages/"

# Converted ROM package, matching patch package, folder and exact identities.
PACKAGES = (
    (5549, 5547, "MyroomHeader", (
        "web_toptex_RGBA4", "scd_toptex_RBGA4", "mail_toptex_RBGA4",
        "tel_toptex_RBGA4", "map_text_title_RGBA4", "map_toptex_01",
        "game_text_title_RGBA4", "album_top_tex", "mydata_toptex_RGBA4",
        *(f"mydata_toptex_{index:02d}" for index in range(1, 7)),
        "optn_tex_optionmenu_RGBA4",
        *(f"optn_tex_optionmenu_{index:02d}" for index in range(1, 6)),
    )),
    (5360, 5358, "Myroom", (
        "web_tex_net_RGBA4", "web_tex_watcher_RGBA4",
        "web_icon_net", "web_icon_watcher_RGBA4",
    )),
)


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def png_size(path: Path) -> tuple[int, int]:
    data = path.read_bytes()
    if len(data) < 24 or data[:8] != b"\x89PNG\r\n\x1a\n" or data[12:16] != b"IHDR":
        raise ValueError(f"Invalid PNG: {path}")
    width, height = struct.unpack_from(">II", data, 16)
    if width == 0 or height == 0:
        raise ValueError(f"Empty PNG dimensions: {path}")
    return width, height


def stage(root: Path = ROOT) -> dict:
    records = []
    sources = []
    # Preflight the entire input set before updating any installed asset.
    for package, patch_package, folder, names in PACKAGES:
        for name in names:
            original = root / TEXTURES / f"Package_{package:05d}" / folder / "timg" / f"{name}.png"
            patch = root / PATCH / f"Package_{patch_package:05d}" / folder / "timg" / f"{name}.png"
            source = patch if patch.is_file() else original
            if not source.is_file():
                raise FileNotFoundError(source)
            width, height = png_size(source)
            digest = sha256(source)
            target = root / OUTPUT / f"{name}.png"
            sources.append((source, target, digest))
            records.append(dict(name=f"{name}.png", resource=RESOURCE + name,
                                source=str(source.relative_to(root)), sha256=digest,
                                width=width, height=height))
    output = root / OUTPUT
    output.mkdir(parents=True, exist_ok=True)
    for source, target, digest in sources:
        if not target.is_file() or sha256(target) != digest:
            shutil.copyfile(source, target)
    manifest = dict(schema="loveplus-room-subpage-assets-v1", assets=records)
    manifest_path = output / "manifest.json"
    contents = json.dumps(manifest, ensure_ascii=False, indent=2) + "\n"
    if not manifest_path.is_file() or manifest_path.read_text(encoding="utf-8") != contents:
        manifest_path.write_text(contents, encoding="utf-8")
    return manifest


if __name__ == "__main__":
    result = stage()
    print(f"Staged {len(result['assets'])} original room subpage textures in {OUTPUT}")
