#!/usr/bin/env python3
"""Build pinned whisper.cpp offline ASR plugins for macOS, Android ARM64 or iPhone ARM64.

Only this developer build step fetches upstream source archives (and optional GGML models);
the game itself runs completely offline. Generated binaries stay ignored while their Unity
PluginImporter .meta files remain versioned.
"""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
WHISPER_VERSION = '1.9.6'
WHISPER_NAME = f'whisper.cpp-{WHISPER_VERSION}'
WHISPER_URL = f'https://github.com/ggml-org/whisper.cpp/archive/refs/tags/v{WHISPER_VERSION}.tar.gz'
WHISPER_SHA256 = '7ab15dc88022d2425ad94dcffd8abbf1b6d7018089b4e48d6b40780738e0b445'

MODELS = {
    'tiny-q5_1': (
        'ggml-tiny-q5_1.bin',
        'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny-q5_1.bin',
        '818710568da3ca15689e31a743197b520007872ff9576237bda97bd1b469c3d7',
    ),
    'base-q5_1': (
        'ggml-base-q5_1.bin',
        'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base-q5_1.bin',
        '422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898',
    ),
    'small-q5_1': (
        'ggml-small-q5_1.bin',
        'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin',
        'ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb',
    ),
    'tiny': (
        'ggml-tiny.bin',
        'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.bin',
        'be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21',
    ),
    'base': (
        'ggml-base.bin',
        'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin',
        '60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe',
    ),
}


def default_ndk_path() -> Path:
    for key in ('ANDROID_NDK_HOME', 'ANDROID_NDK_ROOT'):
        value = os.environ.get(key)
        if value:
            return Path(value)
    return Path('/Applications/Unity/Hub/Editor/2022.3.62f3c1/PlaybackEngines/AndroidPlayer/NDK')


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open('rb') as handle:
        while True:
            chunk = handle.read(1024 * 1024)
            if not chunk:
                break
            digest.update(chunk)
    return digest.hexdigest()


def download_verified(url: str, destination: Path, expected_sha256: str, label: str) -> Path:
    destination.parent.mkdir(parents=True, exist_ok=True)
    if not destination.exists():
        temporary = destination.with_suffix(destination.suffix + '.partial')
        request = urllib.request.Request(url, headers={'User-Agent': 'nlpp-mobile-build/1.0'})
        with urllib.request.urlopen(request, timeout=120) as response, temporary.open('wb') as out:
            shutil.copyfileobj(response, out)
        if sha256_file(temporary) != expected_sha256:
            temporary.unlink(missing_ok=True)
            raise ValueError(f'Upstream checksum mismatch: {label}')
        temporary.replace(destination)
    if sha256_file(destination) != expected_sha256:
        raise ValueError(f'Cached checksum mismatch: {label}')
    return destination


