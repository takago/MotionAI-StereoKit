# Experimental Android / Quest target

The desktop sample and Android ARM64 app share `samples/MotionAI.StereoKit.Demo/DemoApp.cs`; the desktop solution deliberately excludes the Android project so that ordinary `dotnet build` needs no mobile workload. The APK bundles Milo and wave. Android extracts them into app-private storage; there is no desktop CLI on Android. Engine settings can be edited and saved in the XR Engine panel. Use a reachable HTTPS Engine URL (127.0.0.1 is the headset itself). The API key input uses password mode; the app encrypts the entire settings object with an Android Keystore AES-GCM key and stores it in private app storage, not in the APK. TLS verification defaults to enabled. Do not commit a private config. Android cleartext HTTP is disabled in the manifest.

## Import connection settings (no browser)

On the PC, create `engine.json` using `engine.example.json`. Use the actual reachable HTTPS endpoint and your API key. `skipTlsVerification` is supported but weakens security; normally keep it false. The Android manifest prohibits cleartext HTTP; imports and saves on Android require HTTPS.

```sh
adb push engine.json /sdcard/Download/engine.json
```

In MotionAI StereoKit Demo, disconnect any pose session and finish/cancel active requests or capture. Open **MotionAI Engine**, select **Import settings**, pick the JSON file in the Android system file picker, review the URL and TLS warning, then select **Apply imported settings**. Cancel/discard/invalid input leaves the existing saved settings unchanged. The import does not contact the server; use **Check connection** afterwards. The API key is never displayed in the import preview.

Some XR runtimes may not provide a working system picker or may stop the XR session when another activity is opened. In that case use the app-specific external directory (launch the app once first):

```sh
adb shell mkdir -p /sdcard/Android/data/jp.takagolab.motionstudio/files
adb push engine.json /sdcard/Android/data/jp.takagolab.motionstudio/files/engine.json
```

Select **Import ADB settings**, then review and apply. This path does not open another activity and does not require broad storage permissions. ADB access to that directory depends on device firmware. After successful import, remove any transferred plaintext copies:

```sh
adb shell rm -f /sdcard/Download/engine.json
adb shell rm -f /sdcard/Android/data/jp.takagolab.motionstudio/files/engine.json
```

The encrypted internal settings persist across APK updates with the same package ID/signing key; uninstall, clear-data or a lost Keystore key requires reimport. Legacy private plaintext settings are migrated after successful encrypted save. If decryption fails the app opens with default settings and a warning; it does not overwrite stored data until explicitly saved/imported. The external source is not automatically deleted. Do not distribute private settings or embed them in an APK. File picker, ADB path, key migration and XR lifecycle are not yet tested on hardware.

## Linux development setup

From the repository root, use `make setup-android` (installs .NET if needed and the Android workload). Defaults are `ANDROID_HOME=$HOME/Android/Sdk` and `JAVA_HOME=$HOME/Android/jdk`; override explicitly if needed. Install JDK and Android SDK tools separately. Use `make doctor-android`, and `make android-deps ACCEPT_ANDROID_LICENSES=yes` only after reviewing the licenses. Run `make apk` to build and check the signed APK. No environment script is required. Standard CLI equivalents follow.

Use the standard user-local Microsoft .NET 10 SDK. See [development setup](DEVELOPMENT.md). See https://github.com/StereoKit/StereoKit.Templates and https://learn.microsoft.com/dotnet/core/install/linux-scripted-manual. Example:

```sh
curl -fsSLo /tmp/dotnet-install.sh https://dot.net/v1/dotnet-install.sh
bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet"
export PATH="$HOME/.dotnet:$PATH"
export DOTNET_ROOT="$HOME/.dotnet"
dotnet workload install android
```

Install JDK 21 and Android SDK command-line tools (or Android Studio), then set `JAVA_HOME` and `ANDROID_HOME` to their actual directories. `dotnet build samples/MotionAI.StereoKit.Demo.Android/MotionAI.StereoKit.Demo.Android.csproj -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="$ANDROID_HOME" -p:JavaSdkDirectory="$JAVA_HOME" -p:AcceptAndroidSDKLicenses=True` installs required components; use only after reviewing SDK licenses. Then:

```sh
dotnet publish samples/MotionAI.StereoKit.Demo.Android/MotionAI.StereoKit.Demo.Android.csproj -c Release -p:AndroidSdkDirectory="$ANDROID_HOME" -p:JavaSdkDirectory="$JAVA_HOME"
find samples/MotionAI.StereoKit.Demo.Android/bin/Release -name '*Signed.apk'
adb devices
# adb install -r /actual/path/to/the-signed.apk
```

For sideloading, enable developer mode and USB debugging on the headset. Accept the USB debugging prompt. `adb logcat` and Android log tag `MotionAI` help diagnose launch failures. No release signing credentials are bundled; development/debug signing only. Try `adb install -r` first. If signatures differ, uninstall and reinstall; uninstall deletes saved settings, so retain your private engine.json for reimport. Request microphone permission at launch; denying it must still allow local playback. The mic is accessed only after an explicit record action. Test permission denial, recording, cancellation, suspension/resume, networking, headset exit, and persistent settings. Android device camera (including Quest passthrough RGB) is not implemented. An existing Engine-side SRT source can be selected instead. No camera permission is requested.

The v0.8.0 APK was built by the maintainer. This update, native audio path and Android runtime are unverified in the packaging environment. StereoKit 0.3.11 is retained to avoid changing the tested desktop renderer; native Android packaging and lifecycle must be confirmed on hardware before claiming Quest support. No MToon, spring bone, morph or Unity migration in this release.
