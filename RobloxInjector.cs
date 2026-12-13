using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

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

    public static string Inject(string dllPath)
    {
        if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath))
            return "DLL not found: " + dllPath;

        dllPath = Path.GetFullPath(dllPath);

        Process process = FindRoblox(8000);
        if (process == null)
            return "Roblox process not found. Start the game first.";

        uint access = PROCESS_CREATE_THREAD | PROCESS_VM_OPERATION | PROCESS_VM_READ |
                      PROCESS_VM_WRITE | PROCESS_QUERY_LIMITED_INFORMATION;
        IntPtr hProcess = OpenProcess(access, false, process.Id);
        if (hProcess == IntPtr.Zero)
            return "OpenProcess failed, error " + Marshal.GetLastWin32Error() + ". Run as administrator.";

        bool wow64;
        if (IsWow64Process(hProcess, out wow64) && wow64 != (IntPtr.Size == 4))
        {
            CloseHandle(hProcess);
            return "Architecture mismatch. Use the matching injector.";
        }

        if (!IsDllArchValid(dllPath))
        {
            CloseHandle(hProcess);
            return "DLL architecture does not match the injector.";
        }

        if (IsModuleLoaded(hProcess, dllPath))
        {
            CloseHandle(hProcess);
            return "DLL already injected.";
        }

        byte[] pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
        IntPtr pRemotePath = VirtualAllocEx(hProcess, IntPtr.Zero, (uint)pathBytes.Length,
            MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (pRemotePath == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            CloseHandle(hProcess);
            return "VirtualAllocEx failed, error " + err;
        }

        UIntPtr written;
        if (!WriteProcessMemory(hProcess, pRemotePath, pathBytes, (uint)pathBytes.Length, out written) ||
            written.ToUInt64() != (ulong)pathBytes.Length)
        {
            int err = Marshal.GetLastWin32Error();
            VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
            CloseHandle(hProcess);
            return "WriteProcessMemory failed, error " + err;
        }

        IntPtr pLoadLibrary = GetProcAddress(GetModuleHandle("kernel32.dll"), "LoadLibraryW");
        if (pLoadLibrary == IntPtr.Zero)
        {
            VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
            CloseHandle(hProcess);
            return "GetProcAddress(LoadLibraryW) failed.";
        }

        IntPtr hThread = CreateRemoteThread(hProcess, IntPtr.Zero, 0, pLoadLibrary, pRemotePath, 0, IntPtr.Zero);
        if (hThread == IntPtr.Zero)
        {
            uint status = NtCreateThreadEx(out hThread, 0x1FFFFF, IntPtr.Zero, hProcess,
                pLoadLibrary, pRemotePath, false, 0, 0, 0, IntPtr.Zero);
            if (status != 0 || hThread == IntPtr.Zero)
            {
                VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
                CloseHandle(hProcess);
                return "CreateRemoteThread/NtCreateThreadEx failed, NTSTATUS 0x" + status.ToString("X");
            }
        }

        WaitForSingleObject(hThread, 15000);
        uint exitCode;
        GetExitCodeThread(hThread, out exitCode);
        CloseHandle(hThread);

        string result;
        if (exitCode == 0)
            result = "Injection failed: LoadLibraryW returned 0.";
        else
        {
            Thread.Sleep(300);
            result = IsModuleLoaded(hProcess, dllPath)
                ? "Injected. Module confirmed."
                : "Injected. Module base: 0x" + exitCode.ToString("X");
        }

        VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
        CloseHandle(hProcess);
        return result;
    }

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new InjectorForm(args.Length > 0 ? args[0] : null));
    }
}

internal class InjectorForm : Form
{
    private readonly TextBox m_DllBox = new TextBox();
    private readonly Label m_Status = new Label();

    public InjectorForm(string initialPath)
    {
        Text = "RobloxInjectorISRAEL | UNC: 100%";
        Size = new Size(560, 360);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;

        TabControl tabs = new TabControl { Dock = DockStyle.Fill };

        TabPage injector = new TabPage("Injector");
        Label dllLabel = new Label { Text = "DLL path:", Location = new Point(16, 20), Size = new Size(100, 20) };
        m_DllBox.Location = new Point(16, 44);
        m_DllBox.Size = new Size(390, 23);
        if (!string.IsNullOrEmpty(initialPath))
            m_DllBox.Text = Path.GetFullPath(initialPath);

        Button browse = new Button { Text = "Browse", Location = new Point(416, 42), Size = new Size(110, 26) };
        browse.Click += (s, e) =>
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "DLL files (*.dll)|*.dll|All files (*.*)|*.*" };
            if (dialog.ShowDialog() == DialogResult.OK)
                m_DllBox.Text = dialog.FileName;
        };

        Button inject = new Button { Text = "Inject", Location = new Point(16, 84), Size = new Size(510, 32) };
        inject.Click += (s, e) =>
        {
            m_Status.Text = "Working...";
            m_Status.ForeColor = Color.DarkGoldenrod;
            Application.DoEvents();
            string result = RobloxInjector.Inject(m_DllBox.Text);
            m_Status.Text = result;
            m_Status.ForeColor = result.StartsWith("Injected", StringComparison.OrdinalIgnoreCase)
                ? Color.Green : Color.DarkRed;
        };

        m_Status.Location = new Point(16, 130);
        m_Status.Size = new Size(510, 60);
        m_Status.Text = "Ready. UNC: 100%";

        injector.Controls.AddRange(new Control[] { dllLabel, m_DllBox, browse, inject, m_Status });

        TabPage scripts = new TabPage("Scripts");
        Label queryLabel = new Label { Text = "Search query:", Location = new Point(16, 20), Size = new Size(120, 20) };
        TextBox queryBox = new TextBox { Location = new Point(16, 44), Size = new Size(390, 23) };
        queryBox.Text = "Roblox";

        Button rscript = new Button { Text = "Rscript", Location = new Point(16, 90), Size = new Size(160, 30) };
        rscript.Click += (s, e) => OpenSite("https://rscript.dev/?search=" + Uri.EscapeDataString(queryBox.Text));

        Button cheater = new Button { Text = "cheater.fun", Location = new Point(190, 90), Size = new Size(160, 30) };
        cheater.Click += (s, e) => OpenSite("https://cheater.fun/?s=" + Uri.EscapeDataString(queryBox.Text));

        Button scriptblox = new Button { Text = "Scriptblox", Location = new Point(364, 90), Size = new Size(160, 30) };
        scriptblox.Click += (s, e) => OpenSite("https://scriptblox.com/?query=" + Uri.EscapeDataString(queryBox.Text));

        Button all = new Button { Text = "Open all", Location = new Point(16, 140), Size = new Size(508, 32) };
        all.Click += (s, e) =>
        {
            OpenSite("https://rscript.dev/?search=" + Uri.EscapeDataString(queryBox.Text));
            OpenSite("https://cheater.fun/?s=" + Uri.EscapeDataString(queryBox.Text));
            OpenSite("https://scriptblox.com/?query=" + Uri.EscapeDataString(queryBox.Text));
        };

        Label hint = new Label
        {
            Text = "Opens the script search pages in your browser.",
            Location = new Point(16, 190),
            Size = new Size(508, 40),
            ForeColor = Color.Gray
        };

        scripts.Controls.AddRange(new Control[] { queryLabel, queryBox, rscript, cheater, scriptblox, all, hint });

        tabs.TabPages.Add(injector);
        tabs.TabPages.Add(scripts);
        Controls.Add(tabs);
    }

    private static void OpenSite(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
