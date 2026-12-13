#!/usr/bin/env python3
"""Generate canonical zero-copyright redraw specification tables for LovePlus Redraw Studio.

Produces:
  - tools/redraw-studio/spec/redraw-spec-v1.json  (machine source of truth)
  - tools/redraw-studio/spec/redraw-spec.csv      (UTF-8-BOM spreadsheet table for humans)

Zero copyrighted pixels, scripts, or local absolute paths are written to the spec.
"""
from __future__ import annotations

import csv
import io
import json
import os
from pathlib import Path
from typing import Any

from PIL import Image

REPO_ROOT = Path(__file__).resolve().parents[3]
SPEC_DIR = Path(__file__).resolve().parents[1] / "spec"


DEFAULT_PROMPTS: dict[str, str] = {
    "backgrounds": (
        "将这张 3DS 恋爱模拟游戏场景背景图进行高清重绘：严格保持原图构图、建筑透视、光影时段与色调氛围不变，"
        "向上下自然延展为 9:16 竖屏高清动画背景，线条干净细腻，色彩通透自然，无文字、无水印、无多余人物。"
    ),
    "event_sprites": (
        "将这张 3DS 恋爱模拟游戏事件 CG 进行高清重绘：严格保持人物五官、发型、表情、姿势、服装细节与画面构图忠于原图，"
        "自然适配竖屏构图，提升发丝、衣褶与背景光影质感，保持清爽日系赛璐璐动画插画风格，无文字、无水印。"
    ),
    "ui": (
        "将这张 3DS 游戏 UI 图标/界面贴图进行高清重绘：严格保持原图的形状轮廓、配色风格、画布留白比例与主体位置不变，"
        "矢量般清晰锐利，保留干净的透明背景（Alpha 通道），不要裁切边缘，不要添加多余装饰文字。"
    ),
}


def _read_lpar_image_size(rom_root: Path, entry: dict[str, Any]) -> tuple[int, int] | None:
    pack_rel = str(entry.get("pack", ""))
    if pack_rel.startswith("rom/"):
        pack_rel = pack_rel[4:]
    pfile = rom_root / pack_rel
    if not pfile.is_file():
        return None
    try:
        with pfile.open("rb") as fh:
            fh.seek(int(entry["offset"]))
            raw = fh.read(int(entry["length"]))
        with Image.open(io.BytesIO(raw)) as im:
            return int(im.width), int(im.height)
    except Exception:
        return None


def _read_image_pack_size(rom_root: Path, entry: dict[str, Any]) -> tuple[int, int] | None:
    pfile = rom_root / "images/all" / str(entry.get("pack", ""))
    if not pfile.is_file():
        return None
    try:
        with pfile.open("rb") as fh:
            fh.seek(int(entry["offset"]))
            raw = fh.read(int(entry["length"]))
        with Image.open(io.BytesIO(raw)) as im:
            return int(im.width), int(im.height)
    except Exception:
        return None


