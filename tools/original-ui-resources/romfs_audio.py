"""Index and decode individual ROMFS audio clips for the browser."""

from collections import defaultdict
from functools import lru_cache
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from LovePlusDbin2 import DbinFile
from SirenVoiceSampleExtractor import DEFAULT_FFMPEG, decode_entry, read_index, read_parameters

SOUND = Path("Plus/Sound")
VOICE_BANK = SOUND / "Siren14Voice.spp"
WAVE_SUFFIXES = {".bcstm", ".bcwav"}
CHARACTERS = {"MANAKA": "爱花", "RINKO": "凛子", "NENE": "宁宁"}


@lru_cache(maxsize=1)
def voice_bank(romfs):
    package = romfs / VOICE_BANK
    entries = read_index(romfs / SOUND / "Siren14voice.bin", package.stat().st_size)
    params = read_parameters(romfs / SOUND / "Siren14Voice.dpb")
    return entries, params


def voice_speakers(romfs, count):
    speakers = defaultdict(set)
    script = romfs / "script/bin/script"
    for path in sorted(script.glob("*.dbin2")):
        if path.name.startswith("._"):
            continue
        for obj in DbinFile.read(path).objects:
            for record in obj.records:
                if not record.voices or record.value0 >> 14 != 9:
                    continue
                index = record.value0 & 0x3FFF
                if index >= len(obj.texts):
                    continue
                speaker = obj.texts[index].value.strip()
                if speaker:
                    for identity, _ in record.voices:
                        if 0 <= identity < count:
                            speakers[identity].add(speaker)
    return speakers


def scan_audio(romfs):
    files = []
    root = romfs / SOUND
    for path in sorted(root.rglob("*")):
        if path.suffix not in WAVE_SUFFIXES or path.name.startswith("._") or not path.is_file():
            continue
        expected_magic = b"CSTM" if path.suffix == ".bcstm" else b"CWAV"
        with path.open("rb") as source:
            if source.read(4) != expected_magic:
                continue
        name = path.stem.upper()
        if name.startswith("STRM_BGM"):
            scope, category = "BGM", "流式配乐"
        elif name.startswith("STRM_VX_"):
            scope = "角色语音"
            category = next(
                (CHARACTERS[part] for part in name.split("_") if part in CHARACTERS),
                "流式语音与人声",
            )
        elif path.suffix == ".bcwav":
            scope, category = "音效采样", path.relative_to(root).parts[0]
        else:
            scope, category = "其他音频", "事件流音频"
        files.append([path.relative_to(romfs).as_posix(), scope, category])

    entries, params = voice_bank(romfs) if (romfs / VOICE_BANK).is_file() else ([], None)
    speakers = voice_speakers(romfs, len(entries)) if entries else {}
    raw_labels = sorted({next(iter(names)) for names in speakers.values() if len(names) == 1})
    labels = ["未标注话者", "多个话者", *("剧本标签 " + label for label in raw_labels)]
    label_ids = {name: index for index, name in enumerate(raw_labels, start=2)}
    voices = []
    for entry in entries:
        names = speakers.get(entry.voice_id, set())
        label = label_ids[next(iter(names))] if len(names) == 1 else int(len(names) > 1)
        voices.append([entry.size // params.frame_bytes, label])
    return {"files": files, "voiceBank": VOICE_BANK.as_posix(), "speakers": labels, "voices": voices}


def decode_audio(romfs, relative, voice):
    path = Path(relative)
    if not path.is_relative_to(SOUND) or ".." in path.parts:
        raise ValueError("Expected a ROMFS sound path")
    source = (romfs / path).resolve(strict=True)
    source.relative_to(romfs / SOUND)
    if path == VOICE_BANK:
        entries, params = voice_bank(romfs)
        if type(voice) is not int or not 0 <= voice < len(entries):
            raise ValueError("Invalid voice ID")
        if not DEFAULT_FFMPEG.is_file():
            raise RuntimeError("Missing the project's Siren14 decoder")
        entry = entries[voice]
        with source.open("rb") as handle:
            handle.seek(entry.offset)
            encoded = handle.read(entry.size)
        if len(encoded) != entry.size:
            raise ValueError("Truncated voice entry")
        with tempfile.TemporaryDirectory(prefix="loveplus-audio-preview-") as temp:
            wav = Path(temp) / "voice.wav"
            decode_entry(encoded, wav, params, DEFAULT_FFMPEG)
            return wav.read_bytes()
    if voice is not None or path.suffix not in WAVE_SUFFIXES or source.suffix != path.suffix:
        raise ValueError("Unsupported ROMFS audio source")
    decoder = shutil.which("vgmstream-cli")
    if not decoder:
        raise RuntimeError("Missing vgmstream-cli")
    wav = subprocess.run(
        [decoder, "-i", "-p", str(source)], capture_output=True, check=True, timeout=30
    ).stdout
    if wav[:4] != b"RIFF" or wav[8:12] != b"WAVE":
        raise ValueError("Audio decoder did not produce WAV")
    return wav
