import pathlib
import subprocess
import sys
import tempfile
import unittest


class DailyReview(unittest.TestCase):
    def check(self, statement, ledger, status):
        scope = ["00000000-0000-0000-0000-000000000001", "acct_a", "2026-01-01"]
        with tempfile.TemporaryDirectory() as root:
            paths = []
            for index, rows in enumerate((statement, ledger)):
                path = pathlib.Path(root, str(index))
                path.write_text("company,account,day,kind,reference,amount_paise,currency\n" +
                                "".join(",".join(scope) + "," + row + "\n" for row in rows))
                paths.append(path)
            result = subprocess.run([sys.executable, "scripts/reconcile.py", *scope, *paths],
                                    capture_output=True, text=True)
            self.assertEqual(status, result.returncode, result.stderr)
            self.assertNotIn("pay_private", result.stdout + result.stderr)
            return result.stdout

    def test_reordered(self):
        rows = ["Payment,pay_private,101,INR", "Refund,rfnd_1,1,INR"]
        self.check(rows, rows[::-1], 0)

    def test_discrepancies(self):
        result = self.check(["Payment,pay_private,101,INR", "Refund,r,2,INR", "Failed,x,1,INR"],
                            ["Payment,pay_private,100,INR", "Failed,r,2,INR", "Refund,y,1,INR"], 1)
        self.assertEqual(result.count("mismatch"), 2)
        self.assertIn("missing-ledger", result)
        self.assertIn("missing-statement", result)

    def test_invalid(self):
        row = "Payment,pay_private,101,INR"
        for bad in [[row, row], [row.replace("101", "1.01")], [row.replace("INR", "USD")],
                    [row + "\nother,acct_b,2026-01-01," + row], []]:
            self.check(bad, [], 2)


if __name__ == "__main__":
    unittest.main()
