using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct THREADENTRY32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ThreadID;
        public uint th32OwnerProcessID;
        public int tpBasePri;
        public int tpDeltaPri;
        public uint dwFlags;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool Thread32First(IntPtr hSnapshot, ref THREADENTRY32 lpte);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool Thread32Next(IntPtr hSnapshot, ref THREADENTRY32 lpte);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenThread(uint dwDesiredAccess, bool bInheritHandle, uint dwThreadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SuspendThread(IntPtr hThread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr hThread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint QueueUserAPC(IntPtr pfnAPC, IntPtr hThread, IntPtr dwData);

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

    private static void Log(string message)
    {
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "injector.log");
            File.AppendAllText(path, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + Environment.NewLine);
        }
        catch { }
    }

    private static bool InjectViaAPC(int processId, IntPtr pLoadLibrary, IntPtr pRemotePath)
    {
        const uint TH32CS_SNAPTHREAD = 0x00000004;
        IntPtr snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
        if (snapshot == IntPtr.Zero)
        {
            Log("APC: snapshot failed " + Marshal.GetLastWin32Error());
            return false;
        }

        THREADENTRY32 entry = new THREADENTRY32();
        entry.dwSize = (uint)Marshal.SizeOf(typeof(THREADENTRY32));
        bool queued = false;

        if (Thread32First(snapshot, ref entry))
        {
            do
            {
                if (entry.th32OwnerProcessID != processId)
                    continue;

                IntPtr hThread = OpenThread(0x0010 | 0x0002 | 0x0040, false, entry.th32ThreadID);
                if (hThread == IntPtr.Zero)
                    continue;

                SuspendThread(hThread);
                uint result = QueueUserAPC(pLoadLibrary, hThread, pRemotePath);
                ResumeThread(hThread);
                CloseHandle(hThread);
                if (result != 0)
                    queued = true;
            }
            while (Thread32Next(snapshot, ref entry));
        }

        CloseHandle(snapshot);
        Log("APC queued=" + queued);
        return queued;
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

        Log("Injecting " + dllPath + " into PID " + process.Id);

        IntPtr hThread = CreateRemoteThread(hProcess, IntPtr.Zero, 0, pLoadLibrary, pRemotePath, 0, IntPtr.Zero);
        bool viaAPC = false;
        if (hThread == IntPtr.Zero)
        {
            Log("CreateRemoteThread failed " + Marshal.GetLastWin32Error());
            uint status = NtCreateThreadEx(out hThread, 0x1FFFFF, IntPtr.Zero, hProcess,
                pLoadLibrary, pRemotePath, false, 0, 0, 0, IntPtr.Zero);
            if (status != 0 || hThread == IntPtr.Zero)
            {
                Log("NtCreateThreadEx failed 0x" + status.ToString("X"));
                if (!InjectViaAPC(process.Id, pLoadLibrary, pRemotePath))
                {
                    VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
                    CloseHandle(hProcess);
                    return "All injection methods failed. See injector.log";
                }
                viaAPC = true;
            }
        }

        string result;
        if (viaAPC)
        {
            Thread.Sleep(2500);
            result = IsModuleLoaded(hProcess, dllPath)
                ? "Injected via APC. Module confirmed."
                : "APC queued, module not confirmed yet. See injector.log";
        }
        else
        {
            WaitForSingleObject(hThread, 15000);
            uint exitCode;
            GetExitCodeThread(hThread, out exitCode);
            CloseHandle(hThread);
            if (exitCode == 0)
                result = "Injection failed: LoadLibraryW returned 0. See injector.log";
            else
            {
                Thread.Sleep(300);
                result = IsModuleLoaded(hProcess, dllPath)
                    ? "Injected. Module confirmed."
                    : "Injected. Module base: 0x" + exitCode.ToString("X");
            }
        }
        Log(result);

        VirtualFreeEx(hProcess, pRemotePath, 0, MEM_RELEASE);
        CloseHandle(hProcess);
        return result;
    }

    public static string ExecuteScript(string script)
    {
        if (string.IsNullOrWhiteSpace(script))
            return "Script is empty.";

        string temp = Path.GetTempPath();
        string scriptPath = Path.Combine(temp, "israelpasta_script.lua");
        string payloadPath = Path.Combine(temp, "israelpasta_payload_" + DateTime.UtcNow.Ticks + ".dll");

        try
        {
            File.WriteAllText(scriptPath, script, Encoding.UTF8);

            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.dll"))
            {
                if (stream == null)
                    return "Embedded payload is missing.";
                using (FileStream output = File.Create(payloadPath))
                    stream.CopyTo(output);
            }

            string result = Inject(payloadPath);
            if (result.StartsWith("Injected", StringComparison.OrdinalIgnoreCase))
                result += " Script written to " + scriptPath;
            return result;
        }
        catch (Exception ex)
        {
            return "Script execution failed: " + ex.Message;
        }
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
    private static readonly Color Bg = Color.FromArgb(18, 22, 31);
    private static readonly Color Surface = Color.FromArgb(27, 33, 46);
    private static readonly Color SurfaceAlt = Color.FromArgb(34, 42, 58);
    private static readonly Color Accent = Color.FromArgb(36, 84, 185);
    private static readonly Color AccentLight = Color.FromArgb(62, 124, 235);
    private static readonly Color TextMain = Color.FromArgb(236, 239, 245);
    private static readonly Color TextMuted = Color.FromArgb(142, 152, 172);

    private readonly TextBox m_DllBox = new TextBox();
    private readonly TextBox m_ScriptBox = new TextBox();
    private readonly Label m_Status = new Label();
    private readonly Label m_ScriptStatus = new Label();
    private readonly Label m_Process = new Label();
    private readonly Button m_InjectorTab = new Button();
    private readonly Button m_ScriptsTab = new Button();
    private readonly Panel m_InjectorPage = new Panel();
    private readonly Panel m_ScriptsPage = new Panel();

    public InjectorForm(string initialPath)
    {
        Text = "RobloxInjectorISRAEL";
        ClientSize = new Size(720, 560);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = Bg;
        Font = new Font("Segoe UI", 9F);

        using (Stream iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RobloxInjector.ico"))
        {
            if (iconStream != null)
                Icon = new System.Drawing.Icon(iconStream);
        }

        TableLayoutPanel root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Bg,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        Panel header = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(0) };
        Label title = new Label
        {
            Text = "RobloxInjectorISRAEL",
            Location = new Point(24, 14),
            Size = new Size(420, 28),
            Font = new Font("Segoe UI", 15F, FontStyle.Bold),
            ForeColor = TextMain,
            BackColor = Color.Transparent
        };
        Label subtitle = new Label
        {
            Text = "DLL injector + script search",
            Location = new Point(25, 42),
            Size = new Size(420, 18),
            ForeColor = TextMuted,
            BackColor = Color.Transparent
        };
        Label unc = new Label
        {
            Text = "UNC: 100%",
            Location = new Point(556, 21),
            Size = new Size(140, 28),
            BackColor = Accent,
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };
        header.Controls.AddRange(new Control[] { title, subtitle, unc });

        Panel nav = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
        StyleTab(m_InjectorTab, "Injector", new Point(24, 7));
        StyleTab(m_ScriptsTab, "Scripts", new Point(214, 7));
        m_InjectorTab.Click += (s, e) => SwitchPage(true);
        m_ScriptsTab.Click += (s, e) => SwitchPage(false);
        nav.Controls.AddRange(new Control[] { m_InjectorTab, m_ScriptsTab });

        Panel host = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(0) };
        host.Controls.AddRange(new Control[] { m_InjectorPage, m_ScriptsPage });
        BuildInjectorPage(initialPath);
        BuildScriptsPage();

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(nav, 0, 1);
        root.Controls.Add(host, 0, 2);
        Controls.Add(root);
        SwitchPage(true);
    }

    private void BuildInjectorPage(string initialPath)
    {
        m_InjectorPage.Dock = DockStyle.Fill;
        m_InjectorPage.BackColor = Bg;

        Label pathLabel = MakeLabel("DLL path", 24, 20);
        StyleTextBox(m_DllBox, 24, 44, 520, 32);
        if (!string.IsNullOrEmpty(initialPath))
            m_DllBox.Text = Path.GetFullPath(initialPath);

        Button browse = MakeButton("Browse", 556, 44, 140, 32, SurfaceAlt, TextMain);
        browse.Click += (s, e) =>
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "DLL files (*.dll)|*.dll|All files (*.*)|*.*" };
            if (dialog.ShowDialog() == DialogResult.OK)
                m_DllBox.Text = dialog.FileName;
        };

        Button inject = MakeButton("INJECT", 24, 96, 672, 46, Accent, Color.White);
        inject.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        inject.Click += (s, e) =>
        {
            m_Status.Text = "Working...";
            m_Status.ForeColor = Color.FromArgb(230, 190, 90);
            Application.DoEvents();
            string result = RobloxInjector.Inject(m_DllBox.Text);
            m_Status.Text = result;
            m_Status.ForeColor = result.StartsWith("Injected", StringComparison.OrdinalIgnoreCase)
                ? Color.FromArgb(90, 210, 130) : Color.FromArgb(235, 105, 105);
        };

        m_Status.Location = new Point(24, 164);
        m_Status.Size = new Size(672, 70);
        m_Status.ForeColor = TextMain;
        m_Status.Font = new Font("Segoe UI", 10F);
        m_Status.Text = "Ready. Choose a DLL and press Inject.";

        m_Process.Location = new Point(24, 244);
        m_Process.Size = new Size(672, 22);
        m_Process.ForeColor = TextMuted;
        m_Process.Text = "Target: RobloxPlayerBeta / RobloxPlayer (auto)";

        m_InjectorPage.Controls.AddRange(new Control[]
        {
            pathLabel, m_DllBox, browse, inject, m_Status, m_Process
        });
    }

    private void BuildScriptsPage()
    {
        m_ScriptsPage.Dock = DockStyle.Fill;
        m_ScriptsPage.BackColor = Bg;

        Label queryLabel = MakeLabel("Search query", 24, 20);
        TextBox queryBox = new TextBox();
        StyleTextBox(queryBox, 24, 44, 520, 32);
        queryBox.Text = "Roblox";

        Button rscript = MakeButton("Rscript", 24, 100, 212, 40, Accent, Color.White);
        rscript.Click += (s, e) => OpenSite("https://rscripts.net/?search=" + Uri.EscapeDataString(queryBox.Text));

        Button cheater = MakeButton("cheater.fun", 248, 100, 212, 40, Color.FromArgb(150, 70, 180), Color.White);
        cheater.Click += (s, e) => OpenSite("https://cheater.fun/?s=" + Uri.EscapeDataString(queryBox.Text));

        Button scriptblox = MakeButton("Scriptblox", 472, 100, 224, 40, Color.FromArgb(30, 140, 120), Color.White);
        scriptblox.Click += (s, e) => OpenSite("https://scriptblox.com/?query=" + Uri.EscapeDataString(queryBox.Text));

        Button all = MakeButton("Open all in browser", 24, 158, 672, 40, SurfaceAlt, TextMain);
        all.Click += (s, e) =>
        {
            OpenSite("https://rscripts.net/?search=" + Uri.EscapeDataString(queryBox.Text));
            OpenSite("https://cheater.fun/?s=" + Uri.EscapeDataString(queryBox.Text));
            OpenSite("https://scriptblox.com/?query=" + Uri.EscapeDataString(queryBox.Text));
        };

        Label hint = MakeLabel("Opens script search pages for your query in the default browser.", 24, 214);
        hint.ForeColor = TextMuted;

        Label scriptLabel = MakeLabel("Lua script (embedded payload)", 24, 250);
        StyleTextBox(m_ScriptBox, 24, 272, 672, 104);
        m_ScriptBox.Multiline = true;
        m_ScriptBox.AcceptsReturn = true;
        m_ScriptBox.ScrollBars = ScrollBars.Vertical;
        m_ScriptBox.Text = "-- paste your script here";

        Button execute = MakeButton("EXECUTE SCRIPT", 24, 386, 672, 40, Accent, Color.White);
        execute.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        execute.Click += (s, e) =>
        {
            m_ScriptStatus.Text = "Running...";
            m_ScriptStatus.ForeColor = Color.FromArgb(230, 190, 90);
            Application.DoEvents();
            string result = RobloxInjector.ExecuteScript(m_ScriptBox.Text);
            m_ScriptStatus.Text = result;
            m_ScriptStatus.ForeColor = result.StartsWith("Injected", StringComparison.OrdinalIgnoreCase)
                ? Color.FromArgb(90, 210, 130) : Color.FromArgb(235, 105, 105);
        };

        m_ScriptStatus.Location = new Point(24, 436);
        m_ScriptStatus.Size = new Size(672, 60);
        m_ScriptStatus.ForeColor = TextMain;
        m_ScriptStatus.Font = new Font("Segoe UI", 10F);
        m_ScriptStatus.Text = "Payload is built into the exe. No external DLL needed.";

        m_ScriptsPage.Controls.AddRange(new Control[]
        {
            queryLabel, queryBox, rscript, cheater, scriptblox, all, hint,
            scriptLabel, m_ScriptBox, execute, m_ScriptStatus
        });
    }

    private void SwitchPage(bool injector)
    {
        m_InjectorPage.Visible = injector;
        m_ScriptsPage.Visible = !injector;
        m_InjectorTab.BackColor = injector ? Accent : SurfaceAlt;
        m_ScriptsTab.BackColor = injector ? SurfaceAlt : Accent;
        m_InjectorTab.ForeColor = Color.White;
        m_ScriptsTab.ForeColor = Color.White;
    }

    private static Label MakeLabel(string text, int x, int y)
    {
        return new Label
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(600, 20),
            ForeColor = TextMain,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };
    }

    private static void StyleTextBox(TextBox box, int x, int y, int w, int h)
    {
        box.Location = new Point(x, y);
        box.Size = new Size(w, h);
        box.BackColor = SurfaceAlt;
        box.ForeColor = TextMain;
        box.BorderStyle = BorderStyle.FixedSingle;
        box.Font = new Font("Segoe UI", 10F);
    }

    private static Button MakeButton(string text, int x, int y, int w, int h, Color back, Color fore)
    {
        Button button = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, h),
            BackColor = back,
            ForeColor = fore,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.MouseEnter += (s, e) => button.BackColor = ControlPaint.Light(back, 0.25f);
        button.MouseLeave += (s, e) => button.BackColor = back;
        return button;
    }

    private static void StyleTab(Button button, string text, Point location)
    {
        button.Text = text;
        button.Location = location;
        button.Size = new Size(180, 32);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.ForeColor = Color.White;
        button.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
    }

    private static void OpenSite(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
