> [!IMPORTANT]
> This standalone repository is no longer actively developed. Its SDK and demo have moved to [MotionAI-DotNet](https://github.com/takago/MotionAI-DotNet). See the [v0.3.0 release](https://github.com/takago/MotionAI-DotNet/releases/tag/v0.3.0) for current packages and demos. The original documentation below is retained for historical reference.

# MotionAI-StereoKit

Open-source experimental C# SDK by **TAKAGO LAB** for AI-driven VRM characters in StereoKit, using [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine).

## Features

- Shared [MotionAI-DotNet](https://github.com/takago/MotionAI-DotNet) library, realtime pose reconnect and diagnostics.

- VRM humanoid loading (VRM 1.0; experimental 0.x) and VRMA retargeting, playback, crossfade and optional root motion.
- Text-to-motion generation through Engine REST/SSE, automatic playback, and file-based motion recognition.
- Asynchronous requests with progress and cancellation; generated VRMA can be saved locally.
- Experimental shared pose streaming, pose-conditioned generation, continuous playback and autonomous behavior with Engine prefetch.
- StereoKit-native microphone (RMS VAD), Linux local camera/Engine registered-source capture and XR avatar grab handle. Experimental Android APK target.
- Separate SDK and MotionAI StereoKit Demo demo; Linux-first .NET CLI, StereoKit simulator and OpenXR.

## Quick Start

Clone with `git clone --recurse-submodules https://github.com/takago/MotionAI-StereoKit.git`. On Linux, run `make setup` if the SDK is missing, then `make` and `make run`. Use `make xr` for OpenXR, `make test` for all six smoke checks, or `make apk` with the Android workload installed. See [development setup](docs/DEVELOPMENT.md) and [Android setup](docs/ANDROID.md). Standard .NET CLI commands remain available.

Clone with the shared library submodule:

```bash
git clone --recurse-submodules https://github.com/takago/MotionAI-StereoKit.git
cd MotionAI-StereoKit
```

Requires .NET 10 SDK and StereoKit 0.3.11-compatible runtime environment. Milo and a sample wave motion are included.

```bash
dotnet build
dotnet run --project samples/MotionAI.StereoKit.Demo -- --simulator
```

To connect to a running Engine, copy the example configuration and edit its URL and API key:

```bash
cp engine.example.json engine.json
chmod 600 engine.json
# Edit engine.json with your Engine URL and key.
dotnet run --project samples/MotionAI.StereoKit.Demo -- --simulator
```

For development servers with a certificate problem, see the explicit TLS verification opt-out in [Engine configuration](docs/ENGINE.md). Normal certificate verification is enabled by default.

In the Engine panel, select **Check connection**, enter a motion prompt, then **Generate & play**. Use **Recognize current VRMA** to describe the loaded/generated clip. The sample also works offline.

Use `--xr` for OpenXR, or specify your own avatar and motion paths before the options. See [Engine configuration and API](docs/ENGINE.md), [architecture and limitations](docs/ARCHITECTURE.md), and [testing](docs/TESTING.md).

Open **Pose / behavior panel** for shared poses, realtime recognition and autonomous behavior. Open **Voice / capture panel** for native microphone and registered capture sources (FFmpeg only for Linux local camera). See [advanced features and verification](docs/ADVANCED.md).

Basic motion control and autonomous behavior have been tested in the Linux simulator. Audio, video and OpenXR hardware support remain experimental and unverified. MToon, Spring Bone, morph expressions and within-request SSE chunk playback are not implemented; extension detection is available.

See [shared library and recovery](docs/DOTNET.md). See [Android APK builds and engine.json import](docs/ANDROID.md). Unity migration and Android local camera input are future work.

## Related projects

[VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine) · [MotionAI-Unity](https://github.com/takago/MotionAI-Unity) · [FusionVRM](https://github.com/takago/FusionVRM) · [StereoKit](https://github.com/StereoKit/StereoKit)

MIT (SDK). Early development; APIs are not stable. Sample asset provenance is in [assets/README.md](assets/README.md).
