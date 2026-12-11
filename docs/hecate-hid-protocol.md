# HECATE G3 MAX family HID battery protocol

This document records the read-only battery protocol of the HECATE (Edifier Gaming)
headsets and receivers supported by VGN Orb. It is derived from the
reverse-engineering handoff of the official HECATE control panel
(`HECATE.exe`, Qt 6.8.3, plus its `HIDUsb.dll` transport) and validated against a
physically connected **HECATE G3 MAX 无线版** receiver (`VID_35BB&PID_A226`,
collection `MI_03&Col03`). No vendor binary, source or data file is copied into
this repository; this page is a behavioural description and the regression record
for the C# adapter.

## Supported family

All battery-capable HECATE devices share vendor id `0x35BB`. The vendor device
table declares `support_battery = true` for 34 connection variants; two of them
(G2 无线 THX) use product id `0x0000` as a placeholder and therefore cannot be
matched, leaving the 32 variants below. The C# transcription lives in
[`HecateDeviceCatalog.cs`](../src/VGNOrb.Devices.Hecate/HecateDeviceCatalog.cs).

| Model id | Display name | PID | Connection | Vendor channel | Protocol hint |
| --- | --- | --- | --- | --- | --- |
| `g3mpro_upgrades` | HECATE G3M PRO升级版 | `0xD3FC` | wired / dock | *(unspecified)* | HIDUsb `08 04` |
| `g3mpro_upgrades` | HECATE G3M PRO升级版 | `0xD3FB` | 2.4G receiver | *(unspecified)* | HIDUsb `08 04` |
| `g5max` | HECATE G5 MAX无线版 | `0xA211` | wired / dock | `mi_03&col02` | JL `D0 35 BB` |
| `g5max` | HECATE G5 MAX无线版 | `0xA00B` | 2.4G receiver | `mi_03&col03` | JL `D0 35 BB` |
| `g5mpro` | HECATE G5M PRO | `0xD012` | wired / dock | *(unspecified)* | HIDUsb `08 04` |
| `g5mpro` | HECATE G5M PRO | `0xD013` | 2.4G receiver | *(unspecified)* | HIDUsb `08 04` |
| `g3wirelessthx` | HECATE G3无线版 | `0xA21F` | wired / dock | `mi_03&col02` | JL `D0 35 BB` |
| `g3wirelessthx` | HECATE G3无线版 | `0xA220` | 2.4G receiver | `mi_03&col03` | JL `D0 35 BB` |
| `g2mpro` | HECATE G2M PRO | `0xD010` | wired / dock | *(unspecified)* | HIDUsb `08 04` |
| `g2mpro` | HECATE G2M PRO | `0xD011` | 2.4G receiver | *(unspecified)* | HIDUsb `08 04` |
| `g3max` | HECATE G3 MAX无线版 | `0xA225` | wired / dock | `mi_03&col02` | JL `D0 35 BB` |
| `g3max` | HECATE G3 MAX无线版 | `0xA226` | 2.4G receiver | `mi_03&col03` | JL `D0 35 BB` |
| `gx03` | HECATE GX03 ULTRA | `0xA217` | 2.4G receiver | `mi_04&col03` | *(unknown, detected from report size)* |
| `g5multra` | HECATE G5M ULTRA | `0xD016` | wired / dock | *(unspecified)* | HIDUsb `08 04` |
| `g5multra` | HECATE G5M ULTRA | `0xD017` | 2.4G receiver | *(unspecified)* | HIDUsb `08 04` |
| `g3maxdock` | HECATE G3 MAX底座版 | `0xA22A` | wired / dock | `mi_03&col02` | JL `D0 35 BB` |
| `g3maxdock` | HECATE G3 MAX底座版 | `0xA22B` | 2.4G receiver | `mi_03&col03` | JL `D0 35 BB` |
| `g4maxdock` | HECATE G4 MAX底座版 | `0xA22C` | wired / dock | `mi_03&col02` | JL `D0 35 BB` |
| `g4maxdock` | HECATE G4 MAX底座版 | `0xA22D` | 2.4G receiver | `mi_03&col02` | JL `D0 35 BB` |
| `gx05` | HECATE GX05 大师版 | `0xA221` | 2.4G receiver | `mi_04&col03` | *(unknown, detected from report size)* |
| `v3maxdock` | HECATE V3 MAX底座版 | `0xA234` | wired / dock | `mi_03&col02` | *(unknown, detected from report size)* |
| `v3maxdock` | HECATE V3 MAX底座版 | `0xA235` | 2.4G receiver | `mi_03&col03` | *(unknown, detected from report size)* |
| `g5maxdock` | HECATE G5 MAX底座版 | `0xA229` | wired / dock | `mi_03&col02` | JL `D0 35 BB` |
| `g5maxdock` | HECATE G5 MAX底座版 | `0xA228` | 2.4G receiver | `mi_04&col03` | JL `D0 35 BB` |
| `v5maxdock` | HECATE V5 MAX底座版 | `0xA232` | wired / dock | `mi_03&col02` | *(unknown, detected from report size)* |
| `v5maxdock` | HECATE V5 MAX底座版 | `0xA233` | 2.4G receiver | `mi_04&col03` | *(unknown, detected from report size)* |
| `g5maxv2` | HECATE G5 MAX无线版 | `0xA23E` | wired / dock | `mi_03&col02` | JL `D0 35 BB` |
| `g5maxv2` | HECATE G5 MAX无线版 | `0xA23F` | 2.4G receiver | `mi_04&col03` | JL `D0 35 BB` |
| `g2maxwireless` | HECATE G2 MAX无线版 | `0xA238` | wired / dock | `mi_03&col03` | *(unknown, detected from report size)* |
| `g2maxwireless` | HECATE G2 MAX无线版 | `0xA239` | 2.4G receiver | `mi_03&col02` | *(unknown, detected from report size)* |
| `g3multra` | HECATE G3M ULTRA | `0xD018` | wired / dock | *(unspecified)* | HIDUsb `08 04` |
| `g3multra` | HECATE G3M ULTRA | `0xD3FB` | 2.4G receiver | *(unspecified)* | HIDUsb `08 04` |

