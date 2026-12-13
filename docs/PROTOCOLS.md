# Battery reader notes

These adapters send battery/name/capability reads. They do not enable host mode,
change onboard-memory mode, pair devices, write profiles or configure lighting.

## Logitech

HID++ report header: report ID, device index, feature index, function/software ID.
Long report `11` is 20 bytes; short `10` is 7. Direct devices use `FF`; receiver
targets use `01` through `06`. Only the vendor collections `FF00:0001`,
`FF00:0002`, and `FF43:0202` are probed. Other Logitech vendor collections can
use unrelated report formats and must not receive HID++ requests.

Root feature `0000`, function 0 resolves each requested feature ID dynamically.
The client rotates software IDs 8–15 and accepts only responses matching target,
feature and full function/software byte. Unsolicited events and other clients'
replies are ignored. Already queued input is drained with a time/packet bound.
Feature indices are discarded on rediscovery, including re-pairing a receiver.
Polling exclusions are per target: a G HUB mouse reading for slot 1 skips only
slot 1, leaving a keyboard in slot 2 eligible. A completed HID++ scan that returns
readings prevents redundant scans through other collections of that receiver.
HID++ device type and G HUB's `deviceType` identify keyboards independently of
their model names. Windows cached properties do not suppress direct polls.

| Feature | Query | Response payload |
| --- | --- | --- |
| `1004` Unified Battery | function 0 capabilities; function 1 status | Capabilities byte 1 bit 1 says whether state of charge is supported. Status bytes: percentage, battery-level mask, charging status, external power. Without the capability, display the named band rather than converting it to a percentage. |
| `1000` Battery Status | function 0 | Percentage, next level, charging state. Zero means unavailable. Charging status 4 means slow charging; it differs from Unified Battery's status 4 (error). |
| `1001` Battery Voltage | function 0 | Big-endian millivolts, flags. Bit 7 means external power; low three bits 0 charging, 1 full, 2 not charging. Discharging voltage can yield an explicitly marked approximate percentage. Externally powered voltage is not converted to a false full battery. |
| `0005` Name and Type | functions 0, 1, 2 | Name byte count, UTF-8 fragments, device category. |

The fallback curve is an interpolated generic rechargeable-cell curve, not a
calibrated manufacturer model. It cannot promise parity with G HUB. When G HUB's
local read-only service is available, its own percentage is preferred, using
`GET /devices/list` followed by `GET /battery/{id}/state` over the loopback JSON
WebSocket. Only active devices and valid percentages are accepted. This protocol
is undocumented and failures fall back to the device reader.

Real G502 capture (receiver `046D:C539`, target 1): root lookup resolves `1001` to
index 6; status `11 01 06 0B 10 3F 00 ...` contains **4159 mV**, not a literal
percentage. The fallback gives **≈98%** while the G HUB service reports **99%**.
This packet is exercised by the unit tests.

