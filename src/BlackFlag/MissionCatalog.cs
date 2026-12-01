// The missions themselves: story, briefing, goal, the guided tour (bubbles that point at the real panels: they explain
// what a panel IS and how things work, never the answer), the paid hints and the debrief.
namespace BlackFlag;

static partial class Academy
{
    // Tour steps used by many missions
    static readonly TourStep TMission = new("mission", "MISSION PANEL", "Your briefing lives here: the story, what you know, and the goal. Scroll it: the answer box and the hints are further down.");
    static readonly TourStep TRun = new("mission.run", "▶ RUN TARGET", "Starts the target program in its own black window, exactly like double-clicking it. It's harmless: it was built for this, it can't reach the internet. Run it first to see what it wants from you.");
    static readonly TourStep TAnswer = new("mission.answer", "YOUR ANSWER", "When the target opens, it prints a flag like BF{word-word-1a2b}. Paste it here. A wrong answer costs nothing: try as often as you like.");
    static readonly TourStep THints = new("mission.hint", "HINTS (cost points) vs TUTORIAL (free)", "Hints are about THIS puzzle and cost points: the first one is only a question. This tour is free and only explains the tools. Try with the tour first.");
    static readonly TourStep TOverview = new("overview", "OVERVIEW: what is this file?", "The ID card of the file: its format (Windows program, firmware…), the CPU it's made for (32/64-bit, ARM…), and its SECTIONS. A program is cut into sections like rooms in a house: .text = the code (CPU instructions), .rdata = read-only data (fixed texts), .data = data the program can change, .pdata/.reloc = bookkeeping for Windows. Click a section: HEX jumps to it.");
    static readonly TourStep THex = new("hex", "HEX: the raw bytes", "Every file is just numbers. Each byte is shown as two hex digits (00–FF = 0–255). Left: where you are in the file (the offset). Middle: 16 bytes per row. Right: the same bytes as letters, when they are readable letters. Text you can read on the right = text stored in the file.");
    static readonly TourStep THexFind = new("hex.find", "FIND IN HEX", "Type text (vault) or bytes (4D 5A) and press Enter: it jumps to the next place where they appear. Click any byte and LEARN tells you its value and which part of the file it's in.");
    static readonly TourStep TStrings = new("strings", "STRINGS: every readable text", "BlackFlag scans the whole file for runs of readable letters and lists them here, with the offset (where in the file). This includes the messages the program shows you, names of Windows functions it uses, section names… and anything ELSE stored as text. A program can only compare your input with something it has: if it's stored as plain text, it's in this list.");
    static readonly TourStep TStringsSearch = new("strings.search", "SEARCH + FILTER", "Type to filter the list. The drop-down shows only one kind (URL, PATH, REG = registry key…). Double-click a string: HEX jumps to it, so you can see what's stored around it.");
    static readonly TourStep TImports = new("imports", "IMPORTS: what it asks Windows for", "Programs don't do everything themselves: they borrow functions from Windows libraries (DLLs). KERNEL32 = files, memory, console. ADVAPI32 = registry, crypto, accounts. WS2_32 = network sockets. WININET / WINHTTP = web requests. BlackFlag groups them by POWER (▲ = interesting powers), and under each power by DLL. A function shown as #115 is imported by number (ordinal) instead of by name.");
    static readonly TourStep TEntropy = new("entropy", "ENTROPY MAP: how random is each part", "Each bar is one block of the file. Low (0–3) = repeated or empty bytes (padding, FF FF FF…). Middle (4–6) = text and code. High (near 8) = compressed or encrypted data: random-looking. Click a bar to jump there in HEX.");
    static readonly TourStep TTransform = new("transform", "TRANSFORM: undo simple hiding", "Programs often store text changed so it doesn't show up in STRINGS: backwards, shifted, XOR-ed, Base64… Put text (or hex bytes) in the box, pick a transformation: it shows every possible result at once. You look for the one that makes sense.");
    static readonly TourStep TTransformOp = new("transform.op", "PICK A TRANSFORMATION", "Reverse: backwards. Caesar: every letter moved by the same number (25 possibilities). XOR: each byte mixed with a key byte (255 possibilities, only readable results shown). Base64: letters+digits+/ that stand for bytes, often ending with =. Inflate: unpack zlib-compressed data. 'HEX input' modes take bytes like 4D 5A 90.");
    static readonly TourStep THexCopy = new("hex.copy", "COPY BYTES FROM HERE", "Click a byte in HEX, then this button copies the bytes from there on (as hex) to the clipboard, ready to paste into TRANSFORM.");
    static readonly TourStep TLearn = new("learn", "LEARN", "Click anything in any panel and this explains it. When you're unsure what something is, click it and read here.");

