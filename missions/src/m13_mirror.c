/* Mission 1.3 MIRROR: the vault keeps several keys, all written BACKWARDS, each with a label.
   Only the one labelled "current" opens it. Lesson: hiding isn't protecting, and decoys need reading, not guessing. */
#include "bf.h"

SLOT(K1, "@@BF:KEY1@@");
SLOT(K2, "@@BF:KEY2@@");
SLOT(K3, "@@BF:KEY3@@");
SLOT(K4, "@@BF:KEY4@@");
SLOT(FLAG, "@@BF:FLAG@@");

void start(void)
{
    char typed[64], flipped[64], key[48];
    const volatile unsigned char *keys[4] = { K1, K2, K3, K4 };
    int n, i, ok = 0;
    begin();
    say("=== VAULT 02: MIRROR LOCK ===\r\nThis vault only accepts its CURRENT key.\r\nEnter the vault password: ");
    n = ask(typed, sizeof typed);
    for (i = 0; i < n; i++) flipped[i] = typed[n - 1 - i];
    flipped[n] = 0;
    for (i = 0; i < 4; i++) {
        take(keys[i], key);
        if (starts(key, "vault.key.current=") && same(after_eq(key), flipped)) ok = 1;
    }
    if (ok) show_flag(FLAG);
    else say("\r\n  WRONG. The mirror shows nothing.\r\n");
    bye(0);
}
