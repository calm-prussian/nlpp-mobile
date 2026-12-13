#!/usr/bin/env python3
"""Canonical developer/build asset paths under unity-assets/ vs delivery paths under resource/."""
from __future__ import annotations

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

UNITY_ASSETS_REL = "unity-assets"
BOOTSTRAP_REL = "unity-assets/bootstrap"
BOOTSTRAP_LOVEPLUS_REL = "unity-assets/bootstrap/LovePlusDemo"
APP_ICON_REL = "unity-assets/bootstrap/AppIcon"
UNITY_CONTENT_REL = "unity-assets/content"
UNITY_CONTENT_LOVEPLUS_REL = "unity-assets/content/LovePlusDemo"
EDITOR_CAPTURE_REL = "unity-assets/editor-capture"
REDRAW_SOURCES_REL = "unity-assets/redraw-sources"
TEST_FIXTURES_REL = "unity-assets/test-fixtures"
VORBIS_FIXTURE_REL = "unity-assets/test-fixtures/unity-vorbis-fixture"

UNITY_IMPORT_LINKS: dict[str, str] = {
    "Assets/Resources/LovePlusDemo": BOOTSTRAP_LOVEPLUS_REL,
    "Assets/LovePlusContent/LovePlusDemo": UNITY_CONTENT_LOVEPLUS_REL,
    "Assets/LovePlusDemo/Source": EDITOR_CAPTURE_REL,
    "Assets/LovePlusDemo/Art": APP_ICON_REL,
}


def resolve_dev_path(root: Path, canonical_rel: str, *legacy_rels: str) -> Path:
    """Return canonical path under unity-assets/, falling back to legacy paths only if absent."""
    canonical = root / canonical_rel
    if canonical.exists():
        return canonical
    for legacy in legacy_rels:
        candidate = root / legacy
        if candidate.exists():
            return candidate
    return canonical
