@echo off
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "%~dp0Modern\ADManager.Modern.csproj" /p:Configuration=Release /v:minimal /nologo
exit /b %errorlevel%
