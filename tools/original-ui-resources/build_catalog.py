"""Index browser-previewable assets under extracted/partition0/romfs."""

import csv
import json
import struct
import sys
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict
from pathlib import Path
from urllib.parse import unquote, urlsplit

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
LAYOUT_ROOT = Path("extracted/partition0/romfs/Image")
EXTRACTED = ROOT / LAYOUT_ROOT
ROMFS = EXTRACTED.parent
sys.path.insert(0, str(HERE.parent))
from LovePlusModelCatalog import classify_name
from romfs_audio import scan_audio

IMAGE_SUFFIXES = {".png", ".jpg", ".jpeg"}
MODEL_SCOPES = {
    "character": "角色与服装",
    "character_accessory": "角色配饰",
    "environment": "地图与场景",
    "prop": "道具与食物",
    "sd_character": "SD 角色",
    "effect": "模型特效",
    "debug": "调试模型",
}
LOOSE_UI = {
    "Package_04080": "CommonButtons",
    "Package_04128": "DateHud",
    "Package_05350": "PresentWindow",
    "Package_05351": "Quiz",
    "Package_05352": "ShopPanel",
    "Package_05353": "DatePlay",
    "Package_05354": "MoveWindow",
    "Package_05355": "TalkWindow",
    "Package_05358": "ScreenDecor",
    "Package_05359": "UpdateButton",
    "Package_05377": "TripMenu",
    "Package_05678": "ShopPanel",
}
DATA_TAG = '<script id="catalog-data" type="application/json">'


def dimensions(path):
    with path.open("rb") as image:
        header = image.read(24)
    if header[:8] != b"\x89PNG\r\n\x1a\n" or header[12:16] != b"IHDR":
        raise ValueError(f"Invalid PNG header: {path}")
    return struct.unpack_from(">II", header, 16)


def family(category):
    if category.startswith("Tm_ExCard") or (
        category.startswith("Gallery_") and "Thumbnail" in category
    ):
        return "画廊缩略图"
    if category.startswith(("HV_", "G_M_", "G_R_", "G_N_")) or category in {"BG", "Eye", "Mouth"}:
        if category not in {"HV_SkipButton", "HV_Num"}:
            return "演出贴图"
    return "界面与控件"


def scan_models():
    models = []
    textures = set()
    excluded = {}
    for path in sorted(ROMFS.rglob("*.dae")):
        relative = path.relative_to(ROMFS).as_posix()
        try:
            root = ET.parse(path).getroot()
            if root.find(".//{*}scene/{*}instance_visual_scene") is None or not any(
                root.find(f".//{{*}}geometry/{{*}}mesh/{{*}}{primitive}") is not None
                for primitive in ("triangles", "polylist")
            ):
                raise ValueError("无可预览的场景网格")
            for image in root.findall(".//{*}library_images/{*}image/{*}init_from"):
                uri = urlsplit((image.text or "").strip())
                texture = (path.parent / unquote(uri.path)).resolve()
                if (uri.scheme or uri.netloc or uri.query or uri.fragment or
                    not texture.is_relative_to(ROMFS) or
                    texture.suffix.lower() not in IMAGE_SUFFIXES or not texture.is_file()):
                    raise ValueError("缺少同目录树内的预览贴图")
                textures.add(texture)
        except (ET.ParseError, OSError, ValueError) as error:
            excluded[relative] = str(error)
            continue
        kind = classify_name(path.stem)
        scope = MODEL_SCOPES.get(kind["domain"], "其他模型")
        character = {"manaka": "爱花", "rinko": "凛子", "nene": "宁宁"}.get(kind["character"])
        models.append([relative, scope, character or scope])
    return models, textures, excluded


def image_scope(path, model_textures, model_folders):
    parts = path.relative_to(ROMFS).parts
    package = parts[1] if len(parts) > 2 and parts[0] == "Image" else ""
    if package in {"Package_00000", "Package_00001", "Package_00002", "Package_05357"}:
        return "场景背景"
    if package == "Package_05349":
        return "壁纸"
    if package == "Package_00006":
        return "画廊大图"
    if package == "Package_05348":
        return "画廊缩略图"
    if path in model_textures or path.parent in model_folders or path.name.startswith("Textures__"):
        return "模型贴图"
    return "其他图片"


