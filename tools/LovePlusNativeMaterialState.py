"""Recover material state from original ARM and SMAT, never screenshot colors.

0x74d7a8 initializes the three four-level constant-0 palettes. 0x5bbc50
selects one and 0x5ba2d0 / 0x6b4900 writes constant_0 to every material.
COMB, not a mesh name, determines whether that constant affects a surface.
"""
from __future__ import annotations
import argparse
import hashlib
import json
import struct
from functools import lru_cache
import xml.etree.ElementTree as ET
from pathlib import Path

from tools.LovePlusSmatContract import parse_smat, one_chunk, decode_comb, texture_table, decode_texu

ROOT = Path(__file__).resolve().parents[1]
CODE_HASH = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"


def original_palettes(code: bytes) -> list:
    from unicorn import Uc, UC_ARCH_ARM, UC_MODE_ARM
    from unicorn.arm_const import (
        UC_ARM_REG_C1_C0_2, UC_ARM_REG_FPEXC, UC_ARM_REG_LR, UC_ARM_REG_PC,
    )
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError("Unverified code.bin revision")
    machine = Uc(UC_ARCH_ARM, UC_MODE_ARM)
    machine.mem_map(0x100000, 0xF00000)
    machine.mem_write(0x100000, code)
    machine.reg_write(UC_ARM_REG_C1_C0_2, 0xF00000)
    machine.reg_write(UC_ARM_REG_FPEXC, 0x40000000)
    machine.reg_write(UC_ARM_REG_LR, 0xF00000)
    machine.emu_start(0x74D7A8, 0xF00000, count=1000)
    if machine.reg_read(UC_ARM_REG_PC) != 0xF00000:
        raise ValueError("Original palette initializer did not return")
    # Native 0x6a0f64 converts float RGBA to unsigned bytes by truncation.
    return [[[int(struct.unpack('<f', struct.pack('<f', channel * 255))[0])
              for channel in struct.unpack('<4f', machine.mem_read(
                  0x8BFDF4 + girl * 64 + level * 16, 16))]
             for level in range(4)] for girl in range(3)]


def constant0_usage(material: dict) -> int:
    stages = decode_comb(one_chunk(material, "COMB"))["stages"]
    uses = []
    for stage in stages:
        count = (1, 2, 2, 2, 3, 2, 2, 2, 3, 3)[stage["rgb_function_raw"]]
        if stage["constant_selector"] == 0 and 14 in stage["rgb_sources_raw"][:count]:
            uses.append(stage)
    if not uses:
        return 0
    if len(uses) == 1 and uses[0]["rgb_function_raw"] == 1:
        if uses[0]["rgb_sources_raw"][:2] == [15, 14]:
            return 1  # Entire preceding RGB multiplied by constant_0.
        if uses[0]["rgb_sources_raw"][:2] == [4, 14]:
            return 2  # Face detail only; mask branch uses constant_1.
    return 3  # Retain the full program: cannot reduce this to a skin tint.


def reduced_tev_program(material: dict) -> dict | None:
    """Accept only programs exactly represented by the two reduced shaders.

    Match operations and their live inputs, not character/mesh/texture names.
    Scale factors remain source data; buffer routing is part of the signature.
    """
    stages = decode_comb(one_chunk(material, 'COMB'))['stages']
    # Some models reuse a hair texture but use vertex alpha and no hair dye.
    # Recognize that native two-stage program independently of the texture.
    if len(stages) == 2:
        records = [list(stage['raw']) for stage in stages]
        for record in records:
            record[1] = 0  # RGB scale is data, not a signature discriminator.
        if records == [
                [1, 0, 0, 1, 3, 14, 0, 0, 0, 1, 0, 0, 0, 3, 14, 0, 0, 0, 0],
                [2, 0, 0, 2, 15, 15, 0, 0, 0, 0, 0, 0, 15, 15, 15, 0, 0, 0, 0]]:
            return {'kind': 'lit_texture', 'rgb_scales': [stage['rgb_scale'] for stage in stages]}
    if len(stages) != 5:
        return None
    signature = []
    for index, stage in enumerate(stages):
        count = (1, 2, 2, 2, 3, 2, 2, 2, 3, 3)[stage['rgb_function_raw']]
        sources = stage['rgb_sources_raw'][:count]
        signature.append((stage['rgb_function_raw'], sources, stage['rgb_operands_raw'][:count],
                          stage['constant_selector'] if 14 in sources else None))
        if (stage['alpha_function_raw'] != 0 or stage['alpha_scale'] != 1 or
                stage['alpha_sources_raw'][0] != (3 if index == 0 else 15) or
                stage['alpha_operands_raw'][0] != 0 or stage['update_buffer_alpha']):
            return None
    hair = [(0, [3], [0], None), (1, [15, 14], [0, 0], 1),
            (1, [15, 1], [0, 0], None), (8, [4, 2, 15], [0, 0, 0], None),
            (2, [15, 2], [0, 2], None)]
    face = [(0, [3], [0], None), (1, [15, 14], [0, 0], 1),
            (1, [4, 14], [0, 0], 0), (4, [15, 13, 4], [0, 0, 2], None),
            (8, [15, 1, 2], [0, 0, 2], None)]
    updates = [stage['update_buffer_rgb'] for stage in stages]
    kind = ('hair' if signature == hair and not any(updates) else
            'face' if signature == face and updates == [False, False, True, False, False] else None)
    if kind is None:
        return None
    return {'kind': kind, 'rgb_scales': [stage['rgb_scale'] for stage in stages]}