def build_spec(rom_root: Path, extra_root: Path, bootstrap_root: Path) -> dict[str, Any]:
    rom_idx = json.loads((rom_root / "rom-index.json").read_text(encoding="utf-8"))
    lpar_entries: dict[str, dict[str, Any]] = {e["resource"]: e for e in rom_idx.get("entries", [])}
    lpar_by_basename: dict[str, list[str]] = {}
    for res in lpar_entries:
        bn = res.rsplit("/", 1)[-1]
        lpar_by_basename.setdefault(bn, []).append(res)

    img_pack_entries: dict[str, dict[str, Any]] = {}
    img_pack_by_stem: dict[str, list[dict[str, Any]]] = {}
    img_idx_path = rom_root / "images/all/index.json"
    if img_idx_path.is_file():
        idoc = json.loads(img_idx_path.read_text(encoding="utf-8"))
        for e in idoc.get("entries", []):
            p = str(e.get("path", ""))
            img_pack_entries[p] = e
            img_pack_by_stem.setdefault(Path(p).stem, []).append(e)

    # ROM loose background & event sprite lookup
    bg_files: dict[str, str] = {}
    for sub in ("backgrounds/source_jpeg", "backgrounds/extra_source_jpeg"):
        d = rom_root / sub
        if d.is_dir():
            for p in sorted(d.rglob("*")):
                if p.is_file() and not p.name.startswith("."):
                    bg_files.setdefault(p.name, p.relative_to(rom_root).as_posix())

    ev_files: dict[str, str] = {}
    ev_dir = rom_root / "event_sprites"
    if ev_dir.is_dir():
        for p in sorted(ev_dir.rglob("*")):
            if p.is_file() and p.suffix.lower() in (".png", ".jpg", ".jpeg"):
                ev_files.setdefault(p.stem, p.relative_to(rom_root).as_posix())

    # Bootstrap HD UI catalogs
    hd_ui_catalog: dict[str, dict[str, Any]] = {}
    for cat_rel in (
        "LovePlusDemo/HighDefinition/UI/catalog.json",
        "LovePlusDemo/HighDefinition/UI/Schedule/catalog.json",
    ):
        cp = bootstrap_root / cat_rel
        if cp.is_file():
            doc = json.loads(cp.read_text(encoding="utf-8"))
            for e in doc.get("entries", []):
                hd_ui_catalog[str(e["highDefinition"])] = e

    # FoodHeaderArt -> FoodMenu original ROM resource mapping
    food_header_to_rom_res: dict[str, str] = {}
    fh_cat_p = bootstrap_root / "LovePlusDemo/UI/FoodHeaderArt/catalog.json"
    fm_cat_p = bootstrap_root / "LovePlusDemo/UI/FoodMenu/catalog.json"
    if fh_cat_p.is_file() and fm_cat_p.is_file():
        fh_doc = json.loads(fh_cat_p.read_text(encoding="utf-8"))
        fm_doc = json.loads(fm_cat_p.read_text(encoding="utf-8"))
        skins_by_idx = {int(s["textureIndex"]): s for s in fm_doc.get("skins", [])}
        for m in fh_doc.get("mapping", []):
            skin = skins_by_idx.get(int(m["index"]))
            if not skin:
                continue
            p_id = str(m.get("panel", ""))
            t_id = str(m.get("title", ""))
            if p_id and p_id not in food_header_to_rom_res and isinstance(skin.get("panel"), dict):
                food_header_to_rom_res[p_id] = str(skin["panel"].get("resource", ""))
            if t_id and t_id not in food_header_to_rom_res and isinstance(skin.get("title"), dict):
                food_header_to_rom_res[t_id] = str(skin["title"].get("resource", ""))

    # TitleGridRedraw explicit original ROM resource mapping
    title_grid_to_rom_res = {
        "Grid00": "LovePlusDemo/UI/Title/Backgrounds/BG00/C_com_bg_00_01",
        "Grid": "LovePlusDemo/UI/Title/Backgrounds/BG02/C_com_bg_07_01",
    }

    # Strict minimum long edge requirements enforced by Unity C# loaders
    strict_min_512_subs = {"ShopRedraw", "FoodHeaderArt"}

    items: list[dict[str, Any]] = []
    hd_root = extra_root / "HighDefinition"
    for p in sorted(hd_root.rglob("*")):
        if not p.is_file() or p.name.startswith(".") or p.suffix.lower() not in (".png", ".jpg", ".jpeg"):
            continue
        rel = p.relative_to(extra_root).as_posix()  # HighDefinition/...
        parts = rel.split("/")
        top_cat = parts[1]
        fmt = "jpg" if p.suffix.lower() in (".jpg", ".jpeg") else "png"

        with Image.open(p) as im:
            tgt_w, tgt_h = int(im.width), int(im.height)
            req_alpha = ("A" in im.getbands()) or ("transparency" in im.info)

        source_kind = "custom"
        source_path = ""
        source_name = ""
        src_w = 0
        src_h = 0
        tier = 1
        bounds: dict[str, Any] | None = None
        notes = ""
        category = ""
        subcategory = ""
        min_long_edge = max(64, min(256, max(tgt_w, tgt_h)))
        max_long_edge = max(tgt_w, tgt_h)
        aspect_tolerance = 0.02

        if top_cat == "Backgrounds":
            category = "backgrounds"
            subcategory = "Backgrounds"
            tier = 1
            min_long_edge = 512
            max_long_edge = 2048
            aspect_tolerance = 0.03
            src_rel = bg_files.get(p.name)
            if src_rel:
                source_kind = "rom_file"
                source_path = src_rel
                source_name = Path(src_rel).name
                with Image.open(rom_root / src_rel) as sim:
                    src_w, src_h = int(sim.width), int(sim.height)
            notes = "竖屏高清场景背景（推荐 941x1672，JPG 高画质）"

        elif top_cat == "EventSprites":
            category = "event_sprites"
            subcategory = "EventSprites"
            tier = 1
            min_long_edge = 384
            max_long_edge = 2048
            aspect_tolerance = 0.03
            src_rel = ev_files.get(p.stem)
            if src_rel:
                source_kind = "rom_file"
                source_path = src_rel
                source_name = Path(src_rel).name
                with Image.open(rom_root / src_rel) as sim:
                    src_w, src_h = int(sim.width), int(sim.height)
            else:
                notes = "特殊事件 CG（仅在部分版本 ROM 中存在对应原图）"
            if not notes:
                notes = "竖屏高清事件 CG（保持原人物构图与表情，JPG 高画质）"

        elif top_cat == "UI":
            category = "ui"
            subcategory = parts[2] if len(parts) >= 3 else "UI"
            hd_res = "LovePlusDemo/" + rel.rsplit(".", 1)[0]
            direct_res = "LovePlusDemo/" + "/".join(parts[1:]).rsplit(".", 1)[0]
            cat_entry = hd_ui_catalog.get(hd_res)

            # Resolve ROM source in priority order
            rom_res_id: str | None = None
            if cat_entry and cat_entry.get("resource") in lpar_entries:
                rom_res_id = str(cat_entry["resource"])
                tier = 2
                bounds = {
                    "sourceBounds": cat_entry.get("sourceBounds"),
                    "targetBounds": cat_entry.get("targetBounds"),
                }
            elif subcategory == "FoodHeaderArt" and p.stem in food_header_to_rom_res:
                cand = food_header_to_rom_res[p.stem]
                if cand in lpar_entries:
                    rom_res_id = cand
            elif subcategory == "TitleGridRedraw" and p.stem in title_grid_to_rom_res:
                cand = title_grid_to_rom_res[p.stem]
                if cand in lpar_entries:
                    rom_res_id = cand
            elif direct_res in lpar_entries:
                rom_res_id = direct_res
            elif p.stem in lpar_by_basename:
                cands = lpar_by_basename[p.stem]
                # Prefer candidate matching subcategory name
                rom_res_id = next((c for c in cands if subcategory.replace("Redraw", "") in c), cands[0])

            if rom_res_id is not None and rom_res_id in lpar_entries:
                source_kind = "rom_lpar"
                source_path = rom_res_id
                source_name = rom_res_id.rsplit("/", 1)[-1] + ".png"
                dims = _read_lpar_image_size(rom_root, lpar_entries[rom_res_id])
                if dims:
                    src_w, src_h = dims
            else:
                # Fallback: Schedule/catalog.json -> rom/images/all/index.json
                stem_lookup = cat_entry["resource"].rsplit("/", 1)[-1] if cat_entry else p.stem
                img_cands = img_pack_by_stem.get(stem_lookup) or img_pack_by_stem.get(p.stem)
                if img_cands:
                    chosen = img_cands[0]
                    source_kind = "rom_image_pack"
                    source_path = str(chosen["path"])
                    source_name = Path(source_path).name
                    dims = _read_image_pack_size(rom_root, chosen)
                    if dims:
                        src_w, src_h = dims
                    if cat_entry:
                        tier = 2
                        bounds = {
                            "sourceBounds": cat_entry.get("sourceBounds"),
                            "targetBounds": cat_entry.get("targetBounds"),
                        }
                else:
                    source_kind = "custom"
                    source_path = ""
                    source_name = ""
                    tier = 2
                    notes = "无 3DS 原图对应的自定义高清素材（可选自绘，留空时游戏使用内置回退渲染）"

            if subcategory in strict_min_512_subs:
                min_long_edge = 512
                max_long_edge = max(1088, max(tgt_w, tgt_h))
                aspect_tolerance = 0.015
                notes = f"Unity C# 严校验：必须严格等比（误差 <= 1.5%）且长边 >= 512px"
            elif subcategory == "TitleGridRedraw":
                min_long_edge = 512
                max_long_edge = 2048
                aspect_tolerance = 0.015
                notes = "标题网格背景（严格等比，推荐 1024x2048 / 1024x1024 邻近像素清晰边）"
            else:
                max_long_edge = max(1024, max(tgt_w, tgt_h))
                min_long_edge = max(16, min(128, max(tgt_w, tgt_h)))
                if not notes:
                    notes = "严格等比不裁边、保留透明通道" if tier == 2 else "UI 高清素材（等比不裁边、保留透明通道）"

        item_id = rel.rsplit(".", 1)[0]
        rec: dict[str, Any] = {
            "id": item_id,
            "category": category,
            "subcategory": subcategory,
            "tier": tier,
            "sourceKind": source_kind,
            "sourceName": source_name,
            "sourcePath": source_path,
            "sourceWidth": src_w,
            "sourceHeight": src_h,
            "targetName": p.name,
            "targetPath": rel,
            "targetWidth": tgt_w,
            "targetHeight": tgt_h,
            "minLongEdge": min_long_edge,
            "maxLongEdge": max_long_edge,
            "aspectTolerance": aspect_tolerance,
            "format": fmt,
            "requireAlpha": req_alpha,
            "notes": notes,
        }
        if bounds is not None:
            rec["bounds"] = bounds
        items.append(rec)

    by_cat: dict[str, int] = {}
    by_src_kind: dict[str, int] = {}
    for it in items:
        by_cat[it["category"]] = by_cat.get(it["category"], 0) + 1
        by_src_kind[it["sourceKind"]] = by_src_kind.get(it["sourceKind"], 0) + 1

    return {
        "schema": "loveplus-redraw-spec-v1",
        "resourceVersion": "1.0.0",
        "totalAssets": len(items),
        "categoryCounts": dict(sorted(by_cat.items())),
        "sourceKindCounts": dict(sorted(by_src_kind.items())),
        "defaultPrompts": DEFAULT_PROMPTS,
        "items": items,
    }


