# Source layout

The solution contains three executable/application layers:

~~~text
src/
├── APKRunner.HostProbe/       # Read-only Linux host compatibility report
├── APKRunner.Runtime/         # Android LXC lifecycle and host preparation
└── APKRunner.Desktop/         # Ubuntu/WSLg APK picker and launcher UI
~~~

The desktop application is built with Avalonia for Linux. It selects one APK through the desktop file picker, reads the package identifier from AndroidManifest.xml (text or binary XML), streams the APK to Android Package Manager through LXC standard input, then invokes the existing launcher helper.

Keep UI code separate from host probing and runtime control so diagnostics and runtime operations remain testable without opening a desktop window.
