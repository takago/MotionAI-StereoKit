# Architecture

- `MotionAI-DotNet` (namespace `MotionAI.DotNet`, submodule `external/MotionAI-DotNet`): GLB parsing, humanoid metadata, normalized pose, VRMA tracks and player. No XR dependency.
- `MotionAI.StereoKit`: load VRM via standard StereoKit and bind humanoid nodes by unique name (glTF index is used to resolve metadata). Apply/capture on the application thread.
- `MotionAI.DotNet.MotionApiClient`: bounded REST and SSE transport, Bearer authentication, cancellation and full VRMA delivery. No StereoKit dependency.
- `samples/MotionAI.StereoKit.Demo`: CLI paths, floating playback and Engine panels. Background jobs perform HTTP and VRMA decoding; completed results are consumed by the frame thread.

The normalized pose uses right-handed VRM 1.0 coordinates, with hips translation relative to rest scaled to a 0.9 m hip height. Rest rotations are conjugated into the canonical basis (the equivalent of the Unity v0.4.6 normalization without its handedness mirror). Destination local rotations use `restLocal * inverse(canonicalRestWorld) * delta * canonicalRestWorld`. Missing optional humanoid parents are folded into the nearest bound descendant. This is a rotation-based retarget, not IK. A captured folded pose cannot reconstruct absent individual joints. Hip vertical displacement is applied locally; horizontal displacement is accumulated separately when root motion is enabled. Seek changes the pose, not accumulated travel. No collision or foot locking. StereoKit 0.3.11 applies a Y-180 correction to GLTF root nodes; visual yaw is separate and adjustable.

## Initial limitations

- Experimental. v0.1.0 was confirmed by the maintainer in the Linux simulator. v0.2.1 was confirmed by the maintainer for Engine generation and recognition; v0.6.0 basic motion control and autonomous behavior were confirmed by the maintainer; OpenXR hardware remains unverified.
- Standard glTF materials only. No MToon, expression animation, spring bones or look-at. VRM 0.x mapping is experimental, especially non-T-pose models. Unique named bone nodes required. Negative/nonuniform bone scales and shear not guaranteed.
- VRMA 1.0 GLB with dense float accessors and LINEAR/STEP rotation and hips translation tracks, first animation only. No CUBICSPLINE, sparse or external buffers, animation of non-humanoid nodes, or facial animation. Untracked bones return to rest.
- Single avatar demo; REST/SSE generation and REST file recognition are available. SSE waits for the completed VRMA, not incremental playback. Live pose transport, audio/video input and autonomous behavior are experimental in this snapshot. Milo and wave demo assets are bundled.
- The demo accepts paths at launch and can replace the current clip after Engine generation; local file changes require restart. Crossfade is a pose blend, not foot-contact optimization.

## Attribution

Retargeting and track handling are based on the approach in MotionAI-Unity v0.4.6 (`Runtime/HumanoidRig.cs`, `VrmaCodec.cs`, `MotionData.cs`, `MotionPlayer.cs`), MIT; its copyright notice is retained. StereoKit remains an external NuGet dependency.

## Realtime modules

`PoseWire` serializes canonical 22-bone frames; `EngineSocket` owns a single send loop and a receive loop, with replaceable pose/state slots. `BehaviorSession` gates decoded clips by revision, ACK freshness and player availability. `MediaApi` contains optional voice/capture endpoints; `LinuxMedia` and `LiveCapture` in the demo own device processes and capture lifetime. No StereoKit calls are made by these workers. See ADVANCED.md for limitations.
