using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowGroups {
    // Each row owns its cursor for one hold of Alt. The saved selection is committed by Manager.
    sealed class SwitchView : Form {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        internal static bool AltDown() { return GetAsyncKeyState(0x12)<0; }
        internal static bool EscapeDown() { return GetAsyncKeyState(0x1B)<0; }
        sealed class Row {
            internal int Number, Position;
            internal bool Visited;
            internal string Name;
            internal Label Badge, Caption;
            internal PreviewGrid Grid;
            internal List<PreviewCard> Cards=new List<PreviewCard>();
        }

        readonly float scale;
        readonly Label header,number,guide;
        readonly Row[] rows=new Row[9];
        readonly List<Row> shown=new List<Row>();
        readonly Color accent=Color.FromArgb(108,200,255), quiet=Color.FromArgb(183,199,220);
        Row current;
        internal Action<int,Member> Clicked;
        internal int GroupIndex { get { return current.Number; } }
        internal Member Target { get { return current.Cards[current.Position].Window; } }
        internal string TargetName { get { return current.Cards[current.Position].Title; } }
        internal int Count { get { return current.Cards.Count; } }
        internal int Highlight { get { return current.Position; } }
        internal PreviewGrid Grid { get { return current.Grid; } }
        internal PreviewGrid GridFor(int index) { return rows[index].Grid; }
        internal int[] GroupNumbers { get { return shown.Select(r=>r.Number).ToArray(); } }
        internal int ImageCount { get { return rows.Sum(r=>r.Grid.ActiveImages); } }
        int D(int n) { return (int)Math.Round(n*scale); }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p=base.CreateParams; p.ExStyle |= 0x08000000|0x80; return p; }
        }
        protected override void WndProc(ref Message m) {
            // WM_MOUSEACTIVATE: deliver the click without activating the overlay.
            if (m.Msg==0x21) { m.Result=new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        Label Caption(int px,Color color,FontStyle style,ContentAlignment alignment) {
            var label=new Label { UseMnemonic=false,AutoEllipsis=true,ForeColor=color,TextAlign=alignment,
                Font=new Font("Microsoft YaHei UI",D(px),style,GraphicsUnit.Pixel),Padding=Padding.Empty };
            Controls.Add(label);
            return label;
        }
        internal SwitchView(float dpi) {
            scale=dpi;
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;
            TopMost=true;
            BackColor=Color.FromArgb(24,33,48);
            header=Caption(17,Color.White,FontStyle.Bold,ContentAlignment.MiddleLeft);
            number=Caption(15,accent,FontStyle.Bold,ContentAlignment.MiddleRight);
            guide=Caption(13,quiet,FontStyle.Regular,ContentAlignment.MiddleCenter);
            for (int i=0;i<9;i++) {
                var row=rows[i]=new Row { Number=i,Grid=new PreviewGrid(GridKind.Switch,dpi) };
                row.Grid.Choose=delegate(int pos) {
                    if (!Visible || !row.Grid.Visible || pos<0 || pos>=row.Cards.Count) return;
                    // Manager dismisses the overlay before committing the exact clicked member.
                    if (Clicked!=null) Clicked(row.Number,row.Cards[pos].Window);
                };
                row.Badge=Caption(17,accent,FontStyle.Bold,ContentAlignment.MiddleCenter);
                row.Badge.Text=(i+1).ToString();
                row.Caption=Caption(14,quiet,FontStyle.Bold,ContentAlignment.MiddleLeft);
                Controls.Add(row.Grid);
                row.Grid.Visible=row.Caption.Visible=row.Badge.Visible=false;
            }
            current=rows[0];
        }
        internal bool Present(Settings cfg,int index,Member selected,IntPtr screenWindow,string chooser,bool overview) {
            if (Visible) Dismiss();
            shown.Clear();
            var known=new Dictionary<long,Member>();
            foreach (var r in rows) {
                if (!overview && r.Number!=index) continue;
                var group=cfg.Groups[r.Number];
                r.Name=cfg.Name(r.Number);
                r.Visited=false;
                r.Cards.Clear();
                foreach (var m in group.Items) {
                    if (!Win.Alive(m) || !Win.Here(m.H)) continue;
                    Member live;
                    if (!known.TryGetValue(m.Handle,out live)) {
                        var fresh=Win.Describe(m.H);
                        live=fresh!=null && fresh.Same(m) ? fresh : m;
                        known[m.Handle]=live;
                    }
                    r.Cards.Add(new PreviewCard(live) { Title=cfg.Label(live) });
                }
                if (r.Cards.Count==0) continue;
                int at=r.Cards.FindIndex(c=>c.Window.Handle==group.Last);
                if (at<0) at=r.Cards.FindIndex(c=>c.Window.H==screenWindow);
                r.Position=Math.Max(0,at);
                shown.Add(r);
            }
            current=rows[index];
            if (!shown.Contains(current)) { Dismiss(); return false; }
            int initial=current.Cards.FindIndex(c=>c.Window.Same(selected));
            if (initial<0) { Dismiss(); return false; }
            current.Position=initial;
            current.Visited=true;
            var work=Screen.FromHandle(screenWindow).WorkingArea;
            int pad=D(17), top=D(50), bottom=D(42), side=D(149);
            int n=shown.Count, gap=D(n>5 ? 5 : 10), cols=shown.Max(r=>r.Cards.Count);
            int heightLimit=(int)(work.Height*.92)-top-bottom;
            int widthLimit=(int)(work.Width*.93)-pad*2-side;
            int rowH=Math.Max(12,Math.Min(D(n==1 ? 226 : 194),(heightLimit-(n-1)*gap)/n));
            int desired=Math.Min(D(316),Math.Max(D(156),(int)(rowH*1.56)));
            int width=Math.Max(64,Math.Min(widthLimit,Math.Max(D(396),desired*cols)));
            int contentW=width+side, totalW=contentW+2*pad, totalH=top+rowH*n+gap*(n-1)+bottom;
            int pitch=(width+D(10))/cols;
            SuspendLayout();
            Bounds=new Rectangle(work.X+(work.Width-totalW)/2,work.Y+(work.Height-totalH)/2,totalW,totalH);
            header.Bounds=new Rectangle(pad,D(4),contentW-D(120),top-D(9));
            number.Bounds=new Rectangle(pad+contentW-D(118),D(4),D(118),top-D(9));
            guide.Bounds=new Rectangle(pad,totalH-bottom,contentW,bottom);
            guide.Text=overview ? "按组号轮换  ·  反引号切换当前行  ·  松开 Alt 或点击确认  ·  Esc 取消" :
                "再按 "+(index+1)+" 切换     ·     松开 Alt 或点击确认     ·     Esc 取消";
            if (chooser.Contains("占用")) guide.Text=chooser+"   ·   松开 Alt 确认   ·   Esc 取消";
            for (int j=0;j<n;j++) {
                Row r=shown[j];
                int y=top+j*(rowH+gap), mid=y+rowH/2, size=Math.Min(D(34),rowH-2);
                r.Badge.Bounds=new Rectangle(pad,mid-size/2,size,size);
                r.Caption.Bounds=new Rectangle(pad+size+D(9),y,side-size-D(16),rowH);
                r.Caption.Text=r.Name;
                int widthRow=Math.Max(1,Math.Min(width,pitch*r.Cards.Count-D(10)));
                r.Grid.Bounds=new Rectangle(pad+side,y,widthRow,rowH);
                r.Grid.SetCards(r.Cards,-1,r.Cards.Count,true);
                r.Badge.Visible=r.Caption.Visible=r.Grid.Visible=true;
            }
            RefreshHighlight();
            ResumeLayout();
            Show();
            foreach(var row in shown) row.Grid.UpdateImages();
            Update();
            return true;
        }
        void RefreshHighlight() {
            foreach (Row row in shown) {
                bool active=row==current;
                row.Grid.SelectCard(active ? row.Position : -1);
                row.Badge.BackColor=active ? accent : Color.FromArgb(49,64,85);
                row.Badge.ForeColor=active ? BackColor : quiet;
                row.Caption.ForeColor=active ? accent : quiet;
            }
            header.Text=TargetName;
            number.Text="第 "+(GroupIndex+1)+" 组    "+(Highlight+1)+" / "+Count;
        }
        internal bool Advance() { return Advance(GroupIndex); }
        internal bool Advance(int group) {
            if (group<0 || group>=rows.Length) return false;
            Row r=rows[group];
            if (!shown.Contains(r)) return false;
            // A new row starts at its remembered member. Later presses keep moving that row.
            int start=r.Visited ? 1 : 0;
            for (int step=start;step<start+r.Cards.Count;step++) {
                int pos=(r.Position+step)%r.Cards.Count;
                Member m=r.Cards[pos].Window;
                if (!Win.Alive(m) || !Win.Here(m.H)) continue;
                r.Position=pos; r.Visited=true;
                current=r;
                RefreshHighlight();
                return true;
            }
            return false;
        }
        internal void Dismiss() {
            Hide();
            foreach(var r in shown) {
                r.Grid.Visible=r.Badge.Visible=r.Caption.Visible=false;
                r.Grid.SetCards(new PreviewCard[0],-1,1,true);
                r.Cards.Clear();
            }
            shown.Clear();
            header.Text="";
        }
    }
}
