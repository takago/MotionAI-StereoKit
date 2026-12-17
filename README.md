# MotionAI-StereoKit

Experimental open-source C# SDK by **TAKAGO LAB** for VRM motion playback in StereoKit. Intended as a client for [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine). This first development version focuses on local motion playback; no server connection yet.

## Features

- VRM humanoid loading using StereoKit (VRM 1.0; experimental 0.x mapping).
- VRMA body rotation and hips translation playback, normalized retargeting, crossfade, loop, pause, seek and optional root motion.
- Pose capture and application in a common right-handed coordinate system.
- Separate SDK and sample, .NET CLI, Linux-first, simulator or OpenXR.

## Quick Start

Requires .NET 10 SDK and a working StereoKit 0.3.11 environment. The Milo demo avatar and a sample wave animation are included, so you can start immediately.

```bash
dotnet build MotionAI-StereoKit.slnx
dotnet run --project tests/MotionAI.Core.Smoke -- assets/milo.vrm assets/wave.vrma
dotnet run --project samples/MotionStudio -- assets/milo.vrm assets/wave.vrma --simulator
```

Use `--xr` for OpenXR (StereoKit may fall back to the simulator). Use `--yaw 180` if a model faces away. The panel provides playback and positioning controls. For a real skinned avatar test, use a VRM that you are permitted to use.

See [architecture and limitations](docs/ARCHITECTURE.md) and [test checklist](docs/TESTING.md).

## Related projects

[VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine) · [MotionAI-Unity](https://github.com/takago/MotionAI-Unity) · [FusionVRM](https://github.com/takago/FusionVRM) · [StereoKit](https://github.com/StereoKit/StereoKit)

MIT. Early development; APIs are not stable.
