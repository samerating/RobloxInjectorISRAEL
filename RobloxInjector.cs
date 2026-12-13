using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class RobloxInjector
{
    private const uint PROCESS_CREATE_THREAD = 0x0002;
    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_VM_WRITE = 0x0020;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RESERVE = 0x2000;
    private const uint PAGE_READWRITE = 0x04;
    private const uint MEM_RELEASE = 0x8000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, uint dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, uint nSize, out UIntPtr lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttributes, uint dwStackSize, IntPtr lpStartAddress, IntPtr lpParameter, uint dwCreationFlags, IntPtr lpThreadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeThread(IntPtr hThread, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, uint dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private static int Main(string[] args)
    {
        string dllPath = args.Length > 0
            ? Path.GetFullPath(args[0])
            : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "inject.dll");

        if (!File.Exists(dllPath))
        {
            Console.WriteLine("DLL not found: " + dllPath);
            Console.WriteLine("Usage: RobloxInjector.exe [path to dll]");
            return 1;
        }

        Process process = null;
        foreach (string name in new[] { "RobloxPlayerBeta", "RobloxPlayer" })
        {
            Process[] found = Process.GetProcessesByName(name);
            if (found.Length > 0)
            {
                process = found[0];
                break;
            }
        }

        if (process == null)
        {
            Console.WriteLine("Roblox process not found. Start the game first.");
            return 2;
        }

        Console.WriteLine("Target: " + process.ProcessName + " (PID " + process.Id + ")");
        Console.WriteLine("DLL: " + dllPath);

        uint access = PROCESS_CREATE_THREAD | PROCESS_VM_OPERATION | PROCESS_VM_READ |
                      PROCESS_VM_WRITE | PROCESS_QUERY_LIMITED_INFORMATION;
        IntPtr hProcess = OpenProcess(access, false, process.Id);
        if (hProcess == IntPtr.Zero)
        {
            Console.WriteLine("OpenProcess failed, error " + Marshal.GetLastWin32Error());
            return 3;
        }

        byte[] pathBytes = Encoding.ASCII.GetBytes(dllPath + "\0");
        IntPtr pRemotePath = VirtualAllocEx(hProcess, IntPtr.Zero, (uint)pathBytes.Length,
            MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (pRemotePath == IntPtr.Zero)
        {
            Console.WriteLine("VirtualAllocEx failed, error " + Marshal.GetLastWin32Error());
            CloseHandle(hProcess);
            return 4;
        }

        UIntPtr written;
        if (!WriteProcessMemory(hProcess, pRemotePath, pathBytes, (uint)pathBytes.Length, out written))
        {
            Console.WriteLine("WriteProcessMemory failed, error " + Marshal.GetLastWin32Error());
            VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
            CloseHandle(hProcess);
            return 5;
        }

        IntPtr pLoadLibrary = GetProcAddress(GetModuleHandle("kernel32.dll"), "LoadLibraryA");
        if (pLoadLibrary == IntPtr.Zero)
        {
            Console.WriteLine("GetProcAddress(LoadLibraryA) failed, error " + Marshal.GetLastWin32Error());
            VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
            CloseHandle(hProcess);
            return 6;
        }

        IntPtr hThread = CreateRemoteThread(hProcess, IntPtr.Zero, 0, pLoadLibrary, pRemotePath, 0, IntPtr.Zero);
        if (hThread == IntPtr.Zero)
        {
            Console.WriteLine("CreateRemoteThread failed, error " + Marshal.GetLastWin32Error());
            VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
            CloseHandle(hProcess);
            return 7;
        }

        WaitForSingleObject(hThread, 10000);
        uint exitCode;
        GetExitCodeThread(hThread, out exitCode);

        if (exitCode == 0)
            Console.WriteLine("Injection failed: LoadLibrary returned 0 (error " + Marshal.GetLastWin32Error() + ")");
        else
            Console.WriteLine("Injected. Module base: 0x" + exitCode.ToString("X"));

        VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
        CloseHandle(hThread);
        CloseHandle(hProcess);
        return exitCode == 0 ? 8 : 0;
    }
}
