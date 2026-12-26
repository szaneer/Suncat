"""@file
@brief Transport Playwright traffic into a disposable, network-isolated Linux container.

This is a pipe for tests. It never listens on a port or forwards to another machine.
"""
import base64
from contextlib import closing
from http.client import HTTPSConnection
import json
from pathlib import Path
import ssl
import sys
from urllib.parse import urlsplit

HOST = '127.0.0.1'
PORT = 48190
BASE = f'https://{HOST}:{PORT}'
CERTIFICATE = Path('.config/sunshine/credentials/cacert.pem')
PASSWORD = Path('lab-password')


class Fixture:
    """@brief Use only the isolated Sunshine instance and the public certificate from its fresh profile."""

    def __init__(self):
        """@brief Require Docker with no network, a local server and its own trusted leaf."""
        if not Path('/.dockerenv').exists() or set(Path('/sys/class/net').iterdir()) != {Path('/sys/class/net/lo')}:
            raise RuntimeError('Use the offline Docker fixture only')
        pem = CERTIFICATE.read_text('ascii')
        self.leaf = ssl.PEM_cert_to_DER_cert(pem)
        self.context = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
        # Sunshine's test cert has no loopback SAN. Check its full DER before sending anything.
        self.context.check_hostname = False
        self.context.load_verify_locations(cadata=pem)

    def request(self, method, url, headers, body=None, *, login=True):
        """@brief Check the server on each new connection before sending any credentials. Never redirect."""
        parsed = urlsplit(url)
        if not url.startswith(BASE + '/') or parsed.scheme != 'https' or parsed.netloc != f'{HOST}:{PORT}':
            raise ValueError('Loopback test only')
        if any(key.lower() in ('host', 'authorization', 'proxy-authorization', 'cookie') for key in headers):
            raise ValueError('Unexpected authentication or routing header')
        with closing(HTTPSConnection(HOST, PORT, timeout=20, context=self.context)) as conn:
            conn.auto_open = 0
            conn.connect()
            if conn.sock.getpeercert(binary_form=True) != self.leaf:
                raise ssl.SSLError('Unexpected fixture certificate')
            if login and PASSWORD.is_file():
                token = base64.b64encode(b'lab:' + PASSWORD.read_bytes().strip()).decode('ascii')
                headers = {**headers, 'Authorization': 'Basic ' + token}
            path = parsed.path + ('?' + parsed.query if parsed.query else '')
            conn.request(method, path, body.encode('utf-8') if body is not None else None, headers)
            with conn.getresponse() as response:
                return response.status, response.headers, response.read()

    def check_login(self):
        """@brief Check two actual challenges and a credentialed response against the isolated host."""
        if not PASSWORD.is_file():
            raise RuntimeError('Create the disposable fixture account first')
        for path in ('/', '/pin'):
            for _ in range(2):
                status, headers, _ = self.request('GET', BASE + path, {}, login=False)
                if status != 401 or not headers.get('WWW-Authenticate', '').lower().startswith('basic '):
                    raise RuntimeError('Expected local Basic challenge')
            status, headers, body = self.request('GET', BASE + path, {})
            if status != 200 or headers.get_content_type() != 'text/html' or not body:
                raise RuntimeError('Local fixture did not return the dashboard page')
        print('Pinned HTTPS on Overview and Pair device: 401 Basic, retry 401 Basic, signed in 200')


def serve():
    """@brief Relay only local fixture responses, withholding auth data from Playwright."""
    fixture = Fixture()
    if sys.argv[1:] == ['--check-login']:
        fixture.check_login()
        return
    for data in sys.stdin:
        req = json.loads(data)
        status, headers, body = fixture.request(req['method'], req['url'], req['headers'], req.get('body'))
        selected = {k.lower(): v for k, v in headers.items()
                    if k.lower() in ('content-type', 'location', 'content-security-policy')}
        print(json.dumps(dict(status=status, headers=selected,
                              body=base64.b64encode(body).decode())), flush=True)


if __name__ == '__main__':
    serve()
