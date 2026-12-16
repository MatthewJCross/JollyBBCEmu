# JollyBBCEmu

A C# emulator for the Acorn BBC Micro Model B, with experimental support for the BBC Master 128. JollyBBCEmu is part of the Jolly emulator collection and reuses the 6502 CPU implementation from the Jolly C64 emulator.

The application provides a native Windows desktop interface, runs BBC firmware and software directly on the emulated hardware, and uses Jolly2DEngine for DirectX display output.

## Features

- **CPU:** NMOS 6502 emulation at 2 MHz, interrupt handling and peripheral bus timing; experimental 65C12 instruction support for the Master.
- **Memory:** 32 KB Model B RAM, MOS, BASIC and sideways ROM banking; experimental Master RAM overlays and sideways RAM.
- **Video:** MC6845 CRTC and Video ULA, bitmap Modes 0–6 and Mode 7 teletext, palettes, cursor and screen scrolling, scanline-based mixed-mode colour rendering, and a 4:3 display.
- **Sound:** SN76489-style tone and noise generation, NAudio output, volume and mute.
- **Disks:** Intel 8271 DFS controller, two physical drives, SSD/DSD disk images, boot support, write protection and explicit disk-copy saving.
- **Additional disk support:** Experimental WD1770 controller and ADFS ADF/ADL sector images.
- **Cassette:** Experimental UEF and gzip-compressed UEF playback, rewind and eject.
- **Input:** BBC keyboard matrix, logical UK PC keyboard mapping, physical BBC layout, configurable cursor-key and gamepad mappings, Xbox controller support.
- **Machine control:** BREAK, power cycle, pause/resume, speed adjustment from 10% to 1000%, and unlimited speed.
- **Save states and screenshots:** Save and restore machine state, and capture the emulated display as PNG.
- **Diagnostics:** CPU registers, ROM checksums, hardware status, disk activity, application logging and automated self-tests.

## System requirements

- Windows, 64-bit.
- .NET 10 SDK and Visual Studio with the **Desktop development with .NET** workload to build the source.
- DirectX-compatible graphics hardware.
- Jolly2DEngine x64 DLL and matching shaders, supplied in the project's `Libraries` directory.
- NAudio 3.3.0 and the graphics NuGet dependencies specified in the project.

The application follows the Jolly template framework, using WPF, MVVM, a custom resizable window, dark themes, an About dialog, window-state persistence and application logging.

## Building and running

1. Extract the complete project archive.
2. Open `JollyBBCEmu.slnx` in Visual Studio.
3. Restore NuGet packages.
4. Place the required ROM images into `JollyBBCEmu/ROMs`.
5. Select the **Release** configuration and build. The project targets x64.
6. Start JollyBBCEmu.

The project copies recognised ROM files into the output ROMs directory. If automatic loading fails, place the ROMs in the `ROMs` directory beside the compiled application or load them manually from **File**.

### Required ROMs

Supply your own legally obtained BBC ROM images. No proprietary ROMs are distributed with the emulator.

| Recommended filename | Description | Size |
|---|---|---:|
| `OS12.ROM` | BBC MOS 1.20 | 16 KB |
| `BASIC2.ROM` | BBC BASIC II | 16 KB |
| `DFS.ROM` | Intel 8271-compatible DFS/DNFS filing-system ROM | 8 or 16 KB |

MOS and BASIC are required to start the default machine. The DFS ROM is required to use standard DFS disks. Do not use WD1770 or ADFS firmware in place of the Intel 8271 DFS ROM.

After booting, the expected display includes the BBC Computer banner, Acorn DFS (if fitted), BASIC and the BASIC prompt (`>`).

## Loading disk-based games

1. Select **Load disk** and choose a standard `.ssd` or `.dsd` image.
2. Select **Boot disk**, or press **Shift+F12** while the emulator has keyboard focus.
3. If the disk has an automatic boot action configured, its boot program should run.
4. If no program starts, click the display and enter:

   ```basic
   *DISC
   *CAT
   ```

The catalogue shows the disk title, boot option and available filenames. The disk title is not necessarily the name of an executable. A disk with **Option 0 (off)** has no automatic boot action.

Run the appropriate program using the actual filename listed in the catalogue. For example:

```basic
*RUN GAME
```

For BASIC programs, use:

```basic
CHAIN "GAME"
```

These are examples; individual games may use different loaders.

### Example: Jet Set Willy II

On the disk with the title `jetset2`, the catalogue contains the file `JSWII`. Try:

```basic
*RUN JSWII
```

If the file is a BASIC loader instead, use `CHAIN "JSWII"`. Use the launch command appropriate to the particular disk edition.

