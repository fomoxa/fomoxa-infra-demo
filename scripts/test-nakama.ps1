param(
    [string]$Base = "http://127.0.0.1:7350",
    [string]$Room = "arena:1",
    [string]$HttpKey = "",
    [string]$ServerKey = "",
    [string]$UserA = "fomoxa-test-ana",
    [string]$UserB = "fomoxa-test-bo"
)

$ErrorActionPreference = "Stop"

# Nakama keys: read from the secret of the Kubernetes cluster when there is one, otherwise the defaults of docker compose.
function Get-NakamaKey {
    param([string]$Name, [string]$Fallback)
    if ($env:NAKAMA_USE_DEFAULT_KEYS -eq "1") { return $Fallback }
    try {
        $encoded = kubectl --request-timeout=5s get secret fomoxa-nakama -n fomoxa -o "jsonpath={.data.$Name}" 2>$null
        if ($encoded) { return [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encoded)) }
    }
    catch { }
    return $Fallback
}
if (-not $HttpKey) { $HttpKey = Get-NakamaKey "http-key" "defaulthttpkey" }
if (-not $ServerKey) { $ServerKey = Get-NakamaKey "server-key" "defaultkey" }

function Auth-Device {
    param([string]$Id)

    $body = @{ id = $Id; create = $true } | ConvertTo-Json -Compress
    $basic = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("${ServerKey}:"))
    $session = Invoke-RestMethod "$Base/v2/account/authenticate/device?create=true" -Method Post -Headers @{ Authorization = "Basic $basic" } -Body $body -ContentType "application/json"

    $jwt = $session.token.Split(".")[1].Replace("-", "+").Replace("_", "/")
    switch ($jwt.Length % 4) {
        2 { $jwt += "==" }
        3 { $jwt += "=" }
    }

    $claims = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($jwt)) | ConvertFrom-Json
    return @{ Token = $session.token; UserId = $(if ($claims.uid) { $claims.uid } else { $claims.sub }) }
}

function Invoke-Rpc {
    param([string]$Name, [string]$Auth, [string]$Body)

    # PowerShell 5.1 breaks double quotes passed with -d, so the body goes through a file.
    $file = [IO.Path]::GetTempFileName()
    [IO.File]::WriteAllText($file, $Body)

    try {
        return & curl.exe -s -X POST "$Base/v2/rpc/${Name}?unwrap" -H "Authorization: $Auth" -H "Content-Type: application/json" --data-binary "@$file"
    }
    finally {
        Remove-Item $file -ErrorAction SilentlyContinue
    }
}

function Rpc-User {
    param([string]$Name, [string]$Token, [string]$Body)

    return Invoke-Rpc $Name "Bearer $Token" $Body | ConvertFrom-Json
}

function Rpc-Key {
    param([string]$Name, [string]$Body)

    $basic = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("${HttpKey}:"))
    $text = Invoke-Rpc $Name "Basic $basic" $Body
    $parsed = $text | ConvertFrom-Json -ErrorAction SilentlyContinue

    if ($null -eq $parsed -or ($parsed.PSObject.Properties.Name -contains "code" -and $parsed.code -ne 0)) {
        return @{ ok = $false; body = $text }
    }

    if ($parsed.PSObject.Properties.Name -contains "ok" -and -not $parsed.ok) {
        return @{ ok = $false; body = $parsed }
    }

    return @{ ok = $true; body = $parsed }
}

$roomBody = @{ room = $Room } | ConvertTo-Json -Compress

Write-Host "1) logging in device A/B"
$ana = Auth-Device $UserA
$bo = Auth-Device $UserB
"   ana = $($ana.UserId)"
"   bo  = $($bo.UserId)"

Write-Host "2) reset queue $Room"
$null = Rpc-Key "reset_match" $roomBody

Write-Host "3) ana find_match"
$a = Rpc-User "find_match" $ana.Token $roomBody
"   -> $($a | ConvertTo-Json -Compress)"

if ($a.status -ne "waiting") { throw "ana must be in waiting state" }

Write-Host "4) bo find_match"
$b = Rpc-User "find_match" $bo.Token $roomBody
"   -> $($b | ConvertTo-Json -Compress)"

if ($b.status -ne "matched") { throw "bo must be matched" }

Write-Host "5) ana poll_match"
$poll = Rpc-User "poll_match" $ana.Token $roomBody
"   -> $($poll | ConvertTo-Json -Compress)"

if ($poll.status -ne "matched") { throw "ana must see the matched result" }
if ($poll.ticket -ne $b.ticket) { throw "both clients must receive the same ticket" }

Write-Host "6) backend verify_ticket"
$verify = Rpc-Key "verify_ticket" (@{ ticket = $poll.ticket; room = $Room; user_id = $ana.UserId } | ConvertTo-Json -Compress)
"   -> ok=$($verify.ok) $($verify.body | ConvertTo-Json -Compress)"
if (-not $verify.ok) { throw "verify_ticket must succeed" }

Write-Host "7) verify with a different user (must be rejected)"
$stranger = Auth-Device "fomoxa-test-stranger"
$bad = Rpc-Key "verify_ticket" (@{ ticket = $poll.ticket; room = $Room; user_id = $stranger.UserId } | ConvertTo-Json -Compress)
"   -> ok=$($bad.ok) $($bad.body)"
if ($bad.ok) { throw "an outside user must be rejected" }

Write-Host "8) verify a forged ticket (must be rejected)"
$fake = Rpc-Key "verify_ticket" (@{ ticket = "00000000-0000-0000-0000-000000000000"; room = $Room; user_id = $ana.UserId } | ConvertTo-Json -Compress)
"   -> ok=$($fake.ok)"
if ($fake.ok) { throw "a forged ticket must be rejected" }

Write-Host ""
Write-Host "OK: 2 clients matched into the correct room, tickets are valid, outside users and forged tickets are blocked"
