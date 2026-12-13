"""Read-only Capsule source/import and compiled-index checks; never build or repair assets."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

from tools.LovePlusExternalContent import safe_relative_path
from tools.LovePlusTutorialPopupResourceAudit import CONSUMER as TUTORIAL_CONSUMER, RESOURCE as TUTORIAL_RESOURCE
from tools.LovePlusDatePreparationResourceAudit import CONSUMER as DATE_PREPARATION_CONSUMER, RESOURCE as DATE_PREPARATION_RESOURCE

ROOT = Path(__file__).resolve().parents[1]
RESOURCE = 'LovePlusDemo/Runtime/CapsuleGallery/catalog'
SOURCE = Path('unity-assets/content') / (RESOURCE + '.json')
IMPORTED = Path('Assets/LovePlusContent') / (RESOURCE + '.json')
ADDRESS = IMPORTED.as_posix().lower()
TARGETS = {'android': 'Android', 'ios': 'iOS'}
SCHEMA = 'loveplus-capsule-resource-audit-v1'


REQUIREMENTS = Path('tools/offline_resource_requirements.json')
#0f5a923a predates the declaration file but already ships this real consumer.
LEGACY_CONSUMER = Path('Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.CapsuleHome.cs')


SUPPORTED_RESOURCES = (RESOURCE, TUTORIAL_RESOURCE, DATE_PREPARATION_RESOURCE)


def validate_requirements(resources) -> tuple[str, ...]:
    if (not isinstance(resources, (list, tuple)) or
            any(not isinstance(value, str) or value not in SUPPORTED_RESOURCES for value in resources) or
            len(set(resources)) != len(resources)):
        raise ValueError('Invalid or unsupported offline resource requirements declaration')
    return tuple(resources)


def requirements_from_declaration(declaration: dict | None, consumer_present: bool,
                                  tutorial_consumer_present: bool = False,
                                  date_preparation_consumer_present: bool = False) -> tuple[str, ...]:
    if declaration is None:
        return tuple(value for value, present in ((RESOURCE, consumer_present),
                     (TUTORIAL_RESOURCE, tutorial_consumer_present),
                     (DATE_PREPARATION_RESOURCE, date_preparation_consumer_present)) if present)
    resources = declaration.get('unityResources') if isinstance(declaration, dict) else None
    if (not isinstance(declaration, dict) or declaration.get('schema') != 'loveplus-offline-resource-requirements-v1' or
            not isinstance(resources, list)):
        raise ValueError('Invalid or unsupported offline resource requirements declaration')
    resources = validate_requirements(resources)
    if consumer_present and RESOURCE not in resources:
        raise ValueError('Capsule Home consumer is missing its required resource declaration')
    if tutorial_consumer_present and TUTORIAL_RESOURCE not in resources:
        raise ValueError('TutorialPopup Panel consumer is missing its required resource declaration')
    if date_preparation_consumer_present and DATE_PREPARATION_RESOURCE not in resources:
        raise ValueError('DatePreparation View consumer is missing its required resource declaration')
    return resources


def required_resources(root: Path) -> tuple[str, ...]:
    path = root / REQUIREMENTS
    #Select the actual worker revision, not the Python producer worktree.
    declaration = json.loads(path.read_text(encoding='utf-8')) if path.exists() else None
    if path.exists() and declaration is None:
        raise ValueError('Invalid null offline resource requirements declaration')
    return requirements_from_declaration(declaration, (root / LEGACY_CONSUMER).is_file(),
                                         (root / TUTORIAL_CONSUMER).is_file(),
                                         (root / DATE_PREPARATION_CONSUMER).is_file())


def validate_declared_index(index: dict, platform: str, root: Path) -> dict | None:
    checked = validate_required_index(index, platform, required_resources(root))
    if not checked:
        return None
    return checked[0] if len(checked) == 1 else dict(assets=checked, payload_verified=False)


def validate_required_index(index: dict, platform: str, required) -> list[dict]:
    """Expand only explicitly supported dependency groups for the actual code root."""
    from tools.LovePlusTutorialPopupResourceAudit import validate_index as validate_tutorial_index
    from tools.LovePlusDatePreparationResourceAudit import validate_index as validate_preparation_index
    checked = []
    for resource in validate_requirements(required):
        if resource == RESOURCE:
            checked.append(validate_index(index, platform))
        elif resource == TUTORIAL_RESOURCE:
            checked.extend(validate_tutorial_index(index, platform))
        elif resource == DATE_PREPARATION_RESOURCE:
            checked.extend(validate_preparation_index(index, platform))
    return checked


def expected_catalog(root: Path) -> dict:
    #The existing extractor reads locked native tables, text and the three real
    #SBN routes. The already-proven hidden predicate is reused without Unicorn.
    from tools.LovePlusCapsuleGalleryCatalog import CODE_HASH, extract_catalog
    from tools.LovePlusFriendGalleryEvidence import MainText
    code = (root / 'extracted/partition0/exefs/code.bin').read_bytes()
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError('Unverified code.bin for Capsule source audit')
    proof = json.loads((ROOT / 'tools/data/capsule_gallery_native.json').read_text(encoding='utf-8'))
    if proof.get('code_sha256') != CODE_HASH:
        raise ValueError('Unverified Capsule hidden-predicate evidence')
    hidden = {(row['girl'], row['index']): row['hidden'] for row in proof['rows']}
    if len(hidden) != 123:
        raise ValueError('Incomplete Capsule hidden-predicate evidence')
    text = root / 'extracted/patch/SystemData/TextResource/textresource_jpn.trb'
    if not text.is_file():
        text = root / 'extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb'
    raw = text.read_bytes()
    result = extract_catalog(code, MainText(raw), root / 'extracted/partition0/romfs/script/bin/script',
                             lambda girl, index: int(hidden[(girl, index)]))
    result['sourceTextSha256'] = hashlib.sha256(raw).hexdigest()
    return result


def meta_guid(path: Path) -> tuple[str, str]:
    raw = path.read_text(encoding='utf-8')
    guids = re.findall(r'^guid: ([0-9a-fA-F]{32})\s*$', raw, re.MULTILINE)
    if len(guids) != 1:
        raise ValueError(f'Missing or ambiguous Unity GUID: {path}; restore its original .meta')
    return guids[0].lower(), raw


def audit_source(root: Path) -> dict:
    if RESOURCE not in required_resources(root):
        raise ValueError('Current Capsule source audit requires its tracked resource declaration')
    catalog = root / SOURCE
    if not catalog.is_file():
        raise ValueError('Missing Capsule source catalog; restore its three source/meta files or run '
                         'python3 -m tools.LovePlusCapsuleGalleryCatalog, preserving existing .meta files')
    actual = json.loads(catalog.read_text(encoding='utf-8'))
    expected = expected_catalog(root)
    #Canonical JSON distinguishes boolean/number/null while ignoring whitespace
    #and key ordering. Translation follows the actual chosen TRB, not a fixed hash.
    canonical = lambda value: json.dumps(value, sort_keys=True, ensure_ascii=False, separators=(',', ':'))
    if canonical(actual) != canonical(expected):
        raise ValueError('Capsule source catalog differs from locked code/text/formal SBN routes; '
                         'regenerate with python3 -m tools.LovePlusCapsuleGalleryCatalog')
    folder_meta = catalog.parent.with_suffix('.meta')
    catalog_meta = catalog.with_suffix('.json.meta')
    folder_guid, folder_settings = meta_guid(folder_meta)
    catalog_guid, catalog_settings = meta_guid(catalog_meta)
    if folder_guid == catalog_guid:
        raise ValueError('Capsule folder and catalog have duplicate Unity GUIDs; restore original .meta files')
    if not re.search(r'^folderAsset: yes\s*$', folder_settings, re.MULTILINE):
        raise ValueError('Capsule folder .meta is not a folder asset')
    if not re.search(r'^TextScriptImporter:\s*$', catalog_settings, re.MULTILINE):
        raise ValueError('Capsule catalog must retain its TextScriptImporter')
    source_root = root / 'unity-assets/content/LovePlusDemo'
    import_root = root / 'Assets/LovePlusContent/LovePlusDemo'
    if not import_root.is_dir() or not import_root.samefile(source_root):
        raise ValueError('Capsule Unity import must use the canonical resource link; '
                         'run python3 -m tools.LovePlusOfflineRelease organize, do not copy assets')
    for physical in (catalog, catalog_meta, folder_meta):
        imported = root / 'Assets/LovePlusContent' / physical.relative_to(root / 'unity-assets/content')
        if not imported.is_file() or not imported.samefile(physical):
            raise ValueError(f'Capsule import is missing or detached from its source: {imported}')
    bootstrap = root / 'Assets/Resources' / (RESOURCE + '.json')
    if bootstrap.exists() or bootstrap.with_suffix('.json.meta').exists():
        raise ValueError('Duplicate Capsule import in Assets/Resources; retain only the external-content import')
    return dict(resource=RESOURCE, entries=len(actual['entries']),
                visible_metadata=sum(not row['hidden'] for row in actual['entries']),
                source_code_sha256=actual['sourceCodeSha256'], source_text_sha256=actual['sourceTextSha256'],
                files={str(p.relative_to(root)): hashlib.sha256(p.read_bytes()).hexdigest()
                       for p in (folder_meta, catalog, catalog_meta)},
                folder_guid=folder_guid, catalog_guid=catalog_guid, imported_path=IMPORTED.as_posix())


def validate_index(index: dict, platform: str) -> dict:
    target = TARGETS[platform]
    if not isinstance(index, dict) or index.get('schema') != 'loveplus-unity-index-v1' or index.get('target') != target:
        raise ValueError(f'Capsule resource index must target {target}')
    assets, bundles = index.get('assets'), index.get('bundles')
    if not isinstance(assets, list) or not isinstance(bundles, list):
        raise ValueError('Capsule resource index needs asset and bundle records')
    if any(not isinstance(row, dict) or not isinstance(row.get('resource'), str) for row in assets):
        raise ValueError('Invalid resource identity in Unity asset index')
    selected = [row for row in assets if row['resource'].casefold() == RESOURCE.casefold()]
    if len(selected) != 1 or selected[0]['resource'] != RESOURCE:
        raise ValueError(f'Missing or duplicate required resource {RESOURCE}; rebuild matching {target} bundles/index')
    asset = selected[0]
    if asset.get('address') != ADDRESS:
        raise ValueError('Capsule resource address is not its canonical external JSON asset')
    bundle = asset.get('bundle')
    if (not isinstance(bundle, str) or any(c in bundle for c in ':\0') or
            safe_relative_path(bundle) != bundle or not bundle.endswith('.bundle')):
        raise ValueError('Invalid Capsule bundle path')
    if any(not isinstance(row, dict) for row in bundles):
        raise ValueError('Invalid Unity bundle record')
    registered = [row for row in bundles if row.get('path') == bundle]
    if len(registered) != 1:
        raise ValueError('Capsule bundle must have one registered payload')
    record = registered[0]
    if (type(record.get('size')) is not int or record['size'] <= 0 or
            not isinstance(record.get('sha256'), str) or not re.fullmatch('[0-9a-f]{64}', record['sha256'])):
        raise ValueError('Capsule bundle needs its actual positive size and SHA256')
    return dict(resource=RESOURCE, target=target, address=ADDRESS, bundle=bundle,
                size=record['size'], sha256=record['sha256'], payload_verified=False)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=ROOT)
    parser.add_argument('--unity-index', type=Path)
    parser.add_argument('--platform', choices=TARGETS, default='android')
    parser.add_argument('--index-only', action='store_true', help='Inspect compiled metadata without developer inputs')
    args = parser.parse_args(argv)
    if args.index_only and args.unity_index is None:
        parser.error('--index-only requires --unity-index')
    report = dict(schema=SCHEMA, passed=False, source=None, index=None)
    try:
        if not args.index_only:
            report['source'] = audit_source(args.root.resolve())
        if args.unity_index is not None:
            report['index'] = validate_index(json.loads(args.unity_index.read_text(encoding='utf-8')), args.platform)
        report['passed'] = True
    except (OSError, ValueError, KeyError, TypeError) as error:
        report['error'] = str(error)
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0 if report['passed'] else 2


if __name__ == '__main__':
    sys.exit(main())
