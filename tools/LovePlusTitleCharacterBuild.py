#!/usr/bin/env python3
"""Build title UI and the legacy (incorrect) SD-motion portrait experiment.

The character assembly is NOT the original TitleGirl playback contract. It
mixes normal heroine models with SD motions and mislabels Rinko/Nene packages.
See LovePlusTitleNativeAudit.py and title-girl-playback-codebin-20260929.md.
The UI layout/animation extraction remains independently useful.
"""

from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
from typing import Optional, Sequence

import LovePlusCharacterAssembler as assembler
from LovePlusUiAnimationBuild import parse_tclyt
from LovePlusBclytPreview import parse_bclyt


TITLE_GIRLS = (
    ("manaka", 3631, 0),
    ("nene", 3633, 1),
    ("rinko", 3632, 2),
)

TITLE_BACKGROUNDS = (
    (0, 5518),
    (2, 5520),
    (5, 5523),
    (7, 5525),
    (9, 5527),
    (10, 5528),
    (11, 5529),
    (12, 5530),
)

TITLE_LAYOUT_ROOT = Path(
    "partition0/romfs/Image/Package_05251/Title/blyt"
)
TITLE_ANIMATION_ROOT = Path(
    "partition0/romfs/Image/Package_05251/Title/anim"
)
TITLE_LOGO_ALIASES = {
    "Pic_Tit01_01": "Title_Logo01_01.png",
    "Pic_Tit01_02": "Title_Logo01_02.png",
    "Pic_Tit01_03": "Title_Logo01_03.png",
    # The source title has six panes but only five glyph textures:
    # ラ / ブ / プ / ス / +. The second ラ reuses texture 01.
    "Pic_Tit01_04": "Title_Logo01_01.png",
    "Pic_Tit01_05": "Title_Logo01_04.png",
    "Pic_Tit01_06": "Title_Logo01_05.png",
    "Pic_Tit01_Efe01": "Title_Logo01_05.png",
    "Pic_Tit01_Efe02": "Title_Logo01_05.png",
    "Pic_Tit02": "Title_Logo02.png",
    "Pic_Tit02_01": "Title_Logo02_01.png",
    "Pic_Tit02_W": "Title_Logo02_W.png",
    "Pic_Tit03": "Title_Logo03.png",
    "Pic_Tit03_Efe01": "Title_Logo03.png",
    "Pic_Tit03_Efe02": "Title_Logo03.png",
}
TITLE_COMMON_ROOT = Path(
    "partition0/romfs/Image/Package_05531/Title_BG"
)
TITLE_MARK_ALIASES = {
    **{
        f"Pic_Tit_HM_{variant:02d}": f"Title_back_H_mark_{variant:02d}.png"
        for variant in range(5)
    },
    **{
        f"Pic_Tit_HM_{variant:02d}_{copy:02d}":
            f"Title_back_H_mark_{variant:02d}.png"
        for variant in range(5)
        for copy in range(1, 8)
    },
}


class FormatError(ValueError):
    pass


def parse_title_layout(path: Path, aliases: dict[str, str] | None = None) -> dict:
    """Keep converted geometry, but bind textures by the original material index."""
    layout = parse_tclyt(path, aliases)
    relative = Path(*path.parts[path.parts.index("partition0"):]).with_suffix(".bclyt")
    original_path = Path(__file__).resolve().parents[1] / "extracted" / relative
    binary = original_path.read_bytes()
    original = parse_bclyt(binary)
    original_panes = {pane["name"]: pane for pane in original["panes"]}
    for pane in layout["panes"]:
        source = original_panes[pane["name"]]
        pane["inherit_alpha"] = source["inherit_alpha"]
        # The intermediate TCLYT exporter labels some center origins as Up.
        # Keep the native base-position byte as the authority for quad pivots.
        pane["origin_x"] = ("Left", "Center", "Right")[source["origin_x"]]
        pane["origin_y"] = ("Up", "Center", "Down")[source["origin_y"]]
        if pane["type"] != "pic1":
            continue
        pane["uvs"] = [value for point in source["uvs"] for value in point]
        material = original["materials"][source["material"]]
        maps = material["maps"]
        pane["default_texture"] = Path(maps[0]["texture"]).with_suffix(".png").name if maps else ""
    layout["source_bclyt"] = relative.as_posix()
    layout["source_bclyt_sha256"] = hashlib.sha256(binary).hexdigest()
    return layout


def title_acts(directory: Path, layout_name: str) -> dict:
    return {path.name.split("_Tag_Act", 1)[1].split(".", 1)[0]:
            json.loads(path.read_text(encoding="utf-8"))
            for path in sorted(directory.glob(layout_name + "_Tag_Act*.bclan.json"))}


