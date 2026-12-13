#!/usr/bin/env python3
"""Build the complete unpacked BCLAN library for the Android debug player."""

from __future__ import annotations

import argparse
import json
import re
import shutil
from difflib import SequenceMatcher
from pathlib import Path
from typing import Any, BinaryIO


ROOT = Path(__file__).resolve().parents[1]
ANIMATION_ROOT = ROOT / "resource/ui/animations"
LAYOUT_ROOT = ROOT / "resource/ui/layouts"
TEXTURE_ROOT = ROOT / "resource/textures/converted"
OUTPUT = ROOT / "resource/ui/runtime/m8"
STORE_FILE_NAME = "ui-animation-assets.pack"
STORE_MAGIC = b"LOVEPLUS_UI_PACK_V2\n"
SUPPORTED_TAGS = ("CLPA", "CLVC", "CLVI", "CLTP")
SUPPORTED_CURVES = ("Constant", "Step", "Hermite")

# These three bindings were manually verified during M8. Other layouts use the
# material/texture-name match emitted by the BCLYT converter.
ALIASES_BY_LAYOUT = {
    "resource/ui/layouts/partition0/romfs/Image/Package_05237/Option/blyt/"
    "Pts_Opt_Gyr_Btn_ON.tclyt": {
        "Pic_Opt_Gyr_BtnA": "Opt_Gyro_Btn_A_A.png",
        "Pic_Opt_Gyr_BB": "Opt_Gyro_Btn_A_B.png",
        "Window_EfeC": "Opt_btn_Efe.png",
        "Window_EfeLT": "Opt_btn_Efe.png",
    },
    "resource/ui/layouts/partition0/romfs/Image/Package_05179/GirlsTalk/blyt/"
    "Pts_Txt_Box08.tclyt": {
        "Pic_TxtBox_c": "De_TextBox_c.png",
        "Pic_TxtBox_l": "De_TextBox_l.png",
        "Pic_TxtBox_r": "De_TextBox_r.png",
    },
}

KEY_RE = re.compile(r"\|'([^']+)':(?:\s*(.*))?$")
LIST_STRING_RE = re.compile(r"\|\s*\|?\s*\|?(\d+):\s*'([^']+)'$")
PANE_RE = re.compile(r"(pan1|pic1|wnd1|txt1|bnd1)-(.+)")
TAG_SUFFIX_RE = re.compile(r"_tag(?:_?act)?(?:_|$).*$", re.IGNORECASE)


class UiAnimationBuildError(ValueError):
    pass


def scalar(value: str) -> Any:
    value = value.strip()
    if value == "True":
        return True
    if value == "False":
        return False
    if value.startswith("'") and value.endswith("'"):
        return value[1:-1]
    try:
        return float(value) if "." in value else int(value)
    except ValueError:
        return value


def texture_for_material(
    material: str, textures: list[str], aliases: dict[str, str]
) -> str:
    clean = (material or "").strip()
    if not clean:
        return ""
    if clean in aliases:
        return aliases[clean]
    stems = {Path(name).stem: name for name in textures}
    if clean in stems:
        return stems[clean]
    # Title_BG decorative panes use Pic_bg_* material names while their
    # original BCLIMs use C_com_bg_*. Preserve the longest suffix so duplicate
    # panes such as Pic_bg_00_02_03 still bind C_com_bg_00_02.
    normalized = "C_com_" + clean[4:] if clean.startswith("Pic_") else clean
    normalized_candidates = sorted(stems, key=len, reverse=True)
    for stem in normalized_candidates:
        if normalized.startswith(stem):
            return stems[stem]
    candidates = sorted(stems, key=len, reverse=True)
    for stem in candidates:
        if clean.startswith(stem) or stem.startswith(clean):
            return stems[stem]
    return ""


