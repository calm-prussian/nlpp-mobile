"""Fingerprint-cached resource staging; no hardlinks or skipped changed payloads.

The cache belongs to a local filesystem/root. Size alone and mtime alone are
insufficient: device, inode, ctime_ns, mtime_ns, mode and size must all match.
A cold or explicit verification hashes contents; writes are independently hashed
before atomic publication. Producers must finish/freeze resource generation first.
"""
from __future__ import annotations

import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import stat
import time
import uuid

EXCLUDED = {'compiled', 'runtime-content'}
SCHEMA = 'loveplus-resource-stage-hashes-v1'
CHECKSUM = re.compile(r'[0-9a-f]{64}\Z')


def stamp(value):
    return ':'.join(str(item) for item in (value.st_dev, value.st_ino, value.st_mode,
                                          value.st_size, value.st_mtime_ns, value.st_ctime_ns))


def stable_hash(path, expected):
    value = hashlib.sha256()
    descriptor = os.open(path, os.O_RDONLY | getattr(os, 'O_NOFOLLOW', 0))
    with os.fdopen(descriptor, 'rb') as stream:
        if stamp(os.fstat(stream.fileno())) != expected:
            raise ValueError('Resource changed before hashing: ' + str(path))
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            value.update(block)
        if stamp(os.fstat(stream.fileno())) != expected or stamp(path.lstat()) != expected:
            raise ValueError('Resource changed while hashing: ' + str(path))
    return value.hexdigest()


class HashCache:
    def __init__(self, root, directory, verify, scope_key=''):
        self.root = root
        cache_key = str(root) + ('\0' + scope_key if scope_key else '')
        self.path = directory / (hashlib.sha256(cache_key.encode()).hexdigest() + '.json')
        self.values = {}
        try:
            document = json.loads(self.path.read_text())
            if document['schema'] == SCHEMA and document['root'] == str(root) and isinstance(document['hashes'], dict):
                self.values = document['hashes']
        except (OSError, ValueError, KeyError, TypeError):
            pass
        self.verify = verify
        self.dirty = False
        self.hits = self.bytes = self.files = 0

    def get(self, path, metadata):
        identity = stamp(metadata)
        result = None if self.verify else self.values.get(identity)
        if isinstance(result, str) and CHECKSUM.fullmatch(result):
            self.hits += 1
        else:
            result = stable_hash(path, identity)
            self.bytes += metadata.st_size; self.files += 1
            self.put(metadata, result)
        return identity, result

    def put(self, metadata, checksum):
        identity = stamp(metadata)
        if self.values.get(identity) != checksum:
            self.values[identity] = checksum; self.dirty = True

    def save(self):
        if not self.dirty:
            return
        self.path.parent.mkdir(parents=True, exist_ok=True)
        temporary = self.path.with_suffix('.' + uuid.uuid4().hex + '.tmp')
        temporary.write_text(json.dumps(dict(schema=SCHEMA, root=str(self.root), hashes=self.values), separators=(',', ':')))
        temporary.replace(self.path)


def scopes(paths):
    if not paths:
        return ['']
    result = []
    for value in paths:
        value = str(value)
        if value.startswith('resource/'):
            value = value[len('resource/'):]
        path = PurePosixPath(value)
        if (not value or not path.parts or path.is_absolute() or '..' in path.parts or str(path) != value or
                path.parts[0] in EXCLUDED or any(ord(char) < 32 for char in value)):
            raise ValueError('Expected a resource-relative input path: ' + value)
        result.append(value)
    return [value for value in sorted(set(result)) if not any(value.startswith(other + '/') for other in result if other != value)]


def scan(root, selected, cache):
    result = {}
    def visit(relative, metadata=None):
        path = root / relative
        metadata = path.lstat() if metadata is None else metadata
        mode = metadata.st_mode
        if stat.S_ISLNK(mode):
            result[relative] = ('link', os.readlink(path), stamp(metadata))
        elif stat.S_ISDIR(mode):
            if relative:
                result[relative] = ('dir', stat.S_IMODE(mode), '')
            with os.scandir(path) as children:
                for child in children:
                    name = relative + '/' + child.name if relative else child.name
                    if name.split('/', 1)[0] not in EXCLUDED:
                        visit(name, child.stat(follow_symlinks=False))
        elif stat.S_ISREG(mode):
            identity, checksum = cache.get(path, metadata)
            result[relative] = ('file', (checksum, stat.S_IMODE(mode)), identity)
        else:
            raise ValueError('Unsupported resource type: ' + str(path))
    for relative in selected:
        # A scoped path must never traverse a pre-existing directory symlink.
        for parent in PurePosixPath(relative).parents:
            if str(parent) != '.' and (root / str(parent)).is_symlink():
                raise ValueError('Scoped path traverses a directory link: ' + relative)
        if os.path.lexists(root / relative):
            visit(relative)
    return result


