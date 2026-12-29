# Сборка Hubby

[English below](#building-hubby)

## Что нужно

- Windows 10 (сборка 19041) или новее, x64
- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)
- интернет при первой сборке: NuGet скачает NAudio и части Windows SDK
- [Inno Setup 7](https://jrsoftware.org/isdl.php), только для установщика

## Программа

```powershell
dotnet build EdgeMixer.csproj -c Release
.\bin\Release\net10.0-windows10.0.19041.0\Hubby.exe
```

Проект называется EdgeMixer: это прежнее имя Hubby. Его сохранили папка настроек и запись автозапуска. Файл программы с версии 0.1.9 называется `Hubby.exe`.
Предупреждение WFO0003 при сборке известно, это не ошибка.

Настройки и журнал лежат в `%APPDATA%\EdgeMixer`. Своя сборка берёт те же настройки, что и установленный Hubby.
Одновременно работает только одна копия, поэтому перед запуском своей закройте установленную.

## Самопроверка

```powershell
Start-Process .\bin\Release\net10.0-windows10.0.19041.0\Hubby.exe '--self-test', "$PWD\report.txt" -Wait
Select-String -Path report.txt -Pattern '^FAIL'
```

В отчёте каждая строка начинается с `ok` или `FAIL`. Проверка идёт около двух минут на выдуманных приложениях и устройствах. Не двигайте в это время мышь.

## Установщик

```powershell
.\installer\build.ps1 -Out C:\hubby-setup
```

Получится `Hubby-<версия>-x64-setup.exe`, .NET уже внутри. Inno Setup и .NET скрипт ищет в обычных местах.
Если не нашёл, укажите путь сам: `-Inno <путь к ISCC.exe>`, `-Dotnet <путь к dotnet.exe>`.
С `-Try` получается отдельная пробная копия, которая не трогает установленный Hubby и его автозапуск.

## Если вы раздаёте свою сборку

Hubby распространяется по [GPL-3.0](LICENSE): вместе со своей сборкой дайте её исходный код под той же лицензией.

Пожалуйста, поменяйте два значения:

| Что | Где | Зачем |
|---|---|---|
| ID приложения Discord | [`DiscordVoice.cs`, строка 30](src/Discord/DiscordVoice.cs#L30), `ClientId` | иначе ваша сборка представится в Discord как Hubby |
| Адрес обновлений | [`Updates.cs`, строка 42](src/App/Updates.cs#L42), `Repository` | иначе ваша сборка предложит обновиться до официального Hubby |

Своё приложение создаётся на [странице разработчиков Discord](https://discord.com/developers/applications). Адрес переадресации (Redirect): `http://localhost`.
Client Secret не нужен. Пока Discord не одобрил приложение, голоса доступны только его владельцу и приглашённым тестерам.

Обновления берутся из последнего выпуска репозитория: тег `v<версия>`, файл `Hubby-<версия>-x64-setup.exe`.

Лицензия Hubby, чужие части и их лицензии: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

# Building Hubby

**You need** Windows 10 (build 19041) or newer, x64, the [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) and, for the installer only, [Inno Setup 7](https://jrsoftware.org/isdl.php). The first build downloads packages from NuGet.

```powershell
# the program (EdgeMixer is the former name of Hubby; the program file is Hubby.exe since 0.1.9; the warning WFO0003 is known)
dotnet build EdgeMixer.csproj -c Release

# the self-test, about two minutes: every line of the report starts with ok or FAIL
Start-Process .\bin\Release\net10.0-windows10.0.19041.0\Hubby.exe '--self-test', "$PWD\report.txt" -Wait
Select-String -Path report.txt -Pattern '^FAIL'

# the installer; add -Inno or -Dotnet if the tools are not found
.\installer\build.ps1 -Out C:\hubby-setup
```

Your build uses the same settings folder as an installed Hubby, `%APPDATA%\EdgeMixer`. Only one copy runs at a time, so close the installed one first.

**If you pass your build on**, the [GPL-3.0](LICENSE) asks you to offer its source code under the same licence. Please also use your own values for:

- the Discord application ID: [`DiscordVoice.cs`, line 30](src/Discord/DiscordVoice.cs#L30), `ClientId`. Create an application on the [Discord developer page](https://discord.com/developers/applications) with the redirect `http://localhost`. No Client Secret is needed. Until Discord approves it, voices work only for its owner and invited testers;
- the update address: [`Updates.cs`, line 42](src/App/Updates.cs#L42), `Repository`. Otherwise your build will offer to update to the official Hubby.

The licence of Hubby, third-party parts and their licences: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