def parse_tclyt(path: Path, aliases: dict[str, str] | None = None) -> dict[str, Any]:
    path = path.resolve()
    lines = path.read_text(encoding="utf-8").splitlines()
    width = height = None
    textures: list[str] = []
    in_texture_list = False
    panes: list[dict[str, Any]] = []
    current: dict[str, Any] | None = None
    current_depth = -1
    vertex_color_depth = -1
    vertex_color_prefix = ""
    pane_origin_depth = -1
    pane_origin_prefix = ""
    parents: list[str] = []

    for line in lines:
        depth = line.split("'", 1)[0].count("|")
        match = KEY_RE.search(line)
        key = match.group(1) if match else ""
        raw_value = (match.group(2) or "").strip() if match else ""
        if key == "screen-width":
            width = float(scalar(raw_value))
        elif key == "screen-height":
            height = float(scalar(raw_value))
        elif key == "file-names":
            in_texture_list = True
        elif key == "mat1":
            in_texture_list = False
        elif in_texture_list:
            item = LIST_STRING_RE.search(line)
            if item:
                textures.append(Path(item.group(2)).with_suffix(".png").name)

        pane_match = PANE_RE.fullmatch(key)
        if pane_match:
            current = {
                "name": pane_match.group(2),
                "type": pane_match.group(1),
                "parent": parents[-1] if parents else "",
                "visible": True,
                "alpha": 255,
                "color_r": 255,
                "color_g": 255,
                "color_b": 255,
                "color_a": 255,
                "color_tr_r": 255,
                "color_tr_g": 255,
                "color_tr_b": 255,
                "color_tr_a": 255,
                "color_bl_r": 255,
                "color_bl_g": 255,
                "color_bl_b": 255,
                "color_bl_a": 255,
                "color_br_r": 255,
                "color_br_g": 255,
                "color_br_b": 255,
                "color_br_a": 255,
                "origin_x": "Center",
                "origin_y": "Center",
                "parent_origin_x": "Center",
                "parent_origin_y": "Center",
                "x": 0.0,
                "y": 0.0,
                "z": 0.0,
                "rotation_z": 0.0,
                "scale_x": 1.0,
                "scale_y": 1.0,
                "width": 0.0,
                "height": 0.0,
                "material": "",
                "default_texture": "",
            }
            panes.append(current)
            current_depth = depth
            vertex_color_depth = -1
            vertex_color_prefix = ""
            pane_origin_depth = -1
            pane_origin_prefix = ""
            continue
        if key.startswith("pas1-"):
            parents.append(key[5:])
            current = None
            continue
        if key.startswith("pae1-"):
            name = key[5:]
            if name in parents:
                parents = parents[: parents.index(name)]
            current = None
            continue
        if current is None or depth != current_depth + 1 or not raw_value:
            vertex_prefixes = {
                "top-left-vtx-color": "color_",
                "top-right-vtx-color": "color_tr_",
                "bottom-left-vtx-color": "color_bl_",
                "bottom-right-vtx-color": "color_br_",
            }
            if current is not None and key in vertex_prefixes and \
                    depth == current_depth + 1:
                vertex_color_depth = depth
                vertex_color_prefix = vertex_prefixes[key]
            elif current is not None and key in ("origin", "parent-origin") and \
                    depth == current_depth + 1:
                pane_origin_depth = depth
                pane_origin_prefix = (
                    "origin_" if key == "origin" else "parent_origin_"
                )
            elif current is not None and vertex_color_depth >= 0 and \
                    depth == vertex_color_depth + 1 and raw_value:
                vertex_mapping = {
                    "RED": "r",
                    "GREEN": "g",
                    "BLUE": "b",
                    "ALPHA": "a",
                }
                if key in vertex_mapping:
                    current[vertex_color_prefix + vertex_mapping[key]] = scalar(raw_value)
            elif current is not None and pane_origin_depth >= 0 and \
                    depth == pane_origin_depth + 1 and key in ("x", "y") and raw_value:
                current[pane_origin_prefix + key] = scalar(raw_value)
            if vertex_color_depth >= 0 and depth <= vertex_color_depth and \
                    key not in vertex_prefixes:
                vertex_color_depth = -1
                vertex_color_prefix = ""
            if pane_origin_depth >= 0 and depth <= pane_origin_depth and \
                    key not in ("origin", "parent-origin"):
                pane_origin_depth = -1
                pane_origin_prefix = ""
            continue
        mapping = {
            "visible": "visible",
            "alpha": "alpha",
            "X-translation": "x",
            "Y-translation": "y",
            "Z-translation": "z",
            "Z-rotation": "rotation_z",
            "X-scale": "scale_x",
            "Y-scale": "scale_y",
            "width": "width",
            "height": "height",
            "material": "material",
        }
        if key in mapping:
            current[mapping[key]] = scalar(raw_value)

    if width is None or height is None or not panes:
        raise UiAnimationBuildError(f"Could not parse TCLYT layout: {path}")
    aliases = aliases or {}
    available = sorted(set(textures) | set(aliases.values()))
    for pane in panes:
        pane["default_texture"] = texture_for_material(
            str(pane["material"]), available, aliases
        )
    return {
        "schema": "loveplus-ui-layout-v1",
        "source": path.relative_to(ROOT).as_posix(),
        "canvas_width": width,
        "canvas_height": height,
        "textures": textures,
        "panes": panes,
    }


