# Offline Bilingual Speech Recognition (`loveplus_asr`)

`loveplus_asr.cpp` wraps official MIT-licensed `whisper.cpp` behind a small, bounded C ABI
(`lp_asr_load_file`, `lp_asr_load_memory`, `lp_asr_transcribe`, `lp_asr_transcribe_bilingual`,
`lp_asr_free`) for on-device Chinese (`zh`) and Japanese (`ja`) voice command recognition.

Key runtime properties:

- **100% offline, zero cloud traffic**: inference executes locally on a background worker
  thread from a quantized GGML Whisper model (`ggml-tiny-q5_1.bin` ~31 MiB or
  `ggml-base-q5_1.bin` ~57 MiB) placed in `<contentRoot>/extra/ASR/` or imported in-app to
  `<persistentDataPath>/asr/ggml-model.bin`.
- **Single-encode bilingual inference & bounded short-utterance latency**:
  `lp_asr_transcribe_bilingual` computes the log-Mel spectrogram and Transformer encoder
  cross-attention KV cache once per utterance (`audio_ctx` floor 384 frames = 7.68 s) and
  reuses it across greedy (`temperature = 0`, `max_tokens = 24`) Japanese and Chinese decoding,
  capping mobile worker threads at 2 to avoid big.LITTLE thermal throttling.
- **ARMv8.2 (`dotprod` + `fp16`) SIMD with graceful fallback**: `ggml-cpu` is compiled with
  `-march=armv8.2-a+dotprod+fp16` on ARM64 targets (macOS Apple Silicon, Android `arm64-v8a`,
  iOS `arm64`), while `loveplus_asr.cpp` stays on baseline ARMv8-A and probes runtime CPU
  capabilities (`getauxval(AT_HWCAP)` on Android, `sysctlbyname` on iOS) so pre-ARMv8.2 devices
  cleanly report `lp_asr_is_available() == 0` and fall back to touch controls without crashing.
- **No external runtime library dependencies**: built with pure `ggml-cpu` POSIX threads and
  architecture SIMD (ARMv8.2 DotProd/FP16 / x86 SSE4.2), avoiding runtime `libomp` or `.metallib` files.

Build with `python3 -m tools.LovePlusBuildAsr` (CMake 3.14+, C/C++17 compiler, and Unity
Android NDK). The script fetches SHA-256-pinned `whisper.cpp` 1.9.6 into ignored
`Builds/asr-native/sources/`, then compiles:

- `Assets/Plugins/macOS/libloveplus_asr.dylib` (Universal `arm64` + `x86_64` via `lipo`)
- `Assets/Plugins/Android/arm64-v8a/libloveplus_asr.so` (`arm64-v8a`, 16 KiB ELF page aligned)
- `Assets/Plugins/iOS/libloveplus_asr.a` (`--platform ios`, merged static archive via `libtool`)

Generated plugin binaries are ignored in Git while their Unity `.meta` files are tracked.
To download a SHA-256-verified multilingual GGML model into `Builds/asr-native/models/` (or a
custom output path) for local testing:

```sh
python3 -m tools.LovePlusBuildAsr --download-model tiny-q5_1
```
