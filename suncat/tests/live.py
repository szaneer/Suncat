"""@file
@brief Run the new dashboard against unmodified Sunshine and a real Moonlight Qt client.

This test is for the disposable, network-isolated fixture only. It uses a fresh client
certificate for each run, an ephemeral pairing code, and no persistent test credentials.
"""
import base64
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import subprocess
from contextlib import contextmanager
from playwright.sync_api import sync_playwright, expect
from ui import BASE, WEB, SHOTS, button

ENGINE = ['docker']
LAB = os.environ.get('STREAM_LAB', 'suncat-lab')
HERE = Path(__file__).parent


def command(*args, **kwargs):
    """@brief Run a command in the test container."""
    return subprocess.run(ENGINE + ['exec', LAB, 'bash', '-lc', 'source ./env; ' + ' '.join(args)],
                          check=True, capture_output=True, **kwargs)


@contextmanager
def bridge():
    """@brief Open a local-only JSON pipe to the isolated fixture for browser requests."""
    with subprocess.Popen(ENGINE + ['exec', '-i', LAB, 'python3', '-u', 'loopback_bridge.py'],
                          text=True, stdin=subprocess.PIPE, stdout=subprocess.PIPE) as pipe:
        def handle(route):
            """@brief Preserve browser request metadata, excluding transport headers and credentials."""
            req = route.request
            if not req.url.startswith(BASE + '/'):
                return route.abort()
            allowed = {'accept', 'content-type', 'origin', 'referer', 'x-csrf-token', 'sec-fetch-site'}
            payload = {'method': req.method, 'url': req.url, 'body': req.post_data,
                       'headers': {k: v for k, v in req.headers.items() if k in allowed}}
            print(json.dumps(payload), file=pipe.stdin, flush=True)
            result = json.loads(pipe.stdout.readline())
            result['body'] = base64.b64decode(result['body'])
            route.fulfill(**result)
        try:
            yield handle
        finally:
            pipe.stdin.close()


def upload():
    """@brief Copy the compiled dashboard onto the disposable stock host."""
    mode = subprocess.check_output(ENGINE + ['inspect', '-f', '{{.HostConfig.NetworkMode}}', LAB])
    if mode.strip() != b'none':
        raise RuntimeError('Refusing to mutate a networked container')
    for item, dest in [(str(WEB) + '/.', '/usr/share/sunshine/web/'),
                       (str(HERE / 'loopback_bridge.py'), '/home/tester/loopback_bridge.py')]:
        subprocess.run(ENGINE + ['cp', item, LAB + ':' + dest], check=True)
    subprocess.run(ENGINE + ['exec', '--user', 'root', LAB, 'chmod', '-R', 'a+rX',
                             '/usr/share/sunshine/web', '/home/tester/loopback_bridge.py'], check=True)


def onboard(browser):
    """@brief Create a first-run account through the real unauthenticated welcome endpoint."""
    command('test ! -e lab-password')
    password = secrets.token_urlsafe(27)
    with bridge() as transport:
        page = browser.new_page(reduced_motion='reduce')
        page.route('**/*', transport)
        page.goto(BASE + '/welcome')
        page.get_by_label('Username', exact=True).fill('lab')
        page.get_by_label('Password', exact=True).fill(password)
        page.get_by_label('Confirm password').fill(password)
        button(page, 'Create account').click()
        expect(page.get_by_text('Account created')).to_be_visible(timeout=12000)
        page.close()
    # Store only inside the isolated fixture, using stdin to keep secrets out of process arguments.
    subprocess.run(ENGINE + ['exec', '-i', LAB, 'bash', '-lc',
                              'umask 077; set -C; cat > lab-password'], input=password.encode(), check=True)
    print('First-run account created on the loopback host')


def denied(prefix):
    """@brief Verify the client's own application list can no longer be requested."""
    result = subprocess.run(ENGINE + ['exec', LAB, 'bash', '-lc', 'source ./env; ' + prefix +
                            'list 127.0.0.1:48189'], capture_output=True, timeout=20)
    output = result.stdout + result.stderr
    assert b'Desktop' not in output and result.returncode != 0, 'The revoked client still has access'
    assert b'has not been paired' in output, 'Expected a pairing refusal, not a transport failure'


