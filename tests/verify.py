"""Portable checks only; Windows/Game Bar validation must be done separately."""
from pathlib import Path
import os
import sys
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / 'YummyGameBar'


def verify_project():
    for pattern in ('*.xaml', '*.csproj', '*.appxmanifest', '*.xml'):
        for file in APP.rglob(pattern):
            ET.parse(file)
    ET.parse(ROOT / 'NuGet.Config')
    project = ET.parse(APP / 'YummyGameBar.csproj')
    ns = {'m': 'http://schemas.microsoft.com/developer/msbuild/2003'}
    for tag in ('Compile', 'Page', 'ApplicationDefinition', 'Content', 'AppxManifest'):
        for node in project.findall(f'.//m:{tag}', ns):
            rel = node.attrib['Include'].replace('\\', '/')
            assert list(APP.glob(rel)), f'Missing project input: {rel}'
    manifest = (APP / 'Package.appxmanifest').read_text(encoding='utf-8')
    assert '<PinningSupported>true</PinningSupported>' in manifest
    assert 'Id="YummyPlayer"' in manifest
    for rel in re.findall(r'(?:Logo|Image)="(Assets\\[^\"]+)"', manifest):
        assert (APP / rel.replace('\\', '/')).is_file(), rel
    code = (APP / 'PlayerPage.xaml.cs').read_text(encoding='utf-8')
    xaml = ET.parse(APP / 'PlayerPage.xaml')
    for element in xaml.iter():
        for event in ('Click', 'KeyDown'):
            if event in element.attrib:
                assert re.search(r'\b' + element.attrib[event] + r'\s*\(', code)
    print('PASS: XML/XAML, package assets, project inputs and event bindings')


def verify_player():
    from playwright.sync_api import sync_playwright
    script = (APP / 'Scripts/focus-player.js').read_text(encoding='utf-8')
    with sync_playwright() as p:
        options = {'headless': True, 'args': ['--no-sandbox']}
        if os.environ.get('CHROMIUM_EXECUTABLE'):
            options['executable_path'] = os.environ['CHROMIUM_EXECUTABLE']
        browser = p.chromium.launch(**options)
        page = browser.new_page(viewport={'width': 960, 'height': 640})
        page.set_content('''<html><head></head><body style="margin: 0; background: red">
          <div id="shell" style="transform: translate(20px, 10px); overflow: hidden">
            <p id="other">Page controls</p>
            <iframe id="player" style="width: 640px; height: 360px" srcdoc="<p>Player</p>"></iframe>
          </div>
          <iframe id="small" style="width: 180px; height: 100px"></iframe>
          <iframe id="hidden" style="display:none;width:900px;height:500px"></iframe>
          </body></html>''')
        page.wait_for_function("document.querySelector('#player').contentDocument?.readyState === 'complete'")
        page.evaluate('''() => {
          window.originalPlayer = document.querySelector('#player');
          window.originalShellStyle = document.querySelector('#shell').getAttribute('style');
          window.originalBodyStyle = document.body.getAttribute('style');
          originalPlayer.contentWindow.__playbackSentinel = 42;
        }''')
        assert page.evaluate(script) == 'focused'
        assert page.locator('[data-yummy-gamebar-player]').get_attribute('id') == 'player'
        assert page.evaluate("getComputedStyle(document.querySelector('#other')).visibility") == 'hidden'
        assert page.evaluate("document.querySelector('#player') === originalPlayer")
        assert page.evaluate('originalPlayer.contentWindow.__playbackSentinel') == 42
        bounds = page.locator('#player').bounding_box()
        assert abs(bounds['x']) < 1 and abs(bounds['y']) < 1, bounds
        assert bounds['width'] == 960 and bounds['height'] == 640, bounds
        assert page.evaluate(script) == 'restored'
        assert page.evaluate("document.querySelector('#shell').getAttribute('style') === originalShellStyle")
        assert page.evaluate('document.body.getAttribute("style") === originalBodyStyle')
        assert page.evaluate('originalPlayer.contentWindow.__playbackSentinel') == 42
        assert page.locator('[data-yummy-gamebar-player]').count() == 0
        assert page.evaluate("getComputedStyle(document.querySelector('#other')).visibility") == 'visible'
        page.set_content('<body><iframe style="display:none;width:900px;height:500px"></iframe></body>')
        assert page.evaluate(script) == 'missing'
        page.set_content('<body><video style="width:640px;height:360px"></video></body>')
        assert page.evaluate(script) == 'focused'
        assert page.locator('video[data-yummy-gamebar-player]').count() == 1
        assert page.evaluate(script) == 'restored'
        browser.close()
    print('PASS: Chromium player selection, viewport fit, iframe identity/state, style restoration, empty page and video')


if __name__ == '__main__':
    verify_project()
    if '--static-only' not in sys.argv:
        verify_player()
