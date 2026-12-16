# Use synthetic ACLs and an isolated temporary directory. No service is registered.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$policy = @(Get-ChildItem -LiteralPath $root -Filter protect-service.ps1 -Recurse)
if ($policy.Count -ne 1) { throw 'Missing installer permission policy' }
. $policy[0].FullName

function Test-Rejected([scriptblock]$Check) {
    try { & $Check } catch { return }
    throw 'Unsafe permissions were accepted'
}

$acl = New-PrivateAcl
Assert-TrustedAcl $acl -Private
$users = [System.Security.Principal.SecurityIdentifier]::new('S-1-5-32-545')
$acl.AddAccessRule([System.Security.AccessControl.FileSystemAccessRule]::new($users, 'Read', 'Allow'))
Assert-TrustedAcl $acl
Test-Rejected { Assert-TrustedAcl $acl -Private }
$acl.AddAccessRule([System.Security.AccessControl.FileSystemAccessRule]::new($users, 'Modify', 'Allow'))
Test-Rejected { Assert-TrustedAcl $acl }
$acl = New-PrivateAcl
$acl.SetOwner($users)
Test-Rejected { Assert-TrustedAcl $acl }
foreach ($name in 'install.ps1','install-service.ps1') {
    $file = Get-ChildItem -LiteralPath $root -Filter $name -Recurse | Select-Object -First 1
    $text = Get-Content -LiteralPath $file.FullName -Raw
    if ($text.IndexOf('Assert-TrustedPath') -lt 0 -or
        $text.IndexOf('Assert-TrustedPath') -gt $text.IndexOf('Stop-Service') -or
        $text.IndexOf('Protect-ServiceConfig') -lt 0 -or
        $text.IndexOf('Protect-ServiceConfig') -gt $text.IndexOf('New-Service')) {
        throw "Missing preflight or config protection in $name"
    }
}

$installer = Get-Content -LiteralPath (Join-Path $root 'install.ps1') -Raw
$beforeStop = ($installer -split 'Stop-Service')[0]
if ($beforeStop -notmatch 'Initialize-ServiceDirectory' -or $installer.Contains("-Filter '*.json'")) {
    throw 'Preflight must select the application config and secure both directories before stopping.'
}

# Stand in for the privileged owner without requiring elevation.
$trustedSids[1] = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$dir = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
try {
    Initialize-ServiceDirectory $dir
    $before = (Get-Acl -LiteralPath $dir).Sddl
    Assert-TrustedAcl (Get-Acl -LiteralPath $dir) -Private
    Initialize-ServiceDirectory $dir
    if ((Get-Acl -LiteralPath $dir).Sddl -ne $before) { throw 'Existing directory ACL changed' }
}
finally {
    if (Test-Path -LiteralPath $dir) { [IO.Directory]::Delete($dir) }
}
