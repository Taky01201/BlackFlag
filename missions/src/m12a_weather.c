/* Mission 1.2 ANATOMY: a small "weather station" program. Nothing to crack: read the file's anatomy.
   It imports network and registry functions but only uses them if started with 100+ arguments (never),
   so it never actually touches the network or the registry. */
#include "bf.h"
#include <winsock2.h>

SLOT(URL, "@@BF:URL@@@");

void start(void)
{
    char url[48];
    begin();
    take(URL, url);
    say("=== WEATHER STATION v2 ===\r\nTemperature: 4 C   Wind: 12 km/h   Sky: grey\r\n");
    say("(this station would report to its server, but it's offline in BlackFlag)\r\n");
    if (GetCommandLineA()[0] == 0x7F) {          /* never true: only here so the imports exist */
        WSADATA w; HKEY k;
        WSAStartup(0x202, &w);
        RegOpenKeyExA(HKEY_CURRENT_USER, "Software\\WeatherStation", 0, KEY_READ, &k);
        say(url);
    }
    bye(0);
}
