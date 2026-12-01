/* Mission 1.1 WELCOME MAT: the password is stored as plain text inside the program.
   Lesson: anything a program compares against has to be IN the program. Plain text = anyone can read it. */
#include "bf.h"

SLOT(PASS, "@@BF:PASS@@");
SLOT(FLAG, "@@BF:FLAG@@");

void start(void)
{
    char typed[64], real[48];
    begin();
    say("=== VAULT 01 ===\r\nEnter the vault password: ");
    ask(typed, sizeof typed);
    take(PASS, real);
    if (same(typed, real)) show_flag(FLAG);
    else say("\r\n  WRONG. The vault stays shut.\r\n");
    bye(0);
}
