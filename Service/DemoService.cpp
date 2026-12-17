#include <chrono>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>
#include <thread>
#ifdef _WIN32
#include <windows.h>
#include <conio.h>
#endif

std::filesystem::path logFile = "ServiceFile.log";

void WriteLog(const std::string& line) {
    std::ofstream(logFile, std::ios::app) << line << '\n';
    std::cout << line << std::endl;
}

template<class Wait>
void RunCounter(Wait wait, int limit) {
    int nCount = 0;
    WriteLog("Service started");
    while ((limit == 0 || nCount < limit) && wait()) {
        WriteLog("nCount = " + std::to_string(++nCount));
    }
    WriteLog("Service stopped");
}

#ifdef _WIN32
wchar_t serviceName[] = L"DemoService";
SERVICE_STATUS_HANDLE handle;
HANDLE stopEvent;

void Report(DWORD state, DWORD error = NO_ERROR) {
    SERVICE_STATUS status{};
    status.dwServiceType = SERVICE_WIN32_OWN_PROCESS;
    status.dwCurrentState = state;
    status.dwControlsAccepted = state == SERVICE_RUNNING ? SERVICE_ACCEPT_STOP : 0;
    status.dwWin32ExitCode = error;
    if (state == SERVICE_STOP_PENDING) {
        status.dwWaitHint = 3000;
        status.dwCheckPoint = 1;
    }
    SetServiceStatus(handle, &status);
}

void WINAPI Control(DWORD code) {
    if (code == SERVICE_CONTROL_STOP) {
        Report(SERVICE_STOP_PENDING);
        SetEvent(stopEvent);
    }
}

void WINAPI ServiceMain(DWORD, LPWSTR*) {
    handle = RegisterServiceCtrlHandlerW(serviceName, Control);
    if (!handle) return;
    stopEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!stopEvent) { Report(SERVICE_STOPPED, GetLastError()); return; }
    wchar_t file[32768]{};
    GetModuleFileNameW(nullptr, file, 32768);
    logFile = std::filesystem::path(file).parent_path() / "ServiceFile.log";
    Report(SERVICE_RUNNING);
    RunCounter([] { return WaitForSingleObject(stopEvent, 3000) == WAIT_TIMEOUT; }, 0);
    CloseHandle(stopEvent);
    Report(SERVICE_STOPPED);
}
#endif

int main(int argc, char** argv) {
#ifdef _WIN32
    if (argc == 1) {
        SERVICE_TABLE_ENTRYW table[] = {{serviceName, ServiceMain}, {nullptr, nullptr}};
        if (StartServiceCtrlDispatcherW(table)) return 0;
        if (GetLastError() != ERROR_FAILED_SERVICE_CONTROLLER_CONNECT) return 1;
    }
#endif
    const bool test = argc > 1 && std::string(argv[1]) == "--test";
    RunCounter([test] {
        for (int i = 0; i < 30; ++i) {
#ifdef _WIN32
            if (!test && _kbhit() && _getch() == 27) return false;
#endif
            std::this_thread::sleep_for(std::chrono::milliseconds(100));
        }
        return true;
    }, test ? 2 : 0);
}
