/* Mission 1.2 ANATOMY, variant B: a "cloud backup" tool. It imports internet (WININET) and crypto (ADVAPI32)
   functions but only uses them in a branch that never runs, so it never touches the network or your files. */
#include "bf.h"
#include <wininet.h>
#include <wincrypt.h>

SLOT(URL, "@@BF:URL@@@");

void start(void)
{
    char url[48];
    begin();
    take(URL, url);
    say("=== SKYBOX BACKUP 1.9 ===\r\nLast backup: never   Files waiting: 0\r\n(offline in BlackFlag: nothing is uploaded)\r\n");
    if (GetCommandLineA()[0] == 0x7F) {          /* never true: only here so the imports exist */
        HCRYPTPROV p;
        HINTERNET h = InternetOpenA("SkyBox", 0, 0, 0, 0);
        InternetOpenUrlA(h, url, 0, 0, 0, 0);
        CryptAcquireContextA(&p, 0, 0, PROV_RSA_FULL, 0);
    }
    bye(0);
}
