# AD Manager

WPF-консоль для Windows x64 и .NET Framework 4.8.

## Скачать и запустить

1. Откройте папку [`portable`](portable).
2. Скачайте её целиком или возьмите архив репозитория: **Code → Download ZIP**.
3. Запустите `portable\ADManager.Modern.exe`.

Рядом с EXE должны остаться `path.xml` и папка `data`. Домен и ветки Active Directory задаются в **Настройки**. Если компьютер в домене, программа может взять DNS-имя домена из Windows.

Для чтения каталога нужна доменная учётная запись с доступом к AD. Подключение через Configuration Manager или VNC, классический `AD_manager.exe`, 7-Zip для FixBuilder и пакеты RSAT в комплект не входят: их пути указываются в настройках или кладутся в `portable\data\utils`.

## Сборка из исходников

Откройте `Modern\ADManager.Modern.csproj` в Visual Studio с разработкой классических приложений .NET Framework 4.8. Либо из каталога `Modern`:

```powershell
powershell -File Tests\Smoke.ps1
```

Готовый EXE появится в `Modern\bin\Release\ADManager.Modern.exe`. Подробности интерфейса и проверок — в [Modern/README.md](Modern/README.md).
