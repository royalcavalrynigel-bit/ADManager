# Run in a separate process. No elevation, transport or servicing operations.
param([ValidateSet('present','client','server','denied','unsupported','restart','failed','offline','untrusted')][string]$Case)
$ErrorActionPreference='Stop'
$global:mockscenario=$Case
$global:mockadded=$false
$global:mockcleaned=$false
$global:mockcopied=$false
$global:mockconnected=$false
$global:mockstatus=@()
function New-PSSessionOption {param($OpenTimeout) return 'simulation'}
function New-PSSession {param($ComputerName,$SessionOption) $global:mockconnected=$true; return 'simulation'}
function Remove-PSSession {param($Session) $global:mockconnected=$false}
function Copy-Item {param($LiteralPath,$ToSession,$Destination,[switch]$Recurse,$ErrorAction) $global:mockcopied=$true}
function Get-ChildItem {param($LiteralPath,$Filter,[switch]$Force,[switch]$File,[switch]$Recurse) [pscustomobject]@{FullName='demo.cab';Extension='.cab'}}
function Get-AuthenticodeSignature {param($LiteralPath) [pscustomobject]@{Status=if($global:mockscenario -eq 'untrusted'){'NotSigned'}else{'Valid'};SignerCertificate=@{Subject='CN=Microsoft Windows, O=Microsoft Corporation, C=US'}}}
function Add-Content {param($LiteralPath,$Encoding,$Value) $global:mockstatus+=$Value}
function Get-WindowsCapability {param([switch]$Online,$Name) [pscustomobject]@{State=if($global:mockadded -and $global:mockscenario -ne 'failed'){'Installed'}else{'NotPresent'}}}
function Add-WindowsCapability {
    param([switch]$Online,$Name,$Source,[switch]$LimitAccess)
    if($Name -ne 'Rsat.ActiveDirectory.DS-LDS.Tools~~~~0.0.1.0' -or !$Online){throw 'Unexpected component'}
    if($global:mockscenario -eq 'offline' -and (!$LimitAccess -or !$Source -or !$global:mockcopied)){throw 'Invalid source'}
    $global:mockadded=$true
    [pscustomobject]@{RestartNeeded=$global:mockscenario -eq 'restart'}
}
function Install-WindowsFeature {param($Name,[switch]$IncludeAllSubFeature,[switch]$IncludeManagementTools) $global:mockadded=$true;[pscustomobject]@{RestartNeeded='No'}}
function Get-WindowsFeature {param($Name) [pscustomobject]@{Installed=$global:mockadded}}
function Test-Path {param($Path) return $true}
function Invoke-Command {
    param($Session,$ScriptBlock,$ArgumentList,$ErrorAction)
    if(!$global:mockconnected){throw 'Missing session'}
    if($ScriptBlock.ToString().Contains('Get-CimInstance')){
        if($global:mockscenario -eq 'denied'){throw 'No admin'}
        if($global:mockscenario -eq 'unsupported'){throw 'Unsupported build'}
        return [pscustomobject]@{OS='Windows';Version='test';Arch='AMD64';Installed=$global:mockscenario -eq 'present';Console=$true;Server=$global:mockscenario -eq 'server'}
    }
    if($ScriptBlock.ToString().Contains('New-Item')){return 'mock-target'}
    if($ScriptBlock.ToString().Contains('Remove-Item')){$global:mockcleaned=$true;return}
    if(!$ScriptBlock.ToString().Contains('Add-WindowsCapability')){throw 'Unexpected operation'}
    & $ScriptBlock @ArgumentList
}
$inputSource=if($Case -in 'offline','untrusted'){'mock-source'}else{''}
& "$PSScriptRoot\..\..\portable\Install-Rsat.ps1" -Target 'test.invalid' -StatusFile 'mock' -Source $inputSource
$expected=if($Case -in 'denied','unsupported','failed','untrusted'){1}else{0}
if($LASTEXITCODE -ne $expected -or $global:mockconnected -or
    $global:mockadded -ne ($Case -notin 'present','denied','unsupported','untrusted') -or
    ($Case -eq 'untrusted' -and $global:mockcopied) -or
    ($Case -eq 'offline' -and !$global:mockcleaned)){throw "Unexpected outcome for $Case. rc $LASTEXITCODE. $global:mockstatus"}
"OK RSAT simulation $Case"
exit 0
