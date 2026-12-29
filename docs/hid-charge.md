# Заряд по HID: откуда известны запросы

Код в `src/Devices/HidBattery.cs` и `src/Devices/Models/HidModels*.cs` написан на C# для Hubby. Из чужих проектов взяты номера устройств (VID и PID), байты запросов и ответов, порядок запросов и записанные ответы для самопроверки. Чужих пакетов здесь нет.

Источников два: BatteryTray и BatteryHub.

## BatteryTray

Источник: [BatteryTray](https://github.com/qu1ncky/BatteryTray), MIT, коммит `6df64dd78ea3ed1946df2b3115587c4d0e889b13`, папка `src/providers`. Он сам ссылается на проекты ниже.

Код свой, номера устройств, порядок запросов и часть записанных ответов взяты оттуда. Поэтому вместе с программой ставится `licenses/BatteryTray-NOTICE.txt`.

| Что | Файл источника | На кого он ссылается |
|---|---|---|
| Стандартное поле HID «Battery Strength» (страница 06, usage 20) | `standard_hid.rs` | описание HID Usage Tables |
| Кадр 17 байт: VXE, VGN, ATK, Lamzu, Scyrox, Pulsar, Kysona, Redragon и другие, приёмники Areson | `oem_mouse.rs` | OpenMouse, hid-pulsar, vxe-battery-tray, redragon-mouse-linux, xm2we-linux, HaloBattery, OpenLinkHub, Wireless-Device-Battery-Monitor |
| Отчёт 64 байта, страница 00, команда 83: Glorious, LAMZU, WLmouse, G-Wolves и другие | `devices/compx_page.rs` | OpenMouse, mow, GloriousBatteryMonitor, Wireless-Device-Battery-Monitor, HaloBattery, lamzu-battery, mchose-macos |
| HyperX | `devices/hyperx.rs`, `headset.rs` | HyperHeadset, HeadsetControl, ngenuity-linux-cli, HyperBatteryMonitor, open-pulsefire-haste, OpenMouse |
| Logitech: HID++, Centurion, гарнитуры, ASTRO | `logitech.rs`, `devices/centurion.rs`, `headset.rs` | Solaar, hid-logitech-hidpp, LGSTrayBattery, HeadsetControl, eh-fifty, AstroBar. Номера приёмников и мышей на кабеле: Solaar и libratbag |
| Corsair: SLIPSTREAM, Bragi, гарнитуры | `devices/corsair.rs`, `headset.rs` | ckb-next, OpenLinkHub, OpenRGB, HeadsetControl |
| ASUS ROG и TUF | `devices/asus.rs` | G-Helper, rogctl, HaloBattery, OpenAzoth, OpenRGB |
| Гарнитуры Razer | `devices/razer_audio.rs` | OpenRazer, HaloBattery, razer-kraken-v4-pro-linux, Wireless-Device-Battery-Monitor |
| Мыши: VAXEE, Ninjutso, Endgame Gear, Cooler Master, ZOWIE, ROCCAT, Finalmouse | `devices/mice_brands.rs` | перечислены в файле источника |
| Мыши: Keychron, Machenike, Darmoshark, Pulsar, MCHOSE, ATK, MSI, AJAZZ, AULA, Delux, Niceboy, Dareu, Royal Kludge | `devices/mice_platforms.rs`, `ajazz_mouse.rs`, `ajazz_ahub.rs` | то же |
| Приёмники Rongyuan (Attack Shark R3 и другие) | `rongyuan.rs` | то же |
| Мыши, которые сообщают заряд сами: Rapoo, Incott, Attack Shark, Inphic, Delux, FURYCUBE | `devices/passive_mice.rs`, `xenta.rs` | то же |
| Клавиатуры: CHERRY, ATK, VGN, AJAZZ, AULA, MCHOSE, SONiX, Alienware и другие | `devices/keyboards.rs`, `aula_mchose.rs`, `sonix_keyboard.rs` | то же |
| Гарнитуры: Audeze, AKG, Skullcandy, Alienware, Jabra, EPOS, JBL, ASUS ROG, Fractal, MOONDROP | `devices/usb_headsets.rs` | HeadsetControl, HaloBattery, Wireless-Device-Battery-Monitor, jbl-quantum-battery, jbl-quantum-linux, QuantumEngine, G-Helper |
| Гарнитуры: Sony INZONE, MCHOSE, FIFINE, ATK N9 V2, VGN, Lenovo | `headset.rs` | HeadsetControl, OpenLinkHub, HaloBattery |
| Геймпады: 8BitDo, Flydigi, GameSir, BEITONG, SHIELD, Steam Controller | `devices/controllers.rs` | SDL, ядро Linux, HaloBattery, Wireless-Device-Battery-Monitor, 8bitdo-ultimate2-linux, GamesirBatteryTray, openflydigi |
| DualSense, DualShock 4, Switch Pro, Joy-Con | `playstation.rs`, `nintendo.rs` | ядро Linux, SDL, Nintendo_Switch_Reverse_Engineering |
| Xbox через адаптер: XInput, четыре уровня | `xinput.rs` | описание XInput у Microsoft |
| SteelSeries | `steelseries.rs`, `headset.rs` | rivalcfg, HeadsetControl |
| Logitech G435 через приёмник 046D:0ACB: кадры отчёта 06 и ответ с напряжением | вне BatteryTray | [HaloBattery](https://github.com/HeyOkay/HaloBattery) (GPL-3.0), [g435-lightspeed-battery](https://github.com/fr0styJS/g435-lightspeed-battery), [logitech-g435-battery](https://github.com/deddroid/logitech-g435-battery) (MIT) |

## BatteryHub

Источник: [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) (ferloom), GPL-3.0-or-later, коммит `c023afc9ad0bcd4cea747b6e31e39ff00ea09537` от 28.12.2026, папка `src/drivers`.
Это переписанный на Rust проект krisgfx9 и участников. Hubby тоже под GPL-3.0, поэтому его можно использовать здесь.
Код в `src/Devices/Models/HidModelsHub.cs`, проверки в `src/SelfTest/SelfTestHidHub.cs`. Добавлены 993 номера: модели с уже известными запросами и несколько десятков новых способов чтения. На настоящих устройствах не проверено, часть моделей не проверена и в самом BatteryHub.

| Что | Файлы источника |
|---|---|
| Новые номера приёмников и кабелей с уже известными запросами | `compx.rs`, `compx_extra.rs`, `known_receivers.rs`, `rongyuan.rs`, `keychron.rs`, `mchose*.rs`, `rapoo.rs` |
| Мыши ATK, VGN, MADLIONS | `atk_hub.rs`, `atk_zero.rs`, `vgn_hub.rs`, `mad_g.rs`, `ml903_nearlink.rs` |
| Мыши Darmoshark, WAIZOWL, SCYROX, AUSDOM, Machenike, RAWM, IPI, ZOWIE, NZXT, ROCCAT, Xiaomi, HUAWEI, EWEADN и другие | `waizowl_ogm.rs`, `darmoshark*.rs`, `scyrox.rs`, `ausdom.rs`, `machenike.rs`, `rawm.rs`, `piao.rs`, `zowie.rs`, `nzxt.rs`, `roccat.rs`, `sxs_w910.rs`, `requested.rs`, `more_devices.rs` |
| Клавиатуры Evision, SONiX, ATK, VGN, NuPhy, Royal Kludge и другие | `evision.rs`, `sonix.rs`, `atk_hub.rs`, `nuphy.rs`, `requested.rs`, `gsky.rs`, `ikbc.rs` |
| Гарнитуры HECATE, XIBERIA, ATK Mercury, IO Graphite, ROG, HyperX, G735 и другие, микрофоны MAONO | `hecate.rs`, `xiberia.rs`, `atk_mercury.rs`, `io_graphite.rs`, `rog_*.rs`, `hyperx*.rs`, `logitech_g735.rs`, `headsets_55.rs`, `maono.rs` |
| Геймпады BIGBIG WON, GameSir, 8BitDo, Flydigi, BEITONG, DARKRIM, Legion Go | `bigbigwon.rs`, `gamesir.rs`, `eightbitdo.rs`, `flydigi.rs`, `betop.rs`, `darkrim.rs`, `legion_go.rs` |
| Logitech G435: порядок чтения через оба приёмника | `logitech_g435.rs`, он ссылается на [g435-battery-percentage](https://github.com/portyporty/g435-battery-percentage) (MIT), [TaskbarVitals](https://github.com/symNistaken/TaskbarVitals) (GPL-3.0) и [logitech-g435-battery](https://github.com/deddroid/logitech-g435-battery) (MIT) |

Из BatteryHub не взяты запросы, которые будят устройство, меняют режим, открывают сеанс или забирают радиоканал. Они перечислены в «Пропущено намеренно». Исключение одно: Logitech G435.

## Мыши и клавиатуры Razer

Код в `src/Devices/HidRazer.cs`, проверки в `src/SelfTest/SelfTestRazer.cs`. Протокол описан в OpenRazer, порядок повторов сверен с `razer.rs` из BatteryHub. На настоящих устройствах не проверено.

- Один опрос в минуту, и при открытой карточке тоже. Последний заряд показывается до 5 минут, если мышь спит или не ответила.
- Номер вопроса у моделей разный. Пробуются 1F, 3F, FF, 08 и 9F, подошедший запоминается.
- До 8 попыток на вопрос. Пока устройство занято, Hubby только ждёт ответа и не спрашивает снова.
- Ответ принимается, только если совпали номер, размер, команда и контрольная сумма: тем же отчётом пользуется Synapse.

## Правила

- Отправляются только запросы заряда и запрос «на месте ли устройство». Режимы, прошивка и настройки не трогаются. Единственное исключение: Logitech G435, о нём ниже.
- Опрашивается только точное совпадение VID, PID и коллекции. Исключение: стандартное поле, его объявляет само устройство.
- Один опрос в минуту на устройство. Клавиатуры после ответа не трогаются 5 минут, а те, которым вопрос не даёт заснуть, 35 минут. Незнакомые с общим номером, которые ни разу не ответили, спрашиваются раз в 10 минут.
- Rapoo, Incott, Attack Shark (Xenta), DualSense, DualShock, Switch, Steam Controller, Legion Go, EWEADN, Solakaka, LEOBOG GM5 SE и часть 8BitDo только слушаются, им ничего не отправляется.
- Клавиатуры из BatteryHub после ответа не трогаются 35 минут: для многих неизвестно, даёт ли вопрос им заснуть.
- Если Windows не дала прочитать описание устройства, Hubby пробует снова через 2 и 10 секунд, потом раз в минуту.
- Кто стоит на каждом месте приёмника Logitech и где у него заряд, проверяется заново раз в 10 минут, а также после сна устройства.
- Уведомление о 0 % приходит, только если ноль повторился при следующем чтении.

## Logitech G435 через приёмник

Приёмников два, и читаются они по-разному. Код в `src/Devices/HidG435.cs`, проверки в `src/SelfTest/SelfTestG435.cs`. На настоящих наушниках не проверено.
Годится только напряжение от 3000 до 4300 мВ. Процент по нему приблизительный, признака зарядки нет.

Для обоих:

- Не чаще раза в 15 минут. Прошлый заряд показывается до 30 минут.
- Если G435 уже виден по Bluetooth или через G HUB, приёмник не трогается.
- Две неудачи подряд: больше не спрашивает до перезапуска Hubby или нового подключения приёмника. Выключенные наушники неудачей не считаются.
- Закрытие, обновление и сон ждут конца чтения и не дают начать новое.

Новый приёмник 046D:0ADF (страница FF00) читается без режима прошивки, поэтому тишина не нужна:

- Порядок тот же, что в BatteryHub: открыть сеанс, начало, спросить режим, включить удалённый, спросить режим ещё раз, спросить заряд, закрыть сеанс. Если ответа нет, сеанс повторяется один раз.
- Открытый сеанс закрывается всегда, и после ошибки тоже. Команды возврата обычного режима нет ни в одном описании этого приёмника, поэтому она не отправляется.

Старый приёмник 046D:0ACB (страница FFC0) отдаёт заряд только в режиме прошивки: на это время, около секунды, звука нет, и есть небольшой риск сбоя. Отдельного выключателя нет.

- Отправляются только шесть кадров: вход, есть ли связь с наушниками, удалённый режим, вопрос о заряде, местный режим, выход. Других добавлять нельзя.
- Вопрос о заряде никогда не идёт первым: от этого приёмник зависал. Без удалённого режима он отвечает ложное напряжение.
- Начинает, только если 10 секунд ни одна программа не держит открытым звук или микрофон G435. Перед самым входом смотрит ещё раз.
  Звонок, в котором все молчат, тоже запрещает чтение. Если Windows не показывает звук G435, тишина не доказана и чтения нет.
- Если удалённый режим включался, местный режим и выход отправляются всегда, с повтором.
- Перед входом в `%APPDATA%\EdgeMixer\g435.txt` пишется `open`, после выхода `done`. Если Hubby упал посередине, следующий запуск отправляет только выход.
- Если приёмник не принял выход, больше не спрашивается до перезапуска Hubby или нового подключения.

## Пропущено намеренно

| Модель | Почему |
|---|---|
| Razer BlackShark V2 Pro (2023), Barracuda Pro, Barracuda X | перед вопросом надо включить «удалённый режим» приёмника |
| Razer BlackShark V3 и V3 Pro | от опроса теряют связь с приёмником |
| Logitech G930 | не отличить выключенные наушники от включённых |
| Logitech с HID++ 1.0 (до 2012 года) | не говорят своё имя обычным путём |
| ASTRO A50 Gen 3 | станция помнит старый заряд и не говорит, что наушники выключены |
| Poly Voyager (адаптер BT600) | перед вопросом надо открыть сеанс с адаптером, это не чтение заряда |
| ATK N9 Pro и N9 Ultra (первые) | заряд отдаётся через последовательный порт, его держит одна программа: Hubby мешал бы ATK HUB. N9 V2 поддержаны |
| Sony PULSE 3D | сообщает заряд только при изменении, нужно слушать постоянно |
| Xbox One S и Elite 2 по старому Bluetooth | то же. По Bluetooth LE заряд показывает Windows, через адаптер он читается |
| GameSir Cyclone 2, Switch Pro по кабелю | надо переключить геймпад в другой режим |
| GameSir G7 Pro 8K | неясно, что означает запрос |
| Razer Wolverine V3 Pro | вопрос не даёт геймпаду выключиться |
| Razer Kraken V3 Pro, Sony INZONE H9 и H7 (старые) | заряд отдаётся через последовательный порт |
| HECATE: пробуждение приёмника | отдельная команда, не чтение заряда. Приёмник, который без неё молчит, не виден |
| Turtle Beach Stealth 700 G3, Stealth Pro II, клавиатуры PMO Hub, ZhuAudio | перед вопросом надо открыть сеанс |
| Turtle Beach Burst II Air | вопрос забирает радиоканал у мыши |
| Yealink | перед ответом нужны несколько служебных сообщений |
| Наушники Xbox | заряд идёт через закрытый канал Windows |
| Rainy 75 | чтение слишком долгое |
| Ulanzi | вопрос сбрасывает таймер сна |
| HyperX Cloud Flight 2, Glorious Model I 2 и O 2 | сообщают заряд редко и сами, нужно слушать постоянно |
| MSI GM41 | уровень только подобран по нескольким точкам |
| ATK Battle Axe | смысл запросов неизвестен |
| RAWM на кабеле | нужно всё время писать в мышь |
| CAROTMAS Mars68 PRO на кабеле | говорит только, что заряжается, без уровня |
| Misiom Aries | заряд отдаётся через аудиодрайвер, не HID |
| Flydigi через Space Station | нужна чужая программа |
| ARDOR GAMING Fury V2 на кабеле | ничего не сообщает |
| Beoplay Portal, Armor X, GameSir и Baseus по Bluetooth LE | другой канал, не HID. Обычный заряд Bluetooth показывает Windows |
| Проводные мыши на Rongyuan | у них нет запроса заряда |
| Мыши Xenta на кабеле | говорят только, что заряжаются, без уровня |
| Неизвестные клавиатуры 320F:5088 | отвечают не все, спрашиваются только известные по названию |
| Corsair SLIPSTREAM v2 (1B1C:2B1B), K63 Wireless, старая Dark Core | в источниках нет записанных ответов |

Устройства Logitech опрашиваются, только когда не работает G HUB.

DualSense, DualShock 4 и Switch по Bluetooth присылают заряд, только пока игра или Steam включили полный отчёт. Hubby его не включает.

## Расход

Замер 2026-12-24 до добавления BatteryHub (сейчас номеров 2072), на копии, которая не могла открыть ни одно устройство: таблицы на 1079 номеров занимают 244 КБ и строятся 45 мс один раз; один круг раз в минуту занимает около 5 мс процессора. Время самих ответов устройств сюда не входит.