Primary references: [Logitech](https://github.com/Logitech/cpg-docs/tree/master/hidpp20),
[Linux HID++](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-logitech-hidpp.c),
[G HUB IPC](https://github.com/andyvorld/LGSTrayBattery/blob/master/LGSTrayCore/Managers/GHubManager.cs).

## AULA / Compx keyboard receivers

The shared receiver ID `3554:FA09` and collection `FF02:0002` are not enough
to infer a keyboard model. Battree labels these devices **Compx 2.4 GHz
keyboard**.

Report-13 firmware uses a 20-byte input/output report. Its read-only battery
query is `13 4A`, zero-padded through byte 18 with byte 19 equal to the sum of
bytes 0–18. A reply must match the report/command, fragment header `01 00 02`,
checksum, and a 1–100 level. State `01` reports the level; state `10` reports
external power without a percentage or charging claim. A captured hardware
reply reported 99%.

Compatible report-8 firmware uses the 17-byte query `08 04`, zero-padded
through byte 15, with checksum `(55 - sum(bytes 0..15)) & FF` at byte 16.
Replies must match the report, command, checksum, and a 0–100 level; byte 7
indicates charging.

No pairing, lighting, or configuration commands are sent.

References: [LEOBOG Hi75C Pro support report](https://github.com/HeyOkay/HaloBattery/issues/257),
[AULA F75 configurator](https://github.com/TrueIG/AULA-F75-configurator/tree/main/src),
[captured battery replies](https://github.com/PyFlat/Device-Battery-Info/blob/main/tests/DeviceBatteryInfo.Tests/AulaProtocolTests.cs),
[independent battery query specification](https://github.com/ushineko/sanshoku/blob/main/specs/013-aula-f75.md).
These adapters have not been tested with physical keyboards in this project.

## Corsair keyboards

The Bragi battery read is `02 0F 00`, preceded by the route (and a report-ID zero
for unnumbered collections). Replies must match route, command and successful
status; the little-endian value is tenths of a percent. Two matching battery
replies are required because the reply does not echo the property ID.

`VendorBatteryProfiles.CorsairChannels` records both route and device type:

| Keyboard / connection | PID | Route |
| --- | --- | --- |
| K57 receiver / cable | `1B62` / `1B6E` | `0A` / `08` |
| K65 Plus receiver / cable variants | `2B07` / `2B10`, `2B11`, `2B23` | `09` / `08` |
| K70 Pro Mini cable | `1BB6` | `08` |
| K100 Air cable | `1BAB` | `08` |
| K70 Core TKL Wireless cable | `2B02` | `08` |
| Multipoint Slipstream receiver | `1BA6` | `09` mouse, `0A` keyboard |

A K65 Plus is a keyboard even though its receiver uses child 1. Shared receiver
channels have separate identities. An existing iCUE/direct reading suppresses
only its matching identity. No software-mode, lighting or pairing commands are
sent. A model that refuses the read remains unavailable. Charging is unknown
on this direct Bragi path; no charging query has been added.

References: [ckb-next device IDs](https://github.com/ckb-next/ckb-next/blob/master/src/daemon/usb.h),
[OpenLinkHub device IDs](https://github.com/jurkovic-nikola/OpenLinkHub/blob/main/src/devices/devices.go),
[K65 Plus cable](https://github.com/jurkovic-nikola/OpenLinkHub/blob/main/src/devices/k65plusWU/k65plusWU.go),
[K65 Plus receiver](https://github.com/jurkovic-nikola/OpenLinkHub/blob/main/src/devices/k65plusWdongle/k65plusWdongle.go),
[K70 Pro Mini](https://github.com/jurkovic-nikola/OpenLinkHub/blob/main/src/devices/k70pmWU/k70pmWU.go),
[K100 Air](https://github.com/jurkovic-nikola/OpenLinkHub/blob/main/src/devices/k100airWU/k100airWU.go),
[K70 Core TKL](https://github.com/jurkovic-nikola/OpenLinkHub/blob/main/src/devices/k70coretklWU/k70coretklWU.go).
These additions are protocol-derived and hardware untested in this project.

## Razer keyboards

Keyboard battery/charging reads reuse the existing 91-byte feature-report
framing and strict response/checksum validation. Read commands are class `07`,
command `80` for level and `84` for charging. Level is scaled from 0–255.
Both commands use the same model-specific transaction and USB interface:

| Keyboard | Cable PID, transaction, interface | Receiver PID, transaction, interface |
| --- | --- | --- |
| BlackWidow V3 Pro | `025A`, `3F`, 2 | `025C`, `9F`, 2 |
| BlackWidow V3 Mini HyperSpeed | `0258`, `1F`, 3 | `0271`, `9F`, 3 |
| BlackWidow V4 Mini HyperSpeed | `02B9`, `1F`, 3 | `02BA`, `9F`, 3 |
| DeathStalker V2 Pro | `0292`, `1F`, 3 | `0290`, `9F`, 2 |
| DeathStalker V2 Pro TKL | `0298`, `1F`, 3 | `0296`, `9F`, 2 |
| BlackWidow V4 TKL HyperSpeed | `02D7`, `1F`, 3 | `02D5`, `9F`, 2 |
| BlackWidow V4 Low Profile TKL HyperSpeed | `02D4`, `1F`, 3 | `02D2`, `9F`, 2 |
| Joro | `02CD`, `1F`, 3 | — |

Vendor ID must be `1532`. Wired-only BlackWidow/Huntsman models are not added
to the battery allowlist. Existing mouse interfaces and transaction IDs remain
in the mouse mapping. No keyboard configuration commands are sent.

References: [OpenRazer keyboard requests and interfaces](https://github.com/openrazer/openrazer/blob/master/driver/razerkbd_driver.c),
[model IDs](https://github.com/openrazer/openrazer/blob/master/driver/razerkbd_driver.h).
These additions are protocol-derived and hardware untested in this project.

## ASUS ROG

Each probe is limited to explicit USB product IDs and vendor collections. Mouse
queries are `[report ID, 12, 07]`, zero-padded to the descriptor's output length.
Replies must echo the report ID and command. Mouse percentage is byte 5 and
charging is byte 10. Older Chakram/Keris models use a 0–4 band; a zero without a
charging flag is standby rather than an empty battery. `FF AA` is an error.

Azoth keyboard queries use `12 01`, level byte 6, charging byte 9. The Harpe II
receiver uses report ID 3 on `mi_02&col03`. The OMNI receiver uses its independent
mouse (`FF01:0003`, report 3) and keyboard (`FF00:0002`, report 2) channels.

Pelta and Delta II use report `CC`, `12 07` (level byte 6), followed by `12 08`
(charge byte 5). Cetra SpeedNova `0B05:1AD3` uses the same battery query with
left/right/case levels in bytes 6/7/8; charge bits 0/1 identify left/right charging.
Unsupported or invalid individual levels are skipped.

These implementations are based on the original driver's field layouts in
[G-Helper's peripheral sources](https://github.com/seerge/g-helper/tree/main/app/Peripherals).
They have not been validated with physical ASUS hardware in this project.

## DAREU EK75

Allowlist: wired `260D:0101` and receiver `260D:0042`, vendor page `FF00`,
65-byte feature reports with report ID zero. The 64-byte vendor payload has
target/status, payload size, command class, command, profile, unused byte,
then data. Battery reads use size 3, class 7, command `80`, profile zero.
Ready replies must match target, class and command. Level/max at vendor bytes
7/8 determines the percentage; status is not interpreted as charging.

The receiver first receives class 0 command `A0`, size 7. Only connected slots
reporting keyboard PID `0101` receive a battery query, with target `(slot+1)<<4`.
Each slot has its own identity. Feature reads retry with a cancellation-aware
10 ms delay, at most 20 times. No lighting, pairing or configuration commands
are sent. Receiver routing is protocol-derived and hardware untested here.

References: [official DAREU device driver](https://dr.dareu.com/js/device/tgdevice.js),
[EK75 device profile](https://dr.dareu.com/products/0101/0101.json),
[independent EK75 protocol investigation](https://github.com/mateusands/open-ek75/blob/main/PROTOCOL.md).

## Akko / MonsGeek keyboard receivers

Allowlist: `3151:5037`, `5038`, `503A`, and `5006` only when the product name
contains `keyboard`. Require `FFFF:0002` and a 65-byte feature report with ID
zero. Other vendor collections and wired firmware are excluded.

Vendor payload byte 0 carries `8F` (keyboard version), `FC` (retrieve response)
or `F7` (receiver status). Payload byte 7 is the one's complement of the command;
remaining request bytes are zero. Forwarding `8F` clears the old response cache.
At most eight `FC` reads, 50 ms apart, wait for a matching version reply before
requesting telemetry. This prevents the receiver's cached battery from keeping
an unresponsive keyboard apparently current. `F7` has no command echo; validate
its full nine-byte structure, paired/ready state, battery range, and charging
boolean. An uninitialized zero level is unavailable. Telemetry remains labelled
receiver cached. In this firmware `83` is polling rate, so it is not used as a
battery query despite an inconsistent overview in the reference.

Reference: [MonsGeek/Akko protocol and firmware investigation](https://github.com/echtzeit-solutions/monsgeek-akko-linux/blob/master/docs/PROTOCOL.md).
These paths are protocol-derived and have not been hardware-tested here.

## Windows and other headsets

Connected BLE devices exposing the standard Battery Service get uncached GATT
reads. The Windows Bluetooth device property fallback is explicitly labelled
driver cached; its property GUID is undocumented and may change between Windows
versions. Connected-state checks prevent known disconnected devices being treated
as current. Charging is unknown unless a protocol explicitly reports it.

The separately bundled HeadsetControl 4.3.0 is invoked with `-b -o json`. Its API
1.9 fields are `device`, `id_vendor`, `id_product` and `battery.status/level`.
Only `BATTERY_AVAILABLE` and `BATTERY_CHARGING` with a level in 0–100 are accepted.
Voltage-bearing/Logitech helper results are labelled estimates. The helper is
bounded by an eight-second timeout and is terminated if it exceeds that bound.

Reference: [HeadsetControl 4.3.0 source](https://github.com/Sapd/HeadsetControl/tree/4.3.0).
