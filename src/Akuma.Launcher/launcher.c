// Akuma.exe — the only program of Akuma that Windows starts with administrator rights.
//
// The program itself (app\Akuma.exe) is a .NET one, and .NET obeys environment variables before its first own line runs:
// CORECLR_PROFILER_PATH, for one, loads any DLL. Every ordinary program can write such a variable for the user
// (HKCU\Environment), and Akuma would load that DLL with administrator rights, at sign-in without a single question.
// So this small native program, which obeys no such variables, comes first: it keeps only Windows' own ones and starts app\Akuma.exe.
//
// Keep it free of everything it does not need: Windows' own functions from kernel32 and user32, no runtime DLLs.
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#define _CRT_SECURE_NO_WARNINGS // every length is checked before it is copied
#include <windows.h>
#include <wchar.h>

#define LONG_PATH 32768

// Only these reach the program. A list of what is allowed, not of what is dangerous: nobody can promise to know every variable
// that some library obeys. Folders (ProgramData, PUBLIC, USERPROFILE…) are not here: Windows itself looks them up in these
// variables, so the program asks for the real ones and sets them anew (WindowsFolders.cs). What else the user has, for %VAR%
// in their start-up commands, it reads from the registry (UserVariables.cs).
static const wchar_t *const Allowed[] =
{
    L"HTTP_PROXY", L"HTTPS_PROXY", L"ALL_PROXY", L"NO_PROXY", // for the update check; the answers are checked by HTTPS and signature
    L"COMPUTERNAME", L"LOGONSERVER", L"NUMBER_OF_PROCESSORS", L"OS", L"PROCESSOR_ARCHITECTURE", L"PROCESSOR_IDENTIFIER", L"PROCESSOR_LEVEL",
    L"PROCESSOR_REVISION", L"SESSIONNAME", L"TEMP", L"TMP", L"USERDOMAIN", L"USERDOMAIN_ROAMINGPROFILE", L"USERNAME",
};

static wchar_t self[LONG_PATH], app[LONG_PATH], dir[LONG_PATH], command[LONG_PATH + 8];

static BOOL IsAllowed(const wchar_t *name)
{
    for (size_t i = 0; i < ARRAYSIZE(Allowed); i++)
        if (_wcsicmp(name, Allowed[i]) == 0) return TRUE;
    return FALSE;
}

/// Removes every variable that is not on the list; FALSE when one of them is still there.
static BOOL CleanEnvironment(void)
{
    static wchar_t name[LONG_PATH];
    for (int round = 0; round < 8; round++)
    {
        BOOL found = FALSE;
        wchar_t *all = GetEnvironmentStringsW(); // a copy: removing does not disturb the walk
        if (!all) return FALSE;
        for (const wchar_t *v = all; *v; v += wcslen(v) + 1)
        {
            const wchar_t *equals = wcschr(v + 1, L'='); // from the second letter: «=C:=C:\…» are Windows' own
            size_t length = equals ? (size_t)(equals - v) : 0;
            if (*v == L'=' || !length || length >= LONG_PATH) continue;
            wmemcpy(name, v, length);
            name[length] = 0;
            if (IsAllowed(name)) continue;
            SetEnvironmentVariableW(name, NULL);
            found = TRUE;
        }
        FreeEnvironmentStringsW(all);
        if (!found) return TRUE;
    }
    return FALSE;
}

/// Where Windows is, is asked from Windows and not from variables of the user. FALSE when it does not say.
static BOOL SetSystemVariables(void)
{
    static wchar_t windows[MAX_PATH], system[MAX_PATH], path[4 * MAX_PATH];
    UINT w = GetSystemWindowsDirectoryW(windows, MAX_PATH), s = GetSystemDirectoryW(system, MAX_PATH);
    if (w < 3 || w >= MAX_PATH || s < 3 || s >= MAX_PATH) return FALSE;
    SetEnvironmentVariableW(L"SystemRoot", windows);
    SetEnvironmentVariableW(L"windir", windows);
    wcscpy(path, system);
    wcscat(path, L"\\cmd.exe");
    SetEnvironmentVariableW(L"ComSpec", path);
    wcscpy(path, system);
    wcscat(path, L";");
    wcscat(path, windows);
    wcscat(path, L";");
    wcscat(path, system);
    wcscat(path, L"\\Wbem");
    SetEnvironmentVariableW(L"Path", path);
    windows[2] = 0;
    SetEnvironmentVariableW(L"SystemDrive", windows);
    return TRUE;
}

