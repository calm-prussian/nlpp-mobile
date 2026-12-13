#!/usr/bin/env python3
"""Encode the indexed dialogue corpus at Vorbis 64, preserving IDs and PCM duration.

Original WAVs and the original content folder are never modified. Encoding resumes
from hash-checked receipts. A separate content tree is published only on success.
"""
import argparse
import concurrent.futures
import ctypes
import hashlib
import io
import json
import os
from pathlib import Path
import subprocess
import wave

from tools.LovePlusFullResourcePack import build, validate
from tools.LovePlusExternalContent import sha256_file, package_records

ROOT = Path(__file__).resolve().parents[1]


def decoder(library):
    lib = ctypes.CDLL(str(library))
    lib.lp_vorbis_decode.argtypes = [ctypes.c_void_p, ctypes.c_int,
        ctypes.POINTER(ctypes.c_void_p), ctypes.POINTER(ctypes.c_int),
        ctypes.POINTER(ctypes.c_int), ctypes.POINTER(ctypes.c_int)]
    lib.lp_vorbis_decode.restype = ctypes.c_int
    lib.lp_vorbis_free.argtypes = [ctypes.c_void_p]
    return lib


def decode_shape(lib, data):
    out = ctypes.c_void_p()
    frames, channels, rate = ctypes.c_int(), ctypes.c_int(), ctypes.c_int()
    result = lib.lp_vorbis_decode(data, len(data), ctypes.byref(out),
        ctypes.byref(frames), ctypes.byref(channels), ctypes.byref(rate))
    try:
        if result != 0:
            raise ValueError(f"Vorbis decode failed: {result}")
        return frames.value, channels.value, rate.value
    finally:
        if out.value:
            lib.lp_vorbis_free(out)


def atomic_json(path, value):
    temp = path.with_suffix(path.suffix + '.partial')
    temp.write_text(json.dumps(value, ensure_ascii=False, separators=(',', ':'))+'\n')
    temp.replace(path)


