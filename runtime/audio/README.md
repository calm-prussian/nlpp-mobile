# Packed dialogue Vorbis decoder

`loveplus_vorbis.c` wraps official libvorbisfile with bounded memory callbacks. Each
voice gets its own decoder, so no state crosses voice IDs. It returns interleaved
float PCM and checks the actual decoded length against the container's PCM total.
Chained streams, invalid headers, truncated decode, unsupported channels/rates and
allocations above 64 MiB are rejected. The C# caller additionally checks the packed
index's frame count, channel count and sample rate before creating an AudioClip.
No fixed time trimming, normalization or script timing changes are applied.

Build with `python3 -m tools.LovePlusBuildVorbis` (CMake 3.13+, C compiler and the
Unity Android NDK). The script fetches SHA-256-pinned libogg 1.3.6 and libvorbis
1.3.7 archives from Xiph, then builds static dependencies into one small plugin.
Sources/cache stay in ignored `Builds/audio-native/`; generated Unity binaries are
ignored individually, while their `.meta` files remain source controlled. The
macOS Editor binary is universal ARM64/x86_64; the Android binary is ARM64 and
uses 16 KiB ELF segment alignment. Players never download a codec.

For iPhone ARM64, run `python3 -m tools.LovePlusBuildVorbis --platform ios`.
Repeat `--platform` to also build `macos` or `android`; omitting it preserves the
original macOS + Android default. The iOS archive merges the wrapper and all codec
dependencies into `Assets/Plugins/iOS/libloveplus_vorbis.a`, statically linked by
Unity and called through `DllImport("__Internal")`. It is device-only, not a
simulator library. Its importer metadata is tracked; the generated archive is not.

Licenses are in `THIRD_PARTY_NOTICES.txt` and copied to the release directory.
Upstream releases/checksums: https://xiph.org/downloads/

Validation:

```sh
python3 -m unittest tests.test_vorbis_release tests.test_full_resource_pack tests.test_offline_release -v
```

`LovePlus.Demo.Editor.VorbisVoiceSmokeTest.RunFromCommandLine` verifies 300 test
voices through the actual packed resolver, cache and AudioClip, against PCM16
decoded with official oggdec. `BuildProbeFromCommandLine` builds an isolated
IL2CPP Android app (`dev.loveplus.vorbisprobe`) using the same runtime path.
The probe reads its private `files/trial/` directory (transfer using `adb exec-in
run-as ... tar`), and writes private `files/vorbis-unity-results.json`. It never
reads or writes game saves. Fixture layout is `voice-test.json`,
`audio/voice/all/{index.json,voice-*.lpar}` and `reference/<id>.pcm`; original
trial metadata is in `resource/audio/codec-trial-v1/report.json`.

`ValidateAndBuildProbeFromCommandLine` also runs the content importer regression
and imports both complete release archives, validating all hashes. Set
`LOVEPLUS_RELEASE_OUTPUT` to select the release directory. Results and build logs
are in `Builds/audio-native/`. These checks cover decode shape, PCM correspondence,
cache behavior and import; they do not replace scene-level lip-sync/listening QA.
