# BlackFlag

Taki's reverse-engineering school and workshop for Windows. The **ACADEMY** teaches by doing: missions are real little
programs built to be broken, and BlackFlag's tools unlock as you climb. The **LAB** takes any file apart: what it is, the
clues inside it, and its code (Ghidra for machine code, ILSpy's engine for .NET), with a **LEARN** panel that explains
whatever you click. Files you open are only **read**; the only thing BlackFlag ever runs is a mission target, when you
press ▶ RUN TARGET.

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

## Academy (0.5): learn by breaking real programs

BlackFlag has two rooms (top bar):

- **ACADEMY**: chapters and missions, your rank and points. Each mission is a real little Windows program built for you
  to break (`missions\src\*.c`). **START ▶** opens it in the Lab.
- **LAB**: where you work. The MISSION panel shows the goal, **▶ RUN TARGET** (the target in its own window),
  the flag box / quiz, hints and, once solved, the debrief + **SEE THE SOURCE CODE**.

Every start writes FRESH secrets into the target (new password + flag each time; ↻ NEW SECRETS makes a new copy), so
answers can't be memorised or looked up. Only a SHA-256 of each answer is stored (`%APPDATA%\BlackFlag\progress.json`).
Some missions also change shape per start (1.2 picks a 32- or 64-bit program and new questions; 1.8 picks a different
Windows program).

**Tiers** (0.5): each chapter climbs TRAINING → EASY → MEDIUM → HARD → EXPERT. HARD and EXPERT are real-world style
(leaky apps, firmware, real Windows programs). Points: 50 / 100 / 150 / 250 / 400; each hint costs a quarter of them.
Pirate ranks: Deckhand → Lookout → Gunner → Boatswain → Quartermaster → First Mate → Captain.

**Briefing + free tutorial**: every mission has a BRIEFING (what you know going in). 📖 TUTORIAL (Mission panel, free,
starts by itself the first time) lays floating bubbles with arrows over the real panels. **📖 TOUR** (top bar) walks
through every part of the app, also the panels you haven't unlocked yet.

**Tools unlock as you go** (each mission brings the panel it needs): start = Mission, Overview, Hex, Learn, Notes;
1.1 Strings; 1.2 Imports + Entropy; 1.4 Transform; chapter 2 Assembly + Code (Ghidra). LAYOUT → *Every tool open*
skips the ladder (for real work on your own files).

| Chapter | | Status |
|---|---|---|
| 1 EYES | 1.1 Welcome Mat (training), 1.2 Anatomy, 1.3 Mirror (easy), 1.4 Caesar, 1.5 GhostLock XOR (medium), 1.6 ChatterBox leaky config (hard), 1.7 Smart Lock firmware, 1.8 Field Triage of a real Windows program (expert) | **8 missions, built** |
| 2 TRANSLATION | C next to its assembly (Ghidra) | next |
| 3 CRACKING | jumps, compares, patch a byte | planned |
| 4 LIVE | debugger: memory + registers step by step | planned |
| 5 ALGORITHMS | key checks, keygens | planned |
| 6 WEB | a fake web shop inside BlackFlag: requests, logins, leaked keys, broken access | planned |
| 7 MEMORY BUGS | overflow, use-after-free on a toy server | planned |
| 8 REAL-WORLD SIMS | ARM firmware code, fake Android app, harmless "malware" | planned |
| 9 GRADUATE | your own website and devices, CTFs, bug bounties | planned |

**Mission targets**: no C library, only kernel32 (`missions\src\bf.h`), so each .exe is ~4 KB and everything in it was put
there by the mission. Secrets live in 48-byte "slots" that start with a marker (`@@BF:PASS@@`); BlackFlag finds the marker
and overwrites the slot. The flag slot is XOR-ed with 0x5A. Rebuild after changing a mission: `missions\build.cmd`
(needs Visual Studio Build Tools, C++); the .exe files are in git and embedded in BlackFlag.exe, so other PCs need no compiler.
Targets read from the keyboard or a pipe (ReadFile), run only from `%APPDATA%\BlackFlag\missions\<id>\`, never use the network.

## The workspace

Panels you can drag by their tab anywhere: dock left/right/top/bottom, split, stack as tabs, or float as a window.
Drag the edges to resize. **+ PANEL** brings back a closed panel. **LAYOUT**: Default or your own (Save layout as…). The last layout is restored when you unlock.

| Panel | What it shows |
|---|---|
| Overview | verdict, format, made with, CPU, entropy, packed?, signed?, sections |
| Entropy map | how random each part of the file is (click → Hex) |
| Strings | readable text, tagged URL / IP / PATH / REG / CMD / CRYPTO / MSG; search; double-click → Hex |
| Imports | what it asks Windows for, grouped by ability (network, starts programs, registry, injection…) or by DLL |
| Code | **.NET**: classes → C# (ILSpy engine). **Native / ELF / firmware**: ▶ RUN GHIDRA → functions → C |
| Assembly | the entry point's first instructions (Iced), or the selected Ghidra function's assembly |
| Hex | the bytes, regions shaded (headers, sections), go to / find bytes or text, ⧉ copy hex from the clicked byte |
| Learn | explains what you clicked in any panel |
| Notes | your notes per file, encrypted with your passphrase |
| Mission | the running mission: goal, run target, flag / quiz, hints, debrief |
| Transform | reverse, Caesar (all 25 shifts), XOR one byte (text or hex input, ★ = likeliest key), Base64, inflate zlib, hex ↔ text |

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
