# Shared Core and pose recovery

MotionAI-DotNet is a pinned Git submodule at `external/MotionAI-DotNet`. Run `git submodule update --init --recursive` after changing revisions. All rendering and device handling remain in StereoKit or the demo. The shared assembly retains the `MotionAI.Core` namespace.

Open the Pose / behavior panel to view connection status, pose TX rate, ACK age, caption age and reconnect count. On transport failure or 6 s without advancing ACK, the session is recreated; interrupted autonomous playback is paused. Behavior resumes only after a fresh ACK and an idle player. Manual Behavior off cancels the intent; Disconnect stops retrying. A missing caption alone is a warning, not an automatic reconnect. See the shared repository docs/INTEGRATION.md for details.

The original three smoke programs remain available. Also run `dotnet run --project external/MotionAI-DotNet/tests/RecoverySmoke -- assets/wave.vrma`. Try normal generation, pose-conditioned generation, continuous motion and autonomous motion, then temporarily disconnect the network and reconnect. Verify fresh ACKs, new session ID and automatic behavior recovery. Test manual stop during a disconnect. No changes to the Engine protocol or Unity code. Linux audio/video is still experimental; Android builds are not part of v0.7.0.
