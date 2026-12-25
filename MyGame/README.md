# MyGame

The Unity client and the console game server of the [Fomoxa infra demo](../README.md). Players log in, pick a room and climb a spiral of 18 platforms. The server owns every position: a client sends only its input (X, Z, Jump) and draws what the server sends back.

The [Unity client guide](https://github.com/fomoxa/unity-docs/blob/main/examples/infra-demo/unity-client.md) covers every step of this page in more detail.

## Open the project

You need Unity 6000.5.7f1 with Windows Build Support, and `git` on `PATH`, because `Packages/manifest.json` takes the two Fomoxa packages from GitHub:

```json
"com.fomoxa.networking": "https://github.com/fomoxa/com.fomoxa.networking.git#0.12.1",
"com.fomoxa.rpc": "https://github.com/fomoxa/com.fomoxa.rpc.git#0.1.18"
```

Add the `MyGame` folder in Unity Hub and wait for the first import. The scenes and the player prefab are committed, so you can press Play right away.

| Menu | What it does |
|---|---|
| Tools > Demo > Rebuild Scene | builds both scenes and the player prefab again from code |
| Tools > Demo > Build Windows Player | writes `MyGame/Builds/MyGame.exe`, which the test scripts use |

Both also run from the command line, in PowerShell at the repository root:

```powershell
$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.7f1\Editor\Unity.exe"
& $Unity -batchmode -nographics -projectPath "$PWD\MyGame" -executeMethod DemoScene.BuildPlayer -logFile - | Out-Host
```

## Play in the Editor

1. Start a backend. The quickest is the mock cluster: `./scripts/run-mock-cluster.sh`, or `scripts\run-mock-cluster.ps1` on Windows.
2. Open `Assets/Scenes/Lobby.unity` and press Play.
3. Register an account, save the recovery code, then click `arena:1` on the Rooms tab.

To play alone without any backend, open `Assets/Scenes/Game.unity`, press Play and choose Host (local server + player).

W A S D or the arrow keys move, Space jumps, Q and E or the right mouse button turn the camera, and Esc or Tab opens the menu with the scoreboard.

## The two scenes

| Scene | Contents | Loaded |
|---|---|---|
| `Assets/Scenes/Lobby.unity` | login, rooms, friends and account (`RoomJoiner`, `LobbyScreen`, `BootRouter`) | first |
| `Assets/Scenes/Game.unity` | floor, platforms, camera, `NetworkManager`, `Launcher` and the in-match HUD | after a room gave the client a ticket |

`RoomJoiner` stays alive across both scenes and keeps the backend connection. When the player leaves the room or loses the connection, the lobby loads again and the player is still logged in.

## Command line of the player

| Flag | Meaning |
|---|---|
| `-backend:<host:port>` | backend address (default `127.0.0.1:9600`) |
| `-tls` | use TLS to the backend, with a certificate from a public CA |
| `-tlspin:<sha256>` | use TLS and trust only the certificate with this fingerprint |
| `-autojoin` | log in as a guest and join a room without the UI |
| `-name:<name>`, `-room:<room>`, `-device:<id>` | used with `-autojoin`; two clients need different device ids |
| `-bot` | the character moves by itself |
| `-trace` | log positions every 2 seconds |
| `-host` | server and client in one process, no cluster |
| `-pod`, `-podname:<name>`, `-podport:<port>`, `-directory:<host:port>` | run the Unity build as a game server; the environment variable `POD_KEY_FILE` names the pod key file |

Add `-batchmode -nographics -logFile <file>` for a client without a window.

## Console game server

`Server~/` is the same game server as a .NET 8 program, without Unity. It compiles `Assets/Network/Player.cs`, `Assets/Network/Models/` and `Assets/Network/Generated/` of this project together with the Fomoxa packages in `../server-deps`. The Docker image `fomoxa-server` and the mock cluster both run it.

```bash
dotnet build "MyGame/Server~/MyGame.Server.csproj"
```

Its options are listed in the [reference](https://github.com/fomoxa/unity-docs/blob/main/examples/infra-demo/reference.md#game-server-mygameserver).

The client and the server must come from the same source. After you change the player prefab, a model or an RPC, rebuild the player, the game server and the backend; otherwise the client is disconnected with `PrefabMismatch` or a schema error. After you change a package version in `Packages/manifest.json`, let Unity download the packages and run `scripts\sync-server-deps.ps1`.

## Local cluster on Windows without Kubernetes

The scripts below run the real directory, gateway, backend and game server as Windows programs. They need the .NET 8 SDK or newer, Rust, and the Windows player. Run everything in PowerShell at the repository root.

```powershell
Set-ExecutionPolicy -Scope Process Bypass

# once: the directory and the gateway
git clone --depth 1 -b 0.2.1 https://github.com/fomoxa/gateway.git gateway
cargo build --release --manifest-path gateway/Cargo.toml -p fomoxa-directory -p fomoxa-gateway

# optional: Nakama, for matchmaking and stored accounts
docker compose -f deploy/compose.yaml up -d

scripts\start-cluster.ps1          # directory, gateway, backend and one game server; logs in logs\
scripts\test-console-server.ps1    # two clients join one room and see each other move
scripts\test-p4.ps1                # needs Nakama: two clients are paired, a room with one player is rejected
scripts\stop-all.ps1
```

| Program | Ports |
|---|---|
| `fomoxa-directory` | TCP 9500, admin 9501 |
| `fomoxa-gateway` | UDP 7777, the only address the clients use for the game |
| `MyGame.Backend` | TCP 9600, WebSocket 9601, game servers 9602 |
| `MyGame.Server` | UDP 7778 |
| Nakama (optional) | 7350, console 7351 |

`start-cluster.ps1 -Pods 2` starts two game servers with one room each, and `-Server unity` runs `MyGame.exe -pod` in place of the console server. `run-client.ps1 -Name ana -Windowed` starts one client with a window. With Nakama on, a room needs two players.

## Code map

| Path | Contents |
|---|---|
| `Assets/Network/Player.cs`, `Player.Unity.cs` | the player: `[NetworkInput]` fields and movement, shared with the server; the second file is the Unity-only part |
| `Assets/Network/Models/Course.cs` | platform positions and jump physics, shared with the server |
| `Assets/Network/Models/Backend/`, `Rpc/Services.cs` | copies of the backend's models and services, used to generate the RPC client |
| `Assets/Network/Generated/` | generated by `fomoxac` and the Editor; do not edit |
| `Assets/Network/RoomJoiner.cs`, `Launcher.cs`, `MatchSession.cs` | login and ticket, connection to the game server, hand-over between the scenes |
| `Assets/UI/` | the lobby and the HUD in UI Toolkit |
| `Assets/Editor/` | Rebuild Scene and the player build |
