"""@file
@brief Scripted UI tests using Chromium and synthetic, in-memory Windows host data.
Run after npm run suncat:build using a Python environment with Playwright.
"""
import copy
import json
import os
from pathlib import Path
import re
import shutil
from urllib.parse import urlsplit

from playwright.sync_api import sync_playwright, expect

ROOT = Path(__file__).resolve().parents[2] / 'cmake-build-suncat'
WEB = ROOT / 'web'
SHOTS = ROOT / 'screens'
BASE = 'https://127.0.0.1:48190'
DISPLAY = '{01234567-89ab-cdef-0123-456789abcdef}'
LOGS = """[2026-11-03 19:54:25.041]: Info: Sunshine version: 2026.914.233613
[2026-11-03 19:54:25.221]: Info: Currently available display devices:
[{"device_id": "%s", "friendly_name": "Suncat Panel", "info":{"primary":true}}]
[2026-11-03 19:54:25.440]: Info: Trying encoder [nvenc]
Device Description : NVIDIA GeForce RTX 4080
[2026-11-03 19:54:25.441]: Info: Found H.264 encoder: h264_nvenc [nvenc]
[2026-11-03 19:54:25.520]: Info: Found HEVC encoder: hevc_nvenc [nvenc]
[2026-11-03 19:54:25.559]: Info: Found AV1 encoder: av1_nvenc [nvenc]
""" % DISPLAY


class WindowsFixture:
    """@brief Implement the fields consumed from Sunshine on a Windows host."""

    def __init__(self):
        self.reset()

    def reset(self):
        """@brief Return to a pristine, unpaired fixture."""
        self.data = {
            'config': dict(sunshine_name='Gaming PC', port='48189', version='2026.914.233613',
                           platform='windows', origin_web_ui_allowed='pc', lan_encryption_mode='1',
                           wan_encryption_mode='2', dd_configuration_option='ensure_primary',
                           dd_config_revert_on_disconnect='enabled', output_name=DISPLAY, status=True),
            'apps': {'apps': [{'name':'Desktop'}, {'name': 'Steam Big Picture', 'cmd':'steam://open/bigpicture'}]},
            'clients/list': {'named_certs': [], 'status': True},
            'pin': {'pairings': []}, 'logs': LOGS,
            'virtual-input/status': {'vigembus': {'version_compatible':True}, 'virtualhid':{}},
        }
        self.requests = []
        self.offline = False

    def handle(self, route):
        """@brief Intercept only designated test URLs and track every API write."""
        url = urlsplit(route.request.url)
        assert url.netloc == '127.0.0.1:48190', url
        path = url.path.strip('/') or 'index'
        if path.startswith('assets/'):
            return route.fulfill(path=WEB / path)
        if not path.startswith('api/'):
            page = (WEB / (path + '.html')).read_text()
            page = page.replace('name="suncat-address" content=""', 'name="suncat-address" content="192.168.1.42"')
            return route.fulfill(content_type='text/html',body=page)
        if self.offline:
            return route.abort()
        method = route.request.method
        endpoint = path[4:]
        if method == 'GET':
            if endpoint == 'logs':
                return route.fulfill(content_type='text/plain',body=self.data[endpoint])
            return route.fulfill(json=self.data[endpoint])
        body = route.request.post_data_json or {}
        self.requests.append((endpoint, method, body))
        clients = self.data['clients/list']['named_certs']
        if endpoint == 'pin':
            assert body['pairing_id'] in [p['id'] for p in self.data['pin']['pairings']]
            self.data['pin']['pairings'] = []
            if method == 'POST':
                clients.append(dict(name=body['name'],uuid='ff4499bb-blah',enabled=True))
        if endpoint == 'clients/update':
            next(c for c in clients if c['uuid']==body['uuid'])['enabled'] = body['enabled']
        if endpoint == 'clients/unpair':
            clients[:] = [c for c in clients if c['uuid']!=body['uuid']]
        if endpoint == 'apps':
            self.data['apps']['apps'].append(body)
        if endpoint.startswith('apps/') and method == 'DELETE':
            self.data['apps']['apps'].pop(int(endpoint.split('/')[1]))
        if endpoint == 'config':
            self.data['config'] = dict(version='2026.914.233613',status=True,platform='windows',**body)
        if endpoint == 'restart':
            self.data['logs'] = self.data['logs'].replace('19:54:25','19:56:12')
        return route.fulfill(json={'status':True})


def shot(page, name):
    """@brief Capture deterministic screenshots and check the viewport for overflow."""
    page.evaluate('document.fonts.ready')
    page.mouse.move(0, 0)
    page.screenshot(path=SHOTS / (name+'.png'),animations='disabled',full_page=True)
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), name


