using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WindowGroups {
    sealed class Manager : Form {
        public static readonly Color Ink=Color.FromArgb(26,43,65), Accent=Color.FromArgb(18,94,174),
            Pale=Color.FromArgb(218,234,253), Muted=Color.FromArgb(78,99,122),
            Slate=Color.FromArgb(243,246,250), Red=Color.FromArgb(182,66,38);
        const AnchorStyles TL=AnchorStyles.Top | AnchorStyles.Left, TR=AnchorStyles.Top | AnchorStyles.Right,
            BL=AnchorStyles.Bottom | AnchorStyles.Left, BR=AnchorStyles.Bottom | AnchorStyles.Right;
        readonly Settings cfg;
        readonly string path;
        readonly Func<IntPtr> foreground;
        readonly Action<Member> activate;
        readonly Button[] groups=new Button[9];
        readonly Label[] counts=new Label[9];
        readonly ListView list=new ListView();
        readonly PreviewGrid gallery;
        readonly Button view;
        bool usePreviews=true, firstPage=true, showedPreview;
        readonly Timer watch=new Timer { Interval=16 };
        readonly Func<bool> altDown;
        readonly SwitchView selector;
        IntPtr origin;
        const int CancelId=510;
        bool escapeRegistered;
        readonly TextBox name=new TextBox(), filter=new TextBox();
        readonly CheckBox only=new CheckBox();
        readonly ComboBox keys=new ComboBox();
        readonly Timer cleanup=new Timer(), verify=new Timer(), saveLater=new Timer();
        readonly NotifyIcon tray=new NotifyIcon();
        readonly Hint hint=new Hint();
        readonly ToolTip help=new ToolTip();
        readonly ImageList spacing=new ImageList();
        Label status, title, hotLabel, tip;
        readonly CheckBox quickLabel=new CheckBox();
        Button cycle,memory;
        QuickPick quick;
        Bindings binding;
        bool drawing, exiting, loaded, editing;
        Member pending;
        int pendingGroup;
        int retry;
        string note="";
        List<Member> windows=new List<Member>();
        float scale;
        int D(int px) { return (int)Math.Round(px*scale); }
        Rectangle Box(int x,int y,int w,int h) { return new Rectangle(D(x),D(y),D(w),D(h)); }
        Font Face(int size,bool bold) {
            return new Font("Microsoft YaHei UI",D(size),bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel);
        }
        T Place<T>(T c, Control parent,int x,int y,int w,int h,AnchorStyles anchor) where T:Control {
            c.Bounds=Box(x,y,w,h);
            c.Anchor=anchor;
            parent.Controls.Add(c);
            return c;
        }
        Label LabelAt(Control p,string s,int x,int y,int w,int h,AnchorStyles a,int size,bool bold,Color color) {
            return Place(new Label { Text=s, TextAlign=ContentAlignment.MiddleLeft, UseMnemonic=false,
                Font=Face(size,bold), ForeColor=color, AutoEllipsis=true },p,x,y,w,h,a);
        }
        Button Btn(Control p,string s,int x,int y,int w,int h,AnchorStyles a,bool primary,Action click) {
            var b=Place(new Button { Text=s, FlatStyle=FlatStyle.Flat, BackColor=primary ? Accent : Slate,
                ForeColor=primary ? Color.White : Ink, Cursor=Cursors.Hand, UseMnemonic=false, AutoEllipsis=true },p,x,y,w,h,a);
            b.FlatAppearance.BorderSize=0;
            b.Click+=delegate { click(); };
            return b;
        }
        public Manager(Settings data,string file) : this(data,file,Win.GetForegroundWindow,Win.Activate) {}
        internal Manager(Settings data,string file,Func<IntPtr> readForeground,Action<Member> makeActive)
            : this(data,file,readForeground,makeActive,SwitchView.AltDown) {}
        internal Manager(Settings data,string file,Func<IntPtr> readForeground,Action<Member> makeActive,Func<bool> held) {
            altDown=held;
            foreground=readForeground;
            activate=makeActive;
            cfg=data;
            path=file;
            using (var g=Graphics.FromHwnd(IntPtr.Zero)) scale=g.DpiX/96f;
            selector=new SwitchView(scale);
            selector.Clicked=delegate(int group,Member member) {
                if (!selector.Visible || exiting) return;
                CancelSelection();
                Commit(group,member,true);
            };
            watch.Tick+=delegate { ObserveAlt(); };
            AutoScaleMode=AutoScaleMode.None;
            SuspendLayout();
            BackColor=Color.White;
            ForeColor=Ink;
            Font=Face(14,false);
            Text="窗口分组";
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(D(850),D(542));
            MinimumSize=SizeFromClientSize(new Size(D(790),D(496)));
            var side=Place(new Panel { BackColor=Slate },this,0,0,194,542,TL|BL);
            LabelAt(side,"项目组",20,14,110,35,TL,21,true,Ink);
            for (int i=0;i<9;i++) {
                int k=i;
                var b=Btn(side,"",10,62+42*i,174,39,TL,false,delegate { SelectGroup(k); });
                groups[i]=b;
                b.TextAlign=ContentAlignment.MiddleLeft;
                b.Padding=new Padding(D(8),0,D(30),0);
                b.FlatAppearance.MouseOverBackColor=Color.FromArgb(226,236,247);
                counts[i]=LabelAt(b,"",135,4,36,31,TR,13,true,Muted);
                counts[i].TextAlign=ContentAlignment.MiddleCenter;
                counts[i].BackColor=Color.Transparent;
                counts[i].Click+=delegate { SelectGroup(k); };
            }
            memory=Btn(side,"窗口记忆",9,489,98,34,BL,false,ManageMemory);
            memory.ForeColor=Accent;
            Btn(side,"退出工具",107,489,82,34,BL,false,Exit);
            title=LabelAt(this,"第 1 组",218,20,76,34,TL,17,true,Ink);
            name.MaxLength=24;
            name.Font=Face(16,false);
            name.AccessibleName="项目名称";
            Place(name,this,302,23,376,32,TL|TR);
            name.TextChanged+=delegate {
                if (drawing) return;
                Current.Name=name.Text;
                RenderSidebar();
                SaveSoon();
            };
            name.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; if (usePreviews) gallery.Focus(); else list.Focus(); }
            };
            cycle=Btn(this,"切到此组",694,18,132,36,TR,true,delegate { Cycle(cfg.Selected); });
            LabelAt(this,"点击缩略图加入或移出本组。右键或按 F2 可给窗口改名。",218,61,608,26,TL|TR,14,false,Muted);
            LabelAt(this,"搜索",218,102,43,29,TL,14,false,Ink);
            filter.AccessibleName="搜索窗口标题或应用";
            Place(filter,this,264,104,218,28,TL|TR);
            filter.TextChanged+=delegate { firstPage=true; Fill(); };
            only.Text="只看本组";
            Place(only,this,505,101,106,30,TR);
            only.CheckedChanged+=delegate { firstPage=true; Fill(); };
            view=Btn(this,"列表视图",618,99,94,32,TR,false,ToggleView);
            Btn(this,"刷新  F5",722,99,104,32,TR,false,RefreshAll);
            list.View=View.Details;
            list.CheckBoxes=true;
            list.MultiSelect=false;
            list.FullRowSelect=true;
            list.HideSelection=false;
            list.ShowItemToolTips=true;
            list.BorderStyle=BorderStyle.FixedSingle;
            list.HeaderStyle=ColumnHeaderStyle.Nonclickable;
            list.AccessibleName="窗口列表";
            spacing.ImageSize=new Size(1,Math.Min(160,D(30)));
            list.SmallImageList=spacing;
            list.Columns.Add("窗口标题",D(365));
            list.Columns.Add("应用",D(139));
            list.Columns.Add("已加入组",D(84));
            Place(list,this,218,144,608,240,TL|BR);
            list.Visible=false;
            gallery=Place(new PreviewGrid(GridKind.Manage,scale),this,218,144,608,240,TL|BR);
            gallery.Choose=delegate(int index) {
                if (index>=0 && index<list.Items.Count) list.Items[index].Checked=!list.Items[index].Checked;
            };
            gallery.RenameWindow=EditName;
            list.MouseUp+=delegate(object sender,MouseEventArgs e) {
                if (e.Button!=MouseButtons.Right) return;
                var item=list.GetItemAt(e.X,e.Y);
                if (item!=null) EditName(item.Index);
            };
            list.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.F2 && list.SelectedIndices.Count!=0) {
                    e.SuppressKeyPress=true;
                    EditName(list.SelectedIndices[0]);
                }
            };
            list.ItemChecked+=Changed;
            list.SizeChanged+=delegate { FitColumns(); };
            tip=LabelAt(this,"",218,389,608,23,BL|BR,13,false,Muted);
            LabelAt(this,"轮换快捷键",218,422,88,34,BL,14,true,Ink);
            keys.DropDownStyle=ComboBoxStyle.DropDownList;
            keys.Items.AddRange(Bindings.Modes);
            keys.SelectedIndex=cfg.Mode;
            keys.AccessibleName="轮换快捷键";
            Place(keys,this,310,425,192,30,BL);
            keys.SelectionChangeCommitted+=delegate { SwitchMode(keys.SelectedIndex); };
            hotLabel=LabelAt(this,"",514,422,312,34,BL|BR,13,false,Accent);
            quickLabel.Font=Face(13,false);
            quickLabel.Checked=cfg.QuickEnabled;
            quickLabel.AutoEllipsis=true;
            Place(quickLabel,this,218,455,608,28,BL|BR);
            quickLabel.CheckedChanged+=delegate {
                if (!loaded) return;
                cfg.QuickEnabled=quickLabel.Checked;
                UpdateKeys(); SaveSoon();
            };
            status=LabelAt(this,"",218,492,460,32,BL|BR,13,false,Muted);
            Btn(this,"收起到托盘",694,490,132,34,BR,true,Hide);
            cleanup.Interval=2500;
            cleanup.Tick+=delegate { CheckForWindows(); };
            saveLater.Interval=350;
            saveLater.Tick+=delegate { Save(); };
            verify.Interval=115;
            verify.Tick+=delegate { VerifyTarget(); };
            tray.Text="窗口分组 · 单击管理";
            tray.Icon=Icon;
            tray.MouseClick+=delegate(object sender,MouseEventArgs e) { if (e.Button==MouseButtons.Left) Open(); };
            var menu=new ContextMenuStrip();
            menu.Items.Add("管理分组",null,delegate { Open(); });
            menu.Items.Add("窗口记忆",null,delegate { Open(); ManageMemory(); });
            menu.Items.Add("退出窗口分组",null,delegate { Exit(); });
            tray.ContextMenuStrip=menu;
            ResumeLayout();
            var work=Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize=new Size(Math.Min(D(1106),work.Width-D(60)),Math.Min(D(748),work.Height-D(74)));
        }
        void ToggleView() {
            usePreviews=!usePreviews;
            view.Text=usePreviews ? "列表视图" : "缩略图";
            list.Visible=!usePreviews;
            gallery.Visible=usePreviews;
            if (usePreviews) { gallery.Reflow(); gallery.Focus(); }
            else { FitColumns(); list.Focus(); }
        }
        void FitColumns() { list.Columns[0].Width=Math.Max(D(110),list.ClientSize.Width-D(139+84+21)); }
        Group Current { get { return cfg.Groups[cfg.Selected]; } }
        protected override void OnLoad(EventArgs e) {
            base.OnLoad(e);
            if (Height>Screen.FromControl(this).WorkingArea.Height || Width>Screen.FromControl(this).WorkingArea.Width)
                WindowState=FormWindowState.Maximized;
            InitializeRuntime();
        }
        internal void InitializeRuntime() {
            if (loaded) return;
            // Even when hidden, the native list raises the shared ItemChecked event for card clicks.
            var nativeList=list.Handle;
            binding=new Bindings(Handle,cfg.QuickEnabled);
            loaded=true;
            tray.Visible=true;
            SelectGroup(cfg.Selected);
            cleanup.Start();
        }
        public void Open() {
            CancelSelection();
            if (quick!=null) quick.Close();
            if (!Visible) Show();
            if (WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
            Activate();
            RefreshAll();
        }
        protected override void OnActivated(EventArgs e) {
            base.OnActivated(e);
            if (loaded && !exiting && !drawing && !editing) RefreshAll();
        }
        protected override void OnVisibleChanged(EventArgs e) {
            base.OnVisibleChanged(e);
            if (gallery==null || gallery.IsDisposed) return;
            if (!Visible) gallery.Release();
            else if (usePreviews) gallery.Reflow();
        }
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (loaded && WindowState==FormWindowState.Minimized) Hide();
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if (!exiting && e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; Hide(); }
            else { exiting=true; Save(); tray.Visible=false; }
            base.OnFormClosing(e);
        }
        void Exit() { exiting=true; Close(); }
        protected override void Dispose(bool disposing) {
            if (disposing) {
                loaded=false;
                CancelSelection();
                watch.Dispose(); selector.Dispose();
                if (binding!=null) { binding.Dispose(); binding=null; }
                if (quick!=null) quick.Dispose();
                cleanup.Dispose(); verify.Dispose(); saveLater.Dispose();
                if (tray.ContextMenuStrip!=null) tray.ContextMenuStrip.Dispose();
                tray.Dispose(); hint.Dispose(); help.Dispose(); spacing.Dispose();
            }
            base.Dispose(disposing);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key) {
            if (key==Keys.Escape) { if (selector.Visible) CancelSelection(); else Hide(); return true; }
            if (key==Keys.F5) { RefreshAll(); return true; }
            if (key==(Keys.Control|Keys.F)) { filter.Focus(); filter.SelectAll(); return true; }
            return base.ProcessCmdKey(ref msg,key);
        }

        void SelectGroup(int i) {
            cfg.Selected=i;
            firstPage=true;
            drawing=true;
            title.Text="第 " + (i+1) + " 组";
            name.Text=cfg.Groups[i].Name;
            filter.Clear();
            only.Checked=false;
            drawing=false;
            RefreshAll();
            SaveSoon();
        }
        void RenderSidebar() {
            for (int i=0;i<9;i++) {
                bool chosen=i==cfg.Selected;
                groups[i].Text=(i+1)+"    "+cfg.Name(i);
                groups[i].BackColor=chosen ? Pale : Slate;
                groups[i].ForeColor=chosen ? Accent : Ink;
                int n=cfg.Groups[i].Items.Count;
                bool conflict=n>0 && binding!=null && !binding.Ready(i);
                counts[i].ForeColor=conflict ? Red : (chosen ? Accent : Muted);
                counts[i].Text=conflict ? "!" : n.ToString();
                help.SetToolTip(groups[i],cfg.Name(i)+" · "+n+" 个窗口");
            }
            cycle.Enabled=Current.Items.Count>0;
            hotLabel.Text=Bindings.Prefix(cfg.Mode) ? "Tab 上方的键  ·  数字键在对应行轮换" : "直接占用组号  ·  松开 Alt 确认";
            help.SetToolTip(keys,Bindings.Prefix(cfg.Mode) ?
                "反引号在 Tab 上方。仅在预览期间使用组号，平时不占用数字组合键。" :
                "有成员的组会全局使用所选数字组合，可能覆盖应用内快捷键。");
        }
        string Membership(long h) {
            return String.Join(", ",Enumerable.Range(0,9).Where(i=>cfg.Groups[i].Index(h)>=0).Select(i=>(i+1).ToString()));
        }
        void EditName(int index) {
            if (editing || index<0 || index>=list.Items.Count) return;
            var member=(Member)list.Items[index].Tag;
            if (!Win.Alive(member)) { RefreshAll(); return; }
            CancelSelection();
            editing=true;
            try {
                using (var dialog=new AliasDialog(member,cfg.Alias(member),scale,cfg.RecordFor(member))) {
                    if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                    if (!Win.Alive(member)) { RefreshAll(); Status("窗口已关闭，未保存名称。",true); return; }
                    cfg.Rename(member,dialog.Value);
                    cfg.Capture(null);
                    var saved=cfg.RecordFor(member);
                    if (saved!=null && dialog.MatchKey!="") saved.Signature=dialog.MatchKey;
                    UpdateKeys();
                    Fill();
                    Save();
                }
            } finally { editing=false; }
        }
        void Fill() {
            if (drawing) return;
            drawing=true;
            list.BeginUpdate();
            try {
                list.Items.Clear();
                var cards=new List<PreviewCard>();
                string query=filter.Text.Trim();
                var rows = new List<Member>(windows);
                if (only.Checked) {
                    foreach (var saved in Current.Items.Where(s=>!windows.Any(w=>w.Handle==s.Handle))) {
                        rows.Add(saved);
                    }
                }
                foreach (Member m in rows.OrderBy(m=>Current.Index(m.Handle)<0 ? Int32.MaxValue : Current.Index(m.Handle))) {
                    bool included=Current.Index(m.Handle)>=0;
                    if (only.Checked && !included) continue;
                    string label=cfg.Label(m);
                    string app=m.App ?? "PID "+m.Pid;
                    if (only.Checked && !windows.Contains(m)) label="暂不可用  ·  "+label;
                    if (query.Length>0 && (label+" "+m.Title+" "+app).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)<0) continue;
                    var row=new ListViewItem(new[] { label,app,Membership(m.Handle) });
                    row.Tag=m;
                    row.ToolTipText=String.IsNullOrEmpty(m.Title) || m.Title==label ? label : label+"\n"+m.Title;
                    row.Checked=included;
                    row.ForeColor=included ? Accent : Ink;
                    list.Items.Add(row);
                    cards.Add(new PreviewCard(m) { Title=label, App=app, Included=included, Groups=row.SubItems[2].Text });
                }
                gallery.SetCards(cards,-1,1,firstPage);
                firstPage=false;
                FitColumns();
                UpdateTip();
            } finally { list.EndUpdate(); drawing=false; }
        }
        void UpdateTip() {
            int n=Current.Items.Count;
            tip.Text=n==0 ? "本组还没有窗口。先选择两个窗口，再试试组内切换。" :
                "本组 "+n+" 个窗口    ·    "+Bindings.Shortcut(cfg.Mode,cfg.Selected)+"    ·    松开 Alt 确认";
            if (list.Items.Count==0 && (only.Checked || filter.Text.Length>0))
                tip.Text="没有匹配的窗口。请清空搜索或取消「只看本组」。";
        }
        void Changed(object sender,ItemCheckedEventArgs e) {
            if (drawing || !loaded || e.Item.Tag==null) return;
            Member m=(Member)e.Item.Tag;
            if (!Win.Alive(m)) { BeginInvoke(new Action(RefreshAll)); return; }
            Current.Set(m,e.Item.Checked);
            cfg.Capture(null);
            e.Item.SubItems[2].Text=Membership(m.Handle);
            e.Item.ForeColor=e.Item.Checked ? Accent : Ink;
            gallery.Membership(e.Item.Index,e.Item.Checked,e.Item.SubItems[2].Text);
            UpdateKeys();
            UpdateTip();
            if (!e.Item.Checked && only.Checked) BeginInvoke(new Action(Fill));
            SaveSoon();
        }
        void SaveSoon() { saveLater.Stop(); saveLater.Start(); }
        void Save() {
            saveLater.Stop();
            try { cfg.Capture(null); cfg.Save(path); }
            catch (Exception err) {
                Status("配置保存失败，"+err.Message,true);
                if (!Visible) hint.Tell("无法保存分组设置，请检查本地文件夹权限。",true);
            }
        }
        void Status(string message,bool error) {
            status.ForeColor=error ? Red : Muted;
            status.Text=message;
            help.SetToolTip(status,message);
        }
        void SwitchMode(int m) {
            if (m==cfg.Mode) return;
            CancelSelection();
            string error=binding.Sync(m,cfg.Groups);
            if (error.Length>0) { keys.SelectedIndex=cfg.Mode; Status(error,true); return; }
            cfg.Mode=m;
            UpdateKeys(); UpdateTip(); SaveSoon();
        }
        void UpdateKeys() {
            note=binding.Sync(cfg.Mode,cfg.Groups);
            binding.EnableQuick(cfg.QuickEnabled);
            quickLabel.ForeColor=(!cfg.QuickEnabled || binding.QuickReady) ? Muted : Red;
            quickLabel.Text=!cfg.QuickEnabled ? "启用快速分组键 Ctrl + Alt + Shift + G（当前已释放）" :
                (binding.QuickReady ? "快速分组    Ctrl + Alt + Shift + G，松开后按数字加入或移出。" :
                "快速分组键 Ctrl + Alt + Shift + G 已被占用，仍可点击缩略图分组。");
            memory.Text=cfg.PendingCount>0 ? "待恢复 "+cfg.PendingCount : "窗口记忆";
            help.SetToolTip(memory,"管理已保存的分组、别名和待恢复的窗口");
            string info=cfg.PendingCount>0 ? "有 "+cfg.PendingCount+" 条待恢复记录，点击左下角查看或手动关联" :
                "自动记住分组和别名    ·    重新打开时尝试恢复";
            Status(note.Length>0 ? note : info,note.Length>0);
            RenderSidebar();
        }
        bool Prune() {
            bool changed=cfg.Capture(null);
            return cfg.DetachClosed(Win.Alive) || changed;
        }
        void ManageMemory() {
            if (editing || !loaded) return;
            CancelSelection();
            RefreshAll();
            editing=true;
            try {
                using (var dialog=new MemoryDialog(cfg,windows)) {
                    dialog.ShowDialog(this);
                    if (dialog.Changed) Save();
                }
            } finally { editing=false; RefreshAll(); }
        }
        void CheckForWindows() {
            if (!loaded || exiting || editing || drawing || selector.Visible || quick!=null) return;
            bool changed=Prune();
            if (cfg.PendingCount>0) {
                var open=Win.Visible();
                changed=cfg.Capture(open) || changed;
                changed=(cfg.Restore(open)>0) || changed;
            } else if (cfg.Saved.Count>0) {
                // With no pending records, only check windows already chosen by the user.
                var tracked=cfg.Saved.Select(r=>Win.Describe(r.Bound.H)).Where(m=>m!=null).ToList();
                changed=cfg.Capture(tracked) || changed;
            }
            if (!changed) return;
            if (Visible) RefreshAll(); else UpdateKeys();
            SaveSoon();
        }
        void RefreshAll() {
            if (!loaded) return;
            bool changed=Prune();
            windows=Win.Visible();
            changed=cfg.Capture(windows) || changed;
            if (cfg.Restore(windows)>0 || changed) SaveSoon();
            UpdateKeys(); Fill();
        }
        void PickWindow() {
            CancelSelection();
            if (quick!=null) { quick.Close(); return; }
            var target=Win.Describe(Win.MainWindow(foreground()));
            if (target==null) { hint.Tell("请先切到要分组的应用窗口。",true); return; }
            RefreshAll();
            quick=new QuickPick(target,cfg,delegate(int i) {
                if (!Win.Alive(target)) { hint.Tell("这个窗口已关闭。",true); return; }
                var g=cfg.Groups[i];
                bool add=g.Index(target.Handle)<0;
                g.Set(target,add);
                cfg.Capture(null);
                UpdateKeys(); Save();
                if (Visible) RefreshAll();
                if (note.Length>0) hint.Tell(note,true);
                else hint.Tell((add ? "已加入  " : "已移出  ")+cfg.Name(i)+"   ·   "+g.Items.Count+" 个窗口",false);
            });
            quick.FormClosed+=delegate { quick=null; };
            quick.Show();
            quick.Activate();
        }
        void CancelSelection() {
            watch.Stop();
            if (binding!=null) binding.EndChoices();
            if (escapeRegistered) { Win.UnregisterHotKey(Handle,CancelId); escapeRegistered=false; }
            if (selector.Visible) selector.Dismiss();
            origin=IntPtr.Zero;
        }
        void ObserveAlt() {
            if (!selector.Visible) { CancelSelection(); return; }
            if (SwitchView.EscapeDown() || Win.MainWindow(foreground())!=origin) { CancelSelection(); return; }
            if (altDown()) return;
            int i=selector.GroupIndex;
            Member chosen=selector.Target;
            CancelSelection();
            Commit(i,chosen,true);
        }
        void OpenSwitcher() {
            if (quick!=null) { quick.Close(); return; }
            if (selector.Visible) { Browse(selector.GroupIndex); return; }
            SettlePending();
            if (Prune()) { UpdateKeys(); SaveSoon(); }
            IntPtr start=Win.MainWindow(foreground());
            Member pick;
            int i=cfg.Start(start.ToInt64(),w=>Win.Here(w.H),out pick);
            if (i<0) { hint.Tell("当前桌面没有已分组的窗口。",true); return; }
            if (!altDown()) { Commit(i,pick,false); return; }
            ShowSelection(i,pick,start,true);
        }
        void Browse(int i) {
            if (selector.Visible && (Bindings.Prefix(cfg.Mode) || selector.GroupIndex==i)) {
                if (Win.MainWindow(foreground())!=origin || !selector.Advance(i)) {
                    CancelSelection(); return;
                }
                ObserveAlt();
                return;
            }
            if (Bindings.Prefix(cfg.Mode)) return;
            CancelSelection();
            if (!altDown()) { Cycle(i); return; }
            SettlePending();
            if (Prune()) { UpdateKeys(); SaveSoon(); }
            IntPtr start=Win.MainWindow(foreground());
            Member pick=cfg.Groups[i].Next(start.ToInt64(),m=>Win.Here(m.H));
            if (pick==null) { hint.Tell("当前桌面没有本组可切换的窗口。",true); return; }
            ShowSelection(i,pick,start,false);
        }
        void ShowSelection(int i,Member pick,IntPtr start,bool overview) {
            origin=start;
            hint.Hide();
            try {
                string label=binding.BeginChoices(Enumerable.Range(0,9).Where(k=>cfg.Groups[k].Items.Any(m=>Win.Here(m.H))));
                if (!selector.Present(cfg,i,pick,origin,label,overview)) {
                    CancelSelection(); return;
                }
                escapeRegistered=Win.RegisterHotKey(Handle,CancelId,Bindings.Modifiers(cfg.Mode)|0x4000,0x1B);
                watch.Start();
                ObserveAlt();
            } catch {
                CancelSelection();
                throw;
            }
        }
        void SettlePending() {
            if (pending!=null) {
                verify.Stop();
                if (Win.Alive(pending) && Win.MainWindow(foreground())==pending.H && !Win.IsIconic(pending.H)) {
                    cfg.Groups[pendingGroup].Last=pending.Handle;
                    cfg.Recent=pendingGroup;
                    SaveSoon();
                }
                pending=null;
            }
        }
        void Cycle(int i) {
            CancelSelection();
            if (quick!=null) quick.Close();
            SettlePending();
            if (Prune()) { UpdateKeys(); SaveSoon(); }
            var g=cfg.Groups[i];
            long active=Win.MainWindow(foreground()).ToInt64();
            Member next=g.Next(active,m=>Win.Here(m.H));
            if (next==null) { hint.Tell("当前桌面没有本组可切换的窗口。",true); return; }
            Commit(i,next,false);
        }
        void Commit(int i,Member next,bool fromPreview) {
            if (!cfg.Groups[i].Items.Any(m=>m.Same(next)) || !Win.Alive(next) || !Win.Here(next.H)) {
                hint.Tell("所选窗口已关闭或暂时不可用。",true);
                return;
            }
            showedPreview=fromPreview;
            verify.Stop();
            pending=next;
            pendingGroup=i;
            retry=0;
            if (Visible && ContainsFocus) Hide();
            activate(next);
            verify.Start();
        }
        void VerifyTarget() {
            verify.Stop();
            if (pending==null) return;
            if (!Win.Alive(pending)) { pending=null; return; }
            if (Win.MainWindow(foreground())==pending.H && !Win.IsIconic(pending.H)) {
                var g=cfg.Groups[pendingGroup];
                int n=g.Index(pending.Handle);
                if (n>=0) {
                    g.Last=pending.Handle;
                    cfg.Recent=pendingGroup;
                    SaveSoon();
                    if (!showedPreview) hint.Tell(cfg.Name(pendingGroup)+"      "+(n+1)+" / "+g.Items.Count,false);
                }
            } else if (++retry<4) {
                verify.Start(); return;
            } else hint.Tell("未能切到目标窗口，请检查应用是否正在等待操作。",true);
            pending=null;
        }
        protected override void WndProc(ref Message msg) {
            if (msg.Msg==Win.HotKey && binding!=null && loaded && !exiting) {
                if (editing) return;
                int id=msg.WParam.ToInt32();
                if (id==CancelId && selector.Visible) CancelSelection();
                else if (id==Bindings.Quick && binding.QuickReady) PickWindow();
                else if (binding.IsLauncher(id)) OpenSwitcher();
                else {
                    int i=binding.GroupFor(id);
                    if (i>=0) {
                        if (quick!=null) quick.Pick(i);
                        else Browse(i);
                    }
                }
                return;
            }
            base.WndProc(ref msg);
        }
    }
}
