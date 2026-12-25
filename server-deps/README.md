# server-deps

Copy of the source of the 2 Fomoxa packages that `MyGame\Server~` compiles.
**Generated** by `scripts\sync-server-deps.ps1`. Do not edit by hand.

| Package | Version | Source |
|---|---|---|
| `com.fomoxa.networking` | 0.12.1 | `MyGame/Library/PackageCache/com.fomoxa.networking@3f0e3397d5ee` |
| `com.fomoxa.rpc` | 0.1.18 | `MyGame/Library/PackageCache/com.fomoxa.rpc@a44cec2eaaaf` |

Copied: `Runtime/Core` (with `Generators/*.dll`), `Standalone~` (`*.cs`, `*.props`,
`*.csproj`), `Runtime/Plugins/*.dll` (networking);
`Runtime/Fomoxa.Rpc`, `Runtime/Directory`, `Runtime/Generators/*.dll` (rpc). Left out:
`Runtime/Unity`, `Editor` and `Tests`, because the console server does not use UnityEngine.
