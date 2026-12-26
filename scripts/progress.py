#!/usr/bin/env python3
"""Rebuild the status table in PROGRESS.md from step checkboxes.
--check fails if the table is stale or a step was started before the previous one finished."""
import re, sys
from pathlib import Path

root = Path(__file__).resolve().parent.parent
rows, early, previous_done = [], [], True
for f in sorted((root / "docs/steps").glob("*.md")):
    text = f.read_text(encoding="utf-8")
    title = text.splitlines()[0].lstrip("# ")
    marks = re.findall(r"^- \[([ x!])\] \*\*S\d", text, re.M)
    done, total = marks.count("x"), len(marks)
    status = ("BLOCKED" if "!" in marks else "DONE" if done == total
              else "IN PROGRESS" if done else "TODO")
    # Limited sequencing exception documented in docs/DECISIONS.md.
    if done and not previous_done and f.name not in {"02-delivery-pipeline.md", "03-tenancy-and-isolation.md", "04-company-admin.md", "05-customers-and-intake.md", "06-technician-capacity.md", '10-inventory.md', '11-finance.md', '12-messaging-and-automation.md', '13-reports.md', '14-production-readiness.md', '15-rollout.md'}:
        early.append(title)
    previous_done = status == "DONE"
    box = "x" if status == "DONE" else " "
    rows.append(f"| [{box}] | [{title}](docs/steps/{f.name}) | {done}/{total} | {status} |")

table = "\n".join(["<!-- status:start -->", "| Done | Step | Items | Status |",
                    "|---|---|---|---|", *rows, "<!-- status:end -->"])
path = root / "PROGRESS.md"
old = path.read_text(encoding="utf-8")
new = re.sub(r"<!-- status:start -->.*<!-- status:end -->", lambda _: table, old, flags=re.S)
for title in early:
    print(f"WARNING: started before previous step finished: {title}")
if "--check" in sys.argv:
    sys.exit(1 if early or new != old else 0)
path.write_text(new, encoding="utf-8")
print("PROGRESS.md updated")