@lru_cache(None)
def native_sampler(minimum, magnification, levels, bias_raw=0, minimum_lod=0):
    from tools.LovePlusNativeSampler import SamplerOracle
    return SamplerOracle().state(minimum, magnification, levels, bias_raw, minimum_lod)


def original_mip_paths(package: Path, name: str) -> list[str]:
    """Use original TEXI metadata; reject missing/extra/mis-sized PNG levels."""
    base = package / (name + '.png')
    width, height = struct.unpack('>II', base.read_bytes()[16:24])
    metadata = {node.attrib['Name']: int(node.findtext('Value'))
                for node in ET.parse(package / (name + '.texi.xml')).getroot().findall('./Parameters/Parameter')
                if node.attrib.get('Name') in ('w', 'h', 'mipmap')}
    if (width, height) != (metadata['w'], metadata['h']):
        raise ValueError(f'TEXI/base PNG dimensions disagree: {base}')
    mips = sorted(package.glob(name + '.mip*.png'),
                  key=lambda path: struct.unpack('>I', path.read_bytes()[16:20])[0], reverse=True)
    if 1 + len(mips) != metadata['mipmap']:
        raise ValueError(f'TEXI mip count disagrees with decoded chain: {base}')
    for mip in mips:
        width, height = max(1, width // 2), max(1, height // 2)
        if struct.unpack('>II', mip.read_bytes()[16:24]) != (width, height):
            raise ValueError(f'Original mip chain is discontinuous: {mip}')
    return [package.name + '/' + mip.name for mip in mips]


def complex_texture(package: Path, unit: dict) -> dict:
    name = unit['texture_name']
    base = package / (name + '.png')
    mips = original_mip_paths(package, name)
    return {'name': name, 'path': package.name + '/' + base.name,
            'mips': mips,
            'wrap_u': unit['wrap_u_raw'], 'wrap_v': unit['wrap_v_raw'],
            'min_filter': unit['min_filter_raw'], 'mag_filter': unit['mag_filter_raw'],
            'lod_bias_raw': unit['reserved_u32'][0], 'min_lod_raw': unit['reserved_u32'][1],
            'native_sampler': native_sampler(unit['min_filter_raw'], unit['mag_filter_raw'], 1 + len(mips),
                                             *unit['reserved_u32'])}


def shared_fashion_item_models() -> set[str]:
    """Shared character-neutral i_obj_* fashion props from the native item catalog."""
    models = set()
    fashion_path = ROOT / "resource/rom/performance/unity_fashion_v1.json"
    if fashion_path.is_file():
        fashion = json.loads(fashion_path.read_text())
        for row in fashion.get("item_visual_variants", ()):
            component = row.get("model_component") or ""
            if row.get("status") == "resolved" and component:
                p = Path(component)
                if not p.stem.startswith(("m_", "r_", "n_")):
                    models.add(f"{p.parent.name}/{p.stem}")
    catalog_path = ROOT / "resource/rom/models/runtime/all/catalog.json"
    if catalog_path.is_file():
        catalog = json.loads(catalog_path.read_text())
        for entry in catalog.get("entries", ()):
            model_id = entry.get("id") or ""
            if "/i_obj_" in model_id:
                models.add(model_id)
    return models


def build_document(selected_models=None) -> dict:
    from tools.LovePlusNativeRenderState import material_render_states
    image = ROOT / "extracted/partition0/romfs/Image"
    materials = {}
    programs = {}
    textures = {}
    complex_programs = {}
    from tools.LovePlusNativeNonHeadManm import runtime_document
    background_models = {model for scene in runtime_document()['background_scenes'] for model in scene['models'] if model}
    background_models.add('Package_00225/bgks_00')
    from tools.LovePlusRoomModelNative import build_document as room_document
    background_models.update(row['model'] for row in room_document()['rows'])
    from tools.LovePlusRoomAuxiliaryNative import resource_rows as room_auxiliary_rows
    background_models.update(row['model'] for row in room_auxiliary_rows())
    shared_items = shared_fashion_item_models()
    for path in sorted(image.glob("*/*.smat")):
        model = path.parent.name + "/" + path.stem
        if selected_models is not None and model not in selected_models:
            continue
        if (selected_models is None and not path.name.startswith(("m_", "r_", "n_")) and
                model not in background_models and model not in shared_items) or path.stat().st_size < 12:
            continue
        parsed = parse_smat(path)
        materials[model] = [
            constant0_usage(material) for material in parsed["materials"]]
        for material, usage in zip(parsed['materials'], materials[model]):
            comb = decode_comb(one_chunk(material, 'COMB'))
            # Keep every original program and TEXU, including the materials
            # previously reduced/prebaked by the converter. The runtime must
            # not silently replace their independent min/mag/mip samplers.
            matc = one_chunk(material, 'MATC')['payload']
            units = decode_texu(one_chunk(material, 'TEXU'), path.parent,
                                texture_table(path.with_suffix('.mdl.xml')))['units']
            complex_programs.setdefault(model, {})[str(material['index'])] = {
                'stages': [stage['raw'] for stage in comb['stages']],
                # 0x125fa8 reverses the four in-memory ABGR bytes for GPU RGBA.
                'constants': [list(matc[(5 + i) * 4:(6 + i) * 4][::-1]) for i in range(6)],
                'buffer': comb['buffer_color_argb'][::-1],
                'textures': [complex_texture(path.parent, unit) for unit in units]}
        rows = [reduced_tev_program(material) for material in parsed['materials']]
        if not any(rows):
            continue
        programs[model] = rows
        names = texture_table(path.with_suffix('.mdl.xml'))
        for material, program in zip(parsed['materials'], rows):
            if program is None or program['kind'] == 'lit_texture':
                continue
            texu = one_chunk(material, 'TEXU')['payload']
            name = names[struct.unpack_from('<I', texu, 4)[0]].removeprefix('Textures__')
            if name in textures and textures[name] != program:
                raise ValueError(f'Ambiguous texture-only TEV binding: {name}')
            textures[name] = program
    return {"schema": "loveplus-native-material-state-v1", "code_sha256": CODE_HASH,
            "palette_initializer": "0x0074d7a8", "palettes": original_palettes(
                (ROOT / "extracted/partition0/exefs/code.bin").read_bytes()),
            "materials": materials, "tev_programs": programs, "tev_textures": textures,
            "complex_programs": complex_programs,
            "render_states": material_render_states(selected_models),
            "texture_changes": texture_changes()}


def texture_changes() -> dict:
    from tools.LovePlusCodeBinFashionMap import parse_package_log, resource_fields
    from tools.LovePlusNativeResourceIndex import NativeResourceIndex
    image_root = ROOT / 'extracted/partition0/romfs/Image'
    image = (ROOT / 'extracted/partition0/romfs/img.bin').read_bytes()
    packages = parse_package_log(ROOT / 'resource/metadata/extraction/nlpunpacker.log')
    index = NativeResourceIndex(image)
    result = {}
    for logical, offset in index.offsets.items():
        physical = packages.by_offset.get(offset)
        if physical is None:
            continue
        package = image_root / f'Package_{physical:05d}'
        descriptor = package / 'index.yaml.xml'
        if not descriptor.exists():
            continue
        changes = ET.parse(descriptor).getroot().find("./Parameters/Parameter[@Name='tex_change']")
        if changes is None:
            continue
        rows = []
        for change in changes.findall('./Values/Parameter'):
            values = {p.attrib['Name']: int(p.findtext('Value'))
                      for p in change.findall('./Values/Parameter')}
            if values['filename'] == 0:
                # No live TEXI in the model can match the null resource handle.
                continue
            # FUN_002018c8 resolves filename in the target model archive and
            # symbol in this auxiliary archive; these need not share a name.
            target = resource_fields(values['filename'], packages, image)
            source = resource_fields((logical << 16) | values['symbol'], packages, image)
            if not target['child_name'].endswith('.texi') or source['child_type'] != 'TEXI':
                raise ValueError(f'Non-TEXI tex_change: {descriptor} {values}')
            name = Path(target['child_name']).stem.removeprefix('Textures__')
            source_name = Path(source['child_name']).stem + '.png'
            if not (package / source_name).exists():
                raise ValueError(f'Missing native replacement texture: {package / source_name}')
            rows.append({'name': name, 'target_package': int(target['physical_package']),
                         'path': package.name + '/' + source_name,
                         'mip_paths': original_mip_paths(package, Path(source_name).stem)})
        result[str(physical)] = rows
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--samplers-only', action='store_true',
                        help='Mechanically regenerate only native_sampler fields of an existing document')
    args = parser.parse_args()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    if args.samplers_only:
        from tools.LovePlusNativeSampler import SamplerOracle
        document = json.loads(args.output.read_text())
        oracle = SamplerOracle()
        count = 0
        for slots in document['complex_programs'].values():
            for program in slots.values():
                for texture in program['textures']:
                    state = oracle.state(texture['min_filter'], texture['mag_filter'], len(texture['mips']) + 1,
                                         texture['lod_bias_raw'], texture['min_lod_raw'])
                    count += state != texture['native_sampler']
                    texture['native_sampler'] = state
        args.output.write_text(json.dumps(document, separators=(',', ':')) + '\n')
        print(f'Regenerated native sampler state; changed {count} bindings')
    else:
        args.output.write_text(json.dumps(build_document(), separators=(',', ':')) + '\n')
