using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowGroups {
    sealed class AliasDialog : Form {
        readonly TextBox input=new TextBox();
        internal string Value { get { return input.Text.Trim(); } }
        readonly TextBox session=new TextBox();
        readonly CheckBox useSession=new CheckBox();
        readonly Timer lookup=new Timer { Interval=200 };
        int bottom=360;
        internal string MatchKey { get { return useSession.Checked ? SavedWindow.ChatKey(session.Text) : ""; } }
        internal AliasDialog(Member member,string existing,float scale,SavedWindow record=null) {
            SuspendLayout();
            Font=new Font("Microsoft YaHei UI",10);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterParent;
            Text="窗口改名";
            ShowInTaskbar=false; MinimizeBox=MaximizeBox=false;
            BackColor=Color.White;
            ForeColor=Manager.Ink;
            bool chat=ChatNames.IsChat(member);
            if (chat) bottom+=108;
            ClientSize=new Size(460,bottom+58);
            var grid=new PreviewGrid(GridKind.Quick,scale){ Bounds=new Rectangle(20,15,420,222) };
            Controls.Add(grid);
            grid.SetCards(new[]{new PreviewCard(member)},-1,1,true);
            Controls.Add(new Label { Text="自定义名称",Bounds=new Rectangle(20,249,414,24) });
            input.Bounds=new Rectangle(20,275,420,30);
            input.MaxLength=48;
            input.Text=existing;
            input.AccessibleName="自定义名称";
            Controls.Add(input);
            Controls.Add(new Label { Text="所有组共用此名称。留空可恢复窗口原名。",ForeColor=Manager.Muted,
                Bounds=new Rectangle(20,312,420,35) });
            if (chat) {
                var info=new Label { Bounds=new Rectangle(20,405,428,49),ForeColor=Manager.Muted,Text="正在识别聊天区顶部的会话名…" };
                Controls.Add(info);
                Controls.Add(new Label { Text="重开时匹配的会话名",Bounds=new Rectangle(20,342,222,26) });
                useSession.Text="更新匹配名称";
                useSession.Bounds=new Rectangle(298,339,143,27);
                Controls.Add(useSession);
                session.MaxLength=200;
                session.Bounds=new Rectangle(20,370,420,30);
                session.AccessibleName="重开时匹配的会话名";
                Controls.Add(session);
                bool typed=false;
                session.TextChanged+=delegate {
                    if (!session.Modified) return;
                    typed=true;
                    useSession.Checked=SavedWindow.ChatKey(session.Text)!="";
                    info.Text="勾选后保存会话名用于下次匹配。显示别名不受影响。";
                };
                ChatNames.Inspect(member,true);
                lookup.Tick+=delegate {
                    var result=ChatNames.Inspect(member);
                    if (result.Waiting && !typed) return;
                    lookup.Stop();
                    if (typed) return;
                    session.Text=result.Name;
                    string key=SavedWindow.ChatKey(result.Name);
                    bool known=record!=null && !String.IsNullOrEmpty(record.Signature);
                    if (key=="") info.Text="未读到完整标题，可手动填写。留空时保留已有匹配。";
                    else if (known && record.Signature==key) info.Text="与已记住的会话名一致。修改显示别名不影响匹配。";
                    else if (known) info.Text="当前会话与已保存的不同。勾选「更新匹配名称」后保存即可替换。";
                    else info.Text="识别结果如有误可直接修改。勾选后保存以确认会话名。";
                };
                lookup.Start();
            }
            var reset=ButtonAt("恢复原名",20,108,false);
            reset.Click+=delegate { input.Clear(); useSession.Checked=false; DialogResult=DialogResult.OK; };
            var cancel=ButtonAt("取消",238,94,false);
            cancel.DialogResult=DialogResult.Cancel;
            CancelButton=cancel;
            var save=ButtonAt("保存",344,96,true);
            save.DialogResult=DialogResult.OK;
            AcceptButton=save;
            Shown+=delegate { input.Focus(); input.SelectAll(); };
            ResumeLayout();
        }
        protected override void Dispose(bool disposing) {
            if (disposing) lookup.Dispose();
            base.Dispose(disposing);
        }
        Button ButtonAt(string name,int x,int w,bool primary) {
            var b=new Button { Text=name,Bounds=new Rectangle(x,bottom,w,38),Cursor=Cursors.Hand,
                FlatStyle=FlatStyle.Flat,BackColor=primary ? Manager.Accent : Manager.Slate,
                ForeColor=primary ? Color.White : Manager.Ink };
            b.FlatAppearance.BorderSize=0;
            Controls.Add(b);
            return b;
        }
    }
}
