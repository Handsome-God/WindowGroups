using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WindowGroups {
    sealed class MemoryDialog : Form {
        readonly Settings cfg;
        List<Member> windows;
        readonly ListView records=new ListView();
        readonly ComboBox targets=new ComboBox();
        readonly Label summary=new Label(), message=new Label();
        readonly Label placeholder=new Label();
        readonly PreviewGrid preview;
        readonly Timer check=new Timer { Interval=750 };
        Member displayed;
        readonly Button attach,forget,edit;
        bool reading;
        readonly float scale;
        bool drawing;
        internal bool Changed { get; private set; }

        sealed class Candidate {
            internal Member Window;
            internal string Number,Label;
            public override string ToString() { return Label; }
        }

        int D(int value) { return (int)Math.Round(value*scale); }
        void Place(Control c,int left,int top,int w,int h,AnchorStyles anchor) {
            c.SetBounds(D(left),D(top),D(w),D(h));
            c.Anchor=anchor;
            Controls.Add(c);
        }
        Button AddButton(string text,int x,int y,int w,AnchorStyles anchor,Action run) {
            var b=new Button { Text=text,FlatStyle=FlatStyle.Flat,BackColor=Manager.Slate,
                ForeColor=Manager.Ink,Cursor=Cursors.Hand,UseMnemonic=false };
            b.FlatAppearance.BorderSize=0;
            Place(b,x,y,w,34,anchor);
            if (run!=null) b.Click+=delegate { run(); };
            return b;
        }
        internal MemoryDialog(Settings cfg,List<Member> windows) {
            this.cfg=cfg;
            this.windows=new List<Member>(windows);
            using (Graphics g=Graphics.FromHwnd(IntPtr.Zero)) scale=g.DpiX/96f;
            AutoScaleMode=AutoScaleMode.None;
            Font=new Font("Microsoft YaHei UI",D(14),FontStyle.Regular,GraphicsUnit.Pixel);
            ForeColor=Manager.Ink;
            BackColor=Color.White;
            Text="已记住的窗口";
            StartPosition=FormStartPosition.CenterParent;
            ShowInTaskbar=false;
            MinimizeBox=false;
            SuspendLayout();
            ClientSize=new Size(D(780),D(478));
            MinimumSize=SizeFromClientSize(new Size(D(630),D(360)));
            const AnchorStyles tl=AnchorStyles.Top|AnchorStyles.Left, tr=AnchorStyles.Top|AnchorStyles.Right,
                bl=AnchorStyles.Bottom|AnchorStyles.Left, br=AnchorStyles.Bottom|AnchorStyles.Right;
            summary.TextAlign=ContentAlignment.MiddleLeft;
            summary.ForeColor=Manager.Accent;
            Place(summary,20,12,600,34,tl|tr);
            AddButton("刷新  F5",650,12,110,tr,RefreshWindows);
            records.View=View.Details;
            records.FullRowSelect=true;
            records.HideSelection=false;
            records.MultiSelect=false;
            records.ShowItemToolTips=true;
            records.BorderStyle=BorderStyle.FixedSingle;
            records.HeaderStyle=ColumnHeaderStyle.Nonclickable;
            records.AccessibleName="已记住的窗口";
            records.Columns.Add("窗口名称");
            records.Columns.Add("所属项目组及组内顺序");
            records.Columns.Add("状态");
            Controls.Add(records);
            records.Resize+=delegate { FitColumns(); };
            records.SelectedIndexChanged+=delegate { if (!drawing) ShowChoices(); };
            placeholder.BackColor=Manager.Slate;
            placeholder.ForeColor=Manager.Muted;
            placeholder.TextAlign=ContentAlignment.MiddleCenter;
            placeholder.Padding=new Padding(D(8));
            Controls.Add(placeholder);
            preview=new PreviewGrid(GridKind.Quick,scale) { Visible=false,AccessibleName="实时窗口预览" };
            Controls.Add(preview);
            var prompt=new Label { Text="选中待恢复的记录，再从下方选择窗口。核对右侧预览后，点击「关联窗口」。",
                AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft };
            Place(prompt,20,305,740,28,bl|br);
            targets.DropDownStyle=ComboBoxStyle.DropDownList;
            targets.AccessibleName="选择已打开的窗口";
            targets.MaxDropDownItems=10;
            Place(targets,20,340,614,32,bl|br);
            attach=AddButton("关联窗口",650,336,110,br,Attach);
            attach.BackColor=Manager.Accent;
            attach.ForeColor=Color.White;
            targets.SelectedIndexChanged+=delegate { if (targets.Enabled) ShowCandidate(); };
            message.ForeColor=Manager.Muted;
            message.AutoEllipsis=true;
            message.UseMnemonic=false;
            message.TextAlign=ContentAlignment.MiddleLeft;
            Place(message,20,374,740,32,bl|br);
            forget=AddButton("忘记此记录…",20,424,130,bl,Forget);
            forget.ForeColor=Manager.Red;
            edit=AddButton("核对会话名…",166,424,150,bl,ConfirmSession);
            edit.ForeColor=Manager.Accent;
            edit.Visible=false;
            var close=AddButton("关闭",650,424,110,br,null);
            close.DialogResult=DialogResult.Cancel;
            CancelButton=close;
            ResumeLayout();
            ClientSizeChanged+=delegate { LayoutPreview(); };
            check.Tick+=delegate {
                if (displayed==null) return;
                if (Win.Alive(displayed) && Win.Here(displayed.H)) {
                    if (reading) ShowSession();
                    return;
                }
                ClearPreview("窗口已关闭或暂不可用");
                message.Text="请按 F5 刷新窗口列表。";
            };
            VisibleChanged+=delegate {
                if (Visible) { preview.UpdateImages(); check.Start(); }
                else { check.Stop(); preview.Release(); }
            };
            Load+=delegate {
                var area=Screen.FromControl(Owner ?? this).WorkingArea;
                ClientSize=new Size(Math.Min(D(946),area.Width-D(44)),Math.Min(D(530),area.Height-D(74)));
                LayoutPreview();
                Reload(null);
            };
        }

        void LayoutPreview() {
            int gap=D(14), width=ClientSize.Width-D(40)-gap;
            int right=width*36/100, height=Math.Max(D(86),ClientSize.Height-D(238));
            records.SetBounds(D(20),D(56),width-right,height);
            preview.Bounds=placeholder.Bounds=new Rectangle(records.Right+gap,D(56),right,height);
            targets.DropDownWidth=targets.Width;
        }
        void ClearPreview(string text) {
            displayed=null;
            reading=false;
            edit.Visible=false;
            attach.Enabled=false;
            preview.Visible=false;
            preview.SetCards(new PreviewCard[0],-1,1,true);
            placeholder.Text=text;
            placeholder.Visible=true;
        }
        bool ShowPreview(Member m,string prefix) {
            if (!Win.Alive(m) || !Win.Here(m.H)) {
                ClearPreview("窗口已关闭或暂不可用");
                return false;
            }
            Member live=Win.Describe(m.H);
            displayed=live!=null && live.Same(m) ? live : m;
            var card=new PreviewCard(displayed) { Title=prefix+cfg.Label(displayed) };
            preview.SetCards(new[]{card},-1,1,true);
            placeholder.Visible=false;
            preview.Visible=true;
            return true;
        }
        void ShowCandidate() {
            var choice=targets.SelectedItem as Candidate;
            if (choice==null || Selected==null || Selected.Bound!=null) {
                ClearPreview("选择下方的窗口查看预览");
                return;
            }
            if (cfg.RecordFor(choice.Window)!=null || !ShowPreview(choice.Window,choice.Number+"  ")) {
                ClearPreview("该窗口暂时无法关联");
                message.Text="请重新选择或按 F5 刷新。";
                return;
            }
            attach.Enabled=true;
            message.Text="已选择 "+choice.Number+" 号窗口。可用上下方向键切换预览，确认后再关联。";
            if (ChatNames.IsChat(displayed)) ShowSession();
        }
        void ShowSession() {
            var result=ChatNames.Inspect(displayed);
            reading=result.Waiting;
            string key=SavedWindow.ChatKey(result.Name);
            string label=reading ? "正在识别会话名…" : (key=="" ? "未读到会话名，请还原窗口并显示完整标题，再按 F5。" :
                "聊天区顶部    "+result.Name);
            if (key!="" && Selected!=null) {
                if (cfg.Saved.Count(r=>r.Signature==key)>1) label+="    ·    重名，需手动确认";
                else if (key==Selected.Signature) label+="    ·    与记忆一致";
                else if (!String.IsNullOrEmpty(Selected.Signature)) label+="    ·    与记忆不同";
                else label+="    ·    可点击下方按钮核对";
            }
            message.Text=label;
        }
        void ConfirmSession() {
            var r=Selected;
            if (r==null || r.Bound==null || !ChatNames.IsChat(displayed) || !r.Bound.Same(displayed)) return;
            using (var dialog=new AliasDialog(displayed,r.Alias,scale,r)) {
                if (dialog.ShowDialog(this)!=DialogResult.OK || !Win.Alive(displayed)) return;
                if (dialog.MatchKey!="") r.Signature=dialog.MatchKey;
                cfg.Rename(displayed,dialog.Value);
                cfg.Capture(null);
                Changed=true;
                Reload(r);
            }
        }
        protected override void Dispose(bool disposing) {
            if (disposing) check.Dispose();
            base.Dispose(disposing);
        }
        SavedWindow Selected {
            get { return records.SelectedItems.Count==0 ? null : (SavedWindow)records.SelectedItems[0].Tag; }
        }
        void FitColumns() {
            int usable=Math.Max(160,records.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-D(4));
            records.Columns[0].Width=usable*38/100;
            records.Columns[1].Width=Math.Max(1,usable-records.Columns[0].Width-D(92));
            records.Columns[2].Width=D(92);
        }
        string NameOf(SavedWindow record) {
            return !String.IsNullOrWhiteSpace(record.Alias) ? record.Alias :
                (!String.IsNullOrWhiteSpace(record.App) ? record.App : "未命名窗口");
        }
        string GroupsOf(SavedWindow record) {
            var names=new List<string>();
            for (int i=0;i<cfg.Groups.Length;i++) {
                int position=cfg.Groups[i].Order.IndexOf(record.Id);
                if (position>=0) names.Add((i+1)+" "+cfg.Name(i)+"（第 "+(position+1)+" 个）");
            }
            return names.Count==0 ? "未分组" : String.Join("、",names);
        }
        void Reload(SavedWindow keep) {
            drawing=true;
            records.BeginUpdate();
            ListViewItem select=null;
            try {
                records.Items.Clear();
                int waiting=0;
                foreach (SavedWindow r in cfg.Saved.OrderBy(w=>w.Bound!=null)) {
                    bool pending=r.Bound==null;
                    if (pending) waiting++;
                    string groups=GroupsOf(r);
                    bool missing=ChatNames.IsChat(r.App) && (String.IsNullOrEmpty(r.Signature) || cfg.Saved.Count(o=>o.Signature==r.Signature)>1);
                    var item=new ListViewItem(new[]{NameOf(r),groups,pending ? "待恢复" : (missing ? "待核对" : "已关联")});
                    item.Tag=r;
                    item.ForeColor=pending ? Manager.Accent : Manager.Ink;
                    item.ToolTipText=NameOf(r)+"\n"+groups+"\n"+(pending ? r.App : cfg.Label(r.Bound));
                    records.Items.Add(item);
                    if (keep==r || select==null) select=item;
                }
                summary.Text="已记住 "+cfg.Saved.Count+" 个窗口     ·     "+waiting+" 个待恢复";
            } finally { records.EndUpdate(); }
            FitColumns();
            if (select!=null) {
                select.Selected=true;
                select.Focused=true;
                select.EnsureVisible();
            }
            drawing=false;
            ShowChoices();
        }
        void ShowChoices() {
            var r=Selected;
            forget.Enabled=r!=null;
            targets.Enabled=false;
            targets.Items.Clear();
            ClearPreview("选择下方的窗口查看预览");
            message.ForeColor=Manager.Muted;
            if (r==null) {
                placeholder.Text="窗口预览";
                message.Text=records.Items.Count==0 ? "还没有记录。可在主面板为窗口分组或改名。" : "请选择一条记录。";
                return;
            }
            if (r.Bound!=null) {
                message.Text=ShowPreview(r.Bound,"") ? "当前窗口    "+(displayed.Title ?? cfg.Label(displayed)) :
                    "当前窗口暂不可用，请按 F5 刷新。";
                if (ChatNames.IsChat(displayed)) { edit.Visible=true; ShowSession(); }
                return;
            }
            foreach (var m in windows.OrderByDescending(w=>String.Equals(w.App,r.App,StringComparison.OrdinalIgnoreCase))) {
                if (!Win.Alive(m) || !Win.Here(m.H) || cfg.RecordFor(m)!=null) continue;
                string number=(targets.Items.Count+1).ToString("00");
                targets.Items.Add(new Candidate { Window=m,Number=number,Label=number+"    "+m.App+"    ·    "+cfg.Label(m) });
            }
            targets.SelectedIndex=-1;
            targets.Enabled=targets.Items.Count!=0;
            if (!targets.Enabled) placeholder.Text="没有可关联的窗口";
            message.Text=targets.Enabled ? "同一应用的窗口排在前面。关联后将沿用原来的名称和分组。" :
                "没有可关联的窗口。打开目标窗口后，按 F5 刷新。";
        }
        void RefreshWindows() {
            windows=Win.Visible();
            if (ChatNames.IsChat(displayed)) ChatNames.Inspect(displayed,true);
            Reload(Selected);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key) {
            if (key==Keys.F5) { RefreshWindows(); return true; }
            return base.ProcessCmdKey(ref msg,key);
        }
        void Attach() {
            var record=Selected;
            var choice=targets.SelectedItem as Candidate;
            if (record==null || choice==null) return;
            var m=choice.Window;
            if (!cfg.Saved.Contains(record) || record.Bound!=null || !Win.Alive(m) || !Win.Here(m.H) ||
                cfg.RecordFor(m)!=null || !cfg.Attach(record,m)) {
                RefreshWindows();
                message.ForeColor=Manager.Red;
                message.Text="窗口或记录已变更，未能关联。请重新选择。";
                return;
            }
            Changed=true;
            Reload(record);
            message.Text="已关联    "+choice.Label;
        }
        void Forget() {
            var record=Selected;
            if (record==null || !cfg.Saved.Contains(record)) return;
            string text="忘记「"+NameOf(record)+"」？\n"+GroupsOf(record)+
                "\n\n这会移除它在所有项目组中的记录和自定义名称。已打开的窗口会保持打开。";
            if (MessageBox.Show(this,text,"忘记窗口记录",MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            cfg.Forget(record);
            Changed=true;
            Reload(null);
            message.Text="已忘记「"+NameOf(record)+"」。";
        }
    }
}
