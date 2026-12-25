# MockCluster

One command starts everything the Unity client needs, without Docker, Kubernetes, Nakama, Agones or the gateway:

| Part | Port | Notes |
|---|---|---|
| Mock backend | TCP `9600` | the same fRPC protocol as the real backend: login, rooms, accounts (register, recover, change password), profiles, friends, invites, scoreboard |
| TLS endpoint | TCP `9643` | stands in for the TLS proxy of the real cluster; the self-signed certificate is kept in `.mock/mock-tls.pfx` and its SHA-256 pin is printed at start |
| Mock directory | TCP `9500` | pods register and hold rooms here, and it issues the tickets |
| Mock pod port | TCP `9602` | pods report player counts and scores here |
| Four real pods (`MyGame.Server`) | UDP `7778` to `7781` | rooms `arena:1` to `arena:4`, run with `--behind-gateway=false` so the client connects to the pod directly |

## Run

You need the .NET 8 SDK.

```bash
./scripts/run-mock-cluster.sh
```

```powershell
powershell -ExecutionPolicy Bypass -File scripts\run-mock-cluster.ps1
```

When it prints `Mock cluster ready`, start the Unity client (its default backend is `127.0.0.1:9600`), register an account and click a room. To go through TLS, start the client with `-backend:127.0.0.1:9643 -tlspin:<the pin printed at start>`.

Options, added after either command:

| Option | Effect |
|---|---|
| `--pods=2` | number of pods (default 4) |
| `--match-delay=3` | seconds a player waits for a match |
| `--strict-version` | reject a client whose version differs from the pod's |
| `--data=.mock/accounts.json` | keep accounts between runs (without it they are lost on exit) |
| `--no-tls` | no TLS endpoint |
| `--no-spawn` | start no pods; run them yourself |
| `--players=0.0.0.0:9600`, `--directory=0.0.0.0:9500`, `--pods-listen=0.0.0.0:9602`, `--tls-listen=0.0.0.0:9643`, `--base-port=7778` | addresses and ports |

## Tests

| Option | What it does |
|---|---|
| `--selftest` | acts as a client: accounts, recovery, password change, rooms, online list, friends, invites, scoreboard and records, TLS |
| `--bot-test` | a bot gets a ticket, joins a pod over encrypted UDP, climbs the platforms, then the scoreboard and the record are checked (`BOT_TRACE=1` prints its position) |
| `--probe=host:port` | calls Login (as a guest), ListRooms and Presence on any backend, then exits |
| `--selftest-target=9600,9602` | with `--selftest`: runs against a real backend that is already running, and the mock cluster provides only the directory and the pods; see `scripts/test-real-backend.sh` |

Each test starts its own cluster, so stop a running one first.

## Differences from the real cluster

- Matchmaking is instant and does not wait for a second player as Nakama does. `auto` takes turns among the rooms that are not full.
- The player count of a room is the number of players the pod reports (capacity 16).
- The keys of the directory and the backend are not checked, so use it only on your own machine.
- There is no Agones, gateway or Nakama. Draining covers only the pod's `RequestDrain` call.
