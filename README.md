# BlackFlag

Taki's reverse-engineering learning lab for Windows. Drop in a file, and BlackFlag shows what it is, the clues inside it,
and its code (via Ghidra for machine code, ILSpy's engine for .NET), with a **LEARN** panel that explains whatever you
click. It only **reads** files: nothing is ever run or changed.

Use it on your own files and devices (learning, making your own things work together). Not for cracking paid software
or cheating in online games.

## Install on another PC

The code is in the private GitHub repo **Taky01201/BlackFlag** (Ghidra + Java are NOT in git, setup downloads them).
In CMD:

```
winget install Git.Git Microsoft.DotNet.SDK.10
cd C:\Claude
git clone https://github.com/Taky01201/BlackFlag.git
C:\Claude\BlackFlag\setup.cmd
```

The first clone opens a GitHub login in the browser. setup.cmd downloads Ghidra 12.2 and Java 25 (~1.2 GB, once),
builds, and puts BlackFlag on the desktop. Each PC has its own passphrase and notes (`%APPDATA%\BlackFlag`, never in git).
**Updates:** close BlackFlag, run `C:\Claude\BlackFlag\update.cmd`.

## Start it

`src\BlackFlag\bin\Release\net10.0-windows\BlackFlag.exe` (build: `dotnet build -c Release` in `src\BlackFlag`).
You can also drag a file onto the exe, or pass it on the command line.

1. **First start: set a passphrase.** It locks BlackFlag and encrypts your case notes. It is never stored, only a
   salted PBKDF2 fingerprint. 5 wrong tries = 1 minute wait. **LOCK** (or Ctrl+L) locks it again.
2. After the passphrase the skull laughs while BlackFlag loads (≈ 2 s).
3. **+ OPEN FILE** (Ctrl+O) or drag files onto the window. Each file is a tab (✕ or middle-click closes it).

## Watch Claude work (0.3)

**LAYOUT → Watch Claude (octopus map)**. BlackFlag becomes the translator between you and Claude:

- **CLAUDE TERMINAL** (left): pick a folder, **▶ START CLAUDE**. A real Claude Code session runs inside BlackFlag
  (BlackFlag draws the screen itself through Windows' pseudo console). Click the black area and type. Right-click or
  Ctrl+V pastes. **■ STOP** kills Claude and everything it started, instantly. *skip permissions* =
  `--dangerously-skip-permissions` (Claude doesn't ask before acting).
- **🛡 DEVICE GUARD: ON / OFF**: on by default. Before every command Claude runs in a session started here, BlackFlag
  checks it (a Claude Code hook: `BlackFlag.exe --hook-guard`). Commands that WRITE to a device (fastboot flash, mtk w/e,
  esptool write_flash, dd, erase…) are blocked and Claude is told why; reading from devices still works. Blocks are
  logged in `%APPDATA%\BlackFlag\guard.log`. Turn it off only on purpose, with a verified backup.
- **WORK MAP** (middle): Claude is the big octopus. Reading a file = a little octopus runs to the file and brings the
  page back; changing a file = it carries an amber page there; searching = magnifier; commands = the terminal box,
  internet = globe, devices = red chip, helpers = purple. Your messages arrive as an envelope. Bottom: a timeline of the
  last steps (click one for the plain-language explanation) and the cost meter (tokens since you opened the map, in API
  prices; on a Claude plan it counts toward your limits, it isn't billed).
- **STEPS** (right): every step in plain language, newest at the bottom.

The map follows the session started in the terminal; with none, it follows the newest Claude Code session on this PC
(read from `~\.claude\projects\…\*.jsonl`, read-only).

## The workspace

Panels you can drag by their tab anywhere: dock left/right/top/bottom, split, stack as tabs, or float as a window.
Drag the edges to resize. **+ PANEL** brings back a closed panel. **LAYOUT**: Study (default), Code focus, Firmware,
or your own (Save layout as…). The last layout is restored when you unlock.

| Panel | What it shows |
|---|---|
| Overview | verdict, format, made with, CPU, entropy, packed?, signed?, sections |
| Entropy map | how random each part of the file is (click → Hex) |
| Strings | readable text, tagged URL / IP / PATH / REG / CMD / CRYPTO / MSG; search; double-click → Hex |
| Imports | what it asks Windows for, grouped by ability (network, starts programs, registry, injection…) |
| Code | **.NET**: classes → C# (ILSpy engine). **Native / ELF / firmware**: ▶ RUN GHIDRA → functions → C |
| Assembly | the entry point's first instructions (Iced), or the selected Ghidra function's assembly |
| Hex | the bytes, regions shaded (headers, sections), go to / find bytes or text |
| Learn | explains what you clicked in any panel |
| Notes | your notes per file, encrypted with your passphrase |

## Electron apps (0.2.0) and FINDINGS

An Electron app's .exe (like TradingBuddy.exe) is Google Chrome's engine, not the app: BlackFlag says so and offers a
button to open `resources/app.asar`, the archive with the app's real JavaScript. In an ASAR case the Code panel is a file
browser (start with package.json; node_modules = other people's libraries), minified JavaScript is unfolded into lines,
and the top box searches all files at once (supabase, fetch(, password, token…).

**FINDINGS** (Overview) lists keys left in any file: Supabase URL / anon / service_role keys (the JWT is decoded to read
its role), Supabase secret keys, OpenAI, Anthropic, Google, GitHub, Stripe keys, private keys, database passwords.
● = fine (public by design), ▲ = DANGER (anyone with the app can use it: revoke it, keep it on a server).
TradingBuddy 3.1.13: only the Supabase URL + **anon** key (fine), no secret keys.

## Ghidra

`tools\ghidra_12.2_PUBLIC` + `tools\jdk-25.*` (Ghidra needs Java 25; both portable, nothing installed system-wide).
BlackFlag runs Ghidra headless with `GhidraScripts\BlackFlagExport.java`, which streams every function (C + assembly)
into `%APPDATA%\BlackFlag\ghidra\<sha256>\functions.jsonl`. The first analysis takes minutes; after that it's instant.
**OPEN IN GHIDRA ↗** opens the same project in the full Ghidra window.

Raw firmware has no header that says the CPU or load address: pick them in the Code panel.
Nokia 130 dump (`C:\Claude\NokiaRE\nokia130_flash_0x10000000.bin`): **ARM 32-bit (v5t)**, base **0x10000000**.

## Where things are kept

`%APPDATA%\BlackFlag`: `config.json` (passphrase fingerprint, recent files, layout), `cases\<sha256>.notes`
(encrypted notes), `layouts\*.xml`, `ghidra\<sha256>\` (Ghidra project + results).
Forgot the passphrase: delete `config.json`, set a new one (old notes can't be opened any more).

## Built with

.NET 10 WinForms · DockPanelSuite (MIT) · ICSharpCode.Decompiler (MIT) · Iced (MIT) · Ghidra (Apache 2.0) ·
Eclipse Temurin JDK (GPLv2 + Classpath Exception).
