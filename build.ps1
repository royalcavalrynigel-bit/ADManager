param([switch]$Test)
$ErrorActionPreference = 'Stop'
if ($Test) {
    & "$PSScriptRoot\Modern\Tests\Smoke.ps1"
} else {
    $msbuild = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'
    & $msbuild "$PSScriptRoot\Modern\ADManager.Modern.csproj" /p:Configuration=Release /v:minimal /nologo
    if ($LASTEXITCODE) { throw "MSBuild failed ($LASTEXITCODE)" }
}
