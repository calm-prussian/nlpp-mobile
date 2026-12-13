# LovePlus+ Siren14 voice decoder

`Siren14Voice.spp` stores headerless 18.4 kb/s Siren14 frames. Each frame is
46 bytes and decodes to 640 mono PCM samples at 32 kHz (20 ms). This is not
the Microsoft Siren WAV variant: there is no two-bit mode header or per-frame
CRC.

## DPB interpretation

`Siren14Voice.dpb` contains four little-endian integers: `[23, 1, 1, 16]`.
The first value is a count of 16-bit words, **not bytes**. The game's ARM code
uses the values as follows:

- bitrate: `23 * 800 = 18400` bit/s;
- bandwidth mode: `1`, selecting 14 kHz bandwidth and 28 regions;
- channels: `1`;
- PCM rate: base 16 kHz shifted by bandwidth mode, giving 32 kHz.

The corresponding codec frame is therefore 23 words / 46 bytes / 368 bits,
with 640 output samples. Every indexed voice size is divisible by 46.

## Word order

The encoded data is stored as little-endian 16-bit words. The game loads each
word with `ldrsh` and consumes bit 15 first. FFmpeg's generic bit reader
consumes byte 0 first, so `SirenVoiceSampleExtractor.py` exchanges the two
bytes in every word before decoding.

## FFmpeg patch

The bundled patch adds the LovePlus+ 32 kHz Siren14 profile to FFmpeg:

- 28 regions, 640 samples and a five-bit rate-control value;
- 32 rate-control possibilities in the categorizer;
- a 640-point inverse transform/window;
- exact 46-byte raw packet reads;
- 32 kHz metadata for this dedicated raw decoder build;
- previous-frame/zero error concealment for invalid 28-region source frames.

The bundled `ffmpeg-loveplus-macos-arm64` was built from FFmpeg commit
`8d394252d80d045bd5ad473f25e85dc55556105d` and is only for macOS/Apple
Silicon. For another platform, apply `ffmpeg-loveplus-siren.patch` to the same
FFmpeg revision and build the `ffmpeg` executable.

The first frame was cross-checked against the original ARM decoder extracted
from the game. The initial 28 energy values, five-bit rate-control value and
all 28 final categories match exactly. The three sample WAVs also decode with
no invalid-packet warnings or full-scale clipping. Across the entire bank, 10
voices contain 79 invalid source-codec frames. The patched decoder conceals
those positions without dropping their 640 samples; their IDs and exact frame
indexes are recorded in `resource/audio/voice/wav/concealed_voice_ids.tsv`.

## Example

```sh
python3 tools/SirenVoiceSampleExtractor.py \
  --package extracted/partition0/romfs/Plus/Sound/Siren14Voice.spp \
  --index extracted/partition0/romfs/Plus/Sound/Siren14voice.bin \
  --params extracted/partition0/romfs/Plus/Sound/Siren14Voice.dpb \
  --ids 0-2 \
  --output extracted/partition0/romfs/Plus/Sound/decoded_voice_samples
```

To decode or resume the complete bank with sharded output directories:

```sh
python3 tools/SirenVoiceBatchExtractor.py \
  --package extracted/partition0/romfs/Plus/Sound/Siren14Voice.spp \
  --index extracted/partition0/romfs/Plus/Sound/Siren14voice.bin \
  --params extracted/partition0/romfs/Plus/Sound/Siren14Voice.dpb \
  --workers 12 \
  --output resource/audio/voice/wav
```

The completed export contains 92,654 WAVs, 83.035617 hours of PCM audio and a
TSV manifest. Existing files are checked for the exact channel count, sample
width, sample rate and indexed sample count before being skipped.

An earlier experimental version incorrectly treated the DPB value `23` as a
byte count and produced clipped noise. Those WAVs and that interpretation have
been replaced.
