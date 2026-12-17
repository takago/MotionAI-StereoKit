# Test checklist

1. Build the solution. Run Core smoke with the Engine `milo.vrm`, `wave.vrma`, and Unity `Samples~/QuickStart/test-wave.vrma`. It checks parsing, quaternion normalization, mathematical retarget round trip, pause, loop and stop; it does not exercise native skinning.
2. Launch the simulator with Milo and wave. Verify direction and right arm motion. Milo uses rigid mesh parts, so also repeat on a genuinely skinned VRM with permission to use it. Verify shoulders, elbow, hips, and legs.
3. Try Pause/Resume, Stop, Loop, Seek, Speed, Scale, Distance and Yaw. Verify there is no jump in accumulated travel at loop wrap with a walking clip. Capture pose and inspect console count.
4. Test a second avatar, then `--xr` with OpenXR runtime and hardware. A fallback simulator does not prove headset support.

## Status

Original archives were inspected; Engine supplies Milo and wave, Unity 0.4.6 supplies test-wave. C# compiler and StereoKit native runtime were not available in the authoring container. Target build and render not yet verified. Report console errors verbatim.
