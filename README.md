# AD Manager

WPF-консоль для Windows x64 и .NET Framework 4.8.

## Скачать и запустить

Готовый `ADManager.Modern.exe` в репозиторий не кладётся: скачанный с GitHub файл Windows Defender пометил как угрозу и не дал его открыть. Конфигурация для запуска остаётся в папке [`portable`](portable).

1. Скачайте архив репозитория: **Code → Download ZIP** и распакуйте его.
2. Соберите программу на этом компьютере из каталога `Modern`:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" ADManager.Modern.csproj /p:Configuration=Release
```

3. Скопируйте `Modern\bin\Release\ADManager.Modern.exe` в папку `portable`.
4. Запустите `portable\ADManager.Modern.exe`.

Рядом с EXE должны остаться `path.xml` и папка `data`. Домен и ветки Active Directory задаются в **Настройки**. Если компьютер в домене, программа может взять DNS-имя домена из Windows.

Для чтения каталога нужна доменная учётная запись с доступом к AD. Подключение через Configuration Manager или VNC, классический `AD_manager.exe`, 7-Zip для FixBuilder и пакеты RSAT в комплект не входят: их пути указываются в настройках или кладутся в `portable\data\utils`.

## Сборка из исходников

Откройте `Modern\ADManager.Modern.csproj` в Visual Studio с разработкой классических приложений .NET Framework 4.8. Либо из каталога `Modern`:

```powershell
powershell -File Tests\Smoke.ps1
```

Готовый EXE появится в `Modern\bin\Release\ADManager.Modern.exe`. Подробности интерфейса и проверок — в [Modern/README.md](Modern/README.md).
