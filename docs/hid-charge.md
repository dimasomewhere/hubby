# Заряд по HID: откуда известны запросы

Код в `src/Devices/HidBattery.cs` и `src/Devices/Models/HidModels*.cs` свой. Из чужих проектов взяты только факты: номера устройств (VID и PID), байты запросов и ответов, записанные ответы для самопроверки. Чужого кода и пакетов здесь нет.

Главный источник: [BatteryTray](https://github.com/qu1ncky/BatteryTray), MIT, коммит `6df64dd78ea3ed1946df2b3115587c4d0e889b13`, папка `src/providers`. Он сам ссылается на проекты ниже.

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

## Правила

- Отправляются только запросы заряда и запрос «на месте ли устройство». Режимы, прошивка и настройки не трогаются.
- Опрашивается только точное совпадение VID, PID и коллекции. Исключение: стандартное поле, его объявляет само устройство.
- Один опрос в минуту на устройство. Клавиатуры после ответа не трогаются 5 минут, а те, которым вопрос не даёт заснуть, 35 минут. Незнакомые с общим номером, которые ни разу не ответили, спрашиваются раз в 10 минут.
- Rapoo, Incott, Attack Shark (Xenta), DualSense, DualShock, Switch и Steam Controller только слушаются, им ничего не отправляется.
- Logitech G435 через приёмник не опрашивается: для этого его надо перевести в режим прошивки, и звук пропадает.

## Пропущено намеренно

| Модель | Почему |
|---|---|
| Logitech G435 через приёмник | заряд отдаётся только в режиме прошивки, звук прерывается |
| Razer BlackShark V2 Pro (2023), Barracuda Pro, Barracuda X | перед вопросом надо включить «удалённый режим» приёмника |
| Razer BlackShark V3 и V3 Pro | от опроса теряют связь с приёмником |
| Logitech G930 | не отличить выключенные наушники от включённых |
| Logitech с HID++ 1.0 (до 2012 года) | не говорят своё имя обычным путём |
| ASTRO A50 Gen 3 | станция помнит старый заряд и не говорит, что наушники выключены |
| ROG Strix Scope RX TKL Wireless Deluxe | источники не знают, где в ответе заряд |
| Poly Voyager (адаптер BT600) | перед вопросом надо открыть сеанс с адаптером, это не чтение заряда |
| ASUS ROG Strix Go 2.4 | в источниках не объяснено, что означает запрос |
| ATK N9 Pro и N9 Ultra (первые) | заряд отдаётся через последовательный порт, его держит одна программа: Hubby мешал бы ATK HUB. N9 V2 поддержаны |
| Sony PULSE 3D | сообщает заряд только при изменении, нужно слушать постоянно |
| Xbox One S и Elite 2 по старому Bluetooth | то же. По Bluetooth LE заряд показывает Windows, через адаптер он читается |
| 8BitDo в режиме D-input, GameSir Cyclone 2, Switch Pro по кабелю | надо переключить геймпад в другой режим |
| Проводные мыши на Rongyuan | у них нет запроса заряда |
| Мыши Xenta на кабеле | говорят только, что заряжаются, без уровня |
| Неизвестные клавиатуры 320F:5088 | отвечают не все, спрашиваются только известные по названию |
| Corsair SLIPSTREAM v2 (1B1C:2B1B), K63 Wireless, старая Dark Core | в источниках нет записанных ответов |

Устройства Logitech опрашиваются, только когда не работает G HUB.

DualSense, DualShock 4 и Switch по Bluetooth присылают заряд, только пока игра или Steam включили полный отчёт. Hubby его не включает.

## Расход

Замер 2026-12-24 на копии, которая не могла открыть ни одно устройство: таблицы на 1079 номеров занимают 244 КБ и строятся 45 мс один раз; один круг раз в минуту занимает около 5 мс процессора. Время самих ответов устройств сюда не входит.
