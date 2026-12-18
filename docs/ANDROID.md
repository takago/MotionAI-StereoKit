# Experimental Android / Quest target

The desktop sample and Android ARM64 app share `samples/MotionStudio/StudioApp.cs`; the desktop solution deliberately excludes the Android project so that ordinary `dotnet build` needs no mobile workload. The APK bundles Milo and wave. Android extracts them into app-private storage; there is no desktop CLI or Android file chooser yet. Engine settings can be edited and saved in the XR Engine panel. Use a reachable HTTPS Engine URL (127.0.0.1 is the headset itself). The API key input uses password mode; the app stores the settings privately, not in the APK. TLS verification defaults to enabled. Do not commit a private config. Android cleartext HTTP is disabled in the manifest.

## Linux development setup

Use Microsoft's .NET 10 SDK separately from the distro SDK if the latter cannot install Android workloads. See https://github.com/StereoKit/StereoKit.Templates and https://learn.microsoft.com/dotnet/core/install/linux-scripted-manual. Example:

```sh
curl -fsSLo /tmp/dotnet-install.sh https://dot.net/v1/dotnet-install.sh
bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet-motionai"
export PATH="$HOME/.dotnet-motionai:$PATH"
export DOTNET_ROOT="$HOME/.dotnet-motionai"
dotnet workload install android
```

Install JDK 21 and Android SDK command-line tools (or Android Studio), then set `JAVA_HOME` and `ANDROID_HOME` to their actual directories. `dotnet build samples/MotionStudio.Android/MotionStudio.Android.csproj -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="$ANDROID_HOME" -p:JavaSdkDirectory="$JAVA_HOME" -p:AcceptAndroidSDKLicenses=True` installs required components; use only after reviewing SDK licenses. Then:

```sh
dotnet publish samples/MotionStudio.Android/MotionStudio.Android.csproj -c Release -p:AndroidSdkDirectory="$ANDROID_HOME" -p:JavaSdkDirectory="$JAVA_HOME"
find samples/MotionStudio.Android/bin/Release -name '*Signed.apk'
adb devices
# adb install -r /actual/path/to/the-signed.apk
```

For sideloading, enable developer mode and USB debugging on the headset. Accept the USB debugging prompt. `adb logcat` and Android log tag `MotionAI` help diagnose launch failures. No release signing credentials are bundled; development/debug signing only. Request microphone permission at launch; denying it must still allow local playback. The mic is accessed only after an explicit record action. Test permission denial, recording, cancellation, suspension/resume, networking, headset exit, and persistent settings. Android device camera (including Quest passthrough RGB) is not implemented. An existing Engine-side SRT source can be selected instead. No camera permission is requested.

The Android project and native audio path are unverified in the packaging environment. StereoKit 0.3.11 is retained to avoid changing the tested desktop renderer; native Android packaging and lifecycle must be confirmed on hardware before claiming Quest support. No MToon, spring bone, morph or Unity migration in this release.