def patch_whisper_encoder_reuse(extracted: Path) -> None:
    """Allow whisper_full(..., nullptr, 0) to reuse chunk-0 cross-attention KV cache.

    In bilingual recognition ("ja" followed immediately by "zh" on the exact same PCM buffer
    and audio_ctx), state->kv_cross and state->embd_enc are read-only during decoding.
    Reusing the already-computed encoder output cuts mobile Whisper compute & heat in half
    while preserving 100% identical decoder output, prompt handling, and token suppression.
    """
    whisper_cpp = extracted / 'src/whisper.cpp'
    source = whisper_cpp.read_text(encoding='utf-8')

    state_target = (
        '    // result of the encoder\n'
        '    struct ggml_tensor * embd_conv = nullptr;\n'
        '    struct ggml_tensor * embd_enc  = nullptr;\n'
    )
    state_replacement = (
        '    // result of the encoder\n'
        '    struct ggml_tensor * embd_conv = nullptr;\n'
        '    struct ggml_tensor * embd_enc  = nullptr;\n'
        '    bool has_encoded_chunk0 = false;\n'
        '    int  encoded_audio_ctx  = -1;\n'
    )
    if state_target not in source:
        raise RuntimeError('Failed to locate whisper_state encoder fields in whisper.cpp')
    source = source.replace(state_target, state_replacement, 1)

    mel_target = (
        'int whisper_pcm_to_mel_with_state(struct whisper_context * ctx, struct whisper_state * state, const float * samples, int n_samples, int n_threads) {\n'
        '    if (!log_mel_spectrogram(*state, samples, n_samples, WHISPER_SAMPLE_RATE, WHISPER_N_FFT, WHISPER_HOP_LENGTH, ctx->model.filters.n_mel, n_threads, ctx->model.filters, false, state->mel)) {\n'
    )
    mel_replacement = (
        'int whisper_pcm_to_mel_with_state(struct whisper_context * ctx, struct whisper_state * state, const float * samples, int n_samples, int n_threads) {\n'
        '    state->has_encoded_chunk0 = false;\n'
        '    state->encoded_audio_ctx  = -1;\n'
        '    if (!log_mel_spectrogram(*state, samples, n_samples, WHISPER_SAMPLE_RATE, WHISPER_N_FFT, WHISPER_HOP_LENGTH, ctx->model.filters.n_mel, n_threads, ctx->model.filters, false, state->mel)) {\n'
    )
    if mel_target not in source:
        raise RuntimeError('Failed to locate whisper_pcm_to_mel_with_state in whisper.cpp')
    source = source.replace(mel_target, mel_replacement, 1)

    set_mel_target = (
        '    state->mel.n_len     = n_len;\n'
        '    state->mel.n_len_org = n_len;\n'
        '    state->mel.n_mel     = n_mel;\n'
    )
    set_mel_replacement = (
        '    state->has_encoded_chunk0 = false;\n'
        '    state->encoded_audio_ctx  = -1;\n'
        '    state->mel.n_len     = n_len;\n'
        '    state->mel.n_len_org = n_len;\n'
        '    state->mel.n_mel     = n_mel;\n'
    )
    if set_mel_target not in source:
        raise RuntimeError('Failed to locate whisper_set_mel_with_state in whisper.cpp')
    source = source.replace(set_mel_target, set_mel_replacement, 1)

    encode_target = (
        '        // encode audio features starting at offset seek\n'
        '        if (!whisper_encode_internal(*ctx, *state, seek, params.n_threads, params.abort_callback, params.abort_callback_user_data)) {\n'
        '            WHISPER_LOG_ERROR("%s: failed to encode\\n", __func__);\n'
        '            return -6;\n'
        '        }\n'
    )
    encode_replacement = (
        '        // encode audio features starting at offset seek (reusing cached chunk-0 encode when n_samples == 0)\n'
        '        const int effective_audio_ctx = state->exp_n_audio_ctx > 0 ? state->exp_n_audio_ctx : ctx->model.hparams.n_audio_ctx;\n'
        '        const bool reuse_chunk0_encode = (n_samples == 0 && seek == 0 && state->has_encoded_chunk0 && state->encoded_audio_ctx == effective_audio_ctx);\n'
        '        if (!reuse_chunk0_encode) {\n'
        '            if (!whisper_encode_internal(*ctx, *state, seek, params.n_threads, params.abort_callback, params.abort_callback_user_data)) {\n'
        '                WHISPER_LOG_ERROR("%s: failed to encode\\n", __func__);\n'
        '                return -6;\n'
        '            }\n'
        '            if (seek == 0) {\n'
        '                state->has_encoded_chunk0 = true;\n'
        '                state->encoded_audio_ctx  = effective_audio_ctx;\n'
        '            } else {\n'
        '                state->has_encoded_chunk0 = false;\n'
        '                state->encoded_audio_ctx  = -1;\n'
        '            }\n'
        '        }\n'
    )
    if encode_target not in source:
        raise RuntimeError('Failed to locate whisper_encode_internal call in whisper_full_with_state')
    source = source.replace(encode_target, encode_replacement, 1)
    whisper_cpp.write_text(source, encoding='utf-8')


def default_jobs() -> str:
    return str(max(1, os.cpu_count() or 8))


def ccache_cmake_args() -> list[str]:
    launcher = shutil.which('ccache') or shutil.which('sccache')
    if not launcher:
        return []
    return [
        f'-DCMAKE_C_COMPILER_LAUNCHER={launcher}',
        f'-DCMAKE_CXX_COMPILER_LAUNCHER={launcher}',
    ]