def read_manifest(path: Path, character: str) -> dict:
    value = json.loads(path.read_text(encoding="utf-8"))
    if (
        not isinstance(value, dict)
        or value.get("schema") != "loveplus-assembled-character-v1"
        or value.get("character") != character
    ):
        raise FormatError(f"{path} is not the {character} assembled-character manifest")
    return value


def resolved(manifest_path: Path, value: str) -> Path:
    return (manifest_path.parent / value).resolve()


def title_motions(package_root: Path, package_id: int, residue: int) -> list[Path]:
    package = package_root / f"Package_{package_id:05d}"
    loops = sorted(package.glob("sd_loop_*.mot"))
    acts = sorted(package.glob("sd_act_*.mot"))
    motions = loops + acts
    expected_loops = [100 + residue + 3 * index for index in range(6)]
    expected_acts = [200 + residue + 3 * index for index in range(10)]
    expected = {
        *(f"sd_loop_{value}.mot" for value in expected_loops),
        *(f"sd_act_{value}.mot" for value in expected_acts),
    }
    actual = {path.name for path in motions}
    if actual != expected:
        missing = sorted(expected - actual)
        extra = sorted(actual - expected)
        raise FormatError(
            f"Package_{package_id:05d} TitleGirl closure mismatch: "
            f"missing={missing}, extra={extra}"
        )
    return motions


def build_character(
    character: str,
    package_id: int,
    residue: int,
    model_root: Path,
    package_root: Path,
    output_root: Path,
) -> dict:
    character_root = model_root / character
    baseline_path = character_root / f"{character}_opening_presentation_animated.manifest.json"
    baseline = read_manifest(baseline_path, character)
    motions = title_motions(package_root, package_id, residue)

    components: list[tuple[str, Path]] = []
    for component in baseline.get("components", []):
        dae = resolved(baseline_path, str(component["dae"]))
        if not dae.is_file() or not dae.with_suffix(".bone").is_file():
            raise FormatError(f"TitleGirl component is missing: {dae}")
        components.append((str(component["role"]), dae.with_suffix("")))

    character_output = output_root / character
    character_output.mkdir(parents=True, exist_ok=True)
    output = character_output / f"{character}_title_presentation_animated.glb"
    report = character_output / f"{character}_title_presentation_animated.report.json"
    manifest = character_output / f"{character}_title_presentation_animated.manifest.json"
    argv = ["build"]
    for role, base in components:
        argv.extend(("--component", f"{role}={base}"))
    argv.extend(
        (
            "--character",
            character,
            "--mot",
            str(motions[0]),
            "--merge-active-skeletons",
            "--allow-partial-animation",
            "--output",
            str(output),
            "--report",
            str(report),
            "--manifest",
            str(manifest),
        )
    )
    for source, target in sorted(
        baseline.get("skeleton", {}).get("bone_id_aliases", {}).items(),
        key=lambda item: int(item[0]),
    ):
        argv.extend(("--bone-alias", f"{source}:{target}"))
    for motion in motions[1:]:
        argv.extend(("--additional-mot", str(motion)))
    if assembler.main(argv) != 0:
        raise FormatError(f"{character} TitleGirl assembly failed")
    return {
        "character": character,
        "package_id": package_id,
        "motion_residue": residue,
        "loop_clips": [path.stem for path in motions if path.stem.startswith("sd_loop_")],
        "act_clips": [path.stem for path in motions if path.stem.startswith("sd_act_")],
        "glb": str(output),
    }


def build_title_backgrounds(layout_root: Path, animation_root: Path) -> list[dict]:
    rows = []
    for variant, package_id in TITLE_BACKGROUNDS:
        relative = Path("partition0/romfs/Image") / f"Package_{package_id:05d}"
        layouts = list((layout_root / relative).rglob(
            f"Pts_C_Title_Bg{variant:02d}.tclyt"
        ))
        animations = list((animation_root / relative).rglob(
            f"Pts_C_Title_Bg{variant:02d}_Tag_Act00.bclan.json"
        ))
        if len(layouts) != 1 or len(animations) != 1:
            raise FormatError(
                f"Title_BG{variant:02d} layout/animation closure is not unique"
            )
        layout = parse_title_layout(layouts[0])
        #16afe4 attaches the shared Pts layout to this original right-screen
        #wrapper. Rotate the physical display upright once; its -90 degree
        #wrapper then cancels that rotation, preserving top/bottom coloring.
        wrapper_path = layouts[0].parent / "Lyt_Title_bg01.tclyt"
        wrapper = next(pane for pane in parse_tclyt(wrapper_path)["panes"]
                       if pane["name"] == "Pos_Tit_Bg_01")
        rows.append(
            {
                "variant": variant,
                "package_id": package_id,
                "x": -wrapper["y"],
                "y": wrapper["x"],
                "rotation_z": wrapper["rotation_z"] + 90.0,
                "layout": layout,
                "animation": json.loads(animations[0].read_text(encoding="utf-8")),
            }
        )
    return rows


