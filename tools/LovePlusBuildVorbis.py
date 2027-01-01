#!/usr/bin/env python3
"""Build pinned libogg/libvorbis for macOS, Android ARM64 or iPhone ARM64.

Only this developer build step fetches upstream source archives; players are offline.
Generated plugins are ignored, while their Unity import metadata is versioned.
"""
import argparse
import hashlib
import os
from pathlib import Path
import platform as platform_mod
import shutil
import subprocess
import tarfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
SOURCES = (
    ('libogg-1.3.6', 'ogg', '5c8253428e181840cd20d41f3ca16557a9cc04bad4a3d04cce84808677fa1061'),
    ('libvorbis-1.3.7', 'vorbis', 'b33cc4934322bcbf6efcbacf49e3ca01aadbea4114ec9589d1b1e9d20f72954b'),
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--platform', action='append', choices=('macos', 'android', 'ios', 'windows'),
                        help='Repeat to select platforms; defaults to macos and android')
    parser.add_argument('--ndk', type=Path, default=Path('/Applications/Unity/Hub/Editor/2022.3.62f3c1/PlaybackEngines/AndroidPlayer/NDK'))
    parser.add_argument('--cmake', default=shutil.which('cmake') or 'cmake',
                        help='Path to cmake executable')
    parser.add_argument('--host-arch-only', action='store_true',
                        help='For macOS local dev, build only the current host architecture instead of Universal')
    args = parser.parse_args()
    jobs = str(max(1, os.cpu_count() or 8))
    launcher = shutil.which('ccache') or shutil.which('sccache')
    ccache_args = [f'-DCMAKE_C_COMPILER_LAUNCHER={launcher}', f'-DCMAKE_CXX_COMPILER_LAUNCHER={launcher}'] if launcher else []
    sources = ROOT/'Builds/audio-native/sources'
    sources.mkdir(parents=True, exist_ok=True)
    for name, category, digest in SOURCES:
        archive = sources/(name+'.tar.xz')
        if not archive.exists():
            temporary = archive.with_suffix('.partial')
            urllib.request.urlretrieve(f'https://downloads.xiph.org/releases/{category}/{name}.tar.xz', temporary)
            if hashlib.sha256(temporary.read_bytes()).hexdigest() != digest:
                raise ValueError(f'Upstream checksum mismatch: {name}')
            temporary.replace(archive)
        if hashlib.sha256(archive.read_bytes()).hexdigest() != digest:
            raise ValueError(f'Cached source checksum mismatch: {name}')
        extracted = sources / name
        stamp = extracted / '.loveplus-source-stamp'
        if extracted.is_dir() and stamp.is_file() and stamp.read_text(encoding='utf-8').strip() == digest:
            continue
        if extracted.exists():
            shutil.rmtree(extracted)
        with tarfile.open(archive) as stream:
            for member in stream.getmembers():
                if member.name.startswith('/') or '..' in Path(member.name).parts or member.issym() or member.islnk():
                    raise ValueError('Unsafe upstream archive path')
            stream.extractall(sources)
        stamp.write_text(digest + '\n', encoding='utf-8')
    platforms = args.platform or ('macos', 'android')
    for platform in dict.fromkeys(platforms):
        build = ROOT/'Builds/audio-native'/platform
        command = [args.cmake, '-S', str(ROOT/'runtime/audio'), '-B', str(build),
                   '-DCODEC_SOURCES='+str(sources), '-DCMAKE_BUILD_TYPE=Release',
                   '-DCMAKE_POLICY_VERSION_MINIMUM=3.5', *ccache_args]
        if platform == 'android':
            command += ['-DCMAKE_TOOLCHAIN_FILE='+str(args.ndk/'build/cmake/android.toolchain.cmake'),
                        '-DANDROID_ABI=arm64-v8a', '-DANDROID_PLATFORM=android-26']
            target = ROOT/'Assets/Plugins/Android/arm64-v8a/libloveplus_vorbis.so'
        elif platform == 'ios':
            command += ['-DCMAKE_SYSTEM_NAME=iOS', '-DCMAKE_OSX_SYSROOT=iphoneos',
                        '-DCMAKE_OSX_ARCHITECTURES=arm64', '-DCMAKE_OSX_DEPLOYMENT_TARGET=13.0']
            target = ROOT/'Assets/Plugins/iOS/libloveplus_vorbis.a'
        elif platform == 'windows':
            command += ['-A', 'x64']
            target = ROOT/'Assets/Plugins/x86_64/loveplus_vorbis.dll'
        else:
            osx_arch = platform_mod.machine() if args.host_arch_only else 'arm64;x86_64'
            command += [f'-DCMAKE_OSX_ARCHITECTURES={osx_arch}', '-DCMAKE_OSX_DEPLOYMENT_TARGET=10.15']
            target = ROOT/'Assets/Plugins/macOS/libloveplus_vorbis.dylib'
        subprocess.run(command, check=True)
        build_cmd = [args.cmake, '--build', str(build), '--target', 'loveplus_vorbis', '-j', jobs]
        if platform == 'windows':
            build_cmd += ['--config', 'Release']
        subprocess.run(build_cmd, check=True)
        target.parent.mkdir(parents=True, exist_ok=True)
        if platform == 'ios':
            # A static library does not embed its linked dependencies. Merge all
            # four archives so the Unity plugin has no unresolved codec symbols.
            temporary = build/'libloveplus_vorbis-combined.a'
            subprocess.run(['xcrun', '--sdk', 'iphoneos', 'libtool', '-static', '-o', str(temporary),
                            str(build/'libloveplus_vorbis.a'), str(build/'vorbis/lib/libvorbisfile.a'),
                            str(build/'vorbis/lib/libvorbis.a'), str(build/'ogg/libogg.a')], check=True)
            shutil.copy2(temporary, target)
        elif platform == 'windows':
            built = build/'Release'/target.name
            if not built.exists():
                built = build/target.name
            shutil.copy2(built, target)
        else:
            shutil.copy2(build/target.name, target)
    notices = '\n\n'.join(name+'\n'+(sources/name/'COPYING').read_text() for name, _, _ in SOURCES)
    (ROOT/'runtime/audio/THIRD_PARTY_NOTICES.txt').write_text(notices)
    print('Built Vorbis plugins: ' + ', '.join(platforms))


if __name__ == '__main__':
    main()
