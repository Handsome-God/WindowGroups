using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace WindowGroups {
    // Titles and paths are used in memory only. Recovery stores a digest, never the raw text.
    public sealed class Member {
        public long Handle;
        public uint Pid, Tid;
        public long Born;
        public string Class;
        [XmlIgnore] public IntPtr H { get { return new IntPtr(Handle); } }
        [XmlIgnore] public string Title, App, Program, Conversation;
        public bool Same(Member b) {
            return b != null && Handle == b.Handle && Pid == b.Pid && Tid == b.Tid &&
                Born == b.Born && Class == b.Class;
        }
    }

    public sealed class Group {
        public string Name = "";
        public List<Member> Items = new List<Member>();
        public long Last;
        public List<string> Order=new List<string>();
        public string LastId;
        public int Index(long h) { return Items.FindIndex(m => m.Handle == h); }
        public void Remove(long h) {
            Items.RemoveAll(m => m.Handle == h);
            if (Last == h) Last = 0;
        }
        public void Set(Member m, bool include) {
            if (!include) Remove(m.Handle);
            else if (Index(m.Handle) < 0) Items.Add(m);
        }
        // Use insertion order, never the system Z-order, for circular navigation.
        public Member Next(long foreground, Predicate<Member> eligible) {
            int at = Index(foreground);
            int first = at >= 0 ? at + 1 : Math.Max(0, Index(Last));
            for (int i = 0; i < Items.Count; ++i) {
                Member m = Items[(first + i) % Items.Count];
                if (eligible(m)) return m;
            }
            return null;
        }
    }

    public sealed class WindowAlias {
        public Member Window;
        public string Name;
    }

    public sealed partial class Settings {
        public List<WindowAlias> Aliases=new List<WindowAlias>();
        public string Alias(Member m) {
            var entry=Aliases.Find(a=>m.Same(a.Window));
            return entry==null ? "" : entry.Name;
        }
        public string Label(Member m) {
            string alias=Alias(m);
            return !String.IsNullOrWhiteSpace(alias) ? alias :
                (!String.IsNullOrWhiteSpace(m.Title) ? m.Title : "窗口 "+m.Handle.ToString("X"));
        }
        public void Rename(Member m,string value) {
            Aliases.RemoveAll(a=>a.Window.Handle==m.Handle);
            if (!String.IsNullOrWhiteSpace(value)) Aliases.Add(new WindowAlias { Window=m, Name=value.Trim() });
        }

        // Initial focus does not advance. Only a completed switch updates Recent and Last.
        public int Start(long active,Predicate<Member> available,out Member selected) {
            selected=null;
            if (Recent>=0 && Recent<Groups.Length) {
                var last=Groups[Recent];
                selected=last.Items.Find(w=>w.Handle==last.Last && available(w));
                if (selected!=null) return Recent;
            }
            foreach (int i in Enumerable.Range(0,Groups.Length)) {
                selected=Groups[i].Items.Find(w=>w.Handle==active && available(w));
                if (selected!=null) return i;
            }
            for (int i=0;i<Groups.Length;i++) {
                selected=Groups[i].Items.Find(available);
                if (selected!=null) return i;
            }
            return -1;
        }
        public int Mode=Bindings.DefaultMode;
        public int ShortcutVersion;
        public int Recent=-1;
        public bool QuickEnabled=true;
        public int Selected;
        public Group[] Groups;
        public static Settings Fresh() {
            return new Settings { ShortcutVersion=1, Groups = Enumerable.Range(1,9).Select(i => new Group()).ToArray() };
        }
        public string Name(int i) {
            string n = Groups[i].Name;
            return String.IsNullOrWhiteSpace(n) ? "项目 " + (i+1) : n.Trim();
        }
        static readonly XmlSerializer Format = new XmlSerializer(typeof(Settings));
        public static Settings Read(string path) {
            if (!File.Exists(path)) return Fresh();
            using (Stream s = File.OpenRead(path)) {
                var data = (Settings)Format.Deserialize(s);
                if (data.Groups == null || data.Groups.Length != 9 || data.Groups.Any(g => g == null || g.Items == null || g.Items.Contains(null)))
                    throw new InvalidDataException("分组数据不完整");
                if (data.Aliases==null) data.Aliases=new List<WindowAlias>();
                data.Aliases.RemoveAll(a=>a==null || a.Window==null || String.IsNullOrWhiteSpace(a.Name));
                if (data.Selected < 0 || data.Selected >= 9) data.Selected = 0;
                if (data.Mode<0 || data.Mode>=Bindings.Modes.Length || (data.ShortcutVersion==0 && data.Mode==0))
                    data.Mode=Bindings.DefaultMode;
                data.ShortcutVersion=1;
                if (data.Recent<0 || data.Recent>=9) data.Recent=-1;
                data.ValidateRecords();
                return data;
            }
        }
        public void Save(string path) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".new";
            using (Stream stream = File.Create(tmp)) Format.Serialize(stream, this);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
