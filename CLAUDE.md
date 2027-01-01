# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

FalconBMS Arduino Connector is a C# Windows Forms application that bridges flight simulator data to Arduino-compatible microcontrollers via serial communication. It reads the Falcon BMS shared memory interface using F4SharedMem library - or DCS World's F-16C via DCS-BIOS - and transmits flight data (LightBits, BlinkBits, DED/PFL displays, instruments) to connected Arduino devices over COM ports.

## Build Commands

This is a .NET Framework 4.8 Windows Forms application using Visual Studio project format.

**Build the project:**
```bash
msbuild FalconBMSArduinoConnector.sln /restore /p:Configuration=Debug
# or for release build:
msbuild FalconBMSArduinoConnector.sln /restore /p:Configuration=Release
```

**Run the application:**
```bash
# Debug build output
./FalconBMSArduinoConnector/bin/Debug/FalconBMSArduinoConnector.exe

# Release build output
./FalconBMSArduinoConnector/bin/Release/FalconBMSArduinoConnector.exe
```

Alternatively, open `FalconBMSArduinoConnector.sln` in Visual Studio and use F5 to build and run.

**Release a new version:** push a `vX.Y.Z` tag. `.github/workflows/release.yml` stamps that version
into `AssemblyInfo.cs`, builds the Velopack installer and publishes the GitHub release, which
installed copies then offer to their users. Pushes to `main` only run `build.yml`.

## Architecture

### Core Components

**FalconConnector.cs** - Falcon BMS shared memory interface
- Uses F4SharedMem.Reader to access flight simulator data
- Provides helper methods to check individual LightBits/LightBits2/LightBits3 states
- Detects if Falcon BMS (or test tools like F4SharedMemoryRecorder) is running
- Returns current flight data including version, flying state, and full FlightData structure