def button(page, name):
    """@brief Locate controls with the exact accessible name."""
    return page.get_by_role('button', name=name,exact=True)


def run(browser):
    """@brief Exercise setup, selection, cancellation, library edits and saving host options."""
    fixture = WindowsFixture()
    page = browser.new_page(viewport={'width':1440,'height':960}, reduced_motion='reduce', color_scheme='dark')
    page.set_default_timeout(4600)
    errors = []
    page.on('pageerror',lambda error:errors.append(str(error)))
    page.route('**/*',fixture.handle)
    page.goto(BASE+'/welcome')
    shot(page,'welcome')
    expect(button(page,'Create account')).to_be_disabled()
    page.get_by_label('Password',exact=True).fill('temporary-test-only')
    page.get_by_label('Confirm password').fill('temporary-test-only')
    button(page,'Create account').click()
    expect(page.get_by_text('Account created')).to_be_visible()
    assert fixture.requests[-1][0]=='password'
    page.goto(BASE)
    expect(page.get_by_text('Ready to stream')).to_be_visible()
    shot(page,'overview')
    button(page,'Appearance').click()
    page.get_by_role('radio',name='Light',exact=True).check()
    button(page,'Done').click()
    shot(page,'day')
    button(page,'Appearance').click()
    page.get_by_role('radio',name='System',exact=True).check()
    button(page,'Done').click()
    for width in [320,375,430,600,720,800,1024,1280]:
        page.set_viewport_size({'width':width,'height':860})
        shot(page,'overview-'+str(width))
    page.set_viewport_size({'width':1440,'height':960})
    page.get_by_role('button',name=re.compile('4K HDR')).click()
    shot(page,'tv')
    page.locator('summary').click()
    expect(page.locator('.command')).to_contain_text('--resolution 3840x2160 --fps 60')
    with page.expect_download() as result:
        button(page,'Download shortcut').click()
    script = Path(result.value.path()).read_text()
    assert '192.168.1.42:48189' in script and '--hdr' in script
    page.keyboard.press('Escape')
    button(page,'Pair device').click()
    expect(page.get_by_text('Waiting for a request')).to_be_visible()
    shot(page,'pair-empty')
    fixture.data['pin']['pairings']=[dict(name='Steam Deck',address='192.168.1.26',id='f'*32)]
    button(page,'Check again').click()
    expect(page.get_by_label('Device name')).to_have_value('Steam Deck')
    shot(page,'pair')
    page.get_by_label('Moonlight PIN').fill('0048')
    page.get_by_role('dialog').get_by_role('button',name='Pair device').click()
    expect(page.get_by_text('Paired with this host')).to_be_visible()
    assert fixture.requests[-1][2]['pin']=='0048'
    page.wait_for_timeout(3800)
    shot(page,'paired')
    button(page,'Manage').click()
    button(page,'Pause').click()
    button(page,'Pause access').click()
    expect(button(page,'Enable')).to_be_visible()
    button(page,'Unpair Steam Deck').click()
    button(page,'Unpair').click()
    expect(page.get_by_text('No paired devices')).to_be_visible()
    button(page,'Library').click()
    button(page,'Add game').click()
    page.get_by_label('Game name').fill('Example racing game')
    page.get_by_label('Steam app ID').fill('12345')
    page.get_by_role('dialog').get_by_role('button',name='Add game').click()
    expect(button(page,'Remove Example racing game')).to_be_visible()
    button(page,'Remove Example racing game').click()
    button(page,'Remove').click()
    expect(button(page,'Remove Example racing game')).to_have_count(0)
    button(page,'Settings').click()
    expect(page.get_by_label('Host name')).to_have_value('Gaming PC')
    shot(page,'settings')
    page.get_by_text('Low latency',exact=False).first.click()
    button(page,'Review changes').click()
    button(page,'Save settings').click()
    expect(button(page,'Restart')).to_be_visible()
    assert fixture.data['config']['nvenc_twopass']=='disabled'
    assert fixture.data['config']['wan_encryption_mode']=='2'
    button(page,'Restart').click()
    page.get_by_role('dialog').get_by_role('button', name='Restart', exact=True).click()
    expect(page.get_by_text('Host restarted')).to_be_visible()
    fixture.offline=True
    button(page,'Refresh host').click()
    expect(page.get_by_text('Host unreachable')).to_be_visible()
    fixture.offline=False
    button(page,'Refresh host').click()
    expect(page.get_by_text('Ready to stream')).to_be_visible()
    assert not errors,errors
    print('Passed dashboard interaction tests at 9 viewport widths.')


if __name__=='__main__':
    SHOTS.mkdir(exist_ok=True,parents=True)
    with sync_playwright() as playwright:
        with playwright.chromium.launch(executable_path=shutil.which('chromium'),headless=True) as browser:
            run(browser)
