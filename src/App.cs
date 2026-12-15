using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WindowGroups {
    static class App {
        const string Instance = @"Local\WindowGroups.A215E4D6.1";
        [STAThread]
        static void Main(string[] args) {
            Win.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var single = new Mutex(false,Instance))
            using (var open = new EventWaitHandle(false,EventResetMode.AutoReset,Instance+".Show")) {
                try {
                    if (!single.WaitOne(0)) { open.Set(); return; }
                } catch (AbandonedMutexException) { /* Previous instance crashed, mutex is now ours. */ }
                try {
                    Win.Init();
                    string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "WindowGroups","groups.xml");
                    Settings cfg;
                    try {
                        cfg = Settings.Read(path);
                        // Import the previous live-only format before removing any stale handles.
                        cfg.Capture(null);
                        cfg.DetachClosed(m=>m.Born!=0 && Win.Alive(m));
                    } catch (Exception err) {
                        MessageBox.Show("无法读取分组，原文件已保留。\n" + path + "\n" + err.Message, "窗口分组");
                        return;
                    }
                    using (var panel = new Manager(cfg,path)) {
                        var h = panel.Handle;
                        RegisteredWaitHandle callback = ThreadPool.RegisterWaitForSingleObject(open, delegate {
                            try { panel.BeginInvoke(new Action(panel.Open)); } catch (InvalidOperationException) {}
                        }, null,-1,false);
                        try {
                            if (args.Contains("--tray")) {
                                using (var context=new ApplicationContext()) {
                                    panel.FormClosed+=delegate { context.ExitThread(); };
                                    panel.InitializeRuntime();
                                    Application.Run(context);
                                }
                            } else Application.Run(panel);
                        } finally { callback.Unregister(null); }
                    }
                } finally { single.ReleaseMutex(); }
            }
        }
    }

    // No-focus notification for a shortcut used outside the panel.
    sealed class Hint : Form {
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer();
        readonly Label text;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x20; return p; }
        }
        public Hint() {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(26,45,63);
            text = new Label { AutoEllipsis=true, UseMnemonic=false, ForeColor=Color.White,
                Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei UI",10,FontStyle.Bold) };
            Controls.Add(text);
            clock.Tick += delegate { clock.Stop(); Hide(); };
        }
        public void Tell(string message, bool error) {
            clock.Stop();
            text.Text=message;
            BackColor = error ? Color.FromArgb(141,49,38) : Color.FromArgb(26,45,63);
            var area = Screen.FromHandle(Win.GetForegroundWindow()).WorkingArea;
            var size = TextRenderer.MeasureText(message,text.Font);
            int width=Math.Min(area.Width-20,size.Width+48);
            int height=size.Height+26;
            Bounds=new Rectangle(area.Left+(area.Width-width)/2,area.Bottom-height-46,width,height);
            if (!Visible) Show();
            clock.Interval=error ? 2750 : 870;
            clock.Start();
        }
        protected override void Dispose(bool disposing) { if (disposing) clock.Dispose(); base.Dispose(disposing); }
    }

    sealed class QuickPick : Form {
        readonly Action<int> choose;
        public QuickPick(Member m, Settings cfg, Action<int> action) {
            choose = action;
            Font = new Font("Microsoft YaHei UI",10);
            AutoScaleDimensions = new SizeF(96,96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Text = "按数字加入或移出项目组  ·  Esc 取消";
            BackColor = Color.White;
            TopMost = true;
            ClientSize = new Size(660,407);
            float dpi;
            using (var g=Graphics.FromHwnd(IntPtr.Zero)) dpi=g.DpiX/96f;
            var preview=new PreviewGrid(GridKind.Quick,dpi) { Bounds=new Rectangle(16,70,316,245) };
            Controls.Add(preview);
            preview.SetCards(new[]{ new PreviewCard(m) { Title=cfg.Label(m) } },-1,1,true);
            Controls.Add(new Label { Text="选择项目组", UseMnemonic=false, AutoEllipsis=true,
                ForeColor=Manager.Ink, Bounds=new Rectangle(358,14,286,28) });
            for (int i=0;i<9;i++) {
                int index=i;
                bool on=cfg.Groups[i].Index(m.Handle)>=0;
                var b = new Button { Text="  " + (i+1) + "      " + (on ? "✓  " : "    ") + cfg.Name(i),
                    UseMnemonic=false, FlatStyle=FlatStyle.Flat, TextAlign=ContentAlignment.MiddleLeft,
                    AutoEllipsis=true, Cursor=Cursors.Hand, ForeColor=on ? Manager.Accent : Manager.Ink,
                    BackColor=on ? Manager.Pale : Color.White, Bounds=new Rectangle(350,45+i*39,294,37) };
                b.FlatAppearance.BorderSize=0;
                b.Click += delegate { Pick(index); };
                Controls.Add(b);
            }
        }
        internal void Pick(int i) { Close(); choose(i); }
        protected override void OnDeactivate(EventArgs e) {
            base.OnDeactivate(e);
            if (Visible && !Disposing && !IsDisposed && IsHandleCreated) BeginInvoke(new Action(delegate { if (!IsDisposed && !ContainsFocus) Close(); }));
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key) {
            var code = key & Keys.KeyCode;
            if (code == Keys.Escape) { Close(); return true; }
            int i=(int)code-(int)Keys.D1;
            if (i<0 || i>=9) i=(int)code-(int)Keys.NumPad1;
            if (i>=0 && i<9) { Pick(i); return true; }
            return base.ProcessCmdKey(ref msg,key);
        }
    }
}