    public static readonly Mission[] All =
    {
        new("1.1", 1, Tier.Training, "WELCOME MAT", "vault01.exe",
            "A tiny vault program asks for a password. Whoever wrote it was in a hurry.",
            "WHAT YOU KNOW: the vault is a normal Windows program. When you type a password, it compares it with the real one and either opens or says WRONG.\n" +
            "WHAT A FLAG IS: the vault prints a secret code, BF{…}, only when it opens. Pasting that code here proves you got in.\n" +
            "THE BIG IDEA: to compare, the program must HAVE the real password somewhere inside its file.",
            "Find the password, open the vault, paste the flag it prints.",
            new[] { "strings" },
            new[] { TMission, TRun, TAnswer, THints, TOverview, THex, TStrings, TStringsSearch, TLearn },
            new[]
            {
                "The program has to compare your password with the real one. Where would the real one have to be?",
                "In STRINGS, skip the technical ones (.text, KERNEL32.dll, 'This program cannot be run in DOS mode'): every Windows program has those. Look for something the program never says out loud.",
                "One string is a made-up looking word that isn't a message. Run the target and type exactly that.",
            },
            "The password sat in the file as plain text, so anyone with a strings tool reads it in seconds.\n\n" +
            "HOW REAL PROGRAMS DO IT RIGHT: they never keep the password itself. They keep a HASH (a one-way fingerprint, like BlackFlag's own " +
            "passphrase), hash what you type, and compare fingerprints. Even if you find the hash, you can't turn it back.\n\n" +
            "REAL WORLD: \"hardcoded credentials\" are still found in routers, cameras, apps and games every year. It's often the first thing a researcher checks."),

        new("1.2", 1, Tier.Easy, "ANATOMY", "patient.exe",
            "A program is on the operating table. Nothing to crack: you're the doctor doing the check-up.",
            "WHAT YOU KNOW: it's one of several possible programs (a weather station or a cloud backup tool), 32-bit or 64-bit: every start picks one, so don't trust your last answers.\n" +
            "It never really connects anywhere in BlackFlag, but its file still says what it COULD do.\n" +
            "Everything you need is visible WITHOUT running it: OVERVIEW, IMPORTS and STRINGS.",
            "Answer the 4 questions about the file.",
            new[] { "imports", "entropy" },
            new[] { TMission, TOverview, TImports, TEntropy, TStrings, TStringsSearch, new TourStep("mission.answer", "THE QUESTIONS", "Pick or type your answers, then CHECK ANSWERS. It tells you which ones are right, so you can fix the others. No points lost for wrong tries.") },
            new[]
            {
                "OVERVIEW says the CPU (and whether it's 32 or 64-bit) and lists the sections. Which section name holds code?",
                "IMPORTS: open the groups. Each DLL name has a job (the tour explains them). Look at which DLL the network or crypto/registry functions come from.",
                "Web addresses are text: STRINGS has a URL filter in its drop-down.",
            },
            "You just did TRIAGE: the first 5 minutes of every real investigation. Without reading a line of code you know what the program is, " +
            "what powers it asks for and which server it talks to.\n\n" +
            "Malware analysts do exactly this first: imports + strings often tell you most of what a program does.\n\n" +
            "TRICK IN THIS ONE: the program imports network functions but only uses them in a branch that can never run. Imports show what a program " +
            "CAN do, not what it WILL do. To know that, you read the code (chapter 2).", Version: 2, Quiz: true),

        new("1.3", 1, Tier.Easy, "MIRROR", "vault02.exe",
            "Vault 01's author got told off. The new vault 'hides' its keys, and keeps a few old ones lying around.",
            "WHAT YOU KNOW: the vault says it only accepts its CURRENT key.\n" +
            "Rumour says the keys are stored in a way that looks like nonsense at first glance. Several keys exist; only one works.\n" +
            "Guessing them all works too, but read first: in real targets you don't get unlimited tries.",
            "Open the vault and paste the flag.",
            Array.Empty<string>(),
            new[] { TMission, TRun, TStrings, TStringsSearch, THex, TAnswer },
            new[]
            {
                "In STRINGS, some lines have a label and a value (label=value). What do the labels say?",
                "Look at the value next to the label the vault wants. Does it read better from the other end?",
                "Type the value of vault.key.current written backwards.",
            },
            "The program flips what you type and compares it with a flipped key. That's OBFUSCATION: harder to read, not impossible. Anything a program " +
            "can undo by itself, you can undo too: the recipe is in the program.\n\n" +
            "You also used CONTEXT: labels like current / expired / test told you which value matters. Real configs are full of labels like that " +
            "(prod / dev / test keys), and leaked test keys sometimes still work.", Version: 2),

        new("1.4", 1, Tier.Medium, "CAESAR", "vault03.exe",
            "Vault 03 moves every letter of its password forward in the alphabet by a secret number.",
            "WHAT YOU KNOW: the shift is the same for every letter (shift 3: a→d, b→e … z→c). The number changes every time you start.\n" +
            "The vault itself gives a hint about what the password looks like: run it and read.\n" +
            "You now have TRANSFORM.",
            "Find the real password, open the vault, paste the flag.",
            new[] { "transform" },
            new[] { TMission, TRun, TStrings, TTransform, TTransformOp, new TourStep("transform.input", "INPUT", "Paste or type the text here. ◀ SELECTED STRING copies the line you clicked in STRINGS."), TAnswer },
            new[]
            {
                "Find a word in STRINGS that's only letters, looks random and isn't a message. That's the shifted password.",
                "Put it in TRANSFORM → Caesar: all 25 shifts. Which line reads like the vault's hint says?",
                "One of the 25 lines is two English words written together. (The shift number is also in the file, as a single byte in HEX near the password.)",
            },
            "A Caesar shift has only 25 keys, so trying them all (BRUTE FORCE) takes a second. Real encryption has so many keys that trying them " +
            "all would take longer than the universe has existed. That's the whole difference.\n\n" +
            "You also used the program's own message (\"two English words\"): in real reversing, error messages and hints are clues too."),

        new("1.5", 1, Tier.Medium, "GHOSTLOCK", "ghostlock.exe",
            "GhostLock 4.0 promises 'military-grade encryption'. Its STRINGS show no password at all.",
            "WHAT YOU KNOW: the unlock phrase is two English words, but it's stored XOR-ed: every byte mixed with one secret key byte.\n" +
            "The key isn't stored as a plain number either. XOR with ONE byte has only 255 possible keys.\n" +
            "Secrets that a program changes live in its .data section (OVERVIEW → click .data to jump there in HEX).",
            "Find the phrase, unlock GhostLock, paste the flag.",
            Array.Empty<string>(),
            new[] { TMission, TOverview, THex, THexCopy, TTransform, TTransformOp, TRun, TAnswer },
            new[]
            {
                "If STRINGS can't see it, it isn't plain text. Where does a program keep data? Look in .data in HEX: which bytes look like a block that isn't 00 and isn't text?",
                "Click the first byte of a suspicious block, ⧉ COPY HEX FROM HERE, paste into TRANSFORM → XOR one byte (HEX input). It tries all 255 keys.",
                "The block right at the start of .data is the phrase (it ends where the 00 bytes start). In the XOR results, the ★ line made of two words is it.",
            },
            "XOR with a single byte is everywhere: malware hides its strings with it, games hide their settings, cheap 'encryption' in apps uses it. " +
            "With one byte there are only 255 keys, so you try them all and keep the readable result.\n\n" +
            "REAL WORLD: tools like FLOSS and CyberChef do exactly what you just did, automatically, on real malware.\n\n" +
            "\"Military-grade\" on a product box is a red flag: real protection doesn't need marketing words."),

        new("1.6", 1, Tier.Hard, "CHATTERBOX", "chatterbox.exe",
            "ChatterBox 3.2, a chat app, ships its configuration inside the .exe. Someone forgot to remove the admin settings before release.",
            "WHAT YOU KNOW: the app has an admin console that asks for an admin token.\n" +
            "It carries several config blocks (ads, telemetry, admin), written in an encoding that turns any bytes into letters, digits, + and /, often ending with =.\n" +
            "Only one block has the admin token. This is how real apps leak API keys.",
            "Find the admin token, get into the admin console, paste the flag.",
            Array.Empty<string>(),
            new[] { TMission, TRun, TStrings, TStringsSearch, TTransform, TTransformOp, TAnswer },
            new[]
            {
                "Which strings are long, have no spaces, and use letters, digits, + / and maybe = at the end? That's the encoding the briefing describes.",
                "Decode each long block with TRANSFORM → Base64 → text. One of them talks about admin.",
                "The value after \"admin_token\": is what the console wants (without the quotes).",
            },
            "Base64 is not encryption. It's packaging: anyone can unpack it. Yet apps ship tokens, API keys and passwords this way all the time.\n\n" +
            "REAL WORLD: this is one of the most common bug bounty findings: a mobile or desktop app contains an admin token, a cloud key or a " +
            "database password. BlackFlag's FINDINGS scan (Overview) looks for exactly these in real apps, like it did for TradingBuddy.\n\n" +
            "THE FIX: secrets never ship inside an app. The app logs in, and the SERVER decides what that user may do."),

        new("1.7", 1, Tier.Expert, "SMART LOCK", "sl200_firmware.bin",
            "A smart door lock's firmware (its whole brain, dumped from its flash chip). Not a Windows program: you can't run it, only read it.",
            "WHAT YOU KNOW: the lock has a SERVICE PIN that opens it for technicians. The manual says the factory PIN was removed in firmware 2.0.\n" +
            "Firmware is one long block: code, texts, settings, update data, and empty flash (FF FF FF…), with no sections to guide you.\n" +
            "Its settings are stored compressed somewhere. Compressed data looks random. So does encrypted data, which you can't open.\n" +
            "Compressed data usually starts with a small signature (a few known bytes). The tutorial lists common ones.",
            "Find the lock's real service PIN and type it as your answer (just the digits).",
            Array.Empty<string>(),
            new[]
            {
                new TourStep("mission", "THIS IS FIRMWARE", "No .exe, no sections, no imports. Firmware is the whole memory of a device in one file. You navigate it with HEX, STRINGS and the ENTROPY MAP."),
                TStrings, TEntropy, THex, THexFind,
                new TourStep("hex.find", "SIGNATURES (magic bytes)", "Many formats start with fixed bytes. 4D 5A = Windows program (MZ). 50 4B = ZIP. 89 50 4E 47 = PNG picture. 1F 8B = gzip. 78 9C or 78 DA = zlib-compressed data. Firmware also uses its own little labels (4 letters) in front of blocks: look at what's right before a random-looking area."),
                THexCopy, TTransformOp,
                new TourStep("mission.answer", "ANSWER", "Type the PIN digits only. Wrong tries cost nothing."),
            },
            new[]
            {
                "STRINGS has a service_pin, but read it carefully: is it still valid? What else do the strings say about where the config is loaded from?",
                "The ENTROPY MAP shows two random-looking areas. One has a label CFG0 in front of it, the other OTA1 (an encrypted update: a dead end). Go to the one after CFG0.",
                "Right after CFG0 come 4 bytes (the length), then the data starting with 78 9C/78 DA. Click that 78, ⧉ COPY HEX FROM HERE, TRANSFORM → Inflate zlib (HEX input). Read service_pin.",
            },
            "You just did what hardware hackers do with tools like binwalk: map a firmware by entropy, recognise a compressed block by its signature, " +
            "carve it out and unpack it. The decoy in STRINGS (an old factory PIN) is realistic too: firmware is full of leftovers.\n\n" +
            "REAL WORLD: real smart locks, cameras and routers have been opened exactly like this: Wi-Fi passwords and service codes stored in a " +
            "compressed config, readable by anyone who can dump the flash chip.\n\n" +
            "THE FIX: secrets in firmware must be encrypted with a key that lives in a secure chip, not next to the data. The OTA1 block shows " +
            "what that looks like: random, and you couldn't open it."),

        new("1.8", 1, Tier.Expert, "FIELD TRIAGE", "fieldcase.exe",
            "No training target this time: a REAL program that ships with Windows (a copy, taken from your own System32).",
            "WHAT YOU KNOW: Microsoft built it, not BlackFlag. Nobody tuned it for you: real programs are big, noisy and full of things that " +
            "don't matter. Every start may pick a different program.\n" +
            "The questions are computed from the file itself, so the answers are in BlackFlag's panels. Some need counting.",
            "Answer the 5 questions about the real program.",
            Array.Empty<string>(),
            new[] { TMission, TOverview, TImports, new TourStep("imports", "COUNTING BY DLL", "Switch the grouping at the top of IMPORTS to BY DLL: each DLL with how many functions the program takes from it. Names like api-ms-win-… are parts of the C library and Windows split into small pieces."), TEntropy, TStrings, TLearn },
            new[]
            {
                "OVERVIEW: bitness and the list of sections (count them).",
                "IMPORTS → BY DLL shows the count per DLL. For 'networking', look for WS2_32, WININET or WINHTTP.",
                "Entropy per section is in OVERVIEW's section list (the ENTROPY column): pick the highest.",
            },
            "That was a real Microsoft program, and you triaged it like an analyst: what it is, what it uses, where its data is. Real files are " +
            "bigger and noisier than training targets, but the method is the same.\n\n" +
            "TAKE IT WITH YOU: try the same 5 questions on any program on your PC (open it with + OPEN FILE in the Lab). Do it before trusting " +
            "an unknown download: does a 'calculator' import network and registry functions? Does it have a random-looking, packed section?", Quiz: true),
    };
}
