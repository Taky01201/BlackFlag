/* Mission 1.5 GHOSTLOCK: the password is XOR-ed with a one-byte key, so STRINGS can't see it at all.
   The key isn't stored as such: it's made from two bytes of the SEED slot (SEED[3] ^ SEED[11]).
   Lesson: XOR with a short key is the most common way programs and malware hide text. One byte = 255 keys = brute force. */
#include "bf.h"

SLOT(PASS, "@@BF:XPAS@@");
SLOT(SEED, "@@BF:SEED@@");
SLOT(FLAG, "@@BF:FLAG@@");

void start(void)
{
    char typed[64], real[48];
    int i;
    unsigned char k = (unsigned char)(SEED[3] ^ SEED[11]);
    begin();
    say("=== GHOSTLOCK 4.0 ===\r\nSecured with military-grade encryption (it says here).\r\nEnter the unlock phrase: ");
    ask(typed, sizeof typed);
    for (i = 0; i < 47 && PASS[i]; i++) real[i] = (char)(PASS[i] ^ k);
    real[i] = 0;
    if (same(typed, real)) show_flag(FLAG);
    else say("\r\n  DENIED.\r\n");
    bye(0);
}