**Sim/** - The sim-source abstraction
- `Sim/ISimSource.cs` declares a backend: status strings plus `Poll()`, which samples the sim once
  and returns a `FlightData`. **`F4SharedMem.FlightData` is the canonical internal model for every
  backend**, which is why `BuildPayload`, all six `IDataView`s and both UI catalogs are
  backend-agnostic without any changes.
- `Sim/SnapshotProvider.cs` is the hand-off between the 50 ms UI tick (one `Poll()`, one
  `Publish()`) and the serial threads (`SnapshotProvider.Current`). A published snapshot is treated
  as immutable, so the reference assignment is the entire synchronisation. Connectors must never
  read a sim directly - that was the old design and it opened one shared-memory reader per tab and
  did the read on the wire thread.
- `Sim/BmsSimSource.cs` wraps `FalconConnector`. It exists partly to pin the call order:
  `isFalconRunning()` sets the flag `GetFalconVersion()` depends on.
- `Sim/SimBackend.cs` is the persisted enum; `Bms` must stay 0 for settings compatibility.

**Sim/DcsBios/** - DCS World backend
- `ExportStreamParser.cs` - the `0x55 0x55 0x55 0x55` + `<addr><len><data>` state machine over a
  `ushort[0x8000]` address space, mirroring the official Arduino library. Decode is
  `(word[addr/2] & mask) >> shift_by`. `FrameComplete` fires per boundary, and strings must only be
  read there: a long string can arrive as several partial writes.
- `DcsBiosClient.cs` - UDP multicast `239.255.50.10:5010` bound with `ReuseAddress` so FBAC
  coexists with DCS-BIOS Hub/Bort, on a background thread.
- `ControlReference.cs` - loads `Saved Games\DCS*\Scripts\DCS-BIOS\doc\json` via
  `JavaScriptSerializer` (no NuGet dependency) and indexes `identifier -> {address, mask, shift_by,
  max_value, max_length}`. **Never hardcode a DCS-BIOS address or mask**: both move between
  releases - `LIGHT_MASTER_CAUTION` is `0x4476`/mask `0x0080`/shift 7 in the old module repo and
  `0x447A`/mask `0x0001`/shift 0 in v0.11.9 - and a stale constant silently reads a neighbouring
  control. `AircraftUsesModule()` reads `AircraftAliases.json` so every airframe DCS-BIOS drives
  with `F-16C_50` (F-16D 50/52, Barak, F-16I) is accepted, not just the literal `F-16C_50`.
- `F16CMapping.cs` - the declarative table. Lamps, gauges and strings all carry *candidate*
  identifier lists, newest first, because DCS-BIOS renames and splits controls between releases
  (`DED_L1` vs `DED_LINE_1`, `CMDS_CH_Amount` vs `CMDS_CH_AMOUNT`, `LIGHT_RWR_SHIP_U` vs
  `LIGHT_RWR_SHIP_UNK`). `UnmappedBmsLamps` lists the BMS bits with no DCS counterpart so the gap is
  explicit rather than an accident of an incomplete table.
- `DcsBiosSimSource.cs` - composes the above and projects into a `FlightData`. Outside a mission
  DCS-BIOS publishes the literal string `"NONE"` in `_ACFT_NAME`, not an empty one, so that
  sentinel is checked explicitly. A fresh `FlightData`
  leaves `DEDLines`/`Invert`/`PFLLines`/`PFLInvert`/`ecmBits` **null**, and `IntellivibeData` is a
  struct behind a property, so it must be copied out, modified and assigned back.

**ArduinoConnector.cs** - Serial communication protocol handler
- Manages COM port connections with handshake protocol (0xA5/0x5A)
- Request/response protocol: Arduino sends command byte (0x01-0x45), PC responds with packet
- Packet format: `[0xAA][type][length][data...][checksum]`
- Runs background read thread to poll for Arduino requests
- Maps 65+ flight data fields to command codes (see README.md table)
- Handles disconnection/reconnection automatically
- Reads `SnapshotProvider.Current`; it owns no reader and does no sim I/O on the serial thread

**VJoy/** - Inputs from the boards to a vJoy virtual joystick (command 0x45, `FBAC_VJoy.h` in the library)
- `VJoyManager.cs` - one shared instance. Boards send their complete state; it is kept per tab and per
  source (USB board or I2C slave), the buttons on one vJoy device are ORed, and only differences are
  written. Quiet sources are released after 3 s by its own timer, not the UI timer, which stands still
  while `ConnectSerial` blocks. Takes an `IVJoyDriver`, so it can be tested without vJoy.
- `VJoyNative.cs` - loads `vJoyInterface.dll` from the user's vJoy install at run time. Do not ship the
  DLL: its version must match the driver. vJoy being absent is a normal state, never an exception.
- `ArduinoConnector.VJoyDevice` is the tab's choice (0 = off), saved in `arduino_tabs.xml`.
- Never clear the flags byte in the 0x43 reply: without bit 0 no board sends inputs.

**DedTextCodec.cs** - DED/PFL character encoding
- Converts display text plus its inversion mask into the custom font encoding (inverted letters
  become lowercase, other inverted chars are +128)
- Shared by the serial path and the on-screen preview so both render identically

**Form1.cs** - Main UI using MetroFramework
- Multi-tab interface for managing multiple Arduino connections simultaneously
- Theme/style persistence using XML serialization to `%USERPROFILE%\Documents\My Games\FBAC\`
- System tray support for background operation
- 50ms timer polling Falcon status; only the visible Data tab is updated, and all views are
  blanked once when BMS exits

**Form1.Data.cs / UI/ / Controls/** - The Data panel, generated rather than hand-placed
- `UI/FlagCatalog.cs` reflects over the F4SharedMem flag enums (`LightBits`/`2`/`3`, `BlinkBits`,
  `HsiBits`, `MiscBits`, `PowerBits`, `AltBits`, `BettyBits`), keeping single-bit members
  (`popcount == 1`) and discarding the composite `AllLampBits*On` masks. Friendly labels live in
  a `DisplayOverrides` table; a DEBUG `AssertShape()` guards against an F4SharedMem update
  silently adding or renaming a flag.
- `UI/DataFieldCatalog.cs` declares every scalar reading with its units and enum-name formatting.
- `UI/DataPanelBuilder.cs` generates all ten `MetroTabPage`s from those catalogs.
- `Controls/LedIndicator.cs` is the read-only lamp (owner-drawn `Control`, red/amber/green,
  invalidates only on state change). `Controls/DataValueRow.cs` is a caption/value pair with a
  dirty-check.
- Because the UI is generated from the enums, a flag cannot be silently left without a viewer -
  which is how `LightBits.ONGROUND`, `AutoPilotOn` and `TFR_STBY` had no UI before.

**Updates/ and Form1.Updates.cs** - Auto-update via Velopack and GitHub Releases
- `Program.Main` must call `VelopackApp.Build().Run()` before anything else: Setup and the updater
  launch the exe with hook arguments.
- `Updates/UpdateService.cs` wraps `UpdateManager`. `IsInstalled` is false when run from `bin\` or an
  unzipped copy, and the startup check is then skipped.
- The prompt is raised from the 50 ms timer so it can be held while a sim is running.
- Apply with `WaitExitThenApplyUpdates` plus `Application.Exit()`, never `ApplyUpdatesAndRestart`,
  which ends the process itself and skips `Form_Closing`.
- To rehearse an update, `vpk pack` two Debug builds into one folder, install the older one and
  start it with `FBAC_UPDATE_FEED` set to that folder (DEBUG builds only).
- Never change the `FBAC` packId in `release.yml`: existing installs would stop updating.

### Data Flow

1. The 50 ms UI timer calls `ISimSource.Poll()` **once** and hands the snapshot to
   `SnapshotProvider.Publish()`. This is the only place a sim is read.
2. `ArduinoConnector` instances (one per tab) listen for command bytes from Arduino devices
3. When Arduino sends command (e.g., 0x01 for LightBits), ArduinoConnector:
   - Reads `SnapshotProvider.Current` (null -> zero-filled reply of the correct length)
   - Converts requested field to byte array (BitConverter for primitives, DedTextCodec for text)
   - Sends response packet with checksum
4. The same tick refreshes the status labels and, when the Data panel is visible, the selected
   tab's `IDataView`

### Serial Protocol Details

The full spec (protocol v2) is in README.md. Command IDs live in the `FbacCommand` enum in ArduinoConnector.cs and must match `FBAC_Commands.h` in the Arduino library repo.

- Baud rate: 115200, 8N1, no flow control
- Handshake on connect: PC sends 0xA5 every 250 ms for up to 4 s until the Arduino answers 0x5A
- DTR enable option for Arduino Leonardo/ProMicro/Micro variants
- Command/response cycle: Arduino requests specific data by command code; the response type always equals the command (unknown commands get type 0x00)
- Checksum validation: `sum(type + length + all_data_bytes) & 0xFF`
- When BMS data is unavailable the PC still replies with a zero-filled payload of the correct length
- A bare 0x5A from a connected Arduino (older libraries) is answered with a bare 0xA5 so it can re-handshake
- v2 additions: 0x43 protocol version, 0x44 all lights + ECM in one packet, 0x45 inputs for vJoy (the only request with a payload)

### Font Handling

Custom TrueType font `falconded.ttf` embedded as resource, loaded via `PrivateFontCollection` to render DED display accurately with inverted characters (lowercase = inverted uppercase in custom font). If the resource fails to load, `LoadCustomFont()` falls back to a generic monospace font - without that fallback the inversion remapping renders as apparently random lowercase letters in a proportional font, which looks like a data bug rather than a font bug.

### Settings Persistence

Two XML files in `%USERPROFILE%\Documents\My Games\FBAC\`:
- `user_settings.xml` - Theme (Light/Dark), ColorStyle, `Backend` (the `SimBackend` enum) and `CheckForUpdates`
- `arduino_tabs.xml` - List of Arduino tab configurations (port name, custom tab name, baud rate, vJoy device)

## Dependencies

- **F4SharedMem.dll** - Falcon BMS shared memory interface (referenced from Downloads folder, not in repo)
- **MetroFramework** - Modern UI library (`MetroModernUI` NuGet `PackageReference`)
- **Velopack** - Installer and auto-update. Keep the NuGet version and `VPK_VERSION` in
  `release.yml` the same
- **Microsoft.VisualBasic** - Used for InputBox dialog
- **System.Web.Extensions** - `JavaScriptSerializer`, for the DCS-BIOS control reference. Part of
  the .NET Framework, so the DCS backend adds no NuGet package
- **DCS-BIOS** - Not a build dependency. The user installs it into DCS; FBAC reads its UDP export
  stream and its on-disk control reference at runtime

## Important Notes

- F4SharedMem.dll is resolved from `src\lib\F4SharedMem.dll` if present, otherwise the old Downloads path; override with `/p:F4SharedMemPath=...`
- The application expects Falcon BMS process or F4SharedMemoryRecorder.exe to be running; under the
  DCS backend it expects DCS plus an installed DCS-BIOS
- The old `DCSConnector.cs` (a blocking TCP line-reader on port 31090) was deleted when real DCS
  support landed - it had nothing to do with the actual DCS-BIOS protocol
- Multiple Arduino connections are supported simultaneously via tab interface
- All flight data fields are documented in README.md table (cases 0x01-0x44)
- DED/PFL line normalization accounts for special characters (arrows, asterisks, underscores) and inversion
- Every field the protocol exposes has a viewer in the Data panel. When adding a command, add a
  matching entry to `UI/DataFieldCatalog.cs` (scalars) - flag bitfields are picked up
  automatically by `UI/FlagCatalog.cs` with no code change at all
- The Data panel is built at runtime, so `Form1.Designer.cs` contains only the window chrome.
  Do not re-add data controls to the designer
