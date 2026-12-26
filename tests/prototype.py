"""Run with python tests/prototype.py and Playwright with system Chromium."""
from shutil import which
from playwright.sync_api import sync_playwright, expect

with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path=which("chromium"))
    for width in (360, 1280):
        page = browser.new_page(viewport={"width": width, "height": 800})
        errors = []
        page.on("pageerror", lambda error: errors.append(str(error)))
        page.goto("http://127.0.0.1:8123/")
        view = page.locator("#view")
        for tab, heading in zip(["Calendar", "Phone agenda", "Ticket"],
                                ["Asha Patel", "No visits assigned", "Awaiting intake"]):
            page.get_by_role("button", name=tab, exact=True).click()
            expect(view).to_contain_text(heading)
        for checkpoint in [
            "Log leaking AC", "Triage", "Book Asha · Mon", "Booked", "En route",
            "On site", "Reserve one valve", "Book Asha · Tue", "Visit 2",
            "Arrive for repair", "Install valve", "75 min total", "Resolved",
            "1 ticket · 2 visits · 0 invoice", "INV-41 · Balance ₹1,180",
        ]:
            expect(view).to_contain_text(checkpoint)
            assert page.evaluate("document.body.scrollWidth <= innerWidth")
            view.get_by_role("button").click()
        expect(view).to_contain_text("1 ticket · 2 visits · 1 invoice")
        expect(view).to_contain_text("INV-41 · Balance ₹680")
        expect(view.locator("li")).to_have_count(15)
        page.get_by_text("Restart").click()
        expect(view).to_contain_text("0 ticket · 0 visits · 0 invoice")
        assert not errors, errors
        page.close()
        print(width, "px journey passed")
    browser.close()
