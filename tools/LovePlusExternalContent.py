#!/usr/bin/env python3
from __future__ import annotations

import argparse
import hashlib
import json
import os
import posixpath
import shutil
import shlex
import subprocess
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path, PurePosixPath
from typing import Any, Iterable


CATALOG_SCHEMA = "loveplus-external-content-v1"
CATALOG_RUNTIME_VERSION = 1
SOURCE_SCHEMA = "loveplus-content-source-v1"


class ContentError(ValueError):
    pass


class ContentVersionError(ContentError):
    pass


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def safe_relative_path(value: object) -> str:
    if not isinstance(value, str) or not value.strip():
        raise ContentError("Unsafe empty content path")
    if "\\" in value:
        raise ContentError(f"Unsafe content path uses backslashes: {value!r}")
    path = PurePosixPath(value)
    if path.is_absolute() or any(part in ("", ".", "..") for part in path.parts):
        raise ContentError(f"Unsafe content path: {value!r}")
    if ":" in path.parts[0]:
        raise ContentError(f"Unsafe content path: {value!r}")
    return path.as_posix()


def require_id(value: object, field: str) -> str:
    if not isinstance(value, str) or not value.strip():
        raise ContentError(f"{field} must be a non-empty string")
    identifier = value.strip()
    if any(character in identifier for character in "/\\:"):
        raise ContentError(f"{field} contains a reserved character: {identifier!r}")
    return identifier


def package_records(catalog: dict[str, Any]) -> list[dict[str, Any]]:
    if catalog.get("schema") != CATALOG_SCHEMA:
        raise ContentError(
            f"Unsupported catalog schema: {catalog.get('schema')!r}; "
            f"expected {CATALOG_SCHEMA!r}"
        )
    if catalog.get("runtimeVersion") != CATALOG_RUNTIME_VERSION:
        raise ContentVersionError(
            f"Unsupported content runtime version: {catalog.get('runtimeVersion')!r}; "
            f"expected {CATALOG_RUNTIME_VERSION}"
        )
    if not isinstance(catalog.get("contentVersion"), str) or not catalog["contentVersion"]:
        raise ContentError("contentVersion must be a non-empty string")
    packages = catalog.get("packages")
    if not isinstance(packages, list) or not packages:
        raise ContentError("Catalog packages must be a non-empty list")

    package_ids: set[str] = set()
    file_paths: set[str] = set()
    logical_ids: set[tuple[str, str]] = set()
    normalized: list[dict[str, Any]] = []
    for package in packages:
        if not isinstance(package, dict):
            raise ContentError("Catalog package entries must be objects")
        package_id = require_id(package.get("id"), "package id")
        if package_id in package_ids:
            raise ContentError(f"Duplicate package id: {package_id}")
        package_ids.add(package_id)
        dependencies = package.get("dependencies", [])
        if not isinstance(dependencies, list):
            raise ContentError(f"Dependencies for {package_id} must be a list")
        normalized_dependencies = [
            require_id(dependency, f"dependency of {package_id}")
            for dependency in dependencies
        ]
        if len(set(normalized_dependencies)) != len(normalized_dependencies):
            raise ContentError(f"Duplicate dependency in package {package_id}")

        files = package.get("files")
        if not isinstance(files, list):
            raise ContentError(f"Files for {package_id} must be a list")
        normalized_files: list[dict[str, Any]] = []
        for file_record in files:
            if not isinstance(file_record, dict):
                raise ContentError(f"File entries for {package_id} must be objects")
            file_id = require_id(file_record.get("id"), f"file id in {package_id}")
            logical_key = (package_id, file_id)
            if logical_key in logical_ids:
                raise ContentError(f"Duplicate file id: {package_id}/{file_id}")
            logical_ids.add(logical_key)
            relative_path = safe_relative_path(file_record.get("path"))
            if relative_path in file_paths:
                raise ContentError(f"Duplicate content path: {relative_path}")
            file_paths.add(relative_path)
            size = file_record.get("size")
            sha256 = file_record.get("sha256")
            if not isinstance(size, int) or size < 0:
                raise ContentError(f"Invalid size for {package_id}/{file_id}")
            if (
                not isinstance(sha256, str)
                or len(sha256) != 64
                or any(character not in "0123456789abcdef" for character in sha256)
            ):
                raise ContentError(f"Invalid sha256 for {package_id}/{file_id}")
            normalized_files.append(
                {
                    "id": file_id,
                    "path": relative_path,
                    "size": size,
                    "sha256": sha256,
                }
            )
        normalized.append(
            {
                "id": package_id,
                "dependencies": normalized_dependencies,
                "files": normalized_files,
            }
        )

    package_by_id = {package["id"]: package for package in normalized}
    for package in normalized:
        for dependency in package["dependencies"]:
            if dependency not in package_by_id:
                raise ContentError(
                    f"Unknown dependency {dependency!r} in package {package['id']!r}"
                )

    visiting: set[str] = set()
    visited: set[str] = set()

    def visit(package_id: str) -> None:
        if package_id in visiting:
            raise ContentError(f"Dependency cycle contains package {package_id!r}")
        if package_id in visited:
            return
        visiting.add(package_id)
        for dependency in package_by_id[package_id]["dependencies"]:
            visit(dependency)
        visiting.remove(package_id)
        visited.add(package_id)

    for package_id in package_by_id:
        visit(package_id)
    return normalized


