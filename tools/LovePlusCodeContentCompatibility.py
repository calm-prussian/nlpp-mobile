"""Metadata-only proof for declared dependencies now delivered through ROM packs."""
import hashlib
import json
from pathlib import Path

from tools.LovePlusExternalContent import safe_relative_path


def inspect_rom_dependencies(manifest_path, manifest_bytes, records, required, *, index_path=None, rom_index_path=None):
    from tools.LovePlusCapsuleResourceAudit import RESOURCE, TUTORIAL_RESOURCE, DATE_PREPARATION_RESOURCE
    from tools.LovePlusTutorialPopupResourceAudit import RESOURCES as TUTORIAL_ASSETS
    from tools.LovePlusDatePreparationUiBuild import EXTERNAL_RESOURCES as DAILY_ASSETS

    def metadata(name, supplied=None):
        path = Path(supplied) if supplied is not None else manifest_path.parent / name
        raw = path.read_bytes(); record = records[name]
        digest = hashlib.sha256(raw).hexdigest()
        if len(raw) != record['size'] or digest != record['sha256']:
            raise ValueError('Compatibility index differs from the manifest: ' + name)
        return raw, json.loads(raw), digest

    raw, rom, rom_hash = metadata('rom/rom-index.json', rom_index_path)
    if (not isinstance(rom, dict) or rom.get('schema') != 'loveplus-rom-index-v1' or
            not isinstance(rom.get('entries'), list) or not isinstance(rom.get('packs'), list)):
        raise ValueError('Invalid compatibility ROM index')
    packs = {}
    for pack in rom['packs']:
        name = pack.get('path') if isinstance(pack, dict) else None
        if (not isinstance(name, str) or safe_relative_path(name) != name or not name.endswith('.lpar') or
                name in packs or type(pack.get('size')) is not int or pack['size'] < 8):
            raise ValueError('Invalid compatibility ROM pack record')
        actual = records.get(name)
        if actual is None or (pack['size'], pack.get('sha256')) != (actual['size'], actual['sha256']):
            raise ValueError('ROM pack differs from compatibility manifest: ' + name)
        packs[name] = pack
    assets = {}
    for asset in rom['entries']:
        resource = asset.get('resource') if isinstance(asset, dict) else None
        if not isinstance(resource, str) or resource.casefold() in assets:
            raise ValueError('Invalid or duplicate ROM resource identity')
        assets[resource.casefold()] = asset
    expanded = []
    for group in required:
        expanded.extend((RESOURCE,) if group == RESOURCE else TUTORIAL_ASSETS if group == TUTORIAL_RESOURCE else
                        (DATE_PREPARATION_RESOURCE, *DAILY_ASSETS) if group == DATE_PREPARATION_RESOURCE else ())
    checked = []
    for resource in expanded:
        asset = assets.get(resource.casefold())
        if asset is None or asset['resource'] != resource:
            raise ValueError('Missing required ROM resource: ' + resource)
        pack = packs.get(asset.get('pack'))
        offset, length = asset.get('offset'), asset.get('length')
        if (pack is None or type(offset) is not int or type(length) is not int or
                offset < 8 or length <= 0 or offset + length > pack['size']):
            raise ValueError('Required ROM resource lies outside its registered pack: ' + resource)
        expected = ('text', 'json') if resource.endswith('/catalog') else ('texture', 'png')
        if (asset.get('kind'), asset.get('format')) != expected:
            raise ValueError('Required ROM resource has the wrong type: ' + resource)
        if (asset.get('compression') not in (None, 'deflate') or asset.get('compression') == 'deflate' and
                (type(asset.get('uncompressedLength')) is not int or asset['uncompressedLength'] <= 0)):
            raise ValueError('Invalid required ROM resource compression: ' + resource)
        checked.append(dict(asset))
    files = {'manifest.json': manifest_bytes, 'rom-index.json': raw}
    proof = dict(schema='loveplus-code-only-compatibility-v3', requiredResources=list(required),
                 manifestSha256=hashlib.sha256(manifest_bytes).hexdigest(), romIndexSha256=rom_hash,
                 manifest='content-compatibility/manifest.json', romIndex='content-compatibility/rom-index.json',
                 requiredAssets=checked, requiredPacks=[packs[name] for name in sorted({a['pack'] for a in checked})],
                 payloadVerified=False)
    if 'extra/unity-index.json' in records:
        unity_raw, unity, unity_hash = metadata('extra/unity-index.json', index_path)
        if not isinstance(unity, dict) or unity.get('schema') != 'loveplus-unity-index-v1' or unity.get('target') != 'Android':
            raise ValueError('Code-only APK requires an Android compatibility index')
        proof.update(indexSha256=unity_hash, index='content-compatibility/unity-index.json')
        files['unity-index.json'] = unity_raw
    elif index_path is not None:
        raise ValueError('Supplied Unity index has no compatibility manifest record')
    return proof, files
