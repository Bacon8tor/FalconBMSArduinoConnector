# FalconBMS Arduino Connector

**FalconBMS Arduino Connector** is a desktop application designed to enable **serial communication between Falcon BMS** (via its shared memory interface) and **any Arduino-compatible microcontroller**. This bridge makes it easy to build custom cockpit hardware that reflects real-time game state, including lights, display lines, and other interactive cockpit elements.

**[⬇️ Download the latest installer](https://github.com/Bacon8tor/FalconBMSArduinoConnector/releases/latest)** (`FBAC-win-Setup.exe`)

---

## ✨ Features

The application currently supports the following Falcon BMS data outputs:

- ✅ **All LightBits and BlinkBits**
  - Master Caution
  - Brow lights
  - Warning indicators
  - Auxiliary lights
  - And many more from the Falcon BMS shared memory
- ✅ **All DED Lines**
  - Full support for the 5-line DED (Data Entry Display) content
  - Compatible with external OLEDs or LCDs using Arduino
- ✅ **All PFL Lines**
  - Full support for the 5-line PFL content
  - Compatible with external OLEDs or LCDs using Arduino
- ✅ **Fuel Flow**
  - Full support for the Fuel Flow
- ✅ **Chaff / Flare Count**
- ✅ **Engine, fuel, hydraulics, nav, UHF and IFF values** (see the [full command table](#serial-protocol-v2))
- ✅ **DCS World F-16C support** through DCS-BIOS
- ✅ **Buttons, switches and pots from any Arduino or ESP32**, through [vJoy](#-buttons-and-switches-vjoy)
- ✅ **Installer with built-in updates**

---

## 📦 Install

1. Download **`FBAC-win-Setup.exe`** from the
   [latest release](https://github.com/Bacon8tor/FalconBMSArduinoConnector/releases/latest) and run it.
   It installs for your user only (no admin needed), adds shortcuts, and installs .NET Framework 4.8
   if it is missing.
2. Windows SmartScreen may warn about an unknown publisher, because the installer is not
   code-signed. Choose **More info → Run anyway**.

**Updates:** FBAC checks GitHub for a new version when it starts and offers **Update now** or
**Later**. It never updates without asking, and it waits until the simulator is closed before
asking. You can turn the check off, or check by hand, under **Settings**.

Coming from v0.6.0 or earlier (the zip version)? Run Setup once, then delete the old folder. Your tabs
and settings are kept.

---

## 🛠 How It Works

1. The application reads Falcon BMS shared memory using the [F4SharedMem](https://github.com/BMS-Development/F4SharedMem) interface, or reads DCS World through [DCS-BIOS](https://github.com/DCS-Skunkworks/dcs-bios).
2. It extracts relevant data such as LightBits, BlinkBits, and DED lines.
3. The data is then serialized and sent over a COM port to a connected Arduino.
4. The Arduino parses and uses this data to control physical outputs like LEDs, screens, etc.

---

## 🎮 DCS World support (F-16C)

FBAC can read **DCS World** instead of Falcon BMS. Pick the simulator under **Settings → Simulator**;
the choice is remembered in `user_settings.xml`.

DCS data is mapped onto the same serial commands as BMS, so **an unmodified FBAC sketch drives the
same panel from either sim** — no firmware change and no new command IDs.

### Setup

1. Install [DCS-BIOS](https://github.com/DCS-Skunkworks/dcs-bios) (FBAC reads its export stream;
   it cannot get DCS data without it).
2. In FBAC, set **Settings → Simulator** to *DCS World (F-16C)*.
3. Start a mission in the F-16C. The status bar shows `Flying` once frames arrive.

Verified against **DCS-BIOS v0.11.9**. All F-16 variants DCS-BIOS drives with the `F-16C_50`
module are supported, not just the F-16C: the F-16D blocks 50/52, the Barak variants and the F-16I
are accepted via `AircraftAliases.json`.

> **Windows Firewall will prompt** the first time you select the DCS backend, because FBAC opens a
> UDP socket. The DCS-BIOS stream is loopback multicast, which Windows Firewall does not filter, so
> the socket binds and works whether or not you allow it. Allow it if DCS data never arrives.

FBAC joins the DCS-BIOS multicast group `239.255.50.10:5010` with address reuse, so it coexists with
DCS-BIOS Hub, Bort and other clients already listening on that port. Selecting Falcon BMS again
closes the socket, so the port is only held while the DCS backend is active. Control addresses are resolved
by name from `Saved Games\DCS*\Scripts\DCS-BIOS\doc\json`, so DCS-BIOS updates that move addresses
around do not break the mapping. Both the current (`DED_L1` + `DED_L1_FORMAT`) and older
(`DED_LINE_1`) control-reference generations are supported.

### What is and is not mapped

| Works | Notes |
|---|---|
| Caution panel, glareshield, electrical, RWR, CMDS and gear lamps | ~75 lamps across LightBits/2/3 |
| ECM programs 1-5 | DCS's separate S/A/F/T lamps are composed into the BMS per-program state |
| DED lines 1-5 | Inverse characters require a current DCS-BIOS; older ones render as normal text |
| Engine, fuel, hydraulics, cabin altitude, speedbrake, EPU | Scaled from the DCS gauges |
| Chaff/flare counts, backup UHF, IFF code drums | |

**Not available under DCS:**

- **Aircraft outside the F-16 family.** FBAC's command set *is* the BMS F-16 layout; other modules
  report `Unsupported aircraft`. Use the DCS-BIOS Arduino library directly for those.
- **PFL** — DCS has no equivalent display.
- **`BlinkBits`** — DCS-BIOS resolves lamps to on/off per frame, so there is nothing to blink from.
- **A handful of BMS lamps** with no DCS counterpart (weight-on-wheels, parking brake, autopilot,
  TFR standby, LEF fault and a few others). These stay dark; see `UnmappedBmsLamps` in
  `Sim/DcsBios/F16CMapping.cs` for the full list.
- **Input through DCS-BIOS.** FBAC does not send DCS-BIOS commands. Buttons and switches reach DCS as a
  [vJoy](#-buttons-and-switches-vjoy) joystick instead, the same way as in BMS.

---

## 🕹 Buttons and switches (vJoy)

Boards that cannot be a USB joystick themselves (Uno, Nano, Mega, ESP32) can send their buttons and
axes to FBAC, which feeds them to [vJoy](https://github.com/BrunnerInnovation/vJoy), a virtual joystick.

1. Install vJoy and restart. On Windows 11 use a signed version:
   [2.2.2.0](https://github.com/BrunnerInnovation/vJoy/releases) or
   [2.1.9.1](https://github.com/jshafer817/vJoy/releases).
2. Open **Configure vJoy** and give device 1 enough buttons and the axes you need. It starts with 8 buttons.
3. In FBAC, pick the **vJoy device** on the Arduino's tab. The line below shows the buttons as you press them.
4. Use `FBAC_VJoy.h` in the sketch (Arduino library 0.8.0 or newer, example `VJoy_Inputs`).
5. Bind the joystick in the sim.

Several tabs may share one vJoy device; their buttons are combined. When a board disconnects or stops
answering, its buttons are released and its axes stay where they were. FBAC works without vJoy; only this
feature needs it.

---

## 📦 Arduino Library

An official Arduino library is available to simplify integration on the microcontroller side. It handles:

- Serial communication and parsing
- Bitwise checking of all LightBits and BlinkBits
- Reading and rendering DED lines to displays

➡️ **Library Repository**:  
[https://github.com/Bacon8tor/FalconBMSArduinoConnector-Arduino](https://github.com/Bacon8tor/FalconBMSArduinoConnector-Arduino)

**Platformio Blank Sketch**:
[FBAC PIO Example](https://github.com/Bacon8tor/FBAC_PIO_Example)

---

## 🚀 Getting Started

### Prerequisites

- Falcon BMS, or DCS World with DCS-BIOS, installed and configured
- Arduino (Uno, Mega, Leonardo, ESP32, etc.)
- Arduino IDE or PlatformIO for programming your Arduino
- Serial USB cable between your PC and Arduino

### Quick Steps

1. [Install FBAC](#-install).
2. Run **Falcon BMS Arduino Connector** from the Start menu.
3. Connect your Arduino and upload the provided example using the Arduino library.
4. Match the COM port in the desktop app to your Arduino’s port.
5. Launch your sim and watch your hardware respond in real time!

### Building from source

Open `src/FalconBMSArduinoConnector.sln` in Visual Studio 2022 and build, or from a Developer
Command Prompt:

```
msbuild src/FalconBMSArduinoConnector.sln /restore /p:Configuration=Release
```

A copy you build yourself does not update itself; only the installed version does.

---

## 📷 Screenshots

*Coming soon — show off your cockpit!*

---
## Serial Protocol (v2)

115200 baud by default, 8N1, no flow control. The Arduino asks and the PC answers.

* **Handshake:** the PC sends `0xA5` every 250 ms (for up to 4 s) until the Arduino replies `0x5A`. The retries cover boards that reset when the port opens (Uno/Nano).
* **Request:** the Arduino sends a single command byte (table below).
* **Request with data:** only `0x45`. It is sent as `[0x45][len][payload...][checksum]`, with the checksum calculated as in a response. See [Inputs](#inputs-0x45).
* **Response:** the PC sends `[0xAA][type][len][data...][checksum]`. `type` equals the command, multi-byte values are little-endian, and `checksum = (type + len + sum(data)) & 0xFF`.
* **Unknown command:** the PC replies with type `0x00`.
* **No sim data:** the PC still replies, with the correct type and length and all bytes zero. This covers BMS not running, DCS not in a mission, and an unsupported DCS aircraft alike, so the Arduino never has to know which sim is behind the port.
* **Version check:** after the handshake the library sends `0x43` once. An older PC app answers `0x00`, so the library falls back to protocol v1 and requests lights one word at a time.
* **Timeouts:** each request waits up to 250 ms (`bms.setRequestTimeout(ms)` to change). After 5 failed requests in a row, `isConnected()` turns false. The library then pings (`0x0F`) once a second to reconnect, and also answers a new handshake.
* Don't `Serial.print()` debug output on the port the PC app uses. The PC reads those bytes as commands.

| Cmd  | Description                       | Arduino field                    | Payload               |
| ---- | --------------------------------- | -------------------------------- | --------------------- |
| 0x01 | LightBits                         | `isMasterCaution()` …            | `uint32_t`            |
| 0x02 | LightBits2                        | `isHandOff()` …                  | `uint32_t`            |
| 0x03 | LightBits3                        | `isFlcsPmg()` …                  | `uint32_t`            |
| 0x04 | BlinkBits                         | `is…Blinking()`                  | `uint32_t`            |
| 0x05 | DED Lines (normalized)            | `dedLines[5]`                    | 5 × 24 chars          |
| 0x06 | Fuel Flow                         | `fuelFlow`                       | `float`               |
| 0x07 | Instrument Light Level            | `getInstrLightStatus()`          | `uint8_t`             |
| 0x08 | PFL Lines (normalized)            | `pflLines[5]`                    | 5 × 24 chars          |
| 0x09 | Chaff Count                       | `chaffCount`                     | `float`               |
| 0x0F | Ping                              | –                                | `0xAB`                |
| 0x10 | Flare Count                       | `flareCount`                     | `float`               |
| 0x11 | Flood Console Brightness          | `getFloodConsoleStatus()`        | `uint8_t` (0-6)       |
| 0x12 | RPM                               | `rpm`                            | `float`               |
| 0x13 | ECM Bits                          | `ecm[5]`, `getECMStatus(i)`      | 5 × `uint32_t`        |
| 0x14 | Oil Pressure 1                    | `oilPress`                       | `float`               |
| 0x15 | Oil Pressure 2                    | `oilPress2`                      | `float`               |
| 0x16 | Nozzle Position 1                 | `nozzlePos`                      | `float`               |
| 0x17 | Nozzle Position 2                 | `nozzlePos2`                     | `float`               |
| 0x18 | FTIT 1                            | `ftit`                           | `float`               |
| 0x19 | FTIT 2                            | `ftit2`                          | `float`               |
| 0x20 | Cabin Altitude                    | `cabinAlt`                       | `float`               |
| 0x21 | KIAS (Speed)                      | `kias`                           | `float`               |
| 0x22 | Internal Fuel                     | `internalFuel`                   | `float`               |
| 0x23 | External Fuel                     | `externalFuel`                   | `float`               |
| 0x24 | EPU Fuel                          | `epuFuel`                        | `float`               |
| 0x25 | Hydraulic Pressure A              | `hydPressA`                      | `float`               |
| 0x26 | Hydraulic Pressure B              | `hydPressB`                      | `float`               |
| 0x27 | CMDS Mode                         | `cmdsMode`                       | `int32_t`             |
| 0x28 | UHF Preset                        | `uhfPreset`                      | `int32_t`             |
| 0x29 | UHF Frequency                     | `uhfFreq`                        | `int32_t`             |
| 0x30 | Speed Brake                       | `speedBrake`                     | `float`               |
| 0x31 | IFF Mode 1 Digit 1                | `IFFMode1Digit1`                 | `uint8_t`             |
| 0x32 | IFF Mode 1 Digit 2                | `IFFMode1Digit2`                 | `uint8_t`             |
| 0x33 | IFF Mode 3A Digit 1               | `IFFMode3Digit1`                 | `uint8_t`             |
| 0x34 | IFF Mode 3A Digit 2               | `IFFMode3Digit2`                 | `uint8_t`             |
| 0x35 | Fuel FWD                          | `fwd`                            | `float`               |
| 0x36 | Fuel AFT                          | `aft`                            | `float`               |
| 0x37 | Fuel Total                        | `totalFuel`                      | `float`               |
| 0x38 | Desired Course                    | `desiredCourse`                  | `float`               |
| 0x39 | Course Deviation                  | `courseDeviation`                | `float`               |
| 0x40 | Distance To Beacon                | `distanceToBearing`              | `float`               |
| 0x41 | Bearing To Beacon                 | `bearingToBearing`               | `float`               |
| 0x42 | Sim Status (bit 0 = in 3D)        | `simStatus`, `isIn3D()`          | `uint32_t`            |
| 0x43 | Protocol Version *(v2)*           | `protocolVersion`                | `[version, flags]`    |
| 0x44 | All Lights *(v2)*                 | used by `checkAllLights()`       | 4 × `uint32_t` (LightBits, LightBits2, LightBits3, BlinkBits) + 5 × `uint32_t` ECM |
| 0x45 | Inputs for vJoy                   | `FBAC_VJoy`                      | status `uint8_t`      |

### Inputs (0x45)

The Arduino may only send this if bit 0 of the flags in the `0x43` reply is set. Older PC apps send 0 there and would take the payload for commands.

Payload: `[source][buttonBytes][axisMask][buttons...][axes...]`, 35 bytes at most.

* `source`: 0 for the board on USB, or the I2C address of a slave behind it.
* `buttons`: `buttonBytes` (0-16) bytes, button 1 is bit 0 of the first.
* `axes`: a `uint16_t` from 0 to 32767 for every bit set in `axisMask` (bit 0 = X, then Y, Z, RX, RY, RZ, slider 1, slider 2).

It always carries the complete state. The library sends it on every change and every 500 ms. The PC releases a source's buttons after 3 s without one.

Status in the reply: 0 no vJoy device selected, 1 OK, 2 vJoy not installed or disabled, 3 device missing or in use, 0xFF frame damaged, send it again.

The command IDs are defined in `FBAC_Commands.h` (Arduino) and in the `FbacCommand` enum in `ArduinoConnector.cs` (PC). Keep both in sync.

## 📄 License

This project is open source and distributed under the [GNU General Public License v3.0](LICENSE).

---

## 📬 Contact

For support, ideas, or collaboration:

- GitHub Issues: [Submit here](https://github.com/Bacon8tor/FalconBMSArduinoConnector/issues)
- [![Buy Me A Coffee](https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png)](https://buymeacoffee.com/bacon8tor)

---

**Fly safe and enjoy building your virtual cockpit!**