def inspect_animation(
    path: Path,
) -> tuple[dict[str, Any], list[str], list[str], int]:
    document = json.loads(path.read_text(encoding="utf-8"))
    pai = document["sections"]["pai1"]
    tags: set[str] = set()
    curves: set[str] = set()
    channels = 0
    for entry in pai["entries"]:
        for tag in entry["tags"]:
            tags.add(tag["tag"])
            for channel in tag["entries"]:
                curves.add(channel["curve_name"])
                channels += 1
    return document, sorted(tags), sorted(curves), channels


def compact_json(document: dict[str, Any]) -> bytes:
    return json.dumps(
        document,
        ensure_ascii=False,
        separators=(",", ":"),
        sort_keys=True,
    ).encode("utf-8")


def write_payload(stream: BinaryIO, payload: bytes) -> tuple[int, int]:
    offset = stream.tell()
    stream.write(payload)
    return offset, len(payload)


def animation_stem(path: Path) -> str:
    suffix = ".bclan.json"
    if not path.name.endswith(suffix):
        raise UiAnimationBuildError(f"Unexpected animation name: {path}")
    return path.name[: -len(suffix)]


def layout_candidates(animation: Path) -> list[Path]:
    relative = animation.relative_to(ANIMATION_ROOT)
    directory = LAYOUT_ROOT / relative.parent.parent / "blyt"
    return sorted(directory.glob("*.tclyt"))


def choose_layout(
    animation: Path,
    document: dict[str, Any],
    layout_info: dict[Path, dict[str, Any]],
) -> tuple[Path, str, float]:
    candidates = layout_candidates(animation)
    if not candidates:
        raise UiAnimationBuildError(f"No layout directory for {animation}")
    by_name = {value.stem.casefold(): value for value in candidates}
    stem = animation_stem(animation)
    normalized = TAG_SUFFIX_RE.sub("", stem)
    for name, match_type in ((stem, "exact"), (normalized, "tag-prefix")):
        match = by_name.get(name.casefold())
        if match is not None:
            return match, match_type, 1.0

    prefix_matches = [
        value for value in candidates if stem.casefold().startswith(value.stem.casefold() + "_")
    ]
    if prefix_matches:
        match = max(prefix_matches, key=lambda value: len(value.stem))
        return match, "name-prefix", 0.95

    targets = {
        str(entry.get("name", "")).strip()
        for entry in document["sections"]["pai1"]["entries"]
        if str(entry.get("name", "")).strip()
    }
    scored: list[tuple[int, float, int, str, Path]] = []
    for candidate in candidates:
        pane_names = layout_info[candidate.resolve()]["pane_names"]
        overlap = len(targets.intersection(pane_names))
        similarity = SequenceMatcher(
            None, normalized.casefold(), candidate.stem.casefold()
        ).ratio()
        scored.append(
            (overlap, similarity, -abs(len(normalized) - len(candidate.stem)), candidate.stem, candidate)
        )
    overlap, similarity, _, _, match = max(scored)
    score = overlap / max(1, len(targets))
    if overlap == 0:
        score = similarity * 0.5
    return match, "pane-overlap", round(score, 4)


def discover_sources() -> tuple[list[Path], list[Path], list[Path]]:
    layouts = sorted(path.resolve() for path in LAYOUT_ROOT.rglob("*.tclyt"))
    animations = sorted(path.resolve() for path in ANIMATION_ROOT.rglob("*.bclan.json"))
    # The M8 UI store mirrors partition0/romfs/Image.  Do not absorb the
    # separately generated model/weather tree at converted/converted, which is
    # not referenced by BCLYT and can otherwise make the UI contract depend on
    # whichever non-UI conversion jobs happened to run locally.
    textures = sorted(
        path.resolve() for path in (TEXTURE_ROOT / "partition0").rglob("*.png")
    )
    if not layouts or not animations or not textures:
        raise UiAnimationBuildError("Converted UI layout, animation, or texture sources are missing")
    return layouts, animations, textures


