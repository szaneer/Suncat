"""@file
@brief Check the actual managed TLS client against two ephemeral localhost servers with different certificates.
"""
from pathlib import Path
import socket
import ssl
import subprocess
import sys
import tempfile
import threading


def serve_once(server, context):
    """@brief Complete exactly one local handshake without transmitting an application payload."""
    try:
        with server.accept()[0] as connection:
            connection.settimeout(7)
            with context.wrap_socket(connection, server_side=True) as secure:
                secure.recv(1)
    except (ssl.SSLError, ConnectionResetError):
        pass


def check(launcher):
    """@brief A trusted self-signed certificate should pass, and another self-signed leaf must fail."""
    with tempfile.TemporaryDirectory() as temporary:
        folder = Path(temporary)
        for name in ['expected', 'different']:
            key = folder / (name + '.key')
            cert = folder / (name + '.pem')
            subprocess.run(['openssl', 'req', '-newkey', 'rsa:2048', '-nodes', '-x509', '-days', '1',
                            '-keyout', str(key), '-out', str(cert), '-subj', '/CN=Sunshine'],
                           stderr=subprocess.DEVNULL, check=True)
            context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
            context.load_cert_chain(cert, key)
            with socket.socket() as server:
                server.bind(('127.0.0.1', 0))
                server.settimeout(12)
                server.listen(1)
                worker = threading.Thread(target=serve_once, args=(server, context), daemon=True)
                worker.start()
                result = subprocess.run(['mono', launcher, '--tls', str(folder / 'expected.pem'), str(server.getsockname()[1])],
                                        capture_output=True, timeout=15, text=True)
                worker.join(10)
                if worker.is_alive() or (name == 'expected') != (result.returncode == 0):
                    raise AssertionError(f'Wrong outcome for {name} certificate: {result.stderr[:350]}')
                print('TLS handshake:', name, 'accepted' if result.returncode == 0 else 'rejected')


if __name__ == '__main__':
    check(sys.argv[1])
