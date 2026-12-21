# server-deps

Bản vendor của phần source 2 package Fomoxa mà `MyGame\Server~` biên dịch.
**Sinh tự động** bằng `scripts\sync-server-deps.ps1` - đừng sửa tay.

| Package | Version | Nguồn |
|---|---|---|
| `com.fomoxa.networking` | 0.11.0 | `MyGame/Library/PackageCache/com.fomoxa.networking@8e2fafb92154` |
| `com.fomoxa.rpc` | 0.1.14 | `MyGame/Library/PackageCache/com.fomoxa.rpc@c3454ecd5f26` |

Đã sao chép: `Runtime/Core` (gồm `Generators/*.dll`), `Standalone~` (`*.cs`, `*.props`,
`*.csproj`), `Runtime/Plugins/*.dll` (networking);
`Runtime/Fomoxa.Rpc`, `Runtime/Directory`, `Runtime/Generators/*.dll` (rpc). Bỏ
`Runtime/Unity`, `Editor`, `Tests` vì console server không dùng UnityEngine.
