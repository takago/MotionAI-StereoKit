# Development setup

Use the Microsoft .NET 10 SDK. On Linux, the Makefile defaults to the standard user-local SDK at `~/.dotnet`; it never silently falls back to the distro SDK. `make setup` uses Microsoft's official [install script](https://learn.microsoft.com/dotnet/core/install/linux-scripted-manual) only if a compatible SDK is missing. It does not install OS-native prerequisites, which may need to be installed using the OS package manager. No sudo is used for SDK installation. `DOTNET_ROOT` can explicitly select another SDK installation.

For ordinary shell commands, add these to your shell startup file once if needed (the Makefile already sets them for its own commands):

```sh
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"
```

`global.json` selects a stable .NET 10 SDK starting at 10.0.100 and permits later 10.0 feature bands/patches. It does not automatically install or upgrade the SDK. Workloads belong to SDK feature bands; install the Android workload for the selected SDK if changing bands. `make doctor` reports the selected SDK. The Makefile is a convenience for Linux/Bash users; standard `dotnet` commands remain usable on other platforms with a compatible SDK. See `make help` for commands.
