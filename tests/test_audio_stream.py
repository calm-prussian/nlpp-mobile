import json
import subprocess
import unittest
from pathlib import Path

from tools.LovePlusAudioStream import read_bcstm


ROOT = Path(__file__).resolve().parents[1]
STREAMS = ROOT / "extracted/partition0/romfs/Plus/Sound/stream"


class AudioStreamTests(unittest.TestCase):
    def test_non_looping_stream_metadata_matches_original_container(self):
        info = read_bcstm(STREAMS / "STRM_BGM_LP2_P017.bcstm")
        self.assertEqual(info.codec, 2)
        self.assertFalse(info.looped)
        self.assertEqual((info.channels, info.sample_rate), (2, 19000))
        self.assertEqual(info.frame_count, 3497773)

    def test_looping_stream_metadata_preserves_exact_frame_boundary(self):
        info = read_bcstm(STREAMS / "STRM_BGM_094.bcstm")
        self.assertTrue(info.looped)
        self.assertEqual((info.channels, info.sample_rate), (2, 24546))
        self.assertEqual((info.loop_start_frame, info.frame_count), (630784, 2141383))
        self.assertAlmostEqual(info.loop_start_seconds, 25.6980363399)

    def test_portable_mono_input_is_explicitly_encoded_as_stereo_vorbis(self):
        manifest = json.loads(
            (ROOT / "resource/audio/audio_stream_render_manifest_v1.json").read_text()
        )
        contract = json.loads(
            (ROOT / "resource/audio/audio_stream_contract_v1.json").read_text()
        )
        mono = next(row for row in contract["rows"] if row["channels"] == 1)
        rendered = next(row for row in manifest["streams"] if row["name"] == mono["name"])
        asset = ROOT / rendered["assets"][0]["path"]
        probe = subprocess.run(
            [
                "ffprobe", "-v", "error", "-select_streams", "a:0",
                "-show_entries", "stream=codec_name,channels",
                "-of", "json", str(asset),
            ],
            check=True,
            capture_output=True,
            text=True,
        )
        stream = json.loads(probe.stdout)["streams"][0]
        self.assertEqual(stream, {"codec_name": "vorbis", "channels": 2})


if __name__ == "__main__":
    unittest.main()
