using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RustyGestures
{
    // rustyfiles 1.3.4 switcher/layout.rs and select.rs (MIT).
    // Ask Windows for the actual panel dimensions. Its last row may be short.
    internal sealed class PanelGrid
    {
        internal readonly int Columns, Rows, Count;
        internal int Index { get; private set; }
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Native.Bounds bounds);

        PanelGrid(int columns,int rows,int cards,bool frontListed)
        {
            Columns=columns;
            Rows=rows;
            Count=cards;
            Index=frontListed && cards>1 ? 1 : 0;
        }

        static int Pixels(double dip,double scale)
        {
            return (int)Math.Round(dip*scale,MidpointRounding.AwayFromZero);
        }

        internal static PanelGrid Fit(int w,int h,uint dpi,int cards,bool frontListed)
        {
            if(w<=0 || h<=0 || dpi<48 || dpi>960 || cards<1 || cards>10000) return null;
            double scale=dpi/96d;
            int gap=Pixels(12,scale), pad=Pixels(24,scale);
            int width=w-2*pad+gap, height=h-2*pad+gap;
            for(int step=20;step>=10;step--)
            {
                int cw=Pixels(224*step/20d,scale)+gap, ch=Pixels(176*step/20d,scale)+gap;
                int cols=(width+cw/2)/cw, rows=(height+ch/2)/ch;
                if(cols<1 || rows<1 || Math.Abs(cols*cw-width)>cols+1 || Math.Abs(rows*ch-height)>rows+1) continue;
                if((rows-1)*cols<cards && cards<=rows*cols) return new PanelGrid(cols,rows,cards,frontListed);
            }
            return null;
        }

        internal static int CardCount(string line)
        {
            if (string.IsNullOrEmpty(line)) return 0;
            // A changed log format must not reuse a count from an earlier preview.
            line = line.TrimEnd('\r', '\n');
            int end = line.LastIndexOf(" cards, ", StringComparison.Ordinal);
            if (end < 1) return 0;
            int start = line.LastIndexOf("; ", end, StringComparison.Ordinal);
            if (start < 0 || start + 2 >= end || line.IndexOf('\n', start) >= 0) return 0;
            int n;
            return int.TryParse(line.Substring(start + 2, end - start - 2), out n) && n > 0 ? n : 0;
        }

        static string LogTail()
        {
            try
            {
                using(var file=new FileStream(Path.Combine(PanelStart.Profile,"rustyfiles.log"),FileMode.Open,
                    FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                {
                    file.Position=Math.Max(0,file.Length-1024);
                    using(var reader=new StreamReader(file,Encoding.UTF8)) return reader.ReadToEnd();
                }
            }
            catch(IOException) { return null; }
            catch(UnauthorizedAccessException) { return null; }
        }

        internal static PanelGrid Resolve(int width, int height, uint dpi, bool front, string log, Func<int> windowCount)
        {
            return Fit(width, height, dpi, CardCount(log), front) ??
                   Fit(width, height, dpi, windowCount(), front);
        }

        internal static PanelGrid Read(IntPtr hwnd,IntPtr previous)
        {
            Native.Bounds b;
            if(!GetClientRect(hwnd,out b)) return null;
            uint dpi=GetDpiForWindow(hwnd);
            bool front=AppWindow.Read(Native.GetAncestor(previous,3))!=null;
            return Resolve(b.Right, b.Bottom, dpi, front, LogTail(), () => AppWindow.List().Count);
        }

        // Left/right follow the native sequence. At a vertical edge do not post
        // an arrow because rustyfiles would wrap to the opposite row.
        internal bool Move(int dx,int dy)
        {
            if(dx!=0) Index=(Index+Math.Sign(dx)+Count)%Count;
            else {
                int row=Index/Columns+Math.Sign(dy);
                if(dy==0 || row<0 || row>=Rows) return false;
                Index=Math.Min(Count-1,row*Columns+Index%Columns);
            }
            return true;
        }
    }
}
