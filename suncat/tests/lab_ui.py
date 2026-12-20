"""@file
@brief Exercise the standalone latency lab with networking blocked and compare its metrics to turn_bench.
"""
import csv
from pathlib import Path
import shutil
import subprocess
import time
from playwright.sync_api import expect, sync_playwright

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'cmake-build-suncat'
SHOTS = OUT / 'screens'
HTML = OUT / 'Suncat-Latency-Lab.html'
LOCATION = 'https://latency-lab.invalid/'
ROUTE_SAMPLE = b"""Suncat route v1
Route: direct
Probes: 20
Replies: 20
Direct: 20
DERP: 0
Peer relay: 0
Unknown: 0
Median RTT: 52.00 ms
P95 RTT: 65.00 ms
P95 minus median: 13.00 ms
"""


def until(page, expression):
    """@brief Check from the test runner without enabling eval or relaxing the page policy."""
    expiry=time.monotonic()+16
    while time.monotonic()<expiry:
        if page.evaluate(expression):
            return
        page.wait_for_timeout(35)
    raise AssertionError(expression)


def compare_native(page):
    """@brief Compare the deterministic 32 second trace with matching camera variants in C++."""
    checked = 0
    for preset in ('basic', 'gentle', 'tuned'):
        data = subprocess.check_output([str(OUT / 'turn_bench'), preset], text=True)
        for row in csv.DictReader(data.splitlines()):
            if float(row['smoothing_ms']) == 0:
                continue
            mode = 'inverted' if int(row['inverted']) else {80:'slow',140:'match',220:'fast'}[int(float(row['game_speed_dps']))]
            metrics = page.evaluate("""([rtt,fps,mode,preset])=>{
                const model=new Camera(rtt,fps,mode,preset)
                model.advance(32000,0,true)
                return [model.count,model.before/model.count,model.after/model.count,100*model.harmful/Math.max(1,model.moving)]
            }""",[int(row['rtt_ms']),int(row['fps']),mode,preset])
            assert metrics[0] == int(row['samples'])
            assert abs(metrics[1]-float(row['mean_original_deg'])) < .00051
            assert abs(metrics[2]-float(row['mean_history_deg'])) < .00051
            assert abs(metrics[3]-float(row['corrected_frames_worse_pct'])) < .00051
            checked+=1
    assert checked == 33
    print('Camera counts and both angular means match C++ for', checked, 'cases')


def audit(page,name):
    """@brief Check visual geometry, output capture and common automated WCAG rules."""
    page.evaluate('document.fonts.ready')
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth'), name
    assert page.evaluate("""() => {
        const active=document.querySelector('section:not([hidden])')
        const h=active.querySelector('h1').getBoundingClientRect()
        const b=active.querySelector('.intro> :last-child').getBoundingClientRect()
        return b.width===0 || b.left + 1 >= h.right || b.top >= h.bottom
    }"""), name + ' heading overlaps controls'
    page.mouse.move(1,1)
    page.screenshot(path=SHOTS / (name+'.png'),full_page=True)
    if name in ['lab','upscale','lab-light','lab-mobile','upscale-mobile','measure','measure-light','measure-mobile']:
        errors=page.evaluate("""async () => {
            const res=await axe.run(document, {runOnly:{type:'tag',values:
                ['wcag2a','wcag2aa','wcag21a','wcag21aa','wcag22aa']}})
            return res.violations.map(v=>[v.id,v.nodes.slice(0,3).map(n=>[n.target,n.failureSummary])])
        }""")
        assert not errors,(name,errors)


