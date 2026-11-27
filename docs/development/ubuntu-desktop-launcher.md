# Ubuntu desktop APK Runner (experimental)

**Status:** first desktop UI implementation. It is not yet a portable release and has not been validated on a clean WSL2 installation.

## Intended workflow

1. Windows starts the app inside the configured Ubuntu WSL2 distribution.
2. Ubuntu/WSLg displays the AlgoLassi APK Runner desktop control panel.
3. The user selects one ordinary APK file using the desktop file picker.
4. APK Runner reads the package identifier from the APK manifest.
5. APK Runner streams the APK bytes to Android Package Manager through LXC standard input.
6. APK Runner resolves the package launcher activity and asks Android to open it as a separate Waydroid/WSLg application window.

The GUI is an Ubuntu desktop application. The APK is installed and executed by the Android userspace running inside the LXC container; Ubuntu does not execute APK files itself.

## Run from Ubuntu WSL

From the repository root:

~~~bash
bash scripts/wsl2/run-apk-runner.sh
~~~

The launcher sources the trusted local .env file when present, requests sudo authentication in the terminal, then starts the Avalonia desktop application. Keep the terminal open while using the GUI. This is intentional: the current LXC scripts use sudo, and the APK installation command must not let sudo consume the APK byte stream while asking for a password.

The Windows PowerShell convenience entry point is:

~~~powershell
.\scripts\windows\Start-APKRunner.ps1
~~~

The default settings target the development checkout at /mnt/d/AlgoLassiAPKRunner/AlgoLassiAPKRunner and WSL distribution Ubuntu-D. Override these parameters for another distribution or checkout:

~~~powershell
.\scripts\windows\Start-APKRunner.ps1 -Distribution Ubuntu-D -WslRepositoryPath /mnt/d/AlgoLassiAPKRunner/AlgoLassiAPKRunner
~~~

## Runtime session

The first GUI start may start the current full Android session, enable Waydroid multi-window mode, restart Android, then leave the Android runtime running in app-only mode. Persistent Android /data is retained. Later launches reuse the app-only property when the existing session is already ready.

The Start Android button performs this preparation explicitly. Stop Android uses the existing graceful stop operation and keeps runtime mounts and Android data intact.

## APK installation

scripts/wsl2/install-apk.sh accepts one ordinary .apk file. It verifies Android is boot-complete and app-only multi-window mode is enabled, then streams the APK to Android:

~~~text
/system/bin/pm install -r -S <byte-count> -
~~~

Android Package Manager supports a dash argument to read APK data from standard input and requires -S with the byte count. The APK is not copied into the container rootfs or retained by APK Runner after installation. Split APK sets (.apks), app bundles (.aab), and multi-APK install sessions are not supported in this first UI pass.

The app reads the manifest package identifier before installation, installs the APK, then calls the existing launch helper to resolve and open the package MAIN/LAUNCHER activity.

## Requirements and limitations

- Windows 11 + WSL2 + WSLg with the project's custom kernel and Ubuntu runtime configuration.
- Ubuntu WSL distribution with .NET 10 SDK, Avalonia desktop dependencies, LXC 6.0.6 and the existing Android system/vendor images.
- A working sudo authentication ticket. Start from the supplied shell/PowerShell wrapper so the terminal can ask for authorization before the GUI opens.
- The Android runtime image must already be provisioned; the desktop UI does not download or redistribute Android images.
- This first UI pass is Linux/WSLg-focused and does not claim to be a native Windows GUI.
- X11 is used through WSLg/Xwayland where available. File chooser behavior must be confirmed on the target Ubuntu WSLg image.
- The existing WSLg restore/redraw artifact remains a known display issue.
- No support is claimed for ARM-only APKs, Google Play services, DRM-dependent applications, or universal APK compatibility.

## Build and test

~~~bash
dotnet restore AlgoLassiAPKRunner.sln
dotnet build AlgoLassiAPKRunner.sln -c Release
dotnet test AlgoLassiAPKRunner.sln -c Release
python3 -m unittest discover -s tests/wsl2 -v
~~~
