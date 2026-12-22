param([string]$Output="bin\Release")
$ErrorActionPreference = "Stop"
Push-Location (Join-Path $PSScriptRoot "..")
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    & "$framework\MSBuild.exe" ADManager.Modern.csproj "/p:OutputPath=$Output" /p:Configuration=Release /v:minimal /nologo
    if ($LASTEXITCODE) { throw "MSBuild failed" }
    New-Item -ItemType Directory -Force obj/Smoke | Out-Null
    & "$framework\csc.exe" /nologo /utf8output /target:exe /platform:x64 /main:Modern.Smoke /out:obj/Smoke/ADManager.Modern.exe /resource:obj\Release\ADManager.Modern.g.resources,ADManager.Modern.g.resources "/lib:$framework\WPF" /r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.DirectoryServices.dll,System.Management.dll,System.Windows.Forms.dll,System.IO.Compression.dll,System.IO.Compression.FileSystem.dll *.cs obj\Release\*.g.cs Tests\Smoke.cs
    if ($LASTEXITCODE) { throw "Test compilation failed" }
    foreach($case in 'present','client','server','denied','unsupported','restart','failed','offline','untrusted'){
        & "$PSScriptRoot\RsatSimulation.ps1" -Case $case
        if ($LASTEXITCODE) { throw "RSAT simulation failed ($case)" }
    }
    & .\obj\Smoke\ADManager.Modern.exe $Output
    if ($LASTEXITCODE) { throw "Smoke tests failed" }
} finally { Pop-Location }