The BBC version uses Z and X for left and right, and the BBC colon/asterisk key for jumping. With logical PC keyboard symbols enabled, use Shift+8 or the numeric keypad asterisk. In physical BBC keyboard mode, try the PC apostrophe key directly.

### Example: Elite

Mount the disk, inspect its catalogue with `*CAT`, and run the appropriate Elite loader for that edition. The disk may not have an automatic boot action. Use the controls given by the game, or configure a gamepad/keyboard mapping through **Controls → Game controls**.

### Disk drives and images

| Format | Description |
|---|---|
| SSD | Single-sided DFS sector image |
| DSD | Double-sided, track-interleaved DFS sector image |
| ADF | Experimental single-sided ADFS sector image |
| ADL | Experimental double-sided ADFS sector image |

The default DFS controller targets standard 40- and 80-track media, with ten 256-byte sectors per track. Drive 0 is mounted from the toolbar; use **Disk → Mount drive 1** for the second physical drive. DFS logical drives 2 and 3 select the other side of the corresponding double-sided physical disk.

Images are initially write-protected. To modify a disk:

1. Enable the appropriate drive's writes using the **Disk** menu.
2. Make changes from the emulated computer.
3. Select **Disk → Save drive 0 copy** or **Save drive 1 copy**.

Writes modify an in-memory image. The original disk image is not automatically overwritten.

## Loading cassette-based games

1. Choose **Tape → Load UEF tape** and select a `.uef` or `.uef.gz` image.
2. Click the emulated screen and enter `*TAPE`.
3. Issue the correct loading command for the program, for example:

   ```basic
   CHAIN ""
   ```

The BBC MOS controls the cassette motor automatically. Choose **Tape → Rewind tape** before retrying a load, or **Eject tape** to remove the image. Cassette playback is experimental; raw-bit and protected recordings are not fully supported.

## Keyboard and controllers

Click inside the emulated display to give the BBC keyboard focus.

| PC key | BBC function |
|---|---|
| Letters and digits | Corresponding BBC matrix keys or logical symbols |
| Enter | RETURN |
| Backspace / Delete | DELETE |
| Arrow keys | Cursor keys, unless remapped |
| F1–F9 | BBC f1–f9 |
| F10 | BBC f0 |
| F11 / End | COPY |
| F12 / Pause key | BREAK |
| Shift+F12 | SHIFT+BREAK |
| Caps Lock | CAPS LOCK |
| Home | SHIFT LOCK |

**View → PC keyboard symbols** provides logical punctuation mapping for typing BASIC commands on a modern PC. For example, Shift+8 produces an asterisk and Shift+3 produces a pound sign on a UK keyboard. The numeric keypad multiplication key produces an asterisk without needing Shift.

Disable this option for direct physical BBC matrix controls. This is often preferable for old games that scan individual keys rather than reading characters.

Open **Controls → Game controls** to configure the four PC cursor keys and the optional XInput controller-to-keyboard mapping. Cursor and Elite presets are supplied. The controller also provides analogue joystick input to the emulated ADC; the left stick or D-pad provides direction and the A button provides fire. Control settings persist in `%LOCALAPPDATA%\JollyBBCEmu\controls.json`.

Game-specific presets may need adjustment to match the edition being played. The current version does not remap arbitrary PC letter or Space keys.

## Display, speed and audio

- **View → Scanline video (mixed-mode colour):** capture bitmap video with per-scanline palettes for games that change display modes or colours during a frame. Disable it to fall back to the simpler framebuffer renderer if needed.
- **View → Raw framebuffer:** use the independent WPF display path for troubleshooting DirectX output.
- **View → Display test:** show a generated display test pattern without relying on BBC software.
- **Speed:** use 100% for normal play, or increase the slider/select Unlimited for accelerated emulation and loading. Actual maximum speed depends on the host computer.
- **Volume / Mute:** adjust normal-speed audio output. Sound playback is intentionally disabled outside normal 100% speed.

The emulation target is 2 MHz with a nominal 50 Hz frame rate (40,000 CPU clocks per frame).

## Save states and screenshots

Select **File → Save state** to save a `.jbs` machine-state file. Use **File → Load state** to resume it. States contain CPU, RAM and peripheral state and validate the machine model, ROM hashes and mounted media before loading.

Keep the same ROMs, disk contents, write-protection settings and tape image. State files do not embed or roll back disk images; save modified disk media separately. Save states after booting and preferably while paused. Transient host input, rendered fields and audio queues are not preserved. Only load states from trusted sources.

