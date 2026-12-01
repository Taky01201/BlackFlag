/* BlackFlag mission runtime: no C library at all, only Windows' kernel32, so the finished .exe is tiny and every
   byte in it is something a mission put there (no thousands of library strings to dig through).
   SLOTS: a mission keeps its secrets in "slots" = arrays that start with a marker like "@@BF:PASS@@".
   When you start a mission, BlackFlag copies the .exe and overwrites each slot with fresh random values,
   so every try has a different password and flag. "volatile" stops the compiler from copying the value elsewhere. */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define SLOT(name, marker) static volatile unsigned char name[48] = marker "...................................."
#define D16 "................"
/* a bigger slot (BlackFlag fills everything between the marker and the final 0) */
#define SLOT200(name, marker) static volatile unsigned char name[200] = marker D16 D16 D16 D16 D16 D16 D16 D16 D16 D16 D16 "............"
#define FLAG_KEY 0x5A   /* the flag slot is XOR-ed with this so it doesn't show up as text */

#pragma function(memset)
void *memset(void *d, int c, size_t n) { unsigned char *p = d; while (n--) *p++ = (unsigned char)c; return d; }

static HANDLE out_h, in_h;

static int len(const char *s) { int n = 0; while (s[n]) n++; return n; }

static void say(const char *s) { DWORD w; WriteFile(out_h, s, len(s), &w, 0); }

/* reads one line from the keyboard, without the Enter */
static int ask(char *buf, int max)
{
    DWORD got = 0;
    ReadFile(in_h, buf, max - 1, &got, 0);   /* works for a keyboard and for a pipe */
    buf[got] = 0;
    while (got > 0 && (buf[got - 1] == '\n' || buf[got - 1] == '\r')) buf[--got] = 0;
    return (int)got;
}

static int same(const char *a, const char *b)
{
    while (*a && *a == *b) { a++; b++; }
    return *a == *b;
}

/* copies a slot into a normal string */
static void take(const volatile unsigned char *slot, char *out)
{
    int i = 0;
    for (; i < 199 && slot[i]; i++) out[i] = (char)slot[i];
    out[i] = 0;
}

/* the text after the first '=' (slots like "vault.key.current=xxxx") */
static const char *after_eq(const char *s) { while (*s && *s != '=') s++; return *s ? s + 1 : s; }

static int starts(const char *s, const char *p) { while (*p && *s == *p) { s++; p++; } return *p == 0; }

static const char *find(const char *s, const char *p) { for (; *s; s++) if (starts(s, p)) return s; return 0; }

/* Base64 → bytes (what the "leaky" missions use for their config) */
static int b64val(char c)
{
    if (c >= 'A' && c <= 'Z') return c - 'A';
    if (c >= 'a' && c <= 'z') return c - 'a' + 26;
    if (c >= '0' && c <= '9') return c - '0' + 52;
    if (c == '+') return 62;
    if (c == '/') return 63;
    return -1;
}
static int b64decode(const char *in, char *out, int max)
{
    int n = 0, bits = 0, v;
    unsigned acc = 0;
    for (; *in && n < max - 1; in++) {
        if ((v = b64val(*in)) < 0) continue;
        acc = (acc << 6) | (unsigned)v;
        bits += 6;
        if (bits >= 8) { bits -= 8; out[n++] = (char)((acc >> bits) & 0xFF); }
    }
    out[n] = 0;
    return n;
}

static void show_flag(const volatile unsigned char *slot)
{
    char f[48];
    int i = 0;
    for (; i < 47 && (slot[i] ^ FLAG_KEY); i++) f[i] = (char)(slot[i] ^ FLAG_KEY);
    f[i] = 0;
    say("\r\n  ACCESS GRANTED\r\n  flag: ");
    say(f);
    say("\r\n  (copy it into BlackFlag's MISSION panel)\r\n");
}

static void bye(int code)
{
    char b[4];
    say("\r\nPress Enter to close.");
    ask(b, sizeof b);
    ExitProcess(code);
}

static void begin(void)
{
    out_h = GetStdHandle(STD_OUTPUT_HANDLE);
    in_h = GetStdHandle(STD_INPUT_HANDLE);
}
