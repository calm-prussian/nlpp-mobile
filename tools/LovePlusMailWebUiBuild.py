"""Stage v1.2 original Web art/acts and hash-verified mail ringtone contracts."""
from pathlib import Path
import hashlib
import json
import shutil
import struct
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'tools'))
sys.path.insert(0, str(ROOT))
from LovePlusMailUiBuild import material_bindings
from LovePlusUiAnimationBuild import parse_tclyt
from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusNativeMaterialState import CODE_HASH


def ringtone_contract():
    o = PhysicsOracle()
    rewards = []
    for address in range(0x89f850, 0x8a24e8, 8):
        row = o.read(address, '4H')
        if row[0] == 0:
            break
        if row[3] == 3:
            rewards.append(dict(special=row[1], girl=row[2], tone=(o.read(0x89e358 + row[0] * 4, 'I')[0] & 31) + 1))
    if len(rewards) != 96:
        raise ValueError('Original ringtone reward table changed')
    per_girl = list(o.read(0x7bd7e6, '182H'))
    excluded = set(per_girl)
    global_bits = [-1] * 1833
    counter = 0
    for identity in range(1, 1833):
        if identity not in excluded:
            global_bits[identity] = counter
            counter += 1
    return dict(perGirlIds=per_girl, globalBits=global_bits, codeSha256=CODE_HASH, categories=list(o.read(0x7be0b0, '5B')),
                voiceBases=list(o.read(0x7bd484, '9I')), rewards=rewards)



def native_pane_origins(binary: bytes) -> dict[str, tuple[str, str]]:
    """BCLYT base-position is the native 3x3 index, not the TClyt export enum.

    The common pane block is flags, origin, alpha, magnify, then a 24-byte name.
    Parent transforms are independent of this quad origin.
    """
    endian = "<" if binary[4:6] == b"\xff\xfe" else ">"
    cursor = struct.unpack_from(endian + "H", binary, 6)[0]
    result = {}
    while cursor + 8 <= len(binary):
        tag = binary[cursor:cursor + 4]
        size = struct.unpack_from(endian + "I", binary, cursor + 4)[0]
        if size < 8 or cursor + size > len(binary):
            raise ValueError("Invalid original Web BCLYT block")
        if tag in (b"pan1", b"pic1", b"txt1", b"bnd1", b"wnd1", b"prt1"):
            origin = binary[cursor + 9]
            if origin > 8:
                raise ValueError("Unknown original Web base position")
            name = binary[cursor + 12:cursor + 36].split(b"\0", 1)[0].decode("ascii")
            result[name] = (("Left", "Center", "Right")[origin % 3],
                            ("Up", "Center", "Down")[origin // 3])
        cursor += size
    return result


def build():
    target = ROOT / 'unity-assets/content/LovePlusDemo/UI/Web'
    target.mkdir(parents=True, exist_ok=True)
    relative = Path('partition0/romfs/Image/Package_05306/Web')
    layouts = []
    for source in sorted((ROOT / 'resource/ui/layouts' / relative / 'blyt').glob('*.tclyt')):
        layout = parse_tclyt(source)
        binary = (ROOT / 'extracted' / relative / 'blyt' / (source.stem + '.bclyt')).read_bytes()
        bindings = material_bindings(binary, layout['textures'])
        origins = native_pane_origins(binary)
        for pane in layout['panes']:
            pane['default_texture'] = bindings.get(pane['material'], '')
            pane['origin_x'], pane['origin_y'] = origins[pane['name']]
            pane['parent_origin_x'] = pane['parent_origin_y'] = 'Center'
        layouts.append(dict(name=source.stem, sha256=hashlib.sha256(binary).hexdigest(), layout=layout))
    records = []
    for source in sorted((ROOT / 'resource/textures/converted' / relative / 'timg').glob('*.png')):
        patched = ROOT / 'extracted/patch/Image/Package_05304/Web/timg' / source.name
        actual = patched if patched.exists() else source
        shutil.copyfile(actual, target / source.name)
        records.append(dict(name=source.name, sha256=hashlib.sha256(actual.read_bytes()).hexdigest()))
    for source in sorted((ROOT / 'resource/ui/animations' / relative / 'anim').glob('*.json')):
        shutil.copyfile(source, target / source.name)
    if len(layouts) != 27 or not records:
        raise ValueError('Original Web sources unavailable')
    (target / 'layouts.json').write_text(json.dumps(dict(native_base_positions=True, layouts=layouts, textures=records), ensure_ascii=False, indent=2)+'\n')
    mail = ROOT / 'unity-assets/content/LovePlusDemo/UI/Mail'
    mail.mkdir(parents=True, exist_ok=True)
    (mail / 'ringtones.json').write_text(json.dumps(ringtone_contract(), indent=2)+'\n')
    print(f'Staged Web {len(layouts)} layouts/{len(records)} textures and 96 ringtone rewards')

if __name__ == '__main__':
    build()
