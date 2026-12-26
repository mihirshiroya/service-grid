from playwright.sync_api import sync_playwright, expect
from shutil import which

with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path=which("chromium"))
    page = browser.new_page()
    with page.expect_response("http://127.0.0.1:5082/api/status") as request:
        page.goto("http://127.0.0.1:5082/")
    assert request.value.status == 200
    expect(page.get_by_role("status")).to_have_text("API online")
    expect(page.get_by_text("Sign in with Microsoft", exact=False)).to_be_visible()

    # Deterministic browser fixture. Real cookies, permissions and PostgreSQL
    # membership boundaries are tested separately in tests/Isolation.
    companies = [
        {"companyId": "a", "name": "Orchid", "role": "Administrator"},
        {"companyId": "b", "name": "Maple", "role": "Technician"},
    ]
    selected = ["a"]

    def workspace(route):
        path = route.request.url.split("/api/v1/")[1]
        if path == "workspace":
            route.fulfill(json={"companies": companies, "selected": selected[0]})
        elif path == "settings":
            route.fulfill(json={"displayName":"Orchid","legalName":"Orchid Ltd","support":"help@example.invalid","accent":"#ffffff","timezone":"Asia/Kolkata","logo":None,"hours":{},"holidays":[],"version":1})
        elif path == "employees":
            assert selected[0] == route.request.headers["x-company-id"] == "a"
            route.fulfill(json=[{"id": "orchid-only", "role": "Manager", "active": True, "version": 1}])
        elif path == "session/csrf":
            route.fulfill(json={"token": "fixture"})
        elif path == "session/company":
            assert route.request.headers["x-csrf-token"] == "fixture"
            selected[0] = route.request.post_data_json["companyId"]
            route.fulfill(status=204)
        else:
            route.abort()

    page.route("**/api/v1/**", workspace)
    page.reload()
    expect(page.get_by_text("orchid-only", exact=False)).to_be_visible()
    page.get_by_text("Company settings and branding").click()
    expect(page.get_by_role("heading", name="Email preview")).to_be_visible()
    expect(page.get_by_text("Orchid Ltd · Sample invoice", exact=False)).to_be_visible()
    expect(page.locator("app-branding strong").first).to_have_css("color", "rgb(0, 0, 0)")
    subject = page.get_by_label("Microsoft subject ID")
    subject.fill("draft")
    page.once("dialog", lambda dialog: dialog.dismiss())
    page.get_by_role("button", name="Maple").click()
    expect(subject).to_have_value("draft")
    page.once("dialog", lambda dialog: dialog.accept())
    page.get_by_role("button", name="Maple").click()
    expect(page.get_by_role("heading", name="Maple")).to_be_visible()
    expect(page.get_by_text("orchid-only", exact=False)).to_have_count(0)
    expect(subject).to_have_count(0)
    page.get_by_role("button", name="Orchid").click()
    expect(subject).to_have_value("")
    browser.close()
