"""Run after BuildWebsite.ps1 with Python Playwright and Chromium installed."""
from hashlib import sha256
from pathlib import Path
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parents[1]
site = root / "Website"
out = root / "App" / "obj"
out.mkdir(exist_ok=True, parents=True)
errors = []
with sync_playwright() as pw:
    browser = pw.chromium.launch()
    page = browser.new_page(reduced_motion="reduce")
    page.set_default_timeout(5000)
    page.on("pageerror", lambda exc: errors.append(str(exc)))
    # Chromium hands the EXE request off to its download manager. Verify its bytes below.
    def failed(req):
        if req.url == (site / "RobAFK.exe").as_uri() and req.failure == "net::ERR_ABORTED":
            return
        errors.append((req.url, req.failure))
    page.on("requestfailed", failed)
    page.goto((site / "index.html").as_uri())
    page.evaluate("document.fonts.ready")
    assert page.evaluate("document.getAnimations().length===0")
    for w in [320, 355, 356, 375, 390, 414, 470, 471, 660, 710, 711, 768, 860, 861, 1024, 1280, 1440, 1920]:
        page.set_viewport_size({"width":w, "height":850})
        assert page.evaluate("document.documentElement.scrollWidth") == w, w
        assert page.evaluate("""[...document.querySelectorAll('button, a, h1, h2, .selector')].every(
          el => el.scrollWidth <= el.clientWidth + (el.matches('.download') ? 3 : 1)
          || getComputedStyle(el).display==='inline')"""), w
    print("PASS widths from 320 to 1920 and reduced motion")
    for w in [1280,390]:
        page.set_viewport_size({"width":w,"height":850})
        page.goto((site / "index.html").as_uri())
        page.evaluate("document.fonts.ready")
        page.screenshot(path=out / f"winter-site-{w}.png")
        page.click("#weather")
        assert not page.is_visible(".flakes")
        page.click("#weather")
        assert page.is_visible(".flakes")
        if w < 711:
            page.click("#menu")
        page.click("nav a[href='#features']")
        views = set()
        for tab in page.get_by_role("tab").all():
            tab.click()
            assert tab.get_attribute("aria-selected") == "true"
            for btn in page.locator("#views button").all():
                btn.click()
                views.add(page.locator("#screen").evaluate("async img => { await img.decode(); return img.src }"))
                assert btn.get_attribute("aria-pressed") == "true"
                assert page.evaluate("document.documentElement.scrollWidth") == w
            if tab.get_attribute("id") == "prices":
                page.screenshot(path=out / f"tour-{w}.png")
        page.focus("#visuals")
        page.keyboard.press("ArrowRight")
        assert page.get_attribute("#farming", "aria-selected") == "true"
        page.click(".version")
        assert page.is_visible("details#winter img")
        views.add(page.locator("#winter img").evaluate("async img => { await img.decode(); return img.src }"))
        assert len(views) == 17
        for btn in page.locator(".demo").all():
            btn.click()
            page.keyboard.press("F5")
            assert page.inner_text("#start span") == "Pause"
            page.screenshot(path=out / f"demo-{w}.png")
            page.click("#start")
            assert page.inner_text("#start span") == "Resume"
            page.keyboard.press("F9")
            assert not page.is_visible("#route")
            page.keyboard.press("F8")
            assert page.inner_text("#status") == "Ready to start"
            page.keyboard.press("Escape")
            page.wait_for_selector("dialog",state="hidden")
        print("PASS",w,"px, all 17 screenshots, navigation, snow and keyboard demo")
    page.clock.install()
    page.locator(".demo").first.click()
    page.click("#start")
    page.clock.run_for(10000)
    assert page.inner_text("#status") == "Harvest complete"
    assert page.locator(".done").count() == 6
    page.click(".close")
    with page.expect_download() as download:
        page.click(".download")
    file = download.value
    assert file.suggested_filename == "RobAFK.exe"
    assert sha256(file.path().read_bytes()).digest() == sha256((site/"RobAFK.exe").read_bytes()).digest()
    assert not errors, errors
    print("PASS full cycle and matching Windows download")
    browser.close()