def build_content(
    source_root: Path, output_root: Path, source_specification: dict[str, Any]
) -> dict[str, Any]:
    source_root = source_root.resolve()
    output_root = output_root.resolve()
    if source_specification.get("schema") != SOURCE_SCHEMA:
        raise ContentError(f"Unsupported source schema: {source_specification.get('schema')!r}")
    content_version = source_specification.get("contentVersion")
    packages = source_specification.get("packages")
    if not isinstance(content_version, str) or not content_version:
        raise ContentError("Source contentVersion must be a non-empty string")
    if not isinstance(packages, list) or not packages:
        raise ContentError("Source packages must be a non-empty list")

    output_root.parent.mkdir(parents=True, exist_ok=True)
    staging = Path(
        tempfile.mkdtemp(prefix=f".{output_root.name}.staging-", dir=output_root.parent)
    )
    try:
        catalog_packages: list[dict[str, Any]] = []
        for package in packages:
            if not isinstance(package, dict):
                raise ContentError("Source package entries must be objects")
            package_id = require_id(package.get("id"), "source package id")
            dependencies = package.get("dependencies", [])
            files = package.get("files", [])
            trees = package.get("trees", [])
            if (
                not isinstance(dependencies, list)
                or not isinstance(files, list)
                or not isinstance(trees, list)
            ):
                raise ContentError(f"Invalid source package {package_id}")
            expanded_files = list(files)
            for tree in trees:
                if not isinstance(tree, dict):
                    raise ContentError(f"Invalid source tree in package {package_id}")
                source_directory_relative = safe_relative_path(tree.get("source"))
                output_directory_relative = safe_relative_path(
                    tree.get("path", source_directory_relative)
                )
                pattern = tree.get("pattern", "**/*")
                id_prefix = require_id(
                    tree.get("idPrefix"), f"source tree idPrefix in {package_id}"
                )
                if (
                    not isinstance(pattern, str)
                    or not pattern
                    or "\\" in pattern
                    or pattern.startswith("/")
                    or any(part == ".." for part in PurePosixPath(pattern).parts)
                ):
                    raise ContentError(f"Unsafe source tree pattern: {pattern!r}")
                source_directory = (source_root / source_directory_relative).resolve()
                try:
                    source_directory.relative_to(source_root)
                except ValueError as error:
                    raise ContentError(
                        f"Source tree escapes source root: {source_directory_relative}"
                    ) from error
                if not source_directory.is_dir():
                    raise ContentError(
                        f"Source tree does not exist: {source_directory_relative}"
                    )
                matches = sorted(
                    path for path in source_directory.glob(pattern) if path.is_file()
                )
                if not matches:
                    raise ContentError(
                        f"Source tree has no matching files: "
                        f"{source_directory_relative}/{pattern}"
                    )
                for source in matches:
                    resolved_source = source.resolve()
                    try:
                        relative = resolved_source.relative_to(source_directory)
                    except ValueError as error:
                        raise ContentError(
                            f"Source tree entry escapes source directory: {source}"
                        ) from error
                    relative_posix = relative.as_posix()
                    expanded_files.append(
                        {
                            "id": id_prefix + relative_posix.replace("/", "-"),
                            "source": str(
                                PurePosixPath(source_directory_relative, relative_posix)
                            ),
                            "path": str(
                                PurePosixPath(output_directory_relative, relative_posix)
                            ),
                        }
                    )
            catalog_files: list[dict[str, Any]] = []
            for file_specification in expanded_files:
                if not isinstance(file_specification, dict):
                    raise ContentError(f"Invalid source file in package {package_id}")
                file_id = require_id(
                    file_specification.get("id"), f"source file id in {package_id}"
                )
                source_relative = safe_relative_path(file_specification.get("source"))
                output_relative = safe_relative_path(
                    file_specification.get("path", source_relative)
                )
                source = (source_root / source_relative).resolve()
                try:
                    source.relative_to(source_root)
                except ValueError as error:
                    raise ContentError(f"Source escapes source root: {source_relative}") from error
                if not source.is_file():
                    raise ContentError(f"Source file does not exist: {source_relative}")
                destination = staging / output_relative
                destination.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(source, destination)
                catalog_files.append(
                    {
                        "id": file_id,
                        "path": output_relative,
                        "size": destination.stat().st_size,
                        "sha256": sha256_file(destination),
                    }
                )
            catalog_packages.append(
                {
                    "id": package_id,
                    "dependencies": dependencies,
                    "files": catalog_files,
                }
            )

        catalog: dict[str, Any] = {
            "schema": CATALOG_SCHEMA,
            "runtimeVersion": CATALOG_RUNTIME_VERSION,
            "contentVersion": content_version,
            "generatedAtUtc": datetime.now(timezone.utc).isoformat().replace("+00:00", "Z"),
            "packages": catalog_packages,
        }
        package_records(catalog)
        (staging / "catalog.json").write_text(
            json.dumps(catalog, ensure_ascii=True, indent=2) + "\n", encoding="utf-8"
        )

        backup = output_root.with_name(f".{output_root.name}.previous")
        if backup.exists():
            shutil.rmtree(backup)
        if output_root.exists():
            output_root.rename(backup)
        staging.rename(output_root)
        if backup.exists():
            shutil.rmtree(backup)
        return catalog
    except Exception:
        if staging.exists():
            shutil.rmtree(staging)
        raise


