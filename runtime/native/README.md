# LovePlus+ native animation core (`libloveplus_anim`)

This zero-dependency C++17 library is the platform-neutral animation evaluator
for `nlpp-mobile`. It parses validated `BONE`, `MOT`, and `MANM` payloads from
memory, evaluates original linear/Hermite curves, applies explicit global-bone
aliases, mixes skeletal layers per channel, and evaluates material parameters.

It exposes a C ABI (`include/loveplus/animation_c_api.h`) bound in Unity C# via
`LovePlusNativeAnimationBridge` (`Assets/LovePlusRuntime/Runtime/LovePlusNativeAnimationBridge.cs`)
with automatic managed C# fallback whenever the native binary is absent.

Build and run `ctest` (`animation_runtime_test` + `animation_c_api_test`):

```sh
# Build macOS Universal + Android ARM64 plugins into Builds/anim-native/ and run ctest
python3 -m tools.LovePlusBuildNativeAnim

# Build iOS ARM64 static library (macOS + Xcode)
python3 -m tools.LovePlusBuildNativeAnim --platform ios
```

Layer order is defined by each character animation manifest. Call
`applySkeletalLayer` once for each active skeletal layer, beginning with a pose
from `makeBindPose`. Multiple samples in the same call are cross-faded. Later
calls override only channels actually owned by that layer. Use
`evaluateMaterialLayer` for MANM clips and forward the returned target/parameter
values to the recreated shader.
