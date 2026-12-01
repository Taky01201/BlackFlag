/* Mission 1.3 MIRROR: the password is stored BACKWARDS. The program turns what you type around before it compares.
   Lesson: programs often store secrets in a changed form. Hiding is not protecting. */
#include "bf.h"

SLOT(PASS, "@@BF:PASS@@");
SLOT(FLAG, "@@BF:FLAG@@");

void start(void)
{
    char typed[64], flipped[64], real[48];
    int n, i;
    begin();
    say("=== VAULT 02: MIRROR LOCK ===\r\nEnter the vault password: ");
    n = ask(typed, sizeof typed);
    for (i = 0; i < n; i++) flipped[i] = typed[n - 1 - i];
    flipped[n] = 0;
    take(PASS, real);
    if (same(flipped, real)) show_flag(FLAG);
    else say("\r\n  WRONG. The mirror shows nothing.\r\n");
    bye(0);
}