def build_title_common_background(layout_root: Path, animation_root: Path) -> dict:
    layout_directory = layout_root / TITLE_COMMON_ROOT / "blyt"
    animation_directory = animation_root / TITLE_COMMON_ROOT / "anim"

    def component(
        name: str,
        layout_name: str,
        animation_name: str,
        aliases: dict[str, str],
        x: float = 0.0,
        y: float = 0.0,
        rotation_z: float = 0.0,
    ) -> dict:
        return {
            "name": name,
            "x": x,
            "y": y,
            "rotation_z": rotation_z,
            "layout": parse_title_layout(layout_directory / layout_name, aliases),
            "animation": json.loads(
                (animation_directory / animation_name).read_text(encoding="utf-8")
            ),
            "acts": title_acts(animation_directory, Path(layout_name).stem),
        }

    horizontal_line = component(
        "horizontal-line",
        "Pts_C_Title_Hline.tclyt",
        "Pts_C_Title_Hline_Tag_Act02.bclan.json",
        {"Pic_Tit_back_WL": "Title_back_W_line.png"},
        rotation_z=-90.0,
    )
    vertical_line = component(
        "vertical-line",
        "Pts_C_Title_Vline.tclyt",
        "Pts_C_Title_Vline_Tag_Act02.bclan.json",
        {"Pic_Tit_back_WLv": "Title_back_W_line.png"},
        rotation_z=-90.0,
    )
    # This source vertical pane becomes the horizontal white strip after its
    # clockwise turn. Reduce its source X extent so the final strip is visibly
    # narrower than the 94px-wide vertical strip while preserving Act02's
    # original 20-frame reveal curve.
    horizontal_bar_source_width = 80.0
    horizontal_bar_original_width = 106.0
    for pane in vertical_line["layout"]["panes"]:
        if pane["name"] == "Pic_Tit_back_WLv":
            pane["width"] = horizontal_bar_source_width
    for act in [vertical_line["animation"], *vertical_line["acts"].values()]:
        for entry in act["sections"]["pai1"]["entries"]:
            for tag in entry.get("tags", []):
                for channel in tag.get("entries", []):
                    if channel.get("target_name") == "SizeX":
                        for keyframe in channel.get("keyframes", []):
                            keyframe["value"] *= horizontal_bar_source_width / horizontal_bar_original_width

    return {
        # Act02 is the original 20-frame zero-to-one reveal for each line.
        "horizontal_line": horizontal_line,
        "vertical_line": vertical_line,
        # Keep the recovered X-scrolling mark strip horizontal in the portrait
        # Unity composition and centre it on the white title bar. It is created
        # before the Logo layer, so the marks pass behind the LovePlus title.
        "highlight_marks": component(
            "highlight-marks",
            "Pts_C_Title_HlMark.tclyt",
            "Pts_C_Title_HlMark_Tag_Act00.bclan.json",
            TITLE_MARK_ALIASES,
            y=0.0,
            rotation_z=0.0,
        ),
    }


def build_title_state_a(layout_root: Path, animation_root: Path) -> dict:
    layout_directory = layout_root / TITLE_LAYOUT_ROOT
    animation_directory = animation_root / TITLE_ANIMATION_ROOT

    def component(
        name: str,
        layout_name: str,
        animation_name: str,
        aliases: dict[str, str],
        x: float = 0.0,
        y: float = 0.0,
    ) -> dict:
        layout_path = layout_directory / layout_name
        animation_path = animation_directory / animation_name
        if not layout_path.is_file() or not animation_path.is_file():
            raise FormatError(f"Title state A component is missing: {name}")
        return {
            "name": name,
            "x": x,
            "y": y,
            "layout": parse_title_layout(layout_path, aliases),
            "animation": json.loads(animation_path.read_text(encoding="utf-8")),
            "acts": title_acts(animation_directory, Path(layout_name).stem),
        }

    return {
        "native_width": 240,
        "native_height": 320,
        "logo": component(
            "logo",
            "Pts_Tit01_logo.tclyt",
            "Pts_Tit01_logo_Tag_Act01.bclan.json",
            TITLE_LOGO_ALIASES,
        ),
        "touch": component(
            "touch",
            "Pts_Tit01_btn.tclyt",
            "Pts_Tit01_btn_Tag_Act01.bclan.json",
            {"Pic_btn01_text": "Title_btn01_text.png"},
        ),
        "copyright": component(
            "copyright",
            "Pts_Copyright.tclyt",
            "Pts_Copyright_Tag_Act00.bclan.json",
            {"Pic_Copyright": "Copyright.png"},
            y=-112.0,
        ),
    }


