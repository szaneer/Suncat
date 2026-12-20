"""@file
@brief Transport Playwright traffic into a disposable, network-isolated Linux container.

This is a pipe for tests. It never listens on a port or forwards to another machine.
"""
import base64
import json
from pathlib import Path
import sys
from urllib.parse import urlsplit

import requests


def serve():
    """@brief Submit only loopback requests to the test fixture's self-signed HTTPS server."""
    requests.packages.urllib3.disable_warnings()
    with requests.Session() as session:
        if Path('lab-password').is_file():
            session.auth = ('lab', Path('lab-password').read_text().strip())
        session.trust_env = False
        for data in sys.stdin:
            req = json.loads(data)
            parsed = urlsplit(req['url'])
            if parsed.scheme != 'https' or parsed.netloc != '127.0.0.1:48190':
                raise ValueError('Loopback test only')
            response = session.request(req['method'], req['url'], data=req.get('body'),
                                       headers=req['headers'], allow_redirects=False,
                                       timeout=20, verify=False)
            headers = {k.lower(): v for k, v in response.headers.items()
                       if k.lower() in ('content-type', 'location', 'content-security-policy')}
            print(json.dumps(dict(status=response.status_code, headers=headers,
                                  body=base64.b64encode(response.content).decode())), flush=True)


if __name__ == '__main__':
    serve()
