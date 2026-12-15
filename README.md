# Battree

A C# / .NET 10 Windows tray app for peripheral batteries. No main window, service,
browser, telemetry, or online account. Battery checks default to every 60 seconds.
Optional update checks contact GitHub; battery readers work offline.
Right-click **Update interval** for presets or **Custom…** to type seconds, minutes
or hours (5 seconds to 24 hours). Changes are saved immediately. Scans never overlap;
ticks during an active scan are skipped.

## Install

Download the **[latest EXE installer](https://github.com/NguyenHuuCuongK18/Battree/releases/latest/download/Battree-Setup.exe)**
from [GitHub Releases](https://github.com/NguyenHuuCuongK18/Battree/releases/latest).
An [MSI installer](https://github.com/NguyenHuuCuongK18/Battree/releases/latest/download/Battree.msi)
and [portable ZIP](https://github.com/NguyenHuuCuongK18/Battree/releases/latest/download/Battree-Portable.zip)
are also available. Installers include the
.NET runtime and work offline on other **x64 Windows 10 (2004+) and Windows 11** PCs.
It installs for the current user under `%LOCALAPPDATA%\Programs\Battree` and adds
a Start menu shortcut and an entry in Windows Installed apps. Choose **Launch
Battree** on the final installer screen, or launch it from Start.

The installer is unsigned. Distribution signing requires your own code-signing certificate.

Installer binaries are published as release assets, rather than tracked in the
source repository. Local builds put their outputs in the `Installers` folder.

For portable use, extract the standalone ZIP and run `Battree.exe`. Keep the
`Helpers` and `ThirdParty` folders with it. The entire folder can be copied to
another PC; .NET does not need to be installed separately.

## Use

The display follows the reference: **solid white device icon + 30%**, on one line
with a transparent background. Each icon and percentage is drawn together in a
small strip above the notification area, so Windows cannot split or reorder the
symbol and number. There are no opaque badges or separate percentage icons.

By default, **Reserve a battery row above taskbar** reserves 28 logical pixels
above the primary taskbar. Windows reduces the desktop work area so maximized
apps leave this row free, and the indicator does not cover pinned/running taskbar
icons. Disabling the option restores the older overlay inside the taskbar; that
mode can overlap icons when the taskbar is crowded. Hiding the indicator or exiting
Battree releases the reserved row.

Drag the strip horizontally to reposition it. The position is remembered;
**Reset indicator position** restores its default alignment with the tray.
Rendering uses the taskbar's current DPI and native-size Segoe UI text. A subtle
shadow keeps white shapes readable over TranslucentTB and changing wallpaper.

This is a transparent, non-activating taskbar indicator rather than a stretched
Shell_NotifyIcon slot. It does not resize Explorer or modify its private settings.
The reserved row uses the documented Windows shell appbar API. This reserves a
full-width desktop row; it does not insert a custom-width slot into Windows 11's
taskbar. For the smallest footprint, turn off **Show device + percentage on taskbar**
and use the single tray control with its tooltip and right-click battery list.
It is currently anchored to the primary horizontal taskbar. By default it hides for
fullscreen apps and an auto-hidden taskbar. Turn on **Show battery overlay over
fullscreen apps** to show the same transparent, always-on-top strip near the
fullscreen display's upper-right corner; drag it to reposition it. Borderless
fullscreen games are supported; exclusive-fullscreen rendering may prevent Windows
from displaying other windows over the game. A conventional tray control remains
available when the strip is hidden or the taskbar layout is unsupported.

Right-click the indicator (or its tray control) for:

- **Start with Windows** — optional per-user startup; off initially. The menu item
  shows its current enabled/disabled state and a check mark.
- **Automatically discover devices** — on initially; listens for Windows device
  arrival/removal and also rediscovers at the selected interval.
- **Scan for new devices** — enabled when automatic discovery is off.
- **Refresh battery levels now** — refresh known devices immediately.
- **Save device diagnostics**, **Open log**, **About**, **Exit**.
- **Show device + percentage on taskbar** — show/hide the grouped indicator.
- **Show battery overlay over fullscreen apps** — opt in to a draggable,
  always-on-top battery strip over fullscreen games/apps.
- **Dark icons/text (light wallpaper)** — optional dark foreground instead of white.
- **Reset indicator position** — restore the position next to the tray.
- **Check for updates every 6 hours** — enabled initially; disable to keep Battree offline.
- **Check for updates now** — checks the repository's latest stable release.
- **Clear logs** — clears the current log and deletes its rotated backup.
- **Reserve a battery row above taskbar** — on initially, including upgrades;
  creates space above the taskbar and prevents overlaps with taskbar icons.
- **Reset linked connections** — undo any manually linked USB/Bluetooth entries.

Disabling automatic discovery preserves battery refresh at the selected interval.
The menu lists every battery, the reporting source, charging status when available,
and the last successful read time. Icons use solid shapes; the entire percentage,
including the `%`, is displayed in regular-size text beside the device. Charging
state and reporting source remain available on hover and in the menu.

Windows battery properties and GATT reads are matched through the PnP instance or
Bluetooth address so two reporting paths for one battery appear once. Where both
transports expose the same USB-vendor-scoped hardware serial, USB and Bluetooth
reports are also combined. Separate earbud batteries stay separate. Names and equal
percentages alone are never evidence that two devices are the same.

Some receiver firmware does not expose a shared serial across transports. If one
physical device still appears twice, open either device's submenu, choose
**Link duplicate connection**, and select the other entry. This preference is
saved; a successful reading from either connection updates the combined entry.
Fresh readings take precedence over stale ones. **Connections** lists the linked
sources. **Reset linked connections** undoes those links. These identity fixes are
covered by simulated regression cases; the tester's inphicMouse was unavailable
for a hardware reproduction.

A failed read displays `--%` with the previous value in the tooltip/menu;
stale devices expire after 10 minutes. Physically unplugged USB devices are removed
on the next scan. Devices with coarse reporting show the band name instead of a
fabricated percentage. An `≈` before a number identifies a voltage-derived estimate.

## Compatibility and accuracy

| Reader | Coverage | Accuracy / limitations |
| --- | --- | --- |
| Generic standard HID | Any vendor exposing Battery Strength or Relative State of Charge | Reads descriptor-defined feature/input fields. No guesses from vendor bytes or alkaline voltage. Dareu LM115B remains unverified and appears only if its receiver exposes a supported field. |
| Razer USB | Allowlisted wireless mice; BlackWidow V3 Pro, V3/V4 Mini HyperSpeed, V4 TKL HyperSpeed / Low Profile TKL HyperSpeed, DeathStalker V2 Pro / Pro TKL, Joro keyboards | Model-specific battery/charging queries over USB cable or supported receiver; keyboard interfaces and transaction IDs differ from mice. Exact IDs in RazerBatteryReader.cs and VendorBatteryProfiles.cs. Independent of Synapse when shared access is permitted. Hardware untested here. |
| SteelSeries USB | Aerox 3/5/9 Wireless, Prime/Prime Mini Wireless, Rival 3 Wireless and listed special editions | Wired/receiver modes. Aerox/Prime report 5% steps. Independent of GG. Headsets use HeadsetControl. Hardware untested here. |
| Corsair USB / iCUE | Bragi Ironclaw Wireless, Dark Core RGB Pro/SE, Harpoon Wireless; K57 cable/receiver, K65 Plus cable/receiver, K70 Pro Mini, K100 Air and K70 Core TKL Wireless on their USB cables; compatible Slipstream channels; devices exposing iCUE battery property | Direct Bragi queries confirm two matching replies and use each model's route and device type. Other receiver variants need iCUE or a separately documented route. Optional SDK reader needs iCUE running, SDK access enabled and an existing x64 iCUESDK.x64_2019.dll beneath the installed Corsair directory or Helpers folder. SDK DLL is not bundled. Hardware untested here. |
| AULA / Compx keyboard receivers | `3554:FA09`, control collection `FF02:0002`, with report-13 or compatible report-8 firmware | Checksummed battery reads. Report-13 cable power is shown as **External power** (no percentage or charging claim); report-8 includes a charging flag. The shared receiver is labelled Compx rather than guessed as a model. Hardware untested here. |
| DAREU EK75 | `260D:0101` over USB cable; known EK75 targets on receiver `260D:0042` | Reads level relative to the device's reported maximum. Charging is unknown. Shared receivers are queried for connected devices first; only an EK75 target is read. Other DAREU keyboards need Bluetooth/standard HID or a separate adapter. Hardware untested here. |
| Akko / MonsGeek keyboard receivers | `3151:5037`, `5038`, `503A`; `3151:5006` when the product identifies itself as a keyboard | Reads receiver telemetry only after a keyboard firmware-version reply proves the keyboard answered this poll. Battery telemetry is receiver cached and labelled accordingly. Zero/uninitialized status is unavailable. Not every Akko keyboard uses this firmware. Hardware untested here. |
| G HUB local battery service | Connected Logitech mice, keyboards and headsets with battery reporting, over USB cable or receiver | Preferred when available. Reads the same reported percentage as G HUB and uses G HUB's device type to identify keyboards with ambiguous names. Only GET requests to `127.0.0.1:9010`; no settings/profile writes. This IPC is undocumented and can change. |
| Logitech HID++ 2.0 | Mice and keyboards using modern LIGHTSPEED, Unifying, Bolt, compatible direct USB/Bluetooth connections | Discovers features dynamically: `0x1004` Unified Battery, `0x1000` Battery Status, `0x1001` Battery Voltage. Handles receiver slots 1–6 and direct target FF. A G HUB reading for one slot does not suppress keyboard polling on the other slots. Exact percentages where firmware exposes them, bands where it exposes bands. Voltage-only percentages are labelled estimates and can differ from G HUB. |
| ASUS ROG USB | Allowlisted Gladius III Aimpoint, Harpe Ace/Aim Lab/Extreme, Harpe II Ace receiver, Keris Aimpoint/II Ace, older Keris/Chakram; Azoth family; OMNI mouse/keyboard channels; Pelta, Delta II/KJP; Cetra SpeedNova earbuds | Model-specific read-only queries. Older mice report coarse bands. Cetra shows left, right and case separately. These ROG paths have protocol tests/reference implementations but have **not** been tested on physical ROG hardware here. OMNI uses generic channel names. |
| Windows Bluetooth | Connected Bluetooth peripherals for which Windows exposes a battery property | Uses the Windows driver-reported value, which may be cached; its source is labelled. Driver update time is shown when available. No charging state is invented. |
| Standard BLE Battery Service | Paired, connected BLE devices exposing service 180F / characteristic 2A19 | Requests uncached GATT reads at the selected interval. Not every Bluetooth headset exposes this service. Windows permissions/firmware can restrict access. |
| Bundled HeadsetControl 4.3.0 | Supported Logitech, SteelSeries, Corsair, HyperX, Razer, Sony, Audeze and other USB gaming headsets | Uses the helper's model-specific battery protocol. Exact model list: [HeadsetControl supported devices](https://github.com/Sapd/HeadsetControl/tree/4.3.0#supported-devices). Some headsets supply voltage/steps rather than a precise percentage. Logitech/voltage-bearing helper results are marked estimates. |

Logi Options+ devices use the direct HID++ reader (Unifying/Bolt); no Options+ IPC is required. G HUB readings take priority for gaming devices. Vendor software APIs and USB protocols differ by model; brand coverage does not guarantee every product works.

Keyboard support also runs through the existing vendor readers: **Logitech** uses
HID++ / G HUB, **Corsair** uses Bragi / iCUE, and **ASUS ROG** uses the supported
Azoth and OMNI keyboard paths. Mouse and keyboard batteries on shared receivers
keep separate identities. SteelSeries' direct USB adapter currently covers the
listed mice; its keyboards use Bluetooth/standard HID when they expose a battery.

Wireless keyboards from **DAREU, AULA, Akko and other brands** also work over
Bluetooth when Windows exposes their battery property or they implement the
standard BLE Battery Service. Windows keyboard metadata supplies the keyboard
icon when the product name alone is ambiguous. There is no universal 2.4 GHz
receiver protocol: the USB IDs and firmware in the table determine direct support.
For an unsupported model, **Save device diagnostics** includes all inspectable HID
devices, their report layouts, and whether a battery reader recognized them.

**Verified on this PC:** Logitech G502 LIGHTSPEED through receiver `046D:C539`, with
G HUB running: **99% from G HUB**; an independent HID++ voltage read of **4159 mV**
produced **≈98%**. The latter test disabled only Battree's G HUB reader; G HUB itself
was left running. No profiles, DPI, lighting, onboard-memory mode or firmware were changed.

The general readers should work with the matching protocols, but there is no
universal USB battery API and this is not a claim that every model/firmware works.
Older HID++ 1.x devices need G HUB or Windows reporting. Wired-only peripherals
without batteries do not appear. Some charging cables expose no data; some
receivers cache status or refuse access while another app owns the HID interface.
AirPods' proprietary advertisements are not decoded. Bluetooth and ASUS hardware
were not available for end-to-end tests in this environment.

## Resource use

One background .NET WinForms process, a configurable polling timer and device-arrival
notifications. A separate one-second positioning check follows taskbar visibility,
DPI and fullscreen state; it does not query device batteries or repaint unchanged
readings. HID streams and the G HUB WebSocket are opened only for battery polling.
The small bundled headset helper runs once per check with an 8-second timeout,
then exits. There is no constant Bluetooth advertisement scan or battery history database.

The application bundle is deliberately **uncompressed**: this lets .NET map
assemblies from disk and materially reduces memory compared with a compressed
single-file app. The MSI/ZIP compress the download instead. An initial measurement
on this PC was about **26 MB private memory / 79 MB working set**; memory and scan
cost vary by devices and runtime. This is a measured sample, not a fixed limit.

Settings and rolling logs are in `%LOCALAPPDATA%\Battree`. Each log is capped at
512 KiB, with one backup (1 MiB combined). Identical messages are written at most
once per 15 minutes, with a count of suppressed repeats on the next entry. Explicit
developer tracing skips repeat suppression but still obeys rotation. Oversized
messages are truncated. **Clear logs** removes the backup and empties the current log.
Uninstall removes the startup entry and installed files;
preferences/logs are retained. Startup uses the current executable's path, so
re-enable it after moving a portable copy.

## GitHub updates and releases

Battree checks [this repository's latest published release](https://github.com/NguyenHuuCuongK18/Battree/releases)
on startup when due, then every six hours. The schedule and ETag are persisted so
restarting the app does not restart the polling schedule. Checks time out after
15 seconds; offline failures are quiet. No GitHub account/token is needed for a
public repository. A private repository cannot be checked anonymously.

A newer stable numeric tag such as `v1.3.0` triggers one notification per version.
Drafts and prereleases are ignored. Right-click **Download Battree…**, or click
the notification, to open the release page. Downloading and installing remain
manual; Battree does not silently replace its executable or run downloaded code.

To release: update `Directory.Build.props`, the application manifest and installer
license version; commit/push; publish a GitHub Release with the matching `vX.Y.Z`
tag. The included GitHub Actions workflow runs tests, builds the standalone EXE,
MSI and ZIP, and attaches them with SHA-256 checksums. The workflow also supports
a manual build, but manual builds do not publish assets. No release is created
merely by pushing `main`.

## Build

Install the .NET 10 SDK (or a later compatible SDK), then run in PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build.ps1
```

The script downloads hash-pinned HeadsetControl 4.3.0, restores NuGet dependencies,
runs tests, publishes a self-contained win-x64 executable, and builds MSI + portable
ZIP using WiX 6.0.2. Tools/packages are stored inside this workspace. Initial builds
need internet access; installed Battree does not.

Ready-to-install files are placed in the top-level **`Installers`** folder:
`Battree-Setup.exe`, `Battree.msi`, `Battree-Portable.zip`, and `SHA256SUMS.txt`. Versioned MSI/portable ZIP
builds are also retained in `artifacts`. To package an existing standalone MSI as
an EXE without rebuilding the app, run `scripts\Build-Setup.ps1`.
`-SkipTests` skips already-run tests.
`-FrameworkDependent` builds a smaller optional variant for PCs that already have
the **x64 .NET 10 Desktop Runtime**; use the standalone variant for general distribution.
Do not install both variants together.

After building, remove generated artifacts and intermediate build outputs with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Clean-Artifacts.ps1 -IncludeBuildOutputs
```

This removes `artifacts`, the WiX cabinet cache and project `bin`/`obj` folders.
The ready-to-install files in `Installers`, source, NuGet cache and downloaded
tools are retained. Add `-WhatIf` to preview the cleanup.

For development:

```powershell
dotnet build Battree.sln -c Release
dotnet test tests/Battree.Tests/Battree.Tests.csproj -c Release
dotnet run --project src/Battree
```

Diagnostics and bounded smoke tests:

```powershell
.\Battree.exe --diagnose C:\Temp\Battree-diagnostics.json
.\Battree.exe --preview-icons C:\Temp\Battree-icons.png
.\Battree.exe --preview-taskbar 10
.\Battree.exe --smoke-test 70
.\Battree.exe --stop
```

Developer overrides: `BATTREE_DATA_DIR` changes the settings/log directory;
`BATTREE_DISABLE_GHUB=1` tests direct readers without changing G HUB;
`BATTREE_TRACE_HID=1` logs outgoing battery/name queries, matching replies and
G HUB battery results. Diagnostics can contain your device names and container IDs;
review them before sharing.

## Source and licenses

`src/Battree` contains the tray, device adapters and Windows integration;
`src/Battree.Core` contains battery parsing and stale-reading reconciliation;
`tests/Battree.Tests` covers malformed frames, reply correlation, battery capability
semantics, stale expiry, identity separation and captured G502 voltage data.

Battree code: MIT. HidSharp: Apache 2.0. The independently executed HeadsetControl
helper: GPL v3, with its complete license and unmodified corresponding source
archive included in every installer/ZIP. Runtime notices are also included.
See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

Protocol references:

- [Logitech HID++ specifications](https://github.com/Logitech/cpg-docs/tree/master/hidpp20)
- [Linux HID++ reference implementation](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-logitech-hidpp.c)
- [G-Helper ASUS peripheral protocol implementations](https://github.com/seerge/g-helper/tree/main/app/Peripherals)
- [HeadsetControl 4.3.0](https://github.com/Sapd/HeadsetControl/tree/4.3.0)
- [Windows GATT client APIs](https://learn.microsoft.com/en-us/windows/uwp/devices-sensors/gatt-client)
- [G HUB IPC reference](https://github.com/andyvorld/LGSTrayBattery/blob/master/LGSTrayCore/Managers/GHubManager.cs)
