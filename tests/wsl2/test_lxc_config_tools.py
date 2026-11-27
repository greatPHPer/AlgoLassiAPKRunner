#!/usr/bin/env python3
"""Offline regression tests for the WSL2 LXC config tools.

Run from the repository root:
    python3 -m unittest discover -s tests/wsl2 -v
"""

from __future__ import annotations

import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
RENDERER = REPO_ROOT / "scripts" / "wsl2" / "render-lxc-config.py"
COMPARATOR = REPO_ROOT / "scripts" / "wsl2" / "compare-lxc-config.py"
TEMPLATE = REPO_ROOT / "config" / "lxc" / "apkrunner-android.conf.in"


class LxcConfigToolTests(unittest.TestCase):
    def run_renderer(self, output: Path, *extra: str) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            [
                sys.executable,
                str(RENDERER),
                "--container-name",
                "test-android",
                "--runtime-root",
                "/tmp/apkrunner-test-runtime",
                "--wslg-runtime-dir",
                "/mnt/wslg/runtime-dir",
                "--output",
                str(output),
                *extra,
            ],
            cwd=REPO_ROOT,
            text=True,
            capture_output=True,
            check=False,
        )

    def run_comparator(
        self, expected: Path, actual: Path
    ) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            [sys.executable, str(COMPARATOR), str(expected), str(actual)],
            cwd=REPO_ROOT,
            text=True,
            capture_output=True,
            check=False,
        )

    def test_renderer_preview_does_not_write_file(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "preview.conf"
            result = self.run_renderer(output)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn("Preview only", result.stdout)
            self.assertIn("lxc.uts.name = test-android", result.stdout)
            self.assertFalse(output.exists())

    def test_renderer_write_creates_config(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "new" / "config"
            result = self.run_renderer(output, "--write")
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertTrue(output.is_file())
            text = output.read_text(encoding="utf-8")
            self.assertIn("lxc.rootfs.path = dir:/tmp/apkrunner-test-runtime/rootfs", text)
            self.assertIn("lxc.uts.name = test-android", text)
            self.assertIn(
                "lxc.mount.entry = /mnt/wslg/runtime-dir run/user/1000 none bind,create=dir 0 0",
                text,
            )

    def test_renderer_never_overwrites_different_existing_config(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "config"
            original = "lxc.uts.name = keep-me\n"
            output.write_text(original, encoding="utf-8")
            result = self.run_renderer(output, "--write")
            self.assertEqual(result.returncode, 3)
            self.assertIn("refusing", result.stderr.lower())
            self.assertEqual(output.read_text(encoding="utf-8"), original)

    def test_renderer_is_idempotent_when_config_already_matches(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "config"
            first = self.run_renderer(output, "--write")
            self.assertEqual(first.returncode, 0, first.stderr)
            second = self.run_renderer(output, "--write")
            self.assertEqual(second.returncode, 0, second.stderr)
            self.assertIn("already matches", second.stdout)

    def test_renderer_rejects_container_name_with_invalid_characters(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "config"
            result = subprocess.run(
                [
                    sys.executable,
                    str(RENDERER),
                    "--container-name",
                    "bad/name",
                    "--runtime-root",
                    "/tmp/runtime",
                    "--wslg-runtime-dir",
                    "/mnt/wslg/runtime-dir",
                    "--output",
                    str(output),
                ],
                cwd=REPO_ROOT,
                text=True,
                capture_output=True,
                check=False,
            )
            self.assertEqual(result.returncode, 2)
            self.assertIn("container name", result.stderr.lower())
            self.assertFalse(output.exists())

    def test_comparator_ignores_comments_and_blank_lines(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            expected = Path(directory) / "expected.conf"
            actual = Path(directory) / "actual.conf"
            expected.write_text(
                "# comment\nlxc.uts.name = android\n\nlxc.net.0.type = none\n",
                encoding="utf-8",
            )
            actual.write_text(
                "lxc.uts.name=android\n# other comment\nlxc.net.0.type=none\n",
                encoding="utf-8",
            )
            result = self.run_comparator(expected, actual)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn("directives match", result.stdout)

    def test_comparator_preserves_order_and_duplicate_directives(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            expected = Path(directory) / "expected.conf"
            actual = Path(directory) / "actual.conf"
            expected.write_text(
                "lxc.cap.keep = sys_admin\nlxc.cap.keep = net_admin\n",
                encoding="utf-8",
            )
            actual.write_text(
                "lxc.cap.keep = net_admin\nlxc.cap.keep = sys_admin\n",
                encoding="utf-8",
            )
            result = self.run_comparator(expected, actual)
            self.assertEqual(result.returncode, 1)
            self.assertIn("directives differ", result.stderr)

    def test_comparator_rejects_malformed_directive(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            expected = Path(directory) / "expected.conf"
            actual = Path(directory) / "actual.conf"
            expected.write_text("not-an-lxc-directive\n", encoding="utf-8")
            actual.write_text("lxc.uts.name = android\n", encoding="utf-8")
            result = self.run_comparator(expected, actual)
            self.assertEqual(result.returncode, 2)
            self.assertIn("expected an LXC", result.stderr)


if __name__ == "__main__":
    unittest.main()
