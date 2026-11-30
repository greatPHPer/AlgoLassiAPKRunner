import os
import pathlib
import subprocess
import tempfile
import unittest


REPOSITORY_ROOT = pathlib.Path(__file__).resolve().parents[2]
LINUX_SCRIPTS = REPOSITORY_ROOT / "scripts" / "linux"


class WaydroidHelperTests(unittest.TestCase):
    def setUp(self):
        self.temporary_directory = tempfile.TemporaryDirectory(prefix="apkrunner-native-linux-")
        self.addCleanup(self.temporary_directory.cleanup)
        self.root = pathlib.Path(self.temporary_directory.name)
        self.bin_directory = self.root / "bin"
        self.bin_directory.mkdir()
        self.call_log = self.root / "waydroid-calls.txt"
        self.fake_waydroid = self.bin_directory / "waydroid"
        self.fake_waydroid.write_text(
            """#!/usr/bin/env python3
import os
import sys
args = sys.argv[1:]
with open(os.environ["WAYDROID_CALL_LOG"], "a", encoding="utf-8") as output:
    output.write(" ".join(args) + "\\n")
if args == ["status"]:
    print("Session: RUNNING")
    print("Container: RUNNING")
elif args[:2] == ["prop", "get"]:
    print("true")
elif args[:2] == ["app", "install"]:
    print("Successfully installed")
elif args[:2] == ["app", "launch"]:
    print("Launch request accepted")
else:
    raise SystemExit(64)
""",
            encoding="utf-8",
        )
        self.fake_waydroid.chmod(0o755)
        self.environment = os.environ.copy()
        self.environment["PATH"] = f"{self.bin_directory}{os.pathsep}{self.environment.get('PATH', '')}"
        self.environment["WAYDROID_CALL_LOG"] = str(self.call_log)
        self.apk_path = self.root / "sample.apk"
        self.apk_path.write_bytes(b"not-a-real-apk-for-cli-routing-test")

    def run_helper(self, name, *arguments):
        return subprocess.run(
            ["bash", str(LINUX_SCRIPTS / name), *map(str, arguments)],
            cwd=REPOSITORY_ROOT,
            env=self.environment,
            text=True,
            capture_output=True,
            check=False,
        )

    def test_install_helper_delegates_to_waydroid_without_copying_apk(self):
        result = self.run_helper("install-apk.sh", self.apk_path)
        self.assertEqual(0, result.returncode, result.stderr)
        calls = self.call_log.read_text(encoding="utf-8").splitlines()
        self.assertIn("status", calls)
        self.assertIn("prop get persist.waydroid.multi_windows", calls)
        self.assertIn(f"app install {self.apk_path}", calls)

    def test_launch_helper_delegates_to_waydroid(self):
        result = self.run_helper("launch-apk.sh", "org.algolassi.sample")
        self.assertEqual(0, result.returncode, result.stderr)
        calls = self.call_log.read_text(encoding="utf-8").splitlines()
        self.assertIn("app launch org.algolassi.sample", calls)

    def test_launch_helper_rejects_invalid_package_name(self):
        result = self.run_helper("launch-apk.sh", "not a package")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("Usage:", result.stderr)


if __name__ == "__main__":
    unittest.main()