def encode(entry, source, output, lib, encoder):
    path = source / entry['path']
    raw = path.read_bytes()
    if hashlib.sha256(raw).hexdigest() != entry['sha256']:
        raise ValueError(f"Source WAV changed: {path}")
    with wave.open(io.BytesIO(raw)) as wav:
        shape = (wav.getnframes(), wav.getnchannels(), wav.getframerate())
        if wav.getsampwidth() != 2:
            raise ValueError(f"Expected PCM16: {path}")
    target = output / Path(entry['path']).with_suffix('.ogg')
    target.parent.mkdir(parents=True, exist_ok=True)
    receipt = target.with_suffix('.json')
    identity = {'source_sha256': entry['sha256'], 'codec': 'vorbis', 'nominal_kbps': 64,
                'encoder': encoder, 'serial': int(entry['id'])+1}
    cached = json.loads(receipt.read_text()) if receipt.exists() else {}
    if not (all(cached.get(k) == v for k, v in identity.items()) and target.exists()
            and sha256_file(target) == cached.get('sha256')):
        temp = target.with_suffix('.ogg.partial')
        try:
            subprocess.run(['oggenc', '-Q', '-b', '64', '-s', str(identity['serial']),
                '-o', str(temp), str(path)], check=True, capture_output=True)
            data = temp.read_bytes()
            if decode_shape(lib, data) != shape:
                raise ValueError(f"Decoded sample count/rate/channels changed: {path}")
            if sha256_file(path) != entry['sha256']:
                raise ValueError(f"Source changed during encoding: {path}")
            temp.replace(target)
            atomic_json(receipt, dict(identity, sha256=hashlib.sha256(data).hexdigest()))
        finally:
            temp.unlink(missing_ok=True)
    else:
        if decode_shape(lib, target.read_bytes()) != shape:
            raise ValueError(f"Cached decode shape changed: {target}")
    return {'id': entry['id'], 'frames': shape[0], 'channels': shape[1], 'sample_rate': shape[2],
            'bytes': target.stat().st_size, 'sha256': sha256_file(target)}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--source', type=Path, default=ROOT/'resource/audio/voice/wav')
    p.add_argument('--content', type=Path, default=ROOT/'resource/runtime-content/v1')
    p.add_argument('--encoded', type=Path, default=ROOT/'resource/audio/voice/vorbis64')
    p.add_argument('--output', type=Path, default=ROOT/'resource/runtime-content/vorbis64-v1')
    p.add_argument('--library', type=Path, default=ROOT/'build/audio-native/macos/libloveplus_vorbis.dylib')
    p.add_argument('--workers', type=int, default=8)
    args = p.parse_args()
    if args.output.exists():
        raise ValueError('Output already exists; use a new version directory')
    if args.encoded.resolve() == args.source.resolve():
        raise ValueError('Encoded output must differ from WAV sources')
    index = json.loads((args.content/'audio/voice/all/index.json').read_text())
    if index.get('kind') != 'voice' or index['entry_count'] != len(index['entries']):
        raise ValueError('Invalid source voice index')
    if len({e['id'] for e in index['entries']}) != index['entry_count']:
        raise ValueError('Duplicate source voice IDs')
    lib = decoder(args.library.resolve())
    encoder = subprocess.check_output(['oggenc', '--version'], text=True).strip()
    args.encoded.mkdir(parents=True, exist_ok=True)
    results = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as pool:
        for result in pool.map(lambda entry: encode(entry, args.source, args.encoded, lib, encoder), index['entries']):
            results.append(result)
            if len(results) % 1000 == 0:
                print(f"Encoded and decoded {len(results)}/{index['entry_count']}", flush=True)
    expected = {Path(e['path']).with_suffix('.ogg').as_posix() for e in index['entries']}
    actual = {p.relative_to(args.encoded).as_posix() for p in args.encoded.rglob('*.ogg')}
    if actual != expected:
        raise ValueError('Encoded tree contains unexpected or missing voices')
    # Keep unmodified files as hard links; replace metadata via atomic writes,
    # never edit a linked original. Published only after pack validation.
    stage = args.output.with_name(args.output.name+'.partial')
    if stage.exists():
        raise ValueError(f'Remove/inspect incomplete staging directory first: {stage}')
    stage.mkdir(parents=True)
    catalog = json.loads((args.content/'catalog.json').read_text())
    for package in package_records(catalog):
        if package['id'] == 'voice-library-all': continue
        for record in package['files']:
            src = args.content/record['path']; dst = stage/record['path']
            if src.stat().st_size != record['size'] or sha256_file(src) != record['sha256']:
                raise ValueError(f"Catalog mismatch: {src}")
            dst.parent.mkdir(parents=True, exist_ok=True)
            os.link(src, dst)
    directory = stage/'audio/voice/all'
    packed = build('voice', args.encoded, ['.ogg'], directory)
    shapes = {r['id']: r for r in results}
    for entry in packed['entries']:
        shape = shapes[entry['id']]
        if entry['sha256'] != shape['sha256']:
            raise ValueError('Encoded source changed while packing')
        entry.update(codec='vorbis', frames=shape['frames'], channels=shape['channels'], sampleRate=shape['sample_rate'])
    packed['codec'] = 'vorbis'
    atomic_json(directory/'index.json', packed)
    validate(directory/'index.json', directory, deep=True)
    package = next(x for x in catalog['packages'] if x['id'] == 'voice-library-all')
    package['files'] = [{'id': 'voice-index' if f.name=='index.json' else f.stem,
                         'path': f.relative_to(stage).as_posix(), 'size': f.stat().st_size,
                         'sha256': sha256_file(f)} for f in sorted(directory.iterdir())]
    catalog['contentVersion'] += '-vorbis64'
    atomic_json(stage/'catalog.json', catalog)
    package_records(catalog)
    stage.rename(args.output)
    report = {'codec': 'vorbis', 'nominal_kbps': 64, 'encoder': encoder,
              'voices': len(results), 'encoded_bytes': sum(r['bytes'] for r in results),
              'seconds': sum(r['frames']/r['sample_rate'] for r in results),
              'all_decoded_shapes_match': True, 'source_wavs_modified': False,
              'native_decoder_sha256': sha256_file(args.library), 'output': str(args.output)}
    atomic_json(args.encoded/'conversion-report.json', report)
    print(json.dumps(report, indent=2), flush=True)


if __name__ == '__main__':
    main()