def measure(page):
    """@brief Exercise simulated Deck input, fallback, sample validation and medians, including P95."""
    page.locator('#measureTab').click()
    audit(page,'measure')
    page.locator('#signal').focus()
    page.keyboard.press('Space')
    expect(page.locator('#counter')).to_have_text('1 press')
    expect(page.locator('#signal')).to_have_class('lit')
    page.keyboard.press('Space')
    expect(page.locator('#counter')).to_have_text('1 press')
    until(page,"!$('signal').classList.contains('lit')")
    page.evaluate("""()=>{
        window.buttonA=false
        Object.defineProperty(navigator, 'getGamepads', {value:()=>
            [{connected:true,mapping:'standard',axes:[],buttons:[{pressed:window.buttonA}]}],configurable:true})
    }""")
    expect(page.locator('#signalState')).to_have_text('Gamepad detected')
    until(page,'performance.now()-measuring.last>=1050')
    page.evaluate('window.buttonA=true')
    expect(page.locator('#counter')).to_have_text('2 presses')
    until(page,'performance.now()-measuring.last>=1050')
    expect(page.locator('#counter')).to_have_text('2 presses')
    page.evaluate('delete navigator.getGamepads')
    expect(page.locator('#signalState')).to_have_text('Waiting for a gamepad')
    page.locator('#signal').click()
    expect(page.locator('#counter')).to_have_text('3 presses')
    a,b=page.locator('#runA'),page.locator('#runB')
    a.fill('19 20 18,20,19')
    b.fill('14,15,14,14,16')
    expect(page.locator('#valueA')).to_have_text('79.2 ms median')
    expect(page.locator('#valueB')).to_have_text('58.3 ms median')
    expect(page.locator('#comparison')).to_contain_text('20.8 ms faster')
    b.fill('20 20 20 20 20')
    expect(page.locator('#comparison')).to_contain_text('4.2 ms slower')
    b.fill('19,19,19,20,21,18')
    expect(page.locator('#comparison')).to_contain_text('less than one camera frame')
    a.fill(' '.join(str(x) for x in range(1,21)))
    expect(page.locator('#valueA')).to_have_text('43.8 ms median')
    expect(page.locator('#noteA')).to_contain_text('P95 79.2 ms')
    page.locator('#phoneRate').select_option('120')
    expect(page.locator('#valueA')).to_have_text('87.5 ms median')
    expect(page.locator('#noteA')).to_contain_text('P95 158.3 ms')
    for invalid in ('24.3','1e2','-2','241','12, ,4',' 1'*201,'<img>'):
        a.fill(invalid)
        expect(a).to_have_attribute('aria-invalid','true')
        expect(page.locator('#valueA')).to_have_text('—')
        expect(page.locator('#comparison')).not_to_contain_text('faster')
    page.locator('#phoneRate').select_option('240')
    a.fill('')
    b.fill('')
    expect(a).to_have_attribute('aria-invalid','false')
    expect(page.locator('#noteA')).to_contain_text('one count per press')
    print('Live target, edge-triggered A, key and pointer, frame counts and P95 passed')


