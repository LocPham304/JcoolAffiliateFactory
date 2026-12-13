# Run each step separately. Only Hosts needs an elevated PowerShell.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Hosts','Prepare','Trust','Renew','Check','Untrust')]
    [string] $Step
)
$ErrorActionPreference = 'Stop'
$domain = 'threads-sample.meta'
$hostsFile = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
$directory = Join-Path $env:LOCALAPPDATA 'JcoolAffiliateFactory\App\oauth-https'
$tool = Join-Path $directory 'mkcert.exe'
$ca = Join-Path $directory 'ca'
$root = Join-Path $ca 'rootCA.pem'
$leaf = Join-Path $directory 'server.pem'
$key = Join-Path $directory 'server-key.pem'
$expected = 'D2660B50A9ED59EADA480750561C96ABC2ED4C9A38C6A24D93E30E0977631398'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$admin = [Security.Principal.WindowsPrincipal]::new($identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

function Test-ThreadsMapping {
    $found = $false
    foreach ($line in [IO.File]::ReadLines($hostsFile)) {
        $parts = $line.Split('#')[0].Trim() -split '\s+'
        if ($parts.Length -gt 1 -and ($parts[1..($parts.Length-1)] -match '^threads-sample\.meta\.?$')) {
            if ($parts[0] -ne '127.0.0.1') { throw 'Conflicting hosts entry. No changes made.' }
            $found = $true
        }
    }
    return $found
}

if ($Step -eq 'Hosts') {
    if (-not $admin) { throw 'Hosts requires operator-approved elevation.' }
    if ((Get-Item -LiteralPath $hostsFile -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected hosts link.' }
    if (Test-ThreadsMapping) { Write-Output 'Hosts already configured.'; return }
    $original = [IO.File]::ReadAllBytes($hostsFile)
    if ($original -contains 0) { throw 'Unsupported hosts encoding. No changes made.' }
    $backup = $hostsFile + '.jcool-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.bak'
    [IO.File]::Copy($hostsFile, $backup, $false)
    if ((Get-FileHash -LiteralPath $hostsFile).Hash -ne (Get-FileHash -LiteralPath $backup).Hash) { throw 'Backup mismatch.' }
    [IO.File]::AppendAllText($hostsFile, [Environment]::NewLine + '127.0.0.1 threads-sample.meta' + [Environment]::NewLine, [Text.Encoding]::ASCII)
    if (-not (Test-ThreadsMapping)) { throw 'Check hosts backup.' }
    Write-Output "Hosts backup: $backup"
    return
}

if ($Step -eq 'Check') {
    $mapped = Test-ThreadsMapping
    $resolved = if ($mapped) { [Net.Dns]::GetHostAddresses($domain) } else { @() }
    $used = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() | Where-Object Port -eq 8000
    [pscustomobject]@{
        Hosts = $mapped
        LoopbackOnly = $mapped -and (@($resolved).Count -gt 0) -and -not ($resolved | Where-Object { $_.ToString() -ne '127.0.0.1' })
        PortFree = -not $used
        VerifiedMkcert = (Test-Path -LiteralPath $tool) -and (Get-FileHash -LiteralPath $tool).Hash -eq $expected
        ServerPair = (Test-Path -LiteralPath $leaf) -and (Test-Path -LiteralPath $key)
        RootTrusted = (Test-Path -LiteralPath $root) -and (Test-Path -LiteralPath ('Cert:\CurrentUser\Root\' + [Security.Cryptography.X509Certificates.X509Certificate2]::new($root).Thumbprint))
    }
    return
}

if ($admin) { throw 'Use a non-elevated PowerShell for the certificate steps.' }
if ($Step -eq 'Prepare') {
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    if ((Get-Item -LiteralPath $directory -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected directory link.' }
    $acl = [Security.AccessControl.DirectorySecurity]::new()
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($sid in @($identity.User, [Security.Principal.SecurityIdentifier]::new('S-1-5-18'))) {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
    }
    Set-Acl -LiteralPath $directory -AclObject $acl
    if (-not (Test-Path -LiteralPath $tool)) {
        $download = Join-Path $directory ([Guid]::NewGuid().ToString('N') + '.download')
        Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/FiloSottile/mkcert/releases/download/v1.4.4/mkcert-v1.4.4-windows-amd64.exe' -OutFile $download
        if ((Get-FileHash -LiteralPath $download).Hash -ne $expected) { throw 'Unexpected mkcert hash. Stopping.' }
        [IO.File]::Move($download, $tool)
    }
}
if ($Step -in 'Prepare','Renew') {
    if ((Get-FileHash -LiteralPath $tool).Hash -ne $expected) { throw 'Unexpected mkcert hash.' }
    if ($Step -eq 'Prepare' -and (Test-Path -LiteralPath $leaf) -and (Test-Path -LiteralPath $key)) {
        Write-Output 'Already prepared. Use Renew for leaf renewal.'; return
    }
    if ($Step -eq 'Renew' -and (-not (Test-Path -LiteralPath $root) -or -not (Test-Path -LiteralPath (Join-Path $ca 'rootCA-key.pem')))) { throw 'Dedicated CA missing.' }
    $old = $env:CAROOT
    try {
        $env:CAROOT = $ca
        & $tool -cert-file $leaf -key-file $key $domain
        if ($LASTEXITCODE -ne 0) { throw 'mkcert failed.' }
    } finally { $env:CAROOT = $old }
    Write-Output 'Leaf created. Trust settings unchanged.'
    return
}

# Trust/Untrust are explicit, operator-approved steps. Never import a private key.
$public = [Security.Cryptography.X509Certificates.X509Certificate2]::new($root)
if ($public.HasPrivateKey -or $public.Subject -ne $public.Issuer -or $public.Subject -notmatch 'mkcert') { throw 'Invalid local CA.' }
$store = [Security.Cryptography.X509Certificates.X509Store]::new('Root','CurrentUser')
try {
    $store.Open('ReadWrite')
    if ($Step -eq 'Trust') { $store.Add($public) }
    else { $store.Remove($public) }
} finally { $store.Close(); $public.Dispose() }
