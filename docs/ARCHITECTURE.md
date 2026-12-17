# Architecture

- `MotionAI.Core`: GLB parsing, humanoid metadata, normalized pose, VRMA tracks and player. No XR dependency.
- `MotionAI.StereoKit`: load VRM via standard StereoKit and bind humanoid nodes by unique name (glTF index is used to resolve metadata). Apply/capture on the application thread.
- `samples/MotionStudio`: CLI paths and floating playback controls.

The normalized pose uses right-handed VRM 1.0 coordinates, with hips translation relative to rest scaled to a 0.9 m hip height. Rest rotations are conjugated into the canonical basis (the equivalent of the Unity v0.4.6 normalization without its handedness mirror). Destination local rotations use `restLocal * inverse(canonicalRestWorld) * delta * canonicalRestWorld`. Missing optional humanoid parents are folded into the nearest bound descendant. This is a rotation-based retarget, not IK. A captured folded pose cannot reconstruct absent individual joints. Hip vertical displacement is applied locally; horizontal displacement is accumulated separately when root motion is enabled. Seek changes the pose, not accumulated travel. No collision or foot locking. StereoKit 0.3.11 applies a Y-180 correction to GLTF root nodes; visual yaw is separate and adjustable.

## Initial limitations

- Experimental, uncompiled in the authoring environment. Linux build and XR rendering must be verified on the target machine.
- Standard glTF materials only. No MToon, expression animation, spring bones or look-at. VRM 0.x mapping is experimental, especially non-T-pose models. Unique named bone nodes required. Negative/nonuniform bone scales and shear not guaranteed.
- VRMA 1.0 GLB with dense float accessors and LINEAR/STEP rotation and hips translation tracks, first animation only. No CUBICSPLINE, sparse or external buffers, animation of non-humanoid nodes, or facial animation. Untracked bones return to rest.
- Single avatar/clip demo; no server transport, recognition, audio/video input or autonomous behavior yet. Core protocol integration is next after rig validation. No avatar assets distributed with SDK.
- The demo accepts paths at launch; change clips through SDK `MotionPlayer.Play` or restart the sample. Crossfade is a pose blend, not foot-contact optimization.

## Attribution

Retargeting and track handling are based on the approach in MotionAI-Unity v0.4.6 (`Runtime/HumanoidRig.cs`, `VrmaCodec.cs`, `MotionData.cs`, `MotionPlayer.cs`), MIT; its copyright notice is retained. StereoKit remains an external NuGet dependency.