def run(browser, transport):
    """@brief Perform real pairing, library changes, access control and persistence checks."""
    page = browser.new_page(viewport={'width': 1400, 'height': 960}, reduced_motion='reduce')
    page.set_default_timeout(11000)
    page.route('**/*', transport)
    errors = []
    page.on('pageerror', lambda e: errors.append(str(e)))
    page.goto(BASE)
    expect(page.get_by_text('Ready to stream')).to_be_visible()
    expect(page.get_by_text('Software', exact=True)).to_be_visible()
    print('Live stock host and assets loaded')
    page.goto(BASE + '/pin')
    expect(page.get_by_text('Waiting for a request')).to_be_visible()
    code = f'{secrets.randbelow(10000):04d}'
    tmp = command('mktemp -d').stdout.decode().strip()
    assert re.fullmatch(r'/tmp/tmp\.[A-Za-z0-9]{10}', tmp)
    prefix = 'export XDG_CONFIG_HOME=' + tmp + '; ./squashfs-root/AppRun '
    name = 'Deck ' + secrets.token_hex(3)
    proc = subprocess.Popen(ENGINE + ['exec', LAB, 'bash', '-lc',
                            'source ./env; ' + prefix + 'pair 127.0.0.1:48189 --pin ' + code],
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        page.get_by_label('Device name').fill(name)
        page.get_by_label('Moonlight PIN').fill(code)
        button(page.get_by_role('dialog'), 'Pair device').click()
        # PIN approval awaits the client's full handshake. Allow its normal 30 second request deadline.
        expect(page.get_by_role('dialog')).to_have_count(0, timeout=31000)
        expect(page.get_by_text(name, exact=True)).to_be_visible()
        # The host accepts the request just before Qt has persisted the server certificate.
        command("for i in {1..50}; do grep -qF 'srvcert=@ByteArray(-----BEGIN' '" + tmp +
                "/Moonlight Game Streaming Project/Moonlight.conf' 2>/dev/null && break; sleep .1; done")
        command("xdotool search --onlyvisible --class Moonlight windowfocus key Escape")
        try:
            proc.wait(timeout=7)
        except subprocess.TimeoutExpired:
            raise TimeoutError("Qt did not close its pairing dialog") from None
        assert proc.returncode == 0, 'Moonlight pairing exited with an error'
    finally:
        if proc.poll() is None:
            proc.terminate()
    assert b'Desktop' in command(prefix + 'list 127.0.0.1:48189 2>&1', timeout=15).stdout
    print('Moonlight Qt paired and enumerated Desktop')
    button(page, 'Library').click()
    game = 'Test ' + secrets.token_hex(4)
    button(page, 'Add game').click()
    page.get_by_label('Game name').fill(game)
    page.get_by_label('Steam app ID').fill('12345')
    button(page.get_by_role('dialog'), 'Add game').click()
    expect(button(page, 'Remove ' + game)).to_be_visible()
    assert game.encode() in command(prefix + 'list 127.0.0.1:48189 2>&1', timeout=15).stdout
    button(page, 'Remove ' + game).click()
    button(page, 'Remove').click()
    expect(button(page, 'Remove ' + game)).to_have_count(0)
    assert game.encode() not in command(prefix + 'list 127.0.0.1:48189 2>&1', timeout=15).stdout
    print('Host game list changed, verified from Moonlight, then restored')
    page.goto(BASE + '/clients')
    item = page.locator('.item').filter(has_text=name)
    button(item, 'Pause').click()
    button(page, 'Pause access').click()
    expect(button(item, 'Enable')).to_be_visible()
    denied(prefix)
    button(item, 'Enable').click()
    button(page.get_by_role('dialog'), 'Enable').click()
    expect(button(item, 'Pause')).to_be_visible()
    assert b'Desktop' in command(prefix + 'list 127.0.0.1:48189 2>&1', timeout=15).stdout
    button(item, 'Unpair ' + name).click()
    button(page, 'Unpair').click()
    expect(item).to_have_count(0)
    denied(prefix)
    print('Access denied while paused, restored on enable and denied again after unpairing')
    button(page, 'Settings').click()
    cap = page.get_by_label('Bitrate limit')
    for value in ('55.5', '0'):
        cap.fill(value)
        button(page, 'Review changes').click()
        button(page, 'Save settings').click()
        expect(button(page, 'Restart')).to_be_visible()
        expect(page.get_by_role('dialog')).to_have_count(0)
        button(page, 'Settings').click()
        expect(cap).to_have_value(value)
    print('Settings saved, verified and restored')
    assert not errors, errors
    page.close()


if __name__ == '__main__':
    upload()
    SHOTS.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as playwright:
        with playwright.chromium.launch(executable_path=shutil.which('chromium'), headless=True) as browser:
            if os.environ.get('FIRST_RUN') == '1':
                onboard(browser)
            subprocess.run(ENGINE + ['exec', LAB, 'python3', 'loopback_bridge.py', '--check-login'],
                           check=True, timeout=45)
            with bridge() as transport:
                run(browser, transport)
