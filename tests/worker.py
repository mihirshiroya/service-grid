"""Run only against the ephemeral isolation database with synthetic records."""
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

name, configuration = sys.argv[1:]
assert name.startswith("sg-isolation-")
tenant = "9d5ed678-fe57-bcca-6101-40957afab571"


def query(sql):
    return subprocess.check_output([
        "docker", "exec", name, "psql", "-XAtq", "-v", "ON_ERROR_STOP=1",
        "-U", "postgres", "servicegrid", "-c", sql
    ], text=True).strip()


event = query(f"""INSERT INTO company_events(tenant_id,actor_id,action,details)
    VALUES ('{tenant}',md5('shared')::uuid,'restart-test','{{}}') RETURNING id""")
query(f"""INSERT INTO company_outbox(tenant_id,id,lease,available_at,attempts)
    VALUES ('{tenant}','{event}',gen_random_uuid(),now()-interval '1 minute',1)""")
status = f"SELECT attempts, processed_at IS NOT NULL FROM company_outbox WHERE id='{event}'"
with tempfile.TemporaryDirectory() as root:
    folder = Path(root) / tenant.replace("-", "")
    folder.mkdir()
    orphan = folder / ("1"*32 + ".sg-photo")
    recent = folder / ("2"*32 + ".sg-photo")
    orphan.touch()
    recent.touch()
    os.utime(orphan, (1, 1))
    for cycle in range(2):
        process = subprocess.Popen(
            ["dotnet", f"src/Worker/bin/{configuration}/net10.0/Worker.dll"],
            env={**os.environ, "Worker__Tenants__0": tenant, "Evidence__Root": root,
                 f"Mail__{tenant}__Enabled": "false"})
        try:
            for _ in range(30):
                time.sleep(0.5)
                assert process.poll() is None
                if query(status) == "2|t" and not orphan.exists():
                    break
            assert query(status) == "2|t"
            assert recent.exists() and not orphan.exists()
            orphan.touch()
            os.utime(orphan, (1, 1))
        finally:
            process.terminate()
            process.wait(timeout=15)
print("Expired claim recovered once across restart and abandoned photo removed")
