# Лицензия Hubby и чужие части · Licence of Hubby and third-party notices

## Hubby

Copyright (C) 2026 dimasomewhere. Hubby распространяется по GPL-3.0, полный текст в файле [LICENSE](LICENSE).

Copyright (C) 2026 dimasomewhere. Hubby is licensed under the GNU General Public License, version 3 (GPL-3.0). The full text is in [LICENSE](LICENSE).

### Additional permission under GNU GPL version 3 section 7

If you modify this Program, or any covered work, by linking or combining it with the Microsoft .NET runtime and libraries
(including WPF and Windows Forms), the Windows SDK for .NET (`Microsoft.Windows.SDK.NET.dll`) or C#/WinRT (`WinRT.Runtime.dll`),
or modified versions of those libraries, containing parts covered by the terms of their own licences, the copyright holder of
this Program grants you additional permission to convey the resulting work. Those libraries remain under their own terms, and
the Corresponding Source of the resulting work need not include their source code.

По-русски, для справки: правообладатель разрешает соединять Hubby с библиотеками Microsoft .NET и Windows SDK / WinRT и
распространять их вместе. Эти библиотеки остаются на своих условиях. Юридическую силу имеет английский текст выше.

## Чужие части · Third-party parts

У каждой части ниже своя лицензия.
Each part below keeps its own licence.

### Что входит в программу · Included in the program

| Часть · Part | Как используется · Use | Лицензия · Licence | Текст · Text |
|---|---|---|---|
| [NAudio](https://github.com/naudio/NAudio) (`NAudio.Wasapi`, `NAudio.Core` 2.2.1) | звук Windows, пакет NuGet · Windows audio, NuGet package | MIT | [installer/NAudio-LICENSE.txt](installer/NAudio-LICENSE.txt) |
| [BatteryTray](https://github.com/qu1ncky/BatteryTray) | номера устройств, порядок запросов заряда, часть записанных ответов для самопроверки · device numbers, order of the battery requests, some recorded answers for the self-test | MIT, © 2026 qu1ncky | [installer/BatteryTray-NOTICE.txt](installer/BatteryTray-NOTICE.txt) |
| [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) | номера устройств, порядок запросов заряда и разбор ответов, часть записанных ответов для самопроверки; переписано на C# в `src/Devices/Models/HidModelsHub.cs` и `src/SelfTest/SelfTestHidHub.cs` · device numbers, battery requests and how the answers are read, some recorded answers for the self-test; rewritten in C# | GPL-3.0-or-later, © ferloom; исходный проект на C++ · original C++ project: krisgfx9 и участники · and contributors | [LICENSE](LICENSE) |
| [Geist](https://github.com/vercel/geist-font) | шрифт интерфейса, изменён скриптом `fonts/make.py` · interface font, modified by `fonts/make.py` | SIL Open Font License 1.1 | [fonts/OFL.txt](fonts/OFL.txt) |
| [.NET](https://github.com/dotnet/runtime), [WPF](https://github.com/dotnet/wpf), [Windows Forms](https://github.com/dotnet/winforms) | среда выполнения, вложена в установщик · runtime, inside the installer | MIT | [.NET](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT), [WPF](https://github.com/dotnet/wpf/blob/main/LICENSE.TXT), [Windows Forms](https://github.com/dotnet/winforms/blob/main/LICENSE.TXT) |
| Windows SDK for .NET (`Microsoft.Windows.SDK.NET.dll`) | функции Windows · Windows functions | [условия Microsoft · Microsoft terms](https://aka.ms/WinSDKLicenseURL) | [installer/Windows-SDK-NOTICE.txt](installer/Windows-SDK-NOTICE.txt) |
| [C#/WinRT](https://github.com/microsoft/CsWinRT) (`WinRT.Runtime.dll`) | функции Windows · Windows functions | MIT | [installer/Windows-SDK-NOTICE.txt](installer/Windows-SDK-NOTICE.txt) |

Установщик собирается программой [Inno Setup](https://jrsoftware.org/isinfo.php), у неё своя лицензия.
The installer is built with [Inno Setup](https://jrsoftware.org/isinfo.php), which has a licence of its own.

## Протоколы устройств · Device protocols

Откуда известны запросы заряда по HID и на какие проекты ссылаются BatteryTray и BatteryHub, написано в [docs/hid-charge.md](docs/hid-charge.md).
Протокол мышей и клавиатур Razer описан в проекте [OpenRazer](https://github.com/openrazer/openrazer) (GPL-2.0); его код сюда не включён.
Таблица «напряжение и заряд» для Logitech (13 точек, `src/Devices/Models/HidModelsBrands.cs`) совпадает с таблицей [Solaar](https://github.com/pwr-Solaar/Solaar) (GPL-2.0 или новее).
Порядок запроса заряда Logitech G435 известен из проектов [HaloBattery](https://github.com/HeyOkay/HaloBattery) (GPL-3.0), [g435-lightspeed-battery](https://github.com/fr0styJS/g435-lightspeed-battery) и [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) (GPL-3.0), который ссылается на [logitech-g435-battery](https://github.com/deddroid/logitech-g435-battery) (MIT), [g435-battery-percentage](https://github.com/portyporty/g435-battery-percentage) (MIT) и [TaskbarVitals](https://github.com/symNistaken/TaskbarVitals) (GPL-3.0); код в `src/Devices/HidG435.cs` свой.

The sources of the HID battery requests, and the projects BatteryTray and BatteryHub refer to, are listed in [docs/hid-charge.md](docs/hid-charge.md) (in Russian).
The protocol of Razer mice and keyboards is documented by [OpenRazer](https://github.com/openrazer/openrazer) (GPL-2.0); none of its code is included.
The voltage table for Logitech devices (13 points, `src/Devices/Models/HidModelsBrands.cs`) is the same as that of [Solaar](https://github.com/pwr-Solaar/Solaar) (GPL-2.0 or later).
The battery request of the Logitech G435 is known from [HaloBattery](https://github.com/HeyOkay/HaloBattery) (GPL-3.0), [g435-lightspeed-battery](https://github.com/fr0styJS/g435-lightspeed-battery) and [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) (GPL-3.0), which refers to [logitech-g435-battery](https://github.com/deddroid/logitech-g435-battery) (MIT), [g435-battery-percentage](https://github.com/portyporty/g435-battery-percentage) (MIT) and [TaskbarVitals](https://github.com/symNistaken/TaskbarVitals) (GPL-3.0); the code in `src/Devices/HidG435.cs` is our own.

## Названия и логотипы · Names and logos

Названия и логотипы Discord, Spotify, Google Chrome и других программ и устройств принадлежат их владельцам. Они показаны,
только чтобы было понятно, о какой программе или устройстве речь. Hubby не связан с этими компаниями и не одобрен ими.
Значки приложений программа берёт из самих установленных приложений.

The names and logos of Discord, Spotify, Google Chrome and other programs and devices belong to their owners. They are shown only to
tell which program or device is meant. Hubby is not affiliated with or endorsed by these companies.
The program takes the icons of apps from the installed apps themselves.
