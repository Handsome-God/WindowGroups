using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowGroups {
    [ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")]
    class DesktopManager {}
    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktop {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] out bool current);
    }

    static class Win {
        const string User = "user32.dll";
        public const int HotKey = 0x312;
        public static readonly uint OwnPid = (uint)Process.GetCurrentProcess().Id;
        [DllImport(User)] internal static extern bool SetProcessDPIAware();
        [DllImport(User, SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr window, int id, uint flags, uint key);
        [DllImport(User)] internal static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport(User)] internal static extern IntPtr GetForegroundWindow();
        [DllImport(User)] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport(User)] internal static extern bool IsIconic(IntPtr h);
        [DllImport(User)] internal static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport(User)] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport(User)] internal static extern bool IsWindow(IntPtr h);
        [DllImport(User)] internal static extern bool IsWindowEnabled(IntPtr h);
        [DllImport(User)] internal static extern IntPtr GetLastActivePopup(IntPtr h);
        [DllImport(User)] internal static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport(User)] internal static extern IntPtr GetShellWindow();
        [DllImport(User)] internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport(User,CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder t,int max);
        [DllImport(User,CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder t,int max);
        [DllImport(User,EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
        delegate bool EnumProc(IntPtr hwnd, IntPtr param);
        [DllImport(User)] static extern bool EnumWindows(EnumProc cb, IntPtr param);
        static IDesktop desktops;
        public static void Init() {
            try { desktops = (IDesktop)new DesktopManager(); } catch (COMException) {}
        }
        public static string ClassName(IntPtr h) {
            var t = new StringBuilder(256);
            GetClassName(h,t,t.Capacity);
            return t.ToString();
        }
        public static string Title(IntPtr h) {
            var t = new StringBuilder(1024);
            GetWindowText(h,t,t.Capacity);
            return t.ToString().Trim();
        }
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h,out long start,out long end,out long kernel,out long user);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h,uint flags,StringBuilder name,ref uint size);
        // Query only this PID. Process.ProcessName can enumerate all processes on .NET Framework.
        static long Start(uint pid, bool needName, out string app, out string program) {
            app = null;
            program=null;
            IntPtr handle=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (handle==IntPtr.Zero) return 0;
            try {
                long start,end,kernel,user;
                if (!GetProcessTimes(handle,out start,out end,out kernel,out user)) return 0;
                if (needName) {
                    uint n=1024;
                    var path=new StringBuilder((int)n);
                    if (QueryFullProcessImageName(handle,0,path,ref n)) {
                        string full=program=path.ToString();
                        app=full.Substring(full.LastIndexOf('\\')+1);
                        if (app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) app=app.Substring(0,app.Length-4);
                    }
                }
                return DateTime.FromFileTimeUtc(start).Ticks;
            } finally { CloseHandle(handle); }
        }
        public static bool Alive(Member m) {
            uint pid;
            if (GetWindowThreadProcessId(m.H,out pid) != m.Tid || pid != m.Pid || pid == 0 ||
                pid == OwnPid || ClassName(m.H) != m.Class) return false;
            string app,program;
            return m.Born == 0 || Start(pid,false,out app,out program) == m.Born;
        }
        public static bool Here(IntPtr h) {
            if (!IsWindowVisible(h)) return false;
            int cloak;
            if (DwmGetWindowAttribute(h,14,out cloak,4) == 0 && cloak != 0) return false;
            if (desktops != null) {
                try {
                    bool here;
                    if (desktops.IsWindowOnCurrentVirtualDesktop(h, out here) == 0 && !here) return false;
                } catch (COMException) {}
            }
            return true;
        }
        public static IntPtr MainWindow(IntPtr h) {
            // Normalize owned dialogs to their application, without merging distinct app windows.
            for (int i=0; i<12 && h!=IntPtr.Zero; i++) {
                if ((GetWindowLong(h,-20) & 0x40000) != 0) break;
                IntPtr owner = GetWindow(h,4);
                if (owner == IntPtr.Zero || !IsWindowVisible(owner)) break;
                h = owner;
            }
            return h;
        }
        public static Member Describe(IntPtr h) {
            uint pid;
            uint tid = GetWindowThreadProcessId(h,out pid);
            if (pid == OwnPid || pid == 0 || tid == 0 || h == GetShellWindow() || !Here(h)) return null;
            int ex = GetWindowLong(h,-20);
            if ((ex & (0x80 | 0x08000000)) != 0 || MainWindow(h) != h) return null;
            string cls = ClassName(h);
            if (cls == "" || cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow") return null;
            string title = Title(h);
            if (title.Length == 0) return null;
            string app,program;
            long born = Start(pid,true,out app,out program);
            if (String.IsNullOrEmpty(app)) app="PID "+pid;
            return new Member { Handle=h.ToInt64(), Tid=tid, Pid=pid, Class=cls, Born=born, App=app, Title=title, Program=program };
        }
        public static List<Member> Visible() {
            var found = new List<Member>();
            EnumWindows(delegate(IntPtr h,IntPtr unused) {
                Member m = Describe(h);
                if (m != null) found.Add(m);
                return true;
            },IntPtr.Zero);
            return found;
        }
        public static void Activate(Member m) {
            IntPtr h = m.H;
            if (IsIconic(h)) ShowWindowAsync(h,9);
            if (!IsWindowEnabled(h)) {
                IntPtr pop = GetLastActivePopup(h);
                if (pop != h && Here(pop) && MainWindow(pop) == h) h=pop;
            }
            SetForegroundWindow(h);
        }
    }
}
