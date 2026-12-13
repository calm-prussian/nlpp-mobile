#!/usr/bin/env python3
"""Recover LovePlus+ fashion FSP tables and selector-to-package bindings.

The original fashion subsystem does not treat a script integer as a filename.
It first looks the selector up in one of four FSP record families and then uses
the dense 996-entry table in code.bin to acquire a package.  Some packages own
a model, while others are texture-change or auxiliary-only packages.  This
tool preserves both layers so a native port can reproduce that distinction.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import struct
import xml.etree.ElementTree as ElementTree
from collections import Counter
from pathlib import Path
from typing import Iterable, Optional, Sequence


SCHEMA = "loveplus-fashion-contract-v1"
CODE_IMAGE_BASE = 0x00100000
EXPECTED_CODE_SIZE = 8_126_464
EXPECTED_CODE_SHA256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"
SELECTOR_TABLE_ADDRESS = 0x007A66B0
SELECTOR_COUNT = 996
SELECTOR_TABLE_SHA256 = "5bd5d41238081ff0de52a1c0a89e2185fae2cc83615b0d33d571c0f38fc35884"
DEFAULT_HAIR_FIELD_04_TABLE_ADDRESS = 0x007ABB51
DEFAULT_HAIR_FIELD_04_TABLE_SHA256 = (
    "9463926d4640a53a0cf1ac00657361f5a6d64fbc554df30721cdacf503aebc2b"
)
DEFAULT_HAIR_FIELD_02 = 0
DEFAULT_HAIR_COLOR_TABLE_ADDRESS = 0x007ABB30
DEFAULT_HAIR_COLOR_TABLE_SHA256 = (
    "15f38c348ececfa5b2afb8aedfacda6b1ddc88c9d22cbee521c7fadbe473af34"
)
ROLE_DEFAULT_DESCRIPTOR_TABLE_ADDRESS = 0x007AB81E
ROLE_DEFAULT_DESCRIPTOR_TABLE_SHA256 = (
    "c6f5ab182474293be01db709456c03dd6f7e4967bfe7ff7e887572a858bbfa99"
)
VISIBLE_HAIR_BASE_RESOURCE_TABLE_ADDRESS = 0x0079D69C
VISIBLE_HAIR_BASE_RESOURCE_TABLE_SHA256 = (
    "90a6243285625f6a4b2092a7949ec665017ff06f2a10e4ed5452ee4243f64be5"
)
LOGICAL_MESH_CONTAINER_VTABLE_ADDRESS = 0x0082DE54
LOGICAL_MESH_INSERT_VTABLE_SLOT_ADDRESS = 0x0082DE60
GEOMETRY_ASSOCIATION_CONTAINER_VTABLE_ADDRESS = 0x0082DC90
GEOMETRY_ASSOCIATION_INSERT_VTABLE_SLOT_ADDRESS = 0x0082DC9C
GEOMETRY_ASSOCIATION_DRAW_VTABLE_SLOT_ADDRESS = 0x0082DCB8
LOGICAL_MESH_ASSOCIATION_ACCESS_VTABLE_SLOT_ADDRESS = 0x0082DE78
FASHION_SNAPSHOT_SIZE = 0x334
FASHION_SNAPSHOT_ACTIVE_RECORD_OFFSET = 0x98
COORDINATE_BODY_FALLBACKS = (
    {
        "story_girl_axis": 0,
        "character": "manaka",
        "without_outer_slot_selector": 77,
        "with_outer_slot_selector": 116,
    },
    {
        "story_girl_axis": 1,
        "character": "rinko",
        "without_outer_slot_selector": 160,
        "with_outer_slot_selector": 197,
    },
    {
        "story_girl_axis": 2,
        "character": "nene",
        "without_outer_slot_selector": 242,
        "with_outer_slot_selector": 282,
    },
)
COORDINATE_CONTEXT_RULES = (
    {
        "context": 19,
        "story_girl_axis": 0,
        "character": "manaka",
        "target_slot": 0,
        "normal_selector": 106,
        "conditional_selector": 487,
        "normal_selector_runtime_address_hex": "0x00419b88",
        "conditional_selector_literal_runtime_address_hex": "0x0041a3ec",
        "conditional_predicate": (
            "owner+0x90 service is usable, owner+0x98 matches the required "
            "mode, and then either snapshot+0x20c bit 0x40 is clear or the "
            "runtime mode query returns 4"
        ),
        "portable_default_branch": "normal",
    },
)

# Direct composition effects recovered from the 33-way jump table at
# 0x00419660.  Resolver-backed contexts whose selector logic is not yet closed
# remain outside this table; keeping them absent is preferable to inventing a
# portable outfit.  Selectors 1003..1020 are special composition selectors
# owned by context 25 and intentionally sit beyond the ordinary dense 0..995
# resource table.
COORDINATE_FIXED_COMPOSITIONS = (
    *(
        {
            "context": 5,
            "story_girl_axis": girl,
            "character": character,
            "portable_default_branch": "fixed",
            "assignments": [{"slot": 0, "selector": selector, "variant": 0}],
        }
        for girl, character, selector in (
            (0, "manaka", 105),
            (1, "rinko", 187),
            (2, "nene", 272),
        )
    ),
    *(
        {
            "context": 7,
            "story_girl_axis": girl,
            "character": character,
            "portable_default_branch": "date-variant-0",
            "assignments": [{
                "slot": 0,
                "selector": selector,
                "variant": 0,
                "variant_policy": "original-date-resolver; portable default 0",
            }],
        }
        for girl, character, selector in (
            (0, "manaka", 394),
            (1, "rinko", 410),
            (2, "nene", 425),
        )
    ),
    *(
        {
            "context": 11,
            "story_girl_axis": girl,
            "character": character,
            "portable_default_branch": "normal-date-branch",
            "assignments": [{
                "slot": 0,
                "selector": normal,
                "variant": 0,
                "conditional_selector": alternate,
                "conditional_policy": "alternate original date branch",
            }],
        }
        for girl, character, normal, alternate in (
            (0, "manaka", 107, 115),
            (1, "rinko", 188, 196),
            (2, "nene", 273, 281),
        )
    ),
    {
        "context": 19,
        "story_girl_axis": 0,
        "character": "manaka",
        "portable_default_branch": "normal",
        "assignments": [{
            "slot": 0,
            "selector": 106,
            "variant": 0,
            "conditional_selector": 487,
            "conditional_policy": (
                "service/mode outer gate and then snapshot bit 0x40 clear or "
                "runtime mode 4"
            ),
        }],
    },
    {
        "context": 20,
        "story_girl_axis": 1,
        "character": "rinko",
        "portable_default_branch": "service-variant-0",
        "assignments": [
            {
                "slot": 0,
                "selector": 587,
                "variant": 0,
                "variant_policy": "original service resolver; portable default 0",
            },
            {"slot": 1, "selector": 594, "variant": 0},
        ],
    },
    {
        "context": 21,
        "story_girl_axis": 2,
        "character": "nene",
        "portable_default_branch": "normal",
        "assignments": [{
            "slot": 0,
            "selector": 252,
            "variant": 0,
            "conditional_selector": 617,
            "conditional_policy": "original special-mode predicate",
        }],
    },
    *(
        {
            "context": 24,
            "story_girl_axis": girl,
            "character": character,
            "portable_default_branch": "fixed",
            "assignments": [{"slot": 0, "selector": selector, "variant": 0}],
        }
        for girl, character, selector in (
            (0, "manaka", 529),
            (1, "rinko", 595),
            (2, "nene", 659),
        )
    ),
    *(
        {
            "context": 25,
            "story_girl_axis": girl,
            "character": character,
            "portable_default_branch": "fixed-four-slot",
            "assignments": [
                {"slot": slot, "selector": selector, "variant": 0}
                for slot, selector in enumerate(selectors)
            ],
        }
        for girl, character, selectors in (
            (0, "manaka", (1004, 1005, 1006, 1003)),
            (1, "rinko", (1011, 1012, 1013, 1010)),
            (2, "nene", (1018, 1019, 1020, 1017)),
        )
    ),
)

CHARACTERS = {"m": "manaka", "n": "nene", "r": "rinko"}
CHARACTER_AXES = {"m": 0, "n": 1, "r": 2}
STORY_GIRLS = (
    (0, "manaka", 0),
    (1, "rinko", 2),
    (2, "nene", 1),
)
BASE_APPEARANCE_PROFILES = {
    "manaka": {
        "hair_package": 239,
        "hair_model": "m_00_000",
        "code_loader_evidence": {
            "status": (
                "arm_component_resource_path_and_logical_to_physical_"
                "package_mapping_verified_"
                "startup_owner_not_yet_traced"
            ),
            "component_event_runtime_address_hex": "0x001d08cc",
            "component_slot_value": 3,
            "component_selection_runtime_address_hex": "0x001d0bb0",
            "package_literal_runtime_address_hex": "0x001d0d5c",
            "package_literal_file_offset_hex": "0x000d0d5c",
            "package_resource_id_hex": "0x00f00001",
            "package_literal_u32": 0x00F00001,
            "logical_package_id": 240,
            "physical_package_id": 239,
            "package_order_index_one_based": 1,
            "package_order_asset": "Textures__m_00_000_ha1.texi",
            "resource_list_submit_call_runtime_address_hex": "0x001d0e7c",
            "startup_model_owner_status": "not_yet_traced",
        },
        "hair_cloth_components": (
            "m_00_000_hair.yaml",
            "m_00_000_ribbon.yaml",
            "m_00_000_tail.yaml",
        ),
        "hair_length_component": "m_00_000_growth.yaml",
        "body_cloth_components": (
            "m_01_000_scarf.yaml",
            "m_01_000_skirt.yaml",
        ),
        "components": (
            ("body", 313, "m_01_000"),
            *(("lower_{:02d}".format(index), 718, "m_04_000_{:02d}".format(index))
              for index in range(7)),
            ("hair", 239, "m_00_000"),
            ("face", 236, "m_face"),
            ("hands", 238, "m_hand"),
        ),
    },
    "rinko": {
        "hair_package": 1563,
        "hair_model": "r_00_200",
        "code_loader_evidence": {
            "status": (
                "arm_fashion_registration_fallback_verified_"
                "not_renderer_loader"
            ),
            "fashion_registration_runtime_address_hex": "0x0028748c",
            "character_mode_switch_runtime_address_hex": "0x00287794",
            "fallback_registration_runtime_address_hex": "0x002877e8",
            "package_literal_runtime_address_hex": "0x00287838",
            "package_literal_file_offset_hex": "0x00187838",
            "package_literal_u32": 1563,
            "registration_tail_call_runtime_address_hex": "0x002877ec",
            "registration_target_runtime_address_hex": "0x0028013c",
            "visible_model_loader_status": "not_yet_traced",
        },
        "hair_cloth_components": (
            "r_00_200_hair.yaml",
            "r_00_200_tail.yaml",
        ),
        "hair_length_component": "r_00_200_growth.yaml",
        "body_cloth_components": ("r_01_000_skirt.yaml",),
        "components": (
            ("body", 1585, "r_01_000"),
            *(("lower_{:02d}".format(index), 1989, "r_04_000_{:02d}".format(index))
              for index in range(7)),
            ("hair", 1563, "r_00_200"),
            ("face", 1511, "r_face"),
            ("hands", 1514, "r_hand"),
        ),
    },
    "nene": {
        "hair_package": 924,
        "hair_model": "n_00_100",
        "code_loader_evidence": {
            "status": "direct_package_path_not_yet_traced",
        },
        "hair_cloth_components": ("n_00_100_hair.yaml",),
        "hair_length_component": "n_00_100_growth.yaml",
        "body_cloth_components": (
            "n_01_000_scarf.yaml",
            "n_01_000_skirt.yaml",
        ),
        "components": (
            ("body", 971, "n_01_000"),
            *(("lower_{:02d}".format(index), 1371, "n_04_000_{:02d}".format(index))
              for index in range(7)),
            ("hair", 924, "n_00_100"),
            ("face", 896, "n_face"),
            ("hands", 898, "n_hand"),
        ),
    },
}
FSP_IDENTITIES = {
    "fashion_cloth_param_m.fsp": (6252, "8ba1d75fd068c307ed6eed1072c532e5782d480c902ca0ddb7f243ad952590f4"),
    "fashion_cloth_param_n.fsp": (6378, "16f58e3615ac6b256d8a5f99cbb2670520e7c1f0d4d3193f9de6104c3cea3718"),
    "fashion_cloth_param_r.fsp": (6352, "a3167c2d79394105289850d5e0a1710d47b325345a24bb2f6c62ef43b0f38900"),
    "fashion_hair_param_m.fsp": (300, "c48b9f7c9fe0eea482b242027d664660a618ea313a19f8436143d0ce4b5e6039"),
    "fashion_hair_param_n.fsp": (295, "f0d6ceb2be3b88b308decc48ed7b109e620ace01e948fc20f57439af87aa26fe"),
    "fashion_hair_param_r.fsp": (295, "662627205f5865c1edbfdaefb6a740dcd10b03bb8112fb61faf07aaa1b994611"),
    "fashion_item_param.fsp": (9464, "290a64d69c34ffc065a2a76964a2fa5340817d52f621c91e8db4b38baef8d1f2"),
    "fashion_leg_param_m.fsp": (1770, "161bc1050648a6749a7de21f76163a9b5174a98f6ddfcc47ad18f274f54ffb4a"),
    "fashion_leg_param_n.fsp": (1390, "e5148172a7a0d2974822f310d23245110fcd3fce62c31d89ded4669a644865f7"),
    "fashion_leg_param_r.fsp": (1350, "56189cca2b1cc55a88c2ca2bb7d4b1a93ac9a779af627fc6442e30cbd48e39be"),
}

ARM_REGIONS = (
    (0x003F7410, 0x3C, "426b572b8157743a443507b827ed1db8ac7a651bd06e9a66ee719ee173e144fe", "fashionSetCloth_handler"),
    (0x003F744C, 0x3C, "8dcc7ad3befff9686f6365bef82edfae7f8277ea2957f86997b8b0b655625656", "fashionAddItem_handler"),
    (0x003F7488, 0x30, "7ef348293e4abc4d93b51ed2b91c343e3dccbdd20193e4521b3740be25790b20", "fashionRemoveItem_handler"),
    (0x003F74E0, 0x5C, "749d013ff8ef82111d4b33451f5901495d124e847e86fb519c6c7c6a4b1fc5e2", "fashionSetHairType_handler"),
    (0x003F7638, 0x1A4, "c9bd76a7f174a2de1e82259c1000a7053202b5cd59d90eaa81f60e155ee5ca46", "fashionCoordinate_handler"),
    (0x00417478, 0x3D0, "8a6d675b52c9b0063bc6bc5871b76a15ffb13a950645798ab02688bcf7a7e981", "FSP_record_initializers_and_lookups"),
    (0x00418308, 0x58C, "33f2da39948a4cf9d6b744e53a0de723e5cff7512f28a0c206dfb471338d3108", "cloth_and_leg_lookup"),
    (0x00419140, 0x190, "46fe44ac61bad4c6a581b0f7f5d4bf455fdbdc4ae73b1bb75e2aace66e67cf24", "cloth_implicit_item_lookup"),
    (0x004192D0, 0x50, "520095d7f8b31352df8bce33e96b054ac84eaca27d1ea752dafd8b30f572d82b", "selector_resource_lookup"),
    (0x004220F4, 0xC0, "0165d1133e41ed8c6ff89aad19a0134b34022b5dcce1b96d92bc789ba4115dcb", "fashionSetCloth_owner"),
    (0x00418A60, 0xC0, "f081a6304b3215444f7abaadf916b1dd2d10f4611bc59f2a29f4a34811344aae", "hair_tuple_to_selector_lookup"),
    (0x00421F7C, 0xB8, "fad1d0d561497c00885f091e5bc3f4024d46af37a8e45cc988337319e430bb7f", "fashion_snapshot_lazy_initializer"),
    (0x0041D5B4, 0xD8, "ef8a469669429972af76c6ad041af853f978e890408f35f6a10011e0a4fe4959", "coordinate_body_slot_fallback"),
    (0x00419B00, 0x98, "5811f0f748f6f1b6885ebf35d39d144c586824a6c3f821b773ddaa38c0933e65", "fashionCoordinate_context_19_rule"),
    (0x003F7790, 0x20, "cb6288557e0b7f2f0a483da2d4dcc0dbc8f90e039a4e48a88da7b8f622cd6696", "fashionLock_handler"),
    (0x003F77B0, 0x2C, "bfc05ff7adaf516086cb7cbd7201a1957dc969c25aa2c1b41490f38873ae75b6", "fashionSetMP3Equip_handler"),
    (0x003F77DC, 0x20, "dcbc00322b48a07261eced99ba109bad6299ac66491f2b882ce8613dd2e35c0e", "fashionSetCoatEquip_handler"),
    (0x003F77FC, 0x2C, "9b5c29b1190a70ba71ee272475ca01aed4217627c98de0e87f0229ef2770ce7f", "fashionSetOuterEquip_handler"),
    (0x003F7828, 0x38, "65532795e73bfdeb208bb4caeac792be057f2362b216d06f26ef4e73567bf757", "fashionInitPresentBox_handler"),
    (0x003F7860, 0x30, "be2f2b90d531db9a5ab6228acef421d511308498dcd717e7b22a7bdfc5f624f8", "fashionSetPresentBoxVisible_handler"),
    (0x0041D7AC, 0x158, "e22e27c43d91eaf7c28889c04db842b5680d528673bc1bcdcd2b2218aea0d679", "Rinko_MP3_equipment_composition"),
    (0x00421D6C, 0x78, "c9988b563ed802ff926775ce7d2d810810d5acfb84218a9853588764f34596cf", "fashion_item_slot_insertion"),
    (0x00423E8C, 0x14, "1c0553e4dbcfc6d93546c88783838f1d1b0431f8a6fe02d8a47660be7b7f706c", "default_hair_field_04_lookup"),
    (0x0042556C, 0x38, "2fdd11f22c269af1bba8167140e4870fa86794302e9092e898885b28625a39cd", "effective_hair_type_from_snapshot"),
    (0x00426418, 0x2D4, "fcae527b7cf33f966546579f727611cda009c526758716a90db28f30e04bff30", "fashion_snapshot_constructor"),
    (0x00412D60, 0x50, "5721c434b42d4992283fb1bf31943550416b4806197622ed32b7da31ad1f7a15", "role_default_descriptor_initializer"),
    (0x0041309C, 0x94, "b0a61598a0a4f354ca701db9345e39c5d32d2593efa98fa5bb6a2e9bfff3f5c9", "descriptor_invalid_initializer"),
    (0x00413158, 0xC4, "4610793391defaf3ee8519734f18f0b1e26db7ad237010ba29968992aa6995c0", "descriptor_copy"),
    (0x001FDD30, 0x90, "1fd36f3e9c25c9b54714d98ee363a05e08392ac2fdda14ecf8b8492179260f1e", "model_owner_constructor_prefix"),
    (0x001FC730, 0x30, "0da945cd5f6b893ad05b89acae0d339a013088255a038bcb7c0e4f6b667b3f5c", "owner_descriptor_setter"),
    (0x001FD548, 0x78, "176533ab783b3fe4ce8ed192d6b4bf7340fb46cbea5a74d0df1e80353ad46c4b", "model_owner_descriptor_apply"),
    (0x00230DA0, 0x14, "fdb47a5ef06161f77ecfaee2c017d6488777f1762d42b0d00964c5799d6fdd26", "descriptor_setter_forwarder"),
    (0x004EA9D4, 0x88, "92fcb46c8bfcafcb92dc69bbf5b8949f6e948f49b67c4c317d49195f8d7dc0c8", "visible_character_descriptor_update"),
    (0x004EAC2C, 0x124, "1e22e6d728dd905f2429fc5e7bf4739ef65befdf584bb53a3240b1f4aae2d448", "visible_character_controller_initializer"),
    (0x004EB1DC, 0xB0, "2a7448591b2f31648931b9b1521f3b3a46ec88aa55be74ef175698e657aefdd0", "visible_character_controller_constructor"),
    (0x0041EC18, 0x2E0, "b6a0b4fd645ba57e4682aba2b5b9768431ce62da8e94dfcaf0a171fc38f87bd2", "runtime_descriptor_initializer"),
    (0x004223C8, 0xF8, "0eca91a18291ba3a6ace1564f1c1191cf355ffe93164df8ee1dc58f2b7e07241", "role_fashion_state_constructor"),
    (0x00423C28, 0xA8, "1a8e72e0054af089e3dae64d35312da289f6ddae809f9f1fe28cf9444decc4d2", "role_fashion_state_lookup"),
    (0x005BA6C8, 0x258, "763a29ffd95f6b33a5d0929e7aee5a641de41890018d953030e80d345eef5de7", "visible_descriptor_normalizer"),
    (0x005BB3EC, 0x134, "8fe8f0ab7e8c89bc2ef4e894062c3ee00c12f84e7bd9fdaaf1e4b8bbed40765e", "visible_hair_resource_assembly"),
    (0x00201588, 0x340, "144d3a82531d81ddfd9529143dc04378fc7dbd082004ce67d6ad4b1fe62a23dc", "fixed_hair_auxiliary_resource_lookup"),
    (0x0072C5B0, 0x56C, "652addb087048255cfa2a51e53fa5e727cee340def0d6c108616cbbff8950dcf", "descriptor_hair_auxiliary_resource_lookup"),
    (0x001D0A3C, 0x444, "21155a6dcb702c29d27e5a3b13e6f061ddd03ba6666d1d6088ee2ab03130599e", "Manaka_model_component_resource_selection_and_m_00_000_literal"),
    (0x0028013C, 0x54, "71472be25669d543c9af8c029b0d0e3516435d8879560f950900b591b3baab76", "fashion_item_registration_and_owned_bitset_gate"),
    (0x0028748C, 0x3B0, "d8fbcd132caa41a3698e4e4b03d743da34ea25d8e1b454e8b2f2018d06ea72b3", "Rinko_fashion_registration_and_r_00_200_fallback"),
    (0x0026C724, 0xD0, "b627890653fa8e3a739e9f7a2ff68d10599a03046db543a36339dfe77a456dc8", "active_character_record_constructor"),
    (0x00155750, 0x50, "8e33e50084060b70ba1a7895ec9a96bd0e58d4cf08cc74aebab7aafb8bdc979d", "fashion_snapshot_exact_copy"),
    (0x007ABB30, 0x09, DEFAULT_HAIR_COLOR_TABLE_SHA256, "default_hair_rgb_by_story_girl"),
    (0x007ABB51, 0x03, DEFAULT_HAIR_FIELD_04_TABLE_SHA256, "default_hair_field_04_by_story_girl"),
    (0x007AB81E, 0x12, ROLE_DEFAULT_DESCRIPTOR_TABLE_SHA256, "role_default_visible_descriptor_tables"),
    (0x0079D69C, 0x0C, VISIBLE_HAIR_BASE_RESOURCE_TABLE_SHA256, "visible_hair_base_resource_table"),
)

PACKAGE_HEADER = re.compile(r"^\[Package (\d+) at offset 0x[0-9A-Fa-f]+\]$")
EXTRACTING = re.compile(r'^Extracting (?:compressed )?file "(.+)"\.\.\.$')
NUMBERED_MODEL = re.compile(r"([mnr]_(?:00|01|02|03|04)_\d{3})(?:_|\.)", re.IGNORECASE)
ACCESSORY_MODEL = re.compile(r"i_(hand|head|neck)_(\d{3})", re.IGNORECASE)
LOWER_COMPONENT = re.compile(r"^[mnr]_04_\d{3}_\d{2}$")


class FormatError(ValueError):
    pass


def sha256_bytes(value: bytes) -> str:
    return hashlib.sha256(value).hexdigest()


def project_path(path: Path, project: Path) -> str:
    try:
        return path.resolve().relative_to(project.resolve()).as_posix()
    except ValueError:
        return str(path.resolve())


def read_verified(path: Path, expected_size: int, expected_hash: str) -> bytes:
    value = path.read_bytes()
    if len(value) != expected_size or sha256_bytes(value) != expected_hash:
        raise FormatError(f"identity mismatch for {path}")
    return value


def arm_u32(code: bytes, runtime_address: int) -> int:
    offset = runtime_address - CODE_IMAGE_BASE
    if offset < 0 or offset + 4 > len(code):
        raise FormatError(f"ARM address outside code.bin: 0x{runtime_address:08x}")
    return struct.unpack_from("<I", code, offset)[0]


def mdl_integer_array(path: Path, parameter_name: str) -> list[int]:
    if not path.is_file():
        raise FormatError(f"missing model descriptor: {path}")
    root = ElementTree.parse(path).getroot()
    for parameter in root.iter("Parameter"):
        if parameter.attrib.get("Name") != parameter_name:
            continue
        values = parameter.find("Values")
        if values is not None:
            return [int(value.text) for value in values.findall("Value")]
    raise FormatError(f"{path} has no {parameter_name} IntegerArray")


def arm_branch_target(code: bytes, runtime_address: int) -> int:
    instruction = arm_u32(code, runtime_address)
    if ((instruction >> 25) & 0x7) != 0x5:
        raise FormatError(f"expected ARM B/BL at 0x{runtime_address:08x}")
    displacement = instruction & 0x00FFFFFF
    if displacement & 0x00800000:
        displacement -= 0x01000000
    return runtime_address + 8 + (displacement << 2)


def arm_pc_literal_target(code: bytes, runtime_address: int) -> int:
    instruction = arm_u32(code, runtime_address)
    is_single_data_transfer = ((instruction >> 26) & 0x3) == 0x1
    is_immediate_offset = ((instruction >> 25) & 0x1) == 0
    is_preindexed_load = (
        ((instruction >> 24) & 0x1) == 1
        and ((instruction >> 20) & 0x1) == 1
    )
    uses_pc = ((instruction >> 16) & 0xF) == 0xF
    if not (
        is_single_data_transfer
        and is_immediate_offset
        and is_preindexed_load
        and uses_pc
    ):
        raise FormatError(f"expected ARM PC-relative LDR at 0x{runtime_address:08x}")
    displacement = instruction & 0xFFF
    if ((instruction >> 23) & 0x1) == 0:
        displacement = -displacement
    return runtime_address + 8 + displacement


def arm_data_immediate(code: bytes, runtime_address: int) -> int:
    """Decode operand2 from an ARM data-processing immediate instruction."""
    instruction = arm_u32(code, runtime_address)
    if ((instruction >> 25) & 0x1) != 1:
        raise FormatError(
            f"expected ARM data immediate at 0x{runtime_address:08x}"
        )
    value = instruction & 0xFF
    rotation = ((instruction >> 8) & 0xF) * 2
    if rotation:
        value = ((value >> rotation) | (value << (32 - rotation))) & 0xFFFFFFFF
    return value


def cloth_implicit_item_rules(code: bytes) -> dict:
    """Extract the selector-to-item cases implemented by code.bin 0x00419140."""
    literal_item = arm_u32(code, arm_pc_literal_target(code, 0x00419160))
    literal_selector = arm_u32(code, arm_pc_literal_target(code, 0x004191B0))
    literal_result = arm_u32(code, arm_pc_literal_target(code, 0x00419290))
    selector_271 = (
        arm_data_immediate(code, 0x004191C4) +
        arm_data_immediate(code, 0x004191C8)
    )
    rows = [
        (arm_data_immediate(code, 0x00419178),
         [arm_data_immediate(code, 0x00419250)]),
        (arm_data_immediate(code, 0x00419180),
         [arm_data_immediate(code, 0x00419260)]),
        (arm_data_immediate(code, 0x00419188),
         [arm_data_immediate(code, 0x00419220)]),
        (arm_data_immediate(code, 0x00419164), [literal_item]),
        (arm_data_immediate(code, 0x00419194), [
            literal_item,
            arm_data_immediate(code, 0x00419240),
        ]),
        (arm_data_immediate(code, 0x0041919C),
         [arm_data_immediate(code, 0x00419280)]),
        (arm_data_immediate(code, 0x004191A4),
         [arm_data_immediate(code, 0x00419220)]),
        (arm_data_immediate(code, 0x00419150),
         [arm_data_immediate(code, 0x00419200)]),
        (selector_271, [arm_data_immediate(code, 0x00419210)]),
        (selector_271 + arm_data_immediate(code, 0x004191D0),
         [arm_data_immediate(code, 0x00419220)]),
        (selector_271 + arm_data_immediate(code, 0x004191D8),
         [arm_data_immediate(code, 0x00419270)]),
        (literal_selector, [literal_result]),
        (literal_selector + arm_data_immediate(code, 0x004191E4),
         [arm_data_immediate(code, 0x004192A0)]),
        (literal_selector + arm_data_immediate(code, 0x004191EC),
         [arm_data_immediate(code, 0x004192B0)]),
    ]
    if len({selector for selector, _ in rows}) != len(rows):
        raise FormatError("cloth implicit-item selector cases are not unique")
    return {
        "lookup_runtime_address_hex": "0x00419140",
        "insertion_runtime_address_hex": "0x00421d6c",
        "maximum_returned_items": 3,
        "rows": [
            {"cloth_selector": selector, "item_selectors": items}
            for selector, items in sorted(rows)
        ],
    }


def extraction_orders(path: Path) -> dict[int, list[str]]:
    active: Optional[int] = None
    result: dict[int, list[str]] = {}
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        match = PACKAGE_HEADER.match(line)
        if match:
            active = int(match.group(1))
            result.setdefault(active, [])
            continue
        match = EXTRACTING.match(line)
        if active is not None and match:
            result[active].append(match.group(1))
    return result


def logical_model_base(stem: str) -> str:
    return stem.rsplit("_", 1)[0] if LOWER_COMPONENT.fullmatch(stem) else stem


def model_index(image_root: Path) -> tuple[dict[str, list[Path]], dict[tuple[str, str], list[Path]]]:
    by_base: dict[str, list[Path]] = {}
    accessories: dict[tuple[str, str], list[Path]] = {}
    for path in sorted(image_root.glob("Package_*/*.bone")):
        stem = path.stem.lower()
        by_base.setdefault(logical_model_base(stem), []).append(path)
        match = re.match(r"^[mnr]_i_(hand|head|neck)_(\d{3})_", stem)
        if match:
            accessories.setdefault((match.group(1), match.group(2)), []).append(path)
    return by_base, accessories


def resolve_selector_resource(
    selector: int,
    resource_id: int,
    orders: dict[int, list[str]],
    image_root: Path,
    models: dict[str, list[Path]],
    accessories: dict[tuple[str, str], list[Path]],
    project: Path,
    native_descriptor: Optional[dict[str, object]] = None,
) -> dict:
    if native_descriptor is not None:
        portable_dependency = {
                "status": "intentional_null_resource",
                "model_bases": [],
                "model_components": [],
            }
        descriptor_type = str(native_descriptor["child_type"])
        descriptor_name = str(native_descriptor["child_name"])
        geometry_action = str(native_descriptor["geometry_action"])
        model_resolution = str(native_descriptor["model_resolution"])
        physical_value = native_descriptor["physical_package"]
        physical_package = (
            int(physical_value) if physical_value != "" else -1
        )
        order_index = int(native_descriptor["child_index"])
        model_bases: list[str] = []
        model_components: list[str] = []
        resolved_model = str(native_descriptor["resolved_model"])
        if geometry_action == "model_geometry":
            model_base = Path(resolved_model).stem
            component = (
                image_root
                / f"Package_{physical_package:05d}"
                / f"{model_base}.bone"
            )
            if not component.is_file():
                raise FormatError(
                    f"selector {selector} exact model descriptor has no "
                    f"extracted component: {component}"
                )
            model_bases.append(model_base)
            model_components.append(project_path(component, project))

        status = (
            "intentional_null_resource"
            if resource_id == 0
            else model_resolution
        )
        package = image_root / f"Package_{physical_package:05d}"
        order = orders.get(physical_package, [])
        order_asset = (
            order[order_index - 1]
            if order_index > 0 and order_index <= len(order)
            else None
        )
        return {
            "selector": selector,
            "resource_id": resource_id,
            "resource_id_hex": f"0x{resource_id:08x}",
            "encoded_package": resource_id >> 16,
            "physical_package": physical_package,
            "package_order_index_one_based": order_index,
            "package_order_asset": order_asset,
            "descriptor_type": descriptor_type,
            "descriptor_name": descriptor_name,
            "model_resolution": model_resolution,
            "geometry_action": geometry_action,
            "status": status,
            "model_bases": model_bases,
            "model_components": model_components,
            "portable_dependency_status": portable_dependency["status"],
            "portable_dependency_model_bases":
                portable_dependency["model_bases"],
            "portable_dependency_model_components":
                portable_dependency["model_components"],
            "portable_dependency_semantics": (
                "asset-build donor only; not a native geometry action"
            ),
            "candidate_model_bases_from_package_filenames": [
                Path(value).stem
                for value in str(
                    native_descriptor["package_model_candidates"]
                ).split(",")
                if value
            ],
            "package_index": project_path(package / "index.yaml.xml", project)
            if (package / "index.yaml.xml").is_file() else None,
        }

    raise FormatError("A native img.bin directory descriptor is required; extraction order is not a resource ID")


def signed_byte(value: int) -> int:
    return value - 256 if value >= 128 else value


def parse_cloth(path: Path, character: str) -> dict:
    data = path.read_bytes()
    counts = struct.unpack_from("<3H", data)
    position = 6
    sections = []
    roles = ("body_family", "upper_family", "waist_family")
    for section, (count, stride, role) in enumerate(zip(counts, (18, 12, 14), roles)):
        rows = []
        for index in range(count):
            raw = data[position + index * stride:position + (index + 1) * stride]
            selector, alternate = struct.unpack_from("<hh", raw)
            row = {
                "row_index_in_section": index,
                "selector": selector,
                "alternate_selector": alternate,
                "type": signed_byte(raw[4]),
                "field_05_signed": signed_byte(raw[5]),
                "variant": raw[6],
                "compatibility_mask": raw[7],
                "payload_bytes_08_onward": list(raw[8:]),
                "payload_u16_le_08_onward": [
                    struct.unpack_from("<H", raw, offset)[0]
                    for offset in range(8, stride - 1, 2)
                ],
                "raw_hex": raw.hex(),
            }
            if stride == 18:
                row["linked_leg_selector_at_12"] = struct.unpack_from("<h", raw, 12)[0]
            rows.append(row)
        sections.append({
            "section": section,
            "portable_role": role,
            "record_count": count,
            "record_stride": stride,
            "rows": rows,
        })
        position += count * stride
    if position != len(data):
        raise FormatError(f"cloth parser did not consume {path}")
    return {"character": character, "header_counts": list(counts), "sections": sections}


def parse_hair(path: Path, character: str) -> dict:
    data = path.read_bytes()
    if len(data) % 5:
        raise FormatError(f"hair table has a partial record: {path}")
    rows = []
    for index in range(len(data) // 5):
        raw = data[index * 5:(index + 1) * 5]
        selector, field_02, field_03, field_04 = struct.unpack("<HBBB", raw)
        rows.append({
            "row_index": index,
            "selector": selector,
            "field_02": field_02,
            "field_03": field_03,
            "field_04": field_04,
            "raw_hex": raw.hex(),
        })
    return {"character": character, "record_stride": 5, "rows": rows}


def parse_leg(path: Path, character: str) -> dict:
    data = path.read_bytes()
    if len(data) % 10:
        raise FormatError(f"leg table has a partial record: {path}")
    rows = []
    for index in range(len(data) // 10):
        raw = data[index * 10:(index + 1) * 10]
        selector, alternate = struct.unpack_from("<hh", raw)
        rows.append({
            "row_index": index,
            "selector": selector,
            "alternate_selector": alternate,
            "field_04_signed": signed_byte(raw[4]),
            "variant": raw[5],
            "compatibility_mask_u16": struct.unpack_from("<H", raw, 6)[0],
            "field_08": raw[8],
            "field_09_signed": signed_byte(raw[9]),
            "raw_hex": raw.hex(),
        })
    return {"character": character, "record_stride": 10, "rows": rows}


def parse_items(path: Path) -> dict:
    data = path.read_bytes()
    if len(data) % 13:
        raise FormatError(f"item table has a partial record: {path}")
    rows = []
    for index in range(len(data) // 13):
        raw = data[index * 13:(index + 1) * 13]
        rows.append({
            "row_index": index,
            "selector": struct.unpack_from("<h", raw)[0],
            "field_02_s16": struct.unpack_from("<h", raw, 2)[0],
            "field_04_s16": struct.unpack_from("<h", raw, 4)[0],
            "field_06_signed": signed_byte(raw[6]),
            "fields_07_to_10": list(raw[7:11]),
            "field_11_signed": signed_byte(raw[11]),
            "field_12": raw[12],
            "raw_hex": raw.hex(),
        })
    return {"record_stride": 13, "rows": rows}


def selectors_from_tables(characters: Iterable[dict], items: dict) -> set[int]:
    result = {int(row["selector"]) for row in items["rows"]}
    for character in characters:
        for section in character["cloth"]["sections"]:
            result.update(int(row["selector"]) for row in section["rows"])
        result.update(int(row["selector"]) for row in character["hair"]["rows"])
        result.update(int(row["selector"]) for row in character["leg"]["rows"])
    return result


def fashion_hair_defaults(
    code: bytes,
    characters: Sequence[dict],
    resources: Sequence[dict],
) -> list[dict]:
    table_offset = DEFAULT_HAIR_FIELD_04_TABLE_ADDRESS - CODE_IMAGE_BASE
    field_04_by_story_girl = code[table_offset:table_offset + len(STORY_GIRLS)]
    if (
        len(field_04_by_story_girl) != len(STORY_GIRLS)
        or sha256_bytes(field_04_by_story_girl)
        != DEFAULT_HAIR_FIELD_04_TABLE_SHA256
    ):
        raise FormatError("default hair field table does not match code.bin")
    color_table_offset = DEFAULT_HAIR_COLOR_TABLE_ADDRESS - CODE_IMAGE_BASE
    color_table = code[
        color_table_offset:
        color_table_offset + len(STORY_GIRLS) * 3
    ]
    if (
        len(color_table) != len(STORY_GIRLS) * 3
        or sha256_bytes(color_table) != DEFAULT_HAIR_COLOR_TABLE_SHA256
    ):
        raise FormatError("default hair color table does not match code.bin")

    characters_by_name = {
        str(character["character"]): character
        for character in characters
    }
    result = []
    for story_girl_axis, character_name, character_axis in STORY_GIRLS:
        character = characters_by_name[character_name]
        if int(character["character_axis"]) != character_axis:
            raise FormatError(
                f"{character_name} character axis differs from the original initializer"
            )
        field_04 = field_04_by_story_girl[story_girl_axis]
        matches = [
            row
            for row in character["hair"]["rows"]
            if int(row["field_02"]) == DEFAULT_HAIR_FIELD_02
            and int(row["field_04"]) == field_04
        ]
        if len(matches) != 1:
            raise FormatError(
                f"{character_name} initial hair tuple resolved to {len(matches)} FSP rows"
            )
        hair = matches[0]
        resource = resources[int(hair["selector"])]
        if len(resource["model_bases"]) != 1 or len(resource["model_components"]) != 1:
            raise FormatError(
                f"{character_name} initial hair selector does not resolve to one model"
            )
        result.append({
            "story_girl_axis": story_girl_axis,
            "character": character_name,
            "character_axis": character_axis,
            "hair_lookup_field_02": DEFAULT_HAIR_FIELD_02,
            "hair_lookup_field_04": field_04,
            "hair_selector": int(hair["selector"]),
            "hair_physical_package": int(resource["physical_package"]),
            "hair_model_base": resource["model_bases"][0],
            "hair_model_component": resource["model_components"][0],
            "hair_color_rgb": list(
                color_table[story_girl_axis * 3:(story_girl_axis + 1) * 3]
            ),
            "hair_record_raw_hex": hair["raw_hex"],
        })
    return result


def role_default_descriptor_contract(
    code: bytes,
    resources: Sequence[dict],
) -> dict:
    """Decode the three role defaults written by code.bin 0x00412d60.

    This is a descriptor fallback used by several owners, including the model
    subsystem.  It is deliberately kept separate from ``initial_appearances``:
    finding these selector defaults does not prove that they replace the
    direct 000/200/100 startup hair packages before the first visible frame.
    """

    table_offset = ROLE_DEFAULT_DESCRIPTOR_TABLE_ADDRESS - CODE_IMAGE_BASE
    payload = code[table_offset:table_offset + 0x12]
    if (
        len(payload) != 0x12
        or sha256_bytes(payload) != ROLE_DEFAULT_DESCRIPTOR_TABLE_SHA256
    ):
        raise FormatError("role default descriptor table does not match code.bin")
    if arm_pc_literal_target(code, 0x00412D60) != 0x00412DB0:
        raise FormatError("role default body-table literal moved")
    if arm_u32(code, 0x00412DB0) != 0x007AB824:
        raise FormatError("role default body-table address changed")
    if arm_pc_literal_target(code, 0x00412D7C) != 0x00412DB4:
        raise FormatError("role default hair-table literal moved")
    if arm_u32(code, 0x00412DB4) != 0x007AB81E:
        raise FormatError("role default hair-table address changed")
    if arm_branch_target(code, 0x00412DA8) != 0x004238A8:
        raise FormatError("role default RGB initializer call changed")

    values = struct.unpack("<9H", payload)
    hair_selectors = values[0:3]
    body_selectors = values[3:6]
    leg_selectors = values[6:9]
    color_offset = DEFAULT_HAIR_COLOR_TABLE_ADDRESS - CODE_IMAGE_BASE
    colors = code[color_offset:color_offset + 9]
    rows = []
    for story_girl_axis, character_name, character_axis in STORY_GIRLS:
        hair_selector = hair_selectors[story_girl_axis]
        body_selector = body_selectors[story_girl_axis]
        leg_selector = leg_selectors[story_girl_axis]
        rows.append({
            "story_girl_axis": story_girl_axis,
            "character": character_name,
            "character_axis": character_axis,
            "descriptor_offsets": {
                "body_selector": "0x000c",
                "leg_selector": "0x0014",
                "hair_selector": "0x0030",
                "hair_color_rgb": ["0x0034", "0x0035", "0x0036"],
            },
            "body_selector": body_selector,
            "body_model_bases": list(resources[body_selector]["model_bases"]),
            "leg_selector": leg_selector,
            "leg_model_bases": list(resources[leg_selector]["model_bases"]),
            "hair_selector": hair_selector,
            "hair_model_bases": list(resources[hair_selector]["model_bases"]),
            "hair_color_rgb": list(
                colors[story_girl_axis * 3:(story_girl_axis + 1) * 3]
            ),
        })
    return {
        "initializer_runtime_address_hex": "0x00412d60",
        "rgb_writer_runtime_address_hex": "0x004238a8",
        "story_axis_order": [name for _, name, _ in STORY_GIRLS],
        "rows": rows,
        "startup_semantics": (
            "descriptor fallback verified; the visible-character controller can "
            "preinitialize the owner descriptor, while the later visible "
            "normalizer independently falls back when body or hair is invalid. "
            "This table alone is not evidence that the first visible hairstyle "
            "is selector 0/45/61"
        ),
    }


def visible_hair_assembly_contract(
    code: bytes,
    orders: dict[int, list[str]],
    image_root: Path,
    models: dict[str, list[Path]],
    accessories: dict[tuple[str, str], list[Path]],
    project: Path,
    role_defaults: dict,
    resources: Sequence[dict],
    native_resource,
) -> dict:
    """Decode the selector/fixed component slots built by the hair path."""

    table_offset = VISIBLE_HAIR_BASE_RESOURCE_TABLE_ADDRESS - CODE_IMAGE_BASE
    payload = code[table_offset:table_offset + 0x0C]
    if (
        len(payload) != 0x0C
        or sha256_bytes(payload) != VISIBLE_HAIR_BASE_RESOURCE_TABLE_SHA256
    ):
        raise FormatError("visible hair base resource table does not match code.bin")
    if arm_pc_literal_target(code, 0x005BB42C) != 0x005BBCDC:
        raise FormatError("visible hair base-table literal moved")
    if arm_u32(code, 0x005BBCDC) != VISIBLE_HAIR_BASE_RESOURCE_TABLE_ADDRESS:
        raise FormatError("visible hair base-table address changed")
    # In the flags=0 descriptor path, 0x0072c5b0 handles slot 0.  Its only
    # jump-table range starts at selector 0x1ae, so role defaults 0/45/61
    # return through the zero fallback at 0x0072cb14.
    for address, expected_word in {
        0x0072C764: 0xE1D023F0,
        0x0072C768: 0xE2422C01,
        0x0072C76C: 0xE24220AE,
        0x0072C770: 0xE3520024,
        0x0072C774: 0x379FF102,
        0x0072CB14: 0xE3A00000,
    }.items():
        if arm_u32(code, address) != expected_word:
            raise FormatError(
                f"descriptor hair auxiliary lookup moved at 0x{address:08x}"
            )
    expected_calls = {
        0x005BB444: 0x0021F624,
        0x005BB45C: 0x0021F624,
        0x005BB4CC: 0x004132BC,
        0x005BB4D8: 0x0072C5B0,
        0x005BB4F0: 0x0021F624,
        0x005BB508: 0x0021F624,
        0x005BBD00: 0x0021F5B0,
        0x005BDDE8: 0x002018C8,
        0x005BDDF4: 0x006AE51C,
        0x006AE538: 0x006B0C0C,
        0x006B06FC: 0x00741DEC,
        0x006B0728: 0x00741DEC,
        0x006AC6FC: 0x00741C58,
        0x006AC708: 0x00690A38,
        0x006AC714: 0x006914E0,
        0x006AC720: 0x00692C68,
        0x00691578: 0x006B5854,
    }
    for call_site, expected_target in expected_calls.items():
        target = arm_branch_target(code, call_site)
        if target != expected_target:
            raise FormatError(
                f"visible hair assembly call at 0x{call_site:08x} moved to "
                f"0x{target:08x}"
            )
    for address, expected_word in {
        # 0x006b0c0c does not directly BL 0x006b06c0.  Both component
        # collections dispatch vtable slot +0x0c, whose concrete entry is
        # 0x006b06c0 in the verified code image.
        0x006B0CCC: 0xE590200C,
        0x006B0CD4: 0xE12FFF32,
        0x006B0D38: 0xE590300C,
        0x006B0D40: 0xE12FFF33,
        0x006B072C: 0xE1500006,
        0x006B0738: 0xE3A00000,
        0x006B073C: 0xE8BD81F0,
        # The second (+0x88) container always appends its draw row and stores
        # the registration result, including zero, in the parallel array.
        0x006AC7F0: 0xE7806101,
        0x006AC81C: 0xE2800001,
        0x006AC820: 0xE5840014,
        # Rendering iterates every draw row and resolves its stored association
        # through the logical-mesh container's +0x24 accessor.
        0x006B0BB8: 0xE5933028,
        0x006B0BBC: 0xE12FFF33,
        0x006AC6E0: 0xE5960000,
        0x006AC6F0: 0xE5922024,
        0x006AC6F4: 0xE12FFF32,
        # Association zero is explicitly rejected by the accessor and returns
        # the same sentinel as an absent/out-of-range registration.
        0x007417EC: 0xE3520000,
        0x007417F0: 0x13510000,
        0x00741804: 0xE59F0014,
    }.items():
        if arm_u32(code, address) != expected_word:
            raise FormatError(
                f"logical mesh duplicate guard moved at 0x{address:08x}"
            )
    if (
        arm_u32(code, LOGICAL_MESH_INSERT_VTABLE_SLOT_ADDRESS)
        != 0x006B06C0
    ):
        raise FormatError("logical mesh insert vtable entry moved")
    for address, expected_value, purpose in (
        (
            GEOMETRY_ASSOCIATION_INSERT_VTABLE_SLOT_ADDRESS,
            0x006AC7B0,
            "geometry association insert",
        ),
        (
            GEOMETRY_ASSOCIATION_DRAW_VTABLE_SLOT_ADDRESS,
            0x006AC6B4,
            "geometry association draw iteration",
        ),
        (
            LOGICAL_MESH_ASSOCIATION_ACCESS_VTABLE_SLOT_ADDRESS,
            0x007417E8,
            "logical mesh association access",
        ),
    ):
        if arm_u32(code, address) != expected_value:
            raise FormatError(f"{purpose} vtable entry moved")
    association_zero_sentinel_literal = arm_pc_literal_target(
        code,
        0x00741804,
    )
    if arm_u32(code, association_zero_sentinel_literal) != 0x009AB338:
        raise FormatError("association-zero sentinel moved")
    default_render_state_literal = arm_pc_literal_target(code, 0x00691574)
    if arm_u32(code, default_render_state_literal) != 0x009AB2F8:
        raise FormatError("default render-state global moved")

    resource_ids = struct.unpack("<3I", payload)
    # Whole-function hashes above lock 0x00201588 and 0x0072c5b0.  These are
    # the three exact results obtained by following the verified branches for
    # the role-default selector resources below.  Only Rinko produces a
    # fixed-slot auxiliary package.
    expected_fixed_auxiliary = {
        "manaka": 0x00000000,
        "rinko": 0x05F00000,
        "nene": 0x00000000,
    }
    rows = []
    for (story_girl_axis, character_name, character_axis), resource_id in zip(
        STORY_GIRLS,
        resource_ids,
    ):
        resource = resolve_selector_resource(
            -1,
            resource_id,
            orders,
            image_root,
            models,
            accessories,
            project,
            native_resource(resource_id),
        )
        if resource["geometry_action"] != "model_geometry" or not resource["model_bases"]:
            raise FormatError(
                f"{character_name} visible hair base resource has no model"
            )
        role_default = next(
            row
            for row in role_defaults["rows"]
            if row["story_girl_axis"] == story_girl_axis
        )
        selector_resource = resources[int(role_default["hair_selector"])]
        if (
            selector_resource["geometry_action"] != "model_geometry"
            or len(selector_resource["model_bases"]) != 1
            or len(resource["model_bases"]) != 1
        ):
            raise FormatError(
                f"{character_name} visible hair slots are not single models"
            )
        selector_logical_mesh_ids = mdl_integer_array(
            image_root
            / f"Package_{int(selector_resource['physical_package']):05d}"
            / f"{selector_resource['model_bases'][0]}.mdl.xml",
            "meshname",
        )
        fixed_logical_mesh_ids = mdl_integer_array(
            image_root
            / f"Package_{int(resource['physical_package']):05d}"
            / f"{resource['model_bases'][0]}.mdl.xml",
            "meshname",
        )
        shared_logical_mesh_ids = sorted(
            set(selector_logical_mesh_ids) & set(fixed_logical_mesh_ids)
        )
        selector_primary_resource_id = int(selector_resource["resource_id"])
        if int(role_default["hair_selector"]) >= 0x01AE:
            raise FormatError(
                f"{character_name} role-default selector entered the auxiliary table"
            )
        fixed_auxiliary_resource_id = expected_fixed_auxiliary[character_name]
        fixed_auxiliary = None
        if fixed_auxiliary_resource_id:
            physical_package = native_resource(fixed_auxiliary_resource_id)["physical_package"]
            fixed_auxiliary_package = image_root / (
                f"Package_{physical_package:05d}"
            )
            fixed_auxiliary_index = fixed_auxiliary_package / "index.yaml.xml"
            if not fixed_auxiliary_index.is_file():
                raise FormatError(
                    f"{character_name} fixed hair auxiliary package is missing"
                )
            root = ElementTree.parse(fixed_auxiliary_index).getroot()
            parameter_names = sorted({
                str(parameter.attrib.get("Name", ""))
                for parameter in root.iter()
                if parameter.tag.endswith("Parameter")
            })
            fixed_auxiliary = {
                "resource_id": fixed_auxiliary_resource_id,
                "resource_id_hex": f"0x{fixed_auxiliary_resource_id:08x}",
                "physical_package": physical_package,
                "package_index": project_path(fixed_auxiliary_index, project),
                "parameter_names": parameter_names,
                "has_tex_change": "tex_change" in parameter_names,
            }
        rows.append({
            "story_girl_axis": story_girl_axis,
            "character": character_name,
            "character_axis": character_axis,
            "resource_id": resource_id,
            "resource_id_hex": f"0x{resource_id:08x}",
            "physical_package": int(resource["physical_package"]),
            "package_order_index_one_based": int(
                resource["package_order_index_one_based"]
            ),
            "package_order_asset": resource["package_order_asset"],
            "model_bases": list(resource["model_bases"]),
            "model_components": list(resource["model_components"]),
            "descriptor_selector_primary_resource_id": selector_primary_resource_id,
            "descriptor_selector_primary_resource_id_hex": (
                f"0x{selector_primary_resource_id:08x}"
            ),
            "descriptor_selector_auxiliary_resource_id": 0,
            "descriptor_selector_auxiliary_resource_id_hex": "0x00000000",
            "fixed_role_auxiliary_resource_id": fixed_auxiliary_resource_id,
            "fixed_role_auxiliary_resource_id_hex": (
                f"0x{fixed_auxiliary_resource_id:08x}"
            ),
            "fixed_role_auxiliary": fixed_auxiliary,
            "descriptor_selector_logical_mesh_ids": selector_logical_mesh_ids,
            "fixed_role_logical_mesh_ids": fixed_logical_mesh_ids,
            "shared_logical_mesh_ids": shared_logical_mesh_ids,
            "fixed_role_unique_logical_mesh_ids": [
                value
                for value in fixed_logical_mesh_ids
                if value not in shared_logical_mesh_ids
            ],
        })
    return {
        "assembler_runtime_address_hex": "0x005bb3ec",
        "base_resource_load_runtime_address_hex": "0x005bb42c",
        "base_resource_table_runtime_address_hex": "0x0079d69c",
        "primary_selector_to_resource_runtime_address_hex": "0x004132bc",
        "auxiliary_hair_resource_runtime_address_hex": "0x0072c5b0",
        "fixed_role_auxiliary_resource_runtime_address_hex": "0x00201588",
        "resource_request_set_runtime_address_hex": "0x0021f624",
        "resource_request_set_key": "resource_id & 0xffff0000",
        "resource_request_wait_runtime_address_hex": "0x0021f5b0",
        "descriptor_selector_component_slot": 0,
        "descriptor_selector_component_offsets_hex": ["0x001c", "0x0020"],
        "fixed_role_component_slot": 3,
        "fixed_role_component_offsets_hex": ["0x0034", "0x0038"],
        "scene_component_loop_runtime_address_hex": "0x005bddd0",
        "component_auxiliary_merge_runtime_address_hex": "0x002018c8",
        "scene_component_attach_runtime_address_hex": "0x006ae51c",
        "scene_composite_add_runtime_address_hex": "0x006b0c0c",
        "logical_mesh_container_vtable_runtime_address_hex": "0x0082de54",
        "logical_mesh_insert_vtable_slot_offset_hex": "0x000c",
        "logical_mesh_insert_vtable_entry_runtime_address_hex": "0x0082de60",
        "logical_mesh_insert_dispatch_call_sites_hex": [
            "0x006b0cd4",
            "0x006b0d40",
        ],
        "logical_mesh_insert_runtime_address_hex": "0x006b06c0",
        "logical_mesh_key_runtime_address_hex": "0x00741dec",
        "geometry_association_container_vtable_runtime_address_hex": "0x0082dc90",
        "geometry_association_insert_vtable_entry_runtime_address_hex": "0x0082dc9c",
        "geometry_association_insert_runtime_address_hex": "0x006ac7b0",
        "geometry_association_draw_vtable_entry_runtime_address_hex": "0x0082dcb8",
        "geometry_association_draw_runtime_address_hex": "0x006ac6b4",
        "logical_mesh_association_access_vtable_entry_runtime_address_hex": "0x0082de78",
        "logical_mesh_association_access_runtime_address_hex": "0x007417e8",
        "association_zero_sentinel_runtime_address_hex": "0x009ab338",
        "default_render_state_global_runtime_address_hex": "0x009ab2f8",
        "draw_emit_runtime_address_hex": "0x00692c68",
        "logical_mesh_merge_policy": (
            "first_registration_wins_duplicate_draw_retained_with_"
            "association_zero"
        ),
        "rows": rows,
        "normal_flags_zero_submission_order": [
            "descriptor_selector_primary_resource",
            "optional_auxiliary_hair_resource",
            "fixed_role_base_resource",
        ],
        "verified_conclusion": (
            "the state-5 builder stores the descriptor selector pair in component "
            "slot 0 and the fixed per-role pair in component slot 3.  0x0021f624 "
            "only deduplicates and requests package resources by their high 16-bit "
            "package key.  The state-6 scene path later visits both slots, applies "
            "the optional pair operation through 0x002018c8, and submits each "
            "primary resource through 0x006ae51c.  0x006b0c0c dispatches both "
            "container insertions indirectly through vtable slot +0x0c; the "
            "concrete vtable entry at 0x0082de60 is 0x006b06c0.  That function "
            "compares incoming and registered logical mesh IDs through "
            "0x00741dec and returns zero on a duplicate.  That zero is not a "
            "request to hide the duplicate draw: 0x006ac7b0 still appends the "
            "draw row with association zero.  0x006ac6b4 later iterates every "
            "draw row, and 0x007417e8 resolves association zero to sentinel "
            "0x009ab338 before the command path falls back through the default "
            "render-state global at 0x009ab2f8.  The exact default render-state "
            "equations remain to be ported"
        ),
        "role_default_auxiliary_conclusion": (
            "0x0072c5b0 returns zero for role-default selectors 0/45/61.  "
            "0x00201588 also returns zero for the Manaka and Nene selector "
            "resources; Rinko returns 0x05f00000. Resolve it through the native "
            "archive directory and inspect rows.fixed_role_auxiliary: its index "
            "contains tex_change. The historical no-texture-change conclusion "
            "used the wrong physical package and is invalid"
        ),
        "portable_full_package_overlay": "rejected_not_native_equivalent",
        "portable_merge": (
            "duplicate_draw_preserved_default_render_state_unresolved"
        ),
    }


def visible_descriptor_pipeline_contract(code: bytes) -> dict:
    """Lock the native descriptor path that feeds the visible model assembler.

    The path has two fallback gates.  Setting owner+0x1d2 bypasses only the
    owner-level initializer at 0x001fd590.  The renderer-side normalizer at
    0x005ba6c8 still invokes 0x00412d60 whenever either the incoming body or
    hair selector is -1.  This distinction is essential when reasoning about
    the direct 000/200/100 component packages.
    """

    expected_branches = {
        0x004EB260: 0x0041309C,
        0x004EACA8: 0x00230DA0,
        0x00230DAC: 0x001FC730,
        0x004EAA34: 0x00423C28,
        0x004EAA44: 0x0041D7AC,
        0x004EAA50: 0x001FC730,
        0x001FC74C: 0x00413158,
        0x001FD590: 0x00412D60,
        0x001FD5B8: 0x005B89C4,
        0x004223E0: 0x0041309C,
        0x004224B4: 0x0041EC18,
        0x00423C68: 0x004223C8,
        0x00423C90: 0x0041EC18,
        0x0041EC28: 0x00421F7C,
        0x0041EDF4: 0x004208CC,
        0x0041EE04: 0x004175C0,
        0x0041EE5C: 0x00418A60,
        0x0041EE7C: 0x004238A8,
        0x0041EEC4: 0x00418A60,
        0x0041D90C: 0x00413158,
        0x005BA70C: 0x00413158,
        0x005BA914: 0x00412D60,
        0x005BB4CC: 0x004132BC,
        0x005BB4D8: 0x0072C5B0,
    }
    for call_site, expected_target in expected_branches.items():
        target = arm_branch_target(code, call_site)
        if target != expected_target:
            raise FormatError(
                f"visible descriptor call at 0x{call_site:08x} moved to "
                f"0x{target:08x}"
            )

    expected_words = {
        # owner constructor: initialized flag = 0
        0x001FDDB4: 0xE5C471D2,
        # owner setter: initialized flag = 1
        0x001FC758: 0xE5C101D2,
        # owner apply: read initialized flag
        0x001FD578: 0xE5D401D2,
    }
    for address, expected_word in expected_words.items():
        word = arm_u32(code, address)
        if word != expected_word:
            raise FormatError(
                f"visible descriptor instruction at 0x{address:08x} changed"
            )

    return {
        "descriptor_layout": {
            "byte_size_hex": "0x003c",
            "body_selector_offset_hex": "0x000c",
            "leg_selector_offset_hex": "0x0014",
            "hair_selector_offset_hex": "0x0030",
            "hair_color_rgb_offsets_hex": ["0x0034", "0x0035", "0x0036"],
        },
        "controller": {
            "constructor_runtime_address_hex": "0x004eb1dc",
            "descriptor_offset_hex": "0x0088",
            "descriptor_invalid_initializer_runtime_address_hex": "0x0041309c",
            "initializer_runtime_address_hex": "0x004eac2c",
            "initial_descriptor_forward_runtime_address_hex": "0x004eaca8",
            "update_runtime_address_hex": "0x004ea9d4",
            "fashion_state_provider_offset_hex": "0x00c4",
            "fashion_state_lookup_runtime_address_hex": "0x00423c28",
            "fashion_descriptor_composition_runtime_address_hex": "0x0041d7ac",
            "owner_descriptor_setter_runtime_address_hex": "0x001fc730",
        },
        "fashion_state": {
            "role_state_constructor_runtime_address_hex": "0x004223c8",
            "runtime_descriptor_initializer_runtime_address_hex": "0x0041ec18",
            "no_active_snapshot": {
                "body_selector_resolver_runtime_address_hex": "0x004208cc",
                "leg_selector_resolver_runtime_address_hex": "0x004175c0",
                "hair_tuple_resolver_runtime_address_hex": "0x00418a60",
                "hair_rgb_writer_runtime_address_hex": "0x004238a8",
            },
            "active_snapshot": {
                "hair_field_04_offset_hex": "0x0210",
                "hair_field_02_offset_hex": "0x0212",
                "hair_rgb_offset_hex": "0x025d",
                "hair_tuple_resolver_runtime_address_hex": "0x00418a60",
            },
        },
        "model_owner": {
            "constructor_runtime_address_hex": "0x001fdd30",
            "descriptor_offset_hex": "0x012c",
            "descriptor_initialized_flag_offset_hex": "0x01d2",
            "descriptor_setter_runtime_address_hex": "0x001fc730",
            "apply_runtime_address_hex": "0x001fd548",
            "owner_fallback_initializer_runtime_address_hex": "0x00412d60",
            "visible_model_forwarder_runtime_address_hex": "0x005b89c4",
        },
        "visible_normalizer": {
            "runtime_address_hex": "0x005ba6c8",
            "internal_descriptor_offset_hex": "0x009c",
            "fallback_when_body_or_hair_is_invalid_runtime_address_hex":
                "0x005ba914",
            "fallback_initializer_runtime_address_hex": "0x00412d60",
        },
        "visible_hair_assembler": {
            "runtime_address_hex": "0x005bb3ec",
            "primary_selector_to_resource_runtime_address_hex": "0x004132bc",
            "auxiliary_hair_resource_runtime_address_hex": "0x0072c5b0",
            "fixed_role_base_resource_load_runtime_address_hex": "0x005bb42c",
            "fixed_role_base_resource_table_runtime_address_hex": "0x0079d69c",
        },
        "verified_conclusion": (
            "the standard visible pipeline consumes a descriptor hair selector; "
            "owner+0x1d2 bypasses only the owner fallback, not the later visible "
            "normalizer fallback"
        ),
        "unresolved": (
            "startup owner state is not fully traced; do not infer a different "
            "startup hairstyle from extraction-order package numbers"
        ),
    }


def initial_appearances(
    defaults: Sequence[dict],
    selector_resources: Sequence[dict],
    image_root: Path,
    project: Path,
) -> list[dict]:
    defaults_by_character = {
        str(row["character"]): row
        for row in defaults
    }
    result = []
    for story_girl_axis, character_name, character_axis in STORY_GIRLS:
        profile = BASE_APPEARANCE_PROFILES[character_name]
        default = defaults_by_character[character_name]
        hair_package = int(profile["hair_package"])
        hair_model = str(profile["hair_model"])
        selector_matches = [
            row
            for row in selector_resources
            if (
                int(row.get("physical_package", -1)) == hair_package
                or hair_model in row.get("model_bases", [])
            )
        ]
        hair_directory = image_root / f"Package_{hair_package:05d}"
        hair_base = hair_directory / hair_model
        required_hair_files = [
            hair_base.with_suffix(".bone"),
            hair_base.with_suffix(".dae"),
            hair_base.with_suffix(".mdl.xml"),
            hair_base.with_suffix(".smat"),
            hair_directory / "index.yaml.xml",
            *(
                hair_directory / f"{name}.xml"
                for name in profile["hair_cloth_components"]
            ),
            hair_directory / f"{profile['hair_length_component']}.xml",
        ]
        missing_hair = [
            path
            for path in required_hair_files
            if not path.is_file()
        ]
        if missing_hair:
            raise FormatError(
                f"{character_name} base hair package is incomplete: "
                + ", ".join(str(path) for path in missing_hair)
            )

        base_components = []
        for role, physical_package, model_base in profile["components"]:
            package = image_root / f"Package_{int(physical_package):05d}"
            component = package / f"{model_base}.bone"
            if (
                not component.is_file()
                or not component.with_suffix(".dae").is_file()
                or not component.with_suffix(".smat").is_file()
                or not component.with_suffix(".mdl.xml").is_file()
            ):
                raise FormatError(
                    f"{character_name} base {role} component is incomplete: "
                    f"{component}"
                )
            base_components.append({
                "role": role,
                "physical_package": int(physical_package),
                "model_base": model_base,
                "model_component": project_path(component, project),
            })

        result.append({
            "story_girl_axis": story_girl_axis,
            "character": character_name,
            "character_axis": character_axis,
            # These two values initialize the hidden Fashion hair state used
            # by later partial fashionSetHairType calls. They do not choose
            # the visible startup hair.
            "hair_lookup_field_02": int(default["hair_lookup_field_02"]),
            "hair_lookup_field_04": int(default["hair_lookup_field_04"]),
            "hair_selector": -1,
            "hair_physical_package": hair_package,
            "hair_model_base": hair_model,
            "hair_model_component": project_path(
                hair_base.with_suffix(".bone"),
                project,
            ),
            "hair_color_rgb": list(default["hair_color_rgb"]),
            "hair_record_raw_hex": "",
            "hair_source": "direct_base_package",
            "hair_package_index": project_path(
                hair_directory / "index.yaml.xml",
                project,
            ),
            "hair_cloth_components": list(profile["hair_cloth_components"]),
            "hair_length_component": profile["hair_length_component"],
            "hair_asset_sha256": {
                suffix: sha256_bytes(
                    hair_base.with_suffix(suffix).read_bytes()
                )
                for suffix in (".bone", ".dae", ".smat")
            },
            "body_cloth_components": list(profile["body_cloth_components"]),
            "base_components": base_components,
            "evidence": {
                "status": (
                    "direct_base_resource_bundle_verified_"
                    "native_startup_selection_unresolved"
                ),
                "code_bin_default_family": int(
                    default["hair_lookup_field_04"]
                ),
                "fashion_selector_match_count": len(selector_matches),
                "code_loader": {
                    "status": "legacy_baseline_profile_not_native_startup_evidence",
                    "note": "Historical logical-id-minus-one loader claims were disproved by the native archive directory.",
                },
            },
        })
    return result


def fashion_snapshot_contract() -> dict:
    return {
        "byte_size": FASHION_SNAPSHOT_SIZE,
        "active_character_record_offset": FASHION_SNAPSHOT_ACTIVE_RECORD_OFFSET,
        "construction": {
            "constructor_runtime_address_hex": "0x00426418",
            "active_record_constructor_runtime_address_hex": "0x0026c724",
            "copy_runtime_address_hex": "0x00155750",
            "copy_size_immediate_hex": "0x00000334",
        },
        "constructor_fields": [
            {"offset_hex": "0x020c", "width": 4, "value": 0, "role": "state_flags"},
            {"offset_hex": "0x0210", "width": 1, "value": -1, "role": "hair_field_04_lazy_sentinel"},
            {"offset_hex": "0x0211", "width": 1, "value": -1, "role": "secondary_hair_field_sentinel"},
            {"offset_hex": "0x0212", "width": 1, "value": 0, "role": "hair_field_02"},
            {"offset_hex": "0x0213", "width": 1, "value": -1, "role": "auxiliary_hair_sentinel"},
            {"offset_hex": "0x0214", "width": 1, "value": 0, "role": "auxiliary_hair_state"},
            {"offset_hex": "0x025d", "width": 3, "value": [0, 0, 0], "role": "primary_hair_rgb"},
            {"offset_hex": "0x0260", "width": 3, "value": [0, 0, 0], "role": "secondary_hair_rgb"},
            {"offset_hex": "0x0263", "width": 1, "value": -1, "role": "profile_color_channel_sentinel"},
            {"offset_hex": "0x0264", "width": 1, "value": -1, "role": "profile_auxiliary_sentinel"},
            {"offset_hex": "0x0265", "width": 3, "value": [0, 0, 0], "role": "profile_color_parameters"},
            {"offset_hex": "0x02b6", "width": 1, "value": 0, "role": "primary_hair_color_mode"},
            {"offset_hex": "0x02b7", "width": 1, "value": 0, "role": "secondary_hair_color_mode"},
            {"offset_hex": "0x031a", "width": 1, "value": 0, "role": "effective_hair_override_mode"},
            {"offset_hex": "0x031c", "width": 1, "value": -1, "role": "lazy_initialization_sentinel"},
        ],
        "lazy_initialization": {
            "runtime_address_hex": "0x00421f7c",
            "guard_offset_hex": "0x0210",
            "guard_value": -1,
            "writes": [
                {
                    "offset_hex": "0x0210",
                    "role": "hair_field_04",
                    "source": "code.bin table 0x007abb51 through 0x00423e8c",
                },
                {"offset_hex": "0x0212", "role": "hair_field_02", "value": 0},
                {
                    "offset_hex": "0x025d",
                    "role": "primary_hair_rgb",
                    "source": "code.bin table 0x007abb30 through 0x00425528",
                },
                {
                    "offset_hex": "0x0260",
                    "role": "secondary_hair_rgb",
                    "source": "code.bin table 0x007abb30 through 0x00425878",
                },
                {"offset_hex": "0x031c", "role": "lazy_initialization_sentinel", "value": -1},
            ],
            "does_not_choose_body_or_leg_selectors": True,
        },
        "coordinate_body_fallback": {
            "runtime_address_hex": "0x0041d5b4",
            "trigger": "slot 3 is applied while body slot 0 is unset",
            "story_axis_order": ["manaka", "rinko", "nene"],
            "rows": [dict(row) for row in COORDINATE_BODY_FALLBACKS],
        },
        "coordinate_context_rules": {
            "dispatcher_runtime_address_hex": "0x00419320",
            "context_jump_table_runtime_address_hex": "0x00419660",
            "rules": [dict(row) for row in COORDINATE_CONTEXT_RULES],
            "scope_note": (
                "These rules are direct fashionCoordinate context effects. "
                "They are distinct from the slot-3 body fallback above."
            ),
        },
        "coordinate_fixed_compositions": {
            "dispatcher_runtime_address_hex": "0x00419320",
            "context_jump_table_runtime_address_hex": "0x00419660",
            "rows": [dict(row) for row in COORDINATE_FIXED_COMPOSITIONS],
            "scope_note": (
                "Only direct selector writes proven by the jump-table handlers "
                "are included. Resolver-backed contexts remain explicitly absent."
            ),
        },
        "owner_equipment_state": {
            "source_runtime_address_range_hex": [
                "0x003f7790",
                "0x003f788f",
            ],
            "fields": [
                {
                    "offset_hex": "0x005a",
                    "role": "fashion_coordinate_lock",
                    "encoding": "raw_u8",
                    "behavior": (
                        "nonzero returns from fashionCoordinate before the "
                        "context or any composition slot is changed"
                    ),
                },
                {
                    "offset_hex": "0x005b",
                    "role": "mp3_equip",
                    "encoding": "u8",
                },
                {
                    "offset_hex": "0x005c",
                    "role": "coat_equip",
                    "encoding": "raw_u8",
                },
                {
                    "offset_hex": "0x005d",
                    "role": "outer_equip",
                    "encoding": "boolean_u8",
                },
            ],
            "reset_policy": (
                "A fresh portable character state clears lock, MP3, coat, "
                "outer, present-box state, item membership, and composed "
                "cloth slots before lazy initial appearance is restored."
            ),
        },
        "scope_note": (
            "The constructor and lazy initializer create character appearance state, "
            "not a complete visible outfit. Body, lower, item, and accessory selectors "
            "are subsequently composed by fashionSetCloth/fashionCoordinate and the "
            "scenario commands."
        ),
    }


def mp3_equipment_rules(items: dict, item_resources: list[dict]) -> dict:
    """Encode the visible-descriptor branches at code.bin 0x0041d7ac.

    The equip byte at +0x5b remains untouched, but item slots and remapped
    clothing persist on the owner before the descriptor copy at 0x41d904.
    Nonmatching add_if_body_selector removes the first matching item. Remaps
    invoke 0x41d3ec with variant zero AFTER item insertion/removal; this setter
    clears manual items, applies linked legs and inserts cloth-derived items.
    LovePlusNativeMp3State executes this whole prefix and recursive setter.
    """

    item_selector = 389
    item = items["rows"][item_selector]
    resource = next(
        row for row in item_resources
        if row["selector"] == item_selector and row["story_girl_axis"] == 1
    )
    if (
        int(item["selector"]) != item_selector
        or item["raw_hex"] != "8501ffffffff010506de01ff00"
        or resource["main_resource_id"] != "0x097e0001"
    ):
        raise FormatError("Rinko MP3 item 389 no longer matches code.bin")

    off_remaps = [
        {"from_selector": 160, "to_selector": 164},
        {"from_selector": 161, "to_selector": 165},
    ]
    on_remaps = [
        {"from_selector": 164, "to_selector": 160},
        {"from_selector": 165, "to_selector": 161},
    ]
    common = {
        "story_girl_axis": 1,
        "character": "rinko",
        "owner_state_offset_hex": "0x005b",
        "item_selector": item_selector,
        "item_record_raw_hex": item["raw_hex"],
    }
    return {
        "rules": [
            {
                **common,
                "equip": 0,
                "fallback": False,
                "item_action": "remove",
                "item_body_selectors": [],
                "body_selector_remaps": off_remaps,
            },
            {
                **common,
                "equip": 1,
                "fallback": False,
                "item_action": "add_if_body_selector",
                "item_body_selectors": [160, 161],
                "body_selector_remaps": [],
            },
            {
                **common,
                "equip": 2,
                "fallback": False,
                "item_action": "add",
                "item_body_selectors": [],
                "body_selector_remaps": on_remaps,
            },
            {
                **common,
                "equip": -1,
                "fallback": True,
                "item_action": "remove",
                "item_body_selectors": [],
                "body_selector_remaps": off_remaps,
            },
        ]
    }


def build_document(
    code_path: Path,
    fsp_root: Path,
    image_root: Path,
    extraction_log: Path,
) -> dict:
    project = Path.cwd()
    code = read_verified(code_path, EXPECTED_CODE_SIZE, EXPECTED_CODE_SHA256)
    regions = []
    for address, size, expected_hash, purpose in ARM_REGIONS:
        payload = code[address - CODE_IMAGE_BASE:address - CODE_IMAGE_BASE + size]
        if sha256_bytes(payload) != expected_hash:
            raise FormatError(f"ARM region mismatch at 0x{address:08x}")
        regions.append({
            "runtime_address_hex": f"0x{address:08x}",
            "file_offset_hex": f"0x{address - CODE_IMAGE_BASE:08x}",
            "size": size,
            "sha256": expected_hash,
            "purpose": purpose,
        })

    if arm_pc_literal_target(code, 0x001D0BB0) != 0x001D0D5C:
        raise FormatError("Manaka component slot 3 no longer reads the verified literal")
    if arm_u32(code, 0x001D0D5C) != 0x00F00001:
        raise FormatError("Manaka component slot 3 is not logical package 240 resource 1")
    if arm_branch_target(code, 0x001D0E7C) != 0x0070E14C:
        raise FormatError("Manaka component resource list submit call changed")
    if arm_pc_literal_target(code, 0x002877E8) != 0x00287838:
        raise FormatError("Rinko fashion registration fallback literal moved")
    if arm_u32(code, 0x00287838) != 1563:
        raise FormatError("Rinko fashion registration fallback is not Package 1563")
    if arm_branch_target(code, 0x002877EC) != 0x0028013C:
        raise FormatError("Rinko fallback no longer targets fashion item registration")

    fsp_sources = {}
    for name, (size, expected_hash) in FSP_IDENTITIES.items():
        path = fsp_root / name
        read_verified(path, size, expected_hash)
        fsp_sources[name] = {
            "path": project_path(path, project),
            "bytes": size,
            "sha256": expected_hash,
        }

    offset = SELECTOR_TABLE_ADDRESS - CODE_IMAGE_BASE
    table_payload = code[offset:offset + SELECTOR_COUNT * 4]
    if sha256_bytes(table_payload) != SELECTOR_TABLE_SHA256:
        raise FormatError("fashion selector resource table hash mismatch")
    resource_ids = struct.unpack_from(f"<{SELECTOR_COUNT}I", table_payload)
    orders = extraction_orders(extraction_log)
    models, accessories = model_index(image_root)
    try:
        from .LovePlusCodeBinFashionMap import (
            EXPECTED_IMAGE_SHA256,
            EXPECTED_IMAGE_SIZE,
            attachment_node,
            decode_item_aux_table,
            decode_item_resources,
            decode_variant_aux_table,
            parse_package_log,
            resource_fields,
        )
    except ImportError:
        from LovePlusCodeBinFashionMap import (
            EXPECTED_IMAGE_SHA256,
            EXPECTED_IMAGE_SIZE,
            attachment_node,
            decode_item_aux_table,
            decode_item_resources,
            decode_variant_aux_table,
            parse_package_log,
            resource_fields,
        )
    image_path = image_root.parent / "img.bin"
    image = image_path.read_bytes()
    if (
        len(image) != EXPECTED_IMAGE_SIZE or
        sha256_bytes(image) != EXPECTED_IMAGE_SHA256
    ):
        raise FormatError(f"img.bin identity mismatch: {image_path}")
    native_packages = parse_package_log(extraction_log)
    resources = [
        resolve_selector_resource(
            selector,
            resource_id,
            orders,
            image_root,
            models,
            accessories,
            project,
            resource_fields(resource_id, native_packages, image),
        )
        for selector, resource_id in enumerate(resource_ids)
    ]
    variant_aux_resources = []
    for (selector, variant), resource_id in sorted(
        decode_variant_aux_table(code).items()
    ):
        row = resolve_selector_resource(
            selector,
            resource_id,
            orders,
            image_root,
            models,
            accessories,
            project,
            resource_fields(resource_id, native_packages, image),
        )
        row["variant"] = variant
        variant_aux_resources.append(row)

    characters = []
    for prefix, character in CHARACTERS.items():
        characters.append({
            "character": character,
            "character_axis": CHARACTER_AXES[prefix],
            "cloth": parse_cloth(fsp_root / f"fashion_cloth_param_{prefix}.fsp", character),
            "hair": parse_hair(fsp_root / f"fashion_hair_param_{prefix}.fsp", character),
            "leg": parse_leg(fsp_root / f"fashion_leg_param_{prefix}.fsp", character),
        })
    items = parse_items(fsp_root / "fashion_item_param.fsp")
    try:
        from .LovePlusNativeResourceIndex import NativeFashionFunctions
    except ImportError:
        from LovePlusNativeResourceIndex import NativeFashionFunctions
    native_functions = NativeFashionFunctions(code)
    leg_selectors = {row["selector"] for character in characters
                     for row in character["leg"]["rows"]}
    for resource in resources:
        resource["body_lower_slot_count"] = native_functions.body_lower_slot_count(
            resource["resource_id"])
        resource["lower_model_components"] = []
        if resource["selector"] in leg_selectors:
            for index in range(resource["resource_id"] & 0xFFFF):
                lower = resource_fields(resource["resource_id"] - index, native_packages, image)
                if lower["geometry_action"] != "model_geometry":
                    raise FormatError("Native lower-slot sequence contains a non-model descriptor")
                resource["lower_model_components"].append(project_path(
                    image_root / f"Package_{lower['physical_package']:05d}" /
                    (Path(lower["resolved_model"]).stem + ".bone"), project))
    default_lower_components = []
    for girl, resource_id in enumerate(struct.unpack_from("<3I", code, 0x0079D6B4 - CODE_IMAGE_BASE)):
        components = []
        for index in range(resource_id & 0xFFFF):
            lower = resource_fields(resource_id - index, native_packages, image)
            if lower["geometry_action"] != "model_geometry":
                raise FormatError("Native default lower sequence contains a non-model descriptor")
            components.append(project_path(image_root /
                f"Package_{lower['physical_package']:05d}" /
                (Path(lower["resolved_model"]).stem + ".bone"), project))
        default_lower_components.append({"story_girl_axis": girl, "model_components": components})
    decoded_item_resources = decode_item_resources(code)
    decoded_item_aux = decode_item_aux_table(code)
    item_resources = []
    for item in items["rows"]:
        selector = int(item["selector"])
        for story_girl_axis, character in enumerate(("manaka", "rinko", "nene")):
            main = resource_fields(
                decoded_item_resources[(selector, story_girl_axis)],
                native_packages,
                image,
            )
            auxiliary = resource_fields(
                decoded_item_aux.get(selector, 0),
                native_packages,
                image,
            )
            item_resources.append({
                "selector": selector,
                "story_girl_axis": story_girl_axis,
                "character": character,
                "attachment_node": attachment_node(selector, item),
                "assembly_path": (
                    "merged_main_component"
                    if attachment_node(selector, item) == 0
                    else "independent_child_model"
                ),
                **{f"main_{key}": value for key, value in main.items()},
                **{f"aux_{key}": value for key, value in auxiliary.items()},
            })
    referenced = selectors_from_tables(characters, items)
    if referenced != set(range(SELECTOR_COUNT)):
        raise FormatError("FSP selectors do not cover the dense 0..995 selector table")
    hair_defaults = fashion_hair_defaults(code, characters, resources)
    role_defaults = role_default_descriptor_contract(code, resources)
    visible_descriptor_pipeline = visible_descriptor_pipeline_contract(code)
    visible_hair_assembly = visible_hair_assembly_contract(
        code,
        orders,
        image_root,
        models,
        accessories,
        project,
        role_defaults,
        resources,
        lambda resource_id: resource_fields(resource_id, native_packages, image),
    )
    initial = initial_appearances(
        hair_defaults,
        resources,
        image_root,
        project,
    )
    snapshot = fashion_snapshot_contract()
    snapshot["cloth_implicit_items"] = cloth_implicit_item_rules(code)
    snapshot["mp3_equipment"] = mp3_equipment_rules(items, item_resources)

    status_counts = dict(sorted(Counter(row["status"] for row in resources).items()))
    return {
        "schema": SCHEMA,
        "sources": {
            "code_bin": project_path(code_path, project),
            "code_sha256": EXPECTED_CODE_SHA256,
            "selector_resource_table": {
                "runtime_address_hex": f"0x{SELECTOR_TABLE_ADDRESS:08x}",
                "file_offset_hex": f"0x{offset:08x}",
                "entry_count": SELECTOR_COUNT,
                "entry_stride": 4,
                "sha256": SELECTOR_TABLE_SHA256,
            },
            "fsp": fsp_sources,
            "extraction_log": project_path(extraction_log, project),
            "arm_regions": regions,
        },
        "native_command_abi": [
            {"function_id": 36, "name": "fashionSetCloth", "arguments_in_vm_push_order": ["optional_variant_u8", "selector_s16", "girl_axis"], "accepted_arity": [2, 3]},
            {"function_id": 37, "name": "fashionAddItem", "arguments_in_vm_push_order": ["selector_s16", "girl_axis"], "accepted_arity": [2]},
            {"function_id": 38, "name": "fashionRemoveItem", "arguments_in_vm_push_order": ["selector_s16", "girl_axis"], "accepted_arity": [2]},
            {"function_id": 40, "name": "fashionSetHairType", "arguments_in_vm_push_order": ["optional_field_1_s8", "optional_field_2_s8", "girl_axis"], "accepted_arity": [1, 2, 3]},
            {"function_id": 42, "name": "fashionSetSuntan", "arguments_in_vm_push_order": ["mode_s8", "optional_strength_u8", "girl_axis"], "accepted_arity": [2, 3]},
            {"function_id": 43, "name": "fashionCoordinate", "arguments_in_vm_push_order": ["coordinate_context_u8", "girl_axis"], "accepted_arity": [2]},
            {"function_id": 46, "name": "fashionSetCoatEquip", "arguments_in_vm_push_order": ["equip_raw_u8", "girl_axis"], "accepted_arity": [2]},
            {"function_id": 47, "name": "fashionSetOuterEquip", "arguments_in_vm_push_order": ["equip_bool", "girl_axis"], "accepted_arity": [2]},
        ],
        "record_layouts": {
            "cloth": {"header": "three little-endian u16 counts", "section_strides": [18, 12, 14], "lookup_key": "selector plus variant byte at offset 6"},
            "hair": {"stride": 5, "lookup_key": "selector s16 at offset 0"},
            "item": {"stride": 13, "lookup_key": "selector s16 at offset 0"},
            "leg": {"stride": 10, "lookup_key": "selector plus variant byte at offset 5"},
        },
        "fashion_snapshot": snapshot,
        "selector_resources": resources,
        "native_default_lower_components": default_lower_components,
        "item_resources": item_resources,
        "variant_aux_resources": variant_aux_resources,
        "characters": characters,
        "initial_appearances": initial,
        "fashion_hair_defaults": hair_defaults,
        "role_default_descriptor": role_defaults,
        "visible_descriptor_pipeline": visible_descriptor_pipeline,
        "visible_hair_assembly": visible_hair_assembly,
        "items": items,
        "validation": {
            "selector_count": SELECTOR_COUNT,
            "variant_aux_resource_count": len(variant_aux_resources),
            "fsp_selector_union_count": len(referenced),
            "fsp_selector_union_min": min(referenced),
            "fsp_selector_union_max": max(referenced),
            "selector_resource_status_counts": status_counts,
            "intentional_null_selectors": [row["selector"] for row in resources if row["status"] == "intentional_null_resource"],
            "portable_model_bound_selectors": sum(bool(row["model_components"]) for row in resources),
            "warning": "FSP fields without an ARM-proven business name remain field_N/raw; package/model bindings are exact, but texture-change application order is a later renderer concern.",
        },
    }


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate"))
    parser.add_argument("--code", type=Path, default=Path("extracted/partition0/exefs/code.bin"))
    parser.add_argument("--fsp-root", type=Path, default=Path("extracted/partition0/romfs/Image/Package_00086"))
    parser.add_argument("--image-root", type=Path, default=Path("extracted/partition0/romfs/Image"))
    parser.add_argument("--log", type=Path, default=Path("resource/metadata/extraction/nlpunpacker.log"))
    parser.add_argument("--output", type=Path, default=Path("resource/scripts/native_commands/fashion_contract_v1.json"))
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    args = build_parser().parse_args(argv)
    document = build_document(args.code, args.fsp_root, args.image_root, args.log)
    if args.command == "build":
        write_json(args.output, document)
        print(
            f"wrote {args.output}: selectors={document['validation']['selector_count']}, "
            f"model-bound={document['validation']['portable_model_bound_selectors']}"
        )
        return 0
    existing = json.loads(args.output.read_text(encoding="utf-8"))
    if existing != document:
        raise FormatError(f"{args.output} does not match the reproducible fashion contract")
    print(f"validated {args.output}: fashion contract is reproducible")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
