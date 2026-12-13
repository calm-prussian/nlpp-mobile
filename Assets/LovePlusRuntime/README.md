# LovePlus ScenarioRuntime v1

This directory contains the Unity runtime for the recovered LovePlus+ script
contract. It consumes `loveplus-scenario-ir-v6` JSON and random-access
`loveplus-scene-data-v1`; it never parses SBN2/SOB2, DBIN2 XML, or XOR streams
on the device.

Runtime responsibilities:

- `SceneDataPackReader`: indexed seek, independent zlib decompression, Adler-32
  and SHA-256 validation.
- `ScenarioRuntime`: entry selection, basic blocks, expressions, slots,
  branches, nested token64 route calls, return, suspend and resume.
- `ScenarioScriptCatalog`: resolves the plaintext SBN2 route identity and SOB2
  entry selector used by `DISPATCH_TOKEN64`.
- `NativeCommandRegistry`: strict numeric command dispatch. Unknown commands
  fail by default and in release. An explicitly enabled development registry
  may record-and-noop individually registered presentation commands; each
  fallback carries a required reason and is visible to Golden Trace. The
  registry can also validate and apply the generated compatibility-policy JSON
  without relaxing state/control/wait commands.
- `LovePlusNativeCommands`: first voice/motion/face/background/wait/flag
  adapters.
- `SceneDataPresentationBinding`: voice-to-dialogue binding and conservative
  choice candidates.
- `SceneDataPresentationDispatchHandler`: state-15 single text-page tickets
  plus verified state-16 choice tickets. Type-4 is contextual: a single page
  under state 15 and a selectable label under state 16. Choice resume values
  are one-based and written to `argument[0]` before execution continues.
- `IScenarioVoiceSequenceSink`: optional ordered SceneData cue playback. The
  Unity sink applies preserved millisecond-like pre-cue delays; exact original
  skip/interruption policy remains trace-gated.
- `ScenarioRuntimeDriver`: Unity timer ticket host; animation, dialogue and
  choice systems resume their own tickets explicitly.
- `UnityScenarioPresentationSink`: optional uGUI/audio adapter and selector
  events for animation, face and background presentation.
- `LovePlusPresentationDocument`: validates the compact 1,370-selector × nine
  runtime-target / 64-face player database produced from the recovered binary
  contracts. The demo's `LovePlusCharacterPresentationController` applies
  Manaka body/skirt/brow/eye/mouth clips as separate PlayableGraph layers,
  advances recovered portable phase sequences, and consumes queued motion at
  the terminal boundary.

All three dispatch opcodes now have concrete runtime behavior. Every group uses
the state-16 choice contract, even when records are type-9 text labels; every
single record uses a state-15 acknowledgement page. Face selector-to-asset
lookup and the t028 multi-MOT phase/parallel-skirt path are executable. The
package-loader group metadata, motion variant condition, eye-pair control,
background lookup, and exact voice presentation parity remain open. The contracts are
reproducible with the tools in the project root.

Run `LovePlus > Verify ScenarioRuntime v1` in Unity, or execute
`LovePlus.Scenario.Editor.ScenarioRuntimeSmokeTest.RunFromCommandLine` in batch
mode. The smoke test reads the real `a035/object12` IR and SceneData pack.
