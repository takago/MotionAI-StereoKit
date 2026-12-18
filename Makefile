include mk/dotnet.mk
CORE := external/MotionAI-DotNet
ANDROID_HOME ?= $(HOME)/Android/Sdk
JAVA_HOME ?= $(HOME)/Android/jdk
APK_PROJECT := samples/MotionAI.StereoKit.Demo.Android/MotionAI.StereoKit.Demo.Android.csproj
APK := samples/MotionAI.StereoKit.Demo.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takagolab.motionstudio-Signed.apk
VRM ?=
VRMA ?=
export ANDROID_HOME JAVA_HOME VRM VRMA
.PHONY: build deps-check run xr test clean apk setup-android android-deps android-check doctor-android help
build: sdk-check deps-check
	"$(DOTNET)" build -c "$(CONFIGURATION)"
deps-check:
	@test -f "$(CORE)/src/MotionAI.DotNet/MotionAI.DotNet.csproj" || { echo 'Run git submodule update --init --recursive' >&2; exit 1; }
run xr: sdk-check deps-check
	args=(); if [[ -n "$$VRM" || -n "$$VRMA" ]]; then args+=("$${VRM:-assets/milo.vrm}" "$${VRMA:-assets/wave.vrma}"); fi; \
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project samples/MotionAI.StereoKit.Demo -- "$${args[@]}" --$(if $(filter xr,$@),xr,simulator)
test: build
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project tests/MotionAI.DotNet.Smoke -- assets/milo.vrm assets/wave.vrma
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project tests/MotionAI.DotNet.ApiSmoke -- assets/wave.vrma
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project tests/MotionAI.DotNet.PoseSmoke -- assets/wave.vrma
	$(MAKE) -C "$(CORE)" test VRMA="$(CURDIR)/assets/wave.vrma"
clean: sdk-check deps-check
	"$(DOTNET)" clean -c "$(CONFIGURATION)"
setup-android: setup
	"$(DOTNET)" workload install android
	@echo 'Set up JDK and Android SDK (see docs/ANDROID.md), then run make doctor-android.'
android-check: sdk-check deps-check
	@test -d "$$ANDROID_HOME" && test -x "$$JAVA_HOME/bin/java" || { echo 'Set ANDROID_HOME and JAVA_HOME (see docs/ANDROID.md).' >&2; exit 1; }
android-deps: android-check
	@test "$(ACCEPT_ANDROID_LICENSES)" = yes || { echo 'Review Android SDK licenses, then make android-deps ACCEPT_ANDROID_LICENSES=yes' >&2; exit 1; }
	"$(DOTNET)" build "$(APK_PROJECT)" -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME" -p:AcceptAndroidSDKLicenses=True
apk: android-check
	"$(DOTNET)" publish "$(APK_PROJECT)" -c Release -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME"
	python3 scripts/check-apk.py "$(APK)"
doctor-android: doctor
	@printf 'ANDROID_HOME=%s\nJAVA_HOME=%s\n' "$$ANDROID_HOME" "$$JAVA_HOME"
	"$(DOTNET)" workload list
	"$$JAVA_HOME/bin/java" -version
	@test -d "$$ANDROID_HOME"
help:
	@printf '%s\n' 'make setup      Install user-local .NET 10 if needed' 'make            Build desktop' 'make run        Launch simulator (VRM=... VRMA=... optional)' 'make xr         Launch OpenXR' 'make test       Run all six smoke checks' 'make setup-android   Install Android workload' 'make android-deps ACCEPT_ANDROID_LICENSES=yes   Install SDK components after license review' 'make apk        Build signed Android ARM64 APK' 'make clean      Clean desktop build' 'make doctor     Diagnose .NET' 'make doctor-android  Diagnose mobile setup' 'make help'
