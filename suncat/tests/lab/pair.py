"""@file
@brief Pair the disposable, network-isolated test client for media tests.
"""
from pathlib import Path
import os
import secrets
import subprocess
import time
import requests

if {line.split(':')[0].strip() for line in Path('/proc/net/dev').read_text().splitlines()[2:]} != {'lo'}:
    raise RuntimeError('Use the network-isolated lab only')
if os.getenv('DISPLAY') != ':72' or not Path('lab-password').exists():
    raise RuntimeError('Run bootstrap.sh and FIRST_RUN=1 live.py first, then source ./env')
os.umask(0o077)
requests.packages.urllib3.disable_warnings()
session = requests.Session()
session.auth = ('lab', Path('lab-password').read_text().strip())
# Self-signed, disposable loopback-only host. The container has no network interfaces except lo.
session.verify = False
session.trust_env = False
base = 'https://127.0.0.1:48190/api/'
address = '127.0.0.1:48189'
client = os.environ.get('CLIENT', './squashfs-root/AppRun')
if session.get(base+'pin', timeout=3).json()['pairings']:
    raise RuntimeError('Unexpected pairing request at startup')
pin = f'{secrets.randbelow(10000):04d}'
with open('pair.log', 'w') as log:
    child = subprocess.Popen([client, 'pair', address, '--pin', pin], stderr=subprocess.STDOUT, stdout=log)
    try:
        for _ in range(150):
            pairs = session.get(base+'pin', timeout=3).json()['pairings']
            if pairs:
                assert len(pairs) == 1
                payload = {'pin': pin, 'name': 'Media test', 'pairing_id': pairs[0]['id']}
                result = session.post(base+'pin', json=payload, timeout=20)
                assert result.ok and result.json()['status']
                break
            if child.poll() is not None:
                break
            time.sleep(.1)
        else:
            raise RuntimeError('The test client did not request pairing')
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