def build(output: Path = OUTPUT) -> dict[str, Any]:
    output = output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    layouts, animations, textures = discover_sources()
    store_path = output / STORE_FILE_NAME
    temporary_store = output / (STORE_FILE_NAME + ".tmp")
    rows: list[dict[str, Any]] = []
    texture_rows: list[dict[str, Any]] = []
    layout_info: dict[Path, dict[str, Any]] = {}
    match_counts: dict[str, int] = {}

    try:
        with temporary_store.open("wb") as store:
            store.write(STORE_MAGIC)
            for path in layouts:
                source = path.relative_to(ROOT).as_posix()
                document = parse_tclyt(path, ALIASES_BY_LAYOUT.get(source, {}))
                offset, length = write_payload(store, compact_json(document))
                layout_info[path] = {
                    "offset": offset,
                    "length": length,
                    "pane_count": len(document["panes"]),
                    "pane_names": {
                        str(value["name"]).strip() for value in document["panes"]
                    },
                    "source": source,
                }

            for path in animations:
                document, tags, curves, channel_count = inspect_animation(path)
                layout, match_type, match_score = choose_layout(path, document, layout_info)
                animation_offset, animation_length = write_payload(
                    store, compact_json(document)
                )
                info = layout_info[layout.resolve()]
                pai = document["sections"]["pai1"]
                relative = path.relative_to(ANIMATION_ROOT)
                stem = animation_stem(path)
                match_counts[match_type] = match_counts.get(match_type, 0) + 1
                rows.append(
                    {
                        "id": relative.as_posix(),
                        "display_name": stem,
                        "category": relative.parent.parent.name,
                        "source": path.relative_to(ROOT).as_posix(),
                        "layout_source": info["source"],
                        "layout_match": match_type,
                        "layout_match_score": match_score,
                        "texture_prefix": (
                            relative.parent.parent / "timg"
                        ).as_posix().rstrip("/") + "/",
                        "layout_offset": info["offset"],
                        "layout_length": info["length"],
                        "animation_offset": animation_offset,
                        "animation_length": animation_length,
                        "frame_count": int(pai["frame_size"]),
                        "loop": bool(pai["loop"]),
                        "pane_count": info["pane_count"],
                        "entry_count": len(pai["entries"]),
                        "channel_count": channel_count,
                        "tags": tags,
                        "curves": curves,
                        "unsupported_tags": sorted(set(tags) - set(SUPPORTED_TAGS)),
                        "unsupported_curves": sorted(
                            set(curves) - set(SUPPORTED_CURVES)
                        ),
                    }
                )

            for path in textures:
                offset = store.tell()
                with path.open("rb") as source_stream:
                    shutil.copyfileobj(source_stream, store, length=1024 * 1024)
                texture_rows.append(
                    {
                        "key": path.relative_to(TEXTURE_ROOT).as_posix(),
                        "offset": offset,
                        "length": store.tell() - offset,
                    }
                )
        temporary_store.replace(store_path)
    finally:
        temporary_store.unlink(missing_ok=True)

    catalog = {
        "schema": "loveplus-ui-animation-debug-catalog-v2",
        "store_file_id": "ui-animation-store",
        "store_magic": STORE_MAGIC.decode("ascii").strip(),
        "store_size": store_path.stat().st_size,
        "source_roots": [
            ANIMATION_ROOT.relative_to(ROOT).as_posix(),
            LAYOUT_ROOT.relative_to(ROOT).as_posix(),
            TEXTURE_ROOT.relative_to(ROOT).as_posix(),
        ],
        "animation_count": len(rows),
        "layout_count": len(layouts),
        "texture_count": len(texture_rows),
        "layout_match_counts": match_counts,
        "supported_tags": list(SUPPORTED_TAGS),
        "known_unsupported_tags": ["CLTS", "CLMC"],
        "supported_curves": list(SUPPORTED_CURVES),
        "samples": rows,
        "textures": texture_rows,
    }
    (output / "catalog.json").write_text(
        json.dumps(catalog, ensure_ascii=False, separators=(",", ":")) + "\n",
        encoding="utf-8",
    )
    return catalog


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, default=OUTPUT)
    args = parser.parse_args()
    try:
        catalog = build(args.output)
    except (OSError, ValueError, KeyError, json.JSONDecodeError) as error:
        print(f"error: {error}")
        return 1
    print(
        "LOVEPLUS_UI_ANIMATION_ALL_OK "
        f"animations={catalog['animation_count']} "
        f"layouts={catalog['layout_count']} textures={catalog['texture_count']} "
        f"bytes={catalog['store_size']}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
