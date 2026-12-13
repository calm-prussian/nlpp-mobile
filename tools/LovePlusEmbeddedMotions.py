"""Stage original MOTs for the embedded GLB renderer without rebuilding models.

Generated game data stays in the ignored Characters tree. The native resource
ID/path mapping is shared with the external renderer; no preview-specific
selector or filename substitution is introduced.
"""
import zipfile
from tools.LovePlusNativeMaterialState import ROOT
from tools.LovePlusNativeSkirt import resource_catalog


def build():
    target = ROOT / 'unity-assets/content/LovePlusDemo/Characters/NativeMotions.bytes'
    source = ROOT / 'extracted/partition0/romfs/Image'
    with zipfile.ZipFile(target, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        for resource, row in sorted(resource_catalog().items()):
            name = row['animation'][4:]
            entry = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            entry.compress_type = zipfile.ZIP_DEFLATED
            archive.writestr(entry, (source / name).read_bytes())
    print(target, target.stat().st_size)


if __name__ == '__main__':
    build()
