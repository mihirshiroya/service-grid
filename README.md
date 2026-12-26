# ServiceGrid

## Development workspace

Follow the [build, migration and run commands](docs/COMMANDS.md) for the .NET API, Angular client, PostgreSQL and worker. Run `sh scripts/verify.sh` for the local pull-request checks.

## Pilot prototype

[Progress](PROGRESS.md) · [Decisions](docs/DECISIONS.md) · [Role review](docs/role-matrix.md) · [Transitions](docs/state-transitions.md)

Step 1 is a scripted rehearsal for pilot leads. Start the local demo from the repository root.

```sh
python -m http.server 8123 --directory prototype --bind 127.0.0.1
```

Visit http://127.0.0.1:8123 and follow the green action buttons. The tabs let you inspect other views without advancing. Restart or refresh to clear the fictional scenario.

With Python Playwright and Chromium on PATH, run in a second terminal.

```sh
node --check prototype/demo.js
python tests/prototype.py
python scripts/progress.py --check
```

All role changes, customer updates, parts and money are simulated. This demo has no authentication, storage or external integrations.

See the [walkthrough and exception owners](docs/walkthrough.md).
