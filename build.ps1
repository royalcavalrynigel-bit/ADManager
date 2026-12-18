param([switch]$Test)
$ErrorActionPreference = 'Stop'
if ($Test) {
    & "$PSScriptRoot\Modern\Tests\Smoke.ps1"
} else {
    & "$PSScriptRoot\build.cmd"
    if ($LASTEXITCODE) { throw "MSBuild failed ($LASTEXITCODE)" }
}