def main():
    audit = json.loads((HERE / "layout-texture-tables.json").read_text(encoding="utf-8"))
    if audit["errors"]:
        raise ValueError("The layout audit contains errors")
    layout_names = []
    table_refs = defaultdict(list)
    layout_folders = set()
    for layout_id, entry in enumerate(audit["layouts"]):
        layout = Path(entry["layout"]).relative_to(LAYOUT_ROOT)
        layout_names.append(layout.as_posix())
        folder = layout.parent.parent.as_posix()
        layout_folders.add(folder)
        for name in set(entry["textures"]):
            table_refs[name].append(layout_id)

    layout_ids = {path: index for index, path in enumerate(layout_names)}
    material_refs = defaultdict(list)
    with (HERE / "layout-material-texture.csv").open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            path = Path(row["layout"]).relative_to(LAYOUT_ROOT).as_posix()
            material_refs[row["texture"]].append([layout_ids[path], row["material"], row["panes"]])

    groups = []
    for folder in sorted(EXTRACTED.glob("Package_*/*/timg")):
        relative = folder.parent.relative_to(EXTRACTED).as_posix()
        category = folder.parent.name
        scope = family(category)
        if relative not in layout_folders and scope == "界面与控件" and category not in {
            "NCommonMSel", "InputCTexture", "InputNTexture"
        }:
            scope = "待判定贴图"
        group = texture_group(folder, category, scope, "bclim")
        if group:
            groups.append(group)
    for package, category in LOOSE_UI.items():
        group = texture_group(EXTRACTED / package, category, family(category), "texi")
        if group:
            groups.append(group)

    counts = Counter()
    families = Counter()
    source_types = Counter()
    missing_previews = []
    included_names = set()
    preview_paths = set()
    for folder, category, scope, extension, entries in groups:
        counts[category] += len(entries)
        families[scope] += len(entries)
        source_types[extension] += len(entries)
        for name, width, _ in entries:
            included_names.add(Path(name).with_suffix(".png").name)
            if width is None:
                missing_previews.append(f"{folder}/{name}")
            else:
                preview_paths.add(EXTRACTED / folder / Path(name).with_suffix(".png"))

    if not groups or any(name not in counts for name in ("Mail", "Myroom", "TalkWindow")):
        raise ValueError(f"Restore the original game textures under {EXTRACTED}")
    models, model_textures, excluded_models = scan_models()
    model_folders = {(ROMFS / path).parent for path, _, _ in models}
    images = []
    image_scopes = Counter(
        scope for _, _, scope, _, entries in groups for _, width, _ in entries if width is not None
    )
    for path in sorted(ROMFS.rglob("*")):
        if path.suffix.lower() not in IMAGE_SUFFIXES or path in preview_paths or not path.is_file():
            continue
        scope = image_scope(path, model_textures, model_folders)
        width, height = dimensions(path) if path.suffix.lower() == ".png" else (0, 0)
        relative = path.relative_to(ROMFS)
        images.append([relative.as_posix(), scope, path.parent.name, width, height])
        image_scopes[scope] += 1
    audio = scan_audio(ROMFS)
    data = {
        "groups": [
            [folder, category, scope, extension, [row for row in entries if row[1] is not None]]
            for folder, category, scope, extension, entries in groups
        ],
        "images": images,
        "models": models,
        "audio": audio,
        "layouts": layout_names,
        "tableRefs": {name: table_refs[name] for name in sorted(included_names & table_refs.keys())},
        "materialRefs": {name: material_refs[name] for name in sorted(included_names & material_refs.keys())},
    }
    summary = {
        "layouts": len(layout_names),
        "material_bindings": sum(map(len, material_refs.values())),
        "errors": audit["errors"],
        "original_textures": sum(counts.values()),
        "preview_textures": sum(counts.values()) - len(missing_previews),
        "categories": dict(sorted(counts.items())),
        "families": dict(families),
        "source_formats": dict(source_types),
        "originals_without_png_preview": sorted(missing_previews),
        "browser_assets": {
            "images": len(preview_paths) + len(images),
            "image_scopes": dict(image_scopes),
            "models": len(models),
            "model_scopes": dict(Counter(scope for _, scope, _ in models)),
            "excluded_models": excluded_models,
            "audio_scopes": dict(Counter(scope for _, scope, _ in audio["files"]) +
                                 Counter({"角色语音": len(audio["voices"])})),
        },
    }

    index = HERE / "index.html"
    prefix, tag, rest = index.read_text(encoding="utf-8").partition(DATA_TAG)
    _, end_tag, suffix = rest.partition("</script>")
    if not tag or not end_tag:
        raise ValueError("Catalog data block missing from index.html")
    payload = json.dumps(data, ensure_ascii=False, separators=(",", ":")).replace("<", "\\u003c")
    index.write_text(prefix + tag + "\n" + payload + "\n" + end_tag + suffix, encoding="utf-8")
    (HERE / "summary.json").write_text(
        json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    print(f"{summary['original_textures']:,} originals in {len(groups)} folders")
    print(dict(families), dict(source_types))
    print(f"{len(missing_previews)} originals without sibling PNG previews")
    print(f"{len(preview_paths) + len(images):,} browser images, {len(models):,} DAE previews")
    print(f"{len(audio['files']) + len(audio['voices']):,} on-demand WAV previews")


def texture_group(folder, category, scope, extension):
    relative = folder.relative_to(EXTRACTED)
    entries = []
    for source in sorted(folder.glob(f"*.{extension}")):
        png = source.with_suffix(".png")
        width, height = dimensions(png) if png.is_file() else (None, None)
        entries.append([source.name, width, height])
    if entries:
        return [relative.as_posix(), category, scope, extension, entries]
    return None


if __name__ == "__main__":
    main()
