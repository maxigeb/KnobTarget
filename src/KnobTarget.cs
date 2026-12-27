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
[assembly: AssemblyVersion("1.1.0.0")]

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

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolumeCallback
    {
        [PreserveSig] int OnNotify(IntPtr data);
    }

    /// <summary>Lets Windows report changes of the master volume at once. Called on a system thread.</summary>
    class MasterWatcher : IAudioEndpointVolumeCallback
    {
        readonly Action changed;
        IAudioEndpointVolume volume;
        IntPtr self;

        public MasterWatcher(IAudioEndpointVolume endpoint, Action onChange)
        {
            changed = onChange;
            volume = endpoint;
            self = Marshal.GetComInterfaceForObject(this, typeof(IAudioEndpointVolumeCallback));
            volume.RegisterControlChangeNotify(self);
        }

        public int OnNotify(IntPtr data)
        {
            try { changed(); }
            catch { }
            return 0;
        }

        public void Stop()
        {
            try { volume.UnregisterControlChangeNotify(self); Marshal.Release(self); Marshal.ReleaseComObject(volume); }
            catch { }
            volume = null;
        }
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
        public Action<float> MasterSet;
        public Action<bool> MasterMuted;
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
                if (e.IsMaster && MasterSet != null) MasterSet(level);
            }
            catch { }
        }

        /// <summary>Starts watching the default playback device. Null if that is not possible.</summary>
        public MasterWatcher Watch(Action onChange)
        {
            IMMDevice device = null;
            try
            {
                if (enumerator == null || enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0) return null;
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object obj;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0) return null;
                return new MasterWatcher((IAudioEndpointVolume)obj, onChange);
            }
            catch { return null; }
            finally { Release(device); }
        }

        /// <summary>Reads the master volume without touching anything else. False if there is no device.</summary>
        public bool ReadMaster(out float level, out bool mute)
        {
            level = 0f; mute = false;
            int m;
            var v = masterVolume as IAudioEndpointVolume;
            try { if (v == null || v.GetMasterVolumeLevelScalar(out level) != 0 || v.GetMute(out m) != 0) return false; }
            catch { return false; }
            mute = m != 0;
            return true;
        }

        public void SetMute(Entry e, bool mute)
        {
            if (!e.Present) return;
            try
            {
                if (e.IsMaster) ((IAudioEndpointVolume)masterVolume).SetMute(mute ? 1 : 0, IntPtr.Zero);
                else foreach (object s in e.Sessions) ((ISimpleAudioVolume)s).SetMute(mute ? 1 : 0, IntPtr.Zero);
                e.Muted = mute;
                if (e.IsMaster && MasterMuted != null) MasterMuted(mute);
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

    class Front
    {
        public bool Fullscreen, Shell, Exclusive;
        public IntPtr Monitor;
        public Rectangle Area;
        public string Details;
    }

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
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect Monitor, Work; public int Flags; }

        public static IntPtr MonitorOf(IntPtr hwnd) { return MonitorFromWindow(hwnd, 2); }

        [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Pt pos, ref Pt size, IntPtr src, ref Pt srcPos, int key, ref Blend blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        /// <summary>Shows a picture with soft edges as the content of a layered window.</summary>
        public static void SetLayered(IntPtr hwnd, Bitmap picture, Point at, byte alpha)
        {
            IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                bmp = picture.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(dc, bmp);
                var pos = new Pt { X = at.X, Y = at.Y };
                var size = new Pt { X = picture.Width, Y = picture.Height };
                var zero = new Pt();
                var blend = new Blend { Alpha = alpha, Format = 1 };
                UpdateLayeredWindow(hwnd, screen, ref pos, ref size, dc, ref zero, 0, ref blend, 2);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screen);
                if (bmp != IntPtr.Zero) { SelectObject(dc, old); DeleteObject(bmp); }
                DeleteDC(dc);
            }
        }

        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int kind, ref Throttling info, int size);
        [StructLayout(LayoutKind.Sequential)] struct Throttling { public int Version, ControlMask, StateMask; }

        /// <summary>Windows slows down programs without a visible window. During a game the knob should react at once.</summary>
        public static void StayResponsive(bool on)
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                {
                    p.PriorityClass = on ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal;
                    var info = new Throttling { Version = 1, ControlMask = on ? 5 : 0, StateMask = 0 }; // 1 = speed, 4 = timers
                    SetProcessInformation(p.Handle, 4, ref info, Marshal.SizeOf(typeof(Throttling)));
                }
            }
            catch { }
        }

        /// <summary>Describes the window in front. Fullscreen covers exclusive and borderless mode.</summary>
        public static Front Foreground()
        {
            bool fullscreen, shell;
            int state = 0;
            try { SHQueryUserNotificationState(out state); }
            catch { }
            fullscreen = state == 2 || state == 3; // Windows itself reports a fullscreen app
            shell = false;
            IntPtr h = GetForegroundWindow();
            Rect r = new Rect();
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            var name = new StringBuilder(64);
            uint pid = 0;
            bool known = h != IntPtr.Zero && GetWindowRect(h, out r) && GetMonitorInfo(MonitorFromWindow(h, 2), ref info);
            if (h != IntPtr.Zero) { GetClassName(h, name, name.Capacity); GetWindowThreadProcessId(h, out pid); }
            string path = pid == 0 ? null : ProcessPath(pid);
            string exe = path == null ? "?" : Path.GetFileName(path).ToLowerInvariant();
            // The desktop and the places where people change the master volume on purpose.
            shell = exe == "explorer.exe" || exe == "shellexperiencehost.exe" || exe == "shellhost.exe" || exe == "sndvol.exe"
                || exe == "systemsettings.exe" || exe == "applicationframehost.exe" || exe == "startmenuexperiencehost.exe" || exe == "searchhost.exe";
            if (known)
            {
                Rect m = info.Monitor;
                double w = Math.Min(r.Right, m.Right) - Math.Max(r.Left, m.Left), t = Math.Min(r.Bottom, m.Bottom) - Math.Max(r.Top, m.Top);
                // A little tolerance: with display scaling the sizes can be off by a few pixels.
                if (w > 0 && t > 0 && w * t >= 0.985 * (m.Right - m.Left) * (m.Bottom - m.Top)) fullscreen = true;
            }
            if (shell) fullscreen = false;
            var f = new Front { Fullscreen = fullscreen, Shell = shell, Exclusive = state == 3 && !shell };
            if (known) { f.Monitor = MonitorFromWindow(h, 2); f.Area = Rectangle.FromLTRB(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom); }
            f.Details = exe + " [" + name + "] " + r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom + " on "
                + info.Monitor.Left + "," + info.Monitor.Top + "," + info.Monitor.Right + "," + info.Monitor.Bottom + " state=" + state;
            return f;
        }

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
        public int Overlay = 1;       // 0 = off, 1 = when something changes, 2 = always in fullscreen
        public int OverlayPlace = 0;  // 0 top left, 1 top center, 2 top right, 3 bottom left, 4 bottom right
        public bool OverlayAll;       // show the icons of all visible apps
        public bool HideInFullscreen = true, OverlayExclusive, SkipMaster;
        public int SwitchNotches = 3; // notches per app while switching
        public int GameMode = 1; // 0 = off, 1 = in fullscreen, 2 = always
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
                    else if (k == "overlay" && isNum && n >= 0 && n <= 2) s.Overlay = n;
                    else if (k == "overlayplace" && isNum && n >= 0 && n <= 4) s.OverlayPlace = n;
                    else if (k == "overlayall") s.OverlayAll = v == "1";
                    else if (k == "skipmaster") s.SkipMaster = v == "1";
                    else if (k == "overlayexclusive") s.OverlayExclusive = v == "1";
                    else if (k == "hideinfullscreen") s.HideInFullscreen = v != "0";
                    else if (k == "switchnotches" && isNum && n >= 1 && n <= 10) s.SwitchNotches = n;
                    else if (k == "gamemode" && isNum && n >= 0 && n <= 2) s.GameMode = n;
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
                    "step=" + Step, "modifier=" + Modifier, "topmost=" + (TopMost ? 1 : 0), "hook=" + (Hook ? 1 : 0), "gamemode=" + GameMode, "switchnotches=" + SwitchNotches,
                    "overlay=" + Overlay, "overlayplace=" + OverlayPlace, "overlayall=" + (OverlayAll ? 1 : 0), "hideinfullscreen=" + (HideInFullscreen ? 1 : 0), "overlayexclusive=" + (OverlayExclusive ? 1 : 0), "skipmaster=" + (SkipMaster ? 1 : 0),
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
        internal static readonly Color Bg = Color.FromArgb(24, 26, 31), RowSel = Color.FromArgb(38, 48, 64), RowHover = Color.FromArgb(33, 36, 43),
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
            audio.MasterMuted = delegate(bool m) { guardMute = m; };
            audio.MasterSet = delegate(float level) { if (guarding && !puttingBack) guardLevel = levelBefore = level; };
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

            gameTimer.Interval = 25;
            gameTimer.Tick += delegate { CheckGuard(); };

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

        int switchCount, switchDir, switchAt;

        /// <summary>The first notch switches at once, further ones only every few notches, so a quick turn does not skip apps.</summary>
        void SwitchApp(int dir)
        {
            int now = Environment.TickCount;
            if (dir != switchDir || now - switchAt > 400) switchCount = 0;
            switchDir = dir;
            switchAt = now;
            if (switchCount++ % settings.SwitchNotches == 0) Cycle(dir);
        }

        void Cycle(int dir)
        {
            SetTab(0);
            if (visible.Count == 0) return;
            int i = visible.IndexOf(Target), n = visible.Count;
            i = ((i + dir) % n + n) % n;
            if (settings.SkipMaster && visible[i].IsMaster && n > 1) i = ((i + dir) % n + n) % n;
            Select(visible[i]);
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

        // Game mode: some games keep global hotkeys from working, so the knob still changes the master volume.
        // Instead of intercepting keys, watch the master volume, put it back and apply the change to the
        // selected app. This uses nothing but the normal Windows volume interface.
        readonly System.Windows.Forms.Timer gameTimer = new System.Windows.Forms.Timer();
        bool guarding, guardFailed, puttingBack, overlayPending;
        MasterWatcher watcher;
        int lastKeyAt;
        float guardLevel, levelBefore;
        bool guardMute;
        const float Headroom = 0.96f; // at 100 % a turn upwards would not be visible

        Front front = new Front();
        readonly OverlayForm overlay = new OverlayForm();
        bool steppedAside;
        IntPtr ownMonitor;

        /// <summary>
        /// Any window on top disturbs an exclusive fullscreen game (flicker, minimizing), so the main window
        /// steps aside while a fullscreen app uses the same monitor and comes back afterwards.
        /// </summary>
        void UpdateVisibility()
        {
            if (!steppedAside && Visible && !Minimized) ownMonitor = Native.MonitorOf(Handle);
            bool away = front.Fullscreen && settings.HideInFullscreen && !draggingWindow && (front.Monitor == IntPtr.Zero ? steppedAside : front.Monitor == ownMonitor);
            if (away && !steppedAside && Visible && !Minimized)
            {
                Log.Line("window steps aside");
                settings.X = Left; settings.Y = Top;
                steppedAside = true;
                Hide();
            }
            else if (!away && steppedAside)
            {
                Log.Line("window is back");
                steppedAside = false;
                PlaceWindow(); // the game may have moved windows by changing the resolution
                Show();
            }
        }

        void UpdateOverlay(bool changed)
        {
            // Real exclusive fullscreen hides every other window. With the fullscreen optimizations of Windows it often
            // works anyway, but it can flicker, so it is opt-in. KnobTarget never hooks into a game to force it.
            bool possible = settings.Overlay != 0 && (!front.Exclusive || settings.OverlayExclusive);
            bool always = settings.Overlay == 2 && front.Fullscreen;
            bool needed = front.Fullscreen || !Visible || Minimized;
            if (!possible || !needed) { overlay.Vanish(); return; }
            Rectangle area = front.Area.Width > 0 ? front.Area : Screen.PrimaryScreen.Bounds;
            if (changed) Log.Line("overlay shown, exclusive=" + front.Exclusive);
            if (changed || always) overlay.Present(settings.OverlayAll ? visible : null, Target, area, settings.OverlayPlace, dpi, always, changed);
            else overlay.Refresh(Target);
        }

        void UpdateGuard()
        {
            Entry t = Target;
            front = Native.Foreground();
            UpdateVisibility();
            bool want = settings.GameMode != 0 && !guardFailed && t.Present && !draggingBar
                && (settings.GameMode == 2 ? !front.Shell && Form.ActiveForm == null : front.Fullscreen);
            Log.State("front=" + front.Details + " fullscreen=" + front.Fullscreen + " away=" + steppedAside + " | target=" + t.Key + " present=" + t.Present + " mode=" + settings.GameMode
                + " hook=" + settings.Hook + " failedKeys=" + failedKeys + " failed=" + guardFailed + " want=" + want);
            Entry master = audio.Find(Entry.MasterKey);
            if (want && guarding && !t.IsMaster && guardLevel > Headroom)
            {
                // The user turned the master volume all the way up and then went back to an app.
                levelBefore = guardLevel;
                PutBack(master, Headroom);
                return;
            }
            if (want == guarding) return;
            if (want)
            {
                float level; bool mute;
                if (!audio.ReadMaster(out level, out mute)) return;
                levelBefore = guardLevel = level;
                guardMute = mute;
                if (level > Headroom && !PutBack(master, Headroom)) return;
                guarding = true;
                Log.Line("game mode ON, master " + level + (mute ? " muted" : ""));
                gameTimer.Start();
                Native.StayResponsive(true);
                // The timer stays as a fallback; the notification makes the display follow the knob without delay.
                watcher = audio.Watch(delegate { if (IsHandleCreated) BeginInvoke(new Action(CheckGuard)); });
            }
            else StopGuard();
        }

        /// <summary>Sets the master volume and checks that the device accepted it. If not, game mode stays off.</summary>
        bool PutBack(Entry master, float wanted)
        {
            float level; bool mute;
            puttingBack = true;
            audio.SetVolume(master, wanted);
            puttingBack = false;
            if (!audio.ReadMaster(out level, out mute) || Math.Abs(level - wanted) > 0.04f)
            {
                Log.Line("master volume not accepted: wanted " + wanted + ", got " + level);
                guardFailed = true;
                StopGuard();
                return false;
            }
            guardLevel = level; // some devices round to their own steps
            return true;
        }

        void StopGuard()
        {
            if (!guarding) return;
            guarding = false;
            Log.Line("game mode OFF");
            if (watcher != null) { watcher.Stop(); watcher = null; }
            Native.StayResponsive(false);
            gameTimer.Stop();
            if (levelBefore > Headroom) audio.SetVolume(audio.Find(Entry.MasterKey), levelBefore);
        }

        void CheckGuard()
        {
            float level; bool mute;
            if (!guarding || !audio.ReadMaster(out level, out mute)) return;
            Entry master = audio.Find(Entry.MasterKey);
            int mods = Native.GetAsyncKeyState(settings.Modifier == Native.MOD_ALT ? 0x12 : settings.Modifier == Native.MOD_SHIFT ? 0x10 : 0x11) < 0 ? settings.Modifier : 0;
            float delta = level - guardLevel;
            bool moved = Math.Abs(delta) >= 0.005f;
            if (Target.IsMaster && mods == 0)
            {
                // The master volume itself is selected: let the change happen. Keep watching, because
                // Ctrl + knob must still lead back to the apps.
                if (!moved && mute == guardMute) return;
                guardMute = mute;
                if (moved) guardLevel = levelBefore = level;
                audio.ReadLevels();
                ShowFlash(moved ? (delta > 0 ? Native.VK_UP : Native.VK_DOWN) : Native.VK_MUTE, false);
                return;
            }
            if (mute != guardMute)
            {
                bool wanted = guardMute;
                audio.SetMute(master, wanted);
                if (!moved) { OnWheelKey(Native.VK_MUTE, 0); return; }
            }
            if (!moved) return;
            Log.Line("master changed by " + delta + " -> " + Target.Key);
            if (!PutBack(master, guardLevel)) return;
            // Windows moves the master volume by 2 % per notch.
            int notches = Math.Min(10, Math.Max(1, (int)Math.Round(Math.Abs(delta) * 50)));
            if (mods == 0) OnWheelKey(delta > 0 ? Native.VK_UP : Native.VK_DOWN, 0, notches);
            else for (int i = 0; i < notches; i++) OnWheelKey(delta > 0 ? Native.VK_UP : Native.VK_DOWN, mods);
        }

        string flash;
        int flashUntil;

        void OnWheelKey(int vk, int mods, int notches = 1)
        {
            Log.Line("key " + vk.ToString("X") + " mods=" + mods + " target=" + Target.Key + " vol=" + Target.Volume + " guard=" + guarding);
            bool choose = (mods & settings.Modifier) != 0;
            if (vk == Native.VK_MUTE) audio.SetMute(Target, !Target.Muted);
            else if (choose) SwitchApp(vk == Native.VK_UP ? -1 : 1);
            else audio.Step(Target, (vk == Native.VK_UP ? settings.Step : -settings.Step) * notches);
            ShowFlash(vk, choose);
        }

        void ShowFlash(int vk, bool choose)
        {
            flash = vk == Native.VK_MUTE ? L.T("Mute key detected", "Mute-Taste erkannt") : L.T("Knob detected: ", "Rad erkannt: ") + (choose ? L.T("app switched", "Programm gewechselt") : vk == Native.VK_UP ? L.T("louder", "lauter") : L.T("quieter", "leiser"));
            flashUntil = tick + 15;
            lastKeyAt = Environment.TickCount;
            if (!overlayPending)
            {
                overlayPending = true; // several quick notches are drawn once
                BeginInvoke(new Action(delegate { overlayPending = false; UpdateOverlay(true); }));
            }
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
            if (m.Msg == Program.ReplaceMessage && m.WParam.ToInt32() != Process.GetCurrentProcess().Id) { quitting = true; Close(); return; }
            base.WndProc(ref m);
        }

        // ---- Updates

        void OnTick()
        {
            tick++;
            Log.Master(audio.Find(Entry.MasterKey).Volume, guarding);
            if (tick % 5 == 0) UpdateGuard();
            UpdateOverlay(false);
            // Reading all audio sessions takes a moment, so never do it while the knob is being turned.
            bool busy = Environment.TickCount - lastKeyAt < 1200;
            if (tick % (guarding ? 30 : 10) == 0 && !draggingBar && !busy)
            {
                var clock = Stopwatch.StartNew();
                audio.Refresh(settings.Target);
                if (clock.ElapsedMilliseconds > 20) Log.Line("reading sessions took " + clock.ElapsedMilliseconds + " ms");
                LayoutRows();
                // Some fullscreen games push other windows back; bring ours up again without taking focus.
                if (settings.TopMost && Visible && !Minimized && !front.Fullscreen && tick % 30 == 0) Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0013);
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

        /// <summary>Moves the window back if a part of it is outside the monitor.</summary>
        void KeepOnScreen()
        {
            Rectangle a = Screen.FromRectangle(Bounds).WorkingArea;
            Location = new Point(Math.Max(a.Left, Math.Min(Left, a.Right - Width)), Math.Max(a.Top, Math.Min(Top, a.Bottom - Height)));
        }

        void PlaceWindow()
        {
            var r = new Rectangle(settings.X, settings.Y, Width, HeaderH);
            foreach (Screen s in Screen.AllScreens)
                if (settings.X != int.MinValue && s.WorkingArea.IntersectsWith(r)) { Location = r.Location; KeepOnScreen(); return; }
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
            if (draggingWindow) { KeepOnScreen(); SavePosition(); }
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
            ToolStripMenuItem step = Item(L.T("Volume per notch", "Lautstärke pro Raste"), false, null);
            foreach (int n in new[] { 1, 2, 3, 5, 10 })
            {
                int value = n;
                step.DropDownItems.Add(Item(n + " %", settings.Step == n, delegate { settings.Step = value; settings.Save(); }));
            }
            menu.Items.Add(step);
            ToolStripMenuItem speed = Item(L.T("Switching speed", "Wechselgeschwindigkeit"), false, null);
            foreach (int n in new[] { 1, 2, 3, 5 })
            {
                int value = n;
                speed.DropDownItems.Add(Item(n == 1 ? L.T("Very fast (every notch)", "Sehr schnell (jede Raste)") : n == 2 ? L.T("Fast (2 notches)", "Schnell (2 Rasten)")
                    : n == 3 ? L.T("Normal (3 notches)", "Normal (3 Rasten)") : L.T("Slow (5 notches)", "Langsam (5 Rasten)"),
                    settings.SwitchNotches == n, delegate { settings.SwitchNotches = value; settings.Save(); }));
            }
            menu.Items.Add(speed);
            ToolStripMenuItem mod = Item(L.T("Switch app with", "Programm wechseln mit"), false, null);
            foreach (int m in new[] { 2, 1, 4 })
            {
                int value = m;
                mod.DropDownItems.Add(Item((m == 1 ? "Alt" : m == 4 ? L.T("Shift", "Umschalt") : L.T("Ctrl", "Strg")) + L.T(" + knob", " + Rad"), settings.Modifier == m,
                    delegate { settings.Modifier = value; settings.Save(); Invalidate(); }));
            }
            mod.DropDownItems.Add(new ToolStripSeparator());
            mod.DropDownItems.Add(Item(L.T("Skip master volume", "Gesamtlautstärke überspringen"), settings.SkipMaster, delegate { settings.SkipMaster = !settings.SkipMaster; settings.Save(); }));
            menu.Items.Add(mod);
            menu.Items.Add(Item(L.T("Always on top", "Immer im Vordergrund"), settings.TopMost, delegate { settings.TopMost = !settings.TopMost; TopMost = settings.TopMost; settings.Save(); }));
            ToolStripMenuItem game = Item(L.T("Game mode", "Spielmodus"), false, null);
            string[] modes = { L.T("Off", "Aus"), L.T("Automatic in fullscreen", "Automatisch im Vollbild"), L.T("Always", "Immer") };
            foreach (int m in new[] { 1, 2, 0 })
            {
                int value = m;
                game.DropDownItems.Add(Item(modes[m], settings.GameMode == m, delegate { settings.GameMode = value; guardFailed = false; settings.Save(); UpdateGuard(); }));
            }
            menu.Items.Add(game);
            ToolStripMenuItem ov = Item(L.T("Overlay in games", "Overlay im Spiel"), false, null);
            string[] when = { L.T("Off", "Aus"), L.T("When you turn or press", "Beim Drehen und Drücken"), L.T("Always in fullscreen", "Immer im Vollbild") };
            foreach (int m in new[] { 1, 2, 0 })
            {
                int value = m;
                ov.DropDownItems.Add(Item(when[m], settings.Overlay == m, delegate { settings.Overlay = value; settings.Save(); }));
            }
            ov.DropDownItems.Add(new ToolStripSeparator());
            ov.DropDownItems.Add(Item(L.T("Current app only", "Nur aktuelles Programm"), !settings.OverlayAll, delegate { settings.OverlayAll = false; settings.Save(); }));
            ov.DropDownItems.Add(Item(L.T("Icons of all apps", "Symbole aller Programme"), settings.OverlayAll, delegate { settings.OverlayAll = true; settings.Save(); }));
            ov.DropDownItems.Add(new ToolStripSeparator());
            string[] places = { L.T("Top left", "Oben links"), L.T("Top center", "Oben Mitte"), L.T("Top right", "Oben rechts"), L.T("Bottom left", "Unten links"), L.T("Bottom right", "Unten rechts") };
            for (int m = 0; m < places.Length; m++)
            {
                int value = m;
                ov.DropDownItems.Add(Item(places[m], settings.OverlayPlace == m, delegate { settings.OverlayPlace = value; settings.Save(); }));
            }
            ov.DropDownItems.Add(new ToolStripSeparator());
            ov.DropDownItems.Add(Item(L.T("Also try in exclusive fullscreen (may flicker)", "Auch im exklusiven Vollbild versuchen (kann flackern)"), settings.OverlayExclusive,
                delegate { settings.OverlayExclusive = !settings.OverlayExclusive; settings.Save(); }));
            menu.Items.Add(ov);
            menu.Items.Add(Item(L.T("Step aside in fullscreen", "Fenster im Vollbild ausblenden"), settings.HideInFullscreen, delegate { settings.HideInFullscreen = !settings.HideInFullscreen; settings.Save(); }));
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
            ToolStripMenuItem about = Item("KnobTarget " + Program.Version, false, null);
            about.Enabled = false;
            menu.Items.Add(about);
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

        void ShowWindow() { steppedAside = false; Show(); if (Minimized) WindowState = FormWindowState.Normal; TopMost = settings.TopMost; Invalidate(); }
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
            StopGuard();
            overlay.Close();
            if (!steppedAside) SavePosition(); else settings.Save();
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        // ---- Painting

        internal static GraphicsPath Round(RectangleF r)
        {
            var p = new GraphicsPath();
            float d = Math.Min(r.Height, r.Width);
            if (d <= 0) return p;
            p.AddArc(r.Left, r.Top, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }

        internal static void Pill(Graphics g, Color c, RectangleF r)
        {
            using (var b = new SolidBrush(c)) using (GraphicsPath p = Round(r)) g.FillPath(b, p);
        }

        void Speaker(Graphics g, Rectangle area, bool muted, Color c) { DrawSpeaker(g, area, muted, c, dpi); }

        internal static void DrawSpeaker(Graphics g, Rectangle area, bool muted, Color c, float dpi)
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
                : guarding ? L.T("Game mode active", "Spielmodus aktiv") : tab == 1 ? L.T("Click the eye to show an app again", "Auge anklicken: wieder anzeigen") : ModName + L.T(" + knob: switch app", " + Rad: Programm wechseln");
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

    // ---------------------------------------------------------------- Overlay

    /// <summary>Small display on top of borderless games. Mouse clicks go straight through it.</summary>
    class OverlayForm : Form
    {
        readonly System.Windows.Forms.Timer fade = new System.Windows.Forms.Timer();
        string drawn = "";
        List<Entry> icons;
        Rectangle area;
        int place;
        float dpi = 1f;
        bool keep;
        int hideAt;
        byte alpha;
        Bitmap picture;
        Point at;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Text = "KnobTarget overlay";
            fade.Interval = 30;
            fade.Tick += delegate { OnFade(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x00080000 | 0x00000020 | 0x00000080 | 0x00000008; // NOACTIVATE, LAYERED, TRANSPARENT, TOOLWINDOW, TOPMOST
                return p;
            }
        }

        public void Present(List<Entry> all, Entry target, Rectangle monitor, int where, float scale, bool always, bool changed)
        {
            if (area != monitor || place != where) drawn = "";
            icons = all; area = monitor; place = where; dpi = scale; keep = always;
            if (changed || !Visible) hideAt = Environment.TickCount + 1600;
            if (alpha != 255 || !Visible) { alpha = 255; drawn = ""; }
            Draw(target);
            if (!Visible)
            {
                Show();
                Native.SetLayered(Handle, picture, at, alpha);
                Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0013);
            }
            if (!keep) fade.Start(); else fade.Stop();
        }

        /// <summary>Updates the numbers while it is visible, without keeping it open longer.</summary>
        public void Refresh(Entry target)
        {
            if (!Visible) return;
            if (keep) { keep = false; hideAt = Environment.TickCount; fade.Start(); }
            Draw(target);
        }

        public void Vanish()
        {
            fade.Stop();
            keep = false;
            if (Visible) Hide();
        }

        void OnFade()
        {
            int left = hideAt - Environment.TickCount;
            if (left > 0) return;
            if (left < -240) { Vanish(); return; }
            alpha = (byte)Math.Max(0, 255 + left * 255 / 240);
            if (picture != null) Native.SetLayered(Handle, picture, at, alpha);
        }

        int S(float v) { return (int)Math.Round(v * dpi); }

        void Draw(Entry target)
        {
            string value = !target.Present ? L.T("no audio", "kein Ton") : target.Muted ? L.T("muted", "stumm") : (int)Math.Round(target.Volume * 100) + " %";
            string state = target.Key + value;
            if (icons != null) foreach (Entry e in icons) state += "|" + e.Key + e.Muted;
            if (state == drawn && picture != null) return;
            drawn = state;

            var row = icons ?? new List<Entry> { target };
            int cell = S(36), h = S(44), pad = S(6), bar = S(76), text = S(54);
            int w = pad + row.Count * cell + S(6) + bar + S(8) + text + S(10);
            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (var font = new Font("Segoe UI", 13f * dpi, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                MainForm.Pill(g, Color.FromArgb(225, MainForm.Bg), new RectangleF(0, 0, w - 1, h - 1));
                int x = pad;
                foreach (Entry e in row)
                {
                    bool sel = e == target;
                    var box = new Rectangle(x + (cell - S(24)) / 2, (h - S(24)) / 2, S(24), S(24));
                    if (sel && icons != null) MainForm.Pill(g, Color.FromArgb(120, MainForm.Accent), new RectangleF(x + S(1), S(5), cell - S(2), h - S(11)));
                    if (e.IsMaster) MainForm.DrawSpeaker(g, box, e.Muted, Color.FromArgb(sel ? 255 : 120, MainForm.Fg), dpi);
                    else if (e.Icon != null)
                        using (var look = new System.Drawing.Imaging.ImageAttributes())
                        {
                            look.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = sel ? 1f : 0.45f });
                            g.DrawImage(e.Icon, box, 0, 0, e.Icon.Width, e.Icon.Height, GraphicsUnit.Pixel, look);
                        }
                    x += cell;
                }
                x += S(6);
                var track = new RectangleF(x, (h - S(6)) / 2f, bar, S(6));
                MainForm.Pill(g, Color.FromArgb(90, 255, 255, 255), track);
                if (target.Present && target.Volume > 0.004f)
                    MainForm.Pill(g, target.Muted ? MainForm.Dim : MainForm.Accent, new RectangleF(x, track.Top, Math.Max(track.Height, bar * Math.Min(1f, target.Volume)), track.Height));
                using (var brush = new SolidBrush(target.Muted && target.Present ? MainForm.Red : MainForm.Fg))
                using (var format = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(value, font, brush, new RectangleF(x + bar + S(8), 0, text + S(12), h), format);
            }
            int m = S(16);
            at = new Point(place == 0 || place == 3 ? area.Left + m : place == 1 ? area.Left + (area.Width - w) / 2 : area.Right - w - m,
                place <= 2 ? area.Top + m : area.Bottom - h - m);
            if (picture != null) picture.Dispose();
            picture = bmp;
            if (IsHandleCreated) Native.SetLayered(Handle, picture, at, alpha);
        }
    }

    /// <summary>Diagnostic log for bug reports. Only written if a file named KnobTarget-Log.txt already exists next to the program.</summary>
    static class Log
    {
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "KnobTarget-Log.txt");
        static readonly bool Enabled = File.Exists(FilePath);
        static string last = "";
        static float lastMaster = -1f;

        public static void Line(string text)
        {
            if (!Enabled) return;
            try { if (new FileInfo(FilePath).Length < 2000000) File.AppendAllText(FilePath, DateTime.Now.ToString("HH:mm:ss.fff ") + text + "\r\n"); }
            catch { }
        }
        public static void State(string text) { if (Enabled && text != last) { last = text; Line(text); } }
        public static void Master(float level, bool guarding)
        {
            if (!Enabled || Math.Abs(level - lastMaster) < 0.004f) return;
            lastMaster = level;
            Line("master now " + level + " guard=" + guarding);
        }
    }

    static class Program
    {
        public static readonly string Version = "1.1";
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        public static int ShowMessage, ReplaceMessage;

        static bool TryTake(Mutex mutex, int wait)
        {
            try { return mutex.WaitOne(wait); }
            catch (AbandonedMutexException) { return true; }
        }

        [STAThread]
        static void Main()
        {
            ShowMessage = RegisterWindowMessage("KnobTarget.Show");
            ReplaceMessage = RegisterWindowMessage("KnobTarget.Replace");
            using (var mutex = new Mutex(false, "KnobTarget.SingleInstance"))
            {
                if (!TryTake(mutex, 0))
                {
                    // Starting it again replaces the running copy, so an update never talks to an old version.
                    PostMessage((IntPtr)0xFFFF, ReplaceMessage, (IntPtr)Process.GetCurrentProcess().Id, IntPtr.Zero);
                    if (!TryTake(mutex, 4000))
                    {
                        MessageBox.Show(L.T("An older version of KnobTarget is still running. Right-click its icon next to the clock, choose Quit and start this version again.",
                            "Eine ältere Version von KnobTarget läuft noch. Klick mit der rechten Maustaste auf das Symbol neben der Uhr, wähle „Beenden“ und starte diese Version erneut."), "KnobTarget " + Version);
                        return;
                    }
                }
                Log.Line("start version " + Version + ", Windows " + Environment.OSVersion.Version);
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
                GC.KeepAlive(mutex);
            }
        }
    }
}