/// The command line without the name of this program, as it was typed.
static const wchar_t *Arguments(void)
{
    const wchar_t *c = GetCommandLineW();
    BOOL quoted = FALSE;
    for (; *c && (quoted || (*c != L' ' && *c != L'\t')); c++) if (*c == L'"') quoted = !quoted;
    while (*c == L' ' || *c == L'\t') c++;
    return c;
}

static int Fail(const wchar_t *text)
{
    MessageBoxW(NULL, text, L"Akuma", MB_OK | MB_ICONERROR | MB_SETFOREGROUND);
    return 1;
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, PWSTR ignored, int show)
{
    (void)instance; (void)previous; (void)ignored; (void)show;
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32); // nothing from the folder this file was started in
    if (!CleanEnvironment() || !SetSystemVariables()) return Fail(L"Не удалось подготовить безопасный запуск Akuma.");
    SetEnvironmentVariableW(L"AKUMA_LAUNCHED", L"1"); // without rights the program starts this launcher, but only once

    DWORD length = GetModuleFileNameW(NULL, self, LONG_PATH);
    wchar_t *slash = length && length < LONG_PATH ? wcsrchr(self, L'\\') : NULL;
    if (!slash || length > LONG_PATH - 32) return Fail(L"Слишком длинный путь к Akuma.exe. Перенеси папку с Akuma ближе к корню диска.");
    slash[1] = 0;
    wcscpy(dir, self);
    wcscat(dir, L"app");
    wcscpy(app, dir);
    wcscat(app, L"\\Akuma.exe");
    if (GetFileAttributesW(app) == INVALID_FILE_ATTRIBUTES)
        return Fail(L"Рядом с Akuma.exe нет папки «app» с самой программой.\n\nРаспакуй архив целиком и запусти Akuma.exe из распакованной папки. "
                    L"Если Akuma была установлена, программу мог удалить антивирус: скачай архив заново и установи её ещё раз — после этого её можно и удалить.");

    const wchar_t *arguments = Arguments();
    if (wcslen(app) + wcslen(arguments) + 4 > LONG_PATH - 1) return Fail(L"Слишком длинная команда запуска Akuma.");
    wcscpy(command, L"\"");
    wcscat(command, app);
    wcscat(command, L"\"");
    if (*arguments) { wcscat(command, L" "); wcscat(command, arguments); }

    STARTUPINFOW own, start;
    ZeroMemory(&start, sizeof start);
    start.cb = sizeof start;
    GetStartupInfoW(&own);
    start.dwFlags = own.dwFlags & STARTF_USESHOWWINDOW; // a shortcut may ask for a minimized window
    start.wShowWindow = own.wShowWindow;
    PROCESS_INFORMATION process;
    if (!CreateProcessW(app, command, NULL, NULL, FALSE, CREATE_UNICODE_ENVIRONMENT, NULL, dir, &start, &process))
    {
        static wchar_t text[1024], reason[512];
        DWORD error = GetLastError();
        if (!FormatMessageW(FORMAT_MESSAGE_FROM_SYSTEM | FORMAT_MESSAGE_IGNORE_INSERTS, NULL, error, 0, reason, ARRAYSIZE(reason), NULL)) reason[0] = 0;
        wsprintfW(text, L"Windows не дала запустить Akuma (ошибка %lu).\n\n%s", error, reason);
        Fail(text);
        return (int)error; // seen in Task Scheduler as the last result
    }
    AllowSetForegroundWindow(process.dwProcessId); // the click was on this program: its window should come to the front
    CloseHandle(process.hThread);

    DWORD code = 0;
    if (wcsstr(arguments, L"--uninstall")) // «Параметры» → «Приложения» waits for the uninstaller to end
    {
        WaitForSingleObject(process.hProcess, INFINITE);
        GetExitCodeProcess(process.hProcess, &code);
    }
    CloseHandle(process.hProcess);
    return (int)code;
}