def prepare_sources(sources_dir: Path) -> Path:
    archive = download_verified(
        WHISPER_URL,
        sources_dir / f'{WHISPER_NAME}.tar.gz',
        WHISPER_SHA256,
        WHISPER_NAME,
    )
    extracted = sources_dir / WHISPER_NAME
    stamp = extracted / '.loveplus-whisper-stamp'
    expected_stamp = f'{WHISPER_VERSION}:{WHISPER_SHA256}:encoder-reuse-v1'
    if extracted.is_dir() and stamp.is_file() and stamp.read_text(encoding='utf-8').strip() == expected_stamp:
        return extracted
    if extracted.exists():
        shutil.rmtree(extracted)
    with tarfile.open(archive) as stream:
        for member in stream.getmembers():
            if member.name.startswith('/') or '..' in Path(member.name).parts or member.issym() or member.islnk():
                raise ValueError('Unsafe upstream archive path')
        stream.extractall(sources_dir)
    patch_whisper_encoder_reuse(extracted)
    stamp.write_text(expected_stamp + '\n', encoding='utf-8')
    return extracted


def build_macos(cmake: str, sources_dir: Path, build_root: Path, target: Path, host_arch_only: bool = False) -> None:
    import platform as _platform
    arches = (_platform.machine(),) if host_arch_only else ('arm64', 'x86_64')
    slices = []
    for arch in arches:
        build = build_root / f'macos-{arch}'
        command = [
            cmake, '-S', str(ROOT / 'runtime/asr'), '-B', str(build),
            f'-DASR_SOURCES={sources_dir}',
            '-DCMAKE_BUILD_TYPE=Release',
            f'-DCMAKE_OSX_ARCHITECTURES={arch}',
            '-DCMAKE_OSX_DEPLOYMENT_TARGET=10.15',
            *ccache_cmake_args(),
        ]
        if arch == 'arm64':
            command += ['-DGGML_CPU_ARM_ARCH=armv8.2-a+dotprod+fp16']
        elif arch == 'x86_64':
            # Keep SSE4.2 baseline so the slice runs on older Intel Macs and Rosetta 2.
            command += [
                '-DGGML_SSE42=ON',
                '-DGGML_AVX=OFF',
                '-DGGML_AVX2=OFF',
                '-DGGML_BMI2=OFF',
                '-DGGML_FMA=OFF',
                '-DGGML_F16C=OFF',
            ]
        subprocess.run(command, check=True)
        subprocess.run([cmake, '--build', str(build), '--target', 'loveplus_asr', '-j', default_jobs()], check=True)
        slices.append(str(build / 'libloveplus_asr.dylib'))
    target.parent.mkdir(parents=True, exist_ok=True)
    if len(slices) == 1:
        shutil.copy2(slices[0], target)
    else:
        subprocess.run(['lipo', '-create', '-output', str(target), *slices], check=True)


