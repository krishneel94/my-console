// winmm.dll stand-in for NuvioDeck: forwards everything to the real winmm (copied next to it as winmm_sys.dll)
// except joyGetPosEx, which is muted while the JoyXoff keyboard is up and never reports Select (button 7).
#include <windows.h>
#include <wchar.h>
#include "gate_common.h"

typedef struct { DWORD dwSize, dwFlags, dwXpos, dwYpos, dwZpos, dwRpos, dwUpos, dwVpos, dwButtons, dwButtonNumber, dwPOV, dwReserved1, dwReserved2; } JOYINFOEX_;
static FARPROC realPosEx;
static BOOL mutedJ[16];

__declspec(dllexport) UINT WINAPI gate_joyGetPosEx(UINT id, JOYINFOEX_ *ji)
{
    if (!realPosEx) { HMODULE m = LoadLibraryW(L"winmm_sys.dll"); if (m) realPosEx = GetProcAddress(m, "joyGetPosEx"); }
    if (!realPosEx) return 165; /* JOYERR_UNPLUGGED */
    UINT rc = ((UINT (WINAPI*)(UINT, JOYINFOEX_*))realPosEx)(id, ji);
    if (rc != 0 || !ji || id >= 16) return rc;
    BOOL kb = keyboardUp(); note("joyGetPosEx", kb);
    BOOL centered = ji->dwButtons == 0 && (ji->dwPOV == 0xFFFF || ji->dwPOV == 0xFFFFFFFF) &&
                    ji->dwXpos > 20000 && ji->dwXpos < 45000 && ji->dwYpos > 20000 && ji->dwYpos < 45000;
    if (kb) mutedJ[id] = TRUE; else if (mutedJ[id] && centered) mutedJ[id] = FALSE;
    if (mutedJ[id]) {
        ji->dwButtons = 0; ji->dwButtonNumber = 0; ji->dwPOV = 0xFFFF;
        ji->dwXpos = ji->dwYpos = ji->dwRpos = ji->dwUpos = 32767; ji->dwZpos = 32767; ji->dwVpos = 32767;
    }
    if (hideSelect() && (ji->dwButtons & 0x40)) { ji->dwButtons &= ~0x40u; if (ji->dwButtonNumber) ji->dwButtonNumber--; }
    return rc;
}
BOOL WINAPI DllMain(HINSTANCE h, DWORD r, LPVOID p) { return TRUE; }
