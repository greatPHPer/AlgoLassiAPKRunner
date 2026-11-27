# PR #92 HWC resize integration (experimental)

**Status: runtime integration tested on one Windows 11 + WSL2 + WSLg development machine on 2026-11-27. This is not a portable release, and the HWC build is not yet reproduced by repository CI.**

## Tested implementation

- Waydroid HWC source commit: `756680fd9bf0f2a582e7e0b91aaff4faf6f74f2b` (PR #92 resize hotplug rate limiter).
- Candidate HWC SHA-256: `5875065ffb2a10f6f6f7f415f14d1ccb3e38121a5e0ade971ccc994fb5b58c42`.
- Candidate vendor image SHA-256 at the end of filesystem verification: `873b85c36823c15e65774f5cc1cc7dcbb96abc74be8769ab19d8501141ba535b`.
- Android property: `persist.waydroid.resize_interval_ms`.
- The user tested F-Droid window resizing and maximize/restore successfully with the property set to `500` ms on WSLg.

The HWC candidate was checked inside the vendor ext4 image, its SHA-256 matched the built output, Android booted with that vendor image, and the HWC library was observed mapped in Android's process maps. These checks establish that the tested candidate loaded on this development machine; they are not a substitute for clean-machine validation.

## Local runtime configuration

Use a local, ignored `.env` file at the repository root:

~~~bash
cp .env.example .env
~~~

For a locally staged PR #92 vendor image, set:

~~~bash
APK_RUNNER_VENDOR_IMAGE=/absolute/path/to/vendor-pr92.img
APK_RUNNER_DESKTOP_MODE=app-only
APK_RUNNER_RESIZE_INTERVAL_MS=500
~~~

The value must be from 0 through 60000 milliseconds. A value of 0 disables the HWC timer. The default when the variable is omitted is to leave the image's own HWC default unchanged.

`scripts/wsl2/start-runtime.sh` loads `.env`, validates that the mounted HWC binary contains the resize property, then starts Android. If the persistent property differs from the requested value, the launcher sets it, waits briefly for Android init to persist it under `/data`, and performs one controlled stop/start so HWC reads the property during initialization. Subsequent starts do not restart if the stored value already matches.

The `.env` file is a trusted shell-compatible configuration file. Do not commit it; it can contain absolute machine-specific paths.

## Build and redistribution status

The source and binary used for this test were built in an isolated staging workspace outside the repository. The exact source-revision manifest, dependency archives, compiler setup and build scripts have not yet been integrated into the repository's reproducible build pipeline. The candidate vendor image is not committed or distributed.

Before calling the HWC integration reproducible or shipping the image, the project still needs:

1. A checked-in, reviewed builder that fetches all dependencies at pinned revisions and verifies source archive hashes.
2. A clean build in CI or a documented reproducible local build.
3. A documented image patch/assembly step that preserves vendor filesystem metadata and SELinux labels.
4. Android image provenance and license/redistribution review.
5. A clean WSL distribution and second-machine installation test.

The resize improvement is specifically about rate-limiting display hotplug notifications. It does not provide independently resizable Android app displays in multi-window mode.
