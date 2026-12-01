// The BLACKFLAG TOUR (📖 TOUR button in the top bar): every part of the app and what's inside each panel.
// A target "a|b" means: point at a, or at b if a can't be shown (a panel you haven't unlocked yet → the + PANEL button).
namespace BlackFlag;

static class AppTour
{
    public static readonly TourStep[] Steps =
    {
        new("bar.academy", "ACADEMY", "Your school: chapters and missions from TRAINING to EXPERT, your rank and points. START ▶ on a mission opens its target here in the Lab, with the MISSION panel."),
        new("bar.lab", "LAB", "Your workshop: where files are taken apart. Mission targets open here, and so does anything you open yourself (+ OPEN FILE, or drag a file onto the window)."),
        new("bar.tabs", "OPEN FILES", "Every file you open is a tab up here. Click one to switch: all panels show that file. ✕ or middle-click closes it."),
        new("bar.open", "+ OPEN FILE", "Open any file to investigate: a program, a firmware dump, an app's files. BlackFlag only READS it: nothing you open is run or changed."),
        new("bar.panel", "+ PANEL", "Every tool is a panel. This menu lists them all: ✓ = showing, + = add it back, 🔒 = not unlocked yet (it says which mission brings it). Drag a panel by its title anywhere: left, right, bottom, stacked as tabs, or out as its own window."),
        new("bar.layout", "LAYOUT", "Default puts everything back in place. Save layout as… keeps your own arrangement. 'Every tool open' skips the Academy ladder (for real work on your own files)."),
        new("bar.rank", "RANK", "Your pirate rank and points: DECKHAND → LOOKOUT → GUNNER → BOATSWAIN → QUARTERMASTER → FIRST MATE → CAPTAIN. Harder missions give more points; each hint costs a quarter of the mission's points."),
        new("bar.lock", "🔒 LOCK", "Locks BlackFlag behind your passphrase (Ctrl+L). Your case notes are encrypted with it."),
        new("mission", "MISSION", "Inside: the tier and points, the story, the BRIEFING (what you know), the GOAL, then buttons: ▶ RUN TARGET (start the program in its own window), 📖 TUTORIAL (free tour for this mission), ↻ NEW SECRETS (fresh copy: new password and flag), 📂 FOLDER. Below: the answer box or quiz, the hints, and after solving: the DEBRIEF and the source code."),
        new("overview", "OVERVIEW", "The file's ID card. VERDICT = what BlackFlag thinks it is, in plain words. FORMAT (Windows program, ELF, firmware…), MADE WITH (which language or tools left their marks), CPU (x86 / x86-64 / ARM…), ENTROPY (0–8), PACKED? (is the real code hidden or compressed?), SIGNED? (does it carry a digital signature?). Then FINDINGS (keys and secrets found in the file) and the SECTIONS table: name, size, entropy, meaning. Click a section: HEX jumps there."),
        new("hex", "HEX", "The raw bytes. OFFSET column = position in the file (in hex). 16 bytes per row, then the same bytes as letters (ASCII) on the right; dots = not a printable letter. Shaded areas = known parts (headers, sections). Click a byte: LEARN explains it."),
        new("hex.find", "HEX TOOLS", "go to 0x… jumps to a position. find takes text (password) or bytes (4D 5A) and finds the next match (Enter again = next one). ⧉ COPY HEX FROM HERE copies bytes from the clicked byte on, for TRANSFORM. HEX is read only for now: changing bytes comes in chapter 3 (always on a copy)."),
        new("strings|bar.panel", "STRINGS", "Every run of readable text in the file. Columns: OFFSET (where it is), TAG (what kind: URL, IP, PATH, REG = registry key, CMD = command, CRYPTO, EMAIL, MSG = a message), STRING. Search box and tag filter on top. Double-click a row: HEX jumps there. Unlocked by mission 1.1."),
        new("imports|bar.panel", "IMPORTS", "The Windows functions the program borrows from DLLs. GROUP: BY POWER sorts them by what they let a program do (▲ = worth a look: network, registry, injection, starting programs, spying…). GROUP: BY DLL lists each DLL with how many functions it gives. Click a function: LEARN says what it does. Unlocked by mission 1.2."),
        new("entropy|bar.panel", "ENTROPY MAP", "One bar per block of the file, height = how random the bytes are (0–8). Flat at 0 = empty or padding. 4–6 = code and text. Near 8 = compressed or encrypted. Packed programs and hidden blobs show up as tall walls. Click a bar: HEX jumps there. Unlocked by mission 1.2."),
        new("transform|bar.panel", "TRANSFORM", "Undo simple hiding: reverse, Caesar (all 25 shifts), XOR one byte (all 255 keys, ★ = likeliest), Base64 → text, Inflate zlib (unpack compressed data), hex ↔ text. Text input or HEX input. ◀ SELECTED STRING takes the line you clicked in STRINGS. Unlocked by mission 1.4."),
        new("code|bar.panel", "CODE (chapter 2)", "The program's logic. For .NET programs it shows C# almost as written. For native programs and firmware, ▶ RUN GHIDRA turns machine code back into C-like code: the functions on the left, the code of the one you pick on the right, OPEN IN GHIDRA for the full Ghidra window. Firmware needs the CPU and load address set here. Unlocks in chapter 2."),
        new("asm|bar.panel", "ASSEMBLY (chapter 2)", "The CPU's own instructions, one per line: address, then the instruction (mov, cmp, jmp, call…). It shows the program's first instructions, or the function picked in CODE. Click a line: LEARN explains the instruction. Unlocks in chapter 2."),
        new("learn", "LEARN", "Explains whatever you clicked last, in any panel: a byte, a section, a string's tag, an import, an instruction. When in doubt: click it, read here."),
        new("notes|bar.panel", "NOTES", "Your notes for the open file, saved by themselves and encrypted with your passphrase. Write down what you found: offsets, ideas, what you tried. Real reverse engineers always keep notes."),
    };
}
