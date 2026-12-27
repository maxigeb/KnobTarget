// KnobTarget - choose which app your keyboard's volume knob and mute key control.
// Needs nothing but the .NET Framework 4.8 that ships with Windows 10 and 11.
// Language level: C# 5, so that build.cmd works with the compiler included in Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;


[assembly: AssemblyTitle("KnobTarget")]
[assembly: AssemblyDescription("Choose which app your keyboard's volume knob controls")]
[assembly: AssemblyProduct("KnobTarget")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace KnobTarget
{
    // ---------------------------------------------------------------- Windows audio (Core Audio)

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr guid, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr guid, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr ctx);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr ctx);
        [PreserveSig] int GetGroupingParam(out Guid param);
        [PreserveSig] int SetGroupingParam(ref Guid param, IntPtr ctx);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, IntPtr ctx);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, IntPtr ctx);
        [PreserveSig] int GetMute(out int mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr client);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr client);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float db, IntPtr ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, IntPtr ctx);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute(int mute, IntPtr ctx);
        [PreserveSig] int GetMute(out int mute);
    }

    /// <summary>One row in the window: an app (all of its audio sessions) or the master volume.</summary>
    class Entry
    {
        public const string MasterKey = "*master*";
        public string Key;
        public string Name;
        public Bitmap Icon;
        public bool Present;
        public float Volume = 1f;
        public bool Muted;
        public float Peak;
        public List<object> Sessions = new List<object>();
        public bool IsMaster { get { return Key == MasterKey; } }
    }

    class AudioEngine
    {
        public readonly List<Entry> Entries = new List<Entry>();
        readonly Entry master = new Entry { Key = Entry.MasterKey, Name = L.Master };
        readonly Dictionary<uint, string> pidPaths = new Dictionary<uint, string>();
        IMMDeviceEnumerator enumerator;
        object masterVolume;
        public string LastError;
        int sessionError;

        public AudioEngine() { Entries.Add(master); }

        static void Release(object o)
        {
            try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
            catch { }
        }

        public Entry Find(string key)
        {
            foreach (Entry e in Entries) if (e.Key == key) return e;
            return null;
        }

        /// <summary>Keeps a row for an app that has no audio session right now (e.g. at startup).</summary>
        public Entry AddPlaceholder(string key, string name)
        {
            Entry e = Find(key);
            if (e != null) return e;
            e = new Entry { Key = key, Name = name };
            Entries.Insert(Entries.Count - 1, e);
            return e;
        }

        public void Refresh(string keepKey)
        {
            try
            {
                RefreshCore(keepKey);
                // Only report this if Windows returns no app sessions at all.
                bool anyApp = Entries.Exists(delegate(Entry e) { return e.Present && !e.IsMaster; });
                LastError = sessionError != 0 && !anyApp ? "0x" + sessionError.ToString("X8") : null;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Release(enumerator);
                enumerator = null;
            }
        }

        void RefreshCore(string keepKey)
        {
            sessionError = 0;
            if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();

            var found = new Dictionary<string, List<object>>();
            var order = new List<string>();
            var paths = new Dictionary<string, string>();
            var seenPids = new HashSet<uint>();

            IMMDeviceCollection devices;
            Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(0, 1, out devices));
            try
            {
                int deviceCount;
                devices.GetCount(out deviceCount);
                for (int d = 0; d < deviceCount; d++)
                {
                    IMMDevice device;
                    if (devices.Item(d, out device) != 0) continue;
                    try { CollectSessions(device, found, order, paths, seenPids); }
                    finally { Release(device); }
                }
            }
            finally { Release(devices); }

            // Release the old references only after the new ones exist.
            foreach (Entry e in Entries)
            {
                foreach (object s in e.Sessions) Release(s);
                e.Sessions.Clear();
                e.Present = false;
            }
            foreach (string key in order)
            {
                Entry e = Find(key);
                if (e == null) e = AddPlaceholder(key, key);
                if (e.Icon == null) Describe(e, paths[key]);
                e.Sessions = found[key];
                e.Present = true;
            }
            Entries.RemoveAll(delegate(Entry e) { return !e.Present && !e.IsMaster && e.Key != keepKey; });

            var gone = new List<uint>();
            foreach (uint pid in pidPaths.Keys) if (!seenPids.Contains(pid)) gone.Add(pid);
            foreach (uint pid in gone) pidPaths.Remove(pid);

            RefreshMaster();
            ReadLevels();
        }

        void CollectSessions(IMMDevice device, Dictionary<string, List<object>> found, List<string> order,
                             Dictionary<string, string> paths, HashSet<uint> seenPids)
        {
            Guid iid = typeof(IAudioSessionManager2).GUID;
            object managerObj;
            if (device.Activate(ref iid, 23, IntPtr.Zero, out managerObj) != 0) return;
            IAudioSessionEnumerator sessions = null;
            try
            {
                int hr = ((IAudioSessionManager2)managerObj).GetSessionEnumerator(out sessions);
                if (hr != 0) { sessionError = hr; return; }
                int count;
                sessions.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    object session;
                    if (sessions.GetSession(i, out session) != 0) continue;
                    bool keep = false;
                    try
                    {
                        var control = session as IAudioSessionControl2;
                        int state;
                        uint pid;
                        if (control == null || control.GetState(out state) != 0 || state == 2) continue;
                        if (control.IsSystemSoundsSession() == 0) continue;
                        control.GetProcessId(out pid); // returns an info code for multi-process sessions; pid is still set
                        if (pid == 0 || !(session is ISimpleAudioVolume)) continue;
                        seenPids.Add(pid);
                        string path;
                        if (!pidPaths.TryGetValue(pid, out path))
                        {
                            path = Native.ProcessPath(pid);
                            pidPaths[pid] = path;
                        }
                        if (string.IsNullOrEmpty(path)) continue;
                        string key = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                        if (!found.ContainsKey(key))
                        {
                            found[key] = new List<object>();
                            order.Add(key);
                            paths[key] = path;
                        }
                        found[key].Add(session);
                        keep = true;
                    }
                    finally { if (!keep) Release(session); }
                }
            }
            finally
            {
                Release(sessions);
                Release(managerObj);
            }
        }

        static void Describe(Entry e, string path)
        {
            string name = null;
            try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; }
            catch { }
            if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(path);
            e.Name = name.Trim();
            try
            {
                using (Icon icon = Icon.ExtractAssociatedIcon(path))
                    if (icon != null) e.Icon = icon.ToBitmap();
            }
            catch { }
            if (e.Icon == null) e.Icon = SystemIcons.Application.ToBitmap();
        }

        void RefreshMaster()
        {
            object old = masterVolume;
            masterVolume = null;
            IMMDevice device;
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) == 0 && device != null)
            {
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object obj;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out obj) == 0) masterVolume = obj;
                Release(device);
            }
            Release(old);
            master.Present = masterVolume != null;
        }

        /// <summary>Reads volume, mute state and peak level of the known sessions.</summary>
        public void ReadLevels()
        {
            foreach (Entry e in Entries)
            {
                try
                {
                    if (e.IsMaster)
                    {
                        var v = masterVolume as IAudioEndpointVolume;
                        float level; int mute;
                        if (v == null) continue;
                        if (v.GetMasterVolumeLevelScalar(out level) == 0) e.Volume = level;
                        if (v.GetMute(out mute) == 0) e.Muted = mute != 0;
                        continue;
                    }
                    float max = 0f, peak = 0f;
                    bool allMuted = true, any = false;
                    foreach (object s in e.Sessions)
                    {
                        float level, p; int mute;
                        var v = (ISimpleAudioVolume)s;
                        if (v.GetMasterVolume(out level) != 0 || v.GetMute(out mute) != 0) continue;
                        any = true;
                        max = Math.Max(max, level);
                        if (mute == 0) allMuted = false;
                        var m = s as IAudioMeterInformation;
                        if (m != null && m.GetPeakValue(out p) == 0) peak = Math.Max(peak, p);
                    }
                    if (any) { e.Volume = max; e.Muted = allMuted; }
                    e.Peak = peak;
                }
                catch { }
            }
        }

        public void SetVolume(Entry e, float level)
        {
            if (!e.Present) return;
            level = Math.Max(0f, Math.Min(1f, level));
            try
            {
                if (e.IsMaster) ((IAudioEndpointVolume)masterVolume).SetMasterVolumeLevelScalar(level, IntPtr.Zero);
                else foreach (object s in e.Sessions) ((ISimpleAudioVolume)s).SetMasterVolume(level, IntPtr.Zero);
                e.Volume = level;
            }
            catch { }
        }

        public void SetMute(Entry e, bool mute)
        {
            if (!e.Present) return;
            try
            {
                if (e.IsMaster) ((IAudioEndpointVolume)masterVolume).SetMute(mute ? 1 : 0, IntPtr.Zero);
                else foreach (object s in e.Sessions) ((ISimpleAudioVolume)s).SetMute(mute ? 1 : 0, IntPtr.Zero);
                e.Muted = mute;
            }
            catch { }
        }

        public void Step(Entry e, int percent)
        {
            // Round to whole percent so that odd values do not accumulate.
            int now = (int)Math.Round(e.Volume * 100);
            SetVolume(e, (now + percent) / 100f);
            if (percent > 0 && e.Muted) SetMute(e, false);
        }
    }

    // ---------------------------------------------------------------- Win32

    static class Native
    {
        public const int WM_HOTKEY = 0x0312, WM_MOUSEACTIVATE = 0x0021;
        public const int MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;
        public const int VK_MUTE = 0xAD, VK_DOWN = 0xAE, VK_UP = 0xAF;

        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, int mods, int vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int type, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder path, ref int size);

        public static string ProcessPath(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // limited query only, no access to the process itself
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(2048);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }
    }

    // ---------------------------------------------------------------- Language

    static class L
    {
        public static string Code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en";
        public static string T(string en, string de) { return Code == "de" ? de : en; }
        public static string Master { get { return T("Master volume", "Gesamtlautstärke"); } }
    }

    // ---------------------------------------------------------------- Settings

    class Settings
    {
        public int X = int.MinValue, Y = int.MinValue, Step = 2, Modifier = Native.MOD_CONTROL;
        public bool TopMost = true, Hook;
        public string Target = Entry.MasterKey, TargetName = "";
        public Dictionary<string, string> Hidden = new Dictionary<string, string>(); // key -> display name

        public string Language = "";

        static string InAppData(string folder, string file)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), folder, file);
        }
        static string FilePath { get { return InAppData("KnobTarget", "settings.txt"); } }

        // Settings of the pre-release version ("Drehrad") are taken over once.
        static readonly Dictionary<string, string> OldKeys = new Dictionary<string, string>
        {
            { "schritt", "step" }, { "taste", "modifier" }, { "vordergrund", "topmost" }, { "alternativ", "hook" },
            { "ziel", "target" }, { "zielname", "targetname" }, { "ausgeblendet", "hidden" }
        };

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                string path = File.Exists(FilePath) ? FilePath : InAppData("Drehrad", "einstellungen.txt");
                foreach (string line in File.ReadAllLines(path))
                {
                    int i = line.IndexOf('=');
                    if (i < 0) continue;
                    string k = line.Substring(0, i), v = line.Substring(i + 1);
                    if (OldKeys.ContainsKey(k)) k = OldKeys[k];
                    if (v == "*gesamt*") v = Entry.MasterKey;
                    int n;
                    bool isNum = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                    if (k == "x" && isNum) s.X = n;
                    else if (k == "y" && isNum) s.Y = n;
                    else if (k == "step" && isNum && n >= 1 && n <= 20) s.Step = n;
                    else if (k == "modifier" && (n == 1 || n == 2 || n == 4)) s.Modifier = n;
                    else if (k == "topmost") s.TopMost = v != "0";
                    else if (k == "language" && (v == "en" || v == "de")) s.Language = v;
                    else if (k == "hook") s.Hook = v == "1";
                    else if (k == "target" && v != "") s.Target = v;
                    else if (k == "targetname") s.TargetName = v;
                    else if (k == "hidden" && v != "")
                    {
                        string[] parts = v.Split(new[] { '|' }, 2);
                        s.Hidden[parts[0]] = parts.Length > 1 ? parts[1] : parts[0];
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                var lines = new List<string>
                {
                    "x=" + X.ToString(CultureInfo.InvariantCulture), "y=" + Y.ToString(CultureInfo.InvariantCulture),
                    "step=" + Step, "modifier=" + Modifier, "topmost=" + (TopMost ? 1 : 0), "hook=" + (Hook ? 1 : 0),
                    "language=" + Language, "target=" + Target, "targetname=" + TargetName
                };
                foreach (KeyValuePair<string, string> h in Hidden) lines.Add("hidden=" + h.Key + "|" + h.Value);
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, lines.ToArray());
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- Window

    class MainForm : Form
    {
        static readonly Color Bg = Color.FromArgb(24, 26, 31), RowSel = Color.FromArgb(38, 48, 64), RowHover = Color.FromArgb(33, 36, 43),
            Accent = Color.FromArgb(84, 160, 255), Track = Color.FromArgb(62, 66, 76), Fg = Color.FromArgb(236, 238, 242),
            Dim = Color.FromArgb(160, 166, 178), Red = Color.FromArgb(255, 120, 112), Green = Color.FromArgb(86, 204, 140);

        readonly Settings settings = Settings.Load();
        readonly AudioEngine audio;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly float dpi;
        readonly Font nameFont, smallFont, boldFont;
        int tick, hover = -1, failedKeys;
        bool draggingWindow, draggingBar, quitting, draggingRow;
        int tab; // 0 = visible, 1 = hidden
        Entry barEntry, pressedEntry;
        Point dragStart, mouse;
        List<Entry> visible = new List<Entry>(), hidden = new List<Entry>();
        List<Entry> Rows { get { return tab == 0 ? visible : hidden; } }

        int S(float v) { return (int)Math.Round(v * dpi); }
        int HeaderH { get { return S(34); } }
        int TabsH { get { return S(32); } }
        int TopH { get { return HeaderH + TabsH; } }
        int RowH { get { return tab == 0 ? S(50) : S(40); } }
        int FooterH { get { return S(26); } }

        public MainForm()
        {
            if (settings.Language != "") L.Code = settings.Language;
            audio = new AudioEngine();
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            nameFont = new Font("Segoe UI", 13f * dpi, FontStyle.Regular, GraphicsUnit.Pixel);
            boldFont = new Font("Segoe UI", 13f * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
            smallFont = new Font("Segoe UI", 11f * dpi, FontStyle.Regular, GraphicsUnit.Pixel);

            Text = "KnobTarget";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Bg;
            DoubleBuffered = true;
            TopMost = settings.TopMost;
            Icon = MakeIcon();

            tray.Icon = Icon;
            tray.Visible = true;
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Opening += delegate(object s, System.ComponentModel.CancelEventArgs a)
            {
                FillMenu(tray.ContextMenuStrip, null);
                a.Cancel = false;
            };
            tray.MouseClick += delegate(object s, MouseEventArgs a) { if (a.Button == MouseButtons.Left) ToggleWindow(); };

            if (settings.Target != Entry.MasterKey)
                audio.AddPlaceholder(settings.Target, settings.TargetName == "" ? settings.Target : settings.TargetName);
            audio.Refresh(settings.Target);
            LayoutRows();
            PlaceWindow();

            MigrateAutostart();

            timer.Interval = 100;
            timer.Tick += delegate { OnTick(); };
            timer.Start();
        }

        // The window never takes focus, so a game stays active when you click here.
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x00040000; // NOACTIVATE, APPWINDOW (taskbar button)
                p.Style |= 0x00020000 | 0x00080000;   // MINIMIZEBOX, SYSMENU: clicking the taskbar button minimizes
                return p;
            }
        }

        Entry Target
        {
            get
            {
                Entry e = audio.Find(settings.Target);
                return e ?? audio.Find(Entry.MasterKey);
            }
        }

        void Select(Entry e)
        {
            settings.Target = e.Key;
            settings.TargetName = e.Name;
            settings.Save();
            LayoutRows();
        }

        void HideEntry(Entry e)
        {
            if (e.IsMaster) return;
            int i = visible.IndexOf(e);
            bool wasTarget = e == Target;
            settings.Hidden[e.Key] = e.Name;
            settings.Save();
            LayoutRows();
            // The knob must not stay attached to a hidden app.
            if (wasTarget) Select(visible[Math.Max(0, Math.Min(i, visible.Count - 1))]);
        }

        void UnhideEntry(Entry e)
        {
            settings.Hidden.Remove(e.Key);
            settings.Save();
            LayoutRows();
        }

        void SetTab(int t)
        {
            if (tab == t) return;
            tab = t;
            hover = -1;
            LayoutRows();
        }

        void Cycle(int dir)
        {
            SetTab(0);
            if (visible.Count == 0) return;
            int i = visible.IndexOf(Target);
            Select(visible[((i + dir) % visible.Count + visible.Count) % visible.Count]);
        }

        // ---- Keys

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Register every Ctrl/Alt/Shift combination. Otherwise the knob would change the
            // master volume again while you hold Shift to sprint in a game.
            failedKeys = 0;
            for (int mods = 0; mods < 8; mods++)
            {
                if (!Native.RegisterHotKey(Handle, 0x100 + mods, mods, Native.VK_UP)) failedKeys++;
                if (!Native.RegisterHotKey(Handle, 0x110 + mods, mods, Native.VK_DOWN)) failedKeys++;
                if (!Native.RegisterHotKey(Handle, 0x120 + mods, mods | Native.MOD_NOREPEAT, Native.VK_MUTE)) failedKeys++;
            }
            UpdateHook();
        }

        // Alternative detection: intercepts only volume up/down/mute before Windows handles them.
        IntPtr hook;
        Native.HookProc hookProc; // keep a reference or the callback gets garbage collected
        bool muteHeld;

        void UpdateHook()
        {
            if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
            if (!settings.Hook) return;
            hookProc = OnHook;
            hook = Native.SetWindowsHookEx(13, hookProc, Native.GetModuleHandle(null), 0);
        }

        IntPtr OnHook(int code, IntPtr w, IntPtr l)
        {
            if (code == 0)
            {
                int vk = Marshal.ReadInt32(l), msg = w.ToInt32();
                if (vk >= Native.VK_MUTE && vk <= Native.VK_UP)
                {
                    bool down = msg == 0x100 || msg == 0x104;
                    bool repeat = vk == Native.VK_MUTE && down && muteHeld;
                    if (vk == Native.VK_MUTE) muteHeld = down;
                    if (down && !repeat)
                    {
                        int mods = (Native.GetAsyncKeyState(0x12) < 0 ? Native.MOD_ALT : 0) | (Native.GetAsyncKeyState(0x11) < 0 ? Native.MOD_CONTROL : 0)
                            | (Native.GetAsyncKeyState(0x10) < 0 ? Native.MOD_SHIFT : 0);
                        BeginInvoke(new Action(delegate { OnWheelKey(vk, mods); }));
                    }
                    return (IntPtr)1;
                }
            }
            return Native.CallNextHookEx(hook, code, w, l);
        }

        string flash;
        int flashUntil;

        void OnWheelKey(int vk, int mods)
        {
            bool choose = (mods & settings.Modifier) != 0;
            if (vk == Native.VK_MUTE) audio.SetMute(Target, !Target.Muted);
            else if (choose) Cycle(vk == Native.VK_UP ? -1 : 1);
            else audio.Step(Target, vk == Native.VK_UP ? settings.Step : -settings.Step);
            flash = vk == Native.VK_MUTE ? L.T("Mute key detected", "Mute-Taste erkannt") : L.T("Knob detected: ", "Rad erkannt: ") + (choose ? L.T("app switched", "Programm gewechselt") : vk == Native.VK_UP ? L.T("louder", "lauter") : L.T("quieter", "leiser"));
            flashUntil = tick + 15;
            Invalidate();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            for (int id = 0x100; id < 0x128; id++) Native.UnregisterHotKey(Handle, id);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32(), key = id & 0xF0;
                OnWheelKey(key == 0x00 ? Native.VK_UP : key == 0x10 ? Native.VK_DOWN : Native.VK_MUTE, id & 7);
                return;
            }
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE
            if (m.Msg == Program.ShowMessage) { ShowWindow(); return; }
            base.WndProc(ref m);
        }

        // ---- Updates

        void OnTick()
        {
            tick++;
            if (tick % 10 == 0 && !draggingBar)
            {
                audio.Refresh(settings.Target);
                LayoutRows();
                // Some fullscreen games push other windows back; bring ours up again without taking focus.
                if (settings.TopMost && Visible && !Minimized && tick % 30 == 0) Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0013);
            }
            else if (Visible) audio.ReadLevels();
            if (Visible) Invalidate();
            string t = "KnobTarget: " + Target.Name;
            if (t.Length > 60) t = t.Substring(0, 60);
            if (tray.Text != t) { tray.Text = t; Text = t; }
        }

        void LayoutRows()
        {
            visible = audio.Entries.FindAll(delegate(Entry e) { return e.IsMaster || !settings.Hidden.ContainsKey(e.Key); });
            hidden = new List<Entry>();
            foreach (KeyValuePair<string, string> h in settings.Hidden)
                hidden.Add(audio.Find(h.Key) ?? new Entry { Key = h.Key, Name = h.Value });
            hidden.Sort(delegate(Entry a, Entry b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            if (Minimized) return; // do not touch size and position until restored
            var size = new Size(S(310), TopH + Math.Max(Rows.Count, 1) * RowH + FooterH);
            if (ClientSize != size)
            {
                Rectangle wa = Screen.FromPoint(new Point(Left + S(155), Top + S(10))).WorkingArea;
                bool atBottom = IsHandleCreated && Bottom >= wa.Bottom - S(12);
                int bottom = Bottom;
                ClientSize = size;
                if (atBottom) Top = Math.Max(wa.Top, bottom - Height);
            }
            Invalidate();
        }

        void PlaceWindow()
        {
            var r = new Rectangle(settings.X, settings.Y, Width, HeaderH);
            foreach (Screen s in Screen.AllScreens)
                if (settings.X != int.MinValue && s.WorkingArea.IntersectsWith(r)) { Location = r.Location; return; }
            // First start: prefer the second monitor.
            Screen target = Screen.PrimaryScreen;
            foreach (Screen s in Screen.AllScreens) if (!s.Primary) { target = s; break; }
            Location = new Point(target.WorkingArea.Right - Width - S(8), target.WorkingArea.Bottom - Height - S(8));
        }

        // ---- Mouse

        Rectangle CloseRect { get { return new Rectangle(Width - S(34), 0, S(34), HeaderH); } }
        Rectangle MinRect { get { return new Rectangle(Width - S(68), 0, S(34), HeaderH); } }
        Rectangle MenuRect { get { return new Rectangle(Width - S(102), 0, S(34), HeaderH); } }
        Rectangle TabRect(int t) { int w = Width / 2; return new Rectangle(t * w, HeaderH, t == 0 ? w : Width - w, TabsH); }
        Rectangle RowRect(int i) { return new Rectangle(0, TopH + i * RowH, Width, RowH); }
        Rectangle MuteRect(int i) { Rectangle r = RowRect(i); return new Rectangle(Width - S(72), r.Top, S(36), RowH); }
        Rectangle MoveRect(int i) { Rectangle r = RowRect(i); return new Rectangle(Width - S(36), r.Top, S(36), RowH); }
        Rectangle BarRect(int i) { Rectangle r = RowRect(i); return new Rectangle(S(48), r.Top + S(33), Width - S(48) - S(78), S(5)); }
        int TabAt(Point p) { return TabRect(0).Contains(p) ? 0 : TabRect(1).Contains(p) ? 1 : -1; }
        int RowAt(Point p)
        {
            int i = p.Y < TopH ? -1 : (p.Y - TopH) / RowH;
            return i >= 0 && i < Rows.Count ? i : -1;
        }

        void DragBar(Entry e, int x)
        {
            Rectangle b = BarRect(0);
            audio.SetVolume(e, (float)Math.Round((x - b.Left) * 100.0 / b.Width) / 100f);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int row = RowAt(e.Location);
            if (e.Button == MouseButtons.Right) { OpenMenu(row >= 0 ? Rows[row] : null, e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (CloseRect.Contains(e.Location)) { HideWindow(); return; }
            if (MinRect.Contains(e.Location)) { WindowState = FormWindowState.Minimized; return; }
            if (MenuRect.Contains(e.Location)) { OpenMenu(null, new Point(MenuRect.Left, HeaderH)); return; }
            if (TabAt(e.Location) >= 0) { SetTab(TabAt(e.Location)); return; }
            if (row < 0) { draggingWindow = true; dragStart = e.Location; return; }
            Entry entry = Rows[row];
            if (MoveRect(row).Contains(e.Location) && !entry.IsMaster)
            {
                if (tab == 0) HideEntry(entry); else UnhideEntry(entry);
                return;
            }
            if (tab == 0)
            {
                Rectangle bar = BarRect(row);
                bar.Inflate(S(4), S(7));
                if (MuteRect(row).Contains(e.Location)) { audio.SetMute(entry, !entry.Muted); Invalidate(); return; }
                if (bar.Contains(e.Location) && entry.Present) { draggingBar = true; barEntry = entry; DragBar(entry, e.X); return; }
            }
            // Select on release: the row can also be dragged onto the other tab.
            pressedEntry = entry;
            dragStart = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if (draggingWindow) Location = new Point(Left + e.X - dragStart.X, Top + e.Y - dragStart.Y);
            else if (draggingBar) DragBar(barEntry, e.X);
            else if (pressedEntry != null)
            {
                if (!pressedEntry.IsMaster && Math.Abs(e.X - dragStart.X) + Math.Abs(e.Y - dragStart.Y) > S(8)) draggingRow = true;
                if (draggingRow) Invalidate();
            }
            else
            {
                int h = RowAt(e.Location);
                if (h != hover) { hover = h; Invalidate(); }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (draggingWindow) SavePosition();
            Entry p = pressedEntry;
            bool dropped = draggingRow;
            draggingWindow = draggingBar = draggingRow = false;
            pressedEntry = null;
            if (p == null) return;
            if (dropped)
            {
                int t = TabAt(e.Location);
                if (t == 1 && tab == 0) HideEntry(p);
                else if (t == 0 && tab == 1) UnhideEntry(p);
            }
            else if (tab == 0) Select(p);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int row = RowAt(e.Location);
            if (row >= 0 && tab == 0) audio.Step(visible[row], e.Delta > 0 ? settings.Step : -settings.Step);
            Invalidate();
        }

        bool Minimized { get { return WindowState == FormWindowState.Minimized; } }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (IsHandleCreated && !Minimized) BeginInvoke(new Action(LayoutRows));
        }

        void SavePosition() { if (Minimized) return; settings.X = Left; settings.Y = Top; settings.Save(); }

        // ---- Menu

        void OpenMenu(Entry entry, Point at)
        {
            var menu = new ContextMenuStrip();
            FillMenu(menu, entry);
            Native.SetForegroundWindow(Handle); // otherwise the menu does not close when clicking elsewhere
            menu.Show(this, at);
        }

        static ToolStripMenuItem Item(string text, bool check, Action action)
        {
            var i = new ToolStripMenuItem(text);
            i.Checked = check;
            if (action != null) i.Click += delegate { action(); };
            return i;
        }

        string ModName { get { return settings.Modifier == 1 ? "Alt" : settings.Modifier == 4 ? L.T("Shift", "Umschalt") : L.T("Ctrl", "Strg"); } }

        void FillMenu(ContextMenuStrip menu, Entry entry)
        {
            menu.Items.Clear();
            if (entry != null)
            {
                if (settings.Hidden.ContainsKey(entry.Key))
                    menu.Items.Add(Item(L.T("Show “" + entry.Name + "” again", "„" + entry.Name + "“ wieder anzeigen"), false, delegate { UnhideEntry(entry); }));
                else
                {
                    menu.Items.Add(Item(L.T("Knob controls: ", "Rad steuert: ") + entry.Name, entry == Target, delegate { Select(entry); }));
                    if (!entry.IsMaster) menu.Items.Add(Item(L.T("Hide “" + entry.Name + "”", "„" + entry.Name + "“ verstecken"), false, delegate { HideEntry(entry); }));
                }
                menu.Items.Add(new ToolStripSeparator());
            }
            if (!Visible || Minimized) menu.Items.Add(Item(L.T("Show window", "Fenster anzeigen"), false, ShowWindow));
            ToolStripMenuItem step = Item(L.T("Step size", "Schrittweite"), false, null);
            foreach (int n in new[] { 1, 2, 3, 5, 10 })
            {
                int value = n;
                step.DropDownItems.Add(Item(n + " %", settings.Step == n, delegate { settings.Step = value; settings.Save(); }));
            }
            menu.Items.Add(step);
            ToolStripMenuItem mod = Item(L.T("Switch app with", "Programm wechseln mit"), false, null);
            foreach (int m in new[] { 2, 1, 4 })
            {
                int value = m;
                mod.DropDownItems.Add(Item((m == 1 ? "Alt" : m == 4 ? L.T("Shift", "Umschalt") : L.T("Ctrl", "Strg")) + L.T(" + knob", " + Rad"), settings.Modifier == m,
                    delegate { settings.Modifier = value; settings.Save(); Invalidate(); }));
            }
            menu.Items.Add(mod);
            menu.Items.Add(Item(L.T("Always on top", "Immer im Vordergrund"), settings.TopMost, delegate { settings.TopMost = !settings.TopMost; TopMost = settings.TopMost; settings.Save(); }));
            menu.Items.Add(Item(L.T("Alternative knob detection", "Alternative Rad-Erkennung"), settings.Hook, delegate { settings.Hook = !settings.Hook; settings.Save(); UpdateHook(); Invalidate(); }));
            ToolStripMenuItem lang = Item(L.T("Language", "Sprache"), false, null);
            foreach (string c in new[] { "en", "de" })
            {
                string code = c;
                lang.DropDownItems.Add(Item(c == "en" ? "English" : "Deutsch", L.Code == c, delegate
                {
                    L.Code = settings.Language = code;
                    audio.Find(Entry.MasterKey).Name = L.Master;
                    settings.Save();
                    Invalidate();
                }));
            }
            menu.Items.Add(lang);
            menu.Items.Add(Item(L.T("Start with Windows", "Mit Windows starten"), Autostart, delegate { Autostart = !Autostart; }));
            if (settings.Hidden.Count > 0)
                menu.Items.Add(Item(L.T("Show all hidden apps (", "Alle versteckten wieder anzeigen (") + settings.Hidden.Count + ")", false, delegate { settings.Hidden.Clear(); settings.Save(); LayoutRows(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item(L.T("Quit", "Beenden"), false, delegate { quitting = true; Close(); }));
        }

        /// <summary>Moves the autostart entry of the pre-release version to the new name.</summary>
        static void MigrateAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null || k.GetValue("Drehrad") == null) return;
                    k.DeleteValue("Drehrad", false);
                    Autostart = true;
                }
            }
            catch { }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static bool Autostart
        {
            get
            {
                try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("KnobTarget") != null; }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue("KnobTarget", "\"" + Application.ExecutablePath + "\"");
                        else k.DeleteValue("KnobTarget", false);
                    }
                }
                catch (Exception ex) { MessageBox.Show(L.T("Could not change autostart: ", "Autostart konnte nicht geändert werden: ") + ex.Message, "KnobTarget"); }
            }
        }

        void ShowWindow() { Show(); if (Minimized) WindowState = FormWindowState.Normal; TopMost = settings.TopMost; Invalidate(); }
        void HideWindow()
        {
            Hide();
            tray.ShowBalloonTip(3000, L.T("KnobTarget keeps running", "KnobTarget läuft weiter"), L.T("Click the icon next to the clock to open the window again.", "Klick auf das Symbol neben der Uhr, um das Fenster wieder zu öffnen."), ToolTipIcon.None);
        }
        void ToggleWindow() { if (Visible && !Minimized) Hide(); else ShowWindow(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideWindow(); return; }
            timer.Stop();
            SavePosition();
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        // ---- Painting

        static GraphicsPath Round(RectangleF r)
        {
            var p = new GraphicsPath();
            float d = Math.Min(r.Height, r.Width);
            if (d <= 0) return p;
            p.AddArc(r.Left, r.Top, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }

        static void Pill(Graphics g, Color c, RectangleF r)
        {
            using (var b = new SolidBrush(c)) using (GraphicsPath p = Round(r)) g.FillPath(b, p);
        }

        void Speaker(Graphics g, Rectangle area, bool muted, Color c)
        {
            float cx = area.Left + area.Width / 2f - 2 * dpi, cy = area.Top + area.Height / 2f, u = dpi;
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, new[] { new PointF(cx - 7 * u, cy - 3 * u), new PointF(cx - 4 * u, cy - 3 * u), new PointF(cx, cy - 7 * u),
                    new PointF(cx, cy + 7 * u), new PointF(cx - 4 * u, cy + 3 * u), new PointF(cx - 7 * u, cy + 3 * u) });
            using (var p = new Pen(c, 1.6f * u))
            {
                if (muted)
                {
                    g.DrawLine(p, cx + 3 * u, cy - 3.5f * u, cx + 10 * u, cy + 3.5f * u);
                    g.DrawLine(p, cx + 10 * u, cy - 3.5f * u, cx + 3 * u, cy + 3.5f * u);
                }
                else
                {
                    g.DrawArc(p, cx - 2 * u, cy - 4 * u, 8 * u, 8 * u, -50, 100);
                    g.DrawArc(p, cx - 4 * u, cy - 8 * u, 15 * u, 16 * u, -50, 100);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs a)
        {
            Graphics g = a.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            const TextFormatFlags left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            const TextFormatFlags mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

            TextRenderer.DrawText(g, L.T("Knob controls: ", "Rad steuert: ") + Target.Name, smallFont, new Rectangle(S(14), 0, Width - S(120), HeaderH), Dim, left);
            using (var p = new Pen(Dim, 1.4f * dpi))
            {
                float mx = MenuRect.Left + MenuRect.Width / 2f, my = HeaderH / 2f, u = dpi;
                for (int i = -1; i <= 1; i++) g.DrawLine(p, mx - 6 * u, my + i * 4 * u, mx + 6 * u, my + i * 4 * u);
                float nx = MinRect.Left + MinRect.Width / 2f;
                g.DrawLine(p, nx - 5 * u, my + 4 * u, nx + 5 * u, my + 4 * u);
                float cx = CloseRect.Left + CloseRect.Width / 2f;
                g.DrawLine(p, cx - 4.5f * u, my - 4.5f * u, cx + 4.5f * u, my + 4.5f * u);
                g.DrawLine(p, cx + 4.5f * u, my - 4.5f * u, cx - 4.5f * u, my + 4.5f * u);
            }

            for (int t = 0; t < 2; t++)
            {
                Rectangle tr = TabRect(t);
                bool drop = draggingRow && t != tab, over = drop && tr.Contains(mouse);
                if (drop) using (var b = new SolidBrush(over ? Accent : RowSel)) g.FillRectangle(b, tr);
                string label = drop ? (t == 1 ? L.T("Hide here", "Hier verstecken") : L.T("Show here", "Hier anzeigen")) : t == 0 ? L.T("Visible", "Sichtbar") : L.T("Hidden (", "Versteckt (") + hidden.Count + ")";
                TextRenderer.DrawText(g, label, t == tab ? boldFont : nameFont, tr, over ? Bg : t == tab || drop ? Fg : Dim, mid);
                using (var b = new SolidBrush(t == tab ? Accent : Track)) g.FillRectangle(b, tr.Left, tr.Bottom - S(2), tr.Width, S(2));
            }

            if (tab == 1) PaintHidden(g, left, mid);
            for (int i = 0; tab == 0 && i < visible.Count; i++)
            {
                Entry e = visible[i];
                Rectangle r = RowRect(i);
                bool sel = e == Target;
                if (sel || i == hover)
                    using (var b = new SolidBrush(sel ? RowSel : RowHover)) g.FillRectangle(b, r);
                if (sel)
                    using (var b = new SolidBrush(Accent)) g.FillRectangle(b, 0, r.Top, S(4), r.Height);

                var iconRect = new Rectangle(S(14), r.Top + (RowH - S(24)) / 2, S(24), S(24));
                if (e.IsMaster) Speaker(g, new Rectangle(iconRect.Left, iconRect.Top, iconRect.Width, iconRect.Height), false, Fg);
                else if (e.Icon != null) g.DrawImage(e.Icon, iconRect);

                string value = !e.Present ? L.T("no audio", "kein Ton") : e.Muted ? L.T("muted", "stumm") : (int)Math.Round(e.Volume * 100) + " %";
                Rectangle bar = BarRect(i);
                int valueW = S(54);
                TextRenderer.DrawText(g, e.Name, sel ? boldFont : nameFont, new Rectangle(bar.Left, r.Top + S(8), bar.Width - valueW, S(20)), e.Present ? Fg : Dim, left);
                TextRenderer.DrawText(g, value, smallFont, new Rectangle(bar.Right - valueW, r.Top + S(8), valueW, S(20)),
                    e.Muted && e.Present ? Red : Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                Pill(g, Track, bar);
                if (e.Present)
                {
                    float w = Math.Max(bar.Height, bar.Width * Math.Min(1f, e.Volume));
                    if (e.Volume > 0.004f) Pill(g, e.Muted ? Dim : sel ? Accent : Color.FromArgb(128, 140, 160), new RectangleF(bar.Left, bar.Top, w, bar.Height));
                    // Small green dot: this app is playing sound right now.
                    if (e.Peak > 0.001f)
                        using (var b = new SolidBrush(Green)) g.FillEllipse(b, iconRect.Right - S(5), iconRect.Bottom - S(5), S(8), S(8));
                }
                Speaker(g, MuteRect(i), e.Muted, e.Muted && e.Present ? Red : Dim);
                if (!e.IsMaster) Eye(g, MoveRect(i), true, i == hover ? Fg : Dim);
            }

            string foot = audio.LastError != null ? L.T("Cannot read audio sessions (", "Tonquellen nicht lesbar (") + audio.LastError + ")"
                : tick < flashUntil ? flash
                : failedKeys > 0 && hook == IntPtr.Zero ? L.T("Knob is in use by another program", "Rad ist von anderem Programm belegt")
                : tab == 1 ? L.T("Click the eye to show an app again", "Auge anklicken: wieder anzeigen") : ModName + L.T(" + knob: switch app", " + Rad: Programm wechseln");
            TextRenderer.DrawText(g, foot, smallFont, new Rectangle(0, Height - FooterH, Width, FooterH),
                audio.LastError != null || (failedKeys > 0 && hook == IntPtr.Zero && tick >= flashUntil) ? Red : Dim, mid);
            using (var p = new Pen(Track)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>Eye = show, crossed-out eye = hide.</summary>
        void Eye(Graphics g, Rectangle area, bool crossed, Color c)
        {
            float cx = area.Left + area.Width / 2f, cy = area.Top + area.Height / 2f, u = dpi;
            using (var p = new Pen(c, 1.5f * u))
            using (var b = new SolidBrush(c))
            {
                g.DrawBezier(p, cx - 8 * u, cy, cx - 4 * u, cy - 6.5f * u, cx + 4 * u, cy - 6.5f * u, cx + 8 * u, cy);
                g.DrawBezier(p, cx - 8 * u, cy, cx - 4 * u, cy + 6.5f * u, cx + 4 * u, cy + 6.5f * u, cx + 8 * u, cy);
                g.FillEllipse(b, cx - 2.3f * u, cy - 2.3f * u, 4.6f * u, 4.6f * u);
                if (crossed) g.DrawLine(p, cx - 6 * u, cy + 6.5f * u, cx + 6 * u, cy - 6.5f * u);
            }
        }

        void PaintHidden(Graphics g, TextFormatFlags left, TextFormatFlags mid)
        {
            if (hidden.Count == 0)
                TextRenderer.DrawText(g, L.T("Nothing hidden yet", "Noch nichts versteckt"), nameFont, new Rectangle(0, TopH, Width, RowH), Dim, mid);
            for (int i = 0; i < hidden.Count; i++)
            {
                Entry e = hidden[i];
                Rectangle r = RowRect(i);
                if (i == hover) using (var b = new SolidBrush(RowHover)) g.FillRectangle(b, r);
                if (e.Icon != null) g.DrawImage(e.Icon, new Rectangle(S(14), r.Top + (RowH - S(20)) / 2, S(20), S(20)));
                TextRenderer.DrawText(g, e.Present ? e.Name : e.Name + L.T(" (not running)", " (nicht geöffnet)"), nameFont,
                    new Rectangle(S(48), r.Top, Width - S(48) - S(44), RowH), e.Present ? Fg : Dim, left);
                Eye(g, MoveRect(i), false, i == hover ? Accent : Fg);
            }
        }

        static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var b = new SolidBrush(Bg)) g.FillEllipse(b, 1, 1, 30, 30);
                    using (var p = new Pen(Accent, 4)) g.DrawArc(p, 5, 5, 22, 22, 135, 210);
                    using (var p = new Pen(Color.White, 3)) g.DrawLine(p, 16, 16, 22, 10);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }

    static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        public static int ShowMessage;

        [STAThread]
        static void Main()
        {
            ShowMessage = RegisterWindowMessage("KnobTarget.Show");
            bool first;
            using (var mutex = new Mutex(true, "KnobTarget.SingleInstance", out first))
            {
                if (!first) { PostMessage((IntPtr)0xFFFF, ShowMessage, IntPtr.Zero, IntPtr.Zero); return; }
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
                GC.KeepAlive(mutex);
            }
        }
    }
}
