// Starts Claude Desktop for one account and gives each account's windows their
// own taskbar identity and icon, so they group under their own shortcut.
//
//   ClaudeMultilogin.exe open <key>            open an account from accounts.txt
//   ClaudeMultilogin.exe shortcut <key> <lnk>  stamp an account's identity on a shortcut
//   ClaudeMultilogin.exe report <file>         write the identity of every Claude window
//
// accounts.txt has one account per line: key <tab> name <tab> profile folder.
// An empty profile folder means Claude's own default profile.
//
// The first instance stays in the background while Claude runs, because new
// windows need the identity too. It exits by itself once Claude is closed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    const string Family = "Claude_pzs8sxrjxfjjc";
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');

    class Account
    {
        public string Key, Name, Profile;
        public IntPtr Big, Small;
        public string Id { get { return "ClaudeMultilogin." + Key; } }
        public string IconFile { get { return Path.Combine(Dir, Key + ".ico"); } }
    }
    static readonly List<Account> Accounts = new List<Account>();

    static void LoadAccounts()
    {
        foreach (string line in File.ReadAllLines(Path.Combine(Dir, "accounts.txt"), Encoding.UTF8))
        {
            string[] f = line.Split('\t');
            if (f.Length < 2 || f[0].Length == 0) continue;
            string folder = f.Length > 2 ? f[2].Trim() : "";
            Accounts.Add(new Account { Key = f[0], Name = f[1], Profile = folder == "" ? null : Path.Combine(Dir, folder) });
        }
    }

    static Account Find(string key)
    {
        foreach (var a in Accounts) if (a.Key == key) return a;
        throw new Exception("Unknown account: " + key);
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            LoadAccounts();
            string mode = args.Length > 0 ? args[0] : "";
            if (mode == "shortcut" && args.Length == 3) { StampShortcut(args[2], Find(args[1]).Id); return 0; }
            if (mode == "report" && args.Length == 2) { Report(args[1]); return 0; }
            if (mode != "open" || args.Length != 2) return 2;
            Account account = Find(args[1]);
            if (account.Profile == null) Process.Start("explorer.exe", "shell:AppsFolder\\" + Family + "!Claude");
            else StartProfile(account.Profile);
            Watch();
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "Claude Multilogin", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static void StartProfile(string profile)
    {
        // The install path contains the version, so look it up on every start
        var info = new ProcessStartInfo(Path.Combine(PackagePath(), "app\\Claude.exe"), "--user-data-dir=\"" + profile + "\"");
        info.UseShellExecute = false;
        info.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Process.Start(info);
    }

    static string PackagePath()
    {
        uint count = 0, len = 0;
        GetPackagesByPackageFamily(Family, ref count, null, ref len, null);
        if (count == 0) throw new Exception("Claude Desktop is not installed.");
        var names = new IntPtr[count];
        var buffer = new char[len];
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            int rc = GetPackagesByPackageFamily(Family, ref count, names, ref len, buffer);
            if (rc != 0) throw new Exception("Could not find Claude (error " + rc + ").");
            string full = Marshal.PtrToStringUni(names[0]);
            uint n = 1024;
            var path = new StringBuilder((int)n);
            rc = GetPackagePathByFullName(full, ref n, path);
            if (rc != 0) throw new Exception("Could not find the Claude folder (error " + rc + ").");
            return path.ToString();
        }
        finally { pin.Free(); }
    }

    static void Watch()
    {
        bool first;
        using (var mutex = new Mutex(true, "Local\\ClaudeMultilogin.Starter", out first))
        {
            if (!first) return;
            foreach (var a in Accounts)
            {
                a.Big = LoadImage(IntPtr.Zero, a.IconFile, 1, 32, 32, 0x10);
                a.Small = LoadImage(IntPtr.Zero, a.IconFile, 1, 16, 16, 0x10);
            }
            var owners = new Dictionary<uint, Account>();
            var done = new HashSet<IntPtr>();
            DateTime lastSeen = DateTime.UtcNow;
            while (DateTime.UtcNow - lastSeen < TimeSpan.FromSeconds(30))
            {
                FindOwners(owners);
                if (owners.Count > 0) lastSeen = DateTime.UtcNow;
                done.RemoveWhere(h => !IsWindow(h));
                foreach (var w in Windows(owners))
                    if (!done.Contains(w.Key) && Tag(w.Key, w.Value)) done.Add(w.Key);
                Thread.Sleep(700);
            }
            GC.KeepAlive(mutex);
        }
    }

    // Maps each Claude main process to its account. Command lines are read once per process.
    static readonly HashSet<uint> Ignored = new HashSet<uint>();
    static void FindOwners(Dictionary<uint, Account> owners)
    {
        var alive = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName("claude")) { alive.Add((uint)p.Id); p.Dispose(); }
        foreach (var id in new List<uint>(owners.Keys)) if (!alive.Contains(id)) owners.Remove(id);
        Ignored.IntersectWith(alive);
        foreach (var id in alive)
        {
            if (owners.ContainsKey(id) || Ignored.Contains(id)) continue;
            Account a = Classify(id);
            if (a == null) Ignored.Add(id); else owners[id] = a;
        }
    }

    static Account Classify(uint pid)
    {
        using (var s = new ManagementObjectSearcher("SELECT ExecutablePath, CommandLine FROM Win32_Process WHERE ProcessId=" + pid))
            foreach (ManagementObject o in s.Get())
            {
                string exe = (o["ExecutablePath"] as string) ?? "", cmd = (o["CommandLine"] as string) ?? "";
                if (exe.IndexOf("\\WindowsApps\\Claude_", StringComparison.OrdinalIgnoreCase) < 0 || cmd.Contains("--type=")) return null;
                // The closing quote keeps "work" from matching "work2"
                foreach (var a in Accounts)
                    if (a.Profile == null ? !cmd.Contains("--user-data-dir") : cmd.IndexOf(a.Profile + "\"", StringComparison.OrdinalIgnoreCase) >= 0) return a;
                return null;
            }
        return null;
    }

    static List<KeyValuePair<IntPtr, Account>> Windows(Dictionary<uint, Account> owners)
    {
        var found = new List<KeyValuePair<IntPtr, Account>>();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint pid; Account a;
            GetWindowThreadProcessId(h, out pid);
            if (owners.TryGetValue(pid, out a) && IsWindowVisible(h)) found.Add(new KeyValuePair<IntPtr, Account>(h, a));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static bool Tag(IntPtr h, Account a)
    {
        IPropertyStore store;
        Guid iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(h, ref iid, out store) != 0) return false;
        try
        {
            // The relaunch values make "pin to taskbar" on the open window correct as well
            Set(store, 2, "\"" + Path.Combine(Dir, "ClaudeMultilogin.exe") + "\" open " + a.Key);
            Set(store, 4, "Claude " + a.Name);
            Set(store, 3, a.IconFile + ",0");
            Set(store, 5, a.Id);
        }
        finally { Marshal.ReleaseComObject(store); }
        IntPtr r;
        if (a.Small != IntPtr.Zero) SendMessageTimeout(h, 0x80, IntPtr.Zero, a.Small, 2, 1000, out r);
        if (a.Big != IntPtr.Zero) SendMessageTimeout(h, 0x80, (IntPtr)1, a.Big, 2, 1000, out r);
        return true;
    }

    static void StampShortcut(string lnk, string id)
    {
        IPropertyStore store;
        Guid iid = typeof(IPropertyStore).GUID;
        int hr = SHGetPropertyStoreFromParsingName(lnk, IntPtr.Zero, 2, ref iid, out store);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
        try { Set(store, 5, id); Marshal.ThrowExceptionForHR(store.Commit()); }
        finally { Marshal.ReleaseComObject(store); }
    }

    static void Report(string file)
    {
        var owners = new Dictionary<uint, Account>();
        FindOwners(owners);
        var sb = new StringBuilder();
        foreach (var w in Windows(owners))
        {
            IPropertyStore store; Guid iid = typeof(IPropertyStore).GUID; string id = "?";
            if (SHGetPropertyStoreForWindow(w.Key, ref iid, out store) == 0) { id = Get(store, 5); Marshal.ReleaseComObject(store); }
            var t = new StringBuilder(200); GetWindowText(w.Key, t, 200);
            IntPtr icon; SendMessageTimeout(w.Key, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 1000, out icon);
            sb.AppendLine(w.Value.Name + " | id=" + id + " | icon=" + icon + " | " + t);
        }
        File.WriteAllText(file, sb.ToString());
    }

    static void Set(IPropertyStore store, uint pid, string value)
    {
        var key = new PropertyKey { Fmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = pid };
        var v = new PropVariant { Type = 31, Ptr = Marshal.StringToCoTaskMemUni(value) };
        try { Marshal.ThrowExceptionForHR(store.SetValue(ref key, ref v)); }
        finally { PropVariantClear(ref v); }
    }

    static string Get(IPropertyStore store, uint pid)
    {
        var key = new PropertyKey { Fmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = pid };
        PropVariant v;
        store.GetValue(ref key, out v);
        string s = v.Type == 31 ? Marshal.PtrToStringUni(v.Ptr) : "(none)";
        PropVariantClear(ref v);
        return s;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct PropertyKey { public Guid Fmt; public uint Pid; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort Type, R1, R2, R3; public IntPtr Ptr, Ptr2; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant v);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant v);
        [PreserveSig] int Commit();
    }

    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr inst, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore store);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bc, int flags, ref Guid iid, out IPropertyStore store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagesByPackageFamily(string family, ref uint count, [Out] IntPtr[] names, ref uint len, [Out] char[] buffer);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagePathByFullName(string full, ref uint len, StringBuilder path);
}
