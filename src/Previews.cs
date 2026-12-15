using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowGroups {
    // DWM composites the source directly into the host form's client area.
    // Never capture pixels, call PrintWindow, or restore a window for preview.
    sealed class LiveImage : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct Rect {
            public int Left, Top, Right, Bottom;
            public Rect(Rectangle r) { Left=r.Left; Top=r.Top; Right=r.Right; Bottom=r.Bottom; }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Properties {
            public uint Flags;
            public Rect Destination, Source;
            public byte Opacity;
            public int Visible, ClientOnly;
        }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest,IntPtr source,out IntPtr token);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr token);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr token,out Size sz);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr token,ref Properties props);
        IntPtr token;
        Rectangle last;
        public bool Active { get { return token!=IntPtr.Zero; } }
        internal static int PropertySize { get { return Marshal.SizeOf(typeof(Properties)); } }
        internal static Rectangle Fit(Rectangle available,Size src) {
            if (src.Width<=0 || src.Height<=0 || available.Width<=0 || available.Height<=0) return Rectangle.Empty;
            // Some DWM versions clip a small source in later columns if asked to upscale.
            double factor=Math.Min(1.0,Math.Min((double)available.Width/src.Width,(double)available.Height/src.Height));
            int w=Math.Max(1,(int)Math.Round(src.Width*factor)), h=Math.Max(1,(int)Math.Round(src.Height*factor));
            return new Rectangle(available.X+(available.Width-w)/2,available.Y+(available.Height-h)/2,w,h);
        }
        public void Display(IntPtr host,Member m,Rectangle available) {
            if (!Win.Alive(m) || !Win.Here(m.H) || available.Width<2 || available.Height<2) { Dispose(); return; }
            if (token==IntPtr.Zero) {
                IntPtr value;
                if (DwmRegisterThumbnail(host,m.H,out value)!=0 || value==IntPtr.Zero) return;
                token=value;
            }
            Size src;
            if (DwmQueryThumbnailSourceSize(token,out src)!=0 || src.Width<1 || src.Height<1) { Dispose(); return; }
            Rectangle dest=Fit(available,src);
            if (dest==last) return;
            var p=new Properties { Flags=1|4|8|16, Destination=new Rect(dest),Opacity=255,Visible=1,ClientOnly=0 };
            if (DwmUpdateThumbnailProperties(token,ref p)!=0) { Dispose(); return; }
            last=dest;
        }
        public void Dispose() {
            if (token!=IntPtr.Zero) DwmUnregisterThumbnail(token);
            token=IntPtr.Zero;
            last=Rectangle.Empty;
        }
    }

    enum GridKind { Manage, Switch, Quick }
    sealed class PreviewCard {
        public Member Window;
        public string Title, App, Groups;
        public bool Included;
        public PreviewCard(Member m) {
            Window=m;
            Title=String.IsNullOrWhiteSpace(m.Title) ? "窗口 "+m.Handle.ToString("X") : m.Title;
            App=m.App ?? "PID "+m.Pid;
            Groups="";
        }
    }

    sealed class PreviewGrid : Control {
        readonly GridKind kind;
        readonly List<PreviewCard> cards=new List<PreviewCard>();
        readonly Dictionary<int,Rectangle> boxes=new Dictionary<int,Rectangle>();
        readonly Dictionary<int,LiveImage> images=new Dictionary<int,LiveImage>();
        readonly ToolTip tip=new ToolTip { InitialDelay=430,ReshowDelay=100,ShowAlways=true };
        readonly Timer refresh=new Timer { Interval=1200 };
        readonly float scale;
        readonly Font main,small,bold;
        readonly Color bright=Color.FromArgb(91,188,255), dark=Color.FromArgb(24,33,48);
        int page, capacity=1, columns=1, highlight=-1, hover=-1, cursor=-1;
        Rectangle prev,next;
        internal Action<int> Choose, RenameWindow;
        internal string CardTitle(int i) { return cards[i].Title; }
        internal int Total { get { return cards.Count; } }
        internal int ActiveImages { get { return images.Values.Count(x=>x.Active); } }
        internal int Slots { get { return boxes.Count; } }
        internal int Page { get { return page; } }
        internal int Pages { get { return Math.Max(1,(Total+capacity-1)/capacity); } }
        internal int Highlight { get { return highlight; } }
        internal Rectangle Slot(int index) { return boxes[index]; }
        internal int D(int n) { return (int)Math.Round(n*scale); }
        bool darkMode { get { return kind==GridKind.Switch; } }
        bool manage { get { return kind==GridKind.Manage; } }
        public PreviewGrid(GridKind style,float dpi) {
            kind=style;
            scale=dpi;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.UserPaint|
                ControlStyles.AllPaintingInWmPaint,true);
            // A switcher card must not take keyboard focus from the original application.
            SetStyle(ControlStyles.Selectable,!darkMode);
            BackColor=darkMode ? dark : Color.White;
            main=new Font("Microsoft YaHei UI",D(14),FontStyle.Regular,GraphicsUnit.Pixel);
            small=new Font("Microsoft YaHei UI",D(12),FontStyle.Regular,GraphicsUnit.Pixel);
            bold=new Font("Microsoft YaHei UI",D(14),FontStyle.Bold,GraphicsUnit.Pixel);
            TabStop=manage;
            AccessibleName=manage ? "勾选窗口缩略图" : "窗口预览";
            refresh.Tick+=delegate { UpdateImages(); };
        }
        internal void SetCards(IEnumerable<PreviewCard> values,int selected,int cols,bool resetPage) {
            Release();
            cards.Clear(); cards.AddRange(values);
            highlight=selected; hover=-1;
            if (resetPage) { page=0; cursor=-1; }
            if (cursor>=Total) cursor=Total-1;
            columns=Math.Max(1,cols);
            tip.RemoveAll();
            Reflow();
        }
        internal void Membership(int index,bool added,string membership) {
            if (index<0 || index>=Total) return;
            cards[index].Included=added; cards[index].Groups=membership;
            Invalidate();
        }
        internal void SelectCard(int i) { highlight=i; Invalidate(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Reflow(); }
        protected override void OnHandleDestroyed(EventArgs e) { Release(); base.OnHandleDestroyed(e); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Reflow(); }
        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); UpdateImages(); }
        protected override void OnVisibleChanged(EventArgs e) {
            base.OnVisibleChanged(e);
            if (!Visible) Release(); else Reflow();
        }
        internal void Reflow() {
            if (images==null || IsDisposed || Disposing || scale==0) return;
            boxes.Clear();
            int gap=D(10), avail=Height, rows;
            if (manage) {
                columns=Math.Max(1,(Width+gap)/D(212));
                rows=Math.Max(1,(Height+gap)/D(158));
                if (Total>columns*rows) {
                    avail=Math.Max(1,Height-D(36));
                    rows=Math.Max(1,(avail+gap)/D(158));
                }
                capacity=columns*rows;
                page=Math.Max(0,Math.Min(page,Pages-1));
                prev=new Rectangle(Width-D(160),Height-D(31),D(76),D(30));
                next=new Rectangle(Width-D(76),Height-D(31),D(76),D(30));
            } else {
                capacity=Math.Max(1,Total);
                rows=Math.Max(1,(Total+columns-1)/columns);
                gap=Math.Min(gap,Math.Min(Math.Max(0,Width/(columns*6)),Math.Max(0,avail/(rows*6))));
            }
            int w=Math.Max(1,(Width+gap)/columns-gap), h=Math.Max(1,(avail+gap)/rows-gap);
            if (manage) h=Math.Min(h,D(230));
            for(int j=0;j<capacity && page*capacity+j<Total;j++) {
                int col=j%columns, row=j/columns;
                int count=darkMode ? Math.Min(columns,Total-row*columns) : columns;
                int offset=(Width-(w+gap)*count+gap)/2;
                boxes[page*capacity+j]=new Rectangle(offset+col*(w+gap),row*(h+gap),w,h);
            }
            UpdateImages();
            Invalidate();
        }
        Rectangle Picture(Rectangle r) {
            int margin=Math.Min(D(7),Math.Max(1,r.Width/14));
            int footer=r.Height>=D(108) ? D(52) : (r.Height>=D(66) ? D(29) : (darkMode && r.Height>=D(40) ? D(20) : margin));
            return new Rectangle(r.X+margin,r.Y+margin,Math.Max(1,r.Width-margin*2),Math.Max(1,r.Height-margin-footer));
        }
        internal void UpdateImages() {
            if (images==null || !IsHandleCreated || IsDisposed || Disposing || !Visible) return;
            Form form=FindForm();
            if (form==null || !form.IsHandleCreated || !form.Visible || form.WindowState==FormWindowState.Minimized) {
                Release(); return;
            }
            foreach(int i in images.Keys.Where(idx=>!boxes.ContainsKey(idx)).ToArray()) {
                images[i].Dispose(); images.Remove(i);
            }
            foreach(var pair in boxes) {
                LiveImage live;
                if (!images.TryGetValue(pair.Key,out live)) images.Add(pair.Key,live=new LiveImage());
                var target=form.RectangleToClient(RectangleToScreen(Picture(pair.Value)));
                bool old=live.Active;
                live.Display(form.Handle,cards[pair.Key].Window,target);
                if (live.Active!=old) Invalidate(pair.Value);
            }
            if (boxes.Count!=0 && !refresh.Enabled) refresh.Start();
        }
        internal void Release() {
            if (refresh!=null) refresh.Stop();
            if (images==null) return;
            foreach (var image in images.Values) image.Dispose();
            images.Clear();
        }
        internal void Turn(int by) {
            int n=Math.Max(0,Math.Min(Pages-1,page+by));
            if (n==page) return;
            page=n; hover=-1; cursor=page*capacity; tip.RemoveAll(); Reflow();
        }
        int Hit(Point p) {
            foreach (var kv in boxes) if (kv.Value.Contains(p)) return kv.Key;
            return -1;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if (!manage && !darkMode) return;
            int i=Hit(e.Location);
            Cursor=(i>=0 || (manage && Pages>1 && (prev.Contains(e.Location)||next.Contains(e.Location)))) ? Cursors.Hand : Cursors.Default;
            if (i==hover) return;
            hover=i;
            // Hover is independent of the keyboard selection used on Alt release.
            if (darkMode) { Invalidate(); return; }
            string note=i<0 ? "" : cards[i].Title;
            if (i>=0 && !String.IsNullOrEmpty(cards[i].Window.Title) && cards[i].Window.Title!=note)
                note+="\n"+cards[i].Window.Title;
            tip.SetToolTip(this,note); Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=-1; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (manage && e.Delta!=0) Turn(-Math.Sign(e.Delta)); }
        Rectangle RenameBox(Rectangle r) {
            return new Rectangle(r.Right-D(52),r.Bottom-D(26),D(46),D(23));
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if (darkMode) {
                if (e.Button!=MouseButtons.Left || !Visible || Choose==null) return;
                int card=Hit(e.Location);
                if (card<0) return;
                Capture=false;
                Choose(card);
                return;
            }
            if (!manage) return;
            int target=Hit(e.Location);
            if (target>=0 && RenameWindow!=null && (e.Button==MouseButtons.Right ||
                 (e.Button==MouseButtons.Left && RenameBox(boxes[target]).Contains(e.Location)))) {
                cursor=target;
                Focus();
                Capture=false;
                tip.Hide(this);
                RenameWindow(target);
                return;
            }
            if (e.Button!=MouseButtons.Left) return;
            Focus();
            if (Pages>1 && prev.Contains(e.Location)) { Turn(-1); return; }
            if (Pages>1 && next.Contains(e.Location)) { Turn(1); return; }
            int i=Hit(e.Location);
            if (i>=0 && Choose!=null) { cursor=i; Choose(i); Invalidate(); }
        }
        protected override bool IsInputKey(Keys k) {
            return k==Keys.Left || k==Keys.Right || k==Keys.Up || k==Keys.Down || k==Keys.Space || base.IsInputKey(k);
        }
        protected override void OnKeyDown(KeyEventArgs e) {
            base.OnKeyDown(e);
            if (!manage || Total==0) return;
            if (!boxes.ContainsKey(cursor)) cursor=page*capacity;
            switch(e.KeyCode) {
                case Keys.PageUp: Turn(-1); break;
                case Keys.PageDown: Turn(1); break;
                case Keys.Left: cursor--; break;
                case Keys.Right: cursor++; break;
                case Keys.Up: cursor-=columns; break;
                case Keys.Down: cursor+=columns; break;
                case Keys.F2: if (RenameWindow!=null) RenameWindow(cursor); e.Handled=true; return;
                case Keys.Space: if (Choose!=null) Choose(cursor); break;
                default: return;
            }
            cursor=Math.Max(0,Math.Min(Total-1,cursor));
            if (page!=cursor/capacity) { page=cursor/capacity; Reflow(); }
            e.Handled=true; e.SuppressKeyPress=true; Invalidate();
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (!boxes.ContainsKey(cursor)) cursor=page*capacity; Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        static void DrawText(Graphics g,string s,Font f,Rectangle r,Color c,bool center) {
            if (r.Width<1 || r.Height<1) return;
            TextRenderer.DrawText(g,s,f,r,c,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|
                TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding|(center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
        void Plate(Graphics g,Rectangle r,Color fill,Color line,int thickness) {
            if (r.Width<3 || r.Height<3) return;
            int pad=(thickness+1)/2;
            r.Inflate(-pad,-pad);
            int a=Math.Min(D(15),Math.Min(r.Width,r.Height));
            if (a<=0) return;
            using (var shape=new GraphicsPath()) using (var brush=new SolidBrush(fill)) using (var pen=new Pen(line,thickness)) {
                shape.AddArc(r.X,r.Y,a,a,180,90); shape.AddArc(r.Right-a,r.Y,a,a,270,90);
                shape.AddArc(r.Right-a,r.Bottom-a,a,a,0,90); shape.AddArc(r.X,r.Bottom-a,a,a,90,90); shape.CloseFigure();
                g.FillPath(brush,shape); g.DrawPath(pen,shape);
            }
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            Graphics g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
            if (Total==0) DrawText(g,"没有匹配的窗口",main,ClientRectangle,Manager.Muted,true);
            foreach (var pair in boxes) {
                int i=pair.Key;
                PreviewCard card=cards[i];
                bool selected=darkMode ? i==highlight : card.Included;
                bool over=hover==i || (Focused && cursor==i);
                Rectangle r=pair.Value;
                Color bg=darkMode ? (selected ? (over ? Color.FromArgb(50,93,138) : Color.FromArgb(37,67,103)) :
                    (over ? Color.FromArgb(58,77,101) : Color.FromArgb(40,52,71))) :
                    (selected ? Color.FromArgb(232,243,255) : (over ? Manager.Slate : Color.White));
                Color line=darkMode ? (over ? Color.FromArgb(223,239,255) : (selected ? bright : Color.FromArgb(57,73,94))) :
                    (selected || over ? Manager.Accent : Color.FromArgb(213,222,232));
                Plate(g,r,bg,line,selected ? D(darkMode ? 3 : 2) : (darkMode && over ? D(2) : 1));
                Rectangle pic=Picture(r);
                using (var brush=new SolidBrush(darkMode ? Color.FromArgb(16,23,34) : Color.FromArgb(238,242,247))) g.FillRectangle(brush,pic);
                if (!images.ContainsKey(i) || !images[i].Active)
                    DrawText(g,"暂无预览",small,pic,darkMode ? Color.LightGray : Manager.Muted,true);
                int x=r.Left+D(11), end=r.Right-D(10);
                if (manage) {
                    int size=D(18), y=pic.Bottom+D(7);
                    var check=new Rectangle(end-size,y,size,size);
                    using(var b=new SolidBrush(selected ? Manager.Accent : Color.White)) g.FillEllipse(b,check);
                    using(var pen=new Pen(selected ? Manager.Accent : Color.FromArgb(150,167,190),D(1))) g.DrawEllipse(pen,check);
                    if (selected) using(var pen=new Pen(Color.White,D(2))) {
                        g.DrawLines(pen,new[] { new Point(check.Left+D(4),y+D(9)),new Point(check.Left+D(8),y+D(13)),new Point(check.Left+D(15),y+D(5)) });
                    }
                    end-=D(26);
                }
                if (r.Height>=D(66)) {
                    DrawText(g,card.Title,selected ? bold : main,new Rectangle(x,pic.Bottom+D(4),end-x,D(22)),
                        darkMode ? Color.White : Manager.Ink,false);
                }
                else if (darkMode && r.Height>=D(40)) {
                    DrawText(g,card.Title,small,new Rectangle(r.Left+D(4),pic.Bottom,r.Width-D(8),D(19)),Color.White,true);
                }
                if (r.Height>=D(108)) {
                    string detail=card.App+(Win.IsIconic(card.Window.H) ? "  ·  已最小化" : "");
                    if (manage && card.Groups.Length!=0) detail+="  ·  组 "+card.Groups;
                    if (darkMode) detail=(i+1)+"   "+detail;
                    if (manage) DrawText(g,"改名",small,RenameBox(r),Manager.Accent,true);
                    DrawText(g,detail,small,new Rectangle(x,pic.Bottom+D(25),r.Right-x-D(manage ? 54 : 8),D(20)),
                        darkMode ? (selected ? bright : Color.FromArgb(193,206,225)) : (selected ? Manager.Accent : Manager.Muted),false);
                }
            }
            if (manage && Pages>1) {
                DrawText(g,"共 "+Total+" 个窗口     "+(page+1)+" / "+Pages+" 页    ·    滚轮翻页",small,
                    new Rectangle(2,prev.Top,prev.X-5,prev.Height),Manager.Muted,false);
                Plate(g,prev,Manager.Slate,Manager.Slate,1); Plate(g,next,Manager.Slate,Manager.Slate,1);
                DrawText(g,"上一页",small,prev,page==0 ? Color.Gray : Manager.Accent,true);
                DrawText(g,"下一页",small,next,page==Pages-1 ? Color.Gray : Manager.Accent,true);
            }
        }
        protected override void Dispose(bool disposing) {
            if (disposing && !IsDisposed) {
                Release(); refresh.Dispose(); tip.Dispose(); main.Dispose(); small.Dispose(); bold.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
