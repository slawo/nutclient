# Shared by the two Windows installation entry points. The release bundles
# *-service.ps1 files next to the executable.
using namespace System.Security.AccessControl
using namespace System.Security.Principal

$trustedSids = 'S-1-5-18', 'S-1-5-32-544' # SYSTEM and local Administrators

function New-PrivateAcl([switch]$Directory) {
    $acl = if ($Directory) { [DirectorySecurity]::new() } else { [FileSecurity]::new() }
    $inherit = if ($Directory) { 'ContainerInherit,ObjectInherit' } else { 'None' }
    $acl.SetOwner([SecurityIdentifier]::new($trustedSids[1]))
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($sid in $trustedSids) {
        $acl.AddAccessRule([FileSystemAccessRule]::new(
            [SecurityIdentifier]::new($sid), 'FullControl', $inherit, 'None', 'Allow'))
    }
    return $acl
}

function Assert-TrustedAcl($Acl, [switch]$Private) {
    if ($Acl.GetOwner([SecurityIdentifier]).Value -notin $trustedSids) {
        throw 'Service paths must be owned by SYSTEM or Administrators.'
    }
    $write = [FileSystemRights]'Write,Delete,DeleteSubdirectoriesAndFiles,ChangePermissions,TakeOwnership'
    $full = @()
    foreach ($rule in $Acl.GetAccessRules($true, $true, [SecurityIdentifier])) {
        if ($rule.AccessControlType -ne 'Allow') {
            if ($Private) { throw 'Unexpected deny entry on configuration.' }
            continue
        }
        $sid = $rule.IdentityReference.Value
        if ($sid -notin $trustedSids -and ($Private -or ($rule.FileSystemRights -band $write))) {
            throw "Untrusted service path permissions for $sid"
        }
        if ($rule.FileSystemRights -eq [FileSystemRights]::FullControl) { $full += $sid }
    }
    if ($Private -and (!$Acl.AreAccessRulesProtected -or $full.Count -ne 2 -or
        $trustedSids[0] -notin $full -or $trustedSids[1] -notin $full)) {
        throw 'Could not verify private configuration permissions.'
    }
}

function Assert-TrustedPath([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Refusing linked service path $Path"
    }
    try { Assert-TrustedAcl (Get-Acl -LiteralPath $Path -ErrorAction Stop) }
    catch { throw "Unsafe permissions on $Path. $_" }
}

function Initialize-ServiceDirectory([string]$Path) {
    if (!(Test-Path -LiteralPath $Path)) {
        $dir = [IO.DirectoryInfo]::new($Path)
        $acl = New-PrivateAcl -Directory
        if ($PSVersionTable.PSEdition -eq 'Desktop') {
            $dir.Create($acl)
        } else {
            [IO.FileSystemAclExtensions]::Create($dir, $acl)
        }
    }
    Assert-TrustedPath $Path
}

function Protect-ServiceConfig([string]$Path) {
    Assert-TrustedPath $Path
    Set-Acl -LiteralPath $Path -AclObject (New-PrivateAcl) -ErrorAction Stop
    Assert-TrustedAcl (Get-Acl -LiteralPath $Path -ErrorAction Stop) -Private
}
