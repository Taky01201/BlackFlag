/* Mission 1.4 SHIFTED: every letter of the password is moved forward in the alphabet by a secret number
   (a Caesar shift, like Julius Caesar's army used). The shift is in the SHIFT slot (one byte).
   Lesson: a simple shift looks like gibberish, but there are only 25 possible shifts: try them all. */
#include "bf.h"

SLOT(PASS, "@@BF:PASS@@");
SLOT(SHIFT, "@@BF:SHFT@@");
SLOT(FLAG, "@@BF:FLAG@@");

void start(void)
{
    char typed[64], real[48];
    int i, k = SHIFT[0];
    begin();
    say("=== VAULT 03: CAESAR LOCK ===\r\nHint: the password is two English words, written together.\r\nEnter the vault password: ");
    ask(typed, sizeof typed);
    for (i = 0; typed[i]; i++)
        if (typed[i] >= 'a' && typed[i] <= 'z') typed[i] = (char)('a' + (typed[i] - 'a' + k) % 26);
    take(PASS, real);
    if (same(typed, real)) show_flag(FLAG);
    else say("\r\n  WRONG. Caesar is not impressed.\r\n");
    bye(0);
}
