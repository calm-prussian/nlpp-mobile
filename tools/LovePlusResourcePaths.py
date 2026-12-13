"""Resolve relocated source bytes without rewriting sealed historical evidence IDs."""
from pathlib import Path


def resolve_legacy_source(path: Path) -> Path:
    if path.is_file():
        return path
    value = path.absolute().as_posix()
    if "/Assets/Resources/LovePlusDemo/" in value:
        relative = value.split("/Assets/Resources/LovePlusDemo/", 1)[1]
        group = "bootstrap" if relative.startswith(("Shaders/", "Fonts/", "UI/Startup/", "HighDefinition/UI/Startup/")) else "unity"
        return Path(value.replace("/Assets/Resources/LovePlusDemo/", f"/resource/{group}/LovePlusDemo/", 1))
    return Path(value.replace("/Assets/StreamingAssets/", "/resource/streaming/", 1))


def historical_source_id(relative: str) -> str:
    """Only labels change; readers still hash the actual, byte-identical source."""
    return relative.replace("unity-assets/content/LovePlusDemo/", "Assets/Resources/LovePlusDemo/", 1).replace(
        "unity-assets/bootstrap/LovePlusDemo/", "Assets/Resources/LovePlusDemo/", 1).replace(
        "resource/streaming/", "Assets/StreamingAssets/", 1)
