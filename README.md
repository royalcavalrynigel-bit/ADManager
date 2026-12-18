# AD Manager Modern

## Скачать и запустить

Для Windows 10 и 11 x64 с .NET Framework 4.8. Готовая программа входит в архив.

1. [Скачайте ZIP с версией Hi-Tech](https://github.com/royalcavalrynigel-bit/ADManager/archive/refs/heads/codex/hitech.zip) или выберите ветку **codex/hitech** и нажмите **Code → Download ZIP**.
2. Распакуйте архив целиком.
3. Откройте **portable** и запустите **ADManager.Modern.exe**. Для переноса на рабочий компьютер достаточно папки **portable** целиком.

Сборка не подписана. Контрольная сумма SHA-256 находится в [ADManager.Modern.exe.sha256](portable/ADManager.Modern.exe.sha256). Для сверки из корня распакованного архива в PowerShell выполните

    Get-FileHash .\portable\ADManager.Modern.exe -Algorithm SHA256

## Сборка из исходников для разработчиков

Для самостоятельной сборки из корня репозитория выполните

    .\build.cmd

Запускайте **Modern\bin\Release\ADManager.Modern.exe**. Для переноса на другой компьютер можно скопировать папку Release. Устанавливать старую версию, скачивать пакеты NuGet или подключаться к домену для сборки не требуется.

В Visual Studio откройте Modern\ADManager.Modern.csproj и выберите Release. Для разработки рекомендуется .NET Framework 4.8 Developer Pack.

## Автономные проверки WPF

    .\build.ps1 -Test

Если запуск сценариев PowerShell разрешён, выполните команду выше. Тесты используют демонстрационные данные. Результаты находятся в Modern\obj\Smoke. Запускайте проверки в интерактивном сеансе Windows.

## Первый запуск

Укажите домен и ветки Active Directory в настройках. Для чтения AD нужна учётная запись с соответствующими правами. Папка portable содержит шаблоны. Сборка добавляет в выходную папку только отсутствующие path.xml и data\config\optiones.ini. Без них программа использует встроенные значения по умолчанию. Не размещайте рабочие настройки в репозитории.

Для отдельных операций требуются внешние инструменты. Configuration Manager, VNC, 7-Zip для FixBuilder и пакеты RSAT в комплект не входят. Телефонный справочник, IP-телефония и запуск классического приложения доступны только при наличии дополнительного AD_manager.exe рядом с EXE. [Подробности](Modern/README.md).