def read_catalog(content_root: Path) -> dict[str, Any]:
    catalog_path = content_root / "catalog.json"
    if not catalog_path.is_file():
        raise ContentError(f"Catalog is missing: {catalog_path}")
    try:
        catalog = json.loads(catalog_path.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        raise ContentError(f"Cannot read catalog: {error}") from error
    if not isinstance(catalog, dict):
        raise ContentError("Catalog root must be an object")
    return catalog


def validate_content(content_root: Path) -> dict[str, Any]:
    content_root = content_root.resolve()
    try:
        catalog = read_catalog(content_root)
        packages = package_records(catalog)
    except ContentVersionError as error:
        return {
            "schema": CATALOG_SCHEMA,
            "status": "version_mismatch",
            "catalogError": str(error),
            "packages": [],
            "files": [],
        }
    except ContentError as error:
        return {
            "schema": CATALOG_SCHEMA,
            "status": "invalid_catalog",
            "catalogError": str(error),
            "packages": [],
            "files": [],
        }

    file_results: list[dict[str, Any]] = []
    package_results: list[dict[str, Any]] = []
    own_files_available: dict[str, bool] = {}
    files_by_package: dict[str, list[dict[str, Any]]] = {}
    for package in packages:
        package_files: list[dict[str, Any]] = []
        for file_record in package["files"]:
            path = content_root / file_record["path"]
            status = "available"
            actual_size: int | None = None
            actual_sha256: str | None = None
            if not path.is_file():
                status = "missing"
            else:
                actual_size = path.stat().st_size
                if actual_size != file_record["size"]:
                    status = "size_mismatch"
                else:
                    actual_sha256 = sha256_file(path)
                    if actual_sha256 != file_record["sha256"]:
                        status = "hash_mismatch"
            result = {
                "packageId": package["id"],
                "fileId": file_record["id"],
                "path": file_record["path"],
                "status": status,
                "expectedSize": file_record["size"],
                "actualSize": actual_size,
                "expectedSha256": file_record["sha256"],
                "actualSha256": actual_sha256,
            }
            package_files.append(result)
            file_results.append(result)
        files_by_package[package["id"]] = package_files
        own_files_available[package["id"]] = all(
            item["status"] == "available" for item in package_files
        )

    package_by_id = {package["id"]: package for package in packages}
    package_available: dict[str, bool] = {}

    def is_available(package_id: str) -> bool:
        if package_id not in package_available:
            package_available[package_id] = own_files_available[package_id] and all(
                is_available(dependency)
                for dependency in package_by_id[package_id]["dependencies"]
            )
        return package_available[package_id]

    for package in packages:
        is_available(package["id"])
    for package in packages:
        dependencies_available = all(
            package_available[dependency] for dependency in package["dependencies"]
        )
        status = (
            "available"
            if own_files_available[package["id"]] and dependencies_available
            else "missing_dependency"
            if own_files_available[package["id"]]
            else "unavailable"
        )
        package_results.append(
            {
                "id": package["id"],
                "status": status,
                "dependencies": package["dependencies"],
                "fileCount": len(files_by_package[package["id"]]),
            }
        )
    return {
        "schema": CATALOG_SCHEMA,
        "contentVersion": catalog["contentVersion"],
        "status": (
            "available"
            if all(package_available.values())
            else "unavailable"
        ),
        "catalogError": None,
        "packages": package_results,
        "files": file_results,
    }


def catalog_file_map(catalog: dict[str, Any]) -> dict[str, dict[str, Any]]:
    return {
        file_record["path"]: file_record
        for package in package_records(catalog)
        for file_record in package["files"]
    }


def plan_sync(
    local_catalog: dict[str, Any],
    remote_catalog: dict[str, Any] | None,
    remote_sizes: dict[str, int] | None = None,
    remote_hashes: dict[str, str] | None = None,
) -> dict[str, Any]:
    local_files = catalog_file_map(local_catalog)
    try:
        remote_files = catalog_file_map(remote_catalog) if remote_catalog else {}
    except ContentError:
        remote_files = {}
    remote_sizes = remote_sizes or {}
    push: list[str] = []
    for path, local_record in sorted(local_files.items()):
        remote_record = remote_files.get(path)
        if (
            remote_record is None
            or remote_record.get("sha256") != local_record["sha256"]
            or remote_record.get("size") != local_record["size"]
            or remote_sizes.get(path) != local_record["size"]
            or (
                remote_hashes is not None
                and remote_hashes.get(path) != local_record["sha256"]
            )
        ):
            push.append(path)
    remove = sorted(set(remote_files) - set(local_files))
    return {"push": push, "remove": remove, "finalize": "catalog.json"}


def run_adb(arguments: Iterable[str], *, binary: bool = False) -> bytes | str:
    result = subprocess.run(
        ["adb", *arguments], check=True, capture_output=True, text=not binary
    )
    return result.stdout


def default_device_root(package_name: str) -> str:
    require_id(package_name, "Android package name")
    return f"/sdcard/Android/data/{package_name}/files/LovePlusContent/v1"


def read_remote_catalog(device_root: str) -> dict[str, Any] | None:
    result = subprocess.run(
        ["adb", "exec-out", "cat", f"{device_root}/catalog.json"],
        check=False,
        capture_output=True,
    )
    if result.returncode != 0:
        return None
    try:
        value = json.loads(result.stdout.decode("utf-8"))
        return value if isinstance(value, dict) else None
    except (UnicodeError, json.JSONDecodeError):
        return None


def remote_file_metadata(
    device_root: str,
    paths: Iterable[str],
    batch_size: int = 64,
) -> tuple[dict[str, int], dict[str, str]]:
    if batch_size <= 0:
        raise ContentError("ADB metadata batch size must be positive")
    sizes: dict[str, int] = {}
    hashes: dict[str, str] = {}
    pending = list(paths)
    for offset in range(0, len(pending), batch_size):
        batch = pending[offset : offset + batch_size]
        commands = []
        for relative_path in batch:
            full_path = f"{device_root}/{relative_path}"
            commands.append(
                "p={path}; if [ -f \"$p\" ]; then "
                "s=$(stat -c %s \"$p\") && h=$(sha256sum \"$p\") && "
                "printf '%s\\t%s\\t%s\\n' {relative} \"$s\" \"${{h%% *}}\"; fi".format(
                    path=shlex.quote(full_path),
                    relative=shlex.quote(relative_path),
                )
            )
        result = subprocess.run(
            ["adb", "exec-out", "sh", "-c", "; ".join(commands)],
            check=False,
            capture_output=True,
            text=True,
        )
        if result.returncode != 0:
            continue
        for line in result.stdout.splitlines():
            fields = line.split("\t")
            if len(fields) != 3:
                continue
            relative_path, size_text, digest = fields
            try:
                size = int(size_text)
            except ValueError:
                continue
            digest = digest.lower()
            if len(digest) != 64 or any(
                character not in "0123456789abcdef" for character in digest
            ):
                continue
            sizes[relative_path] = size
            hashes[relative_path] = digest
    return sizes, hashes


def adb_sync(
    content_root: Path,
    package_name: str,
    device_root: str | None = None,
) -> dict[str, Any]:
    content_root = content_root.resolve()
    device_root = device_root or default_device_root(package_name)
    local_catalog = read_catalog(content_root)
    local_files = catalog_file_map(local_catalog)
    remote_catalog = read_remote_catalog(device_root)
    try:
        remote_files = catalog_file_map(remote_catalog) if remote_catalog else {}
    except ContentError:
        remote_files = {}
    reusable_paths = [
        path
        for path, local_record in local_files.items()
        if path in remote_files
        and remote_files[path].get("size") == local_record["size"]
        and remote_files[path].get("sha256") == local_record["sha256"]
    ]
    sizes, hashes = remote_file_metadata(device_root, reusable_paths)
    plan = plan_sync(local_catalog, remote_catalog, sizes, hashes)

    grouped_pushes, individual_pushes = group_complete_package_pushes(
        local_catalog, plan["push"], content_root
    )

    run_adb(["shell", "mkdir", "-p", device_root])
    for relative_path in plan["remove"]:
        run_adb(["shell", "rm", "-f", f"{device_root}/{relative_path}"])
    grouped_fallbacks: list[str] = []
    packages_by_id = {
        package["id"]: package for package in package_records(local_catalog)
    }
    for group in grouped_pushes:
        remote_parent = str(PurePosixPath(device_root, group["path"]).parent)
        run_adb(["shell", "mkdir", "-p", remote_parent])
        try:
            run_adb(["push", str(content_root / group["path"]), remote_parent + "/"])
        except subprocess.CalledProcessError:
            # Some Android/ADB combinations abort a recursive push after a
            # few multi-hundred-megabyte archive files. Preserve catalog-last
            # atomicity and retry the exact package records one at a time.
            grouped_fallbacks.append(group["packageId"])
            package = packages_by_id[group["packageId"]]
            package_records_by_path = {
                record["path"]: record
                for record in package["files"]
                if record["path"] in plan["push"]
            }
            fallback_sizes, fallback_hashes = remote_file_metadata(
                device_root, package_records_by_path
            )
            for record in package["files"]:
                relative_path = record["path"]
                if relative_path not in plan["push"]:
                    continue
                if (
                    fallback_sizes.get(relative_path) == record["size"]
                    and fallback_hashes.get(relative_path) == record["sha256"]
                ):
                    continue
                local_path = content_root / relative_path
                file_parent = str(PurePosixPath(device_root, relative_path).parent)
                run_adb(["shell", "mkdir", "-p", file_parent])
                run_adb(["push", str(local_path), f"{device_root}/{relative_path}"])
    for relative_path in [*individual_pushes, "catalog.json"]:
        local_path = content_root / relative_path
        remote_parent = str(PurePosixPath(device_root, relative_path).parent)
        run_adb(["shell", "mkdir", "-p", remote_parent])
        run_adb(["push", str(local_path), f"{device_root}/{relative_path}"])
    return {
        "push": individual_pushes,
        "groupedPush": grouped_pushes,
        "groupedFallback": grouped_fallbacks,
        "remove": plan["remove"],
        "finalize": plan["finalize"],
    }


def group_complete_package_pushes(
    catalog: dict[str, Any],
    push_paths: Iterable[str],
    content_root: Path,
) -> tuple[list[dict[str, Any]], list[str]]:
    pending = set(push_paths)
    groups: list[dict[str, Any]] = []
    for package in package_records(catalog):
        package_paths = [record["path"] for record in package["files"]]
        if len(package_paths) < 16 or not set(package_paths).issubset(pending):
            continue
        common = posixpath.commonpath(package_paths)
        common_path = PurePosixPath(common)
        if len(common_path.parts) < 2 or not (content_root / common).is_dir():
            continue
        groups.append(
            {
                "packageId": package["id"],
                "path": common,
                "fileCount": len(package_paths),
            }
        )
        pending.difference_update(package_paths)
    return groups, sorted(pending)


def load_json(path: Path) -> dict[str, Any]:
    value = json.loads(path.read_text(encoding="utf-8"))
    if not isinstance(value, dict):
        raise ContentError(f"Expected a JSON object: {path}")
    return value


def refresh_content_file(
    source_root: Path,
    content_root: Path,
    source_specification: dict[str, Any],
    package_id: str,
    file_id: str,
) -> dict[str, Any]:
    """Refresh one explicit source file without rebuilding a multi-GB pack."""
    source_root = source_root.resolve()
    content_root = content_root.resolve()
    catalog = read_catalog(content_root)
    if source_specification.get("schema") != SOURCE_SCHEMA:
        raise ContentError(
            f"Unsupported source schema: {source_specification.get('schema')!r}"
        )
    source_package = next(
        (
            value
            for value in source_specification.get("packages", [])
            if value.get("id") == package_id
        ),
        None,
    )
    if source_package is None:
        raise ContentError(f"Unknown source package: {package_id}")
    source_file = next(
        (
            value
            for value in source_package.get("files", [])
            if value.get("id") == file_id
        ),
        None,
    )
    if source_file is None:
        raise ContentError(
            f"{package_id}/{file_id} is not an explicit source file"
        )
    catalog_package = next(
        (value for value in catalog["packages"] if value["id"] == package_id),
        None,
    )
    if catalog_package is None:
        raise ContentError(f"Catalog package is missing: {package_id}")
    catalog_file = next(
        (value for value in catalog_package["files"] if value["id"] == file_id),
        None,
    )
    if catalog_file is None:
        raise ContentError(f"Catalog file is missing: {package_id}/{file_id}")

    source_relative = safe_relative_path(source_file.get("source"))
    output_relative = safe_relative_path(
        source_file.get("path", source_relative)
    )
    if output_relative != catalog_file["path"]:
        raise ContentError(
            f"Catalog path changed for {package_id}/{file_id}: "
            f"{catalog_file['path']} -> {output_relative}; run a full build"
        )
    source = (source_root / source_relative).resolve()
    destination = (content_root / output_relative).resolve()
    source.relative_to(source_root)
    destination.relative_to(content_root)
    if not source.is_file():
        raise ContentError(f"Source file does not exist: {source_relative}")
    destination.parent.mkdir(parents=True, exist_ok=True)
    temporary = destination.with_name(destination.name + ".refreshing")
    shutil.copyfile(source, temporary)
    temporary.replace(destination)

    catalog_file["size"] = destination.stat().st_size
    catalog_file["sha256"] = sha256_file(destination)
    content_version = source_specification.get("contentVersion")
    if not isinstance(content_version, str) or not content_version:
        raise ContentError("Source contentVersion must be a non-empty string")
    catalog["contentVersion"] = content_version
    catalog["generatedAtUtc"] = datetime.now(timezone.utc).isoformat()
    package_records(catalog)
    catalog_path = content_root / "catalog.json"
    catalog_path.write_text(
        json.dumps(catalog, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    return {
        "packageId": package_id,
        "fileId": file_id,
        "path": output_relative,
        "size": catalog_file["size"],
        "sha256": catalog_file["sha256"],
        "contentVersion": content_version,
    }


def command_build(arguments: argparse.Namespace) -> int:
    catalog = build_content(
        arguments.source_root, arguments.output, load_json(arguments.spec)
    )
    print(
        json.dumps(
            {
                "status": "built",
                "output": str(arguments.output.resolve()),
                "contentVersion": catalog["contentVersion"],
                "files": len(catalog_file_map(catalog)),
            },
            indent=2,
        )
    )
    return 0


def command_validate(arguments: argparse.Namespace) -> int:
    report = validate_content(arguments.content_root)
    print(json.dumps(report, indent=2))
    return 0 if report["status"] == "available" else 1


def command_refresh_file(arguments: argparse.Namespace) -> int:
    result = refresh_content_file(
        arguments.source_root,
        arguments.content_root,
        load_json(arguments.spec),
        arguments.package,
        arguments.file,
    )
    print(json.dumps(result, indent=2))
    return 0


def command_adb_sync(arguments: argparse.Namespace) -> int:
    plan = adb_sync(arguments.content_root, arguments.package, arguments.device_root)
    print(json.dumps(plan, indent=2))
    return 0


def parser() -> argparse.ArgumentParser:
    root = argparse.ArgumentParser(
        description="Build, validate, and sync LovePlus external content packs."
    )
    commands = root.add_subparsers(dest="command", required=True)

    build = commands.add_parser("build", help="Build a versioned content directory.")
    build.add_argument("--source-root", type=Path, default=Path.cwd())
    build.add_argument("--spec", type=Path, required=True)
    build.add_argument("--output", type=Path, required=True)
    build.set_defaults(handler=command_build)

    validate = commands.add_parser("validate", help="Validate a content directory.")
    validate.add_argument("content_root", type=Path)
    validate.set_defaults(handler=command_validate)

    refresh = commands.add_parser(
        "refresh-file",
        help="Refresh one explicit file in an existing content directory.",
    )
    refresh.add_argument("content_root", type=Path)
    refresh.add_argument("--source-root", type=Path, default=Path.cwd())
    refresh.add_argument("--spec", type=Path, required=True)
    refresh.add_argument("--package", required=True)
    refresh.add_argument("--file", required=True)
    refresh.set_defaults(handler=command_refresh_file)

    sync = commands.add_parser("adb-sync", help="Incrementally sync content to a debug app.")
    sync.add_argument("content_root", type=Path)
    sync.add_argument("--package", default="dev.loveplus.mobile.debugrunner")
    sync.add_argument("--device-root")
    sync.set_defaults(handler=command_adb_sync)
    return root


def main() -> int:
    try:
        arguments = parser().parse_args()
        return arguments.handler(arguments)
    except (ContentError, OSError, subprocess.CalledProcessError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
