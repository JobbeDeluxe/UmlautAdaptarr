import base64
import socket
import sys
import time


PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 5006
AUTH = b"Proxy-Authorization: Basic " + base64.b64encode(b"fixture:smoke") + b"\r\n"


def connect():
    return socket.create_connection(("127.0.0.1", PORT), timeout=3)


def response_status(*chunks):
    with connect() as connection:
        for index, chunk in enumerate(chunks):
            if index:
                time.sleep(0.08)
            connection.sendall(chunk)
        with connection.makefile("rb") as response:
            return int(response.readline().split()[1])


with connect() as probe:
    probe.shutdown(socket.SHUT_WR)
    assert probe.recv(1) == b"", "A connection without a request should close quietly."

assert response_status(b"GE", b"T http://smoke.invalid/ HTTP/1.1\r\nHost: smoke.invalid\r\n\r\n") == 407
assert response_status(b"GET\r\n", AUTH, b"\r\n") == 400
assert response_status(b"CONNECT localhost HTTP/1.1\r\n", AUTH, b"\r\n") == 400
assert response_status(b"GET http://smoke.invalid/ HTTP/1.1\r\nProxy-Authorization: Basic !\r\n\r\n") == 407
assert response_status(b"GET http://smoke.invalid/ HTTP/1.1\r\n", AUTH, b"\r\n") == 404

with socket.socket() as upstream:
    upstream.bind(("127.0.0.1", 0))
    upstream.listen()
    upstream.settimeout(3)
    target_port = upstream.getsockname()[1]
    with connect() as client:
        client.sendall(f"CONNECT 127.0.0.1:{target_port} HTTP/1.1\r\n".encode() + AUTH + b"\r\nhello")
        with upstream.accept()[0] as tunnel:
            tunnel.settimeout(3)
            with client.makefile("rb") as response:
                assert response.readline().split()[1] == b"200"
            with tunnel.makefile("rb") as data:
                assert data.read(5) == b"hello", "Data already received after the headers should reach the tunnel."

print("Passed proxy checks for an empty connection, split headers, authentication, and a valid request.")
