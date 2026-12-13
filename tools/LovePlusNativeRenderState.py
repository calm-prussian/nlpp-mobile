"""Original STAT-to-PICA state writer, executed in ARM rather than guessed GL enums."""
import struct
from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusPicaCommands import decode_dump


def material_render_states(selected_models=None):
    from tools.LovePlusNativeMaterialState import ROOT
    from tools.LovePlusSmatContract import parse_smat, one_chunk
    oracle = RenderStateOracle()
    states, models, indices = [], {}, {}
    from tools.LovePlusNativeNonHeadManm import runtime_document
    background_scenes = runtime_document()['background_scenes']
    background_models = {model for scene in background_scenes for model in scene['models'] if model}
    background_models.add('Package_00225/bgks_00')
    existing_moving_types = {300, 301, 302, 303, 304, 307, 310, 312, 319, 320, 321}
    existing_moving_models = {
        model for scene in background_scenes
        if scene['scene_type'] in existing_moving_types
        for model in scene['models'] if model
    }
    newly_recovered_models = (background_models - existing_moving_models) | {'Package_00225/bgks_00'}
    date_walk_models = {model for scene in background_scenes if scene['scene_type'] == 312
                        for model in scene['models'] if model}
    from tools.LovePlusRoomModelNative import build_document as room_document
    background_models.update(row['model'] for row in room_document()['rows'])
    from tools.LovePlusRoomAuxiliaryNative import resource_rows as room_auxiliary_rows
    background_models.update(row['model'] for row in room_auxiliary_rows())
    from tools.LovePlusNativeMaterialState import shared_fashion_item_models
    shared_items = shared_fashion_item_models()
    paths = (ROOT / 'extracted/partition0/romfs/Image').glob('*/*.smat')
    for path in sorted(paths, key=lambda path: (
            f'{path.parent.name}/{path.stem}' in newly_recovered_models,
            f'{path.parent.name}/{path.stem}' in shared_items,
            f'{path.parent.name}/{path.stem}' in date_walk_models,
            path)):
        model = path.parent.name + '/' + path.stem
        if selected_models is not None and model not in selected_models:
            continue
        if (selected_models is None and not path.name.startswith(('m_', 'r_', 'n_')) and
                model not in background_models and model not in shared_items) or path.stat().st_size < 12:
            continue
        slots = []
        for material in parse_smat(path)['materials']:
            payload = one_chunk(material, 'STAT')['payload']
            if payload not in indices:
                indices[payload] = len(states)
                states.append({'stat': payload.hex(), 'registers': oracle.state(payload)})
            slots.append(indices[payload])
        models[path.parent.name + '/' + path.stem] = slots
    return {'writer': '0x0011efa8', 'states': states, 'models': models}


class RenderStateOracle(PhysicsOracle):
    def state(self, payload):
        if len(payload) != 36:
            raise ValueError('Original STAT must have nine words')
        words = struct.unpack('<9I', payload)
        # 0x68f58c STAT parser's material+0x124..0x17c fields; the render
        # cache at 0x9bb030 uses exactly the same layout (0x11efa8).
        fields = bytearray(0x5c)
        def put(offset, fmt, *values): struct.pack_into('<' + fmt, fields, offset, *values)
        f32 = lambda value: struct.unpack('<f', struct.pack('<f', value))[0]
        put(0, 'fI', f32((words[1] & 255) * f32(1 / 255)), (words[1] >> 8) & 15)
        put(8, '6I', *[(words[2] >> shift) & 15 for shift in (0, 4, 8, 16, 20, 24)])
        put(0x20, '4f', *[f32(((words[3] >> shift) & 255) * f32(1 / 255)) for shift in (24, 16, 8, 0)])
        put(0x30, '4I', words[4], words[5], words[7], words[8])
        put(0x40, '4I', *[(words[6] >> shift) & 15 for shift in (0, 4, 8, 12)])
        put(0x54, 'I', 15)  # Original constructor +0x178: RGBA write mask.
        put(0x58, 'I', words[0])
        return self.state_fields(fields)

    def state_fields(self, fields):
        """Execute the writer for an already constructed original STAT object."""
        if len(fields) != 0x5c:
            raise ValueError('Original render-state object must have 0x5c bytes')
        self.uc.mem_write(0x9ba000, bytes(0x2000))
        self.uc.mem_write(0xb00000, bytes(0x4000))
        self.call(0x11a990, (0xa06fd4,))
        self.uc.mem_write(0x8bb8fc, struct.pack('<I', 1))
        self.uc.mem_write(0x9ba0a0, struct.pack('<I', 0x3f8))
        self.uc.mem_write(0x9bb030, bytes(fields))
        self.call(0x11efa8, (0xb00000, 0))
        from unicorn.arm_const import UC_ARM_REG_R0
        end = self.uc.reg_read(UC_ARM_REG_R0)
        if not 0xb00000 < end <= 0xb04000:
            raise ValueError('Invalid native GPU output range')
        dump = b'DUMP' + struct.pack('<III', end - 0xb00000, 0, 0) + bytes(self.uc.mem_read(0xb00000, end - 0xb00000))
        registers, _ = decode_dump(dump)
        return {str(register): value for register, value in registers.items()}
