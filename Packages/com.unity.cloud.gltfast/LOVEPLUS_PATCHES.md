# Local glTFast 6.1.0 patch

Embedded from the project's existing Unity package cache, version 6.1.0,
upstream revision `be8b2b4650fa546f20636da498f41059ee52f427`.
Original Apache-2.0 license and attribution are retained in LICENSE.md.

2026-09-11: `Runtime/Scripts/GltfImport.cs` now calls the existing defer agent
before each animation channel. The upstream loop builds thousands of channels
without consulting its frame budget. No curve arithmetic, animation names,
wrap modes, source times, materials, resource mappings or files were changed.
The owner still waits for the completed importer before instantiating the scene.

2026-12-10: `Runtime/Scripts/TimeBudgetPerFrameDeferAgent.cs` now anchors its
per-frame time slice on the first `FitsInCurrentFrame` check of each
`Time.frameCount` instead of `[DefaultExecutionOrder(-10)] Update()`, and skips
`async` state-machine overhead when `ShouldDefer()` is false. Unity executes
`await Task.Yield()` continuations after `MonoBehaviour.Update()`, so anchoring
`m_LastTime` at the start of `Update()` caused normal gameplay `Update()` work
to consume the entire budget beforehand and starve imports to 1 checkpoint/frame.

The upstream Tests folder is retained as Tests~ (including its original files
and metadata). Embedding otherwise enables upstream tests requiring NUnit,
performance-test and meshopt packages not installed in this application. The
project's actual-model editor regressions below do not require those packages.

Regression: `LovePlusGltfAnimationBudgetSmokeTest.RunFromCommandLine` compares
all three actual character GLBs against pre-patch animation curve fingerprints
and checks that animation channels offer additional frame-budget checkpoints.
`LovePlusNativeFashionReplaySmokeTest.RunReadinessFromCommandLine` verifies the
real hidden-load transaction, cancellation, and face/motion history.

Keep this as an embedded package rather than editing Library/PackageCache.
When updating the upstream dependency, reassess whether this patch is needed.