def build_title_menu(layout_root: Path, animation_root: Path) -> dict:
    from LovePlusTitleUiNativeAudit import parse_title_dmst
    root = Path(__file__).resolve().parents[1]
    controls = parse_title_dmst((root / "extracted/partition0/romfs/Image/Package_05251/MenuTitle02.dmst").read_bytes())
    layout_directory = layout_root / TITLE_LAYOUT_ROOT
    animation_directory = animation_root / TITLE_ANIMATION_ROOT

    def component(name: str, layout: str, default: str) -> dict:
        acts = title_acts(animation_directory, layout)
        return dict(name=name, x=0, y=0, rotation_z=0,
                    layout=parse_title_layout(layout_directory / (layout + ".tclyt")),
                    animation=acts[default], acts=acts)

    return dict(button=component("menu-button", "Pts_Tit02_btn", "01"),
                heading=component("menu-heading", "Pts_Title_menu", "00"),
                buttons=[dict(control=control["control"],
                              icon=Path(control["textures"][0]["texture"]).with_suffix(".png").name,
                              text=Path(control["textures"][1]["texture"]).with_suffix(".png").name)
                         for control in controls[:6]])


def refresh_ui_pack(output: Path, layout_root: Path, animation_root: Path) -> dict:
    document = json.loads(output.read_text(encoding="utf-8"))
    if document.get("schema") != "loveplus-title-presentation-pack-v1":
        raise FormatError("An existing Title presentation pack is required for --ui-only")
    document["backgrounds"] = build_title_backgrounds(layout_root, animation_root)
    document["common_background"] = build_title_common_background(layout_root, animation_root)
    document["state_a"] = build_title_state_a(layout_root, animation_root)
    document["menu"] = build_title_menu(layout_root, animation_root)
    output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return document


def build_all(
    model_root: Path,
    package_root: Path,
    output_root: Path,
    layout_root: Path,
    animation_root: Path,
) -> dict:
    rows = [
        build_character(
            character, package_id, residue, model_root, package_root, output_root
        )
        for character, package_id, residue in TITLE_GIRLS
    ]
    document = {
        "schema": "loveplus-title-presentation-pack-v1",
        "source": "code.bin TitleGirl + Package_03631..03633 + Title_BG BCLYT/BCLAN",
        "characters": rows,
        "backgrounds": build_title_backgrounds(layout_root, animation_root),
        "common_background": build_title_common_background(
            layout_root, animation_root
        ),
        "state_a": build_title_state_a(layout_root, animation_root),
        "menu": build_title_menu(layout_root, animation_root),
    }
    output = output_root / "title_presentation_pack_v1.json"
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return document


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model-root", type=Path, default=Path("resource/models/characters"))
    parser.add_argument("--ui-only", type=Path, help="Refresh an existing JSON pack without rebuilding legacy SD models")
    parser.add_argument(
        "--package-root",
        type=Path,
        default=Path("extracted/partition0/romfs/Image"),
    )
    parser.add_argument(
        "--output-root",
        type=Path,
        default=Path("build/LovePlusTitle/v1"),
    )
    parser.add_argument(
        "--layout-root",
        type=Path,
        default=Path("resource/ui/layouts"),
    )
    parser.add_argument(
        "--animation-root",
        type=Path,
        default=Path("resource/ui/animations"),
    )
    args = parser.parse_args(argv)
    if args.ui_only is not None:
        document = refresh_ui_pack(args.ui_only.resolve(), args.layout_root.resolve(), args.animation_root.resolve())
        print("OK\tTitle UI\tbackgrounds={}\tmenu={}".format(len(document["backgrounds"]), len(document["menu"]["buttons"])))
        return 0
    document = build_all(
        args.model_root.resolve(),
        args.package_root.resolve(),
        args.output_root.resolve(),
        args.layout_root.resolve(),
        args.animation_root.resolve(),
    )
    print(
        "OK\tTitleGirl\tcharacters={}\tclips={}".format(
            len(document["characters"]),
            sum(
                len(row["loop_clips"]) + len(row["act_clips"])
                for row in document["characters"]
            ),
        )
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