def build_platform(platform: str, cmake: str, ndk: Path, sources_dir: Path, build_root: Path, host_arch_only: bool = False) -> None:
    if platform == 'macos':
        build_macos(cmake, sources_dir, build_root, ROOT / 'Assets/Plugins/macOS/libloveplus_asr.dylib', host_arch_only=host_arch_only)
        return

    build = build_root / platform
    command = [
        cmake, '-S', str(ROOT / 'runtime/asr'), '-B', str(build),
        f'-DASR_SOURCES={sources_dir}',
        '-DCMAKE_BUILD_TYPE=Release',
        *ccache_cmake_args(),
    ]
    if platform == 'android':
        toolchain = ndk / 'build/cmake/android.toolchain.cmake'
        if not toolchain.is_file():
            raise FileNotFoundError(f'Android NDK CMake toolchain not found: {toolchain}')
        command += [
            f'-DCMAKE_TOOLCHAIN_FILE={toolchain}',
            '-DANDROID_ABI=arm64-v8a',
            '-DANDROID_PLATFORM=android-26',
            '-DGGML_CPU_ARM_ARCH=armv8.2-a+dotprod+fp16',
        ]
        target = ROOT / 'Assets/Plugins/Android/arm64-v8a/libloveplus_asr.so'
    elif platform == 'ios':
        command += [
            '-DCMAKE_SYSTEM_NAME=iOS',
            '-DCMAKE_OSX_SYSROOT=iphoneos',
            '-DCMAKE_OSX_ARCHITECTURES=arm64',
            '-DCMAKE_OSX_DEPLOYMENT_TARGET=13.0',
            '-DGGML_CPU_ARM_ARCH=armv8.2-a+dotprod+fp16',
        ]
        target = ROOT / 'Assets/Plugins/iOS/libloveplus_asr.a'
    elif platform == 'windows':
        command += ['-A', 'x64']
        target = ROOT / 'Assets/Plugins/x86_64/loveplus_asr.dll'
    else:
        raise ValueError(f'Unsupported platform: {platform}')

    subprocess.run(command, check=True)
    build_cmd = [cmake, '--build', str(build), '--target', 'loveplus_asr', '-j', default_jobs()]
    if platform == 'windows':
        build_cmd += ['--config', 'Release']
    subprocess.run(build_cmd, check=True)

    target.parent.mkdir(parents=True, exist_ok=True)
    if platform == 'ios':
        required_archives = (
            'libloveplus_asr.a',
            'libwhisper.a',
            'libggml.a',
            'libggml-cpu.a',
            'libggml-base.a',
        )
        found = {p.name: p for p in build.rglob('*.a') if p.name in required_archives}
        missing = [name for name in required_archives if name not in found]
        if missing:
            raise FileNotFoundError('Missing iOS static archives for merge: ' + ', '.join(missing))
        combined = build / 'libloveplus_asr-combined.a'
        subprocess.run([
            'xcrun', '--sdk', 'iphoneos', 'libtool', '-static', '-o', str(combined),
            *(str(found[name]) for name in required_archives),
        ], check=True)
        shutil.copy2(combined, target)
    elif platform == 'windows':
        built = build / 'Release' / target.name
        if not built.exists():
            built = build / target.name
        shutil.copy2(built, target)
    else:
        shutil.copy2(build / target.name, target)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        '--platform', action='append', choices=('macos', 'android', 'ios', 'windows'),
        help='Repeat to select platforms; defaults to macos and android')
    parser.add_argument('--ndk', type=Path, default=default_ndk_path())
    parser.add_argument('--cmake', default=shutil.which('cmake') or 'cmake', help='Path to cmake executable')
    parser.add_argument(
        '--download-model', choices=tuple(MODELS.keys()),
        help='Optionally fetch a SHA-256-verified multilingual GGML Whisper model')
    parser.add_argument(
        '--stage-builtin-model', action='store_true',
        help='Fetch and verify the default built-in tiny-q5_1 model into gitignored Assets/StreamingAssets/asr/')
    parser.add_argument(
        '--model-output', type=Path,
        help='Destination file path for --download-model (defaults to Builds/asr-native/models/<file>)')
    parser.add_argument(
        '--skip-build', action='store_true',
        help='Skip compiling native plugins (useful when only running --download-model)')
    parser.add_argument(
        '--host-arch-only', action='store_true',
        help='For macOS local dev, build only the current host CPU architecture instead of a Universal binary')
    args = parser.parse_args()

    build_root = ROOT / 'Builds/asr-native'
    sources_dir = build_root / 'sources'

    if not args.skip_build:
        extracted = prepare_sources(sources_dir)
        platforms = tuple(dict.fromkeys(args.platform or ('macos', 'android')))
        for platform in platforms:
            build_platform(platform, args.cmake, args.ndk, sources_dir, build_root, host_arch_only=args.host_arch_only)
        license_text = f'{WHISPER_NAME}\n' + (extracted / 'LICENSE').read_text(encoding='utf-8')
        (ROOT / 'runtime/asr/THIRD_PARTY_NOTICES.txt').write_text(license_text, encoding='utf-8')
        print('Built ASR plugins: ' + ', '.join(platforms))

    if args.stage_builtin_model:
        filename, url, digest = MODELS['tiny-q5_1']
        destination = ROOT / 'Assets/StreamingAssets/asr' / filename
        saved = download_verified(url, destination, digest, filename)
        print(f'Staged built-in ASR model (tiny-q5_1): {saved}')

    if args.download_model:
        filename, url, digest = MODELS[args.download_model]
        destination = args.model_output or (build_root / 'models' / filename)
        if destination.is_dir():
            destination = destination / filename
        saved = download_verified(url, destination, digest, filename)
        print(f'Verified ASR model ({args.download_model}): {saved}')


if __name__ == '__main__':
    main()
