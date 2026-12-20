"""Export zero-copyright semantic wardrobe and hairstyle catalog for AI Girlfriend Demo.

Reads FSP selector structure from unity_fashion_v1.json and original classification
tables in Assets/LovePlusRuntime/Runtime/StoryMode/ to produce deterministic,
zero-copyright runtime metadata at Assets/Resources/LovePlusAiWardrobeCatalog.json.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
FASHION_JSON = ROOT / "unity-assets/bootstrap/LovePlusDemo/Runtime/unity_fashion_v1.json"
STORY_DIR = ROOT / "Assets/LovePlusRuntime/Runtime/StoryMode"
DEFAULT_OUTPUT = ROOT / "Assets/Resources/LovePlusAiWardrobeCatalog.json"

GIRL_AXES = [
    (0, 0, "manaka", "爱花"),
    (1, 2, "rinko", "凛子"),
    (2, 1, "nene", "宁宁"),
]

STYLE_NAMES = {
    0: ("淑女", ["淑女", "清纯", "温柔", "优雅", "大小姐"]),
    1: ("休闲", ["休闲", "活力", "日常", "清爽", "运动感"]),
    2: ("时尚", ["时尚", "成熟", "酷帅", "干练", "潮流"]),
    3: ("华丽", ["华丽", "魅力", "性感", "约会盛装", "迷人"]),
    4: ("校园", ["校园", "学生", "制服", "学院"]),
}

PALETTE_NAMES = {
    1: ("暖色系", ["暖色", "明快", "红粉橙"]),
    2: ("清亮色", ["清亮", "冷色", "蓝白清爽"]),
    3: ("深色系", ["深色", "沉稳", "黑白深蓝"]),
    4: ("柔和色", ["柔和", "浅色", "淡雅米白"]),
}

SEASON_NAMES = {
    0: ("春装", ["春", "春季", "春装", "轻薄"]),
    1: ("夏装", ["夏", "夏季", "夏装", "清凉"]),
    2: ("秋装", ["秋", "秋季", "秋装", "层次"]),
    3: ("冬装", ["冬", "冬季", "冬装", "保暖", "大衣", "毛衣"]),
}

YUKATA_SELECTORS = {
    84, 85, 108, 109, 169, 170, 189, 190, 249, 250, 274, 275,
    395, 397, 411, 413, 426, 428,
    957, 958, 959, 960, 961, 974, 975, 976, 977, 978,
    991, 992, 993, 994, 995,
}
FESTIVAL_SPECIAL_SELECTORS = {86, 171, 251, 103, 185, 270, 101, 104, 194, 271}

SCHOOL_SPECIAL_LABELS = {
    # Manaka (story 0)
    77: ("冬季校服", "校服", ["校服", "冬装校服", "冬季制服", "水手服", "学校", "制服"]),
    78: ("夏季校服", "校服", ["校服", "夏装校服", "夏季制服", "短袖校服", "学校", "制服"]),
    81: ("校园外套搭配", "校服", ["校服", "外套", "冬季校服"]),
    106: ("学校体操服", "运动服", ["运动服", "体操服", "体育课", "运动"]),
    107: ("网球部运动服", "运动服", ["运动服", "网球服", "社团", "网球", "短裙运动装"]),
    115: ("社团训练运动服", "运动服", ["运动服", "网球服", "社团", "训练服"]),
    398: ("清爽运动装", "运动服", ["运动服", "休闲运动", "锻炼"]),
    486: ("开衫冬季校服", "校服", ["校服", "开衫", "毛衣校服", "秋冬校服", "制服"]),
    487: ("过渡季针织校服", "校服", ["校服", "针织", "毛衣", "春秋校服", "制服"]),
    488: ("春季毛衣校服", "校服", ["校服", "毛衣校服", "春装校服", "制服"]),
    489: ("秋季开衫校服", "校服", ["校服", "开衫校服", "秋装校服", "制服"]),
    # Rinko (story 1)
    160: ("冬季校服", "校服", ["校服", "冬装校服", "冬季制服", "学校", "制服"]),
    161: ("夏季校服", "校服", ["校服", "夏装校服", "夏季制服", "短袖校服", "学校", "制服"]),
    164: ("开衫校服搭配", "校服", ["校服", "开衫", "制服", "学院"]),
    165: ("休闲混搭校服", "校服", ["校服", "混搭", "连帽校服", "制服"]),
    166: ("校园大衣搭配", "校服", ["校服", "外套", "冬装校服"]),
    188: ("学校体操服", "运动服", ["运动服", "体操服", "体育课", "运动"]),
    196: ("轻便运动训练服", "运动服", ["运动服", "训练服", "体育", "运动"]),
    550: ("秋冬针织校服", "校服", ["校服", "针织", "毛衣校服", "秋冬校服", "制服"]),
    552: ("春季背心校服", "校服", ["校服", "背心校服", "春装校服", "制服"]),
    553: ("秋季开衫校服", "校服", ["校服", "开衫校服", "秋装校服", "制服"]),
    # Nene (story 2)
    242: ("冬季校服", "校服", ["校服", "冬装校服", "冬季制服", "学校", "制服"]),
    243: ("夏季校服", "校服", ["校服", "夏装校服", "夏季制服", "短袖校服", "学校", "制服"]),
    246: ("校园外套搭配", "校服", ["校服", "外套", "冬装校服"]),
    252: ("打工制服围裙", "礼服与特装", ["打工服", "餐厅制服", "围裙", "工作服", "特装"]),
    273: ("学校体操服", "运动服", ["运动服", "体操服", "体育课", "运动"]),
    281: ("轻便社团运动服", "运动服", ["运动服", "训练服", "运动"]),
    429: ("修身运动装", "运动服", ["运动服", "休闲运动", "锻炼"]),
    616: ("秋冬毛衣校服", "校服", ["校服", "毛衣校服", "秋冬校服", "制服"]),
    617: ("过渡季开衫校服", "校服", ["校服", "开衫", "春秋校服", "制服"]),
    618: ("春季针织校服", "校服", ["校服", "针织校服", "春装校服", "制服"]),
    619: ("秋季优雅校服", "校服", ["校服", "秋装校服", "制服"]),
}

HAIR_LENGTH_NAMES = {
    0: ("短发", ["短发", "清爽短发", "波波头", "短款"]),
    1: ("中发", ["中发", "及肩发", "中长发", "锁骨发"]),
    2: ("长发", ["长发", "及腰长发", "长款"]),
}

# Original style indices (field_02 in FSP hair table, StyleClasses in LovePlusLoverDateHair.cs).
HAIR_STYLE_DESCRIPTORS = {
    0: ("经典默认造型", "默认", ["默认", "招牌发型", "经典", "原版默认"]),
    1: ("自然披肩散发", "散发", ["散发", "披肩", "放下头发", "自然直发", "披发"]),
    2: ("甜美半扎发", "半扎发", ["半扎", "半扎发", "公主头", "温柔半披"]),
    3: ("清爽单马尾", "马尾", ["马尾", "单马尾", "高马尾", "扎马尾", "束发"]),
    4: ("柔顺微卷散发", "微卷", ["微卷", "卷发", "散发", "披肩卷发", "温柔"]),
    5: ("优雅盘发造型", "盘发", ["盘发", "丸子头", "挽发", "浴衣发型", "露颈"]),
    6: ("露额清爽盘发", "露额", ["露额", "露额头", "掀刘海", "盘发", "丸子头", "清爽"]),
    7: ("俏皮双马尾", "双马尾", ["双马尾", "双束发", "扎两个辫子", "可爱双马尾"]),
    8: ("低扎双束辫", "双马尾", ["低双马尾", "双辫", "编发", "麻花辫", "乖巧"]),
    9: ("成熟侧分卷发", "微卷", ["侧分", "大波浪", "卷发", "成熟散发", "披肩"]),
    13: ("温柔内扣散发", "散发", ["内扣", "散发", "顺直", "披肩"]),
    14: ("活力高束马尾", "马尾", ["高马尾", "马尾", "活力马尾", "束发"]),
    15: ("轻盈层次散发", "散发", ["层次散发", "轻盈", "自然披发", "散发"]),
    16: ("淑女微卷披发", "微卷", ["淑女卷发", "微卷", "披发", "柔和"]),
    17: ("侧扎俏皮马尾", "马尾", ["侧马尾", "歪马尾", "单边马尾", "可爱束发"]),
    18: ("甜美双侧束发", "双马尾", ["双马尾", "双侧扎发", "俏皮束发"]),
    19: ("浪漫波浪披发", "微卷", ["波浪卷", "微卷", "浪漫披发", "散发"]),
    20: ("利落束发造型", "马尾", ["利落马尾", "束发", "清爽扎发", "马尾"]),
    21: ("空气刘海柔顺发", "散发", ["空气刘海", "柔顺散发", "披肩", "乖巧"]),
    22: ("斜刘海气质披发", "散发", ["斜刘海", "偏分", "气质披发", "成熟"]),
    23: ("精致约会编盘发", "编发", ["编发", "约会发型", "盘发", "精致造型"]),
}

# Curated subset of LovePlusLoverClothingSelection.Decode(0..19, girl)
HAIR_COLOR_PRESETS = [
    {"kind": 0, "id": "color_00", "label": "自然原色", "tags": ["默认", "自然", "原色", "原本发色", "恢复发色"]},
    {"kind": 1, "id": "color_01", "label": "深邃乌黑", "tags": ["黑发", "黑色", "乌黑", "纯黑"]},
    {"kind": 7, "id": "color_07", "label": "自然深棕", "tags": ["深棕", "深褐", "黑茶色", "低调棕"]},
    {"kind": 8, "id": "color_08", "label": "温柔暖茶", "tags": ["茶色", "暖茶", "棕色", "栗茶"]},
    {"kind": 5, "id": "color_05", "label": "经典栗棕", "tags": ["栗色", "栗棕", "褐色", "巧克力棕"]},
    {"kind": 12, "id": "color_12", "label": "沉稳摩卡棕", "tags": ["摩卡", "灰棕", "冷棕"]},
    {"kind": 4, "id": "color_04", "label": "柔和奶茶棕", "tags": ["奶茶色", "浅棕", "米棕", "温柔浅色"]},
    {"kind": 2, "id": "color_02", "label": "轻盈亚麻金", "tags": ["亚麻", "亚麻色", "浅金棕", "日系浅发"]},
    {"kind": 3, "id": "color_03", "label": "明亮蜜糖金", "tags": ["金色", "金发", "蜜糖金", "亮金"]},
    {"kind": 10, "id": "color_10", "label": "微醺酒红棕", "tags": ["酒红", "红棕", "暗红", "红色"]},
    {"kind": 18, "id": "color_18", "label": "暖阳橘棕", "tags": ["橘色", "橙棕", "琥珀色"]},
    {"kind": 6, "id": "color_06", "label": "雾感银灰", "tags": ["银色", "灰色", "银灰", "雾灰"]},
]


def _parse_nightwear_selectors() -> dict[int, set[int]]:
    text = (STORY_DIR / "LovePlusLplusNightwearRows.Generated.cs").read_text(encoding="utf-8")
    arrays = re.findall(r"new int\[\]\s*\{\s*([^}]+)\}", text)
    result: dict[int, set[int]] = {0: set(), 1: set(), 2: set()}
    for girl in range(min(3, len(arrays))):
        nums = [int(x.strip()) for x in arrays[girl].split(",") if x.strip()]
        for i in range(0, len(nums), 8):
            result[girl].add(nums[i])
    return result


def _parse_swimsuit_selectors() -> dict[int, dict[int, int]]:
    text = (STORY_DIR / "LovePlusLoverSwimsuit.Generated.cs").read_text(encoding="utf-8")
    arrays = re.findall(r"new int\[\]\s*\{\s*([^}]+)\}", text)
    result: dict[int, dict[int, int]] = {0: {}, 1: {}, 2: {}}
    for girl in range(min(3, len(arrays))):
        nums = [int(x.strip()) for x in arrays[girl].split(",") if x.strip()]
        for i in range(0, len(nums), 5):
            kind, selector = nums[i], nums[i + 1]
            result[girl].setdefault(selector, kind)
    return result


def _parse_date_clothing_metadata() -> tuple[dict[int, dict], dict[tuple[int, int], set[int]]]:
    text = (STORY_DIR / "LovePlusLoverDateClothing.Generated.cs").read_text(encoding="utf-8")
    cand_matches = re.findall(
        r"new Candidate\((\d+),(\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),(-?\d+),",
        text,
    )
    candidates = []
    by_selector: dict[int, dict] = {}
    for m in cand_matches:
        vals = [int(x) for x in m]
        row = {
            "selector": vals[0],
            "variant": vals[1],
            "style": vals[2],
            "palette": vals[4],
            "type_field": vals[8],
            "body_type": vals[9],
            "body_style": vals[10],
            "leg_type": vals[11],
        }
        candidates.append(row)
        if vals[1] == 0 or vals[0] not in by_selector:
            by_selector.setdefault(vals[0], row)

    # Extract Lookup & Pools to map (girl, selector) -> seasons (0..3)
    lookup_match = re.search(r"Lookup\s*=\s*\{([^}]+)\}", text)
    pools_section = text[text.find("Pools"):] if "Pools" in text else ""
    pool_arrays = re.findall(r"new int\[\]\s*\{([^}]*)\}", pools_section)
    seasons_by_girl_sel: dict[tuple[int, int], set[int]] = {}
    if lookup_match and pool_arrays:
        lookup = [int(x.strip()) for x in lookup_match.group(1).split(",") if x.strip()]
        pools = [[int(x.strip()) for x in arr.split(",") if x.strip()] for arr in pool_arrays]
        for girl in range(3):
            for season in range(4):
                for slot in (0,):
                    for leg_type in range(-1, 4):
                        idx = ((girl * 4 + season) * 4 + slot) * 5 + leg_type + 1
                        if 0 <= idx < len(lookup) and 0 <= lookup[idx] < len(pools):
                            for cand_idx in pools[lookup[idx]]:
                                if 0 <= cand_idx < len(candidates):
                                    sel = candidates[cand_idx]["selector"]
                                    seasons_by_girl_sel.setdefault((girl, sel), set()).add(season)
    return by_selector, seasons_by_girl_sel


def _silhouette_for(cand: dict | None, record: dict) -> tuple[str, list[str]]:
    if record.get("type") == 3:
        return "外套叠穿", ["外套", "大衣", "叠穿"]
    if cand is None:
        if record.get("linked_leg_selector", -1) >= 0:
            return "套装搭配", ["套装", "整套穿搭"]
        return "上装搭配", ["日常上装", "私服"]
    body_type = cand["body_type"]
    leg_type = cand["leg_type"]
    if body_type == 0:
        if leg_type in (2, 3, 4):
            return "连体裤装", ["连体装", "裤装", "利落套装"]
        return "连衣裙", ["连衣裙", "洋装", "裙子", "一体裙"]
    if leg_type == 4:
        return "长裤穿搭", ["长裤", "裤装", "利落上衣配长裤"]
    if leg_type in (2, 3):
        return "短裤穿搭", ["短裤", "七分裤", "轻便裤装"]
    if leg_type == 1:
        return "中长裙穿搭", ["中裙", "长裙", "半身裙", "裙装"]
    return "短裙穿搭", ["短裙", "半身裙", "百褶裙", "裙装"]


def build_catalog(fashion_path: Path = FASHION_JSON) -> dict:
    doc = json.loads(fashion_path.read_text(encoding="utf-8"))
    res_by_sel = {r["selector"]: r for r in doc["resources"]}
    nightwear = _parse_nightwear_selectors()
    swimsuits = _parse_swimsuit_selectors()
    date_cands, seasons_map = _parse_date_clothing_metadata()

    outfits_by_girl: list[list[dict]] = []
    hairs_by_girl: list[list[dict]] = []

    for story_girl, char_axis, _, girl_cn in GIRL_AXES:
        character = next(c for c in doc["characters"] if c["character_axis"] == char_axis)

        # 1. Build Outfits
        cloth_records = [
            r for r in character["records"]
            if r["family"] == "cloth" and r["variant"] == 0 and r["selector"] >= 0
        ]
        cloth_records.sort(key=lambda r: r["selector"])
        girl_outfits: list[dict] = []
        label_counts: dict[str, int] = {}

        for rec in cloth_records:
            sel = int(rec["selector"])
            res = res_by_sel.get(sel)
            if not res or (not res.get("model_bases") and not res.get("portable_model_components")):
                continue

            tags: list[str] = []
            season_tag = "四季通用"
            style_name = "日常"

            if sel in SCHOOL_SPECIAL_LABELS:
                base_label, category, extra_tags = SCHOOL_SPECIAL_LABELS[sel]
                style_name = "校园" if category == "校服" else "运动"
                tags.extend(extra_tags)
                if "冬" in base_label or "秋冬" in base_label:
                    season_tag = "冬装"
                elif "夏" in base_label:
                    season_tag = "夏装"
                elif "春" in base_label:
                    season_tag = "春装"
                elif "秋" in base_label:
                    season_tag = "秋装"
            elif sel in nightwear[story_girl]:
                category = "居家睡衣"
                style_name = "居家"
                base_label = "居家睡衣" if sel < 300 else "休闲居家服"
                tags.extend(["睡衣", "居家服", "家居服", "房间穿搭", "休息穿搭", "宽松舒适"])
            elif sel in swimsuits[story_girl]:
                category = "泳装"
                season_tag = "夏装"
                sw_kind = swimsuits[story_girl][sel]
                if sw_kind == 1:
                    base_label = "连体泳装"
                    style_name = "运动"
                    tags.extend(["泳装", "泳衣", "连体泳衣", "学校泳装", "海边", "泳池"])
                else:
                    base_label = "分体比基尼泳装"
                    style_name = "华丽"
                    tags.extend(["泳装", "泳衣", "比基尼", "分体泳衣", "海边", "夏日海滩"])
            elif sel in YUKATA_SELECTORS:
                category = "浴衣与礼服"
                season_tag = "夏装"
                style_name = "淑女"
                base_label = "夏日祭典浴衣"
                tags.extend(["浴衣", "和服", "祭典", "花火大会", "传统服饰"])
            elif sel in FESTIVAL_SPECIAL_SELECTORS:
                category = "浴衣与礼服"
                style_name = "华丽"
                base_label = "特别演出礼服"
                tags.extend(["礼服", "演出服", "特装", "盛装", "派对", "节日装扮"])
            else:
                cand = date_cands.get(sel)
                seasons = sorted(seasons_map.get((story_girl, sel), set()))
                if seasons:
                    primary_season = seasons[0]
                    season_tag, s_tags = SEASON_NAMES[primary_season]
                    for s in seasons:
                        tags.extend(SEASON_NAMES[s][1])
                    category = season_tag
                else:
                    category = "日常私服"
                    tags.extend(["私服", "便服", "日常穿搭", "约会装"])

                s_code = cand["style"] if cand else -1
                if s_code in STYLE_NAMES:
                    style_name, st_tags = STYLE_NAMES[s_code]
                    tags.extend(st_tags)
                else:
                    style_name = "休闲"
                    tags.extend(["私服", "便服", "日常"])

                sil_name, sil_tags = _silhouette_for(cand, rec)
                tags.extend(sil_tags)

                pal_code = cand["palette"] if cand else 0
                pal_suffix = ""
                if pal_code in PALETTE_NAMES:
                    pal_label, pal_tags = PALETTE_NAMES[pal_code]
                    pal_suffix = "·" + pal_label
                    tags.extend(pal_tags)

                prefix = season_tag if category != "日常私服" else "日常"
                base_label = f"{prefix}{style_name}{sil_name}{pal_suffix}"
                tags.extend(["私服", "便服", "约会服"])

            count = label_counts.get(base_label, 0) + 1
            label_counts[base_label] = count
            final_label = base_label if count == 1 else f"{base_label} ({count})"

            dedup_tags = []
            for t in [category, style_name, season_tag, *tags]:
                if t and t not in dedup_tags:
                    dedup_tags.append(t)

            girl_outfits.append({
                "id": f"cloth_{sel:04d}",
                "selector": sel,
                "variant": 0,
                "label": final_label,
                "category": category,
                "style": style_name,
                "season": season_tag,
                "tags": dedup_tags,
            })

        outfits_by_girl.append(girl_outfits)

        # 2. Build Hairstyles (3 families x distinct loadable styles)
        hair_records = [
            r for r in character["records"]
            if r["family"] == "hair" and r["selector"] >= 0 and r.get("field_04") in (0, 1, 2)
        ]
        # Prefer lowest canonical style index for each (family, selector)
        hair_records.sort(key=lambda r: (r["field_04"], r["field_02"], r["selector"]))
        seen_hair: set[tuple[int, int]] = set()
        girl_hairs: list[dict] = []

        for rec in hair_records:
            sel = int(rec["selector"])
            family = int(rec["field_04"])
            style = int(rec["field_02"])
            if (family, sel) in seen_hair:
                continue
            res = res_by_sel.get(sel)
            if not res or not res.get("model_bases"):
                continue
            seen_hair.add((family, sel))

            len_name, len_tags = HAIR_LENGTH_NAMES[family]
            style_desc, group_name, style_tags = HAIR_STYLE_DESCRIPTORS.get(
                style, (f"造型款式 {style}", "造型", ["造型", "换发型"])
            )
            label = f"{len_name}·{style_desc}"
            dedup_tags = []
            for t in [len_name, group_name, *len_tags, *style_tags]:
                if t and t not in dedup_tags:
                    dedup_tags.append(t)

            girl_hairs.append({
                "id": f"hair_{family}_{style:02d}",
                "selector": sel,
                "family": family,
                "style": style,
                "length_label": len_name,
                "group": group_name,
                "label": label,
                "tags": dedup_tags,
            })

        # Order default family first or short->medium->long, style ascending
        girl_hairs.sort(key=lambda h: (h["family"], h["style"]))
        hairs_by_girl.append(girl_hairs)

    return {
        "schema": "loveplus-ai-wardrobe-catalog-v1",
        "outfits": outfits_by_girl,
        "hairstyles": hairs_by_girl,
        "hair_colors": HAIR_COLOR_PRESETS,
    }


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args()
    catalog = build_catalog()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(
        json.dumps(catalog, ensure_ascii=False, separators=(",", ":")) + "\n",
        encoding="utf-8",
    )
    counts = [len(x) for x in catalog["outfits"]]
    hcounts = [len(x) for x in catalog["hairstyles"]]
    print(f"Exported {args.output.name}: outfits={counts}, hairstyles={hcounts}, colors={len(catalog['hair_colors'])}")


if __name__ == "__main__":
    main()
