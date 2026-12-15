using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.IO;

namespace WindowGroups {
    // A durable slot can survive a missing window. Its Bound value is a short-lived link,
    // not a program identifier. Group.Order stores slot IDs even while the app is closed.
    public sealed class SavedWindow {
        public string Id, App, Alias, Signature;
        public Member Bound;

        internal static string Fingerprint(Member m) {
            if (m==null || String.IsNullOrWhiteSpace(m.Program) || String.IsNullOrWhiteSpace(m.Title) ||
                String.IsNullOrWhiteSpace(m.Class)) return "";
            if (ChatNames.IsChat(m)) return ChatKey(ChatNames.Inspect(m).Name);
            string title;
            try { title=m.Title.Normalize(NormalizationForm.FormKC); }
            catch(ArgumentException) { return ""; }
            title=Regex.Replace(title,@"[\u200b-\u200f\u202a-\u202e\u2066-\u2069]","").Trim();
            title=Regex.Replace(title,@"^[*●•]\s*|\s*\*$","").Trim();
            string app=(m.App??"").ToLowerInvariant();
            if (app=="powerpnt" || app=="winword" || app=="excel" || m.Class=="PPTFrameClass") {
                title=Regex.Replace(title,@"\s*[\[(](只读|兼容模式|受保护的视图|read.only|compatibility mode|protected view)[\])]", "",RegexOptions.IgnoreCase);
                title=Regex.Replace(title,@"\s+[-–—]\s+(?:Microsoft\s+)?(?:PowerPoint|Word|Excel)$","",RegexOptions.IgnoreCase);
            }
            title=Regex.Replace(title,@"\s+"," ").Trim().ToUpperInvariant();
            if (title.Length==0 || Regex.IsMatch(title,@"^(新建标签页|新标签页|NEW TAB|INPRIVATE|无痕模式|空白页|ABOUT:BLANK|UNTITLED|无标题|未命名)(\s*[-–—].*)?$") ||
                Regex.IsMatch(title,@"^(演示文稿|PRESENTATION|文档|DOCUMENT|工作簿|BOOK)\s*\d+$")) return "";
            // Ignore changing editor tabs only when a VS Code workspace is explicitly present.
            if (app=="code" || app=="code - insiders") {
                var parts=Regex.Split(title,@"\s+[-–—]\s+");
                if (parts.Length>=3 && parts.Last().StartsWith("VISUAL STUDIO CODE"))
                    title="WORKSPACE "+parts[parts.Length-2];
            }
            string key=m.Program.Trim().ToUpperInvariant()+"\n"+m.Class.ToUpperInvariant()+"\n"+title;
            return Digest(key);
        }
        internal static string ChatKey(string name) {
            string cleaned=ChatNames.Clean(name);
            return cleaned=="" ? "" : Digest("ChatGPT Desktop\nconversation\n"+cleaned.ToUpperInvariant());
        }
        static string Digest(string key) {
            using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(key)));
        }
        internal bool Learn(Member m,bool replace) {
            // Keep an identified conversation stable while the user visits another chat.
            if (!replace && ChatNames.IsChat(m) && !String.IsNullOrEmpty(Signature)) return false;
            string signature=Fingerprint(m);
            string app=String.IsNullOrEmpty(m.App) ? (m.Class??"窗口") : m.App;
            bool changed=false;
            if (App!=app && (!String.IsNullOrEmpty(m.App) || String.IsNullOrEmpty(App))) { App=app; changed=true; }
            if ((replace || signature.Length>0) && Signature!=signature) { Signature=signature; changed=true; }
            return changed;
        }
    }

    public sealed partial class Settings {
        public List<SavedWindow> Saved=new List<SavedWindow>();
        internal int PendingCount { get { return Saved.Count(r=>r.Bound==null); } }
        internal void ValidateRecords() {
            if (Saved==null) Saved=new List<SavedWindow>();
            if (Saved.Any(r=>r==null || String.IsNullOrWhiteSpace(r.Id)) || Saved.Select(r=>r.Id).Distinct().Count()!=Saved.Count)
                throw new InvalidDataException("保存的窗口标识重复或缺失。");
            foreach (var g in Groups) {
                if (g.Order==null) g.Order=new List<string>();
                g.Order=g.Order.Where(id=>Saved.Any(r=>r.Id==id)).Distinct().ToList();
                if (!g.Order.Contains(g.LastId)) g.LastId=null;
            }
        }
        public SavedWindow RecordFor(Member m) {
            return m==null ? null : Saved.Find(r=>m.Same(r.Bound));
        }

        // Called BEFORE pruning, and directly after a deliberate membership or name change.
        // Missing windows have null Bound and are never dropped by synchronizing live rows.
        internal bool Capture(List<Member> visible) {
            bool changed=false;
            foreach(var m in Groups.SelectMany(g=>g.Items).Concat(Aliases.Select(a=>a.Window))) {
                if (RecordFor(m)!=null) continue;
                Saved.Add(new SavedWindow { Id=Guid.NewGuid().ToString("N"), Bound=m });
                changed=true;
            }
            foreach (var g in Groups) foreach(var w in g.Items) {
                string id=RecordFor(w).Id;
                if (!g.Order.Contains(id)) { g.Order.Add(id); changed=true; }
            }
            var learning=new Dictionary<SavedWindow,ChatNames.Result>();
            foreach(var record in Saved.ToArray()) {
                var m=record.Bound;
                if (m==null) continue;
                string alias=Alias(m);
                if (record.Alias!=alias) { record.Alias=alias; changed=true; }
                bool used=false;
                foreach (var group in Groups) {
                    if (group.Items.Any(w=>w.Same(m))) {
                        used=true;
                        if (group.Last==m.Handle && group.LastId!=record.Id) { group.LastId=record.Id; changed=true; }
                    } else if (group.Order.Remove(record.Id)) {
                        if (group.LastId==record.Id) group.LastId=null;
                        changed=true;
                    }
                }
                if (!used && String.IsNullOrEmpty(alias)) { Saved.Remove(record); changed=true; continue; }
                Member live=visible==null ? null : visible.Find(w=>w.Same(m));
                if (live==null && record.Signature==null) {
                    live=m;
                    if (String.IsNullOrEmpty(m.Program) && Win.Alive(m)) live=Win.Describe(m.H)??m;
                }
                if (live!=null) {
                    m.App=live.App; m.Program=live.Program; m.Title=live.Title;
                    if (ChatNames.IsChat(live) && String.IsNullOrEmpty(record.Signature)) {
                        if (record.App!=live.App) { record.App=live.App; changed=true; }
                        if (record.Signature==null) { record.Signature=""; changed=true; }
                        learning[record]=ChatNames.Inspect(live);
                    } else if (record.Learn(live,record.Signature==null)) changed=true;
                }
            }
            // Never pin a name shared by two windows during the initial learning pass.
            if (!learning.Values.Any(r=>r.Waiting)) {
                foreach (var set in learning.GroupBy(p=>SavedWindow.ChatKey(p.Value.Name))) {
                    if (set.Key=="" || set.Count()!=1 || Saved.Any(r=>r.Signature==set.Key)) continue;
                    set.First().Key.Signature=set.Key; changed=true;
                }
            }
            return changed;
        }

        internal bool DetachClosed(Predicate<Member> alive) {
            bool changed=false;
            foreach(var record in Saved) {
                if (record.Bound==null || alive(record.Bound)) continue;
                var old=record.Bound;
                foreach(var group in Groups) {
                    if (group.Items.Any(w=>w.Same(old))) group.Remove(old.Handle);
                }
                Aliases.RemoveAll(a=>a.Window.Same(old));
                record.Bound=null;
                changed=true;
            }
            return changed;
        }
        public bool Attach(SavedWindow record,Member m,bool automatic=false) {
            if (record==null || !Saved.Contains(record) || record.Bound!=null || m==null ||
                RecordFor(m)!=null || Saved.Any(r=>r.Bound!=null && r.Bound.Handle==m.Handle)) return false;
            record.Bound=m;
            // Automatic restore already has an exact key. An unavailable preview must
            // not erase a saved session key on a manual association either.
            if (!automatic) record.Learn(m,!ChatNames.IsChat(m) || String.IsNullOrEmpty(record.Signature));
            foreach(var group in Groups) {
                int slot=group.Order.IndexOf(record.Id);
                if (slot<0) continue;
                int pos=group.Items.FindIndex(w=>{
                    SavedWindow known=RecordFor(w);
                    return known!=null && group.Order.IndexOf(known.Id)>slot;
                });
                group.Items.Insert(pos<0 ? group.Items.Count : pos,m);
                if (group.LastId==record.Id) group.Last=m.Handle;
            }
            if (!String.IsNullOrWhiteSpace(record.Alias)) Rename(m,record.Alias);
            return true;
        }
        internal int Restore(List<Member> visible) {
            if (PendingCount==0) return 0;
            bool pendingChats=Saved.Any(r=>r.Bound==null && ChatNames.IsChat(r.App) && !String.IsNullOrEmpty(r.Signature));
            if (pendingChats) {
                var results=visible.Where(m=>ChatNames.IsChat(m)).Select(m=>ChatNames.Inspect(m)).ToList();
                if (results.Any(r=>r.Waiting)) pendingChats=false;
            }
            var matches=visible.Where(w=>pendingChats || !ChatNames.IsChat(w))
                .GroupBy(SavedWindow.Fingerprint).Where(g=>g.Key.Length>0 && g.Count()==1)
                .ToDictionary(g=>g.Key,g=>g.First());
            int count=0;
            // Ambiguity in either direction leaves the record for explicit linking.
            foreach(var record in Saved.Where(r=>r.Bound==null && !String.IsNullOrEmpty(r.Signature)).ToArray()) {
                Member m;
                if (Saved.Count(r=>r.Signature==record.Signature)!=1 || !matches.TryGetValue(record.Signature,out m)) continue;
                if (Attach(record,m,true)) count++;
            }
            return count;
        }
        public void Forget(SavedWindow record) {
            if (record==null || !Saved.Remove(record)) return;
            foreach (var group in Groups) {
                if (record.Bound!=null && group.Items.Any(m=>m.Same(record.Bound))) group.Remove(record.Bound.Handle);
                group.Order.Remove(record.Id);
                if (group.LastId==record.Id) group.LastId=null;
            }
            if (record.Bound!=null) Aliases.RemoveAll(a=>a.Window.Same(record.Bound));
        }
    }
}
