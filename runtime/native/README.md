# LovePlus+ native animation core

This C++17 library is the platform-neutral animation core for the native
iOS/Android port. It parses validated `BONE`, `MOT`, and `MANM` payloads from
memory, evaluates original linear/Hermite curves, applies explicit global-bone
aliases, mixes skeletal layers per channel, and evaluates material parameters.

The library performs no file I/O and has no third-party dependency. Platform
adapters should read an LPAP entry by its `offset` and `size`, verify its hash
when installing/downloading assets, and pass the payload bytes to `parseMot` or
`parseManm`. Swift can call it through a thin Objective-C++ wrapper; Android can
use the same static library through JNI.

Build and validate against the extracted corpus:

```sh
cmake -S runtime/native -B Builds/native-animation
cmake --build Builds/native-animation
ctest --test-dir Builds/native-animation --output-on-failure
```

Layer order is defined by each character animation manifest. Call
`applySkeletalLayer` once for each active skeletal layer, beginning with a pose
from `makeBindPose`. Multiple samples in the same call are cross-faded. Later
calls override only channels actually owned by that layer. Use
`evaluateMaterialLayer` for MANM clips and forward the returned target/parameter
values to the recreated shader.
