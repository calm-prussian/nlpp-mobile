"""Stage sixty original dream profiles with layered layouts, acts and full-size textures.

The output is ignored extracted content. No thumbnail is used, and Unity .meta
files are preserved. Missing bindings or animation dependencies fail staging.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import struct
from pathlib import Path

from tools.LovePlusGalleryUiBuild import ROOT, load_layout, texture_source
from tools.LovePlusMailUiBuild import sections

OUTPUT = ROOT / 'unity-assets/content/LovePlusDemo/UI/Dream/ManakaWedding'
AUXILIARY_RESOURCE = 'LovePlusDemo/UI/DreamAuxiliary'
PARTS = ((12, 'G_M_00', 'G_M_00', 3), (13, 'HV_BG', 'BG', 0),
         (13, 'HV_Eye', 'Eye', 3), (13, 'HV_Mouth', 'Mouth', 5),
         (13, 'HV_Petal', 'Petal', 2),
         (11, 'Effect_Kira', 'Effect_Kira', 1), (11, 'TouchPoint', 'TouchPoint', 3), (11, 'TouchMike', 'TouchMike', 3))


# Act lists are native load-array order, not numeric filename indexing (cat skips 04/05).
PROFILES = {
    'ManakaWedding': ('14002a0000000000', PARTS),
    'ManakaSuntanOil': ('14002a0064000000', (
        (12, 'G_M_01', 'G_M_01', 3), (14, 'HV_BG', 'BG', 0),
        (14, 'HV_Eye', 'Eye', 3), (14, 'HV_Mouth', 'Mouth', 6),
        (14, 'HV_Body', 'Body', 0), (14, 'HV_Arm', 'Arm', 0), (14, 'HV_Hip', 'Hip', 0),
        (14, 'HV_Star', 'Star', 1), (11, 'Effect_Shakou', 'Effect_Shakou', 1),
        (11, 'TouchPoint', 'TouchPoint', 3), (11, 'TouchPalm', 'TouchPalm', 3), (11, 'TouchOil', 'TouchOil', 3))),
    'NeneTaisho': ('0100560064000000', (
        (44, 'HV_BG', 'BG', 0), (44, 'HV_Eye01a', 'Eye01a', 18),
        (44, 'HV_Eye01b', 'Eye01b', 1), (44, 'HV_Mouth', 'Mouth', 12),
        (44, 'HV_FlowerMouth', 'FlowerMouth', 1),
        (44, 'HV_Sakura00', 'Sakura00', 1), (44, 'HV_Sakura01', 'Sakura01', 1),
        (44, 'HV_Sakura02', 'Sakura02', 1), (11, 'TouchPoint', 'TouchPoint', 3), (11, 'TouchMike', 'TouchMike', 3))),
    'RinkoCat': ('0b00560320000000', (
        (12, 'G_R_18', 'G_R_18', 3), (71, 'HV_BG', 'BG', 0),
        (71, 'HV_Eye', 'Eye', 18), (71, 'HV_Mouth', 'Mouth', (0,1,2,3,6,7,8,9,10,11)),
        (71, 'HV_MunyaMouth', 'MunyaMouth', 2), (11, 'TouchPoint', 'TouchPoint', 3), (11, 'IconShake', 'IconShake', 3))),
    'NeneBath': ('01002a01f4000000', (
        (38, 'HV_BG', 'BG', 0), (38, 'HV_Eye', 'Eye', 3), (38, 'HV_Mouth', 'Mouth', 6),
        (38, 'HV_Firefly', 'Firefly', 1), (11, 'TouchPoint', 'TouchPoint', 3), (11, 'TouchMike', 'TouchMike', 3))),
}


NATIVE_SPEC_PATH = ROOT / 'tools/data/dream_presentation_bindings.json'
NATIVE_SPECS = {item['token']: item for item in json.loads(NATIVE_SPEC_PATH.read_text())['profiles']}

def complete_profiles(root: Path = ROOT) -> dict:
    """Resource inventory is wider than bindings; native loader arrays remain authoritative."""
    manifest = json.loads((root / 'unity-assets/content/LovePlusDemo/Runtime/DreamGallery/playback-catalog.json').read_text())
    existing = {token: name for name, (token, _) in PROFILES.items()}
    result = {}
    for entry in manifest['entries']:
        token = entry['token']
        name = existing.get(token, ('Manaka', 'Rinko', 'Nene')[entry['heroine']] + f"{entry['index']:02d}")
        if token in existing:
            result[name] = PROFILES[name]
            continue
        spec = NATIVE_SPECS[token]
        resource_map = {resource['resourceId']: resource for resource in entry['resources']}
        package = resource_map[next(binding['resourceId'] for binding in spec['bindings'] if binding['kind'] == 'bg')]['packageId']
        records = {}
        for binding in spec['bindings']:
            resource = resource_map[binding['resourceId']]
            records[(resource['packageId'], resource['folder'], Path(binding['layout']).stem)] = None
        # The same subclass may load a particle/effect after initialization. Preserve
        # every authored layout in its own package, including these dynamic archives.
        for layout in (root / f'extracted/partition0/romfs/Image/Package_{package:05d}').glob('*/blyt/*.bclyt'):
            records[(package, layout.parent.parent.name, layout.stem)] = None
        for layout in (root / 'extracted/partition0/romfs/Image/Package_00011').glob('*/blyt/*.bclyt'):
            if (layout.parent.parent.name.startswith('Touch') or layout.stem in ('IconShake', 'Effect_Kira', 'Effect_Shakou')) and '-26' not in layout.stem:
                records[(11, layout.parent.parent.name, layout.stem)] = None
        parts = []
        for pkg, folder, layout_name in records:
            acts = sorted((root / f'extracted/partition0/romfs/Image/Package_{pkg:05d}' / folder / 'anim').glob(layout_name + '_Tag_Act*.bclan'))
            indices = tuple(int(act.stem.rsplit('Act', 1)[1]) for act in acts)
            parts.append((pkg, folder, layout_name, indices))
        result[name] = (token, tuple(parts))
    return result

# Preserve existing resource paths, including the first five profiles. The native
# default pointer is TouchHand (39c568 case0), not TouchPoint (case12).
PROFILES = complete_profiles()
for profile, (token, parts) in tuple(PROFILES.items()):
    parts = tuple((package, folder, name, 3 if name == 'TouchHand' else acts)
                  for package, folder, name, acts in parts)
    names = {part[2] for part in parts}
    shared = ((11, 'TouchHand', 'TouchHand', 3),
              (11, 'Hint_Window', 'Hint_Window', 1))
    PROFILES[profile] = (token, parts + tuple(part for part in shared if part[2] not in names))


def material_blends(data: bytes) -> list[dict]:
    """Read CLYT mat1 blend fields after its count-controlled variable records.

    Field order is also documented by EveryFileExplorer's mat1 parser:
    https://github.com/Gericom/EveryFileExplorer/blob/master/3DS/NintendoWare/LYT1/mat1.cs
    Effect_Kira's original Pic_Star bytes are 01 04 01 00 at 0xd4:
    Add, SrcAlpha, One, no logic operation. This is not alpha-keyed artwork.
    """
    base, size = sections(data)['mat1']
    count = struct.unpack_from('<I', data, base + 8)[0]
    result = []
    for index in range(count):
        offset = base + struct.unpack_from('<I', data, base + 12 + index * 4)[0]
        name = data[offset:offset + 20].split(b'\0')[0].decode('ascii')
        flags = struct.unpack_from('<I', data, offset + 48)[0]
        cursor = offset + 52 + (flags & 3) * 4 + ((flags >> 2) & 3) * 20
        cursor += ((flags >> 4) & 3) * 4 + ((flags >> 6) & 7) * 12
        alpha = [7, 0.0]
        if flags & (1 << 9):
            alpha = list(struct.unpack_from('<If', data, cursor))
            cursor += 8
        blend = [1, 4, 5, 0]  # Native layout default: source-alpha over.
        if flags & (1 << 10):
            if cursor + 4 > base + size:
                raise ValueError('Blend record lies outside mat1: ' + name)
            blend = list(data[cursor:cursor + 4])
        if flags & (1 << 12):
            raise ValueError('Separate alpha blend requires an explicit implementation: ' + name)
        if blend not in ([1, 4, 5, 0], [1, 4, 1, 0], [1, 3, 1, 0], [1, 0, 2, 0]) or alpha[0] != 7:
            raise ValueError(f'Unimplemented dream material state: {name}: {blend}, {alpha}')
        texture_maps = [dict(texture=struct.unpack_from('<H', data, offset + 52 + index * 4)[0], wrap_s=data[offset + 54 + index * 4] & 3, wrap_t=data[offset + 55 + index * 4] & 3) for index in range(flags & 3)]
        result.append(dict(name=name, blend=blend, alpha_compare=alpha, texture_maps=texture_maps))
    return result


def build(output: Path = OUTPUT, root: Path = ROOT, profile: str = 'ManakaWedding') -> dict:
    token, profile_parts = PROFILES[profile]
    native = NATIVE_SPECS[token]
    parts = build_parts(profile_parts, output, f'LovePlusDemo/UI/Dream/{profile}', root, native)
    document = dict(schema='loveplus-dream-presentation-v1', dream=profile, token=token,
                    native=native, native_width=640, native_height=320, portrait_rotation=90,
                    parts=parts)
    output.mkdir(parents=True, exist_ok=True)
    (output / 'presentation.json').write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n')
    return document


def build_parts(profile_parts, output: Path, resource_path: str, root: Path, native: dict) -> list[dict]:
    parts = []
    for package, folder, name, act_count in profile_parts:
        relative = Path(f'partition0/romfs/Image/Package_{package:05d}/{folder}')
        original = load_layout(relative, name, root)
        layout = original['layout']
        if name == 'Effect_Shakou' and 'sunlightColors' in native:
            # Native 373314 -> 372b7c overrides four per-corner colors from
            # code.bin 0x7a2630, indexed by the subclass's Shakou type.
            for pane in layout['panes']:
                if pane['name'] not in ('Pic_Shakou00', 'Pic_Shakou01'): continue
                for prefix, values in zip(('color_', 'color_tr_', 'color_bl_', 'color_br_'), native['sunlightColors']):
                    for component, value in zip('rgba', values): pane[prefix + component] = value
        materials = material_blends((root / 'extracted' / relative / 'blyt' / f'{name}.bclyt').read_bytes())
        acts = []
        textures = set(layout['textures'])
        for index in (range(act_count) if isinstance(act_count, int) else act_count):
            source = root / 'resource/ui/animations' / relative / 'anim' / f'{name}_Tag_Act{index:02d}.bclan.json'
            if not source.is_file():
                # TouchHand's original third filename spells "act02" in lower case.
                matches = [path for path in source.parent.iterdir() if path.name.lower() == source.name.lower()]
                if len(matches) != 1:
                    raise FileNotFoundError(source)
                source = matches[0]
            act = json.loads(source.read_text())
            for entry in act['sections']['pai1']['entries']:
                for tag in entry['tags']:
                    if tag['tag'] not in {'CLPA', 'CLVC', 'CLVI', 'CLTP', 'CLMC', 'CLTS'}:
                        raise ValueError(f'Unsupported dream channel: {source}: {tag["tag"]}')
                    if tag['tag'] == 'CLTS':
                        for channel in tag['entries']:
                            if channel['target_name'] not in {'TranslateS', 'TranslateT', 'ScaleS', 'ScaleT', 'Rotate'}:
                                raise ValueError(f'Unsupported UV target: {source}: {channel}')
                            if channel['index'] != 0 and any(key['value'] != (1 if channel['target_name'].startswith('Scale') else 0) or key.get('slope', 0) != 0 for key in channel['keyframes']):
                                raise ValueError(f'Animated secondary UV set: {source}: {channel}')
                    if tag['tag'] == 'CLMC' and any(
                            channel['target_name'] != 'TevKonstantColor1Blue' or
                            any(key['value'] != 255 or key.get('slope', 0) != 0 for key in channel['keyframes'])
                            for channel in tag['entries']):
                        raise ValueError(f'Unsupported animated TEV color: {source}')
            textures.update(Path(value).with_suffix('.png').name for value in act['sections']['pai1']['textures'])
            # BCLAN may split the same pane into separate transform and
            # material entries. The pane player evaluates an entry atomically,
            # so merge their independent tags to preserve all authored channels.
            merged = {}
            for entry in act['sections']['pai1']['entries']:
                key = entry['name']
                if key in merged:
                    merged[key]['tags'].extend(entry['tags'])
                else:
                    merged[key] = entry
            act['sections']['pai1']['entries'] = list(merged.values())
            acts.append(act)
        for pane in layout['panes']:
            if pane['type'] == 'pic1' and not pane['default_texture']:
                raise ValueError(f'Missing dream material binding: {name}/{pane["name"]}')
        texture_records = []
        wraps = {}
        for material in materials:
            for mapping in material['texture_maps']:
                texture_name = layout['textures'][mapping['texture']]
                if texture_name in wraps and wraps[texture_name] != (mapping['wrap_s'], mapping['wrap_t']):
                    raise ValueError(f'Conflicting native texture sampler states: {name}/{texture_name}')
                wraps[texture_name] = (mapping['wrap_s'], mapping['wrap_t'])
        for texture in sorted(textures):
            source = texture_source(root, relative, package, folder, texture)
            target = output / name / texture
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)
            texture_records.append(dict(name=texture, resource=f'{resource_path}/{name}/{Path(texture).stem}',
                                        sha256=hashlib.sha256(source.read_bytes()).hexdigest(),
                                        wrap_s=wraps.get(texture, (0, 0))[0], wrap_t=wraps.get(texture, (0, 0))[1]))
        parts.append(dict(name=name, package=package, source_sha256=original['sha256'],
                          layout=layout, acts=acts, textures=texture_records, materials=materials))
    return parts


def stage_auxiliary(root: Path = ROOT) -> None:
    output = root / 'unity-assets/bootstrap' / AUXILIARY_RESOURCE
    # 394784 loads Scroll.bclyt and Act00 outside its BG/eye/mouth/other arrays.
    scroll, = build_parts(((10, 'Scroll', 'Scroll', 1),), output, AUXILIARY_RESOURCE, root, {})
    data = (root / 'extracted/partition0/romfs/Image/Package_00010/Scroll/blyt/Scroll.bclyt').read_bytes()
    offset = struct.unpack_from('<H', data, 6)[0]
    scroll['paneUvBounds'] = {}
    while offset < len(data):
        tag, size = struct.unpack_from('<4sI', data, offset)
        if tag == b'pic1':
            name = data[offset + 12:offset + 36].split(b'\0')[0].decode('ascii')
            if size != 0x80 or data[offset + 0x5e] != 1:
                raise ValueError(f'Expected one UV set for {name}')
            u0, v0, u1, top, left, v1, right, bottom = struct.unpack_from('<8f', data, offset + 0x60)
            if (u0, v0, u1, v1) != (left, top, right, bottom):
                raise ValueError(f'Expected rectangular UVs for {name}')
            scroll['paneUvBounds'][name] = [u0, 1 - v1, u1 - u0, v1 - v0]
        offset += size
    (output / 'scroll.json').write_text(json.dumps(scroll, ensure_ascii=False, indent=2) + '\n')
    palettes = {}
    for package, folder, name in sorted({part[:3] for _, parts in PROFILES.values() for part in parts if part[1] == 'HV_Firefly'}):
        relative = Path(f'partition0/romfs/Image/Package_{package:05d}/{folder}')
        original = load_layout(relative, name, root)
        data = (root / 'extracted' / relative / 'blyt' / f'{name}.bclyt').read_bytes()
        base, _ = sections(data)['mat1']
        count, = struct.unpack_from('<I', data, base + 8)
        materials = {}
        for index in range(count):
            offset = base + struct.unpack_from('<I', data, base + 12 + index * 4)[0]
            material = data[offset:offset + 20].split(b'\0')[0].decode('ascii')
            # Default NintendoWare combiner remaps the texture through the black/white RGBA registers.
            if struct.unpack_from('<I', data, offset + 48)[0] != 0x15:
                raise ValueError(f'Expected default texture combiner on {package}/{material}')
            materials[material] = [list(data[offset + 20:offset + 24]), list(data[offset + 24:offset + 28])]
        palettes[original['sha256']] = materials
    (output / 'firefly-palettes.json').write_text(json.dumps(palettes, indent=2) + '\n')
    stage_phone_shake_icon(output / 'Icon_Shake_Phone.png')


def stage_phone_shake_icon(target: Path) -> None:
    """Render the smartphone SHAKE icon matching Icon_Shake.png's monochrome vector style.

    Drawn portrait in the 256x256 PNG so Pic_Icon_Shake's native +90 deg CCW rotation
    displays a landscape smartphone right above SHAKE!! with its drop shadow at bottom-right.
    """
    from PIL import Image, ImageDraw, ImageFilter

    size = 1024
    cx, cy = size // 2, size // 2
    w, h = 456, 800
    x0, y0 = cx - w // 2, cy - h // 2
    x1, y1 = cx + w // 2, cy + h // 2
    outer_r = 76
    outer_stroke = 36

    shadow = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.rounded_rectangle([x0 - 32, y0 + 38, x1 - 32, y1 + 38], radius=outer_r, fill=(0, 0, 0, 115))
    shadow = shadow.filter(ImageFilter.GaussianBlur(radius=34))

    body = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(body)
    d.rounded_rectangle([x0, y0, x1, y1], radius=outer_r, fill=(0, 0, 0, 255))
    ix0, iy0, ix1, iy1 = x0 + outer_stroke, y0 + outer_stroke, x1 - outer_stroke, y1 - outer_stroke
    d.rounded_rectangle([ix0, iy0, ix1, iy1], radius=max(16, outer_r - outer_stroke + 6), fill=(255, 255, 255, 255))

    sx0, sx1 = ix0 + 26, ix1 - 26
    sy0, sy1 = iy0 + 92, iy1 - 92
    scr_r, scr_stroke = 20, 26
    d.rounded_rectangle([sx0, sy0, sx1, sy1], radius=scr_r, fill=(0, 0, 0, 255))
    d.rounded_rectangle([sx0 + scr_stroke, sy0 + scr_stroke, sx1 - scr_stroke, sy1 - scr_stroke],
                        radius=max(6, scr_r - 10), fill=(255, 255, 255, 255))

    top_bezel_cy = (sy1 + iy1) // 2
    pill_w, pill_h = 104, 22
    d.rounded_rectangle([cx - pill_w // 2 - 14, top_bezel_cy - pill_h // 2,
                         cx + pill_w // 2 - 14, top_bezel_cy + pill_h // 2],
                        radius=pill_h // 2, fill=(0, 0, 0, 255))
    cam_r, cam_cx = 14, cx + pill_w // 2 + 18
    d.ellipse([cam_cx - cam_r, top_bezel_cy - cam_r, cam_cx + cam_r, top_bezel_cy + cam_r], fill=(0, 0, 0, 255))

    bot_bezel_cy = (iy0 + sy0) // 2
    d.ellipse([cx - 32, bot_bezel_cy - 32, cx + 32, bot_bezel_cy + 32], fill=(0, 0, 0, 255))
    d.ellipse([cx - 16, bot_bezel_cy - 16, cx + 16, bot_bezel_cy + 16], fill=(255, 255, 255, 255))

    final = Image.alpha_composite(shadow, body).resize((256, 256), Image.Resampling.LANCZOS)
    target.parent.mkdir(parents=True, exist_ok=True)
    final.save(target)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, help='profile output directory, or parent directory when staging all profiles')
    parser.add_argument('--profile', choices=PROFILES, default=None)
    parser.add_argument('--auxiliary-only', action='store_true', help='stage the small APK-side shared layouts and palettes')
    parser.add_argument('--phone-shake-icon', action='store_true', help='generate only the APK-side smartphone SHAKE icon')
    args = parser.parse_args()
    if args.phone_shake_icon:
        stage_phone_shake_icon(ROOT / 'unity-assets/bootstrap' / AUXILIARY_RESOURCE / 'Icon_Shake_Phone.png')
        raise SystemExit(0)
    stage_auxiliary()
    if args.auxiliary_only:
        raise SystemExit(0)
    if args.profile is None:
        results = [build((args.output or OUTPUT.parent) / name, profile=name) for name in PROFILES]
        destination = args.output or OUTPUT.parent
        (destination / 'catalog.json').write_text(json.dumps({'schema': 'loveplus-dream-presentation-catalog-v1', 'entries': [{'token': token, 'profile': name} for name, (token, _) in PROFILES.items()]}, indent=2) + '\n')
        print('Staged profiles: ' + ', '.join(PROFILES))
        result = results[0]
    else:
        result = build(args.output or OUTPUT.parent / args.profile, profile=args.profile)
    print(f"Staged {result['dream']}: {len(result['parts'])} original layouts, "
          f"{sum(len(part['acts']) for part in result['parts'])} acts, "
          f"{sum(len(part['textures']) for part in result['parts'])} full-size textures")