Select **File → Save screenshot** to save the emulated display as a 768×576 PNG, without the surrounding application interface.

## Alternative machine configurations

| Configuration | Status | Firmware |
|---|---|---|
| BBC Model B / Intel 8271 | Default and best-established | MOS 1.20, BASIC II, 8271 DFS |
| BBC Model B / WD1770 | Experimental | MOS, BASIC, matching WD1770 DFS or ADFS |
| BBC Master 128 | Experimental | Compatible 128 KB Master MOS bundle |

Select a configuration from the **Machine** menu.

For the WD1770 configuration, supply a matching filing-system ROM via **File → Load filing-system ROM**. The loader also recognises `DFS1770.ROM`, `1770DFS.ROM` and `ADFS.ROM` as candidate ROMs for this configuration. This does not replace the original 8271 ROM.

The experimental Master configuration expects a 128 KB bundle consisting of the 16 KB MOS block followed by sideways ROM banks 9–15, with BASIC in bank 12. Other ROM layouts are not automatically converted. The implementation includes 65C12 extensions, memory overlays, basic RTC registers and WD1770, but complete Master compatibility has not been established.

## Diagnostics and troubleshooting

| Symptom | Suggested action |
|---|---|
| Missing BASIC prompt | Check MOS/BASIC ROM sizes, validity and directory. |
| DFS not displayed on startup | Check the filing-system ROM matches the selected controller. |
| Game will not autoboot | Check the boot option and filename using `*CAT`. |
| Keyboard symbols incorrect | Toggle logical PC keyboard symbols; click the display to regain focus. |
| Game movement or jump keys differ | Use physical layout or configure the available game mappings. |
| Display is black or colours incorrect | Try Display test, Raw framebuffer, or disable scanline video. |
| Sound absent | Check mute, 100% speed and output device. |
| Disk loading fails | Verify image format, drive selection, controller and ROM. |

**Help → Self-test** runs synthetic CPU and device checks using generated test data. **Help → Real-ROM boot test** checks the actual Model B firmware startup and BASIC operation. **Help → Real-ROM DFS test** checks a diagnostic disk and boot action. Both real-ROM tests run separately from the live emulated machine.

To test without a commercial game, choose **Disk → Mount diagnostic disk**, then **Boot disk**. The supplied generated BOOTTEST.ssd should display `DISK BOOT OK`.

Use **View → Show hardware diagnostics** for additional information, and **Help → Save diagnostics** to save a log including CPU and peripheral status, ROM hashes and execution history. The application's diagnostic directory is under `%LOCALAPPDATA%\JollyBBCEmu\Diagnostics`.

## Project structure

| Directory | Purpose |
|---|---|
| `CPU/` | Reused 6502 CPU, opcode table and CMOS extensions |
| `Core/` | Machine, memory bus, VIA, ADC, serial, keyboard, state and tests |
| `Video/` | CRTC, Video ULA, raster video, teletext and framebuffer rendering |
| `Audio/` | SN76489 emulation |
| `Disk/` | Disk images and 8271/1770 floppy controllers |
| `Tape/` | UEF cassette image handling |
| `Game/` | Emulator session, Jolly2DEngine integration and input |
| `ViewModels/` | MVVM commands and application state |
| `Services/` | Common application and window services |
| `Libraries/` | Jolly2DEngine DLL and shaders |
| `ROMs/` | User-supplied firmware |
| `Games/` | Generated diagnostic disk and optional user-supplied disk images |

The user interface and rendering are separated from the machine execution worker. The ROM code executes on the emulated CPU rather than a host-side BASIC interpreter.

## Compatibility and current limitations

Release 1.0.0 RC1 is a source release candidate. Model B/8271, BASIC startup, Elite gameplay and keyboard corrections were demonstrated during development. A Jet Set Willy II disk catalogue has also been observed. This is not a comprehensive game compatibility certification.

The release candidate was subjected to static source and archive checks, not a complete Windows runtime regression suite. The WD1770, ADFS, UEF and Master 128 implementations particularly require real-ROM and real-game testing.

The emulator is not cycle-exact. Some undocumented CPU instructions, within-line raster effects, teletext details, VIA handshaking, cassette waveforms, disk formatting and protection, RTC interrupts and Master configuration persistence are approximate, incomplete or unsupported. Nonstandard and protected disk/tape formats are not currently targeted.

For general use, the Model B/8271 configuration is recommended. Keep a backup of original media and test new configurations with copies.

## Software and firmware

JollyBBCEmu is an independently developed emulator. It does not include original commercial BBC games or proprietary Acorn firmware. Use software and ROM images that you are entitled to use.