def app(browser, software=False):
    """@brief Load a single local document, intercepting and failing unexpected requests."""
    page=browser.new_page(viewport={'width':1440,'height':960},color_scheme='dark',reduced_motion='reduce')
    page.set_default_timeout(15000)
    page.add_init_script(path=ROOT / 'node_modules/axe-core/axe.min.js')
    if software:
        page.add_init_script("""const get=HTMLCanvasElement.prototype.getContext
          HTMLCanvasElement.prototype.getContext=function(id,...args){
            return id==='webgl2'?null:get.call(this,id,...args)
          }""")
    errors=[]
    page.on('pageerror',lambda msg:errors.append(str(msg)))
    page.on('console',lambda msg:errors.append(msg.text) if msg.type=='error' else None)
    def handler(route):
        """@brief Only supply the exact generated HTML in memory."""
        if route.request.url == LOCATION:
            return route.fulfill(path=HTML)
        errors.append('Unexpected external resource')
        return route.abort()
    page.route('**/*',handler)
    page.goto(LOCATION)
    until(page, "typeof sim !== 'undefined' && sim.frame===0")
    assert not errors, errors
    if software:
        assert page.locator('#standard').get_attribute('width')=='432'
        page.keyboard.down('ArrowRight')
        until(page, 'sim.shift>0')
        page.keyboard.up('ArrowRight')
        until(page, 'sim.shift===0 && coast===0')
        assert not errors,errors
        page.close()
        print('Software-only fallback handles stick motion and release')
        return
    compare_native(page)
    audit(page,'lab')
    page.get_by_role('button', name='Play a turn').click()
    until(page, 'sim.count > 4')
    expect(page.locator('#normalValue')).not_to_have_text('0.00°')
    page.get_by_role('button',name='Stop',exact=True).click()
    page.locator('#response').select_option('slow')
    page.locator('#tuning').select_option('tuned')
    expect(page.locator('#preset')).to_contain_text('38 ms')
    page.locator('#tuning').select_option('gentle')
    expect(page.locator('#preset')).to_contain_text('16 ms')
    page.locator('#response').select_option('inverted')
    page.get_by_role('radio',name='120 fps').check()
    page.keyboard.press('Tab')
    page.locator('#play').focus()
    page.keyboard.down('ArrowLeft')
    until(page, 'sim.after > sim.before && sim.shift<0')
    page.keyboard.up('ArrowLeft')
    until(page, 'coast===0 && sim.shift===0')
    page.get_by_role('button',name='Test a flash').click()
    until(page, "document.querySelectorAll('.flashing .pulse').length===2")
    until(page, "document.querySelectorAll('.flashing .pulse').length===0")
    report=page.locator('#routeFile')
    report.set_input_files(dict(name='tiny.txt',mimeType='text/plain',buffer=b'unexpected file'))
    expect(page.locator('#routeNote')).to_contain_text('Choose a route')
    report.set_input_files(dict(name='route-1234.txt',mimeType='text/plain',buffer=ROUTE_SAMPLE))
    expect(page.locator('#routeNote')).to_contain_text('20/20 replies')
    expect(page.locator('#frameAge')).to_have_text('68 ms')
    page.locator('#response').select_option('match')
    page.get_by_role('button',name='Upscaling').click()
    expect(page.locator('#neuralScore')).to_contain_text('dB')
    assert page.evaluate('images.neural.score>images.linear.score')
    score=page.locator('#neuralScore').inner_text()
    print('Learned luma score for the illustrative scene',score)
    audit(page,'upscale')
    page.locator('#method').select_option('source')
    expect(page.locator('#baseScore')).to_have_text('Reference')
    page.get_by_role('radio',name='4×').check()
    page.locator('#reveal').focus()
    page.keyboard.press('End')
    expect(page.locator('#reveal')).to_have_value('100')
    page.keyboard.press('Home')
    expect(page.locator('#reveal')).to_have_value('0')
    page.locator('#method').select_option('cubic')
    page.get_by_role('radio',name='Fit').check()
    page.locator('#reveal').evaluate("""e=>{e.value=50;e.dispatchEvent(new Event('input'))}""")
    measure(page)
    for w in (320,375,390,480,510,511,651,720,790,1280):
        page.set_viewport_size({'width':w,'height':800})
        page.locator('#measureTab').click()
        audit(page,'measure-mobile' if w==390 else 'measure-'+str(w))
        page.get_by_role('button',name='Upscaling').click()
        audit(page,'upscale-mobile' if w==390 else 'upscale-'+str(w))
        page.get_by_role('button',name='Camera',exact=True).click()
        audit(page,'lab-mobile' if w==390 else 'lab-'+str(w))
    page.emulate_media(color_scheme='light')
    audit(page,'lab-light')
    page.locator('#measureTab').click()
    audit(page,'measure-light')
    assert not errors,errors
    page.close()
    print('Offline lab passed three views, keyboard, route files, color schemes and screen sizes')


if __name__=='__main__':
    SHOTS.mkdir(exist_ok=True,parents=True)
    with sync_playwright() as p, p.chromium.launch(executable_path=shutil.which('chromium')) as b:
        app(b)
        app(b,True)