A product id can map to more than one model (`0xD3FB` is shared by the G3M PRO and
G3M ULTRA tables). Discovery keeps one row per model id, so a headset that is
plugged in by cable while its receiver is also present is not listed twice.

## Transport and collection selection

| Field | Value |
| --- | --- |
| Vendor ID | `0x35BB` |
| Command collection usage page | `0xFF02` (usage `0x0002` on the validated receiver) |
| Other collections | User control (`0x000C`) and input-only collections have no usable output report |
| Report style | Raw HID output/input reports; no feature reports |
| Write length | Must equal Windows `OutputReportByteLength` for the report id |

A physical headset exposes several HID collections. The vendor device table maps
each connection variant to the collection that carries the command channel
(`hid_path_feature`, for example `mi_03&col03`). Discovery:

1. Enumerates HID collections whose product id belongs to a battery-capable model.
2. Keeps collections on the vendor usage page that have a usable output report.
3. Prefers the collection whose path contains the vendor channel substring
   (case-insensitive), then the protocol implied by the vendor `api.provider`, then
   enumeration order.
4. Derives the effective protocol from the report sizes — this is measurable on
   the connected hardware and therefore wins over the table hint:
   - 64-byte output report → JL protocol (`D0 35 BB`).
   - 17-byte output report → vendor HIDUsb protocol (`08 04`).
5. Keeps the other collections of the same receiver and the sibling wired /
   receiver variant of the same model as fallbacks, so a headset linked through
   the other connection can still be read.

On the validated receiver the collections were:

```text
HID\VID_35BB&PID_A226&MI_03&COL01   usagePage=0x000C  in=3   out=0
HID\VID_35BB&PID_A226&MI_03&COL02   usagePage=0xFF02  in=64  out=64
HID\VID_35BB&PID_A226&MI_03&COL03   usagePage=0xFF02  in=64  out=64   <- command channel
HID\VID_35BB&PID_A226&MI_03&COL04   usagePage=0xFF02  in=64  out=64
```

## Protocol B — 64-byte `D0 35 BB` (G3 MAX family)

Used by `api.provider = thx / c_media / cm_xear` models and, measured by report
size, by the models whose table omits a provider. Frame layout, lengths including
the report id byte:

| Offset | Meaning |
| --- | --- |
| 0 | Report id: `0xD0` (some devices answer `0xE0`) |
| 1-2 | Magic `0x35 0xBB` |
| 3 | Payload length `L`; total written length is `4 + L` before HID padding |
| 4 | Command / payload type |
| 5.. | Payload |

### Status (battery) command

Request — five meaningful bytes, zero-padded to the report length:

```text
D0 35 BB 01 00 00 ... 00
```

Captured reply (headset on the charger, 100%):

```text
D0 35 BB 0A 00 01 64 01 01 02 04 01 02 02 00 ...
```

