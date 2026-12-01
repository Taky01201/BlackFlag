/* Mission 1.6 CHATTERBOX: a chat app ships three config blocks inside the .exe, Base64-encoded
   (ads, telemetry, admin). The admin block holds the admin token. Base64 is NOT encryption: anyone can decode it.
   Lesson: real apps leak keys and tokens exactly like this (BlackFlag's FINDINGS look for them). */
#include "bf.h"

SLOT200(C1, "@@BF:CFG1@@");
SLOT200(C2, "@@BF:CFG2@@");
SLOT200(C3, "@@BF:CFG3@@");
SLOT(FLAG, "@@BF:FLAG@@");

void start(void)
{
    char typed[96], raw[200], json[160];
    const volatile unsigned char *cfg[3] = { C1, C2, C3 };
    const char *t;
    int i, j, ok = 0;
    begin();
    say("=== CHATTERBOX 3.2 ===\r\nServer: offline (BlackFlag)\r\nAdmin console. Enter admin token: ");
    ask(typed, sizeof typed);
    for (i = 0; i < 3; i++) {
        take(cfg[i], raw);
        b64decode(raw, json, sizeof json);
        t = find(json, "\"admin_token\":\"");
        if (!t) continue;
        t += 15;
        for (j = 0; t[j] && t[j] != '"' && typed[j] == t[j]; j++) {}
        if (t[j] == '"' && typed[j] == 0) ok = 1;
    }
    if (ok) show_flag(FLAG);
    else say("\r\n  Invalid token. This attempt was logged (not really).\r\n");
    bye(0);
}
