# AD Manager Modern

## Сборка из GitHub

На Windows 10 или 11 x64 с .NET Framework 4.8 скачайте **Code → Download ZIP** с нужной ветки и распакуйте архив целиком. В PowerShell из корня репозитория выполните

    powershell.exe -NoProfile -File .\build.ps1

Запускайте **Modern\bin\Release\ADManager.Modern.exe**. Для переноса на другой компьютер можно скопировать папку Release. Устанавливать старую версию, скачивать пакеты NuGet или подключаться к домену для сборки не требуется.

В Visual Studio откройте Modern\ADManager.Modern.csproj и выберите Release. Для разработки рекомендуется .NET Framework 4.8 Developer Pack.

## Автономные проверки WPF

    powershell.exe -NoProfile -File .\build.ps1 -Test

Тесты используют демонстрационные данные. Результаты находятся в Modern\obj\Smoke. Запускайте проверки в интерактивном сеансе Windows.

## Первый запуск

Укажите домен и ветки Active Directory в настройках. Для чтения AD нужна учётная запись с соответствующими правами. Папка portable содержит шаблоны. Сборка добавляет в выходную папку только отсутствующие path.xml и data\config\optiones.ini. Без них программа использует встроенные значения по умолчанию. Не размещайте рабочие настройки в репозитории.

Для отдельных операций требуются внешние инструменты. Configuration Manager, VNC, 7-Zip для FixBuilder и пакеты RSAT в комплект не входят. Телефонный справочник, IP-телефония и запуск классического приложения доступны только при наличии дополнительного AD_manager.exe рядом с EXE. [Подробности](Modern/README.md).
