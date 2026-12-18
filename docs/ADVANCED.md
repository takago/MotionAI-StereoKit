# Advanced integration (v0.6.0)

Experimental, opt-in features. This is a development snapshot, not the completed v0.6.0 release. Preserve v0.2.1 for rollback. Engine and backend versions must support the documented endpoints. No server modifications are included. All rendering remains on the frame thread.

## Shared pose / behavior

1. Start the simulator normally and confirm Check connection and Generate & play still work.
2. In MotionAI StereoKit Demo enable **Pose / behavior panel**. Keep **Realtime recognition** enabled for captions/behavior, or disable before connecting for pose-only streaming.
3. **Connect pose session** opens `/v1/motions/poses/realtime` with Bearer authentication. Wait for a fresh Pose ACK. The SDK sends named 22 body joints at a target 20 Hz, synthesizing optional torso/toe joints if absent. Coordinates are in canonical VRM 1.0 space; accumulated playback travel is included, cosmetic yaw/scale/handle placement are not. Missing toe positions use an approximate rest offset. Recognition accuracy must be checked with multiple avatars.
4. In the Engine panel **Pose conditioned** includes either a fresh session ID for an idle avatar, or an explicit locally captured pose. Manual generation pauses playback when conditioning is selected. Voice captures explicit pose because recording can take seconds. No silent neutral fallback after an HTTP 409; retry after reconnect.
5. **Autonomous / apply policy** enables autonomous mode, stops looping and pauses manual playback. Try `Wave your right hand, then wait`. The Engine needs Motion LLM and recognition services enabled. **Standing recovery** uses the Engine's recovery mode. A fresh ACK and matching revision are required before accepting a motion. Old results are rejected; completed clips are acknowledged. Manual playback, generation or capture interrupts behavior. Prefetch is enabled if advertised by the Engine. **Behavior off** interrupts, **Disconnect pose session** closes the socket.
6. **Start continuous** generates repeated prompt clips and prepares at most one next clip using the prior clip endpoint; when idle it uses the current pose. Lead time is adjustable. It is independent of autonomous mode. **Stop continuous** cancels the queued/in-flight request. Gaps can occur when inference is slower than playback. The current SSE endpoint still waits for the full final VRMA; this is clip-level prefetch rather than per-chunk playback.

## Voice and live capture

Optional demo dependency on Linux:

```sh
sudo apt install ffmpeg
```

The API SDK itself does not require FFmpeg. **Voice / capture panel** is hidden by default. No recording starts until explicitly requested. Microphone input uses StereoKit directly on supported platforms. FFmpeg is required only for Linux V4L2 local camera input. Android and Windows can use Engine registered sources; their local camera capture is not implemented. Camera device defaults to `/dev/video0` on Linux.

- **Record voice & generate** reads StereoKit mono 48 kHz floats and converts to mono 16 kHz PCM in MotionAI-DotNet for the selected maximum duration, uploads WAV to `/v1/motions/voice`, and loads the generated VRMA. The optional simple RMS VAD (threshold 0.012, 20 ms frames, 1 s pre-roll, 600 ms trailing silence) is a heuristic, not a trained VAD; switch it off in noisy environments. Recording is polled on the frame thread and only PCM is sent to background HTTP processing. The app cancels recording on explicit stop/quit; verify suspend/resume on hardware. The Engine must have ASR/Motion LLM configured.
- **Start video capture** starts a recorded capture for up to 120 seconds. `browser-camera` uses FFmpeg V4L2 MJPEG and the Engine camera WebSocket with ready/ack flow control; another configured source name (e.g. `camera` for SRT) uses the Engine's registered input directly. This client does not provide an SRT encoder. The Engine must have video-to-vrma enabled. It polls latest joint poses and applies exponential interpolation; recording root translation is not used during live preview. Recorded VRMA can use the existing root motion option.
- **Stop capture / load VRMA** cancels local capture, requests server stop and downloads the recording. The Engine has a single capture slot; do not start while another client is recording. In case the client terminates before server stop completes, use Engine WebUI to stop the job; the 120 s maximum is a backstop. Capture camera and voice are never active simultaneously with generation/behavior in this demo.
- TLS verification is enabled by default for REST and WSS. Existing `skipTlsVerification` applies to both; use only on a controlled development network. The local microphone/camera contents are sent to the configured Engine only while an explicitly started operation is active.

## XR and VRM appearance

Enable **Grab avatar** to test the StereoKit model handle. Disable it to return to slider-based placement. This is virtual object placement, not physical navigation or collision avoidance. Test actual hand tracking on an OpenXR device; the simulator uses its emulated inputs. Startup prints detected VRM extensions. Rendering still uses standard glTF materials; MToon shading, spring simulation, morph expressions and full VRM material compatibility are not implemented. No change to StereoKit is required for this snapshot.

## Verification sequence

```sh
dotnet build
dotnet run --project tests/MotionAI.DotNet.Smoke -- assets/milo.vrm assets/wave.vrma
dotnet run --project tests/MotionAI.DotNet.ApiSmoke -- assets/wave.vrma
dotnet run --project tests/MotionAI.DotNet.PoseSmoke -- assets/wave.vrma
dotnet run --project samples/MotionAI.StereoKit.Demo -- --simulator
```

The added smoke checks cover payload shape, optional body joints, unit quaternions, HTTPS/WSS URL conversion, explicit generation and voice pose payloads. They do not test live WebSocket scheduling or actual motion quality. In the packaging environment only static source/fixture/archive inspection is possible; compile, run, Engine integration and hardware tests must be done on the target. Test with both Milo and a skinned avatar. Verify errors and cancellation, pause after motion, no stale motion after mode changes, ACK freshness and socket loss, mic silence, camera interruption and server cleanup. Do not release as stable until verified.
