from __future__ import annotations

import os
import socket
import subprocess
import sys
import tempfile
import threading
import unittest
from pathlib import Path


HELPER = Path(__file__).resolve().parents[2] / "scripts" / "sudo-askpass.py"


class SudoAskPassHelperTests(unittest.TestCase):
    def test_returns_password_from_private_unix_socket(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            socket_path = str(Path(directory) / "askpass.sock")
            listener = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
            listener.bind(socket_path)
            listener.listen(1)
            received_prompt: list[bytes] = []

            def serve() -> None:
                connection, _ = listener.accept()
                with connection:
                    prompt = bytearray()
                    while True:
                        chunk = connection.recv(1024)
                        if not chunk:
                            break
                        prompt.extend(chunk)
                    received_prompt.append(bytes(prompt))
                    connection.sendall(b"unit-test-password\n")

            worker = threading.Thread(target=serve, daemon=True)
            worker.start()

            environment = os.environ.copy()
            environment["APK_RUNNER_SUDO_SOCKET"] = socket_path
            result = subprocess.run(
                [sys.executable, str(HELPER), "Password for test:"],
                check=False,
                capture_output=True,
                env=environment,
                timeout=10,
            )

            worker.join(timeout=5)
            listener.close()

            self.assertEqual(result.returncode, 0, result.stderr.decode(errors="replace"))
            self.assertEqual(result.stdout, b"unit-test-password\n")
            self.assertEqual(received_prompt, [b"Password for test:"])


if __name__ == "__main__":
    unittest.main()
