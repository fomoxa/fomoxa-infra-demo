# server-deps

Bản vendor của phần source 2 package Fomoxa mà `MyGame\Server~` biên dịch.
**Sinh tự động** bằng `scripts\sync-server-deps.ps1` - đừng sửa tay.

| Package | Version | Nguồn |
|---|---|---|
| `com.fomoxa.networking` | 0.9.0 | `MyGame/Library/PackageCache/com.fomoxa.networking@1513814694d4` |
| `com.fomoxa.rpc` | 0.1.12 | `MyGame/Library/PackageCache/com.fomoxa.rpc@690fb2b56037` |

Đã sao chép: `Runtime/Core` (gồm `Generators/*.dll`), `Standalone~` (`*.cs`, `*.props`,
`*.csproj`), `Runtime/Plugins/*.dll` (networking);
`Runtime/Fomoxa.Rpc`, `Runtime/Directory`, `Runtime/Generators/*.dll` (rpc). Bỏ
`Runtime/Unity`, `Editor`, `Tests` vì console server không dùng UnityEngine.
