using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Diagnostics;

namespace WindowGroups {
    static class Checks {
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr sec);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr h);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desk);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr wp,IntPtr lp);
        static int count;
        static string root;
        static string desk;
        static void Assert(bool ok,string msg) {
            if (!ok) throw new Exception("FAIL: "+msg);
            Console.WriteLine("OK "+(++count)+" "+msg);
        }
        static void Pump(int ms) {
            Stopwatch sw=Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(10); } while (sw.ElapsedMilliseconds<ms);
        }
        static T Field<T>(object o,string name) {
            return (T)o.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);
        }
        static void Draw(Form form,string file) {
            using(var bmp=new Bitmap(form.Width,form.Height)) {
                form.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));
                bmp.Save(Path.Combine(root,file));
            }
        }
        static void Unit() {
            Assert(LiveImage.PropertySize==48,"DWM native layout is 48 bytes");
            Assert(LiveImage.Fit(new Rectangle(420,70,300,190),new Size(170,120))==new Rectangle(485,105,170,120),"small source stays centered at native size");
            Assert(LiveImage.Fit(new Rectangle(20,30,200,100),new Size(600,600))==new Rectangle(70,30,100,100),"portrait aspect-fit centered");
            Assert(LiveImage.Fit(new Rectangle(0,0,300,250),new Size(600,200))==new Rectangle(0,75,300,100),"wide aspect-fit centered");
            var prefs=Settings.Fresh();
            var old=new Member { Handle=5, Born=10, Title="Sensitive system title" };
            var renewed=new Member { Handle=5, Born=11, Title="New window" };
            prefs.Rename(old,"  实验图 A  ");
            Assert(prefs.Label(old)=="实验图 A" && prefs.Label(renewed)=="New window","alias is bound to full live window identity");
            string aliases=Path.Combine(root,"alias.xml");
            prefs.Save(aliases);
            var reopened=Settings.Read(aliases);
            Assert(reopened.Label(old)=="实验图 A" && !File.ReadAllText(aliases).Contains(old.Title),"only custom alias persists");
            old.Title="Changed title";
            Assert(reopened.Label(old)=="实验图 A","system title change retains alias");
            reopened.Rename(old," ");
            Assert(reopened.Label(old)==old.Title && reopened.Aliases.Count==0,"empty alias reverts to live title");
            var a = new Member { Handle=1,Title="Private title",Pid=1234,Born=33 };
            var b = new Member { Handle=2 };
            var c = new Member { Handle=3 };
            var data=Settings.Fresh();
            var g=data.Groups[0];
            g.Set(a,true); g.Set(b,true); g.Set(c,true); g.Set(a,true);
            Assert(g.Items.Count==3,"idempotent membership");
            Member initial;
            data.Recent=0; g.Last=2;
            Assert(data.Start(1,x=>true,out initial)==0 && initial==b,"last selection precedes active window");
            Assert(data.Start(1,x=>x!=b,out initial)==0 && initial==a,"ineligible last selection falls back to exact foreground");
            Assert(data.Start(0,x=>false,out initial)<0 && initial==null,"no eligible windows");
            g.Last=0;
            Assert(g.Next(1,m=>true)==b && g.Next(2,m=>true)==c && g.Next(3,m=>true)==a,"stable A B C wrap");
            g.Last=2;
            Assert(g.Next(125,m=>true)==b,"resume when outside group");
            Assert(g.Next(1,m=>m!=b)==c && g.Next(3,m=>false)==null,"skip unavailable windows");
            var other=data.Groups[1];
            other.Set(a,true);
            g.Remove(1);
            Assert(other.Next(2,m=>true)==a && g.Index(1)==-1,"shared window, independent removal");
            g.Remove(2); g.Remove(3);
            Assert(g.Next(1,m=>true)==null && g.Last==0,"empty group");
            data.Groups[0].Name="中文组 & project";
            string path=Path.Combine(root,"sample.xml");
            data.Save(path);
            data.Save(path);
            Settings read=Settings.Read(path);
            Assert(read.Name(0)==data.Groups[0].Name && read.Groups[1].Items[0].Same(a),"atomic save and load");
            Assert(!File.ReadAllText(path).Contains("Private title"),"window title stays out of config");
            Assert(read.Mode==4,"new default is Alt + grave");
            data.Mode=0; data.ShortcutVersion=0; data.Save(path);
            read=Settings.Read(path);
            Assert(read.Mode==4 && read.Groups[1].Items[0].Same(a),"legacy default migrates and keeps group");
            data.ShortcutVersion=1; data.Save(path);
            Assert(Settings.Read(path).Mode==0,"explicit direct Alt + digit setting persists");
            data.Mode=2; data.ShortcutVersion=0; data.Save(path);
            Assert(Settings.Read(path).Mode==2,"legacy nondefault preserved");
        }
        static Member Deck(long handle,string title) {
            return new Member { Handle=handle, Born=handle*10, Pid=(uint)handle, Tid=(uint)handle+234, Class="PPTFrameClass",
                App="POWERPNT", Program=@"C:\Apps\Office\POWERPNT.EXE", Title=title };
        }
        static void Persistence() {
            string store=Path.Combine(root,"recovery.xml");
            var cfg=Settings.Fresh();
            var a=Deck(1,"Alpha quarterly report.pptx - PowerPoint");
            var b=Deck(2,"Beta controls.pptx - PowerPoint");
            var c=Deck(3,"Gamma trial.pptx - PowerPoint");
            cfg.Groups[0].Set(a,true); cfg.Groups[0].Set(b,true); cfg.Groups[0].Set(c,true);
            cfg.Groups[2].Set(c,true); cfg.Groups[2].Set(b,true);
            cfg.Rename(b,"图表初稿"); cfg.Recent=2; cfg.Groups[2].Last=b.Handle;
            cfg.Capture(new List<Member>{a,b,c});
            cfg.Save(store);
            Assert(!File.ReadAllText(store).Contains("Alpha quarterly") && !File.ReadAllText(store).Contains(a.Program),"no raw path or title persisted");
            cfg=Settings.Read(store);
            cfg.Capture(null);
            cfg.DetachClosed(x=>false);
            cfg.Capture(null);
            cfg.Save(store);
            cfg=Settings.Read(store);
            Assert(cfg.Saved.Count==3 && cfg.PendingCount==3 && cfg.Groups.All(g=>g.Items.Count==0),"offline reboot keeps all three slots");
            Assert(cfg.Restore(new List<Member>())==0,"empty desktop keeps slots dormant");
            var na=Deck(100,"Alpha quarterly report.pptx - PowerPoint");
            var nb=Deck(101,"Beta controls.pptx [只读] - PowerPoint");
            var nc=Deck(102,"Gamma trial.pptx - PowerPoint");
            var other=Deck(103,"another unrelated.pptx - PowerPoint");
            Assert(cfg.Restore(new List<Member>{other})==0,"unrelated presentation cannot inherit a slot");
            Assert(cfg.Restore(new List<Member>{nc})==1 && cfg.Restore(new List<Member>{nb})==1 &&
                cfg.Restore(new List<Member>{na})==1,"delayed opening in reverse order with new process identities");
            Assert(cfg.Groups[0].Items.SequenceEqual(new[]{na,nb,nc}) && cfg.Groups[2].Items.SequenceEqual(new[]{nc,nb}),
                "restore multiple groups in independent order");
            Assert(cfg.Label(nb)=="图表初稿" && cfg.Groups[2].Last==nb.Handle && cfg.Recent==2,"restore alias and selection");
            Assert(cfg.Restore(new List<Member>{na,nb,nc})==0 && cfg.Saved.Count==3,"repeated enumeration is idempotent");
            cfg.Groups[0].Remove(nb.Handle); cfg.Capture(null);
            cfg.DetachClosed(m=>!m.Same(nb));
            var copy=Deck(104,nb.Title);
            Assert(cfg.Restore(new List<Member>{nb,copy})==0,"two candidates remain pending");
            var rec=cfg.Saved.Find(x=>x.Bound==null);
            Assert(!cfg.Attach(rec,na) && cfg.Attach(rec,copy) && cfg.Label(copy)=="图表初稿","manual linking respects occupied windows");
            Assert(cfg.Groups[0].Index(copy.Handle)<0 && cfg.Groups[2].Index(copy.Handle)>=0,"explicit removal stays removed");
            cfg.Forget(rec);
            Assert(cfg.Alias(copy)=="" && cfg.Saved.Count==2 && cfg.Groups[2].Index(copy.Handle)<0,"forget drops membership and alias");
            var collision=Settings.Fresh();
            collision.Groups[0].Set(nb,true); collision.Groups[1].Set(copy,true);
            collision.Capture(null); collision.DetachClosed(x=>false);
            Assert(collision.Restore(new List<Member>{Deck(200,nb.Title)})==0,"two old records for one title do not collide");
            Assert(SavedWindow.Fingerprint(Deck(300,"演示文稿1 - PowerPoint"))=="" &&
                   SavedWindow.Fingerprint(Deck(301,"New Tab - Google Chrome"))=="","generic titles not auto-linked");
            var x2=Deck(1001,na.Title); x2.Program=@"D:\other\POWERPNT.exe";
            Assert(SavedWindow.Fingerprint(na)!=SavedWindow.Fingerprint(x2),"different programs do not share identities");
            var justAlias=Settings.Fresh();
            justAlias.Rename(na,"独立名称"); justAlias.Capture(null); justAlias.DetachClosed(x=>false);
            Assert(justAlias.Restore(new List<Member>{a})==1 && justAlias.Alias(a)=="独立名称","alias-only record also survives reopening");
        }
        static Member Chat(long handle,string name) {
            return new Member { Handle=handle, Pid=88, Tid=55, Born=handle*12, App="ChatGPT",
                Program=@"C:\Apps\OpenAI.Codex_1\app\ChatGPT.exe", Class="Chrome_WidgetWin_1",
                Title="Codex", Conversation=name };
        }
        static void ConversationChecks() {
            string store=Path.Combine(root,"chats.xml");
            var cfg=Settings.Fresh();
            Member a=Chat(211,"研究进度讨论"),b=Chat(212,"分析方法"),c=Chat(213,"图表校对");
            cfg.Groups[1].Set(a,true); cfg.Groups[1].Set(b,true); cfg.Groups[4].Set(c,true);
            cfg.Rename(a,"规划"); cfg.Rename(b,"实现"); cfg.Rename(c,"画图");
            cfg.Groups[1].Last=b.Handle; cfg.Recent=1;
            cfg.Capture(new List<Member>{a,b,c});
            Assert(cfg.Saved.Select(r=>r.Signature).Distinct().Count()==3,"three identical captions resolved by conversation name");
            a.Conversation="临时查看的其他会话";
            cfg.Capture(new List<Member>{a,b,c});
            Assert(cfg.RecordFor(a).Signature==SavedWindow.ChatKey("研究进度讨论"),"temporary chat visit cannot overwrite a profile");
            cfg.DetachClosed(m=>false);
            cfg.Save(store);
            Assert(!File.ReadAllText(store).Contains(b.Conversation),"chat titles are not serialized");
            cfg=Settings.Read(store);
            Member x=Chat(314,"研究进度讨论"),y=Chat(313,"分析方法"),z=Chat(312,"图表校对");
            x.Program=@"D:\WindowsApps\OpenAI.Codex_2\app\ChatGPT.exe";
            Assert(cfg.Restore(new List<Member>{Chat(500,"Codex"),Chat(501,"新聊天"),Chat(502,""),Chat(503,"图表校对…")})==0,
                "generic, unavailable or clipped chat names do not match");
            Assert(cfg.Restore(new List<Member>{Chat(310,"分析方法"),y})==0,"duplicate conversation is not guessed");
            Assert(cfg.Restore(new List<Member>{z,y,x})==3 && cfg.Groups[1].Items.SequenceEqual(new[]{x,y})
                && cfg.Groups[1].Last==y.Handle && cfg.Alias(z)=="画图" && cfg.Alias(x)=="规划",
                "restart in reverse order and changed application version keep names, order and selection");
            cfg.DetachClosed(m=>!m.Same(x));
            var pending=cfg.Saved.Single(r=>r.Bound==null);
            string prior=pending.Signature;
            Assert(cfg.Attach(pending,Chat(600,"")) && pending.Signature==prior,"explicit link to unavailable chat preserves match key");
            var same=Settings.Fresh();
            Member first=Chat(320,"相同会话"),second=Chat(321,"相同会话");
            same.Groups[0].Set(first,true); same.Groups[1].Set(second,true);
            var both=new List<Member>{first,second};
            same.Capture(both);
            Assert(same.Saved.All(r=>String.IsNullOrEmpty(r.Signature)) && !same.Capture(both),"simultaneously opened duplicate titles stay unlearned without repeated writes");
            second.Conversation="另一会话";
            Assert(same.Capture(both) && same.Saved.All(r=>!String.IsNullOrEmpty(r.Signature)),"distinct titles are learned after ambiguity resolves");
        }
        static void RunFixtures() {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Form[] forms=new Form[4];
            string[] titles={"论文 · 方法部分","数据分析 · 工作簿","文献阅读 · 浏览器","实验记录 · 项目二"};
            for (int i=0;i<forms.Length;i++) {
                forms[i]=new Form { Text=titles[i],ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                    Location=new Point(50+i*40,80),Size=new Size(310,210) };
                forms[i].Show();
            }
            File.WriteAllLines(Path.Combine(root,"handles"),forms.Select(f=>f.Handle.ToInt64().ToString()));
            bool reopened=false;
            for(int t=0;t<1500 && !File.Exists(Path.Combine(root,"done")); t++) {
                if (!reopened && File.Exists(Path.Combine(root,"reopen"))) {
                    forms[1]=new Form { Text=titles[1],ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                        Location=new Point(95,80),Size=new Size(310,210) };
                    forms[1].Show(); reopened=true;
                    File.WriteAllText(Path.Combine(root,"newh"),forms[1].Handle.ToInt64().ToString());
                }
                Pump(45);
            }
            foreach (var f in forms) f.Dispose();
        }
        static void UI() {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string hfile=Path.Combine(root,"handles");
            for(int t=0;t<120 && !File.Exists(hfile);t++) Thread.Sleep(50);
            Thread.Sleep(75);
            var hwnd=File.ReadAllLines(hfile).Select(s=>new IntPtr(long.Parse(s))).ToArray();
            Member[] m=hwnd.Select(h=>Win.Describe(h)).ToArray();
            Assert(m.Length==4 && m.All(w=>w!=null),"enumerate four independent real top-level test windows");
            Assert(m.Select(w=>w.Handle).Distinct().Count()==4 && m.Select(w=>w.Pid).Distinct().Count()==1,"same process, four independent identities");
            Assert(Win.Alive(m[0]) && !Win.Alive(new Member { Handle=m[0].Handle, Class=m[0].Class, Tid=m[0].Tid, Pid=m[0].Pid, Born=1 }),"reject reused process identity");
            using (Form f=new Form()) {
                IntPtr h=f.Handle;
                var test=Settings.Fresh();
                var groups=test.Groups;
                // Prefer the shipping combinations. Never stop the user's app for a test.
                if (Win.RegisterHotKey(h,799,7,Bindings.QuickKey)) Win.UnregisterHotKey(h,799);
                else {
                    using (var conflict=new Bindings(h)) Assert(!conflict.QuickReady,"respect existing quick shortcut");
                    Bindings.QuickKey=(uint)Keys.F24;
                    Console.WriteLine("Quick grouping test uses Ctrl+Alt+Shift+F24 because G is busy");
                }
                if (Win.RegisterHotKey(h,800,1,Bindings.Grave)) Win.UnregisterHotKey(h,800);
                else {
                    Bindings.Grave=(uint)Keys.F23;
                    Console.WriteLine("Launcher test uses Alt+F23 because the grave shortcut is busy");
                }
                using (Bindings bind=new Bindings(h)) {
                    Assert(bind.QuickReady,"acquire quick grouping for the release test");
                    Assert(bind.Sync(0,groups)=="" && !bind.Ready(0),"empty groups do not claim digits");
                    groups[0].Set(m[0],true); groups[1].Set(m[1],true);
                    Assert(bind.Sync(0,groups)=="" && bind.Ready(0) && bind.Ready(1),"register global hotkeys for nonempty groups");
                    Assert(Win.RegisterHotKey(h,801,3,0x32),"set up deliberate test conflict");
                    Assert(bind.Sync(1,groups)!="" && bind.GroupFor(100)==0 && bind.GroupFor(111)<0,"conflict preserves previous shortcuts");
                    Assert(Win.RegisterHotKey(h,802,3,0x31),"partially acquired shortcut rolled back");
                    Win.UnregisterHotKey(h,801); Win.UnregisterHotKey(h,802);
                    Assert(bind.Sync(1,groups)=="" && bind.GroupFor(111)==1,"rebind after conflict");
                    groups[1].Remove(m[1].Handle);
                    Assert(bind.Sync(1,groups)=="" && !bind.Ready(1),"last removal releases digit");
                    Assert(Win.RegisterHotKey(h,810,1,Bindings.Grave),"simulate prefix shortcut in use");
                    Assert(bind.Sync(4,groups)!="" && bind.GroupFor(110)==0,"retain direct shortcut if prefix is busy");
                    Assert(bind.Sync(5,groups)=="" && bind.IsLauncher(405),"Ctrl Alt grave fallback option");
                    Win.UnregisterHotKey(h,810);
                    Assert(bind.Sync(4,groups)=="" && bind.IsLauncher(404),"Alt grave available after release");
                    Assert(Win.RegisterHotKey(h,811,1,0x31),"idle prefix mode leaves Alt 1 free");
                    string label=bind.BeginChoices(new[]{0,1});
                    Assert(label.Contains("占用 1") && bind.GroupFor(600)==-1 && bind.GroupFor(601)==1,"occupied number skipped with warning");
                    bind.EndChoices();
                    Assert(Win.RegisterHotKey(h,812,1,0x32),"temporary choices released");
                    Win.UnregisterHotKey(h,811); Win.UnregisterHotKey(h,812);
                    groups[0].Remove(m[0].Handle);
                    Assert(bind.Sync(4,groups)=="" && Win.RegisterHotKey(h,813,1,Bindings.Grave),"empty group releases launcher");
                    Win.UnregisterHotKey(h,813);
                    bind.EnableQuick(false);
                    Assert(Win.RegisterHotKey(h,814,7,Bindings.QuickKey),"quick grouping can be disabled");
                    Win.UnregisterHotKey(h,814);
                }
                Assert(Win.RegisterHotKey(h,803,3,0x31),"exit releases hotkeys");
                Win.UnregisterHotKey(h,803);
            }
            var demo=Win.Describe(hwnd[0]);
            demo.App="ChatGPT"; demo.Conversation="测试会话 · 项目进展";
            using (var dialog=new AliasDialog(demo,"研究进度",1,null)) {
                dialog.Show(); Pump(350);
                var title=Field<TextBox>(dialog,"session");
                var update=Field<CheckBox>(dialog,"useSession");
                Assert(title.Text==demo.Conversation && dialog.MatchKey=="","recognition candidate stays separate from alias");
                update.Checked=true;
                Assert(dialog.MatchKey==SavedWindow.ChatKey(demo.Conversation) && dialog.Value=="研究进度","confirming title does not change alias");
                Draw(dialog,"session.png");
                dialog.Close();
            }
            // Give two private fixture windows the same real title. The preview re-reads it from Win32.
            Action<string> setFixtureTitle=delegate(string title) {
                IntPtr text=Marshal.StringToHGlobalUni(title);
                try { SendMessage(hwnd[1],0x000C,IntPtr.Zero,text); } // WM_SETTEXT
                finally { Marshal.FreeHGlobal(text); }
            };
            try {
                setFixtureTitle(m[0].Title);
                var candidates=hwnd.Take(3).Select(h=>Win.Describe(h)).ToList();
                Assert(candidates[0].Title==candidates[1].Title && candidates[0].H!=candidates[1].H,
                    "private memory fixtures have identical live titles but different HWNDs");
                var links=Settings.Fresh();
                foreach (var w in candidates) links.Groups[2].Set(w,true);
                links.Groups[5].Set(candidates[0],true);
                links.Rename(candidates[0],"定稿窗口");
                links.Rename(candidates[1],"校对窗口");
                links.Capture(candidates);
                var firstSlot=links.RecordFor(candidates[0]);
                var secondSlot=links.RecordFor(candidates[1]);
                var occupied=links.RecordFor(candidates[2]);
                links.DetachClosed(w=>w.Same(candidates[2]));
                Assert(links.Restore(candidates)==0 && links.PendingCount==2,"matching titles require manual recovery");
                using (var recovery=new MemoryDialog(links,candidates)) {
                    recovery.Show(); Pump(80);
                    var choices=Field<ComboBox>(recovery,"targets");
                    var linkButton=Field<Button>(recovery,"attach");
                    var thumbnails=Field<PreviewGrid>(recovery,"preview");
                    var slots=Field<ListView>(recovery,"records");
                    var cards=Field<List<PreviewCard>>(thumbnails,"cards");
                    Assert(choices.Items.Count==2 && choices.SelectedIndex==-1 && !linkButton.Enabled &&
                        !recovery.Changed && thumbnails.Total==0,"pending record excludes occupied window and requires explicit choice");
                    choices.SelectedIndex=0; Pump(35);
                    Assert(linkButton.Enabled && thumbnails.Visible && cards.Count==1 && cards[0].Window.H==hwnd[0] &&
                        cards[0].Title.StartsWith("01") && firstSlot.Bound==null,"candidate 01 previews the first HWND without linking");
                    choices.SelectedIndex=1; Pump(35);
                    Assert(cards.Count==1 && cards[0].Window.H==hwnd[1] && cards[0].Title.StartsWith("02") &&
                        cards[0].Window.Title==candidates[0].Title && !recovery.Changed && links.PendingCount==2,
                        "candidate 02 switches the live preview by HWND despite identical titles");
                    Draw(recovery,"memory-link.png");
                    linkButton.PerformClick(); Pump(60);
                    Assert(recovery.Changed && links.PendingCount==1 && firstSlot.Bound.Same(candidates[1]) &&
                        links.Alias(candidates[1])=="定稿窗口" && links.Groups[5].Items.Single().H==hwnd[1] &&
                        links.Groups[2].Items.Select(w=>w.H).SequenceEqual(new[]{hwnd[1],hwnd[2]}),
                        "explicit link restores the chosen HWND, alias and positions in both groups");
                    Assert(!linkButton.Enabled && !choices.Enabled && cards.Count==1 && cards[0].Window.H==hwnd[1] &&
                        cards[0].Title=="定稿窗口","linked record previews its live window with saved alias");
                    slots.SelectedIndices.Clear();
                    slots.Items.Cast<ListViewItem>().Single(x=>x.Tag==secondSlot).Selected=true;
                    Pump(35);
                    Assert(choices.Items.Count==1 && !linkButton.Enabled && cards.Count==0 &&
                        !links.Attach(secondSlot,candidates[1]) && links.RecordFor(candidates[1])==firstSlot,
                        "switching pending records clears stale previews and rejects duplicate association");
                    choices.SelectedIndex=0;
                    Assert(cards.Single().Window.H==hwnd[0],"only the remaining unoccupied window can be previewed");
                    linkButton.PerformClick(); Pump(50);
                    Assert(links.PendingCount==0 && links.Saved.Count==3 && links.RecordFor(candidates[2])==occupied &&
                        links.Alias(candidates[1])=="定稿窗口" && links.Alias(candidates[0])=="校对窗口" &&
                        links.Groups[2].Items.Select(w=>w.H).SequenceEqual(new[]{hwnd[1],hwnd[0],hwnd[2]}),
                        "second link retains both distinct aliases and never overwrites the occupied slot");
                    recovery.Close();
                    Assert(thumbnails.ActiveImages==0,"closing memory dialog releases live preview resources");
                }
            } finally { setFixtureTitle(m[1].Title); }
            Assert(Win.Title(hwnd[1])==m[1].Title,"restore original private fixture title for subsequent tests");
            var cfg=Settings.Fresh();
            cfg.Groups[0].Name="论文写作";
            cfg.Groups[1].Name="实验分析";
            cfg.Groups[1].Set(m[3],true);
            IntPtr focused=IntPtr.Zero;
            bool success=true, held=false;
            var requested=new List<IntPtr>();
            using (Manager panel=new Manager(cfg,Path.Combine(root,"ui.xml"),delegate { return focused; },delegate(Member target) {
                requested.Add(target.H);
                if (success) { Win.Activate(target); focused=target.H; }
            },delegate { return held; })) {
                panel.Show(); Pump(120);
                var list=Field<ListView>(panel,"list");
                Assert(list.Items.Count==4,"UI excludes own windows");
                var gallery=Field<PreviewGrid>(panel,"gallery");
                var picker=Field<SwitchView>(panel,"selector");
                Assert(gallery.Visible && !list.Visible && gallery.Total==4,"gallery is the default with all four windows");
                Console.WriteLine("Gallery slots="+gallery.Slots+" DWM active="+gallery.ActiveImages);
                foreach (var w in m.Take(3)) {
                    int row=list.Items.Cast<ListViewItem>().First(r=>((Member)r.Tag).Handle==w.Handle).Index;
                    gallery.Choose(row);
                }
                Pump(80);
                Assert(cfg.Groups[0].Items.Count==3,"check boxes bind each window");
                int editIndex=list.Items.Cast<ListViewItem>().First(r=>((Member)r.Tag).H==hwnd[1]).Index;
                using(var saveName=new System.Windows.Forms.Timer { Interval=90 }) {
                    saveName.Tick+=delegate {
                        var dialog=Application.OpenForms.OfType<AliasDialog>().FirstOrDefault();
                        if (dialog==null) return;
                        saveName.Stop();
                        Field<TextBox>(dialog,"input").Text="实验数据汇总";
                        Draw(dialog,"rename.png");
                        ((Button)dialog.AcceptButton).PerformClick();
                    };
                    saveName.Start();
                    gallery.RenameWindow(editIndex);
                }
                Assert(cfg.Label(m[1])=="实验数据汇总" && cfg.Groups[0].Items.Count==3,"rename dialog saves without toggling membership");
                Assert(Win.Title(hwnd[1])==m[1].Title && Settings.Read(Path.Combine(root,"ui.xml")).Alias(m[1])=="实验数据汇总","app title untouched, alias saved");
                Assert(gallery.CardTitle(1)=="实验数据汇总","renamed card title");
                using (var bmp=new Bitmap(panel.Width,panel.Height)) {
                    panel.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));
                    bmp.Save(Path.Combine(root,"preview.png"));
                }
                Field<Button>(panel,"view").PerformClick(); Pump(80);
                Assert(list.Visible && gallery.ActiveImages==0,"list view releases thumbnails");
                Field<Button>(panel,"view").PerformClick(); Pump(80);
                Assert(gallery.Visible && gallery.Total==4,"switch gallery back");
                var search=Field<TextBox>(panel,"filter");
                search.Text="实验数据汇总"; Pump(30);
                Assert(gallery.Total==1 && list.Items[0].Text=="实验数据汇总","alias search in gallery and list");
                search.Text="工作簿"; Pump(30);
                Assert(gallery.Total==1 && list.Items[0].Checked,"search narrow and retain inclusion");
                search.Clear();
                using(var many=new Form { ClientSize=new Size(680,400),ShowInTaskbar=false }) {
                    var grid=new PreviewGrid(GridKind.Manage,1) { Dock=DockStyle.Fill };
                    many.Controls.Add(grid); many.Show();
                    var data=Enumerable.Range(0,19).Select(i=>new PreviewCard(m[i%4])).ToArray();
                    grid.SetCards(data,-1,1,true); Pump(50);
                    Assert(grid.Pages>1 && grid.Slots>1,"large gallery pages");
                    grid.Turn(1);
                    Assert(grid.Page==1 && grid.ActiveImages<=grid.Slots,"next page only maintains visible images");
                    grid.Turn(-1);
                    Assert(grid.Page==0,"previous page");
                    grid.Hide();
                    Assert(grid.ActiveImages==0,"hidden gallery releases links");
                }
                var only=Field<CheckBox>(panel,"only");
                Win.ShowWindowAsync(hwnd[1],0); Pump(130);
                Field<Button[]>(panel,"groups")[0].PerformClick(); Pump(80);
                only.Checked=true;
                Assert(list.Items.Count==3 && list.Items.Cast<ListViewItem>().Any(row=>row.Text.StartsWith("暂不可用") && row.Checked),
                    "hidden member remains removable under members-only filter");
                Win.ShowWindowAsync(hwnd[1],4);
                Pump(100);
                panel.Hide();
                Action<int> fire=delegate(int id) { SendMessage(panel.Handle,Win.HotKey,new IntPtr(id),IntPtr.Zero); };
                Action<int> key=delegate(int id) { fire(id); Pump(205); };
                Console.WriteLine("Simulated Alt state and foreground readings, real WM_HOTKEY handlers and DWM calls.");
                Assert(gallery.ActiveImages==0,"tray hides gallery and releases images");
                var binding=Field<Bindings>(panel,"binding");
                held=true;
                fire(100); fire(600); Pump(50);
                Assert(!picker.Visible && requested.Count==0,"direct digits ignored outside the preview");
                fire(404); Pump(100);
                Assert(picker.Visible && picker.Count==3 && picker.Highlight==0 && requested.Count==0,"held Alt starts on the first eligible member without activation");
                Assert(picker.GroupNumbers.SequenceEqual(new[]{0,1}) && picker.GridFor(0).Slots==3 && picker.GridFor(1).Slots==1,"all numbered groups share one overview");
                Assert(picker.GridFor(0).Bottom<=picker.GridFor(1).Top && picker.GridFor(0).Slot(0).Y==picker.GridFor(0).Slot(2).Y,"one line per group");
                Assert(picker.GridFor(0).CardTitle(1)=="实验数据汇总","switcher displays saved name");
                Console.WriteLine("Switcher slots="+picker.Grid.Slots+" DWM active="+picker.Grid.ActiveImages);
                Assert(binding.GroupFor(600)==0 && binding.GroupFor(601)==1 && binding.GroupFor(602)<0,"only available group numbers active during preview");
                fire(404); Pump(85);
                Assert(picker.Highlight==1 && picker.Target.H==hwnd[1] && requested.Count==0,"repeat moves highlight without activating");
                Draw(picker,"switch.png");
                held=false; Pump(320);
                Assert(!picker.Visible && picker.Grid.ActiveImages==0 && requested.SequenceEqual(new[]{hwnd[1]}),"release activates B once and drops previews");
                Assert(binding.GroupFor(600)<0 && Win.RegisterHotKey(panel.Handle,821,1,0x31),"release returns Alt+1");
                Win.UnregisterHotKey(panel.Handle,821);
                held=true; fire(404); Pump(40);
                Assert(picker.Target.H==hwnd[1] && picker.TargetName=="实验数据汇总","start on B without advancing");
                fire(600); Pump(40);
                Assert(picker.Target.H==hwnd[2],"digit advances B to C");
                fire(600); Pump(40);
                Assert(picker.Target.H==hwnd[0],"wrap to A");
                fire(510); held=false; Pump(110);
                Assert(!picker.Visible && requested.Count==1 && focused==hwnd[1],"Esc cancels without commit");
                Assert(binding.GroupFor(601)<0,"Esc releases temporary digit keys");
                held=true; fire(404); fire(601); Pump(75);
                Assert(picker.Count==1 && picker.Target.H==hwnd[3] && requested.Count==1,"change group within hold");
                held=false; Pump(260);
                Assert(requested.Count==2 && focused==hwnd[3],"only final group commits");
                held=true; focused=IntPtr.Zero; fire(404); Pump(50);
                Assert(picker.GroupIndex==1,"outside any group, resume most recent group");
                focused=hwnd[0]; Pump(80); held=false; Pump(100);
                Assert(!picker.Visible && requested.Count==2,"external foreground change cancels");
                Assert(binding.GroupFor(600)<0,"loss of foreground releases digit keys");
                held=true; fire(404); Pump(40);
                Assert(picker.GroupIndex==1 && picker.Target.H==hwnd[3],"confirmed D takes priority over foreground A");
                fire(600);
                Assert(picker.GroupIndex==0 && picker.Target.H==hwnd[1],"new row starts on its remembered member");
                fire(601); fire(600);
                Assert(picker.Target.H==hwnd[2] && picker.GroupNumbers.Length==2 && requested.Count==2,"return advances that row independently without activation");
                fire(510); held=false;
                Assert(cfg.Recent==1 && cfg.Groups[0].Last==hwnd[1].ToInt64(),"cancel preserves all saved selections");
                Win.ShowWindowAsync(hwnd[3],0); Pump(100);
                held=true; fire(404); Pump(40);
                Assert(picker.GroupIndex==0 && picker.Target.H==hwnd[0] && picker.GroupNumbers.Length==1,"hidden recent window falls back to foreground without jumping");
                fire(510); held=false; Win.ShowWindowAsync(hwnd[3],4); Pump(80);
                cfg.Groups[8].Set(m[1],true); cfg.Groups[8].Set(m[2],true);
                binding.Sync(cfg.Mode,cfg.Groups);
                held=true; fire(404); Pump(45);
                Assert(picker.GroupNumbers.SequenceEqual(new[]{0,1,8}) && picker.GridFor(8).CardTitle(0)=="实验数据汇总","non-contiguous group numbers and shared alias");
                fire(608); fire(608);
                Assert(picker.GroupIndex==8 && picker.Target.H==hwnd[2] && picker.GridFor(1).Highlight<0,"number 9 changes only group 9");
                fire(510); held=false;
                Assert(picker.ImageCount==0 && binding.GroupFor(608)<0,"all rows and registrations released on cancellation");
                cfg.Groups[8].Items.Clear(); binding.Sync(cfg.Mode,cfg.Groups);
                using (var large=new SwitchView(1)) {
                    var sample=Settings.Fresh();
                    foreach(var group in sample.Groups) foreach(var member in m) group.Set(member,true);
                    Assert(large.Present(sample,8,m[3],IntPtr.Zero,"选组 1 2 3 4 5 6 7 8 9",true),"all nine groups presented");
                    Pump(70);
                    Assert(large.GroupNumbers.Length==9 && large.GridFor(8).Bottom<large.ClientSize.Height &&
                        Enumerable.Range(0,9).All(i=>large.GridFor(i).Slots==4 && large.GridFor(i).Slot(0).Y==large.GridFor(i).Slot(3).Y),"nine rows fit without wrapping");
                    Draw(large,"nine.png");
                    large.Dismiss();
                }
                focused=hwnd[0]; cfg.Recent=0; cfg.Groups[0].Last=hwnd[0].ToInt64();
                held=true; fire(404); Pump(60);
                var targetGrid=picker.GridFor(1);
                Rectangle box=targetGrid.Slot(0);
                var point=new IntPtr(((box.Bottom-13)<<16)|(box.Left+box.Width/2));
                int prior=requested.Count;
                SendMessage(targetGrid.Handle,0x200,IntPtr.Zero,point);
                SendMessage(targetGrid.Handle,0x204,new IntPtr(2),point);
                SendMessage(targetGrid.Handle,0x205,IntPtr.Zero,point);
                Assert(picker.Visible && requested.Count==prior && picker.Target.H==hwnd[0],"hover and right click leave keyboard selection intact");
                SendMessage(targetGrid.Handle,0x201,new IntPtr(1),point);
                Assert(!picker.Visible && requested.Count==prior+1 && focused==hwnd[3],"click a different row caption to commit immediately");
                held=false; Pump(220);
                Assert(requested.Count==prior+1 && picker.ImageCount==0 && binding.GroupFor(600)<0 && cfg.Recent==1,"Alt up after click does not double commit and releases previews");
                held=true; fire(404); Pump(60);
                targetGrid=picker.GridFor(0); box=targetGrid.Slot(2);
                point=new IntPtr(((box.Top+box.Height/3)<<16)|(box.Left+box.Width/2));
                SendMessage(targetGrid.Handle,0x201,new IntPtr(1),point);
                held=false; Pump(240);
                Assert(!picker.Visible && focused==hwnd[2] && requested.Count==prior+2,"click a thumbnail itself");
                focused=IntPtr.Zero; cfg.Groups[0].Last=cfg.Groups[1].Last=0;
                cfg.Recent=-1;
                key(404);
                Assert(focused==hwnd[0] && !picker.Visible && binding.GroupFor(600)<0,"quick tap without preview selects one window");
                typeof(Manager).GetMethod("SwitchMode",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(panel,new object[]{0});
                Assert(cfg.Mode==0 && binding.GroupFor(100)==0 && !binding.IsLauncher(404),"legacy direct mode can be selected");
                focused=IntPtr.Zero; cfg.Groups[0].Last=cfg.Groups[1].Last=0;
                requested.Clear();
                key(100); key(100); key(100); key(100);
                Assert(requested.SequenceEqual(new[]{hwnd[0],hwnd[1],hwnd[2],hwnd[0]}),"WM_HOTKEY cycles A B C A and skips D");
                fire(100); key(101);
                Assert(focused==hwnd[3] && cfg.Groups[0].Last==hwnd[1].ToInt64(),"immediate cross-group change remembers prior member");
                key(100);
                Assert(focused==hwnd[1],"resume group 1 on B");
                success=false; fire(100); Pump(630);
                Assert(focused==hwnd[1] && cfg.Groups[0].Last==hwnd[1].ToInt64(),"denied focus does not advance cursor");
                success=true;
                fire(Bindings.Quick);
                Assert(Field<QuickPick>(panel,"quick")!=null,"open quick group selector");
                Draw(Field<QuickPick>(panel,"quick"),"quick.png");
                fire(101);
                Assert(cfg.Groups[1].Items.Count==2 && Field<QuickPick>(panel,"quick")==null,"assign active window from quick picker");
                fire(Bindings.Quick); fire(101);
                Assert(cfg.Groups[1].Items.Count==1,"remove active window through quick picker");
                Win.ShowWindowAsync(hwnd[3],6); Pump(150);
                Assert(Win.IsIconic(hwnd[3]) && Win.Here(hwnd[3]),"minimized window stays eligible");
                held=true; fire(101); Pump(75);
                Assert(picker.Visible && Win.IsIconic(hwnd[3]),"preview does not restore minimized member");
                held=false; Pump(250);
                Assert(!Win.IsIconic(hwnd[3]),"restore minimized window only on release");
                held=true; focused=hwnd[0]; int before=requested.Count;
                fire(100); Pump(80);
                Assert(picker.Target.H==hwnd[1],"select window that will close");
                SendMessage(hwnd[1],0x10,IntPtr.Zero,IntPtr.Zero); Pump(120);
                held=false; Pump(170);
                Assert(requested.Count==before && !picker.Visible,"closed target not activated or replaced");
                key(100);
                Assert(cfg.Groups[0].Items.Count==2 && cfg.Groups[0].Index(m[1].Handle)<0,"closed window pruned");
                Assert(cfg.PendingCount==1 && cfg.Saved.Any(r=>r.Bound==null && r.Alias=="实验数据汇总"),"closed window kept for recovery");
                using (var memory=new MemoryDialog(cfg,Win.Visible())) {
                    memory.Show(); Pump(90); Draw(memory,"memory.png");
                    Assert(Field<ListView>(memory,"records").Items.Count==cfg.Saved.Count,"memory dialog lists pending and live records");
                    memory.Close();
                }
                File.WriteAllText(Path.Combine(root,"reopen"),"yes");
                for(int t=0;t<100 && !File.Exists(Path.Combine(root,"newh"));t++) Pump(40);
                Pump(100);
                var handle2=new IntPtr(long.Parse(File.ReadAllText(Path.Combine(root,"newh"))));
                for(int t=0;t<88 && cfg.PendingCount>0;t++) Pump(60);
                Assert(hwnd[1]!=handle2 && cfg.PendingCount==0 && cfg.Groups[0].Items[1].H==handle2 &&
                    cfg.Label(cfg.Groups[0].Items[1])=="实验数据汇总","background timer restores real reopened window and alias");
                cfg.Capture(null); cfg.Save(Path.Combine(root,"cold.xml"));
                panel.Close();
                Assert(!panel.Visible && !panel.IsDisposed,"X hides to tray");
                panel.Open(); Pump(100);
                Assert(panel.Visible,"reopen from tray");
            }
            var cold=Settings.Read(Path.Combine(root,"cold.xml"));
            cold.DetachClosed(w=>false); cold.Save(Path.Combine(root,"cold.xml"));
            cold=Settings.Read(Path.Combine(root,"cold.xml"));
            using (var hidden=new Manager(cold,Path.Combine(root,"cold.xml"))) {
                IntPtr handle=hidden.Handle;
                hidden.InitializeRuntime(); Pump(180);
                Assert(!hidden.Visible && cold.PendingCount==0 && cold.Groups[0].Items.Count==3 &&
                    cold.Alias(cold.Groups[0].Items[1])=="实验数据汇总","tray-only startup restores after cold load");
                hidden.Open(); Pump(80);
                Assert(hidden.Visible && Field<Bindings>(hidden,"binding").Ready(0),"cold-start tray panel opens with working binding");
            }
        }
        [STAThread] static int Main(string[] args) {
            bool fixture=args.Length==2;
            root=fixture ? args[0] : Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"checks-"+Guid.NewGuid().ToString("N").Substring(0,8));
            desk=fixture ? args[1] : "WindowGroupsCheck"+Guid.NewGuid().ToString("N");
            if (!fixture) {
                Directory.CreateDirectory(root);
                Console.WriteLine("Output "+root);
                Unit();
                Persistence();
                ConversationChecks();
            }
            // Never switch the interactive desktop. Both processes create windows only on this isolated desktop.
            var h=CreateDesktop(desk,IntPtr.Zero,IntPtr.Zero,0,0x01ff,IntPtr.Zero);
            if (h==IntPtr.Zero) { Console.Error.WriteLine("CreateDesktop failed "+Marshal.GetLastWin32Error()); return 1; }
            Exception failure=null;
            Thread run=new Thread(new ThreadStart(delegate {
                try {
                    if (!SetThreadDesktop(h)) throw new Exception("SetThreadDesktop failed: "+Marshal.GetLastWin32Error());
                    if (fixture) RunFixtures();
                    else {
                        var info=new ProcessStartInfo(Application.ExecutablePath,"\""+root+"\" "+desk) {
                            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
                        };
                        using (var child=Process.Start(info)) {
                            try { UI(); }
                            finally {
                                File.WriteAllText(Path.Combine(root,"done"),"ok");
                                if (!child.WaitForExit(3000)) {
                                    // Only the helper process we created may be terminated.
                                    child.Kill();
                                    if (!child.WaitForExit(5000)) throw new Exception("Fixture failed to exit");
                                }
                                Assert(child.HasExited,"fixture process has exited");
                            }
                        }
                    }
                } catch(Exception e) { failure=e; }
            }));
            run.SetApartmentState(ApartmentState.STA);
            run.Start(); run.Join();
            CloseDesktop(h);
            if (failure!=null) { Console.Error.WriteLine(failure); return 1; }
            return 0;
        }
    }
}
