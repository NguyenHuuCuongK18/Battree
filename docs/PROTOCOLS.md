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

## LEOBOG Hi75C Pro / CompX keyboard receiver

The Hi75C receiver was tested as `3554:FA09`, collection `FF02:0002`, with
20-byte report-13 input/output. Its read-only battery query is `13 4A`, zero
padded through byte 18 with byte 19 equal to the sum of bytes 0–18. A reply
must match the report/command, fragment header `01 00 02`, checksum, and a
1–100 level. State `01` reports the level; state `10` reports external power
without a percentage or charging claim. A captured hardware reply reported
99%.

Compatible firmware exposing the 17-byte report-8 collection is also supported:
query `08 04`, zero-padded through byte 15, with checksum
`(55 - sum(bytes 0..15)) & FF` at byte 16. Replies must match the report,
command, checksum, and a 0–100 level; byte 7 indicates charging.

The USB ID is shared with other keyboards, so the displayed name is **Compx
2.4 GHz keyboard** rather than a model inferred from the receiver name. No
pairing, lighting, or configuration commands are sent.

Reference: [LEOBOG Hi75C Pro support report](https://github.com/HeyOkay/HaloBattery/issues/257).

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
