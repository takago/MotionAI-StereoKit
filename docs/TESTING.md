# Test checklist

1. Build the solution. Run Core smoke with the Engine `milo.vrm`, `wave.vrma`, and Unity `Samples~/QuickStart/test-wave.vrma`. It checks parsing, quaternion normalization, mathematical retarget round trip, pause, loop and stop; it does not exercise native skinning.
2. Launch the simulator with Milo and wave. Verify direction and right arm motion. Milo uses rigid mesh parts, so also repeat on a genuinely skinned VRM with permission to use it. Verify shoulders, elbow, hips, and legs.
3. Try Pause/Resume, Stop, Loop, Seek, Speed, Scale, Distance and Yaw. Verify there is no jump in accumulated travel at loop wrap with a walking clip. Capture pose and inspect console count.
4. Test a second avatar, then `--xr` with OpenXR runtime and hardware. A fallback simulator does not prove headset support.

## Status

Original archives were inspected; Engine supplies Milo and wave, Unity 0.4.6 supplies test-wave. C# compiler and StereoKit native runtime were not available in the authoring container. The maintainer confirmed the v0.1.0 Linux simulator build and playback. The v0.2.0 build, mock test execution, live Engine and rendering still require target-machine verification. Report console errors verbatim.

## v0.2.0 Engine tests

Run the deterministic mock HTTP checks without an Engine:

```bash
dotnet run --project tests/MotionAI.DotNet.ApiSmoke -- assets/wave.vrma
```

This covers URL normalization, Bearer authorization, binary generation, fragmented SSE (including UTF-8), missing final/DONE, duplicate final, HTTP errors, cancellation, multipart recognition, and in-memory decoding.

An optional live test uses real inference (one generation and one recognition):

```bash
export MOTION_API_BASE_URL=https://your-engine.example
read -rsp 'Engine key: ' MOTION_API_KEY; echo; export MOTION_API_KEY
dotnet run --project tests/MotionAI.DotNet.ApiSmoke -- assets/wave.vrma --live
unset MOTION_API_KEY
```

For GUI verification: run the bundled demo, verify local playback, Check connection, Generate & play with SSE on/off, cancel during generation (the previous clip must remain), Recognize current VRMA, Save current VRMA and inspect `generated/`. Verify the frame loop remains responsive. Test wrong credentials and an unreachable endpoint, then retry. The real XR device and Engine connection are not tested in the authoring environment.

## v0.6.0 checks

Run `dotnet run --project tests/MotionAI.DotNet.PoseSmoke -- assets/wave.vrma` in addition to the existing two smoke projects. Follow [ADVANCED.md](ADVANCED.md) for live tests, including stale ACKs, behavior cancellation and capture cleanup. These new tests have not been run in the packaging environment.