| Offset | Meaning |
| --- | --- |
| 0 | Report id, `0xD0` or `0xE0` |
| 1-2 | Magic `35 BB` |
| 3 | Payload length; `0x0A` in the validated reply |
| 4 | Command echo, `0x00` |
| 5 | Validity flag, `1`; `0` means the receiver has no headset link |
| 6 | **Battery percentage, 0-100, reported as-is** |
| 7 | **Charging flag: 0 = not charging, 1 = charging** |
| 8.. | Device flags (not interpreted) |

There is no checksum and no voltage field in this protocol.

The receiver always answers its own commands, even when the headset is not linked;
in that state the payload is all zeros (`D0 35 BB 01 00 00 ...`). The adapter
therefore validates byte 5 and the percentage and reports a link-unavailable status
instead of showing a fake "0%".

Captured companion command (not used by VGN Orb): `D0 35 BB 01 02` reads a 6-byte
device id (`D0 35 BB 07 02 6C 16 29 7B 87 57 ...`).

## Protocol A — 17-byte `08 04` (vendor HIDUsb family)

Used by `api.provider = hid_usb` models (G2M PRO, G3M PRO 升级版, G5M PRO,
G3M / G5M ULTRA and their receivers) through the vendor `HIDUsb.dll` transport.
This is the same 17-byte report family the VGN F1 SE uses, but it is implemented
separately per product family.

| Offset | Meaning |
| --- | --- |
| 0 | Report id `0x08` |
| 1 | Command; `0x04` = battery |
| 2-5 | Echo (filtered; not interpreted) |
| 6 | **Battery percentage, 0-100, reported as-is** |
| 7 | **Charging flag** (`1` = charging) |
| 8-9 | 16-bit **big-endian voltage in mV** |
| 10-15 | Unknown |
| 16 | Checksum: all 17 bytes sum to `0x55` modulo 256 |

Battery query, from the handoff documentation of
`HIDUsb.dll!UsbMouseC_GetBatteryLevel`:

```text
08 04 00 00 00 00 00 00 00 00 00 00 00 00 00 00 49
```

The reply layout follows the same report (no reply capture was available for this
family; the layout is covered by synthetic regression tests). A reply whose
checksum, echo or voltage is invalid is treated as "no reading", never as 0%.

## Read sequence

1. Discover the battery-capable HECATE device and pick its command collection.
2. Open the collection (HidSharp), `ReadTimeout` 500 ms.
3. Write the status or battery request using the report length reported by Windows.
4. Read one report and validate the frame.
5. Map the reading to a percentage and charging flag; voltage is only present on
   protocol A.
6. Retry up to two reports for protocol A (device push frames `08 0A` may arrive
   first). Protocol B sends no unsolicited frames on the validated receiver.
7. If the preferred collection stays silent, try the other collections of the same
   receiver and then the sibling wired / receiver connection variant.
8. If only protocol B has not produced any frame at all, retry once with report id
   `0xE0` (the documented alternate variant) and remember the report id that
   answered.

Polling uses the shared 1-60 s poll interval (default 5 s, matching the official
panel's connected-state cadence). A link-unavailable result keeps the HID handle
open; a transport error releases it so unplug/replug works.

## Failure semantics

| Situation | Result |
| --- | --- |
| Receiver answers with validity flag 0 | `HecateLinkUnavailableException`, handle stays open |
| No collection answers | `HecateLinkUnavailableException`, handle stays open |
| Write/read transport error, unplug | HID handle released, device state `Faulted` |
| Reply with percentage > 100 | Rejected as invalid |

The exception is not a transport fault, so a headset that is simply switched off
does not tear down the device row; the next poll succeeds once it is switched on.

## Deliberately unsupported

- No configuration, lighting, EQ, volume, pairing or firmware writes. The official
  panel contains those commands; they have not been independently validated and
  blindly probing command numbers was observed to drop a headset out of its
  current connection.
- Charging-case battery (`support_box_battery`, GX03 only) and TWS left/right
  ear levels (`hid_tws`, GX03 / GX05) — the protocol does not expose separate
  fields that have been verified.
- The vendor `HIDUsb.dll` route: not needed, the same frame is written directly.

## Not verified on hardware

- Every model other than the G3 MAX wireless receiver. Their product ids,
  connection variants and command-channel substrings come from the vendor device
  table; the effective protocol is re-detected from report sizes at runtime, and
  the fallbacks above cover a wrong channel mapping.
- The `0xE0` report-id variant (only used as a fallback when `0xD0` never answers).
- Whether the charging flag has values other than 0 and 1.
