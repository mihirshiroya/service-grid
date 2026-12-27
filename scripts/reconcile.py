"""Compare one company's normalized daily INR exports without posting money."""
import argparse
import csv
import datetime
import re
import uuid

HEADER = ["company", "account", "day", "kind", "reference", "amount_paise", "currency"]


def read_export(path, scope):
    records = {}
    with open(path, encoding="utf-8-sig", newline="") as source:
        rows = csv.reader(source, strict=True)
        if next(rows, None) != HEADER:
            raise ValueError("Unexpected header")
        for row in rows:
            if len(row) != len(HEADER) or row[:3] != scope:
                raise ValueError("Wrong scope or column count")
            kind, ref, amount, currency = row[3:]
            if (kind not in ("Payment", "Refund", "Failed") or currency != "INR"
                    or not re.fullmatch(r"[A-Za-z0-9_-]{1,128}", ref)
                    or not re.fullmatch(r"[1-9][0-9]{0,18}", amount)
                    or int(amount) > 2**63 - 1 or ref in records):
                raise ValueError("Invalid entry or duplicate reference")
            records[ref] = (kind, int(amount), rows.line_num)
    return records


def compare(statement, ledger):
    for ref in sorted(statement.keys() | ledger.keys()):
        a, b = statement.get(ref), ledger.get(ref)
        if a and b and a[:2] == b[:2]:
            continue
        reason = "missing-ledger" if not b else "missing-statement" if not a else "mismatch"
        yield reason, a[2] if a else "-", b[2] if b else "-"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("company", type=uuid.UUID)
    parser.add_argument("account")
    parser.add_argument("day", type=datetime.date.fromisoformat)
    parser.add_argument("statement")
    parser.add_argument("ledger")
    args = parser.parse_args()
    if not re.fullmatch(r"[A-Za-z0-9_]{1,100}", args.account):
        parser.error("Invalid account")
    scope = [str(args.company), args.account, args.day.isoformat()]
    try:
        statement = read_export(args.statement, scope)
        ledger = read_export(args.ledger, scope)
    except (ValueError, OSError, csv.Error):
        parser.error("Cannot validate exports. Check scope, format and duplicate references.")
    if not statement and not ledger:
        parser.error("Both exports empty. Verify source completeness.")
    issues = list(compare(statement, ledger))
    print("issue statement_line ledger_line")
    for issue in issues:
        print(*issue)
    print(f"Statement {len(statement)}, ledger {len(ledger)}, exceptions {len(issues)}")
    return int(bool(issues))


if __name__ == "__main__":
    raise SystemExit(main())