def write_spec_outputs(spec: dict[str, Any], out_dir: Path) -> tuple[Path, Path]:
    out_dir.mkdir(parents=True, exist_ok=True)
    json_path = out_dir / "redraw-spec-v1.json"
    json_path.write_text(json.dumps(spec, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    csv_path = out_dir / "redraw-spec.csv"
    fieldnames = [
        "id",
        "category",
        "subcategory",
        "tier",
        "source_kind",
        "source_name",
        "source_path",
        "source_resolution",
        "target_name",
        "target_path",
        "target_resolution",
        "min_long_edge",
        "max_long_edge",
        "format",
        "require_alpha",
        "aspect_tolerance",
        "notes",
    ]
    # UTF-8 with BOM so Excel on Windows/macOS opens Chinese text without mojibake
    with csv_path.open("w", encoding="utf-8-sig", newline="") as fh:
        writer = csv.DictWriter(fh, fieldnames=fieldnames)
        writer.writeheader()
        for it in spec["items"]:
            src_res = f"{it['sourceWidth']}x{it['sourceHeight']}" if it["sourceWidth"] > 0 else ""
            tgt_res = f"{it['targetWidth']}x{it['targetHeight']}"
            writer.writerow({
                "id": it["id"],
                "category": it["category"],
                "subcategory": it["subcategory"],
                "tier": it["tier"],
                "source_kind": it["sourceKind"],
                "source_name": it["sourceName"],
                "source_path": it["sourcePath"],
                "source_resolution": src_res,
                "target_name": it["targetName"],
                "target_path": it["targetPath"],
                "target_resolution": tgt_res,
                "min_long_edge": it["minLongEdge"],
                "max_long_edge": it["maxLongEdge"],
                "format": it["format"],
                "require_alpha": "yes" if it["requireAlpha"] else "no",
                "aspect_tolerance": it["aspectTolerance"],
                "notes": it["notes"],
            })
    return json_path, csv_path


def main() -> int:
    rom_root = REPO_ROOT / "resource/rom"
    extra_root = REPO_ROOT / "resource/extra"
    bootstrap_root = REPO_ROOT / "unity-assets/bootstrap"
    spec = build_spec(rom_root, extra_root, bootstrap_root)
    jp, cp = write_spec_outputs(spec, SPEC_DIR)
    print(f"Wrote {jp.relative_to(REPO_ROOT)} ({jp.stat().st_size // 1024} KiB)")
    print(f"Wrote {cp.relative_to(REPO_ROOT)} ({cp.stat().st_size // 1024} KiB)")
    print(f"Total: {spec['totalAssets']} | categories={spec['categoryCounts']} | sourceKinds={spec['sourceKindCounts']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
