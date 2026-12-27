#!/usr/bin/env python3
"""@file
@brief Play the single-file guide offline and verify all recordings, chapters and pause points.
"""
from pathlib import Path
import shutil
import time
from playwright.sync_api import expect, sync_playwright

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'cmake-build-suncat'
SHOTS = OUT / 'screens'
PAGE = 'https://setup-guide.invalid/'


def until(page, expression, arg=None):
    """@brief Poll from the test runner without weakening the document's inline script policy."""
    expiry=time.monotonic()+28
    while time.monotonic() < expiry:
        if page.evaluate(expression,arg):
            return
        page.wait_for_timeout(55)
    raise AssertionError((expression,page.evaluate('[movie,chapter,gate,video.currentTime,video.paused,failed]')))


def audit(page, name, width, height, axe=False):
    """@brief Require usable controls, bounded content, and selected automated accessibility checks."""
    page.set_viewport_size({'width': width, 'height': height})
    page.evaluate('document.fonts.ready')
    assert page.evaluate('document.documentElement.scrollWidth<=innerWidth'), name
    assert page.evaluate('video.videoWidth===(movie===2?1600:1440) && video.videoHeight===900 && !failed && !video.error'), name
    assert page.locator('nav [aria-pressed=true]').count()==1
    assert page.evaluate('Array.from(document.querySelectorAll("nav button")).every(el=>el.scrollWidth<=el.clientWidth+1)'), name
    assert page.locator('#toggle').bounding_box()['width'] >= 35
    assert page.locator('#seek').bounding_box()['width'] >= 30
    page.mouse.move(1, 1)
    page.screenshot(path=SHOTS / (name+'.png'), full_page=True)
    if axe:
        errors=page.evaluate("""async () => {
            const res=await axe.run(document, {runOnly:{type:'tag',values:
                ['wcag2a','wcag2aa','wcag21a','wcag21aa','wcag22aa']}})
            return res.violations.map(v=>[v.id,v.nodes.slice(0,2).map(n=>[n.target,n.failureSummary])])
        }""")
        assert not errors,(name,errors)


def sweep(page, count):
    """@brief Exercise real-time media callbacks, including the final natural end of the recording."""
    video = page.locator('#video')
    toggle = page.locator('#toggle')
    page.locator('#speed').select_option('2')
    if not page.locator('#stepMode').is_checked():
        page.locator('.mode').click()
    for i in range(count):
        assert page.evaluate('chapter') == max(0, i-1)
        toggle.click()
        expect(page.locator('#position')).to_have_text(f'{i+1} of {count}')
        if i+1<count:
            until(page,'i => gate===i && video.paused && !video.seeking',arg=i+1)
            expect(toggle).to_have_attribute('aria-label','Play next step')
            delta=video.evaluate('(v,i)=>current().steps[i][0]-v.currentTime',i+1)
            assert 0 < delta < .16, (i,delta)
        else:
            until(page,'video.ended')
            expect(toggle).to_have_attribute('aria-label','Replay')
            expect(page.locator('#time')).to_have_text(page.locator('#duration').inner_text())
    print('Playback and all pause points passed for',count,'steps')


def offline_page(browser, fragment=""):
    """@brief Supply precisely one local document and block every external fetch."""
    page=browser.new_page(viewport={'width':1480,'height':1024},color_scheme='dark',offline=True)
    page.set_default_timeout(18000)
    page.add_init_script(path=ROOT/'node_modules/axe-core/axe.min.js')
    errors=[]
    page.on('pageerror',lambda error:errors.append(str(error)[:150]))
    page.on('console',lambda msg:errors.append(msg.text[:150]) if msg.type=='error' else None)
    def route(request):
        """@brief Serve the self-contained file directly in memory, including the compressed videos."""
        if request.request.url==PAGE:
            return request.fulfill(path=OUT/'Suncat-Setup-Guide.html')
        errors.append('Unexpected external resource')
        return request.abort()
    page.route('**/*',route)
    page.goto(PAGE+fragment)
    return page, errors


