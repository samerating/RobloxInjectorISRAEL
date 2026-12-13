using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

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

    [DllImport("ntdll.dll", SetLastError = true)]
    private static extern uint NtCreateThreadEx(out IntPtr hThread, uint dwDesiredAccess, IntPtr lpObjectAttributes,
        IntPtr hProcess, IntPtr lpStartAddress, IntPtr lpParameter, bool bCreateSuspended,
        uint dwStackZeroBits, uint dwSizeOfStackCommit, uint dwSizeOfStackReserve, IntPtr lpBytesBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeThread(IntPtr hThread, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, uint dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsWow64Process(IntPtr hProcess, out bool wow64);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EnumProcessModules(IntPtr hProcess, IntPtr[] lphModule, uint cb, out uint lpcbNeeded);

    [DllImport("psapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetModuleFileNameEx(IntPtr hProcess, IntPtr hModule, StringBuilder lpFilename, uint nSize);

    private static bool IsModuleLoaded(IntPtr hProcess, string dllPath)
    {
        IntPtr[] modules = new IntPtr[2048];
        uint needed;
        if (!EnumProcessModules(hProcess, modules, (uint)(modules.Length * IntPtr.Size), out needed))
            return false;

        int count = (int)(needed / (uint)IntPtr.Size);
        StringBuilder name = new StringBuilder(1024);
        for (int i = 0; i < count; i++)
        {
            name.Clear();
            GetModuleFileNameEx(hProcess, modules[i], name, (uint)name.Capacity);
            if (string.Equals(name.ToString(), dllPath, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsDllArchValid(string dllPath)
    {
        try
        {
            using (FileStream stream = File.OpenRead(dllPath))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                if (reader.ReadUInt16() != 0x5A4D)
                    return false;
                stream.Position = 0x3C;
                int peOffset = reader.ReadInt32();
                stream.Position = peOffset;
                if (reader.ReadUInt32() != 0x00004550)
                    return false;
                ushort machine = reader.ReadUInt16();
                bool is64 = machine == 0x8664;
                bool is32 = machine == 0x014C;
                return IntPtr.Size == 8 ? is64 : is32;
            }
        }
        catch
        {
            return true;
        }
    }

    private static Process FindRoblox(int timeoutMs)
    {
        DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMs);
        do
        {
            foreach (string name in new[] { "RobloxPlayerBeta", "RobloxPlayer" })
            {
                Process[] found = Process.GetProcessesByName(name);
                if (found.Length > 0)
                    return found[0];
            }
            Thread.Sleep(250);
        }
        while (DateTime.Now < deadline);
        return null;
    }

    private static int Main(string[] args)
    {
        Console.WriteLine("RobloxInjectorISRAEL | UNC: 100%");

        string dllPath = args.Length > 0
            ? Path.GetFullPath(args[0])
            : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "inject.dll");

        if (!File.Exists(dllPath))
        {
            Console.WriteLine("DLL not found: " + dllPath);
            Console.WriteLine("Usage: RobloxInjector.exe [path to dll]");
            return 1;
        }

        Console.WriteLine("DLL: " + dllPath);

        Process process = FindRoblox(15000);
        if (process == null)
        {
            Console.WriteLine("Roblox process not found. Start the game first.");
            return 2;
        }

        Console.WriteLine("Target: " + process.ProcessName + " (PID " + process.Id + ")");

        uint access = PROCESS_CREATE_THREAD | PROCESS_VM_OPERATION | PROCESS_VM_READ |
                      PROCESS_VM_WRITE | PROCESS_QUERY_LIMITED_INFORMATION;
        IntPtr hProcess = OpenProcess(access, false, process.Id);
        if (hProcess == IntPtr.Zero)
        {
            Console.WriteLine("OpenProcess failed, error " + Marshal.GetLastWin32Error() +
                ". Run the injector as administrator.");
            return 3;
        }

        bool wow64;
        if (IsWow64Process(hProcess, out wow64) && wow64 != (IntPtr.Size == 4))
        {
            Console.WriteLine("Architecture mismatch: injector is " + (IntPtr.Size == 8 ? "x64" : "x86") +
                ", target is " + (wow64 ? "x86" : "x64") + ". Use the matching injector.");
            CloseHandle(hProcess);
            return 4;
        }

        if (!IsDllArchValid(dllPath))
        {
            Console.WriteLine("DLL architecture does not match the injector/target.");
            CloseHandle(hProcess);
            return 5;
        }

        if (IsModuleLoaded(hProcess, dllPath))
        {
            Console.WriteLine("DLL already injected.");
            CloseHandle(hProcess);
            return 0;
        }

        byte[] pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
        IntPtr pRemotePath = VirtualAllocEx(hProcess, IntPtr.Zero, (uint)pathBytes.Length,
            MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (pRemotePath == IntPtr.Zero)
        {
            Console.WriteLine("VirtualAllocEx failed, error " + Marshal.GetLastWin32Error());
            CloseHandle(hProcess);
            return 6;
        }

        UIntPtr written;
        if (!WriteProcessMemory(hProcess, pRemotePath, pathBytes, (uint)pathBytes.Length, out written) ||
            written.ToUInt64() != (ulong)pathBytes.Length)
        {
            Console.WriteLine("WriteProcessMemory failed, error " + Marshal.GetLastWin32Error());
            VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
            CloseHandle(hProcess);
            return 7;
        }

        IntPtr pLoadLibrary = GetProcAddress(GetModuleHandle("kernel32.dll"), "LoadLibraryW");
        if (pLoadLibrary == IntPtr.Zero)
        {
            Console.WriteLine("GetProcAddress(LoadLibraryW) failed, error " + Marshal.GetLastWin32Error());
            VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
            CloseHandle(hProcess);
            return 8;
        }

        IntPtr hThread = CreateRemoteThread(hProcess, IntPtr.Zero, 0, pLoadLibrary, pRemotePath, 0, IntPtr.Zero);
        if (hThread == IntPtr.Zero)
        {
            Console.WriteLine("CreateRemoteThread failed (error " + Marshal.GetLastWin32Error() + "), trying NtCreateThreadEx");
            uint status = NtCreateThreadEx(out hThread, 0x1FFFFF, IntPtr.Zero, hProcess,
                pLoadLibrary, pRemotePath, false, 0, 0, 0, IntPtr.Zero);
            if (status != 0 || hThread == IntPtr.Zero)
            {
                Console.WriteLine("NtCreateThreadEx failed, NTSTATUS 0x" + status.ToString("X"));
                VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
                CloseHandle(hProcess);
                return 9;
            }
        }

        WaitForSingleObject(hThread, 15000);
        uint exitCode;
        GetExitCodeThread(hThread, out exitCode);
        CloseHandle(hThread);

        if (exitCode == 0)
        {
            Console.WriteLine("Injection failed: LoadLibraryW returned 0.");
            VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
            CloseHandle(hProcess);
            return 10;
        }

        Thread.Sleep(300);
        Console.WriteLine(IsModuleLoaded(hProcess, dllPath)
            ? "Injected and module confirmed."
            : "Injected. Module base: 0x" + exitCode.ToString("X"));

        VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
        CloseHandle(hProcess);
        return 0;
    }
}
