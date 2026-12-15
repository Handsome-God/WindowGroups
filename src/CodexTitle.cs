using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using Windows.Media.Ocr;
using Windows.Globalization;
using Windows.Graphics.Imaging;

namespace WindowGroups {
    // The Codex desktop client uses ChatGPT.exe and the same caption on all its windows.
    // Its session dropdown is in the second header row. Only the glyphs to the left of
    // that row's down-chevron are passed to the local Windows recognizer.
    static class CodexTitle {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rect r);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        internal static bool IsCodex(Member m) {
            return m!=null && (String.Equals(m.App,"Codex",StringComparison.OrdinalIgnoreCase) ||
                (String.Equals(m.App,"ChatGPT",StringComparison.OrdinalIgnoreCase) &&
                (m.Program??"").IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0));
        }
        internal static string Read(Member m) {
            if (Win.IsIconic(m.H) || !Win.Alive(m)) return "";
            Rect client;
            if (!GetClientRect(m.H,out client) || client.Right<240) return "";
            double scale=Math.Max(1,GetDpiForWindow(m.H)/96.0);
            int height=(int)Math.Ceiling(85*scale);
            if (client.Bottom<height) return "";
            // Limit the destination surface to the header. Do not copy from the desktop.
            using(var top=new Bitmap(Math.Min(client.Right,(int)(1480*scale)),height,PixelFormat.Format32bppRgb)) {
                using(var g=Graphics.FromImage(top)) {
                    IntPtr dc=g.GetHdc();
                    try { if (!PrintWindow(m.H,dc,3)) return ""; }
                    finally { g.ReleaseHdc(dc); }
                }
                if (!Win.Alive(m) || Win.IsIconic(m.H)) return "";
                return Recognize(top,scale);
            }
        }
        struct Span {
            internal int L,R,T,B;
            internal int Width { get { return R-L+1; } }
            internal int Height { get { return B-T+1; } }
        }
        static bool Chevron(Span run,int[] bottom,double scale) {
            if (run.Width<4*scale || run.Width>10*scale || run.Height<2*scale ||
                run.Height>6*scale || run.Height>run.Width*.8) return false;
            int mid=(run.L+run.R)/2;
            int tip=Math.Max(bottom[mid],bottom[mid+1]);
            if (tip-bottom[run.L]<run.Width*.21 || tip-bottom[run.R]<run.Width*.21) return false;
            for (int x=run.L;x<run.R;x++) {
                int diff=bottom[x+1]-bottom[x];
                if ((x<mid && diff< -1) || (x>mid && diff>1)) return false;
            }
            return true;
        }
        internal static Rectangle Locate(Bitmap image,double scale) {
            int width=image.Width, height=Math.Min(image.Height,(int)Math.Ceiling(85*scale));
            if (height<60*scale || width<150) return Rectangle.Empty;
            int stride;
            byte[] pixels;
            var data=image.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try {
                stride=data.Stride;
                pixels=new byte[stride*height];
                Marshal.Copy(data.Scan0,pixels,0,pixels.Length);
            } finally { image.UnlockBits(data); }
            // Try the normal window, maximized window and scaled content offsets.
            Rectangle collapsed=Rectangle.Empty;
            foreach(int center in new int[]{59,53,65,47,71,75,42}) {
                int y1=(int)((center-11)*scale),y2=Math.Min(height-1,(int)((center+11)*scale));
                if (y2<=y1 || y1>=height) continue;
                int[] bottom=new int[width];
                var runs=new List<Span>();
                Span s=new Span();
                bool inside=false;
                for (int x=0;x<width;x++) {
                    int top=height,bot=-1;
                    int bg=pixels[y1*stride+x*4+1];
                    for(int y=y1+1;y<=y2;y++) {
                        if (Math.Abs(pixels[y*stride+x*4+1]-bg)<43) continue;
                        top=Math.Min(top,y); bot=y;
                    }
                    bottom[x]=bot;
                    if (bot>=0) {
                        if (!inside) s=new Span { L=x,T=top,B=bot };
                        s.R=x; s.T=Math.Min(s.T,top); s.B=Math.Max(s.B,bot);
                        inside=true;
                    } else if (inside) { runs.Add(s); inside=false; }
                }
                for (int i=1;i<runs.Count;i++) {
                    var arrow=runs[i];
                    if (!Chevron(arrow,bottom,scale)) continue;
                    if (i+1<runs.Count && runs[i+1].L-arrow.R<4*scale) continue;
                    var last=runs[i-1];
                    int gap=arrow.L-last.R;
                    if (gap<6*scale || gap>19*scale || last.Height<5*scale) continue;
                    int k=i-1;
                    while (k>0 && runs[k].L-runs[k-1].R<15*scale) k--;
                    int left=runs[k].L,top=height,bot=0;
                    if (left>660*scale || last.R-left<7*scale) continue;
                    for(int j=k;j<i;j++) { top=Math.Min(top,runs[j].T); bot=Math.Max(bot,runs[j].B); }
                    if (bot-top<7*scale || bot-top>19*scale || Math.Abs(arrow.T+arrow.B-top-bot)>7*scale) continue;
                    if (bot==y2 || top<=y1+1) continue;
                    if (left<150*scale) { collapsed=Rectangle.FromLTRB(left,top,last.R+1,bot+1); continue; }
                    return Rectangle.FromLTRB(left,top,last.R+1,bot+1);
                }
            }
            return collapsed;
        }
        internal static string Recognize(Bitmap image,double scale) {
            Rectangle rect=Locate(image,scale);
            if (rect.IsEmpty) return "";
            double factor=Math.Min(3,40.0/rect.Height);
            int w=(int)Math.Round(rect.Width*factor),h=(int)Math.Round(rect.Height*factor);
            if (w<=0 || w+32>OcrEngine.MaxImageDimension) return "";
            using(var crop=new Bitmap(w+32,h+32,PixelFormat.Format32bppArgb)) {
                using(var g=Graphics.FromImage(crop)) {
                    g.Clear(image.GetPixel(Math.Max(0,rect.Left-3),rect.Top));
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image,new Rectangle(16,16,w,h),rect,GraphicsUnit.Pixel);
                }
                var data=crop.LockBits(new Rectangle(Point.Empty,crop.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                byte[] buffer=new byte[data.Stride*crop.Height];
                try { Marshal.Copy(data.Scan0,buffer,0,buffer.Length); } finally { crop.UnlockBits(data); }
                using(var software=SoftwareBitmap.CreateCopyFromBuffer(buffer.AsBuffer(),BitmapPixelFormat.Bgra8,crop.Width,crop.Height,BitmapAlphaMode.Ignore)) {
                    var engine=OcrEngine.TryCreateFromLanguage(new Language("zh-CN")) ?? OcrEngine.TryCreateFromUserProfileLanguages();
                    if (engine==null) return "";
                    var task=engine.RecognizeAsync(software).AsTask();
                    if (!task.Wait(3000)) return "";
                    var lines=task.Result.Lines;
                    if (lines.Count!=1 || lines[0].Words.Count==0) return "";
                    var words=lines[0].Words;
                    var final=words[words.Count-1].BoundingRect;
                    if (words[0].BoundingRect.X>30 || final.X+final.Width<w+2) return "";
                    return ChatNames.Clean(Regex.Replace(lines[0].Text,@"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])",""));
                }
            }
        }
    }
}