def stage(source, destination, cache_directory, paths=None, verify=False, copy_file=shutil.copy2):
    source, destination, cache_directory = Path(source).resolve(), Path(destination).resolve(), Path(cache_directory)
    if (not source.is_dir() or not destination.is_dir() or source == destination or
            source in destination.parents or destination in source.parents):
        raise ValueError('Use distinct, non-nested resource directories')
    started = time.perf_counter()
    selected = scopes(paths)
    if paths:
        for relative in selected:
            if not os.path.lexists(source / relative) and not os.path.lexists(destination / relative):
                raise ValueError('Scoped resource path is absent from both trees: ' + relative)
        associated = set(selected)
        for relative in selected:
            for path in (PurePosixPath(relative), *PurePosixPath(relative).parents):
                if str(path) == '.': continue
                name = str(path) + '.meta'
                if os.path.lexists(source / name) or os.path.lexists(destination / name): associated.add(name)
        selected = scopes(associated)
    scope_key = json.dumps(selected) if paths else ''
    source_cache = HashCache(source, cache_directory, verify, scope_key)
    destination_cache = HashCache(destination, cache_directory, verify, scope_key)
    before = scan(source, selected, source_cache)
    existing = scan(destination, selected, destination_cache)
    scan_seconds = time.perf_counter() - started
    source_cache.save(); destination_cache.save()
    initial_hits = source_cache.hits + destination_cache.hits
    copied, removed = [], []
    copy_verified_bytes = 0
    copy_start = time.perf_counter()
    # Remove stale leaves first; never follow links or remove unscanned content.
    obsolete = [name for name in existing if name not in before or existing[name][0] != before[name][0]]
    for name in sorted(obsolete, key=lambda value: (value.count('/'), value), reverse=True):
        path = destination / name
        if existing[name][0] == 'dir': path.rmdir()
        else: path.unlink()
        removed.append(name)
    for name in sorted(before, key=lambda value: (value.count('/'), value)):
        entry = before[name]; target = destination / name
        if existing.get(name, ())[:2] == entry[:2]:
            continue
        target.parent.mkdir(parents=True, exist_ok=True)
        if entry[0] == 'dir':
            target.mkdir(exist_ok=True); target.chmod(entry[1])
        elif entry[0] == 'link':
            temporary = target.with_name('.' + target.name + '.' + uuid.uuid4().hex)
            try:
                temporary.symlink_to(entry[1]); temporary.replace(target)
            finally:
                if os.path.lexists(temporary): temporary.unlink()
            copied.append(name)
        else:
            original = source / name
            temporary = target.with_name('.' + target.name + '.' + uuid.uuid4().hex)
            try:
                if stamp(original.lstat()) != entry[2]:
                    raise ValueError('Resource changed before copying: ' + name)
                copy_file(original, temporary)
                checksum = stable_hash(temporary, stamp(temporary.lstat()))
                copy_verified_bytes += temporary.stat().st_size
                if checksum != entry[1][0] or stamp(original.lstat()) != entry[2]:
                    raise ValueError('Resource copy failed verification: ' + name)
                temporary.chmod(entry[1][1]); temporary.replace(target)
                destination_cache.put(target.lstat(), checksum)
            finally:
                if os.path.lexists(temporary): temporary.unlink()
            copied.append(name)
    copy_seconds = time.perf_counter() - copy_start
    # Detect additions/deletions/edits during staging, even on an otherwise warm run.
    validate_start = time.perf_counter()
    source_cache.verify = False  # Already hashed on this run; only detect metadata/tree changes now.
    if scan(source, selected, source_cache) != before:
        raise ValueError('Resource producer changed during staging; freeze it and retry')
    source_cache.save(); destination_cache.save()
    return dict(mode='cached-sha256', paths=selected, verifiedFromScratch=verify,
                sourceFiles=sum(value[0] == 'file' for value in before.values()),
                destinationFiles=sum(value[0] == 'file' for value in existing.values()),
                hashedBytes=source_cache.bytes + destination_cache.bytes,
                hashedFiles=source_cache.files + destination_cache.files,
                hashCacheHits=initial_hits,
                copied=copied, removed=removed, scanSeconds=scan_seconds, copySeconds=copy_seconds,
                copyVerifiedBytes=copy_verified_bytes,
                validationSeconds=time.perf_counter() - validate_start, totalSeconds=time.perf_counter() - started)
