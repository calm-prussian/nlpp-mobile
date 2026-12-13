"""Audit ScdKareshi bootstrap sources and its three reused Daily resources.

The declared group expands only the three existing external Daily PNG IDs.
The nineteen new PNGs and catalog are APK bootstrap assets, never bundle IDs.
Index validation proves identities/metadata, not payload or rendered output.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re

from tools.LovePlusDatePreparationUiBuild import (DIRECTORY, EXTERNAL_RESOURCES, ORIGINAL,
                                                RESOURCE, ROOT, digest, original_catalog)
from tools.LovePlusExternalContent import safe_relative_path

CONSUMER = Path('Assets/LovePlusDemo/Scripts/LovePlusDatePreparationView.cs')
TARGETS = {'android': 'Android', 'ios': 'iOS'}


def canonical_address(resource: str) -> str:
    return ('Assets/LovePlusContent/' + resource + '.png').lower()


def validate_index(index: dict, platform: str) -> list[dict]:
    target = TARGETS[platform]
    if not isinstance(index, dict) or index.get('schema') != 'loveplus-unity-index-v1' or index.get('target') != target:
        raise ValueError(f'DatePreparation resource index must target {target}')
    assets, bundles = index.get('assets'), index.get('bundles')
    if (not isinstance(assets, list) or not isinstance(bundles, list) or
            any(not isinstance(row, dict) or not isinstance(row.get('resource'), str) for row in assets) or
            any(not isinstance(row, dict) for row in bundles)):
        raise ValueError('DatePreparation resource index needs valid asset and bundle records')
    checked = []
    for resource in EXTERNAL_RESOURCES:
        selected = [row for row in assets if row['resource'].casefold() == resource.casefold()]
        if len(selected) != 1 or selected[0]['resource'] != resource:
            raise ValueError(f'Missing or duplicate required resource {resource}; rebuild matching {target} bundles/index')
        asset, address = selected[0], canonical_address(resource)
        aliases = [row for row in assets if isinstance(row.get('address'), str) and row['address'].casefold() == address]
        if asset.get('address') != address or len(aliases) != 1:
            raise ValueError(f'DatePreparation resource address is not unique and canonical: {resource}')
        bundle = asset.get('bundle')
        if (not isinstance(bundle, str) or any(c in bundle for c in ':\0') or
                safe_relative_path(bundle) != bundle or not bundle.endswith('.bundle')):
            raise ValueError(f'Invalid DatePreparation bundle path: {resource}')
        registered = [row for row in bundles if isinstance(row.get('path'), str) and row['path'].casefold() == bundle.casefold()]
        if len(registered) != 1 or registered[0]['path'] != bundle:
            raise ValueError('DatePreparation bundle must have one canonical registered payload')
        record = registered[0]
        if (type(record.get('size')) is not int or record['size'] <= 0 or
                not isinstance(record.get('sha256'), str) or not re.fullmatch('[0-9a-f]{64}', record['sha256'])):
            raise ValueError('DatePreparation bundle needs its actual positive size and SHA256')
        checked.append(dict(resource=resource, target=target, address=address, bundle=bundle,
                            size=record['size'], sha256=record['sha256'], payload_verified=False))
    return checked


def audit_source(root: Path) -> dict:
    from tools.LovePlusCapsuleResourceAudit import meta_guid, required_resources
    if RESOURCE not in required_resources(root):
        raise ValueError('DatePreparation source audit requires its resource declaration')
    expected = original_catalog(root)
    folder = root / DIRECTORY
    path = folder / 'catalog.json'
    actual = json.loads(path.read_text())
    if actual != expected:
        raise ValueError('DatePreparation catalog differs from original sources; regenerate with tools.LovePlusDatePreparationUiBuild')
    bootstrap, imported = root / 'unity-assets/bootstrap/LovePlusDemo', root / 'Assets/Resources/LovePlusDemo'
    if not imported.is_dir() or not imported.samefile(bootstrap):
        raise ValueError('DatePreparation import must use the canonical bootstrap link')
    staged = [row for row in expected['planIcons'] if not row['reused']] + expected['recommendedHearts']
    wanted = {'catalog.json', *(row['name'] + '.png' for row in staged)}
    if {p.name for p in folder.iterdir() if p.suffix in ('.png', '.json')} != wanted:
        raise ValueError('DatePreparation group has missing/extra art; do not copy allocation-heart textures')
    paths, seen = [folder, path], set()
    for row in staged:
        target = folder / (row['name'] + '.png')
        if target.read_bytes() != (root / ORIGINAL / 'timg' / target.name).read_bytes():
            raise ValueError(f'DatePreparation PNG differs from original decoded source: {target.name}')
        paths.append(target)
    for p in paths:
        meta = p.with_suffix(p.suffix + '.meta')
        guid, settings = meta_guid(meta)
        if guid in seen:
            raise ValueError('Duplicate DatePreparation Unity GUID')
        seen.add(guid)
        importer = 'folderAsset: yes' if p == folder else 'TextScriptImporter:' if p == path else 'TextureImporter:'
        if not re.search(r'^' + re.escape(importer) + r'\s*$', settings, re.MULTILINE):
            raise ValueError(f'Wrong DatePreparation Unity importer: {meta}')
        linked = imported / p.relative_to(bootstrap)
        if not linked.exists() or not linked.samefile(p):
            raise ValueError(f'Detached DatePreparation import: {linked}')
    duplicate = root / 'unity-assets/content/LovePlusDemo/UI/DatePreparation'
    if duplicate.exists():
        raise ValueError('DatePreparation has a duplicate external Unity import')
    for resource in EXTERNAL_RESOURCES:
        png = root / 'unity-assets/content' / (resource + '.png')
        external = root / 'Assets/LovePlusContent' / (resource + '.png')
        if not external.is_file() or not external.samefile(png):
            raise ValueError(f'Reused DatePreparation Daily import is detached: {resource}')
        meta_guid(png.with_suffix('.png.meta'))
    return dict(resource=RESOURCE, staged_pngs=len(staged), reused_resources=list(EXTERNAL_RESOURCES),
                animations=len(expected['animations']), catalog_sha256=digest(path.read_bytes()), payload_verified=False)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=ROOT)
    parser.add_argument('--unity-index', type=Path)
    parser.add_argument('--platform', choices=TARGETS, default='android')
    parser.add_argument('--index-only', action='store_true')
    args = parser.parse_args(argv)
    if args.index_only and args.unity_index is None:
        parser.error('--index-only requires --unity-index')
    report = dict(schema='loveplus-date-preparation-resource-audit-v1', passed=False, source=None, index=None)
    try:
        if not args.index_only:
            report['source'] = audit_source(args.root.resolve())
        if args.unity_index:
            report['index'] = validate_index(json.loads(args.unity_index.read_text()), args.platform)
        report['passed'] = True
    except (OSError, ValueError, KeyError, TypeError) as error:
        report['error'] = str(error)
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0 if report['passed'] else 2


if __name__ == '__main__':
    raise SystemExit(main())
