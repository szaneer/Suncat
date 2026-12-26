"""@file
@brief Scripted UI tests using Chromium and synthetic, in-memory Windows host data.
Run after npm run suncat:build using a Python environment with Playwright.
"""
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
AUDIT = os.environ.get('SUNCAT_A11Y') == '1'
violations = []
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
        self.managed = False
        self.hints = {}
        self.data = {
            'configLocale': {'locale':'en'},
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
        if path.startswith(('images/', 'assets/locale/')) and '..' not in path:
            return route.fulfill(path=ROOT.parent/'src_assets/common/assets/web/public'/path)
        if path.startswith('assets/'):
            return route.fulfill(path=WEB / path)
        if not path.startswith('api/'):
            page = (WEB / (path + '.html')).read_text()
            if path != 'welcome':
                page = page.replace('name="suncat-address" content=""', 'name="suncat-address" content="192.168.1.42"')
                for name,value in self.hints.items():
                    page = page.replace('</head>', f'<meta name="suncat-{name}" content="{value}"></head>')
            elif self.managed:
                page = page.replace('</head>', '<meta name="suncat-setup" content="local"></head>')
            if self.managed:
                page = page.replace('</head>', '<meta name="suncat-managed" content="1"></head>')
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
    assert page.evaluate("Array.from(document.querySelectorAll('dialog[open]')).every(d => d.scrollWidth <= d.clientWidth + 1)"), name
    if AUDIT and ('overview-' not in name or name == 'overview-375'):
        findings = page.evaluate("""async () => {
          const result = await axe.run(document, {runOnly:{type:'tag',
            values:['wcag2a','wcag2aa','wcag21a','wcag21aa','wcag22aa']}})
          return result.violations.map(v=>[v.id, v.nodes.map(n=>[n.target.join(' '),n.failureSummary])])
        }""")
        if findings:
            violations.append([name, findings])
            print('Accessibility', name, findings)
    return name


def button(page, name):
    """@brief Locate controls with the exact accessible name."""
    return page.get_by_role('button', name=name,exact=True)


def run(browser):
    """@brief Exercise setup, selection, cancellation, library edits and saving host options."""
    fixture = WindowsFixture()
    page = browser.new_page(viewport={'width':1440,'height':960}, reduced_motion='reduce', color_scheme='dark')
    page.set_default_timeout(9000)
    if AUDIT:
        page.add_init_script(path=ROOT.parent / 'node_modules/axe-core/axe.min.js')
    errors = []
    page.on('pageerror',lambda error:errors.append(str(error)))
    page.route('**/*',fixture.handle)
    page.goto(BASE+'/welcome')
    shot(page,'welcome')
    expect(button(page,'Create account')).to_be_disabled()
    page.get_by_label('Password',exact=True).fill('temporary-test-only')
    page.get_by_label('Confirm password').fill('temporary-')
    expect(page.get_by_text('Passwords do not match.')).to_have_count(0)
    page.get_by_label('Confirm password').blur()
    expect(page.get_by_text('Passwords do not match.')).to_be_visible()
    expect(button(page,'Create account')).to_be_disabled()
    page.get_by_label('Confirm password').fill('temporary-test-only')
    expect(page.get_by_text('Passwords do not match.')).to_have_count(0)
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
    expect(page.locator('summary',has_text='Suncat Lab')).to_have_count(0)
    page.get_by_text('Preview command',exact=True).click()
    expect(page.locator('.command')).to_contain_text('--resolution 3840x2160 --fps 60')
    with page.expect_download() as result:
        button(page,'Download shortcut').click()
    script = Path(result.value.path()).read_text()
    assert '192.168.1.42:48189' in script and '--hdr' in script
    page.get_by_role('radio', name='Tailscale', exact=True).check()
    expect(button(page,'Download shortcut')).to_be_disabled()
    page.locator('summary',has_text='Stream quality').click()
    expect(page.get_by_role('slider')).to_have_value('40')
    page.get_by_label('PC on Tailscale').fill('192.168.1.42')
    expect(button(page,'Download shortcut')).to_be_disabled()
    page.get_by_label('PC on Tailscale').fill('gaming-pc')
    page.get_by_text('Latency and reports',exact=True).click()
    page.get_by_label('Test lower display latency').check()
    page.get_by_label('Save performance report').check()
    with page.expect_download() as result:
        button(page,'Download shortcut').click()
    script = Path(result.value.path()).read_text()
    assert 'gaming-pc:48189' in script and '192.168.1.42' not in script and '--bitrate 40000' in script
    page.get_by_role('radio',name='WireGuard',exact=True).check()
    expect(button(page,'Download shortcut')).to_be_disabled()
    page.get_by_label('PC on WireGuard').fill('100.92.40.1')
    expect(button(page,'Download shortcut')).to_be_disabled()
    page.get_by_label('PC on WireGuard').fill('10.47.0.1')
    with page.expect_download() as remote:
        button(page,'Download shortcut').click()
    tunnel = Path(remote.value.path()).read_text()
    assert '10.47.0.1:48189' in tunnel and 'gaming-pc' not in tunnel and '--bitrate 40000' in tunnel
    page.get_by_role('radio',name='Tailscale',exact=True).check()
    expect(page.get_by_label('PC on Tailscale')).to_have_value('gaming-pc')
    assert '--no-vsync --no-frame-pacing' in script and 'mktemp' in script
    page.get_by_role('radio',name='At home',exact=True).check()
    expect(page.get_by_label('IP or hostname')).to_have_value('192.168.1.42')
    expect(page.get_by_role('slider')).to_have_value('65')
    page.keyboard.press('Escape')
    page.get_by_role('button',name=re.compile('Handheld')).click()
    page.get_by_role('radio', name='Tailscale', exact=True).check()
    page.get_by_label('PC on Tailscale').fill('gaming-pc')
    expect(page.locator('.quality summary')).to_contain_text('10 Mbps')
    shot(page,'away')
    page.set_viewport_size({'width':375,'height':760})
    shot(page,'away-mobile')
    page.locator('summary',has_text='Suncat Lab').click()
    page.get_by_role('combobox',name='Turn preview',exact=True).select_option('gentle')
    expect(page.locator('.command')).to_contain_text('io.github.szaneer.SuncatLab')
    expect(page.locator('.command')).to_contain_text('SUNCAT_AUTO_AGE=1')
    page.get_by_label('Use stream timing').uncheck()
    page.get_by_label('Estimated delay',exact=False).fill('76')
    expect(page.locator('.command')).to_contain_text('SUNCAT_AGE_MS=76')
    page.locator('summary',has_text='Stream quality').click()
    page.get_by_role('combobox',name='Resolution',exact=True).select_option('1920x1080')
    page.get_by_label('Learned 2× upscaling',exact=True).check()
    with page.expect_download() as result:
        button(page,'Download shortcut').click()
    command = Path(result.value.path()).read_text()
    assert result.value.suggested_filename.startswith('Suncat-Lab-Tailscale-')
    assert '--env=SUNCAT_UPSCALE=1' in command and 'SUNCAT_PITCH_DPS=0' in command
    assert 'gaming-pc:48189' in command and 'SUNCAT_BUDGET_US' not in command
    shot(page,'launch-lab-mobile')
    page.get_by_role('combobox',name='Color',exact=True).select_option(label='HDR10')
    expect(page.locator('summary',has_text='Suncat Lab')).to_have_count(0)
    expect(page.locator('.command')).to_contain_text('com.moonlight_stream.Moonlight')
    expect(page.locator('.command')).not_to_contain_text('SUNCAT_')
    page.set_viewport_size({'width':1440,'height':960})
    page.keyboard.press('Escape')
    fixture.data['logs'] = LOGS + """[2026-11-03 19:56:34.103]: Info: CLIENT CONNECTED
[2026-11-03 19:56:34.108]: Info: Desktop resolution [2304x1426]
[2026-11-03 19:56:34.109]: Info: Desktop format [B8G8R8A8_UNORM]
[2026-11-03 19:56:34.109]: Info: Display refresh rate [32Hz]
[2026-11-03 19:56:34.110]: Info: Requested frame rate [60fps]
[2026-11-03 19:56:34.111]: Info: Creating encoder [hevc_nvenc]
[2026-11-03 19:56:34.112]: Info: Color coding: SDR (Rec. 709)
[2026-11-03 19:56:34.113]: Info: Color depth: 10-bit
[2026-11-03 19:56:34.116]: Warning: Couldn't setup connection to ViGEm for gamepad support [E0000001]
"""
    before = len(fixture.requests)
    button(page,'Refresh host').click()
    expect(page.get_by_text('Streaming now',exact=True)).to_be_visible()
    button(page,'Check source').click()
    expect(page.get_by_text('32 Hz',exact=True)).to_be_visible()
    expect(page.get_by_text('Source refresh is too low',exact=True)).to_be_visible()
    expect(page.get_by_text('The host encoded 10-bit SDR.',exact=False)).to_be_visible()
    shot(page,'source-display')
    page.set_viewport_size({'width':360,'height':780})
    page.get_by_role('combobox',name='Compare with').select_option(index=1)
    expect(page.get_by_text('The host encoded 10-bit SDR.',exact=False)).to_have_count(0)
    shot(page,'source-mobile')
    fixture.data['logs'] += '[2026-11-03 20:00:00.000]: Info: CLIENT DISCONNECTED\n'
    button(page,'Refresh measurements').click()
    expect(page.get_by_text('Last stream',exact=True)).to_be_visible()
    page.keyboard.press('Escape')
    button(page,'Check input').click()
    expect(page.get_by_role('dialog').get_by_text('Windows could not connect to ViGEmBus.',exact=False)).to_be_visible()
    shot(page,'controller-mobile')
    page.keyboard.press('Escape')
    assert len(fixture.requests)==before
    fixture.data['logs'] = LOGS
    page.set_viewport_size({'width':1440,'height':960})
    button(page,'Refresh host').click()
    expect(button(page,'Check source')).to_have_count(0)
    button(page,'Diagnostics').click()
    button(page,'Check the source display').click()
    expect(page.get_by_text('Startup encoder tests are excluded.',exact=False)).to_be_visible()
    button(page,'Read a session report').click()
    report = page.get_by_label('Session report file')
    report.set_input_files({'name':'empty.txt','mimeType':'text/plain','buffer':b'This is not a report.'})
    expect(page.get_by_text('No complete Moonlight',exact=False)).to_be_visible()
    received = b'Suncat target: 1280x800x60\nIncoming frame rate from network: 59.92 FPS\nDecoding frame rate: 59.90 FPS\nRendering frame rate: 59.76 FPS\nAverage decoding time: 1.28 ms\nAverage network latency: 52 ms (variance: 2 ms)\n'
    report.set_input_files({'name':'session.txt','mimeType':'text/plain','buffer':received})
    expect(page.get_by_text('52 ms',exact=True)).to_be_visible()
    expect(page.get_by_text('59.8',exact=True)).to_be_visible()
    shot(page,'report')
    page.keyboard.press('Escape')
    button(page,'Pair device').click()
    expect(page.get_by_text('Waiting for a request')).to_be_visible()
    shot(page,'pair-empty')
    button(page,'Check again').click()
    fixture.data['pin']['pairings']=[dict(name='Steam Deck',address='192.168.1.26',id='f'*32)]
    expect(page.get_by_label('Device name')).to_have_value('Steam Deck')
    expect(page.get_by_label('Request from')).to_have_count(0)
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
    fixture.data['pin']['pairings']=[dict(name='First',address='192.168.1.26',id='a'*32),
                                     dict(name='Second',address='192.168.1.27',id='b'*32)]
    page.goto(BASE+'/pin')
    choices = page.get_by_label('Request from')
    expect(page.get_by_label('Moonlight PIN')).to_be_disabled()
    choices.select_option('a'*32)
    page.get_by_label('Moonlight PIN').fill('0012')
    choices.select_option('b'*32)
    expect(page.get_by_label('Moonlight PIN')).to_have_value('')
    page.get_by_label('Moonlight PIN').fill('3412')
    fixture.data['pin']['pairings'].pop()
    expect(page.get_by_text('That request ended.',exact=False)).to_be_visible()
    expect(page.get_by_label('Moonlight PIN')).to_be_disabled()
    expect(page.get_by_label('Moonlight PIN')).to_have_value('')
    choices.select_option('a'*32)
    button(page,'Decline').click()
    expect(page.get_by_role('dialog')).to_have_count(0)
    assert fixture.requests[-1] == ('pin','DELETE',{'pairing_id':'a'*32})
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
    if AUDIT:
        (ROOT/'accessibility.json').write_text(json.dumps(violations,indent=2))
        assert not violations, 'Check accessibility.json'
    page.close()
    print('Passed dashboard interaction tests at 9 viewport widths.')


def routes(browser):
    """@brief Local hints are isolated to the authenticated host and correct connection."""
    fixture = WindowsFixture()
    fixture.managed = True
    fixture.hints = {'tail':'100.89.0.3','wire':'10.47.0.1'}
    page = browser.new_page(viewport={'width':1280,'height':900},color_scheme='dark')
    if AUDIT:
        page.add_init_script(path=ROOT.parent / 'node_modules/axe-core/axe.min.js')
    page.route('**/*',fixture.handle)
    page.goto(BASE+'/welcome')
    expect(page.locator('meta[name=suncat-tail]')).to_have_count(0)
    page.goto(BASE)
    expect(page.locator('.address')).to_contain_text('192.168.1.42:48189')
    button(page,'Pair device').click()
    expect(page.locator('.pair-address')).to_have_count(3)
    expect(page.get_by_role('dialog').get_by_text('Gaming PC', exact=True)).to_be_visible()
    shot(page,'addresses')
    page.set_viewport_size({'width':320,'height':720})
    shot(page,'addresses-small')
    page.keyboard.press('Escape')
    page.set_viewport_size({'width':1360,'height':900})
    for route,label,ip in [('wire','WireGuard','10.47.0.1'),('tail','Tailscale','100.89.0.3')]:
        fixture.hints['route'] = route
        # The real launcher chooses Tailscale first when both networks are allowed.
        if route == 'wire':
            fixture.hints['tail'] = ''
        else:
            fixture.hints['tail'] = '100.89.0.3'
        page.reload()
        expect(page.locator('.address')).to_contain_text(ip+':48189')
        page.get_by_role('button',name=re.compile('Handheld')).click()
        expect(page.get_by_role('radio',name=label,exact=True)).to_be_checked()
        expect(page.get_by_label('PC on '+label)).to_have_value(ip)
        expect(page.locator('.quality summary')).to_contain_text('10 Mbps')
        shot(page,route+'-ready')
        page.set_viewport_size({'width':320,'height':690})
        shot(page,route+'-small')
        page.set_viewport_size({'width':1360,'height':900})
        page.keyboard.press('Escape')
    page.close()
    print('Managed dashboard address and network tests passed.')


def viewer(browser):
    """@brief Simulate the constrained WebView2 string channel. No notification can authorize pairing."""
    fixture = WindowsFixture()
    fixture.managed = True
    fixture.hints = {'detected-tail': '100.96.1.2'}
    page = browser.new_page(viewport={'width':1180,'height':790}, reduced_motion='reduce', color_scheme='dark')
    if AUDIT:
        page.add_init_script(path=ROOT.parent / 'node_modules/axe-core/axe.min.js')
    page.set_default_timeout(9000)
    errors = []
    page.on('pageerror', lambda error: errors.append(str(error)))
    page.add_init_script("""window.sent = []
        const bridge = new EventTarget()
        bridge.postMessage = text => window.sent.push(text)
        window.chrome.webview = bridge
        window.sendRequest = data => bridge.dispatchEvent(new MessageEvent("message", {data}))
    """)
    page.route('**/*',fixture.handle)
    page.goto(BASE+'/welcome')
    for name in ['Password','Confirm password']:
        page.get_by_label(name, exact=True).fill('temporary-only-test')
    button(page, 'Create account').click()
    expect(page.get_by_text('Account created')).to_be_visible()
    page.get_by_role('link',name='Open dashboard').click()
    expect(page.get_by_text('Ready to stream')).to_be_visible()
    button(page,'Pair device').click()
    expect(page.locator('.pair-address')).to_have_count(2)
    expect(page.get_by_text('100.96.1.2:48189')).to_be_visible()
    page.get_by_text('Have a code but still waiting?').click()
    expect(page.get_by_text('Cancel the request',exact=False)).to_be_visible()
    shot(page,'pair-help')
    page.keyboard.press('Escape')
    first, second = 'a'*32, 'b'*32
    fixture.data['pin']['pairings'] = [dict(id=first, name='MacBook', address='100.70.1.8'),
                                      dict(id=second, name='roth', address='192.168.1.21')]
    button(page,'Refresh host').click()
    page.wait_for_function("window.sent.some(text => text.startsWith('pair|'))")
    assert page.evaluate('window.sent.at(-1)') == 'pair|' + second + '|192.168.1.21|Moonlight device'
    expect(page.get_by_text('Pairing request from Moonlight device',exact=False)).to_be_visible()
    page.evaluate("window.sendRequest('approve-pairing:" + first + "')")
    expect(page.get_by_role('dialog')).to_have_count(0)
    page.evaluate("window.sendRequest('review-pairing:" + second + "')")
    expect(page.get_by_label('Device name')).to_have_value('Moonlight device')
    expect(page.get_by_label('Moonlight PIN')).to_be_focused()
    page.get_by_label('Moonlight PIN').fill('0022')
    page.evaluate("window.sendRequest('review-pairing:" + first + "')")
    expect(page.get_by_label('Moonlight PIN')).to_have_value('')
    expect(page.get_by_label('Device name')).to_have_value('MacBook')
    fixture.data['pin']['pairings'].pop()
    expect(page.get_by_label('Request from')).to_have_count(0)
    page.get_by_label('Moonlight PIN').fill('0022')
    assert all('0022' not in message for message in page.evaluate('window.sent'))
    assert not any(endpoint == 'pin' for endpoint, _, _ in fixture.requests)
    page.get_by_label('Moonlight PIN').fill('')
    shot(page,'pair-review')
    page.evaluate("window.sendRequest('review-pairing:" + second + "')")
    expect(page.get_by_label('Moonlight PIN')).to_be_disabled()
    expect(page.get_by_text('That request ended.',exact=False)).to_be_visible()
    fixture.data['pin']['pairings'] = []
    expect(page.get_by_text('Waiting for a request')).to_be_visible()
    page.wait_for_function("window.sent.at(-1) === 'no-pairing'")
    fixture.hints = {'local-only':'1'}
    page.goto(BASE)
    expect(page.get_by_role('heading',name='Dashboard only')).to_be_visible()
    expect(page.locator('.address')).to_have_count(0)
    expect(button(page,'Add a device')).to_be_disabled()
    assert not page.evaluate('window.sent')
    shot(page,'local-only')
    page.close()
    assert not errors, errors
    print('Account handoff, direct Tailscale hints, notification and local-only tests passed.')


def advanced(browser):
    """@brief Verify disabled network options and the saved config on a portable install."""
    fixture = WindowsFixture()
    page = browser.new_page(viewport={'width':1440,'height':960}, reduced_motion='reduce', color_scheme='dark')
    page.set_default_timeout(11000)
    errors = []
    page.on('pageerror',lambda error:errors.append(str(error)))
    page.route('**/*',fixture.handle)
    fixture.managed = True
    fixture.data['config'].update(lan_encryption_mode='2', upnp='disabled')
    page.goto(BASE)
    button(page,'Settings').click()
    expect(page.get_by_text('Suncat requires encrypted',exact=False)).to_be_visible()
    expect(page.get_by_label('LAN stream encryption',exact=False)).to_have_count(0)
    page.goto(BASE+'/config#network')
    for field in ['port','upnp','lan_encryption_mode','wan_encryption_mode','bind_address','origin_web_ui_allowed']:
        expect(page.locator('#'+field)).to_be_disabled()
    expect(page.locator('#ping_timeout')).to_be_enabled()
    button(page,'Save').click()
    page.wait_for_timeout(400)
    saved = fixture.requests[-1]
    assert saved[0]=='config'
    for key,value in {'upnp':'disabled','port':'48189','origin_web_ui_allowed':'pc','lan_encryption_mode':'2',
                      'wan_encryption_mode':'2','address_family':'ipv4','install_steam_audio_drivers':'disabled'}.items():
        assert saved[2][key]==value,key
    fixture.managed = False
    page.reload()
    expect(page.locator('#port')).to_be_enabled()
    assert not errors, errors
    page.close()
    print('Portable and upstream config checks passed.')


if __name__=='__main__':
    SHOTS.mkdir(exist_ok=True,parents=True)
    with sync_playwright() as playwright:
        with playwright.chromium.launch(executable_path=shutil.which('chromium'),headless=True) as browser:
            advanced(browser)
            viewer(browser)
            routes(browser)
            run(browser)
