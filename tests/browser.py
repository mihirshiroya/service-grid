from os import environ
from playwright.sync_api import sync_playwright, expect
from shutil import which


def audit(page):
    script = environ.get("SG_AXE_PATH")
    if not script:
        return
    if not page.evaluate("() => !!window.axe"):
        page.add_script_tag(path=script)
    violations = page.evaluate("""async () => {
        const result = await axe.run({runOnly: {type: 'tag', values: [
            'wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'
        ]}});
        return result.violations.map(v => [v.id, v.nodes.map(n => n.target)]);
    }""")
    assert not violations, violations


with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path=which("chromium"))
    page = browser.new_page()
    with page.expect_response("http://127.0.0.1:5082/api/status") as request:
        page.goto("http://127.0.0.1:5082/")
    assert request.value.status == 200
    expect(page.get_by_role("status")).to_have_text("API online")
    expect(page.get_by_text("Sign in with Microsoft", exact=False)).to_be_visible()
    audit(page)

    # Deterministic browser fixture. Real cookies, permissions and PostgreSQL
    # membership boundaries are tested separately in tests/Isolation.
    companies = [
        {"companyId": "a", "name": "Orchid", "role": "Administrator"},
        {"companyId": "b", "name": "Maple", "role": "Technician"},
    ]
    selected = ["a"]

    punches = []
    technicians = [{"employee":"tech-id","version":0,"schedule":None,"leave":[]}]
    tickets = []
    entries = [dict(id="call",kind="Connected",body="Customer confirmed AC leak",ticketId="1",tenantId="a",position=2)]
    jobs = [dict(ticketId="job",reference="SG-0042",issue="Leak",skills="HVAC",
                 duration=60,ticketVersion=2,visit=None)]
    attempts = []
    field_attempts = []

    def workspace(route):
        path = route.request.url.split("/api/v1/")[1]
        if path == "workspace":
            route.fulfill(json={"companies": companies, "selected": selected[0]})
        elif path=="maintenance/pending":
            route.fulfill(json=[dict(id="test",reference="SG-0088",state="New",due="2027-01-01")])
        elif path == "automation":
            route.fulfill(json={"plans":[dict(id="p",description="Filter service",preview=["2027-02-28","2027-03-31"],paused=False)],"alerts":[dict(id="a",ticketId="SG-42",stage="Warning",target="Resolution")]})
        elif path.startswith("reports/visits"):
            route.fulfill(json={"metric":"visits","total":3,"zone":"Asia/Kolkata","from":"2026-01-01","through":"2026-01-07","cutoff":"2026-01-07T12:00:00Z","rows":[dict(id=str(n),technician=t,minutes=n,value=1,label="Completed") for t,n in [("abc",15),("abc",30),("def",50)]]})
        elif path.startswith("reports/cash"):
            assert route.request.headers["x-company-id"]=="a"
            if "csv=true" in path:
                assert "cutoff=" in path and "from=2026-01-01" in path
                route.fulfill(body="Value\r\n1062\r\n",content_type="text/csv")
            else:
                route.fulfill(json={"metric":"cash","total":1062,"zone":"Asia/Kolkata","from":"2026-01-01","through":"2026-01-07","cutoff":"2026-01-07T12:00:00Z","rows":[dict(id="sample",label="Payment",value=1062)]})
        elif path == "pilot/metrics":
            route.fulfill(json=dict(booked=3,completed=2,backlog=4,sameDay=1,percent=50,medianMinutes=23,timezone="Asia/Kolkata",**{"from":"2026-01-01","through":"2026-01-07"}))
        elif path == "imports/customers/preview":
            route.fulfill(json=dict(total=2,ready=1,duplicates=1,invalid=0,rows=[dict(row=3,source="B",result="Contact exists")]))
        elif path=="billing/gateway":
            route.fulfill(json=[dict(kind="payment.captured",entity="test-ref",amountPaise=50000,recorded="2026-01-02")])
        elif path=="billing":
            route.fulfill(json={"jobs":[],"accounts":[]})
        elif path=="stock":
            route.fulfill(json={"items":[dict(id="a",sku="Valve",warehouse="North",available=2,onHand=5,reserved=3,frozen=True)],"ledger":[dict(stockId="a",units=4,held=2),dict(stockId="other",units=30,held=4)]})
        elif path == "me/followups":
            route.fulfill(json=[])
        elif path == "me/visits":
            route.fulfill(json=[] if len(field_attempts)>1 else [dict(id="field",version=3,startsAt="2026-06-01T04:00:00Z",endsAt="2026-06-01T05:00:00Z",status="On site",address="North Road",details=dict(contact="Maya",phone="123",issue="Leaking AC"),parts="Valve",instructions="Side entrance")])
        elif path == "me/visits/field/transitions":
            field_attempts.append((route.request.headers["idempotency-key"],route.request.post_data_json))
            if len(field_attempts)==1:
                route.abort("internetdisconnected")
            else:
                route.fulfill(json={"id":"field"})
        elif path in ("attendance", "attendance/me"):
            route.fulfill(json={"timezone":"Asia/Kolkata","records":punches})
        elif path == "attendance/review":
            route.fulfill(json={"missing":[],"edits":[]})
        elif path == "attendance/punches":
            assert selected[0] == "b"
            if route.request.post_data_json["action"] == "In":
                punches.append({"id":"p","employee":"t","punchedIn":"2026-01-02T20:30:00Z","punchedOut":None})
            else:
                punches[0]["punchedOut"]="2026-01-02T21:00:00Z"
            route.fulfill(json={"id":"p"})
        elif path == "technicians":
            assert selected[0] in ("a","m")
            route.fulfill(json={"timezone":"Asia/Kolkata","staff":technicians})
        elif path == "technicians/tech-id":
            plan = route.request.post_data_json["schedule"]
            assert plan["shifts"][0]["start"] == "09:00:00"
            technicians[0].update(schedule=plan,version=1)
            route.fulfill(json={"id":"tech-id"})
        elif path.startswith("dispatch?"):
            assert selected[0] in ("a","m")
            route.fulfill(json=dict(timezone="Asia/Kolkata",start="2030-01-01",
                days=7 if "days=7" in path else 1,staff=[{"id":"t","name":"Dev"}],jobs=jobs))
        elif path in ("tickets/job/visits","visits/v"):
            assert route.request.headers["x-company-id"]=="a"
            data=route.request.post_data_json
            attempts.append(data)
            if len(attempts)==5:
                route.fulfill(status=412,json={"title":"Stale visit"})
            elif len(attempts)==1:
                route.fulfill(status=409,json={"title":"Taken"})
            else:
                jobs[0].update(ticketVersion=3,visit=dict(data,id="v",version=1,reassignReason="Approved leave" if len(attempts)==2 else None))
                route.fulfill(status=201 if len(attempts)==2 else 200,json={"visit":jobs[0]["visit"],"ticketVersion":3})
        elif path.startswith("availability?") and "futureOnly=true" in path:
            route.fulfill(json=[dict(employee="t",name="Dev",reason=None,
                windows=[dict(start="2030-01-01T04:30:00Z",end="2030-01-01T07:00:00Z")]),
                dict(employee="u",name="Asha",reason="Approved leave",windows=[])])
        elif path.startswith("availability?"):
            route.fulfill(json=[{"employee":"tech-id","name":"Asha","windows":[],"reason":"Approved leave"}])
        elif path.startswith("customers?"):
            route.fulfill(json=[{"customer":{"id":"c","name":"Lotus","contact":"Maya"},
                                 "sites":[{"id":"s","name":"South","address":"South Road"}]}])
        elif path == "sites/s/history":
            assert route.request.headers["x-company-id"]=="a"
            route.fulfill(json=[dict(id="existing",reference="SG-00012",issue="AC leak",state="Triaged",category="Repair",skills="HVAC",duration=75)])
        elif path == "tickets" and route.request.method == "POST":
            data = route.request.post_data_json
            assert data["siteId"] == "s" and data["customerId"] == "c"
            assert data["category"]=="Repair" and data["skills"]=="HVAC" and data["duration"]==75
            tickets.append(dict(data, tenantId="a", id="1", reference="SG-00001", address="South Road", state="New",
                                actions=["Triage","Cancel"], version=1, responseDue="2026-01-05T05:00:00Z",
                                policy='{"calendar":{"Timezone":"Asia/Kolkata"}}'))
            route.fulfill(json={"id":"1"})
        elif path.startswith("tickets?"):
            route.fulfill(json=tickets)
        elif path == "tickets/1":
            route.fulfill(json=tickets[0])
        elif path == "tickets/1/transitions":
            assert route.request.post_data_json["action"] == "Triage"
            tickets[0].update(state="Triaged",version=2,actions=["Cancel"])
            route.fulfill(json={"id":"1"})
        elif path == "tickets/1/evidence":
            route.fulfill(json=["photo"])
        elif path == "evidence/photo/grant":
            route.fulfill(json={"token":"test-only"})
        elif path == "evidence/photo":
            assert route.request.headers["x-evidence-grant"] == "test-only"
            route.fulfill(content_type="image/png",body=b"fixture")
        elif path == "tickets/1/deliveries":
            route.fulfill(json=[])
        elif path == "tickets/1/entries":
            if route.request.method == "GET":
                route.fulfill(json=entries)
            else:
                data = route.request.post_data_json
                entries.insert(0,{"id":"1","tenantId":"a","ticketId":"1","position":3,"kind":data["action"],"body":data["text"]})
                route.fulfill(json={"id":"1"})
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
    audit(page)
    shortcuts = page.get_by_role("navigation", name="Quick access")
    shortcuts.get_by_role("button", name="Inventory").press("Enter")
    expect(page.locator("#stock > summary")).to_be_focused()
    expect(page.get_by_text("Refresh inventory")).to_be_visible()
    page.locator("#stock > summary").press("Enter")
    shortcuts.get_by_role("button", name="Dispatch").click()
    expect(page.get_by_role("heading", name="Dispatch board")).to_be_focused()
    board=page.locator("app-dispatch")
    board.get_by_role("button",name="Week",exact=True).click()
    expect(board.locator("td")).to_have_count(7)
    board.get_by_role("button",name="Day",exact=True).click()
    expect(board.locator("td")).to_have_count(1)
    totals=board.get_by_label("Dispatch totals")
    expect(totals).to_contain_text("60 min requested")
    search=board.get_by_label("Search dispatch")
    search.fill("missing")
    expect(board.locator(".job")).to_have_count(0)
    search.fill("HVAC leak")
    board.get_by_label("Technician order").select_option("load")
    board.locator(".job").press("Enter")
    board.get_by_label("Dispatch area").fill("North")
    start = board.get_by_label("Visit start",exact=True)
    start.fill("2030-01-01T08:00")
    start.press("Alt+ArrowDown")
    calendar = page.get_by_role("dialog")
    expect(calendar).to_be_visible()
    audit(page)
    calendar.get_by_role("button", name="Next month").click()
    expect(calendar.get_by_label("Month",exact=True)).to_have_value("1")
    page.keyboard.press("Escape")
    expect(calendar).to_have_count(0)
    expect(start).to_be_focused()
    expect(start).to_have_value("2030-01-01T08:00")
    start.press("Alt+ArrowDown")
    calendar.get_by_role("button",name="2030-01-01").press("ArrowRight")
    expect(calendar.get_by_role("button",name="2030-01-02")).to_be_focused()
    calendar.get_by_role("button",name="2030-01-01").click()
    calendar.get_by_label("Hour",exact=True).select_option("09")
    calendar.get_by_role("button",name="Apply").click()
    expect(start).to_have_value("2030-01-01T09:00")
    board.get_by_label("Assign technician").select_option("t")
    expect(board.get_by_role("button",name="Confirm booking")).to_be_enabled()
    board.get_by_role("button",name="Confirm booking").press("Enter")
    expect(board.get_by_role("alert").filter(has_text="Slot unavailable")).to_be_visible()
    audit(page)
    expect(board.get_by_label("Dispatch area")).to_have_value("North")
    expect(board.get_by_label("Visit start")).to_have_value("2030-01-01T09:00")
    options=board.get_by_label("Available appointments")
    page.set_viewport_size({"width":360,"height":800})
    expect(options).to_be_visible()
    assert board.evaluate("el=>el.scrollWidth<=el.clientWidth")
    audit(page)
    page.set_viewport_size({"width":1280,"height":720})
    options.get_by_label("Compare openings").select_option("u")
    expect(options).to_contain_text("No fitting openings")
    expect(options).to_contain_text("Asha · Approved leave")
    options.get_by_label("Compare openings").select_option("t")
    options.get_by_role("button",name="2030-01-01 11:30",exact=False).click()
    expect(board).to_contain_text("Visit ends 2030-01-01 12:30")
    expect(board.get_by_role("button",name="Confirm booking")).to_be_focused()
    assert len(attempts)==1
    board.get_by_role("button",name="Find alternatives").click()
    expect(options).to_be_visible()
    board.get_by_label("Dispatch area").fill("South")
    expect(options).to_have_count(0)
    board.get_by_label("Dispatch area").fill("North")
    board.get_by_role("button",name="Find alternatives").click()
    expect(options).to_be_visible()
    start.fill("2030-01-01T09:30")
    expect(options).to_have_count(0)
    board.get_by_role("button",name="Find alternatives").click()
    board.get_by_role("button",name="2030-01-01 10:00",exact=False).click()
    board.get_by_role("button",name="Confirm booking").click()
    expect(board.get_by_text("Reassignment required",exact=False)).to_be_visible()
    board.get_by_role("button",name="Week",exact=True).click()
    expect(board.locator("td")).to_have_count(7)
    expect(totals).to_contain_text("60 min booked")
    search.fill("south")
    expect(board.locator(".slot")).to_have_count(0)
    expect(board.get_by_text("Reassignment required",exact=False)).to_be_visible()
    board.get_by_role("button",name="Clear filters").click()
    expect(search).to_have_value("")
    board.locator(".slot").drag_to(board.locator("td").nth(1))
    expect(board.get_by_label("Visit start")).to_have_value("2030-01-02T10:00")
    board.get_by_role("button",name="Cancel booking").click()
    expect(calendar.get_by_role("button",name="Cancel booking")).to_be_disabled()
    calendar.get_by_label("Reason for cancellation").fill("Customer unavailable")
    expect(calendar.get_by_role("button",name="Cancel booking")).to_be_enabled()
    calendar.get_by_role("button",name="Keep booking").click()
    board.get_by_role("button",name="Confirm move").click()
    expect(board.get_by_text("Reassignment required",exact=False)).to_have_count(0)
    assert len(attempts)==3 and attempts[-1]["visitVersion"]==1
    page.set_viewport_size({"width":390,"height":844})
    board.get_by_role("button",name="Agenda",exact=True).press("Enter")
    agenda=board.get_by_label("Visit agenda")
    expect(agenda).to_contain_text("2030-01-02 · 60 min booked")
    expect(agenda).to_contain_text("10:00 – 11:00 · Dev")
    assert board.evaluate("el=>el.scrollWidth<=el.clientWidth")
    audit(page)
    agenda.get_by_role("button").press("Enter")
    expect(board.get_by_label("Dispatch area")).to_be_focused()
    board.get_by_label("Visit start",exact=True).fill("2030-01-02T11:00")
    board.get_by_role("button",name="Confirm move").click()
    expect(agenda).to_contain_text("11:00 – 12:00")
    assert len(attempts)==4 and attempts[-1]["startsAt"]=="2030-01-02T05:30:00.000Z"
    agenda.get_by_role("button").click()
    board.get_by_role("button",name="Confirm move").click()
    expect(board).to_contain_text("Select the updated ticket")
    expect(board.get_by_role("button",name="Confirm move")).to_be_disabled()
    expect(options).to_have_count(0)
    board.get_by_role("button",name="Dismiss").click()
    with page.expect_request(lambda r: r.url.endswith("/dispatch?days=7")):
        board.get_by_role("button",name="Today",exact=True).click()
    board.get_by_role("button",name="Day",exact=True).click()
    expect(agenda).to_contain_text("No booked visits")
    board.get_by_role("button",name="Grid",exact=True).click()
    page.set_viewport_size({"width":1280,"height":720})
    team = page.locator("app-team")
    team.get_by_text("Profiles, shifts and leave").click()
    team.get_by_role("button", name="tech-id").click()
    team.get_by_label("Technician name").fill("Asha")
    team.get_by_label("Service areas, comma separated").fill("North")
    team.get_by_role("button",name="Add skill").click()
    team.get_by_label("Skill name").fill("HVAC")
    team.get_by_role("button",name="Add weekly shift").click()
    team.get_by_role("button",name="Save profile").click()
    expect(team.get_by_role("button",name="Asha")).to_be_visible()
    team.get_by_text("Check availability").click()
    team.get_by_label("Required skill").fill("HVAC")
    team.get_by_label("Service area",exact=True).fill("North")
    team.get_by_label("From date").fill("2026-01-02")
    team.get_by_label("Through date").fill("2026-01-03")
    team.get_by_role("button",name="Find windows").click()
    expect(team.get_by_text("Approved leave")).to_be_visible()
    audit(page)
    page.get_by_text("Company settings and branding").click()
    expect(page.get_by_role("heading", name="Email preview")).to_be_visible()
    expect(page.get_by_text("Orchid Ltd · Sample invoice", exact=False)).to_be_visible()
    audit(page)
    expect(page.locator("app-branding strong").first).to_have_css("color", "rgb(0, 0, 0)")
    page.get_by_label("Customer or ticket").fill("Lotus")
    page.get_by_role("button", name="Search", exact=True).click()
    page.get_by_role("button", name="Lotus · Maya").click()

    page.get_by_label("Issue", exact=True).fill("AC leak")
    expect(page.get_by_text("Possible duplicate",exact=False)).to_be_visible()
    expect(page.get_by_label("Category",exact=True)).to_have_value("")
    page.get_by_role("button",name="Use details from SG-00012").click()
    expect(page.get_by_label("Category",exact=True)).to_have_value("Repair")
    expect(page.get_by_label("Minutes",exact=True)).to_have_value("75")
    expect(page.get_by_label("Issue",exact=True)).to_have_value("AC leak")
    audit(page)
    page.get_by_role("button",name="Log ticket").click()
    drawer = page.locator("aside")
    expect(drawer).to_contain_text("South Road")
    expect(page.get_by_role("dialog", name="Ticket details")).to_be_visible()
    with page.expect_download() as photo:
        drawer.get_by_text("Download photo 1").click()
    assert photo.value.suggested_filename == "photo.png"
    drawer.get_by_role("combobox").select_option("Triage")
    drawer.get_by_label("Required skills").fill("HVAC")
    drawer.get_by_role("button",name="Save action").click()
    expect(drawer).to_contain_text("Triaged")
    drawer.get_by_label("Notes, reason or message").fill("Internal only")
    drawer.get_by_role("button",name="Save action").click()
    expect(drawer.locator("#activity-1")).to_contain_text("Internal only")
    handover = drawer.locator("details.assist")
    expect(handover).not_to_contain_text("Internal only")
    expect(handover).to_contain_text("Customer confirmed AC leak")
    expect(handover).to_contain_text("Response due")
    handover.get_by_role("button",name="Connected · Activity #2").click()
    expect(drawer.locator("#activity-call")).to_be_focused()
    drawer.get_by_role("button",name="Close").click()
    search = page.get_by_label("Search loaded tickets")
    search.fill("SOUTH leak")
    expect(page.get_by_text("1 of 1 loaded tickets")).to_be_visible()
    page.get_by_label("Filter priority").select_option("Low")
    expect(page.get_by_text("0 of 1 loaded tickets")).to_be_visible()
    page.get_by_label("Filter priority").select_option("Normal")
    page.get_by_label("Ticket owner").select_option("assigned")
    expect(page.locator(".ticket")).to_have_count(0)
    page.get_by_role("button",name="Reset filters").click()
    expect(search).to_have_value("")
    expect(page.locator(".ticket")).to_have_count(1)
    subject = page.get_by_label("Microsoft subject ID")
    subject.fill("draft")
    page.get_by_role("button", name="Maple").click()
    modal = page.get_by_role("dialog")
    expect(modal).to_contain_text("Discard unsaved company")
    audit(page)
    page.keyboard.press("Escape")
    expect(modal).to_have_count(0)
    expect(subject).to_have_value("draft")
    page.get_by_role("button", name="Maple").click()
    modal.get_by_role("button", name="Discard changes").click()
    expect(page.get_by_role("heading", name="Maple")).to_be_visible()
    expect(page.get_by_text("orchid-only", exact=False)).to_have_count(0)
    expect(subject).to_have_count(0)
    expect(team.get_by_text("Check availability")).to_have_count(0)
    page.set_viewport_size({"width":390,"height":844})
    expect(shortcuts.get_by_role("button", name="Inventory")).to_have_count(0)
    shortcuts.get_by_role("button", name="Attendance").click()
    expect(page.locator("#attendance > summary")).to_be_focused()
    shortcuts.get_by_role("button", name="Visits").click()
    expect(page.locator("#agenda")).to_be_focused()
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    expect(team.get_by_text("Side entrance")).to_be_visible()
    audit(page)
    team.get_by_role("button",name="Clock in").click()
    expect(team).to_contain_text("On shift since 2026-01-03 02:00:00")
    team.get_by_role("button",name="Clock out").click()
    expect(team.get_by_text("Clocked out")).to_be_visible()
    team.get_by_text("Record work").click()
    team.get_by_text("Complete visit").click()
    expect(team).to_contain_text("Describe the work performed.")
    assert not field_attempts
    team.get_by_label("Work summary").fill("Replaced valve")
    team.get_by_label("Parts and quantities").fill("Valve x 1")
    team.get_by_role("button",name="Append parts to summary").click()
    expect(team.get_by_label("Work summary")).to_have_value("Replaced valve\nParts · Valve x 1")
    expect(team.get_by_text("Append parts to summary")).to_have_count(0)
    team.get_by_label("Customer signed").check()
    expect(team.get_by_text("Fields ready")).to_be_visible()
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    team.get_by_text("Complete visit").click()
    expect(team.get_by_role("alert").filter(has_text="Update unconfirmed")).to_contain_text("Update unconfirmed")
    audit(page)
    expect(team.get_by_label("Work summary")).to_have_value("Replaced valve\nParts · Valve x 1")
    team.get_by_text("Complete visit").click()
    expect(team.get_by_text("Saved.",exact=True)).to_be_visible()
    audit(page)
    expect(team.get_by_text("Record work")).to_have_count(0)
    assert field_attempts[0][1]["summary"]=="Replaced valve\nParts · Valve x 1"
    assert len(field_attempts)==2 and field_attempts[0]==field_attempts[1]
    page.get_by_role("button", name="Orchid").click()
    expect(subject).to_have_value("")
    page.get_by_text("Maintenance plans and SLA alerts").click()
    page.get_by_text("Refresh plans and alerts").click()
    expect(page.get_by_text("2027-02-28, 2027-03-31",exact=False)).to_be_visible()
    expect(page.get_by_text("Dispatch needed · SG-0088")).to_be_visible()
    expect(page.get_by_text("Warning · Resolution",exact=False)).to_be_visible()
    audit(page)
    page.get_by_text("Company reports").click()
    page.get_by_role("combobox",name="Report",exact=True).select_option("visits")
    page.get_by_text("Refresh report",exact=True).click()
    expect(page.get_by_text("Technician abc · 2 completed · median minutes on site 22.50")).to_be_visible()
    page.get_by_role("combobox",name="Report",exact=True).select_option("cash")
    page.get_by_text("Refresh report",exact=True).click()
    expect(page.get_by_text("cash · 1062")).to_be_visible()
    audit(page)
    with page.expect_download() as export:
        page.get_by_text("Download CSV",exact=True).click()
    assert export.value.suggested_filename=="cash.csv"
    assert "1062" in export.value.path().read_text()
    page.get_by_text("Invoices and payments").click()
    page.get_by_text("Review gateway notices").click()
    expect(page.get_by_text("test-ref · INR 500.00",exact=False)).to_be_visible()
    page.get_by_text("Refresh billing").click()
    expect(page.get_by_text("No jobs awaiting billing.")).to_be_visible()
    page.get_by_text("Warehouse and spare parts").click()
    page.get_by_text("Refresh inventory").click()
    expect(page.get_by_text("North · Valve")).to_be_visible()
    expect(page.get_by_text("Recorded balance minus ledger · 1 on hand · 1 reserved")).to_be_visible()
    audit(page)
    page.get_by_text("Pilot metrics").click()
    page.get_by_text("Review week").click()
    expect(page.get_by_text("Same-day documentation",exact=False)).to_contain_text("50%")
    page.get_by_text("Import customers and sites").click()
    page.get_by_label("Preview CSV").set_input_files(dict(name="pilot.csv",mimeType="text/csv",buffer=b"source,name"))
    expect(page.get_by_text("Row 3 · B · Contact exists")).to_be_visible()
    expect(page.get_by_text("Correct the flagged rows",exact=False)).to_be_visible()
    audit(page)
    companies.extend([dict(companyId="m",name="Cedar",role="Manager"),dict(companyId="f",name="Birch",role="Accountant")])
    selected[0]="m"
    page.reload()
    expect(page.get_by_role("heading",name="Cedar")).to_be_visible()
    expect(page.locator("app-dispatch")).to_be_visible()
    audit(page)
    expect(page.get_by_text("Invoices and payments")).to_have_count(0)
    expect(page.get_by_label("Microsoft subject ID")).to_have_count(0)
    reports=page.get_by_text("Company reports",exact=True)
    reports.focus()
    reports.press("Enter")
    page.keyboard.press("Tab")
    expect(page.locator("details").filter(has=page.get_by_text("Company reports",exact=True)).get_by_label("From date",exact=True)).to_be_focused()
    assert page.locator("details").filter(has=page.get_by_text("Company reports",exact=True)).get_by_label("From date",exact=True).evaluate("el=>getComputedStyle(el).outlineStyle")!="none"
    expect(page.locator('option[value="cash"]')).to_have_count(0)
    page.get_by_role("button", name="Birch").click()
    expect(page.get_by_role("heading",name="Birch")).to_be_visible()
    expect(page.locator("app-dispatch")).to_have_count(0)
    expect(page.locator("app-desk")).to_have_count(0)
    expect(page.locator('option[value="completion"]')).to_have_count(0)
    page.get_by_text("Invoices and payments").click()
    page.get_by_text("Refresh billing").click()
    expect(page.get_by_text("No jobs awaiting billing.")).to_be_visible()
    audit(page)
    browser.close()
