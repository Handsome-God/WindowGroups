using System;
using System.Collections.Generic;
using System.Linq;

namespace WindowGroups {
    sealed class Bindings : IDisposable {
        // Retain the original four numeric mode identifiers for saved profiles.
        public const int DefaultMode=4;
        public static readonly string[] Modes = { "Alt + 数字", "Ctrl + Alt + 数字", "Ctrl + Alt + Shift + 数字", "Alt + Shift + 数字",
            "Alt + 反引号（推荐）", "Ctrl + Alt + 反引号" };
        static readonly uint[] Flags = { 1, 3, 7, 5, 1, 3 };
        public const int Quick=500;
        const int Launcher=-1, Temporary=600;
        const uint NoRepeat=0x4000;
#if WINDOWGROUPS_TEST
        // The user's tray app can own these shortcuts even on a separate test desktop.
        internal static uint Grave=0xC0, QuickKey=0x47;
#else
        const uint Grave=0xC0, QuickKey=0x47;
#endif
        readonly IntPtr hwnd;
        int mode=-1;
        readonly Dictionary<int,int> active = new Dictionary<int,int>();
        readonly Dictionary<int,int> digits = new Dictionary<int,int>();
        public bool QuickReady { get; private set; }
        public Bindings(IntPtr h, bool quick=true) {
            hwnd=h;
            EnableQuick(quick);
        }
        public void EnableQuick(bool enable) {
            if (enable==QuickReady) return;
            if (enable) QuickReady=Win.RegisterHotKey(hwnd,Quick,NoRepeat|7,QuickKey);
            else { Win.UnregisterHotKey(hwnd,Quick); QuickReady=false; }
        }
        public static bool Prefix(int m) { return m>=DefaultMode; }
        public static uint Modifiers(int m) { return Flags[m]; }
        public static string Shortcut(int m,int i) {
            return Prefix(m) ? Modes[m].Replace("（推荐）","")+"，再按 "+(i+1) : Modes[m].Replace("数字",(i+1).ToString());
        }
        static int Id(int m,int i) { return i==Launcher ? 400+m : 100+10*m+i; }
        public bool Ready(int i) { return active.ContainsKey(Prefix(mode) ? Launcher : i); }
        public bool IsLauncher(int id) { return Prefix(mode) && active.ContainsKey(Launcher) && active[Launcher]==id; }
        public int GroupFor(int id) {
            int index;
            if (digits.TryGetValue(id,out index)) return index;
            foreach (var entry in active) if (entry.Value==id) return entry.Key;
            return -1;
        }
        // Outside the preview, no numeric shortcut is claimed in the default mode.
        public string BeginChoices(IEnumerable<int> usable) {
            EndChoices();
            if (!Prefix(mode)) return "";
            var free=new List<string>();
            var busy=new List<string>();
            foreach (int i in usable) {
                int id=Temporary+i;
                if (Win.RegisterHotKey(hwnd,id,NoRepeat|Flags[mode],(uint)(0x31+i))) {
                    digits.Add(id,i);
                    free.Add((i+1).ToString());
                } else busy.Add((i+1).ToString());
            }
            string label=free.Count>0 ? "选组 "+String.Join(" ",free) : "";
            if (busy.Count>0) label+="  占用 "+String.Join(" ",busy);
            return label.Trim();
        }
        public void EndChoices() {
            foreach (int id in digits.Keys) Win.UnregisterHotKey(hwnd,id);
            digits.Clear();
        }
        public string Sync(int next,Group[] groups) {
            // Acquire a replacement before releasing the working binding. Never steal a busy key.
            var wanted=new List<int>();
            for (int i=0;i<groups.Length;i++) if (groups[i].Items.Count!=0) {
                if (Prefix(next)) { wanted.Add(Launcher); break; }
                wanted.Add(i);
            }
            var pending=new Dictionary<int,int>();
            var conflicts=new List<string>();
            foreach(int i in wanted) {
                if (mode==next && active.ContainsKey(i)) continue;
                int id=Id(next,i);
                if (Win.RegisterHotKey(hwnd,id,NoRepeat|Flags[next],i==Launcher ? Grave : (uint)(0x31+i))) pending.Add(i,id);
                else conflicts.Add(i==Launcher ? Modes[next].Replace("（推荐）","") : "组 "+(i+1));
            }
            string message=conflicts.Count==0 ? "" : String.Join("、",conflicts)+" 已被占用";
            if (conflicts.Count>0 && mode>=0 && mode!=next) {
                foreach(int id in pending.Values) Win.UnregisterHotKey(hwnd,id);
                return message+"，已保留原设置。";
            }
            if (mode!=next || wanted.Count==0) EndChoices();
            foreach(int i in active.Keys.ToArray()) {
                if (mode==next && wanted.Contains(i)) continue;
                Win.UnregisterHotKey(hwnd,active[i]);
                active.Remove(i);
            }
            foreach(var item in pending) active.Add(item.Key,item.Value);
            mode=next;
            return message.Length==0 ? "" : message+"，请更换组合。";
        }
        public void Dispose() {
            EndChoices();
            foreach(int id in active.Values) Win.UnregisterHotKey(hwnd,id);
            active.Clear();
            EnableQuick(false);
        }
    }
}
