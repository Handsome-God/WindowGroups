using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace WindowGroups {
    static class ChatNames {
        internal static bool IsChat(Member m) { return m!=null && IsChat(m.App); }
        internal static bool IsChat(string app) {
            return String.Equals(app,"ChatGPT",StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(app,"Codex",StringComparison.OrdinalIgnoreCase);
        }
        internal static string Clean(string title) {
            if (String.IsNullOrWhiteSpace(title) || title.Length>300 || title.Contains("\n")) return "";
            try { title=title.Normalize(NormalizationForm.FormKC); }
            catch(ArgumentException) { return ""; }
            title=Regex.Replace(title,@"[\u200b-\u200f\u202a-\u202e\u2066-\u2069]","").Trim();
            title=Regex.Replace(title,@"^ChatGPT\s+[-|–—]\s+|\s+[-|–—]\s+ChatGPT$","",RegexOptions.IgnoreCase);
            title=Regex.Replace(title,@"\s+"," ").Trim();
            return Regex.IsMatch(title,@"^(?:Codex|ChatGPT|OpenAI|ChatGPT Desktop|New chat|新聊天|新对话|临时聊天|Temporary Chat|index\.html|about:blank|Electron)$|://|\.{3}$",RegexOptions.IgnoreCase) ? "" : title;
        }
        internal sealed class Result {
            internal string Name="";
            internal bool Waiting;
        }
        sealed class Entry {
            internal Member Window;
            internal DateTime Next;
            internal Result Result=new Result();
        }
        static readonly Dictionary<long,Entry> cache=new Dictionary<long,Entry>();
        // Only inspect the Codex title bar when learning a new identity, looking for a
        // missing session or showing a user-requested preview. Never block the UI.
        internal static Result Inspect(Member m,bool refresh=false) {
            if (!IsChat(m)) return new Result();
            if (m.Conversation!=null) return new Result { Name=Clean(m.Conversation) };
            if (!CodexTitle.IsCodex(m)) return new Result { Name=Clean(m.Title) };
            lock (cache) {
                DateTime now=DateTime.UtcNow;
                Entry entry;
                if (!cache.TryGetValue(m.Handle,out entry) || !m.Same(entry.Window)) {
                    foreach (var expired in cache.Where(p=>!p.Value.Result.Waiting && p.Value.Next<now.AddMinutes(-1)).Select(p=>p.Key).ToArray())
                        cache.Remove(expired);
                    entry=new Entry { Window=m };
                    cache[m.Handle]=entry;
                }
                if (!entry.Result.Waiting && (refresh || now>=entry.Next)) {
                    if (Win.IsIconic(m.H)) return new Result();
                    entry.Result=new Result { Waiting=true };
                    ThreadPool.QueueUserWorkItem(delegate {
                        string title="";
                        try { title=CodexTitle.Read(m); }
                        catch (Exception) { /* Protected window or local OCR unavailable. Keep the saved record. */ }
                        lock(cache) {
                            entry.Result=new Result { Name=title };
                            entry.Next=DateTime.UtcNow.AddSeconds(title=="" ? 8 : 14);
                        }
                    });
                }
                return entry.Result;
            }
        }
    }
}
