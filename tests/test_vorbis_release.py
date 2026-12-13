import hashlib
import math
from pathlib import Path
import shutil
import struct
import tempfile
import unittest
import wave

from tools.LovePlusVorbisRelease import decoder, decode_shape, encode
from tools.LovePlusFullResourcePack import build, PackError

ROOT = Path(__file__).resolve().parents[1]
LIBRARY = ROOT/'build/audio-native/macos/libloveplus_vorbis.dylib'


class VorbisReleaseTests(unittest.TestCase):
    def test_ogg_keeps_original_voice_id_and_rejects_duplicate_formats(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)/'source'; root.mkdir()
            (root/'voice_000123.ogg').write_bytes(b'OggS')
            packed = build('voice', root, ['.ogg'], Path(temporary)/'pack')
            self.assertEqual(packed['entries'][0]['id'], '000123')
            (root/'voice_000123.wav').write_bytes(b'RIFF')
            with self.assertRaises(PackError):
                build('voice', root, ['.ogg', '.wav'], Path(temporary)/'duplicate')

    @unittest.skipUnless(LIBRARY.exists() and shutil.which('oggenc'),
                         'Run python3 -m tools.LovePlusBuildVorbis and install vorbis-tools')
    def test_native_decode_non_frame_aligned_duration_and_resumable_encoding(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary); source = root/'voice_000123.wav'; output = root/'encoded'
            with wave.open(str(source), 'wb') as stream:
                stream.setparams((1, 2, 32000, 0, 'NONE', 'not compressed'))
                stream.writeframes(b''.join(struct.pack('<h', int(12000*math.sin(i*.06))) for i in range(32001)))
            entry = {'id': '000123', 'path': source.name, 'sha256': hashlib.sha256(source.read_bytes()).hexdigest()}
            lib = decoder(LIBRARY)
            first = encode(entry, root, output, lib, 'test')
            self.assertEqual((first['frames'], first['sample_rate'], first['channels']), (32001, 32000, 1))
            stamp = (output/'voice_000123.ogg').stat().st_mtime_ns
            self.assertEqual(encode(entry, root, output, lib, 'test'), first)
            self.assertEqual((output/'voice_000123.ogg').stat().st_mtime_ns, stamp)
            with self.assertRaises(ValueError): decode_shape(lib, b'invalid')
            source.write_bytes(b'changed')
            with self.assertRaisesRegex(ValueError, 'Source WAV changed'):
                encode(entry, root, output, lib, 'test')