def verify(browser):
    """@brief Check the original onboarding and WireGuard paths with the complete offline bundle."""
    page, errors=offline_page(browser)
    until(page,'video.readyState>=2')
    assert not errors,errors
    assert page.locator('#transcript li').count()==14
    audit(page,'guide',1480,1024,True)
    for width in (320,390,480,650,760,901,1024,1280,1366):
        audit(page,'guide-'+str(width),width,800 if width<1280 else 768,width==390)
    page.evaluate('window.scrollTo(0,0)')
    assert page.evaluate("get('toggle').getBoundingClientRect().bottom < innerHeight")
    sweep(page,7)
    page.locator('#wire').click()
    until(page,'movie===1 && video.readyState>=2 && video.duration<23')
    assert page.locator('#transcript li').count()==6
    page.emulate_media(color_scheme='light')
    audit(page,'guide-wire',1344,900,True)
    sweep(page,6)
    page.locator('#resumeSetup').click()
    until(page,'movie===0 && video.readyState>=2 && !video.seeking && video.currentTime>23')
    expect(page.locator('#chapterTitle')).to_have_text('Create a local login')
    page.locator('.mode').click()
    expect(page.locator('#stepMode')).not_to_be_checked()
    page.locator('#next').click()
    expect(page.locator('#chapterTitle')).to_have_text('Pair in Moonlight')
    page.locator('#back').click()
    expect(page.locator('#chapterTitle')).to_have_text('Create a local login')
    page.locator('#chapters button').last.click()
    expect(page.locator('#chapterTitle')).to_have_text('Set up a shortcut')
    page.set_viewport_size({'width':390,'height':800})
    page.locator('summary').click()
    page.locator('#transcript button').nth(2).click()
    assert page.evaluate("get('player').getBoundingClientRect().top>=0")
    expect(page.locator('#chapterTitle')).to_have_text('Connect Tailscale')
    page.locator('#video').click()
    until(page,'video.paused')
    page.locator('#seek').focus()
    page.keyboard.press('Home')
    until(page,'video.currentTime===0')
    expect(page.locator('#chapterTitle')).to_have_text('Prepare the PC')
    assert not errors,errors
    page.close()
    verify_display(browser)
    print('All three recordings, both themes, chapter and transcript controls passed offline.')


def verify_display(browser):
    """@brief Verify the wide Session recording, the device-specific guidance and switching back to a prior clip."""
    page, errors=offline_page(browser,'#virtual-display')
    until(page,'movie===2 && video.readyState>=2 && video.duration===64')
    expect(page.locator('#panel')).to_have_attribute('aria-pressed','true')
    expect(page.locator('#chapterTitle')).to_have_text('Keep a way back in')
    expect(page.locator('#instruction')).to_contain_text('Windows App')
    expect(page.locator('#transcript li')).to_have_count(10)
    expect(page.locator('#resumeSetup')).not_to_be_visible()
    audit(page,'guide-display',1440,950,True)
    page.emulate_media(color_scheme='light')
    for width in (320,375,390,420,480,650,651,690,760,901,1101,1280):
        audit(page,'guide-display-'+str(width),width,800,width in (320,760))
    page.locator('#chapters button').nth(2).click()
    expect(page.locator('#instruction')).to_contain_text('1280 × 800 at 60 Hz')
    page.locator('#wire').click()
    until(page,'movie===1 && video.readyState>=2 && video.duration<23')
    page.locator('#panel').click()
    until(page,'movie===2 && video.readyState>=2 && video.duration===64')
    sweep(page,10)
    expect(page.locator('#resumeSetup')).not_to_be_visible()
    page.locator('#full').click()
    until(page,'movie===0 && video.readyState>=2 && video.duration>65')
    expect(page.locator('#chapterTitle')).to_have_text('Prepare the PC')
    expect(page.locator('#stepMode')).to_be_checked()
    assert not errors,errors
    page.close()


if __name__=='__main__':
    SHOTS.mkdir(exist_ok=True,parents=True)
    with sync_playwright() as p, p.chromium.launch(executable_path=shutil.which('chromium')) as browser:
        verify(browser)
