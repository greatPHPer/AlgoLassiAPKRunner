#!/usr/bin/env python3
"""Compare LXC configuration directives while ignoring comments and blank lines."""

from __future__ import annotations

import argparse
import difflib
import sys
from pathlib import Path


def normalized_directives(path: Path) -> list[str]:
    try:
        lines = path.read_text(encoding="utf-8").splitlines()
    except OSError as error:
        raise ValueError(f"Cannot read {path}: {error}") from error

    directives: list[str] = []
    for line_number, raw_line in enumerate(lines, start=1):
        line = raw_line.strip()
        if not line or line.startswith("#"):
            continue
        if "=" not in line:
            raise ValueError(
                f"{path}:{line_number}: expected an LXC key=value directive: {raw_line!r}"
            )
        key, value = line.split("=", 1)
        key = key.strip()
        value = value.strip()
        if not key or not value:
            raise ValueError(
                f"{path}:{line_number}: empty LXC key or value: {raw_line!r}"
            )
        directives.append(f"{key} = {value}")

    return directives


def main() -> int:
    parser = argparse.ArgumentParser(
        description=(
            "Compare LXC directives in order. Comments and blank lines are ignored; "
            "duplicate directives and ordering are preserved."
        )
    )
    parser.add_argument("expected", type=Path, help="Rendered/template LXC config")
    parser.add_argument("actual", type=Path, help="Existing LXC config")
    args = parser.parse_args()

    try:
        expected = normalized_directives(args.expected)
        actual = normalized_directives(args.actual)
    except ValueError as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 2

    if expected == actual:
        print("PASS: LXC directives match exactly (comments and blank lines ignored).")
        print(f"Compared {len(expected)} directives in their original order.")
        return 0

    print("FAIL: LXC directives differ.", file=sys.stderr)
    diff = difflib.unified_diff(
        expected,
        actual,
        fromfile=str(args.expected),
        tofile=str(args.actual),
        lineterm="",
    )
    for line in diff:
        print(line, file=sys.stderr)
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
