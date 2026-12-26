"""@file
@brief Pair the disposable, network-isolated test client for media tests.
"""
from pathlib import Path
import json
import os
import secrets
import subprocess
import time
from loopback_bridge import BASE, Fixture


def pairing_api(fixture, approval=None):
    """@brief Read requests or approve our disposable test client over the same pinned TLS connection policy."""
    method = 'GET' if approval is None else 'POST'
    body = None if approval is None else json.dumps(approval)
    status, _, data = fixture.request(method, BASE + '/api/pin', {'Content-Type': 'application/json'}, body)
    if status != 200:
        raise RuntimeError('Unexpected status from the test pairing endpoint')
    return json.loads(data)


def wait_for_request(fixture, process):
    """@brief Wait for the Qt prompt, then verify the same single request is still pending before approval."""
    request = None
    for _ in range(150):
        if process.poll() is not None:
            raise RuntimeError('The test client exited before pairing')
        items = pairing_api(fixture)['pairings']
        if len(items) > 1 or (request and (not items or items[0]['id'] != request)):
            raise RuntimeError('The test pairing request changed')
        if items:
            request = items[0]['id']
            visible = subprocess.run(['xdotool', 'search', '--onlyvisible', '--class', 'Moonlight'],
                                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            if not visible.returncode:
                # Simulate reading the prompt. Immediate submission on first discovery can race the CLI.
                time.sleep(2)
                pending = pairing_api(fixture)['pairings']
                if process.poll() is not None or len(pending) != 1 or pending[0]['id'] != request:
                    raise RuntimeError('The test pairing request disappeared or changed')
                return request
        time.sleep(.1)
    raise RuntimeError('The client did not display a pairing prompt')


def main():
    """@brief Pair only a disposable Qt client, then check its stored identity with a second process."""
    if {line.split(':')[0].strip() for line in Path('/proc/net/dev').read_text().splitlines()[2:]} != {'lo'}:
        raise RuntimeError('Use the network-isolated lab only')
    if os.getenv('DISPLAY') != ':72' or not Path('lab-password').exists():
        raise RuntimeError('Run bootstrap.sh and FIRST_RUN=1 live.py first, then source ./env')
    os.umask(0o077)
    session = Fixture()
    address = '127.0.0.1:48189'
    client = os.environ.get('CLIENT', './squashfs-root/AppRun')
    if pairing_api(session)['pairings']:
        raise RuntimeError('Unexpected pairing request at startup')
    pin = f'{secrets.randbelow(10000):04d}'
    with open(os.devnull, 'w') as log:
        child = subprocess.Popen([client, 'pair', address, '--pin', pin], stderr=subprocess.STDOUT, stdout=log)
        try:
            payload = {'pin': pin, 'name': 'Media test', 'pairing_id': wait_for_request(session, child)}
            if not pairing_api(session, payload)['status']:
                raise RuntimeError('The test client was not accepted')
            # Approval returns before the client has stored its server certificate.
            # Give it time to finish the remaining steps before dismissing its dialog.
            config = Path(os.environ.get('CLIENT_CONFIG', '.config')) / 'Moonlight Game Streaming Project/Moonlight.conf'
            for _ in range(50):
                if child.poll() is not None or (config.is_file() and b'\\srvcert=@ByteArray(-----BEGIN' in config.read_bytes()):
                    break
                time.sleep(.1)
            for _ in range(25):
                if child.poll() is not None:
                    break
                subprocess.run(['xdotool', 'search', '--onlyvisible', '--class', 'Moonlight',
                                'windowfocus', 'key', 'Escape'], stdout=log, stderr=log)
                time.sleep(.4)
            assert child.poll() == 0
        finally:
            if child.poll() is None:
                child.terminate()
                child.wait()
        apps = subprocess.run([client, 'list', address], timeout=15, capture_output=True)
        assert apps.returncode == 0 and b'Desktop' in apps.stdout + apps.stderr
    print('Disposable Moonlight client paired and Desktop verified')



if __name__ == '__main__':
    main()
