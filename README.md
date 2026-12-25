# Fomoxa infra demo

A small multiplayer game that runs on a complete [Fomoxa](https://github.com/fomoxa) cluster: a Unity client, .NET game servers without Unity, a directory and a UDP gateway written in Rust, a .NET backend, Nakama for accounts and matchmaking, and Agones on Kubernetes. Players log in, pick a room and climb a spiral of 18 platforms together.

```
Unity client --TCP 9600--> backend ------> Nakama      login, rooms, matchmaking
             <--ticket---          ------> directory   which pod holds the room
             --UDP 7777--> gateway ------> game server gameplay, encrypted with the ticket
```

## Documentation

The full guide starts at a blank machine and ends with a running cluster: [English](https://github.com/fomoxa/unity-docs/blob/main/examples/infra-demo/README.md), [Vietnamese](https://github.com/fomoxa/unity-docs/blob/main/vi/examples/infra-demo/README.md).

## Try it without Docker

You need the .NET 8 SDK. The mock cluster starts a stand-in backend and directory plus four real game servers on one machine.

Ubuntu or WSL2:

```bash
./scripts/run-mock-cluster.sh --selftest     # accounts, rooms, friends, scores and TLS, about 30 seconds
./scripts/run-mock-cluster.sh --bot-test     # a bot joins over encrypted UDP and climbs, about 40 seconds
./scripts/run-mock-cluster.sh                # keeps running for the Unity client
```

Windows PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\run-mock-cluster.ps1 --selftest
powershell -ExecutionPolicy Bypass -File scripts\run-mock-cluster.ps1 --bot-test
powershell -ExecutionPolicy Bypass -File scripts\run-mock-cluster.ps1
```

When it prints `Mock cluster ready`, open `MyGame` with Unity 6000.5.7f1, open `Assets/Scenes/Lobby.unity`, press Play, register an account and click a room. More options: [tools/MockCluster](tools/MockCluster/README.md).

## Run the Kubernetes cluster

You need Docker, kubectl, k3d and Helm, about 4 GB of free memory, and ports 7350, 7777, 9600 and 9643 free. The first image build compiles the Rust services and can take 10 to 25 minutes.

Ubuntu or WSL2:

```bash
./scripts/gen-keys.sh            # keys in deploy/secrets, never committed
./scripts/build-images.sh        # clones the gateway source and builds four images
./scripts/k8s-up.sh              # k3d cluster, Agones, secrets, manifests

./scripts/test-nakama.sh         # two players are paired, a stranger is rejected
./scripts/test-nakama-pool.sh    # two pairs land in two different rooms

./scripts/k8s-down.sh            # deletes the cluster
```

Windows PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\gen-keys.ps1
powershell -ExecutionPolicy Bypass -File scripts\build-images.ps1
powershell -ExecutionPolicy Bypass -File scripts\k8s-up.ps1

powershell -ExecutionPolicy Bypass -File scripts\test-nakama.ps1
powershell -ExecutionPolicy Bypass -File scripts\test-nakama-pool.ps1

powershell -ExecutionPolicy Bypass -File scripts\k8s-down.ps1
```

`test-p5` checks the whole path with four real clients. It needs the Windows player, which you build once in Unity with Tools > Demo > Build Windows Player:

```bash
./scripts/test-p5.sh             # from WSL2; on Windows: scripts\test-p5.ps1
```

## Repository layout

| Path | Contents |
|---|---|
| [`MyGame/`](MyGame/README.md) | the Unity project, and the console game server in `MyGame/Server~` |
| `MyGame.Backend/` | the .NET backend: login, rooms, accounts, friends, scores |
| `server-deps/` | source of the two Fomoxa packages that the console game server compiles |
| [`tools/MockCluster/`](tools/MockCluster/README.md) | the mock cluster, its selftest and the bot |
| `deploy/` | Dockerfiles, compose file, Kubernetes and monitoring manifests |
| `scripts/` | the scripts above (`.sh` for Ubuntu and WSL2, `.ps1` for Windows) |
| `gateway/` | source of the directory and the gateway, cloned by `build-images` and not committed |

## License

[Apache License 2.0](LICENSE). Copyright 2026 Fomoxa.
