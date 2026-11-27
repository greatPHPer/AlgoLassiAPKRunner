#!/usr/bin/env python3
"""Render the reviewed WSL2 Android LXC config without overwriting user state."""

from __future__ import annotations

import argparse
import os
import re
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_TEMPLATE = REPO_ROOT / "config" / "lxc" / "apkrunner-android.conf.in"
TOKENS = {
    "@APK_RUNNER_ROOTFS@",
    "@APK_RUNNER_CONTAINER_NAME@",
    "@APK_RUNNER_WSLG_RUNTIME_DIR@",
}


def absolute_path(value: str, label: str) -> str:
    path = Path(value).expanduser()
    if not path.is_absolute():
        raise ValueError(f"{label} must be an absolute path: {value}")
    # LXC mount-entry fields are whitespace-delimited. Avoid silently emitting
    # a config that would be parsed differently from the intended path.
    normalized = str(path.resolve(strict=False))
    if any(character.isspace() for character in normalized) or "," in normalized:
        raise ValueError(
            f"{label} cannot contain whitespace or commas in this initial template: {normalized}"
        )
    return normalized


def parse_args() -> argparse.Namespace:
    home = os.environ.get("HOME", "/home/apkrunner")
    container = os.environ.get("APK_RUNNER_LXC_NAME", "apkrunner-android")
    runtime_root = os.environ.get(
        "APK_RUNNER_RUNTIME_ROOT", str(Path(home) / "apkrunner-runtime")
    )
    wslg_dir = os.environ.get("APK_RUNNER_WSLG_RUNTIME_DIR", "/mnt/wslg/runtime-dir")
    default_output = os.environ.get(
        "APK_RUNNER_LXC_CONFIG", f"/var/lib/lxc/{container}/config"
    )

    parser = argparse.ArgumentParser(
        description=(
            "Preview or write the WSL2 Android LXC config. Existing config files "
            "are never overwritten."
        )
    )
    parser.add_argument("--container-name", default=container)
    parser.add_argument("--runtime-root", default=runtime_root)
    parser.add_argument("--wslg-runtime-dir", default=wslg_dir)
    parser.add_argument("--template", type=Path, default=DEFAULT_TEMPLATE)
    parser.add_argument("--output", default=default_output)
    parser.add_argument(
        "--write",
        action="store_true",
        help="Create the config only when the destination does not already exist.",
    )
    return parser.parse_args()


def render(args: argparse.Namespace) -> tuple[Path, str]:
    if not re.fullmatch(r"[A-Za-z0-9_.-]+", args.container_name):
        raise ValueError(
            "Container name may contain only letters, numbers, dot, underscore, and hyphen."
        )

    runtime_root = absolute_path(args.runtime_root, "Runtime root")
    wslg_dir = absolute_path(args.wslg_runtime_dir, "WSLg runtime directory")
    output = Path(absolute_path(args.output, "Output config path"))
    rootfs = absolute_path(str(Path(runtime_root) / "rootfs"), "Rootfs path")

    if not args.template.is_file():
        raise FileNotFoundError(f"LXC config template not found: {args.template}")

    template_text = args.template.read_text(encoding="utf-8")
    rendered = template_text
    rendered = rendered.replace("@APK_RUNNER_ROOTFS@", rootfs)
    rendered = rendered.replace("@APK_RUNNER_CONTAINER_NAME@", args.container_name)
    rendered = rendered.replace("@APK_RUNNER_WSLG_RUNTIME_DIR@", wslg_dir)

    unresolved = sorted(token for token in TOKENS if token in rendered)
    if unresolved:
        raise ValueError(f"Unresolved template placeholders: {', '.join(unresolved)}")
    if not rendered.endswith("\n"):
        rendered += "\n"

    return output, rendered


def main() -> int:
    args = parse_args()
    try:
        output, rendered = render(args)
    except (OSError, ValueError) as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 2

    if output.exists():
        try:
            existing = output.read_text(encoding="utf-8")
        except OSError as error:
            print(f"ERROR: Cannot read existing config {output}: {error}", file=sys.stderr)
            return 2

        if existing == rendered:
            print(f"Config already matches the template: {output}")
            return 0

        print(
            f"ERROR: Config already exists and differs from the rendered template: {output}",
            file=sys.stderr,
        )
        print("No file was changed. Back up and review the existing config manually.", file=sys.stderr)
        return 3

    if not args.write:
        print(f"Preview only. Target config: {output}")
        print("No files were written. Review this output before using --write.\n")
        sys.stdout.write(rendered)
        return 0

    if hasattr(os, "geteuid") and os.geteuid() != 0:
        print(
            "ERROR: --write requires root. Re-run with sudo and pass --runtime-root explicitly.",
            file=sys.stderr,
        )
        return 4

    try:
        output.parent.mkdir(parents=True, exist_ok=True)
        descriptor = os.open(
            output,
            os.O_WRONLY | os.O_CREAT | os.O_EXCL,
            0o644,
        )
        with os.fdopen(descriptor, "w", encoding="utf-8", newline="\n") as stream:
            stream.write(rendered)
    except FileExistsError:
        print(f"ERROR: Config appeared during generation; refusing to overwrite: {output}", file=sys.stderr)
        return 3
    except OSError as error:
        print(f"ERROR: Could not create LXC config {output}: {error}", file=sys.stderr)
        return 2

    print(f"Created LXC config: {output}")
    print("Existing config files are never overwritten by this tool.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
