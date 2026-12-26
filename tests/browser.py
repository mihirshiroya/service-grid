from playwright.sync_api import sync_playwright, expect
from shutil import which

with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path=which("chromium"))
    page = browser.new_page()
    with page.expect_response("http://127.0.0.1:5082/api/status") as request:
        page.goto("http://127.0.0.1:5082/")
    assert request.value.status == 200
    expect(page.get_by_role("status")).to_have_text("API online")
    browser.close()
