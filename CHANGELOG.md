# Changelog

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
