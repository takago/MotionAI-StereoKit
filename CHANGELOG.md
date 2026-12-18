# Changelog

## v0.8.3

- Rename the sample to MotionAI StereoKit Demo, including project paths and sample namespace. Preserve Android package and Engine settings.

## v0.8.2

- Standard .NET SDK setup and Makefile commands for desktop, smoke tests and Android APKs.
- Update the shared library to v0.2.2; no motion or Android runtime changes.

## v0.8.1

- Adopt MotionAI-DotNet v0.2.1 settings parser and validation.
- Android JSON file picker and ADB staging import, with review before apply.
- Android Keystore AES-GCM settings storage and legacy private JSON migration.
- APK build and XR hardware verification required for this update.

## v0.8.0

- Adopt MotionAI-DotNet v0.2.0 and rename imports and smoke projects.
- Native StereoKit microphone with portable 48 kHz to 16 kHz PCM/VAD.
- Shared Motion Studio entry point and experimental Android ARM64 APK project.
- Save Engine settings from the UI. Linux local camera remains optional; Android local camera is not implemented.
- Desktop and Android builds require verification.

## v0.7.0

- Extract MotionAI-DotNet as a pinned Git submodule.
- Reconnect pose sessions and resume behavior only after a fresh ACK.
- Show send rate, caption age and reconnect status.
- Android and Unity migration remain future work.

## v0.6.0 (integration preview)

- Add shared pose-stream-v1 WebSocket, 22-body-bone canonical frames, ACK freshness and recognition captions.
- Add explicit/session-conditioned generation, bounded manual continuous prefetch and Engine behavior/recovery/prefetch with revision and completion ACKs.
- Add Linux FFmpeg microphone capture with optional RMS VAD and 1 s pre-roll; voice multipart API.
- Add live capture API, optional local V4L2 JPEG upload, latest pose interpolation and VRMA retrieval.
- Add optional XR avatar grab handle and VRM extension inventory.
- Keep v0.2.1 TLS configuration, CLI avatar selection and bundled assets.
- Add payload smoke checks and advanced verification guide. No .NET runtime build or XR hardware test was possible in the packaging environment.
- Remaining: within-request SSE playback, full MToon, Spring Bone, expressions and physical XR collision/navigation.

## v0.2.1

- Add explicit, opt-in `skipTlsVerification` for Engine HTTPS requests (disabled by default).
- Show a persistent Engine panel warning and a startup warning when enabled.
- Print full request exception details, including inner exceptions, to the terminal.
- Keep remote HTTP and redirect restrictions unchanged.

## v0.2.0

- Add Engine REST health, models, defaults, text generation and multipart file recognition.
- Add bounded SSE generation with progress, completion validation and cancellation.
- Add in-memory VRMA parsing, background requests, automatic crossfade playback, local VRMA saving and an Engine control panel.
- Add JSON configuration with environment overrides, bundled Milo/wave quick start and mock/live API smoke checks.
- Preserve the v0.1.0 rig and playback implementation. Live pose sessions, partial chunk playback, voice/video and autonomous behavior remain future work.

## 0.1.0 (development preview)

- Initial SDK/Core separation and local VRM/VRMA playback sample.
- Experimental retargeting, normalized pose capture, playback and root displacement.
- CLI smoke project and documentation. Engine networking is not implemented yet.
