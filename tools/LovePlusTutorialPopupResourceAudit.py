"""Read-only checks for the retail TutorialPopup catalog and its 56 textures.

Index checks prove metadata identities only, never bundle payloads or UI output.
The catalog is a declared dependency group; every supported image/art ID is
required even when a particular script does not currently request that image.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import struct

from tools.LovePlusExternalContent import safe_relative_path
from tools.LovePlusNativeMaterialState import CODE_HASH
from tools.LovePlusTutorialPopupBuild import ART

ROOT = Path(__file__).resolve().parents[1]
PREFIX = 'LovePlusDemo/UI/TutorialPopup/'
RESOURCE = PREFIX + 'catalog'
CONSUMER = Path('Assets/LovePlusDemo/Scripts/LovePlusTutorialPopupPanel.cs')
DIRECTORY = Path('unity-assets/content/LovePlusDemo/UI/TutorialPopup')
ANIMATION = Path('resource/ui/animations/partition0/romfs/Image/Package_05249/SysPopup/anim/Pts_C_Com_Win02_Tag_Act01.bclan.json')
IMAGE_NAMES = tuple(f'TutorialImage_{i if i <= 34 else i + 66:03d}' for i in range(44))
RESOURCES = (RESOURCE,) + tuple(PREFIX + name for name in (*IMAGE_NAMES, *ART))
TARGETS = {'android': 'Android', 'ios': 'iOS'}


def canonical_address(resource: str) -> str:
    return ('Assets/LovePlusContent/' + resource + ('.json' if resource == RESOURCE else '.png')).lower()


def validate_index(index: dict, platform: str) -> list[dict]:
    target = TARGETS[platform]
    if not isinstance(index, dict) or index.get('schema') != 'loveplus-unity-index-v1' or index.get('target') != target:
        raise ValueError(f'TutorialPopup resource index must target {target}')
    assets, bundles = index.get('assets'), index.get('bundles')
    if (not isinstance(assets, list) or not isinstance(bundles, list) or
            any(not isinstance(row, dict) or not isinstance(row.get('resource'), str) for row in assets) or
            any(not isinstance(row, dict) for row in bundles)):
        raise ValueError('TutorialPopup resource index needs valid asset and bundle records')
    checked = []
    for resource in RESOURCES:
        selected = [row for row in assets if row['resource'].casefold() == resource.casefold()]
        if len(selected) != 1 or selected[0]['resource'] != resource:
            raise ValueError(f'Missing or duplicate required resource {resource}; rebuild matching {target} bundles/index')
        asset, address = selected[0], canonical_address(resource)
        aliases = [row for row in assets if isinstance(row.get('address'), str) and row['address'].casefold() == address]
        if asset.get('address') != address or len(aliases) != 1:
            raise ValueError(f'TutorialPopup resource address is not unique and canonical: {resource}')
        bundle = asset.get('bundle')
        if (not isinstance(bundle, str) or any(c in bundle for c in ':\0') or
                safe_relative_path(bundle) != bundle or not bundle.endswith('.bundle')):
            raise ValueError(f'Invalid TutorialPopup bundle path: {resource}')
        registered = [row for row in bundles if isinstance(row.get('path'), str) and row['path'].casefold() == bundle.casefold()]
        if len(registered) != 1 or registered[0]['path'] != bundle:
            raise ValueError('TutorialPopup bundle must have one canonical registered payload')
        record = registered[0]
        if (type(record.get('size')) is not int or record['size'] <= 0 or
                not isinstance(record.get('sha256'), str) or not re.fullmatch('[0-9a-f]{64}', record['sha256'])):
            raise ValueError('TutorialPopup bundle needs its actual positive size and SHA256')
        checked.append(dict(resource=resource, target=target, address=address, bundle=bundle,
                            size=record['size'], sha256=record['sha256'], payload_verified=False))
    return checked


def audit_source(root: Path) -> dict:
    from tools.LovePlusCapsuleResourceAudit import meta_guid, required_resources
    if RESOURCE not in required_resources(root):
        raise ValueError('TutorialPopup source audit requires its resource declaration')
    code = (root / 'extracted/partition0/exefs/code.bin').read_bytes()
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError('Unverified code.bin for TutorialPopup source audit')
    table = code[0x7c1c3c-0x100000:0x7c1c3c-0x100000+44*4]
    selectors = struct.unpack('<44I', table)
    folder = root / DIRECTORY
    catalog_path = folder / 'catalog.json'
    actual = json.loads(catalog_path.read_text(encoding='utf-8'))
    converted = root / 'resource/textures/converted/partition0/romfs/Image'
    sources = []
    for name in IMAGE_NAMES:
        matches = list(converted.glob(f'*/TutorialImg*/timg/{name}.png'))
        if len(matches) != 1:
            raise ValueError(f'Expected one original TutorialPopup image source: {name}')
        sources.append(matches[0])
    sources.extend(converted / 'Package_05249/SysPopup/timg' / (name + '.png') for name in ART)
    animation = (root / ANIMATION).read_bytes()
    #Retain the legacy catalog proof for existing content; closeFrames is the
    #title ornament loop and no longer controls the current window lifetime.
    frames = json.loads(animation)['sections']['pai1']['frame_size']
    if type(frames) is not int or frames <= 0:
        raise ValueError('Invalid TutorialPopup legacy title ornament duration')
    expected = dict(schema='loveplus-tutorial-popup-v1', codeSha256=CODE_HASH,
        tableSha256=hashlib.sha256(table).hexdigest(), closeFrames=frames,
        closeAnimationSha256=hashlib.sha256(animation).hexdigest(),
        images=[dict(index=i, selector=value, resource=PREFIX + IMAGE_NAMES[i]) for i, value in enumerate(selectors)],
        sources=[dict(name=source.stem, source=source.relative_to(root).as_posix(),
                      sha256=hashlib.sha256(source.read_bytes()).hexdigest()) for source in sources])
    canonical = lambda value: json.dumps(value, sort_keys=True, ensure_ascii=False, separators=(',', ':'))
    if canonical(actual) != canonical(expected):
        raise ValueError('TutorialPopup catalog differs from locked code, original images or animation; regenerate with tools.LovePlusTutorialPopupBuild')
    source_root = root / 'unity-assets/content/LovePlusDemo'
    import_root = root / 'Assets/LovePlusContent/LovePlusDemo'
    if not import_root.is_dir() or not import_root.samefile(source_root):
        raise ValueError('TutorialPopup Unity import must use the canonical resource link')
    paths = [catalog_path, *(folder / (name + '.png') for name in (*IMAGE_NAMES, *ART))]
    for source, path in zip(sources, paths[1:]):
        if path.read_bytes() != source.read_bytes():
            raise ValueError(f'TutorialPopup texture differs from original source: {path.name}')
    seen = set()
    files = {}
    for path in [folder, *paths]:
        meta = path.with_suffix(path.suffix + '.meta')
        guid, settings = meta_guid(meta)
        if guid in seen:
            raise ValueError('Duplicate TutorialPopup Unity GUID; restore original .meta files')
        seen.add(guid)
        importer = 'folderAsset: yes' if path == folder else 'TextScriptImporter:' if path == catalog_path else 'TextureImporter:'
        if not re.search(r'^' + re.escape(importer) + r'\s*$', settings, re.MULTILINE):
            raise ValueError(f'Wrong TutorialPopup Unity importer: {meta}')
        physicals = [meta] if path == folder else [path, meta]
        for physical in physicals:
            imported = root / 'Assets/LovePlusContent' / physical.relative_to(root / 'unity-assets/content')
            if not imported.is_file() or not imported.samefile(physical):
                raise ValueError(f'TutorialPopup import is missing or detached: {imported}')
            files[physical.relative_to(root).as_posix()] = hashlib.sha256(physical.read_bytes()).hexdigest()
    duplicate = root / 'Assets/Resources/LovePlusDemo/UI/TutorialPopup'
    if duplicate.exists() or duplicate.with_suffix('.meta').exists():
        raise ValueError('Duplicate TutorialPopup import in Assets/Resources')
    return dict(resource=RESOURCE, resource_count=len(RESOURCES), files=files, payload_verified=False)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=ROOT)
    parser.add_argument('--unity-index', type=Path)
    parser.add_argument('--platform', choices=TARGETS, default='android')
    parser.add_argument('--index-only', action='store_true')
    args = parser.parse_args(argv)
    if args.index_only and args.unity_index is None:
        parser.error('--index-only requires --unity-index')
    report = dict(schema='loveplus-tutorial-popup-resource-audit-v1', passed=False, source=None, index=None)
    try:
        if not args.index_only:
            report['source'] = audit_source(args.root.resolve())
        if args.unity_index:
            report['index'] = validate_index(json.loads(args.unity_index.read_text(encoding='utf-8')), args.platform)
        report['passed'] = True
    except (OSError, ValueError, KeyError, TypeError) as error:
        report['error'] = str(error)
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0 if report['passed'] else 2


if __name__ == '__main__':
    raise SystemExit(main())
