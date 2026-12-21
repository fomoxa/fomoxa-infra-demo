# server-deps

Bản vendor của phần source 2 package Fomoxa mà `MyGame\Server~` biên dịch.
**Sinh tự động** bằng `scripts\sync-server-deps.ps1` - đừng sửa tay.

| Package | Version | Nguồn |
|---|---|---|
| `com.fomoxa.networking` | 0.11.1 | `MyGame/Library/PackageCache/com.fomoxa.networking@5dba9358862d` |
| `com.fomoxa.rpc` | 0.1.15 | `MyGame/Library/PackageCache/com.fomoxa.rpc@94c36b3dbbef` |

Đã sao chép: `Runtime/Core` (gồm `Generators/*.dll`), `Standalone~` (`*.cs`, `*.props`,
`*.csproj`), `Runtime/Plugins/*.dll` (networking);
`Runtime/Fomoxa.Rpc`, `Runtime/Directory`, `Runtime/Generators/*.dll` (rpc). Bỏ
`Runtime/Unity`, `Editor`, `Tests` vì console server không dùng UnityEngine.
