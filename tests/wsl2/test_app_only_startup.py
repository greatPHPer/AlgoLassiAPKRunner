from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]
SESSION = (ROOT / "scripts/wsl2/start-apk-runner-session.sh").read_text()
START = (ROOT / "scripts/wsl2/start-runtime.sh").read_text()


class AppOnlyStartupTests(unittest.TestCase):
    def test_first_start_uses_quiet_bootstrap(self) -> None:
        self.assertIn(
            'APK_RUNNER_DESKTOP_MODE=bootstrap-app-only bash "$SCRIPT_DIR/start-runtime.sh"',
            SESSION,
        )

    def test_quiet_bootstrap_never_requests_the_waydroid_desktop(self) -> None:
        bootstrap = START.split('if [[ "$DESKTOP_MODE" == "bootstrap-app-only" ]]; then', 1)[1]
        bootstrap = bootstrap.split('if [[ "$DESKTOP_MODE" == "full-ui" ]]; then', 1)[0]
        self.assertNotIn("setprop waydroid.active_apps Waydroid", bootstrap)
        self.assertIn("exit 0", bootstrap)

    def test_stale_full_desktop_request_is_cleared_before_restart(self) -> None:
        self.assertIn('if [[ "$ACTIVE_APPS" == "Waydroid" ]]; then', SESSION)
        self.assertIn('/system/bin/setprop waydroid.active_apps ""', SESSION)
        self.assertIn(
            'APK_RUNNER_DESKTOP_MODE=app-only bash "$SCRIPT_DIR/start-runtime.sh"',
            SESSION,
        )

    def test_full_ui_remains_available_for_manual_diagnostics(self) -> None:
        self.assertIn('DESKTOP_MODE="${APK_RUNNER_DESKTOP_MODE:-full-ui}"', START)
        self.assertIn('if [[ "$DESKTOP_MODE" == "full-ui" ]]; then', START)


if __name__ == "__main__":
    unittest.main()
