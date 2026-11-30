#!/usr/bin/env python3
"""Return one in-memory sudo password response from APK Runner's local socket."""

import os
import socket
import sys


def main() -> int:
    socket_path = os.environ.get("APK_RUNNER_SUDO_SOCKET")
    if not socket_path:
        return 1

    prompt = sys.argv[1] if len(sys.argv) > 1 else ""
    try:
        with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as connection:
            connection.settimeout(20)
            connection.connect(socket_path)
            connection.sendall(prompt[:1024].encode("utf-8", errors="replace"))
            connection.shutdown(socket.SHUT_WR)

            response = bytearray()
            while True:
                chunk = connection.recv(4096)
                if not chunk:
                    break
                response.extend(chunk)

            sys.stdout.buffer.write(response)
            sys.stdout.buffer.flush()
            response.clear()
        return 0
    except OSError:
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
