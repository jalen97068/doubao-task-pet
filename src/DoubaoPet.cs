// 豆包桌面宠物 —— 任务状态指示器
// 透明无边框置顶窗口，mouse 拖动 / 滚轮缩放 / 右键菜单
// 本地 HTTP 接口：POST http://127.0.0.1:8765/
//   {"status":"running","id":"chat-A"}   一个对话开始跑 → 头顶多一个问号
//   {"status":"done","id":"chat-A"}      该对话跑完 → 问号变绿色对勾并保留
//   {"status":"ack","id":"chat-A"}       用户已看过 → 移除对勾（点头顶对勾也会触发）
//   {"status":"clear"} / {"status":"error","id":"chat-A"}  清空 / 撤销某个对话
// 单文件 .NET Framework 4.x 实现，无第三方依赖。

using System;
using System.Collections.Generic;
using Microsoft.Win32;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("DoubaoPet")]
[assembly: AssemblyProduct("Doubao Desktop Pet")]
[assembly: AssemblyDescription("豆包任务状态指示器桌面宠物")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace DoubaoPet
{
    public enum PetState
    {
        Running = 1,
        Done = 2
    }

    public enum BubbleKind
    {
        None = 0,
        Check = 1,
        Cross = 2,
        Info = 3
    }

    // ---------------------------------------------------------------- P/Invoke
    static class Native
    {
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TOPMOST = 0x00000008;

        public const int ULW_ALPHA = 0x00000002;
        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;

        public const int WM_NCHITTEST = 0x0084;
        public const int HTTRANSPARENT = -1;
        public const int HTCLIENT = 1;
        public const int WM_MOUSEWHEEL = 0x020A;

        public const int WH_MOUSE_LL = 14;
        public const int WH_KEYBOARD_LL = 13;
        public const int WM_KEYDOWN = 0x0100;
        public const int WM_SYSKEYDOWN = 0x0104;
        public const int VK_RETURN = 0x0D;
        public const int VK_SHIFT = 0x10;
        public const int LOGPIXELSX = 88;

        public const int HWND_TOPMOST = -1;
        public const int HWND_NOTOPMOST = -2;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int cx;
            public int cy;
            public SIZE(int x, int y) { cx = x; cy = y; }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowsHookEx")]
        public static extern IntPtr SetWindowsHookExKb(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr ho);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        public const int EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        public delegate void WinEventDelegate(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmod,
            WinEventDelegate proc, uint idProcess, uint idThread, uint flags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hook);

        public const int GWL_STYLE = -16;

        public const int GWL_EXSTYLE = -20;
        public const uint GW_HWNDPREV = 3;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder name, int maxCount);

        [DllImport("user32.dll")]
        public static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        public static void TryEnableDpiAwareness()
        {
            try
            {
                // PER_MONITOR_AWARE_V2 = -4
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)) == false)
                {
                    SetProcessDPIAware();
                }
                return;
            }
            catch
            {
            }
            try { SetProcessDPIAware(); }
            catch { }
        }

        public static double GetSystemDpiScale()
        {
            try
            {
                IntPtr dc = GetDC(IntPtr.Zero);
                int dpi = GetDeviceCaps(dc, LOGPIXELSX);
                ReleaseDC(IntPtr.Zero, dc);
                if (dpi >= 96 && dpi <= 480) return dpi / 96.0;
            }
            catch
            {
            }
            return 1.0;
        }
    }

    // ---------------------------------------------------------------- 角色绘制
    static class PetArt
    {
        public const int LW = 300;          // 画布逻辑宽
        public const int LH = 380;          // 画布逻辑高
        public const int BOX_Y = 150;       // 宠物绘制区起点
        public const int BOX_H = 210;       // 宠物绘制区高度
        public const float CX = 150f;       // 宠物中轴
        public const float PIVOT_Y = 346f;  // 旋转/缩放支点（脚底）
        public const float HEAD_Y = 154f;   // 头顶锚点（气泡尾巴指向处）

        static GraphicsPath _body;
        static GraphicsPath _hit;

        public static GraphicsPath Body
        {
            get
            {
                if (_body == null) _body = BuildBody();
                return _body;
            }
        }

        public static GraphicsPath HitPath
        {
            get
            {
                if (_hit == null)
                {
                    _hit = (GraphicsPath)Body.Clone();
                    _hit.AddEllipse(96f, 331f, 46f, 23f);
                    _hit.AddEllipse(158f, 331f, 46f, 23f);
                    _hit.AddEllipse(48f, 276f, 42f, 46f);
                    _hit.AddEllipse(210f, 276f, 42f, 46f);
                    _hit.AddEllipse(132f, 150f, 36f, 46f);
                }
                return _hit;
            }
        }

        static GraphicsPath BuildBody()
        {
            int n = 180;
            PointF[] pts = new PointF[n];
            double cx = CX;
            double cy = 268.0;
            double rx = 84.0;
            double ryTop = 80.0;
            double ryBottom = 72.0;
            double exp = 2.0 / 2.55;
            for (int i = 0; i < n; i++)
            {
                double th = 2.0 * Math.PI * i / n;
                double c = Math.Cos(th);
                double s = Math.Sin(th);
                double ax = Math.Pow(Math.Abs(c), exp);
                double ay = Math.Pow(Math.Abs(s), exp);
                double taper = 1.0 - 0.10 * Math.Max(0.0, -s);
                double x = cx + rx * Math.Sign(c) * ax * taper;
                double y = cy + (s >= 0 ? ryBottom : ryTop) * Math.Sign(s) * ay;
                pts[i] = new PointF((float)x, (float)y);
            }
            GraphicsPath p = new GraphicsPath();
            p.AddPolygon(pts);
            return p;
        }

        public static Color StateColor(PetState s)
        {
            switch (s)
            {
                case PetState.Done: return Color.FromArgb(84, 199, 122);
                default: return Color.FromArgb(247, 193, 71);
            }
        }

        public static Color Mix(Color a, Color b, double t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color Shade(Color c, double f)
        {
            // f<0 变暗，f>0 变亮
            int r, g, b;
            if (f < 0)
            {
                r = (int)Math.Max(0, c.R * (1 + f));
                g = (int)Math.Max(0, c.G * (1 + f));
                b = (int)Math.Max(0, c.B * (1 + f));
            }
            else
            {
                r = (int)Math.Min(255, c.R + (255 - c.R) * f);
                g = (int)Math.Min(255, c.G + (255 - c.G) * f);
                b = (int)Math.Min(255, c.B + (255 - c.B) * f);
            }
            return Color.FromArgb(c.A, r, g, b);
        }

        public static void DrawPet(Graphics g, PetState st, Color body, bool blink, double t)
        {
            Color dark = Shade(body, -0.42);
            Color mid = Shade(body, -0.20);
            Color pale = Mix(body, Color.White, 0.74);

            // 脚
            using (SolidBrush br = new SolidBrush(mid))
            {
                g.FillEllipse(br, 96f, 331f, 46f, 21f);
                g.FillEllipse(br, 158f, 331f, 46f, 21f);
            }

            // 手臂
            using (SolidBrush br = new SolidBrush(Shade(body, -0.08)))
            {
                GraphicsState s1 = g.Save();
                g.TranslateTransform(68f, 298f);
                g.RotateTransform(-20f);
                g.FillEllipse(br, -13f, -18f, 26f, 36f);
                g.Restore(s1);

                GraphicsState s2 = g.Save();
                g.TranslateTransform(232f, 298f);
                g.RotateTransform(20f);
                g.FillEllipse(br, -13f, -18f, 26f, 36f);
                g.Restore(s2);
            }

            // 头顶小芽
            using (Pen pen = new Pen(Shade(body, -0.45), 3.0f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawBezier(pen, new PointF(CX, 196f), new PointF(CX - 3f, 182f), new PointF(CX + 4f, 172f), new PointF(CX - 1f, 161f));
            }
            using (SolidBrush br = new SolidBrush(Shade(body, -0.30)))
            {
                GraphicsState s1 = g.Save();
                g.TranslateTransform(CX + 7f, 164f);
                g.RotateTransform(-30f);
                g.FillEllipse(br, -11f, -4.5f, 22f, 9f);
                g.Restore(s1);

                GraphicsState s2 = g.Save();
                g.TranslateTransform(CX - 9f, 170f);
                g.RotateTransform(28f);
                g.FillEllipse(br, -10f, -4f, 20f, 8f);
                g.Restore(s2);
            }

            // 身体
            using (LinearGradientBrush lg = new LinearGradientBrush(new RectangleF(66f, 182f, 168f, 164f),
                Mix(body, Color.White, 0.34), body, LinearGradientMode.Vertical))
            {
                g.FillPath(lg, Body);
            }

            // 底部淡阴影
            GraphicsState sb = g.Save();
            g.SetClip(Body, CombineMode.Intersect);
            using (LinearGradientBrush lg2 = new LinearGradientBrush(new RectangleF(66f, 286f, 168f, 58f),
                Color.FromArgb(0, 0, 0, 0), Color.FromArgb(34, 0, 0, 0), LinearGradientMode.Vertical))
            {
                g.FillRectangle(lg2, 60f, 286f, 180f, 60f);
            }
            g.Restore(sb);

            // 轮廓
            using (Pen p = new Pen(Shade(body, -0.44), 2.1f))
            {
                p.LineJoin = LineJoin.Round;
                g.DrawPath(p, Body);
            }

            // 肚皮
            using (SolidBrush br = new SolidBrush(pale))
            {
                g.FillEllipse(br, 101f, 270f, 98f, 62f);
            }

            // 高光
            using (SolidBrush br = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
            {
                g.FillEllipse(br, 98f, 196f, 58f, 30f);
            }
            using (SolidBrush br = new SolidBrush(Color.FromArgb(86, 255, 255, 255)))
            {
                g.FillEllipse(br, 111f, 202f, 26f, 15f);
            }

            // 腮红
            using (SolidBrush br = new SolidBrush(Color.FromArgb(60, 255, 118, 118)))
            {
                g.FillEllipse(br, 86f, 274f, 26f, 13f);
                g.FillEllipse(br, 188f, 274f, 26f, 13f);
            }

            DrawFace(g, st, body, dark, blink);
        }

        static void DrawSweat(Graphics g)
        {
            GraphicsState s = g.Save();
            g.TranslateTransform(214f, 208f);
            g.RotateTransform(14f);
            using (SolidBrush br = new SolidBrush(Color.FromArgb(190, 118, 198, 255)))
            {
                g.FillEllipse(br, -8f, -2f, 16f, 15f);
                g.FillPolygon(br, new PointF[] { new PointF(-5.2f, 2f), new PointF(5.2f, 2f), new PointF(0f, -17f) });
            }
            using (SolidBrush br = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
            {
                g.FillEllipse(br, -4.5f, 2f, 4.5f, 5f);
            }
            g.Restore(s);
        }

        static void DrawFace(Graphics g, PetState st, Color body, Color dark, bool blink)
        {
            float lx = 112f;
            float rx = 188f;
            float ey = 249f;

            if (st == PetState.Done)
            {
                using (Pen p = new Pen(dark, 5f))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawBezier(p, lx - 14f, ey + 2f, lx - 6f, ey - 12f, lx + 6f, ey - 12f, lx + 14f, ey + 2f);
                    g.DrawBezier(p, rx - 14f, ey + 2f, rx - 6f, ey - 12f, rx + 6f, ey - 12f, rx + 14f, ey + 2f);
                }
            }
            else if (blink)
            {
                using (Pen p = new Pen(dark, 5f))
                {
                    p.EndCap = LineCap.Round;
                    p.StartCap = LineCap.Round;
                    g.DrawBezier(p, lx - 14f, ey - 2f, lx - 6f, ey + 6f, lx + 6f, ey + 6f, lx + 14f, ey - 2f);
                    g.DrawBezier(p, rx - 14f, ey - 2f, rx - 6f, ey + 6f, rx + 6f, ey + 6f, rx + 14f, ey - 2f);
                }
            }
            else
            {
                DrawOpenEye(g, lx, ey, 30f, 34f, dark, 1.0f);
                DrawOpenEye(g, rx, ey, 30f, 34f, dark, 1.0f);
            }

            DrawMouth(g, st, dark);
        }

        static void DrawOpenEye(Graphics g, float cx, float cy, float w, float h, Color dark, float pupilK)
        {
            float x = cx - w / 2f;
            float y = cy - h / 2f;
            using (SolidBrush br = new SolidBrush(Color.FromArgb(252, 252, 253)))
            {
                g.FillEllipse(br, x, y, w, h);
            }
            using (Pen p = new Pen(Shade(dark, 0.22), 1.2f))
            {
                g.DrawEllipse(p, x, y, w, h);
            }
            float pw = 16f * pupilK;
            float ph = 16.5f * pupilK;
            using (SolidBrush br = new SolidBrush(Color.FromArgb(42, 45, 52)))
            {
                g.FillEllipse(br, cx - pw / 2f, cy - ph / 2f + 1.5f, pw, ph);
            }
            using (SolidBrush br = new SolidBrush(Color.FromArgb(236, 255, 255, 255)))
            {
                g.FillEllipse(br, cx - pw / 2f + 3.2f, cy - ph / 2f + 0.8f, 4.6f, 5f);
            }
            using (SolidBrush br = new SolidBrush(Color.FromArgb(140, 255, 255, 255)))
            {
                g.FillEllipse(br, cx + pw / 2f - 5.5f, cy + ph / 2f - 6.5f, 3f, 3f);
            }
        }

        static void DrawMouth(Graphics g, PetState st, Color dark)
        {
            float mx = CX;
            float my = 292f;

            if (st == PetState.Done)
            {
                GraphicsPath p = new GraphicsPath();
                p.AddBezier(133f, 287f, 141f, 305f, 159f, 305f, 167f, 287f);
                p.AddLine(167f, 287f, 133f, 287f);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 118, 84, 84)))
                {
                    g.FillPath(br, p);
                }
                GraphicsState s = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                using (SolidBrush tongue = new SolidBrush(Color.FromArgb(235, 242, 138, 144)))
                {
                    g.FillEllipse(tongue, 141f, 297f, 18f, 13f);
                }
                g.Restore(s);
                p.Dispose();
            }
            else
            {
                using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 118, 84, 84)))
                {
                    g.FillEllipse(br, mx - 9f, my - 6f, 18f, 13f);
                }
            }
        }

        public static Bitmap RenderIcon(int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                float margin = size * 0.035f;
                float bw = 204f;
                float bh = 204f;
                float s = (size - margin * 2f) / Math.Max(bw, bh);
                g.ScaleTransform(s, s);
                g.TranslateTransform(-48f + margin / s, -152f + margin / s);
                DrawPet(g, PetState.Running, StateColor(PetState.Running), false, 0);
            }
            return bmp;
        }
    }

    // ---------------------------------------------------------------- 图标导出
    static class IconMaker
    {
        public static void Export(string path)
        {
            int[] sizes = new int[] { 256, 64, 48, 32, 16 };
            byte[][] pngs = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap b = PetArt.RenderIcon(sizes[i]))
                using (MemoryStream ms = new MemoryStream())
                {
                    b.Save(ms, ImageFormat.Png);
                    pngs[i] = ms.ToArray();
                }
            }

            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                byte[] head = new byte[6];
                head[0] = 0; head[1] = 0; head[2] = 1; head[3] = 0;
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)sizes.Length), 0, head, 4, 2);
                fs.Write(head, 0, 6);

                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte[] e = new byte[16];
                    e[0] = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                    e[1] = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                    e[2] = 0;
                    e[3] = 0;
                    Buffer.BlockCopy(BitConverter.GetBytes((ushort)1), 0, e, 4, 2);
                    Buffer.BlockCopy(BitConverter.GetBytes((ushort)32), 0, e, 6, 2);
                    Buffer.BlockCopy(BitConverter.GetBytes((uint)pngs[i].Length), 0, e, 8, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes((uint)offset), 0, e, 12, 4);
                    fs.Write(e, 0, 16);
                    offset += pngs[i].Length;
                }
                for (int i = 0; i < sizes.Length; i++)
                {
                    fs.Write(pngs[i], 0, pngs[i].Length);
                }
            }
        }
    }

    // ---------------------------------------------------------------- 配置
    class PetConfig
    {
        public int Port = 8765;
        public double Scale = 0.86;
        public bool TopMost = true;
        public bool Follow = true;
        public int X = -999999;
        public int Y = -999999;
        public bool WelcomeShown = false;
        public string LastText = "";
        public string EvtDir = "";
        // 事件日志数据源：默认关闭，走原来的会话目录判定；想试新逻辑把它改成 true
        public bool UseEvents = false;
        // 切到某个已完成的对话时，自动把它头顶的 ✓ 收掉（不用手点）
        public bool AutoAck = true;

        public static string FilePath()
        {
            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            return Path.Combine(dir, "config.json");
        }

        public static PetConfig Load()
        {
            PetConfig c = new PetConfig();
            try
            {
                string path = FilePath();
                if (File.Exists(path))
                {
                    string txt = File.ReadAllText(path, Encoding.UTF8);
                    Match m;
                    m = Regex.Match(txt, "\"port\"\\s*:\\s*(\\d+)");
                    if (m.Success) c.Port = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    m = Regex.Match(txt, "\"scale\"\\s*:\\s*([0-9]*\\.?[0-9]+)");
                    if (m.Success) c.Scale = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    m = Regex.Match(txt, "\"topmost\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                    if (m.Success) c.TopMost = m.Groups[1].Value.ToLowerInvariant() == "true";
                    m = Regex.Match(txt, "\"follow\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                    if (m.Success) c.Follow = m.Groups[1].Value.ToLowerInvariant() == "true";
                    m = Regex.Match(txt, "\"x\"\\s*:\\s*(-?\\d+)");
                    if (m.Success) c.X = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    m = Regex.Match(txt, "\"y\"\\s*:\\s*(-?\\d+)");
                    if (m.Success) c.Y = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    m = Regex.Match(txt, "\"welcomeShown\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                    if (m.Success) c.WelcomeShown = m.Groups[1].Value.ToLowerInvariant() == "true";
                    m = Regex.Match(txt, "\"evtDir\"\\s*:\\s*\"([^\"]*)\"");
                    if (m.Success) c.EvtDir = m.Groups[1].Value.Replace("\\\\", "\\");
                    m = Regex.Match(txt, "\"events\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                    if (m.Success) c.UseEvents = m.Groups[1].Value.ToLowerInvariant() == "true";
                    m = Regex.Match(txt, "\"autoAck\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                    if (m.Success) c.AutoAck = m.Groups[1].Value.ToLowerInvariant() == "true";
                }
            }
            catch
            {
            }
            if (c.Port < 1024 || c.Port > 65500) c.Port = 8765;
            if (c.Scale < 0.4 || c.Scale > 2.0) c.Scale = 0.86;
            return c;
        }

        public void Save()
        {
            try
            {
                string json = "{\r\n" +
                    "  \"port\": " + Port + ",\r\n" +
                    "  \"scale\": " + Scale.ToString("0.###", CultureInfo.InvariantCulture) + ",\r\n" +
                    "  \"topmost\": " + (TopMost ? "true" : "false") + ",\r\n" +
                    "  \"follow\": " + (Follow ? "true" : "false") + ",\r\n" +
                    "  \"x\": " + X + ",\r\n" +
                    "  \"y\": " + Y + ",\r\n" +
                    "  \"welcomeShown\": " + (WelcomeShown ? "true" : "false") + ",\r\n" +
                    "  \"events\": " + (UseEvents ? "true" : "false") + ",\r\n" +
                    "  \"autoAck\": " + (AutoAck ? "true" : "false") + "\r\n" +
                    "}\r\n";
                File.WriteAllText(FilePath(), json, new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }

    // ---------------------------------------------------------------- 状态服务
    class StatusServer
    {
        TcpListener _listener;
        Thread _thread;
        volatile bool _stop;
        int _port;
        public delegate void StatusApply(string status, string id, string text, double duration);

        readonly StatusApply _apply;
        readonly Func<string> _current;

        public Func<int[]> Counts;

        public Action Snapshot;

        public int Port { get { return _port; } }

        public StatusServer(StatusApply apply, Func<string> current)
        {
            _apply = apply;
            _current = current;
        }

        public bool Start(int desiredPort)
        {
            for (int i = 0; i < 20; i++)
            {
                int p = desiredPort + i;
                if (p > 65500) break;
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Loopback, p);
                    l.Start();
                    _listener = l;
                    _port = p;
                    _thread = new Thread(new ThreadStart(AcceptLoop));
                    _thread.IsBackground = true;
                    _thread.Name = "DoubaoPetHttp";
                    _thread.Start();
                    return true;
                }
                catch
                {
                }
            }
            return false;
        }

        public void Stop()
        {
            _stop = true;
            try { if (_listener != null) _listener.Stop(); }
            catch { }
        }

        void AcceptLoop()
        {
            while (!_stop)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(new WaitCallback(HandleClient), client);
                }
                catch
                {
                    if (_stop) break;
                    Thread.Sleep(60);
                }
            }
        }

        static int FindHeaderEnd(List<byte> b)
        {
            for (int i = 3; i < b.Count; i++)
            {
                if (b[i - 3] == 13 && b[i - 2] == 10 && b[i - 1] == 13 && b[i] == 10) return i - 3;
            }
            return -1;
        }

        void HandleClient(object state)
        {
            TcpClient client = (TcpClient)state;
            try
            {
                using (client)
                {
                    client.NoDelay = true;
                    NetworkStream ns = client.GetStream();
                    ns.ReadTimeout = 3000;
                    ns.WriteTimeout = 3000;

                    List<byte> buf = new List<byte>();
                    byte[] tmp = new byte[1024];
                    int headerEnd = -1;
                    DateTime t0 = DateTime.Now;
                    while ((DateTime.Now - t0).TotalMilliseconds < 3500)
                    {
                        int n = ns.Read(tmp, 0, tmp.Length);
                        if (n <= 0) break;
                        for (int i = 0; i < n; i++) buf.Add(tmp[i]);
                        headerEnd = FindHeaderEnd(buf);
                        if (headerEnd >= 0 || buf.Count > 8192) break;
                    }

                    string headText = "";
                    string body = "";
                    if (headerEnd >= 0)
                    {
                        headText = Encoding.UTF8.GetString(buf.ToArray(), 0, headerEnd);
                        int contentLen = 0;
                        Match mcl = Regex.Match(headText, "Content-Length:\\s*(\\d+)", RegexOptions.IgnoreCase);
                        if (mcl.Success) contentLen = int.Parse(mcl.Groups[1].Value, CultureInfo.InvariantCulture);
                        if (contentLen > 8192) contentLen = 8192;
                        while (buf.Count < headerEnd + 4 + contentLen)
                        {
                            int n = ns.Read(tmp, 0, tmp.Length);
                            if (n <= 0) break;
                            for (int i = 0; i < n; i++) buf.Add(tmp[i]);
                        }
                        int bodyLen = Math.Min(contentLen, buf.Count - headerEnd - 4);
                        if (bodyLen > 0)
                        {
                            byte[] bd = new byte[bodyLen];
                            buf.CopyTo(headerEnd + 4, bd, 0, bodyLen);
                            body = Encoding.UTF8.GetString(bd);
                        }
                    }

                    string method = "GET";
                    string target = "/";
                    if (headText.Length > 0)
                    {
                        string[] lines = headText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        if (lines.Length > 0)
                        {
                            string[] parts = lines[0].Split(' ');
                            if (parts.Length >= 2)
                            {
                                method = parts[0].ToUpperInvariant();
                                target = parts[1];
                            }
                        }
                    }

                    if (method == "OPTIONS")
                    {
                        Respond(ns, 204, "");
                        return;
                    }

                    string path = target;
                    string query = "";
                    int q = target.IndexOf('?');
                    if (q >= 0)
                    {
                        path = target.Substring(0, q);
                        query = target.Substring(q + 1);
                    }

                    if (method == "GET" && path == "/snapshot" && PetForm.DebugMode)
                    {
                        try
                        {
                            if (Snapshot != null) Snapshot();
                            Respond(ns, 200, "{\"ok\":true}");
                        }
                        catch
                        {
                            Respond(ns, 500, "{\"ok\":false}");
                        }
                        return;
                    }

                    string statusVal = null;
                    string text = null;
                    string idVal = null;
                    double dur = 0;

                    if (method == "GET")
                    {
                        Match qm = Regex.Match(query, "status\\s*=\\s*([A-Za-z_\\-]+)");
                        if (qm.Success) statusVal = qm.Groups[1].Value;
                        Match qi = Regex.Match(query, "id\\s*=\\s*([A-Za-z0-9_\\-\\.]+)");
                        if (qi.Success) idVal = qi.Groups[1].Value;
                    }

                    if (!string.IsNullOrEmpty(body))
                    {
                        Match m1 = Regex.Match(body, "[\"']?status[\"']?\\s*[:=]\\s*[\"']?([A-Za-z_\\-]+)");
                        if (m1.Success) statusVal = m1.Groups[1].Value;
                        Match m2 = Regex.Match(body, "[\"']?text[\"']?\\s*[:=]\\s*\"([^\"]*)\"");
                        if (m2.Success) text = m2.Groups[1].Value;
                        Match m4 = Regex.Match(body, "[\"']?id[\"']?\\s*[:=]\\s*(?:\"([^\"]*)\"|'([^']*)'|([A-Za-z0-9_\\-\\.]+))");
                        if (m4.Success)
                        {
                            if (m4.Groups[1].Success) idVal = m4.Groups[1].Value;
                            else if (m4.Groups[2].Success) idVal = m4.Groups[2].Value;
                            else idVal = m4.Groups[3].Value;
                        }
                        Match m3 = Regex.Match(body, "[\"']?duration[\"']?\\s*[:=]\\s*([0-9.]+)");
                        if (m3.Success)
                        {
                            double.TryParse(m3.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out dur);
                        }
                    }

                    if (string.IsNullOrEmpty(statusVal))
                    {
                        int[] cnt0 = Counts != null ? Counts() : new int[] { 0, 0 };
                        string info = "{\"ok\":true,\"state\":\"" + _current() + "\",\"running\":" + cnt0[0] + ",\"done\":" + cnt0[1] + ",\"port\":" + _port + "}";
                        Respond(ns, 200, info);
                        return;
                    }

                    string act = StatusAction(statusVal);
                    if (act == null)
                    {
                        Respond(ns, 400, "{\"ok\":false,\"error\":\"unknown status\"}");
                        return;
                    }

                    try
                    {
                        _apply(act, idVal, text, dur);
                    }
                    catch
                    {
                    }

                    int[] cnt = Counts != null ? Counts() : new int[] { 0, 0 };
                    string ok = "{\"ok\":true,\"action\":\"" + act + "\",\"running\":" + cnt[0] + ",\"done\":" + cnt[1] + "}";
                    Respond(ns, 200, ok);
                }
            }
            catch
            {
                try { client.Close(); }
                catch { }
            }
        }

        static void Respond(NetworkStream ns, int code, string body)
        {
            byte[] payload = Encoding.UTF8.GetBytes(body);
            string reason = code == 200 ? "OK" : (code == 204 ? "No Content" : (code == 400 ? "Bad Request" : "OK"));
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(code).Append(' ').Append(reason).Append("\r\n");
            sb.Append("Content-Type: application/json; charset=utf-8\r\n");
            sb.Append("Access-Control-Allow-Origin: *\r\n");
            sb.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
            sb.Append("Access-Control-Allow-Headers: Content-Type\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("Content-Length: ").Append(payload.Length).Append("\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] headBytes = Encoding.ASCII.GetBytes(sb.ToString());
            ns.Write(headBytes, 0, headBytes.Length);
            if (payload.Length > 0) ns.Write(payload, 0, payload.Length);
            ns.Flush();
        }

        // 把外部状态词归一成动作：running / done / error / idle / clear / ack
        public static string StatusAction(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            switch (s.Trim().ToLowerInvariant())
            {
                case "running":
                case "run":
                case "busy":
                case "working":
                case "start":
                case "started":
                case "processing":
                    return "running";
                case "done":
                case "success":
                case "ok":
                case "finish":
                case "finished":
                case "complete":
                case "completed":
                    return "done";
                case "error":
                case "fail":
                case "failed":
                case "failure":
                case "bug":
                    return "error";
                case "idle":
                case "ready":
                case "stop":
                    return "idle";
                case "reset":
                case "clear":
                case "clear-all":
                    return "clear";
                case "ack":
                case "read":
                case "seen":
                case "open":
                case "opened":
                    return "ack";
                case "sendtest":
                    return "sendtest";
            }
            return null;
        }
    }

    // ---------------------------------------------------------------- 主窗口
    class PetForm : Form
    {
        PetConfig _cfg;
        double _dpi = 1.0;
        double _userScale = 0.86;
        double _now;
        DateTime _start;

        Bitmap _bmp;
        Bitmap _petBmp;
        Bitmap _petBmpClosed;
        Color _petColor;
        PetState _petState = PetState.Running;
        int _petSS = 2;

        // 手绘水彩版精灵（嵌入 exe 资源）
        Bitmap _spriteRun;
        Bitmap _spriteDone;
        RectangleF _spriteRect = RectangleF.Empty;

        // 预缩到屏幕尺寸的精灵副本，避免每帧双三次缩放
        Bitmap _spriteRunDev;
        Bitmap _spriteDoneDev;
        float _spriteDevScale = -1f;

        // 低频小动作：眨眼 + 呼吸（只在需要时重画两帧，代价可忽略）
        bool _hasEyes;
        readonly PointF[] _eyeC = new PointF[2];
        readonly float[] _eyeRx = new float[2];
        readonly float[] _eyeRy = new float[2];
        readonly Color[] _eyeSkin = new Color[2];
        Color _inkColor = Color.FromArgb(255, 38, 32, 30);
        float _breathDy;
        double _breathStart = -100.0;
        double _nextBreathAt = 1.2;
        double _blinkUntil = -1.0;
        double _nextBlinkAt = 3.0;
        bool _blinkOn;
        readonly Random _rng = new Random();

        Bitmap _bubbleBmp;
        int _bubbleW;
        int _bubbleH;
        string _bubbleKey = "";
        string _bubbleText = "";
        BubbleKind _bubbleKind = BubbleKind.None;

        Font _fontBubble;
        Font _fontIcon;

        PetState _state = PetState.Running;
        

        bool _bubbleVisible;
        double _bubbleShownAt;
        double _bubbleHideAt;

        Matrix _petMatrix = new Matrix();

        bool _dragCandidate;
        bool _dragging;
        Point _dragOffset;

        bool _suppressResize;

        ContextMenuStrip _menu;
        ToolStripMenuItem _miPort;
        ToolStripMenuItem _miTopMost;
        ToolStripMenuItem _miToggle;
        ToolStripMenuItem _miAutoStart;
        NotifyIcon _tray;
        bool _reallyExit;
        double _saveAt = -1;

        StatusServer _server;

        IntPtr _mouseHook = IntPtr.Zero;
        Native.LowLevelMouseProc _mouseProc;

        // 前台窗口一变就立刻核对置顶（比 2 秒轮询快，用户从任务栏切回窗口时看不出被挡）
        IntPtr _fgHook = IntPtr.Zero;
        Native.WinEventDelegate _fgProc;

        // 键盘钩子：只用来在「豆包前台、打了字又按回车发送」的瞬间先亮一个问号。
        // 豆包在真正落盘前有十几秒的准备期，靠文件只能等，靠这个可以立刻响应。
        IntPtr _kbHook = IntPtr.Zero;
        Native.LowLevelKeyboardProc _kbProc;
        double _lastTypeAt = -999.0;
        double _pendingUntil = -1.0;
        double _pendingSince = -1.0;
        const string PendingId = "__doubao_send__";
        readonly Dictionary<string, long> _sessSize = new Dictionary<string, long>();

        // 豆包自己写的事件日志：saman_frontend_*.log 里的 on_message_session_start / _end
        // 这是比会话目录更早、更准的信号（发送后约 1 秒就有 start）
        readonly Dictionary<string, long> _evtOff = new Dictionary<string, long>();
        readonly Dictionary<string, string> _evtAlias = new Dictionary<string, string>();
        readonly Dictionary<string, double> _evtEndGuard = new Dictionary<string, double>();
        // 已经处理过/点掉过的结束事件水位：重启时不再把旧事件补成新的对勾
        readonly Dictionary<string, DateTime> _seenEnd = new Dictionary<string, DateTime>();
        // 对话 id -> 最近一次在前端日志里看到它 Organizer / 子 Agent 的动静（取日志行自带的时间）。
        // 多智能体对话主会话结束后子 Agent 还在刷日志，靠它判断「子 Agent 还在跑」
        readonly Dictionary<string, DateTime> _subAct = new Dictionary<string, DateTime>();
        // 哪些会话是多智能体会话（agents\ 下有 o_ / s_ 目录），RebuildSessionCache 时顺手记下
        readonly HashSet<string> _multiSess = new HashSet<string>();
        // 这个对话上一次「判定跑完」时的轨迹文件长度。
        // 定时任务这种对话跑完后还会继续补写工具结果、报告落盘，末行不是正式回复，
        // 光看「末行不是助手回复」会把它又当成在跑；有这条基线就只认真正的用户新消息。
        readonly Dictionary<string, long> _doneBase = new Dictionary<string, long>();
        readonly Dictionary<string, DateTime> _doneBaseAt = new Dictionary<string, DateTime>();
        // 判过完成之后，文件继续变长时到底是在「补写旧内容」还是「真的还在跑」：
        // 真跑着的这一轮会不断冒出新的 assistant + tool_calls，收尾补写只会追加 tool 结果。
        // 这里记住已经扫到哪个字节，避免每次把几十 MB 的轨迹重读一遍。
        readonly Dictionary<string, long> _scanFrom = new Dictionary<string, long>();
        readonly Dictionary<string, bool> _scanHit = new Dictionary<string, bool>();
        // 会话 id -> 它可能用过的标题（豆包改名后旧标题也算别名）
        readonly Dictionary<string, List<string>> _convNames = new Dictionary<string, List<string>>();
        double _nextTitleAt = -1;
        double _nextEvtAt = -1;
        bool _evtBoot = true;

        public PetForm()
        {
            SetStyle(ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Opaque, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, false);
            DoubleBuffered = false;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = "豆包桌面宠物";
            TopMost = true;
            MinimizeBox = false;
            MaximizeBox = false;

            _cfg = PetConfig.Load();
            _dpi = Native.GetSystemDpiScale();
            _userScale = _cfg.Scale;
            _fontBubble = MakeFont("Microsoft YaHei UI", 15f, FontStyle.Bold);
            _fontIcon = MakeFont("Microsoft YaHei UI", 12f, FontStyle.Bold);
            _start = DateTime.Now;
            // 启动时如果人就在豆包里，不能算「刚切回来」：否则冷启动补的对勾会在 2.5 秒后被自动清掉
            _fgWas = IsDoubaoForeground();

            BuildMenu();
        }

        static Font MakeFont(string name, float px, FontStyle style)
        {
            try { return new Font(name, px, style, GraphicsUnit.Pixel); }
            catch { }
            try { return new Font("Microsoft YaHei", px, style, GraphicsUnit.Pixel); }
            catch { }
            return new Font(FontFamily.GenericSansSerif, px, style, GraphicsUnit.Pixel);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            try
            {
                uint d = Native.GetDpiForWindow(Handle);
                if (d >= 96 && d <= 480) _dpi = d / 96.0;
            }
            catch
            {
            }

            double scale = _userScale * _dpi;
            int w = (int)Math.Round(PetArt.LW * scale);
            int h = (int)Math.Round(PetArt.LH * scale);

            int x, y;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            if (_cfg.X > -9999 && _cfg.Y > -9999)
            {
                x = _cfg.X;
                y = _cfg.Y;
            }
            else
            {
                x = wa.Right - w - 24;
                y = wa.Bottom - h - 8;
            }
            ClampPosition(ref x, ref y, w, h);
            SetBounds(x, y, w, h);

            ApplyTopMost(_cfg.TopMost, false);

            StartServer();

            if (!_cfg.WelcomeShown && _server != null && _server.Port > 0)
            {
                ShowBubble(BubbleKind.Info, "监听 127.0.0.1:" + _server.Port, 3.6);
                _cfg.WelcomeShown = true;
                _cfg.Save();
            }

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 150;
            _timer.Tick += new EventHandler(OnTick);
            _timer.Start();

            _topWatch = new System.Windows.Forms.Timer();
            _topWatch.Interval = 2000;
            _topWatch.Tick += new EventHandler(TopWatchTick);
            _topWatch.Start();

            InstallForegroundWatch();

            LoadSprites();
            _fgWas = IsDoubaoForeground();
            LoadUnread();
            LoadSeenEnd();
            LoadDoneBase();
            LoadConvNames();
            SetupTray();

            if (DebugMode)
            try
            {
                string diag = "dpiCaps=" + _dpi +
                    " dpiWin=" + Native.GetDpiForWindow(Handle) +
                    " screen=" + Native.GetSystemMetrics(0) + "x" + Native.GetSystemMetrics(1) +
                    " client=" + ClientSize.Width + "x" + ClientSize.Height +
                    " cfg=" + _cfg.X + "," + _cfg.Y +
                    " want=" + x + "," + y + "," + w + "," + h +
                    " rect=" + Left + "," + Top + "," + Width + "," + Height +
                    " sprite=" + _spriteRect.X + "," + _spriteRect.Y + "," + _spriteRect.Width + "," + _spriteRect.Height +
                    " spriteSize=" + (_spriteRun == null ? "null" : (_spriteRun.Width + "x" + _spriteRun.Height)) +
                    " wa=" + Screen.FromPoint(Cursor.Position).WorkingArea;
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "diag.txt"), diag, Encoding.UTF8);
            }
            catch { }

            _mouseProc = new Native.LowLevelMouseProc(MouseHook);
            try
            {
                _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, Native.GetModuleHandle(null), 0);
            }
            catch
            {
                _mouseHook = IntPtr.Zero;
            }

            _kbProc = new Native.LowLevelKeyboardProc(KeyboardHook);
            try
            {
                _kbHook = Native.SetWindowsHookExKb(Native.WH_KEYBOARD_LL, _kbProc, Native.GetModuleHandle(null), 0);
            }
            catch
            {
                _kbHook = IntPtr.Zero;
            }

            RenderFrame();
        }

        System.Windows.Forms.Timer _timer;

        // 置顶看门狗：Windows 里置顶只是一次性的「插队请求」，别的程序后来者插队、
        // 全屏应用进出、远程桌面/锁屏切换都可能把它挤下去；这里每 2 秒核对一次，
        // 丢了就补回来（TOPMOST_FIX），被大窗口压住超过一半就重新插到队首（TOPMOST_RAISE）。
        System.Windows.Forms.Timer _topWatch;
        DateTime _lastRaise = DateTime.MinValue;
        DateTime _lastSelfFix = DateTime.MinValue;

        // --debug 启动时才写 diag.txt、才开放 /snapshot 调试端点
        internal static bool DebugMode = false;
        internal static string EvtDirOverride = "";

        void StartServer()
        {
            _server = new StatusServer(new StatusServer.StatusApply(ApplyStatus), CurrentStateName);
            _server.Counts = TaskCounts;
            _server.Snapshot = SaveSnapshot;
            if (!_server.Start(_cfg.Port))
            {
                _server = null;
                return;
            }
            if (_server.Port != _cfg.Port)
            {
                ShowBubble(BubbleKind.Info, "端口 " + _cfg.Port + " 被占用，改用 " + _server.Port, 4.5);
                _cfg.Port = _server.Port;
                _cfg.Save();
            }
        }

        string CurrentStateName()
        {
            if (CountRunning() > 0) return "running";
            if (CountDone() > 0) return "done";
            return "empty";
        }

        int[] TaskCounts()
        {
            return new int[] { CountRunning(), CountDone() };
        }

        int CountRunning()
        {
            int n = 0;
            for (int i = 0; i < _tasks.Count; i++) if (!_tasks[i].Done) n++;
            return n;
        }

        int CountDone()
        {
            int n = 0;
            for (int i = 0; i < _tasks.Count; i++) if (_tasks[i].Done) n++;
            return n;
        }

        void OnTick(object sender, EventArgs e)
        {
            _now = (DateTime.Now - _start).TotalMilliseconds / 1000.0;

            if (_saveAt > 0 && _now >= _saveAt)
            {
                _saveAt = -1;
                _cfg.Save();
            }

            if (_bubbleVisible && _now > _bubbleHideAt)
            {
                _bubbleVisible = false;
            }

            // 完全静止：只有气泡、拖动和低频小动作才重绘
            bool need = _bubbleVisible || _dragging;

            if (UpdateAnim()) need = true;

            if (_cfg.Follow && _now >= _nextEvtAt)
            {
                // 默认只读「结束事件」：不抢跑问号，只把真正结束的对话翻成对勾。
                // config 里 events=true 才启用完整事件模式（start+end）。
                _nextEvtAt = _now + (_cfg.UseEvents ? 0.5 : 1.0);
                if (EventTick(!_cfg.UseEvents))
                {
                    RefreshBodyState();
                    need = true;
                }
            }

            if (_cfg.Follow && _now >= _nextFollowAt)
            {
                _nextFollowAt = _now + 0.6;
                if (FollowTick())
                {
                    RefreshBodyState();
                    need = true;
                }
            }

            if (_cfg.AutoAck && _now >= _nextTitleAt)
            {
                _nextTitleAt = _now + 0.6;
                if (TitleTick())
                {
                    RefreshBodyState();
                    need = true;
                }
            }

            if (need) RenderFrame();
        }

        bool _lastBlinkState;

        // ------------------------------------------------------------ 任务登记簿
        class TaskItem
        {
            public string Id;
            public string Title;
            public bool Done;
            public double CreateAt;
            public double DoneAt;
            public double PopAt = -100;
            // 绑定这个会话时，轨迹文件的字节数和修改时间。
            // 只有「末行是正式回复」并且「文件比绑定时更长」才算这一轮真的结束，
            // 避免豆包准备期重写旧内容时被误判成完成。
            public long BindSize;
            public DateTime BindMt = DateTime.MinValue;
            // 判成完成时的文件大小，之后文件再变长 = 同一对话又开了一轮
            public long DoneSize;
            // 变成 ✓ 的墙上时间，用来把「未读对勾」存到磁盘，重启后还能恢复
            public DateTime DoneWall = DateTime.MinValue;
            // 由豆包事件日志驱动的任务：以事件为准，不再让轨迹文件的语义改它的状态
            public bool EvtBound;
            // 云电脑任务 / 前端重连的任务流（computer_type=cloud 或 resume_task）：
            // 它和本机的会话目录没有关系，不能被别的对话轨迹「合并」，也不能按本地轨迹判完成
            public bool Cloud;
            // 这个占位问号来自豆包的 session_start 事件（可信，可以等久一点）
            public bool FromEvent;
            // 事件点亮的时刻：用于和随后出现的真实会话合并，0=已经不是事件态
            public double EvtStartAt;
            // 事件发生的墙上时间（取自日志行），用来判断会话目录是不是这之后才出现的
            public DateTime EvtStartWall = DateTime.MinValue;
            // 主会话这一轮已经发了结束事件，但它的 Organizer / 子 Agent 还在后台跑：
            // 问号先留着（不翻 ✓，也不让 AUTO_ACK 收走），等子 Agent 真的停下来再收尾
            public bool SubWait;
        }

        readonly List<TaskItem> _tasks = new List<TaskItem>();
        int _autoId;
        double _popAt = -100;

        // 跟随模式：读豆包自己的 agent 会话目录，判断哪些对话正在干活
        readonly Dictionary<string, string> _sessState = new Dictionary<string, string>();
        double _nextFollowAt = -1;
        double _nextScanAt = -1;
        DateTime _rootMtime = DateTime.MinValue;
        readonly Dictionary<string, string> _tjCache = new Dictionary<string, string>();
        readonly Dictionary<string, string> _lastLineCache = new Dictionary<string, string>();
        double _fgSince = -1;
        bool _fgWas;

        TaskItem FindTask(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _tasks.Count; i++) if (_tasks[i].Id == id) return _tasks[i];
            return null;
        }

        void PruneTasks()
        {
            while (_tasks.Count > 10)
            {
                int idx = -1;
                for (int i = 0; i < _tasks.Count; i++)
                {
                    if (_tasks[i].Done && (idx < 0 || _tasks[i].CreateAt < _tasks[idx].CreateAt)) idx = i;
                }
                if (idx < 0) break;   // 运行中的标记一个都不能删，宁可多画
                _tasks.RemoveAt(idx);
            }
        }

        // ------------------------------------------------------------ 状态应用
        void ApplyStatus(string act, string id, string text, double duration)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try
                {
                    // 用同步 Invoke，保证接口返回的 running/done 计数就是这次请求之后的值
                    Invoke(new Action<string, string, string, double>(ApplyStatus), new object[] { act, id, text, duration });
                }
                catch
                {
                }
                return;
            }

            _now = (DateTime.Now - _start).TotalMilliseconds / 1000.0;

            switch (act)
            {
                case "running": MarkRunning(id, text); break;
                case "done": MarkDone(id, text); break;
                case "error": RemoveTask(id, true); break;
                case "idle": ClearRunning(); _sessState.Clear(); break;
                case "clear": SuppressDoneEnds(); _tasks.Clear(); _sessState.Clear(); SaveState(); break;
                case "ack": AckTask(id); break;
                case "sendtest": OnSendDetected(true); break;
            }

            PruneTasks();
            RefreshBodyState();
            RenderFrame();
        }

        // ------------------------------------------------------------ 未读对勾持久化
        // 只存「已经完成、还没点掉」的 ✓。重启程序后原样恢复，不会因为重启就消失。
        static string UnreadPath()
        {
            return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "unread.txt");
        }

        void LoadUnread()
        {
            try
            {
                string p = UnreadPath();
                if (!File.Exists(p)) return;
                string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                for (int i = 0; i < lines.Length && i < 60; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.Length == 0 || ln[0] == '#') continue;
                    int bar = ln.LastIndexOf('|');
                    if (bar <= 0) continue;
                    string id = ln.Substring(0, bar).Trim();
                    string ts = ln.Substring(bar + 1).Trim();
                    DateTime at;
                    if (id.Length == 0) continue;
                    if (!DateTime.TryParseExact(ts, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) continue;
                    if ((DateTime.Now - at).TotalDays > 7.0) continue;
                    if (FindTask(id) != null) continue;
                    TaskItem t = new TaskItem();
                    t.Id = id;
                    t.Done = true;
                    t.CreateAt = -100;
                    t.DoneAt = -100;
                    t.DoneWall = at;
                    long sz = SessionLen(id);
                    t.DoneSize = sz > 0 ? sz : long.MaxValue;
                    t.PopAt = -100;
                    _tasks.Add(t);
                }
            }
            catch
            {
            }
        }

        static string SeenEndPath()
        {
            return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "seen_end.txt");
        }

        void LoadSeenEnd()
        {
            try
            {
                string p = SeenEndPath();
                if (!File.Exists(p)) return;
                string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                for (int i = 0; i < lines.Length && i < 120; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.Length == 0 || ln[0] == '#') continue;
                    int bar = ln.LastIndexOf('|');
                    if (bar <= 0) continue;
                    string id = ln.Substring(0, bar).Trim();
                    string ts = ln.Substring(bar + 1).Trim();
                    DateTime at;
                    if (id.Length == 0) continue;
                    if (!DateTime.TryParseExact(ts, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) continue;
                    if ((DateTime.Now - at).TotalDays > 30.0) continue;
                    _seenEnd[id] = at;
                }
            }
            catch
            {
            }
        }

        void SaveSeenEnd()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                int n = 0;
                foreach (KeyValuePair<string, DateTime> kv in _seenEnd)
                {
                    if ((DateTime.Now - kv.Value).TotalDays > 30.0) continue;
                    sb.Append(kv.Key).Append('|').Append(kv.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
                    if (++n >= 120) break;
                }
                File.WriteAllText(SeenEndPath(), sb.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        static string ConvNamesPath()
        {
            return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "titles.txt");
        }

        // ------------------------------------------------------------ 完成基线
        // 格式：会话 id|文件长度|yyyy-MM-dd HH:mm:ss
        static string DoneBasePath()
        {
            return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "donebase.txt");
        }

        void LoadDoneBase()
        {
            try
            {
                string p = DoneBasePath();
                if (!File.Exists(p)) return;
                string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                for (int i = 0; i < lines.Length && i < 120; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.Length == 0 || ln[0] == '#') continue;
                    string[] parts = ln.Split('|');
                    if (parts.Length < 3) continue;
                    string id = parts[0].Trim();
                    long size;
                    DateTime at;
                    if (id.Length == 0) continue;
                    if (!long.TryParse(parts[1].Trim(), out size)) continue;
                    if (!DateTime.TryParseExact(parts[2].Trim(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) continue;
                    if ((DateTime.Now - at).TotalDays > 1.0) continue;
                    _doneBase[id] = size;
                    _doneBaseAt[id] = at;
                }
            }
            catch
            {
            }
        }

        void SaveDoneBase()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                int n = 0;
                foreach (KeyValuePair<string, long> kv in _doneBase)
                {
                    DateTime at;
                    if (!_doneBaseAt.TryGetValue(kv.Key, out at)) at = DateTime.Now;
                    if ((DateTime.Now - at).TotalDays > 1.0) continue;
                    sb.Append(kv.Key).Append('|').Append(kv.Value).Append('|')
                      .Append(at.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
                    if (++n >= 120) break;
                }
                File.WriteAllText(DoneBasePath(), sb.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        // 记下「这个对话在这一刻判成跑完，文件有这么长」。
        // 之后文件再变长时，只有追加内容里出现用户消息才算新一轮。
        void NoteDoneBase(string id)
        {
            if (string.IsNullOrEmpty(id) || id == PendingId) return;
            long sz = SessionLen(id);
            if (sz <= 0) return;
            _doneBase[id] = sz;
            _doneBaseAt[id] = DateTime.Now;
            _scanFrom.Remove(id);
            _scanHit.Remove(id);
            SaveDoneBase();
        }

        long DoneBaseOf(string id)
        {
            long v;
            return _doneBase.TryGetValue(id, out v) ? v : 0;
        }

        static bool GenericConvName(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            string n = name.Trim();
            if (n == "true" || n == "false") return true;   // 早期版本把 is_default_name 当成名字抓进来了
            return n == "新对话" || n == "豆包" || n == "豆包办公" || n == "豆包工作"
                || n == "豆包桌面宠物" || n == "温柔桃子（升级版）" || n.Length < 2;
        }

        void AddConvName(string id, string name)
        {
            if (string.IsNullOrEmpty(id) || GenericConvName(name)) return;
            name = name.Trim();
            List<string> list = _convNames.ContainsKey(id) ? _convNames[id] : null;
            if (list == null)
            {
                list = new List<string>();
                _convNames[id] = list;
            }
            for (int i = 0; i < list.Count; i++) if (list[i] == name) return;
            list.Add(name);
            SaveConvNames();
        }

        void LoadConvNames()
        {
            try
            {
                string p = ConvNamesPath();
                if (!File.Exists(p)) return;
                string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                for (int i = 0; i < lines.Length && i < 400; i++)
                {
                    string ln = lines[i].Trim();
                    int bar = ln.IndexOf('|');
                    if (bar <= 0) continue;
                    string id = ln.Substring(0, bar).Trim();
                    string name = ln.Substring(bar + 1).Trim();
                    if (id.Length == 0 || GenericConvName(name)) continue;
                    List<string> list = _convNames.ContainsKey(id) ? _convNames[id] : null;
                    if (list == null) { list = new List<string>(); _convNames[id] = list; }
                    bool has = false;
                    for (int j = 0; j < list.Count; j++) if (list[j] == name) { has = true; break; }
                    if (!has) list.Add(name);
                }
            }
            catch
            {
            }
        }

        void SaveConvNames()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, List<string>> kv in _convNames)
                {
                    for (int i = 0; i < kv.Value.Count; i++)
                        sb.Append(kv.Key).Append('|').Append(kv.Value[i]).Append("\r\n");
                }
                File.WriteAllText(ConvNamesPath(), sb.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        // 从豆包日志里抓 conversation_info 的 id + name。日志里字段可能是转义的 JSON，
        // 所以两个正则都试：\"conversation_id\":\"123\" 和 "conversation_id":"123"。
        void CacheConvInfo(string line)
        {
            if (line.IndexOf("conversation_info", StringComparison.Ordinal) < 0 && line.IndexOf("update_conv_info_notify", StringComparison.Ordinal) < 0) return;
            if (line.IndexOf("\"name\"", StringComparison.Ordinal) < 0 && line.IndexOf("\\\"name\\\"", StringComparison.Ordinal) < 0) return;

            Match mi = Regex.Match(line, "conversation_id\\\\?\"?\\s*:\\s*\\\\?\"?([0-9]{6,})");
            if (!mi.Success) return;
            string id = mi.Groups[1].Value;

            // name 前面必须有 , 或 { 当边界，否则 is_default_name 里的 name 也会被当成标题（会抓到 "true"）
            Match mn = Regex.Match(line, "[,{]\\s*\\\\?\"name\\\\?\"\\s*:\\s*\\\\?\"([^\"\\\\]{1,80})");
            if (!mn.Success) mn = Regex.Match(line, "[,{]\\s*\"name\"\\s*:\\s*\"([^\"]{1,80})\"");
            if (!mn.Success) return;
            AddConvName(id, mn.Groups[1].Value);
        }

        static string NormalizeWindowTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return "";
            string t = title.Trim();
            string[] suffix = new string[] { " - 豆包办公", " - 豆包工作", " - 豆包", " - Doubao", " - 豆包桌面宠物" };
            for (int i = 0; i < suffix.Length; i++)
            {
                if (t.EndsWith(suffix[i], StringComparison.OrdinalIgnoreCase))
                {
                    t = t.Substring(0, t.Length - suffix[i].Length).Trim();
                    break;
                }
            }
            return t;
        }

        // 当前豆包窗口标题 = 正在看的对话名。只在唯一匹配到一个已完成任务时收勾，
        // 同名/别名有歧义就宁可不动，避免把别的对话的 ✓ 误收。
        bool TitleTick()
        {
            if (!_cfg.AutoAck) return false;
            IntPtr h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero) return false;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            string proc = "";
            try { proc = Process.GetProcessById((int)pid).ProcessName; }
            catch { return false; }
            if (!proc.StartsWith("Doubao", StringComparison.OrdinalIgnoreCase) || proc.Equals("DoubaoPet", StringComparison.OrdinalIgnoreCase)) return false;

            StringBuilder sb = new StringBuilder(512);
            Native.GetWindowText(h, sb, 512);
            string title = NormalizeWindowTitle(sb.ToString());
            if (GenericConvName(title)) return false;

            string matchId = null;
            int owners = 0;
            foreach (KeyValuePair<string, List<string>> kv in _convNames)
            {
                bool has = false;
                for (int i = 0; i < kv.Value.Count; i++) if (kv.Value[i] == title) { has = true; break; }
                if (has) { owners++; matchId = kv.Key; }
            }
            if (owners != 1) return false;

            TaskItem t = FindTask(matchId);
            if (t == null || !t.Done) return false;
            AckTask(matchId);
            Evt("AUTO_ACK " + matchId + " title=" + title);
            return true;
        }

        void SaveState()
        {
            try
            {
                List<TaskItem> done = new List<TaskItem>();
                for (int i = 0; i < _tasks.Count; i++) if (_tasks[i].Done) done.Add(_tasks[i]);
                done.Sort(delegate(TaskItem a, TaskItem b) { return b.DoneWall.CompareTo(a.DoneWall); });
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < done.Count && i < 40; i++)
                {
                    TaskItem t = done[i];
                    DateTime at = t.DoneWall == DateTime.MinValue ? DateTime.Now : t.DoneWall;
                    sb.Append(t.Id).Append('|').Append(at.ToString("yyyy-MM-dd HH:mm:ss")).Append("\r\n");
                }
                File.WriteAllText(UnreadPath(), sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        void Evt(string s)
        {
            try
            {
                string p = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "events.log");
                FileInfo fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 200000) File.Delete(p);
                File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n", Encoding.UTF8);
            }
            catch
            {
            }
        }

        void MarkRunning(string id, string text)
        {
            if (string.IsNullOrEmpty(id))
            {
                TaskItem def = FindTask("default");
                if (def == null || def.Done) id = "auto:" + (++_autoId);
                else id = "default";
            }

            TaskItem t = FindTask(id);
            if (t == null)
            {
                t = new TaskItem();
                t.Id = id;
                t.CreateAt = _now;
                t.PopAt = _now;
                _tasks.Add(t);
            }
            bool wasDone = t.Done;
            t.Done = false;
            if (wasDone) SaveState();
            Evt("RUN " + id + " all=" + _tasks.Count);
            if (!string.IsNullOrEmpty(text)) t.Title = text;
        }

        void MarkDone(string id, string text)
        {
            TaskItem t = null;

            if (!string.IsNullOrEmpty(id))
            {
                t = FindTask(id);
            }
            else
            {
                for (int i = _tasks.Count - 1; i >= 0; i--)
                {
                    if (!_tasks[i].Done) { t = _tasks[i]; break; }
                }
            }

            if (t == null)
            {
                t = new TaskItem();
                t.Id = string.IsNullOrEmpty(id) ? ("auto:" + (++_autoId)) : id;
                t.CreateAt = _now;
                _tasks.Add(t);
            }

            if (!string.IsNullOrEmpty(text)) t.Title = text;
            if (!t.Done)
            {
                t.Done = true;
                t.DoneAt = _now;
                t.DoneWall = DateTime.Now;
                t.PopAt = _now;
                _popAt = _now;
                if (t.DoneSize <= 0)
                {
                    long sz = SessionLen(t.Id);
                    if (sz > 0) t.DoneSize = sz;
                }
                Evt("DONE " + t.Id + " all=" + _tasks.Count);
                SaveState();
                NoteDoneBase(t.Id);
            }
        }

        void RemoveTask(string id, bool onlyRunning)
        {
            bool removed = false;
            if (!string.IsNullOrEmpty(id))
            {
                for (int i = 0; i < _tasks.Count; i++)
                {
                    if (_tasks[i].Id == id) { Evt("REMOVE " + id); _tasks.RemoveAt(i); removed = true; break; }
                }
            }
            else
            {
                for (int i = _tasks.Count - 1; i >= 0; i--)
                {
                    if (!onlyRunning || !_tasks[i].Done) { _tasks.RemoveAt(i); removed = true; break; }
                }
            }
            if (removed) SaveState();
        }

        void ClearRunning()
        {
            for (int i = _tasks.Count - 1; i >= 0; i--) if (!_tasks[i].Done) _tasks.RemoveAt(i);
        }

        void SuppressDoneEnds()
        {
            bool any = false;
            for (int i = 0; i < _tasks.Count; i++)
            {
                if (_tasks[i].Done)
                {
                    _seenEnd[_tasks[i].Id] = DateTime.Now;
                    any = true;
                }
            }
            if (any) SaveSeenEnd();
        }

        void AckTask(string id)
        {
            bool removed = false;
            if (!string.IsNullOrEmpty(id))
            {
                for (int i = 0; i < _tasks.Count; i++)
                {
                    if (_tasks[i].Id == id && _tasks[i].Done)
                    {
                        // 收勾之前先记下当前文件长度：之后它再补写工具结果也不会被当成新一轮
                        NoteDoneBase(id);
                        _seenEnd[id] = DateTime.Now;
                        _tasks.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }
            }
            else
            {
                for (int i = _tasks.Count - 1; i >= 0; i--)
                {
                    if (_tasks[i].Done)
                    {
                        NoteDoneBase(_tasks[i].Id);
                        _seenEnd[_tasks[i].Id] = DateTime.Now;
                        _tasks.RemoveAt(i);
                        removed = true;
                    }
                }
            }
            if (removed)
            {
                SaveState();
                SaveSeenEnd();
            }
        }

        // 只有两种外观：还有对话在跑 -> 黄；全部跑完且还有没打开看的 -> 绿
        void RefreshBodyState()
        {
            PetState ns = (CountRunning() == 0 && CountDone() > 0) ? PetState.Done : PetState.Running;
            if (ns != _state)
            {
                _state = ns;
            }
        }

        // ------------------------------------------------------------ 跟随豆包对话
        // 豆包的办公模式每个对话都有一个会话工作区，agent 干活时会不断往
        // system\trajectory.jsonl 里追加事件。这里只看这个文件的写入时间：
        //   5 秒内写过   -> 该对话在运行（多一个问号）
        //   停写 5 秒以上，且最后一条是助手的正式回复（没有 tool_calls）
        //                -> 这一轮跑完了（问号变绿勾）
        // 长工具执行中途会一直保持问号，不会误判成完成。
        static string SessionRootPath()
        {
            string local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrEmpty(local)) return null;
            return Path.Combine(local, "Doubao", "User Data", "Default", ".doubao",
                "agent_mode", "workspace", ".sessions");
        }

        static string ReadLastLine(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    if (len <= 0) return null;
                    int n = (int)Math.Min(len, 65536);
                    fs.Seek(len - n, SeekOrigin.Begin);
                    byte[] buf = new byte[n];
                    int read = fs.Read(buf, 0, n);
                    string s = Encoding.UTF8.GetString(buf, 0, read);
                    s = s.TrimEnd('\r', '\n', ' ', '\t');
                    int p = s.LastIndexOf('\n');
                    if (p >= 0) s = s.Substring(p + 1);
                    s = s.Trim();
                    return s.Length == 0 ? null : s;
                }
            }
            catch
            {
                return null;
            }
        }

        static bool IsFinalAssistant(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            if (line.IndexOf("\"tool_calls\"", StringComparison.Ordinal) >= 0) return false;
            return Regex.IsMatch(line, "\"role\"\\s*:\\s*\"assistant\"");
        }

        // 已经打过勾的对话，之后文件再变长时，只有「追加内容里出现了用户消息」
        // 才算同一对话开了新一轮。工具结果、最后一条正式回复的补写都不算，
        // 这样不会把已完成的对勾又翻回问号。
        static bool HasUserRoleSince(string path, long fromSize)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    long start = fromSize;
                    if (start <= 0 || start >= len) start = len > 524288 ? len - 524288 : 0;
                    if (len <= start) return false;
                    int avail = (int)Math.Min(len - start, 1048576);
                    byte[] buf = new byte[avail];
                    fs.Seek(start, SeekOrigin.Begin);
                    int read = 0;
                    while (read < avail)
                    {
                        int r = fs.Read(buf, read, avail - read);
                        if (r <= 0) break;
                        read += r;
                    }
                    string s = Encoding.UTF8.GetString(buf, 0, read);
                    return Regex.IsMatch(s, "\"role\"\\s*:\\s*\"user\"");
                }
            }
            catch
            {
                return false;
            }
        }

        // 判过完成之后新增的内容里，是否冒出了新的「助手工具调用」。
        // 有 = 这一轮真的还在跑（一次次调工具），不是跑完后的结果补写。
        // 只扫上次扫过之后新增的字节；只在判完成/复活时清零。
        bool GrowthHasToolCalls(string sid, string path, long fromSize)
        {
            bool cached;
            if (_scanHit.TryGetValue(sid, out cached) && cached) return true;
            try
            {
                long start = fromSize;
                long known;
                if (_scanFrom.TryGetValue(sid, out known) && known > start) start = known;
                FileInfo fi = new FileInfo(path);
                long end = fi.Length;
                if (end <= start + 8) return false;
                const long maxChunk = 2 * 1024 * 1024;
                if (end - start > maxChunk) start = end - maxChunk;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    fs.Seek(start, SeekOrigin.Begin);
                    int avail = (int)(end - start);
                    byte[] buf = new byte[avail];
                    int read = 0;
                    while (read < avail)
                    {
                        int r = fs.Read(buf, read, avail - read);
                        if (r <= 0) break;
                        read += r;
                    }
                    string s = Encoding.UTF8.GetString(buf, 0, read);
                    if (s.IndexOf("\"tool_calls\"", StringComparison.Ordinal) >= 0) _scanHit[sid] = true;
                }
                _scanFrom[sid] = end;
                return _scanHit.TryGetValue(sid, out cached) && cached;
            }
            catch
            {
                return false;
            }
        }

        static bool HasSessionDir(string sid)
        {
            if (string.IsNullOrEmpty(sid)) return false;
            string root = SessionRootPath();
            if (root == null) return false;
            try { return Directory.Exists(Path.Combine(root, sid)); }
            catch { return false; }
        }

        static long SessionLen(string sid)
        {
            string root = SessionRootPath();
            if (root == null || string.IsNullOrEmpty(sid)) return 0;
            try
            {
                string dir = Path.Combine(root, sid, "agents");
                if (!Directory.Exists(dir)) return 0;
                string best = null;
                DateTime bmt = DateTime.MinValue;
                foreach (string f in Directory.GetFiles(dir, "trajectory.jsonl", SearchOption.AllDirectories))
                {
                    DateTime mt = File.GetLastWriteTime(f);
                    if (best == null || mt > bmt) { best = f; bmt = mt; }
                }
                if (best == null) return 0;
                return new FileInfo(best).Length;
            }
            catch { return 0; }
        }

        void RebuildSessionCache(string root)
        {
            try
            {
                _tjCache.Clear();
                _multiSess.Clear();
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string agents = Path.Combine(dir, "agents");
                    if (!Directory.Exists(agents)) continue;
                    string dirName = Path.GetFileName(dir);
                    string best = null;
                    DateTime bt = DateTime.MinValue;
                    foreach (string a in Directory.GetDirectories(agents))
                    {
                        // 多智能体对话：除了主 Agent（m_ 开头），还有 Organizer（o_）/ 子 Agent（s_）目录
                        string an = Path.GetFileName(a);
                        if (an.StartsWith("o_", StringComparison.OrdinalIgnoreCase)
                            || an.StartsWith("s_", StringComparison.OrdinalIgnoreCase)) _multiSess.Add(dirName);
                        string tj = Path.Combine(a, "system", "trajectory.jsonl");
                        if (!File.Exists(tj)) continue;
                        DateTime t = File.GetLastWriteTime(tj);
                        if (t > bt) { bt = t; best = tj; }
                    }
                    if (best != null) _tjCache[dirName] = best;
                }
            }
            catch { }
        }

        string ReadLastLineCached(string path)
        {
            try
            {
                string key = path + "|" + File.GetLastWriteTime(path).Ticks;
                string line;
                if (_lastLineCache.TryGetValue(key, out line)) return line;
                line = ReadLastLine(path);
                if (_lastLineCache.Count > 200) _lastLineCache.Clear();
                _lastLineCache[key] = line;
                return line;
            }
            catch
            {
                return ReadLastLine(path);
            }
        }

        bool FollowTick()
        {
            string root = SessionRootPath();
            if (root == null || !Directory.Exists(root)) return false;

            bool changed = false;
            bool doneBaseDirty = false;
            DateTime now = DateTime.Now;

            // 目录结构扫描：根目录一有变化（新建/删除对话）立刻重建，否则每 3 秒兜底重建一次
            DateTime rootMtime = DateTime.MinValue;
            try { rootMtime = Directory.GetLastWriteTime(root); }
            catch { }
            if (_now >= _nextScanAt || _tjCache.Count == 0 || rootMtime != _rootMtime)
            {
                RebuildSessionCache(root);
                _rootMtime = rootMtime;
                _nextScanAt = _now + 3.0;
            }

            bool hasPending = _pendingUntil > 0 && FindTask(PendingId) != null;
            double pendingAge = _pendingSince > 0 ? (_now - _pendingSince) : -1.0;
            string adoptSid = null;
            long adoptSize = 0;
            DateTime adoptMt = DateTime.MinValue;
            int adoptScore = 0;

            foreach (KeyValuePair<string, string> kv in _tjCache)
            {
                string sid = kv.Key;
                string newest = kv.Value;
                if (!File.Exists(newest)) continue;

                long size = 0;
                DateTime mt = DateTime.MinValue;
                try
                {
                    FileInfo fi = new FileInfo(newest);
                    size = fi.Length;
                    mt = fi.LastWriteTime;
                }
                catch { continue; }

                double age = (now - mt).TotalSeconds;
                string st = _sessState.ContainsKey(sid) ? _sessState[sid] : null;
                long prevSize = _sessSize.ContainsKey(sid) ? _sessSize[sid] : -1;
                string last = ReadLastLineCached(newest);
                bool final = IsFinalAssistant(last);
                bool isNew = st == null;
                TaskItem t = FindTask(sid);

                // 事件里刚亮的问号等到了真实会话：合并成同一个标记
                if (t == null && isNew && MergeEventTask(sid, size, mt)) continue;

                // 事件日志驱动的任务以事件为准：轨迹文件不再改它的运行/完成状态
                if (t != null && t.EvtBound)
                {
                    _sessSize[sid] = size;
                    continue;
                }

                // 多智能体对话：主 Agent 交棒就收了尾，但子 Agent 还在跑（看板还有“进行中”、
                // 前端日志里还有子 Agent 的动静）。桌宠这边可能还没有它的问号（重启过、或上一轮被
                // 误判收掉了）——把问号补回来并挂起（SubWait），等子 Agent 停下来再翻 ✓。
                if (t == null && _multiSess.Contains(sid) && SubagentAlive(sid))
                {
                    MarkRunning(sid, null);
                    TaskItem su = FindTask(sid);
                    if (su != null)
                    {
                        su.EvtBound = true;
                        su.SubWait = true;
                        su.BindSize = size;
                        su.BindMt = mt;
                    }
                    _sessState[sid] = "run";
                    _sessSize[sid] = size;
                    Evt("SUB_REVIVE " + sid);
                    changed = true;
                    continue;
                }

                // 已经显示对勾的对话，只有「新增内容里出现了用户消息」才是同一对话开了新一轮。
                // 工具结果、正式回复的补写都只是收尾噪声，不能把 ✓ 翻回问号。
                if (t != null && t.Done)
                {
                    if (t.DoneSize < long.MaxValue && size > t.DoneSize + 8)
                    {
                        bool newUser = HasUserRoleSince(newest, t.DoneSize);
                        if (newUser || GrowthHasToolCalls(sid, newest, t.DoneSize))
                        {
                            t.Done = false;
                            t.BindSize = size;
                            t.BindMt = mt;
                            t.PopAt = _now;
                            _doneBase.Remove(sid);
                            _doneBaseAt.Remove(sid);
                            _scanFrom.Remove(sid);
                            _scanHit.Remove(sid);
                            doneBaseDirty = true;
                            Evt("REVIVE " + sid + " user=" + (newUser ? "1" : "0") + " call=" + (newUser ? "0" : "1") + " size=" + size + " doneSize=" + t.DoneSize);
                            SaveState();
                            st = "run";
                            _sessState[sid] = "run";
                            changed = true;
                        }
                        else
                        {
                            // 收尾补写：把基线推到最新长度，对勾保持不变
                            t.DoneSize = size;
                        }
                    }
                }

                if (!final)
                {
                    // 末行不是助手的正式回复 = 这一轮还没结束；只要最近半小时写过就认
                    if (age <= 1800.0)
                    {
                        if (t == null)
                        {
                            // 文件最后写入早于「这一轮结束事件」：就是收尾补写，不是新一轮。
                            // 重启后也靠这条，不会把上一小时的定时任务又点亮成问号。
                            DateTime lastEnd;
                            if (_seenEnd.TryGetValue(sid, out lastEnd) && mt <= lastEnd.AddSeconds(2))
                            {
                                _sessState[sid] = "done";
                                _sessSize[sid] = size;
                                continue;
                            }
                            // 刚判过完成的对话（定时任务最常见）：末行是工具结果只是收尾补写，
                            // 只有追加内容里出现用户的新消息、或冒出新的助手工具调用，才算真的又跑起来了。
                            long db = DoneBaseOf(sid);
                            if (db > 0 && size <= db + 8)
                            {
                                st = "done";
                                _sessState[sid] = "done";
                                _sessSize[sid] = size;
                                continue;
                            }
                            if (db > 0 && !HasUserRoleSince(newest, db) && !GrowthHasToolCalls(sid, newest, db))
                            {
                                _doneBase[sid] = size;
                                _doneBaseAt[sid] = DateTime.Now;
                                doneBaseDirty = true;
                                st = "done";
                                _sessState[sid] = "done";
                                _sessSize[sid] = size;
                                continue;
                            }
                            if (db > 0)
                            {
                                // 真的还在跑：把「已完成」的基线和扫描位都清掉，重新当运行中
                                _doneBase.Remove(sid);
                                _doneBaseAt.Remove(sid);
                                _scanFrom.Remove(sid);
                                _scanHit.Remove(sid);
                                doneBaseDirty = true;
                                Evt("REVIVE_CALL " + sid + " size=" + size);
                            }
                            MarkRunning(sid, null);
                            t = FindTask(sid);
                            Evt("TRACK " + sid + " size=" + size);
                            changed = true;
                        }
                        if (t != null && !t.Done)
                        {
                            // 绑定/滚动阈值：记住这一轮「到目前为止」的文件长度
                            t.BindSize = size;
                            t.BindMt = mt;
                        }
                        st = "run";
                        _sessState[sid] = "run";
                    }
                }
                else
                {
                    if (t != null && !t.Done)
                    {
                        // 只有「末行正式回复」且「文件比绑定时更长」才承认这一轮结束。
                        // 豆包准备期会把旧内容重写一遍，此时末行可能还是旧的正式回复。
                        // 再看 6 秒静默：这一轮里偶尔会冒出一条「像正式回复」的中间消息，
                        // 紧接着又继续调工具；不给它冷静 6 秒，头顶的绿勾会一闪一闪。
                        if (size > t.BindSize + 4 && mt > t.BindMt && age >= 6.0)
                        {
                            if (SubagentAlive(sid))
                            {
                                // 末行像是说完了，但子 Agent 还在跑：挂起等它，不当完成
                                t.SubWait = true;
                                t.EvtBound = true;
                                t.EvtStartAt = 0;
                                _sessState[sid] = "run";
                                Evt("SUB_HOLD " + sid);
                                changed = true;
                            }
                            else
                            {
                                MarkDone(sid, null);
                                t.DoneSize = size;
                                _sessState[sid] = "done";
                                changed = true;
                            }
                        }
                    }
                    else if (t == null && st == null && age <= 900.0)
                    {
                        // 程序刚启动/重启，会话在这之前就收尾了：近 15 分钟内完成的补一个未读对勾
                        MarkDone(sid, null);
                        TaskItem nd = FindTask(sid);
                        if (nd != null) nd.DoneSize = size;
                        _sessState[sid] = "done";
                        changed = true;
                    }
                }

                _sessSize[sid] = size;

                // 谁最像「刚按下的那一次发送」落地的新会话：新出现的、刚变长的、刚开始跑且晚于发送时刻
                if (hasPending)
                {
                    bool afterSend = pendingAge >= 0 && age <= pendingAge + 3.0;
                    int score = 0;
                    if (!final && afterSend) score = 3;
                    else if (isNew && afterSend) score = 2;
                    else if (prevSize >= 0 && size > prevSize + 8 && afterSend) score = 2;
                    if (score > 0 && (score > adoptScore || (score == adoptScore && mt > adoptMt)))
                    {
                        adoptScore = score;
                        adoptSid = sid;
                        adoptSize = size;
                        adoptMt = mt;
                    }
                }
            }

            // 认领：把占位问号直接改名成真实会话，不删了再加，避免闪没
            if (hasPending && adoptSid != null)
            {
                TaskItem real = FindTask(adoptSid);
                TaskItem p = FindTask(PendingId);
                if (real != null)
                {
                    if (real.Done)
                    {
                        real.Done = false;
                        real.BindSize = adoptSize;
                        real.BindMt = adoptMt;
                        Evt("ADOPT_EXIST " + adoptSid + " size=" + adoptSize);
                    }
                    if (p != null) RemoveTask(PendingId, true);
                }
                else if (p != null)
                {
                    p.Id = adoptSid;
                    p.BindSize = adoptSize;
                    p.BindMt = adoptMt;
                    Evt("ADOPT " + adoptSid + " size=" + adoptSize);
                }
                else
                {
                    MarkRunning(adoptSid, null);
                    TaskItem nt = FindTask(adoptSid);
                    if (nt != null) { nt.BindSize = adoptSize; nt.BindMt = adoptMt; }
                }
                _sessState[adoptSid] = "run";
                _sessSize[adoptSid] = adoptSize;
                _pendingUntil = -1.0;
                _pendingSince = -1.0;
                changed = true;
            }
            else if (hasPending && _now >= _pendingUntil)
            {
                // 一直没等到真实会话（比如在搜索框里回车）：超时才撤回
                Evt("PENDING_END timeout run=" + CountRunning() + " done=" + CountDone());
                if (FindTask(PendingId) != null)
                {
                    RemoveTask(PendingId, true);
                    changed = true;
                }
                _pendingUntil = -1.0;
                _pendingSince = -1.0;
            }

            if (_pendingUntil > 0 && FindTask(PendingId) == null)
            {
                _pendingUntil = -1.0;
                _pendingSince = -1.0;
            }

            // 挂起等子 Agent 的问号（SubWait）：主会话说完了，但 Organizer / 子 Agent 还在跑。
            // 子 Agent 真的停下来之后（看板不再“进行中”、前端日志也没有子 Agent 动静），才翻成 ✓。
            for (int i = _tasks.Count - 1; i >= 0; i--)
            {
                TaskItem w = _tasks[i];
                if (w.Done || !w.SubWait) continue;
                if (SubagentAlive(w.Id)) continue;
                w.SubWait = false;
                MarkDone(w.Id, null);
                TaskItem wd = FindTask(w.Id);
                if (wd != null)
                {
                    long wsz = SessionLen(wd.Id);
                    wd.DoneSize = wsz > 0 ? wsz : long.MaxValue;
                }
                _sessState[w.Id] = "done";
                Evt("EVT_SUB_DONE " + w.Id);
                changed = true;
            }

            // 会话轨迹一小时没动过、又没有结束事件的问号：多半是那一轮被中断、结束事件丢了，
            // 一直挂着会让人以为还在跑，撤掉。（下载、长任务之间可能隔很久才写一次，别设太短）
            for (int i = _tasks.Count - 1; i >= 0; i--)
            {
                TaskItem idle = _tasks[i];
                if (idle.Done || idle.EvtBound || idle.Id == PendingId) continue;
                if (idle.BindMt == DateTime.MinValue) continue;
                if ((now - idle.BindMt).TotalSeconds > 3600.0)
                {
                    Evt("STALE_IDLE " + idle.Id);
                    _tasks.RemoveAt(i);
                    changed = true;
                }
            }

            // 不再按「切回豆包」统一清空：那样会把没打开过的对话的 ✓ 一起抹掉。
            // 现在 ✓ 只在用户点它（或接口 ack）时消失。
            _fgWas = IsDoubaoForeground();

            if (doneBaseDirty) SaveDoneBase();
            return changed;
        }

        // ------------------------------------------------------------ 豆包事件日志
        // 豆包前端会把会话事件写进 sdk_storage\log\saman_frontend_*.log：
        //   on_message_session_start  发送后约 1 秒（比会话目录早十几秒）
        //   on_message_session_end    这一轮真正结束（唯一可信的结束证据）
        // 只把 start 当作「发送信号」去点亮占位问号，end 用来提前收尾；
        // 具体身份仍以会话目录为准，避免两套 ID 打架。
        string EventLogDir()
        {
            if (!string.IsNullOrEmpty(PetForm.EvtDirOverride) && Directory.Exists(PetForm.EvtDirOverride)) return PetForm.EvtDirOverride;
            string env = Environment.GetEnvironmentVariable("DOUBAOPET_EVT_DIR");
            if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return env;
            if (_cfg != null && !string.IsNullOrEmpty(_cfg.EvtDir) && Directory.Exists(_cfg.EvtDir)) return _cfg.EvtDir;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] names = new string[] { "Doubao", "DoubaoWork" };
            for (int i = 0; i < names.Length; i++)
            {
                string d = Path.Combine(Path.Combine(local, names[i]), "User Data\\sdk_storage\\log");
                if (Directory.Exists(d)) return d;
            }
            return null;
        }

        bool EventTick(bool endOnly)
        {
            string dir = EventLogDir();
            if (dir == null) return false;
            string[] files;
            try { files = Directory.GetFiles(dir, "saman_frontend_*.log"); }
            catch { return false; }
            if (files.Length == 0) return false;

            Array.Sort(files, delegate(string a, string b)
            {
                DateTime ta = DateTime.MinValue, tb = DateTime.MinValue;
                try { ta = File.GetLastWriteTime(a); } catch { }
                try { tb = File.GetLastWriteTime(b); } catch { }
                return tb.CompareTo(ta);
            });

            bool changed = false;
            // 启动后的第一次巡检：把「还在跑、但 start 早于本次启动」的云任务从当日日志里捞回来
            if (_evtBoot && RestoreRunningCloudTasks()) changed = true;
            int n = files.Length < 2 ? files.Length : 2;
            for (int i = 0; i < n; i++)
            {
                string p = files[i];
                long len;
                try { len = new FileInfo(p).Length; } catch { continue; }
                long off;
                if (!_evtOff.TryGetValue(p, out off))
                {
                    // 启动时只回读最后 1MB（再按 2 分钟窗口过滤）；
                    // 运行中才出现的新文件（日志轮转）直接从末尾开始，不回放历史
                    if (_evtBoot) off = len > 1048576 ? len - 1048576 : 0;
                    else off = len;
                    _evtOff[p] = off;
                }
                if (len < off) off = 0;
                if (len <= off) continue;
                bool ch = ReadEventFile(p, ref off, len, endOnly);
                _evtOff[p] = off;
                changed = changed || ch;
            }

            // 事件点亮的问号一直等不到结束（豆包被关掉、日志被清掉）：留一小时就撤掉，
            // 不能让一个问号永远挂在头顶。
            for (int i = _tasks.Count - 1; i >= 0; i--)
            {
                TaskItem t = _tasks[i];
                if (t.EvtBound && !t.Done && t.EvtStartAt > 0 && _now - t.EvtStartAt > 3600.0)
                {
                    Evt("EVT_STALE " + t.Id);
                    _tasks.RemoveAt(i);
                    changed = true;
                }
            }
            _evtBoot = false;
            return changed;
        }

        // 桌宠重启时，还在跑的云任务不会有新的 start 事件：它的 start 发生在启动之前，
        // 早过了开机回看的 2 分钟窗口。这里在启动第一次巡检时把当日最新的前端日志从头看一遍：
        // 某个对话「最后一次会话事件是云任务 / 重连任务流（resume_task）的 start、之后没有 end」，
        // 就说明它还在跑，把问号补回来。本地对话不在此列（轨迹文件自己会点亮）。
        bool RestoreRunningCloudTasks()
        {
            string dir = EventLogDir();
            if (dir == null) return false;
            string[] files;
            try { files = Directory.GetFiles(dir, "saman_frontend_*.log"); }
            catch { return false; }
            if (files.Length == 0) return false;
            string path = null;
            DateTime newest = DateTime.MinValue;
            for (int i = 0; i < files.Length; i++)
            {
                DateTime t;
                try { t = File.GetLastWriteTime(files[i]); }
                catch { continue; }
                if (t > newest) { newest = t; path = files[i]; }
            }
            if (path == null) return false;

            Dictionary<string, bool> running = new Dictionary<string, bool>();
            Dictionary<string, DateTime> startedAt = new Dictionary<string, DateTime>();
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string ln;
                    while ((ln = sr.ReadLine()) != null)
                    {
                        if (ln.IndexOf("on_message_session_", StringComparison.Ordinal) < 0) continue;
                        bool isStart = ln.IndexOf("\"eventName\":\"on_message_session_start\"", StringComparison.Ordinal) >= 0;
                        bool isEnd = ln.IndexOf("\"eventName\":\"on_message_session_end\"", StringComparison.Ordinal) >= 0;
                        if (!isStart && !isEnd) continue;
                        string c = JStr(ln, "conversation_id");
                        if (c.Length == 0) continue;
                        if (isStart)
                        {
                            bool remote = JStr(ln, "computer_type") == "cloud"
                                || ln.IndexOf("\"chat_session_scene\":\"resume_task\"", StringComparison.Ordinal) >= 0;
                            if (!remote) continue;
                            running[c] = true;
                            startedAt[c] = EventLineTime(ln);
                        }
                        else
                        {
                            running[c] = false;
                        }
                    }
                }
            }
            catch { return false; }

            bool changed = false;
            foreach (KeyValuePair<string, bool> kv in running)
            {
                if (!kv.Value) continue;
                DateTime t0;
                startedAt.TryGetValue(kv.Key, out t0);
                // 太久以前的 start 多半是当时结束事件丢了（豆包被关掉 / 崩了），别凭它补问号
                if (t0 == DateTime.MinValue || (DateTime.Now - t0).TotalHours > 4.0) continue;
                if (FindTask(kv.Key) != null) continue;
                TaskItem et = new TaskItem();
                et.Id = kv.Key;
                et.CreateAt = _now;
                et.PopAt = _now;
                et.EvtBound = true;
                et.Cloud = true;
                et.EvtStartAt = _now;
                et.EvtStartWall = t0;
                _tasks.Add(et);
                _sessState[kv.Key] = "run";
                Evt("EVT_START_BOOT " + kv.Key);
                changed = true;
            }
            return changed;
        }

        bool ReadEventFile(string path, ref long off, long len, bool endOnly)
        {
            bool changed = false;
            FileStream fs = null;
            try
            {
                fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long avail = len - off;
                if (avail <= 0) return false;
                if (avail > 4194304) avail = 4194304;
                byte[] buf = new byte[(int)avail];
                fs.Seek(off, SeekOrigin.Begin);
                int read = 0;
                while (read < buf.Length)
                {
                    int r = fs.Read(buf, read, buf.Length - read);
                    if (r <= 0) break;
                    read += r;
                }
                int lastNl = -1;
                for (int i = read - 1; i >= 0; i--) if (buf[i] == (byte)'\n') { lastNl = i; break; }
                if (lastNl < 0) return false;
                string block = Encoding.UTF8.GetString(buf, 0, lastNl + 1);
                off += lastNl + 1;
                string[] lines = block.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i].TrimEnd('\r');
                    if (ln.Length == 0) continue;
                    CacheConvInfo(ln);
                    NoteSubAgentActivity(ln);
                    if (HandleEventLine(ln, endOnly)) changed = true;
                }
            }
            catch { }
            finally { if (fs != null) fs.Close(); }
            return changed;
        }

        // 子 Agent（Organizer / sub_agent）干活时前端日志刷得很密：multi_env_*、agent_sandbox_toolcall_exec、
        // cua_agent_tool_call_delivery 等，都带 conversation_id（或 conversationId）。
        // 记下每个对话最后一次有子 Agent 动静的时间（取日志行自己的时间戳，启动回读旧行不算数）。
        void NoteSubAgentActivity(string line)
        {
            if (line.IndexOf("sub_agent", StringComparison.Ordinal) < 0
                && line.IndexOf("\"agent_type\":\"organizer\"", StringComparison.Ordinal) < 0
                && line.IndexOf("\"agentId\":\"s_", StringComparison.Ordinal) < 0
                && line.IndexOf("\"agentId\":\"o_", StringComparison.Ordinal) < 0) return;
            string conv = JStr(line, "conversation_id");
            if (conv.Length == 0) conv = JStr(line, "conversationId");
            if (conv.Length == 0) return;
            DateTime t = EventLineTime(line);
            if (t == DateTime.MinValue) t = DateTime.Now;
            _subAct[conv] = t;
            if (_subAct.Count > 300) _subAct.Clear();
        }

        // 这个对话的子 Agent 还在干活吗？多智能体对话里，主 Agent 交棒后会先发一条
        // on_message_session_end（“这一轮说完了”），但 Organizer / 子 Agent 其实还在后台跑。
        // 判断依据（只要有一条成立就算还在跑）：
        //   0) 前提：会话目录 agents\ 下除了主 Agent（m_ 开头）还有 o_（Organizer）/ s_（子 Agent）目录；
        //   1) 前端日志里最近 2 分钟还有这个对话的子 Agent 事件；
        //   2) board.md（任务公告板）里还有“进行中”的任务，且最近 3 分钟还在刷新（心跳约每分钟一次）。
        // 单智能体对话（只有 m_ 目录）永远返回 false，不影响原来的逻辑。
        bool SubagentAlive(string sid)
        {
            if (string.IsNullOrEmpty(sid)) return false;
            string root = SessionRootPath();
            if (root == null) return false;
            try
            {
                string dir = Path.Combine(root, sid);
                string agents = Path.Combine(dir, "agents");
                if (!Directory.Exists(agents)) return false;
                bool sub = false;
                foreach (string a in Directory.GetDirectories(agents))
                {
                    string nm = Path.GetFileName(a);
                    if (nm.StartsWith("o_", StringComparison.OrdinalIgnoreCase)
                        || nm.StartsWith("s_", StringComparison.OrdinalIgnoreCase)) { sub = true; break; }
                }
                if (!sub) return false;

                DateTime act;
                if (_subAct.TryGetValue(sid, out act) && (DateTime.Now - act).TotalSeconds <= 120.0) return true;

                string board = Path.Combine(dir, "board.md");
                if (!File.Exists(board)) return false;
                if ((DateTime.Now - File.GetLastWriteTime(board)).TotalSeconds > 180.0) return false;
                string txt = File.ReadAllText(board, Encoding.UTF8);
                string[] rows = txt.Split('\n');
                for (int i = 0; i < rows.Length; i++)
                {
                    string rr = rows[i].Trim();
                    if (rr.Length == 0 || rr[0] != '|') continue;
                    string[] cells = rr.Split('|');
                    if (cells.Length < 6) continue;
                    // | 任务ID | 标题 | Organizer | 开始时间 | 状态 | 进度 | ... |
                    if (cells[5].Trim().IndexOf("进行中", StringComparison.Ordinal) >= 0) return true;
                }
                return false;
            }
            catch { return false; }
        }

        static string JStr(string s, string key)
        {
            Match m = Regex.Match(s, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        static bool EventTimeRecent(string line)
        {
            DateTime t = EventLineTime(line);
            if (t == DateTime.MinValue) return true;
            return Math.Abs((DateTime.Now - t).TotalMinutes) <= 30.0;
        }

        static DateTime EventLineTime(string line)
        {
            Match m = Regex.Match(line, "(\\d{2})(\\d{2})/(\\d{2})(\\d{2})(\\d{2})\\.(\\d{3})");
            if (!m.Success) return DateTime.MinValue;
            try
            {
                DateTime now = DateTime.Now;
                int mo = int.Parse(m.Groups[1].Value), da = int.Parse(m.Groups[2].Value);
                int hh = int.Parse(m.Groups[3].Value), mi = int.Parse(m.Groups[4].Value), ss = int.Parse(m.Groups[5].Value);
                int ms = int.Parse(m.Groups[6].Value);
                DateTime t = new DateTime(now.Year, mo, da, hh, mi, ss, ms);
                if (t > now.AddDays(1)) t = t.AddYears(-1);
                return t;
            }
            catch { return DateTime.MinValue; }
        }

        bool HandleEventLine(string line, bool endOnly)
        {
            bool start = line.IndexOf("\"eventName\":\"on_message_session_start\"", StringComparison.Ordinal) >= 0;
            bool end = line.IndexOf("\"eventName\":\"on_message_session_end\"", StringComparison.Ordinal) >= 0;

            // 用户点开某个对话（initChatView）：不该要他一直供着那个 ✓，
            // 打开就算看过，直接收掉。普通问答的标题对不上也能靠这条兜底。
            if (!start && !end
                && line.IndexOf("\"eventName\":\"load_conversation_info\"", StringComparison.Ordinal) >= 0
                && line.IndexOf("\"scene\":\"initChatView\"", StringComparison.Ordinal) >= 0)
            {
                string oc = JStr(line, "conversation_id");
                TaskItem ot = FindTask(oc);
                if (!_evtBoot && ot != null && ot.Done)
                {
                    AckTask(oc);
                    Evt("EVT_OPEN_ACK " + oc);
                    return true;
                }
                return false;
            }

            // 用户按下回车时，键盘钩子会先亮一个占位问号（__doubao_send__）。豆包紧接着会在日志里记下
            // 这条消息的提交路由（input_submit_route：发去哪个对话、怎么发的）。
            // 如果那个对话本来就在跑（消息排进正在运行的任务 / 直接插进云任务），豆包不会再发新的
            // on_message_session_start，占位问号就没人认领 —— 等原来那个任务结束，它就变成唯一剩下的
            // 问号，还要赖到超时（最长 5 分钟）。这种占位是多余的（那个对话的问号本来就亮着），直接撤掉。
            if (!start && !end && _pendingUntil > 0
                && line.IndexOf("\"eventName\":\"input_submit_route\"", StringComparison.Ordinal) >= 0)
            {
                string sc = JStr(line, "conversation_id");
                TaskItem st = sc.Length > 0 ? FindTask(sc) : null;
                if (st != null && !st.Done && FindTask(PendingId) != null)
                {
                    Evt("SEND_DUP " + sc + " route=" + JStr(line, "route"));
                    RemoveTask(PendingId, true);
                    _pendingUntil = -1.0;
                    _pendingSince = -1.0;
                    return true;
                }
            }

            if (!start && !end) return false;
            if (!EventTimeRecent(line)) return false;

            string conv = JStr(line, "conversation_id");
            if (string.IsNullOrEmpty(conv)) conv = JStr(line, "chat_session_id");
            if (string.IsNullOrEmpty(conv)) return false;

            bool changed = false;
            DateTime evtTime = EventLineTime(line);

            // 只读结束事件模式：本地有会话目录的对话由轨迹文件点亮问号，事件里的 start 不抢跑。
            // 但普通问答、跑在云电脑上的办公任务（computer_type=cloud）本地根本没有会动的会话目录，
            // 除了事件没有别的办法看见它，这类必须放行 start，否则桌宠对它们完全没反应。
            // 不能只看「目录在不在」：像「寻找需求」这种对话以前在本地跑过、留了个旧目录，
            // 之后一直跑在云电脑上、目录永远不会再变 —— 按「有目录就丢 start」处理的话，
            // 它的问号永远点不亮，键盘占位的那个问号还会在跑完之后赖着 5 分钟不走。
            // 前端重连任务流（chat_session_scene=resume_task）同理，它也不带 computer_type。
            string evtCtype = JStr(line, "computer_type");
            bool remoteTask = evtCtype == "cloud"
                || line.IndexOf("\"chat_session_scene\":\"resume_task\"", StringComparison.Ordinal) >= 0;
            if (endOnly && start && !remoteTask && HasSessionDir(conv)) return false;
            // 刚启动时补历史：start 超过 2 分钟就不再点亮，免得给早跑完的对话留一个死问号
            if (endOnly && start && _evtBoot
                && (evtTime == DateTime.MinValue || (DateTime.Now - evtTime).TotalSeconds > 120.0)) return false;

            // 启动时只补最近完成的对勾：完整事件模式 2 分钟，只读结束事件 5 分钟
            double bootWin = endOnly ? 300.0 : 120.0;
            if (_evtBoot && evtTime != DateTime.MinValue && (DateTime.Now - evtTime).TotalSeconds > bootWin) return false;
            if (start)
            {
                // 新一轮开始：上一轮映射到会话 id 的别名作废；上一轮的“等子 Agent”挂起也清零
                _evtAlias.Remove(conv);
                _subAct.Remove(conv);
                TaskItem et = FindTask(conv);
                if (et != null)
                {
                    if (et.Done)
                    {
                        // 上一轮的 ✓ 还没看，这一轮又发了：翻回运行
                        MarkRunning(conv, null);
                        et = FindTask(conv);
                        if (et != null)
                        {
                            et.EvtBound = true;
                            et.EvtStartAt = _now;
                            et.EvtStartWall = evtTime == DateTime.MinValue ? DateTime.Now : evtTime;
                            et.Cloud = remoteTask;
                            et.SubWait = false;
                        }
                        Evt("EVT_START_REVIVE " + conv);
                        changed = true;
                    }
                    else
                    {
                        et.EvtBound = true;
                        if (remoteTask) et.Cloud = true;
                        et.SubWait = false;
                    }
                }
                else
                {
                    double lag = evtTime == DateTime.MinValue ? 0 : Math.Max(0, (DateTime.Now - evtTime).TotalSeconds);
                    et = new TaskItem();
                    et.Id = conv;
                    et.CreateAt = _now;
                    et.PopAt = _now;
                    et.EvtBound = true;
                    et.Cloud = remoteTask;
                    et.EvtStartAt = _now - lag;
                    et.EvtStartWall = evtTime == DateTime.MinValue ? DateTime.Now : evtTime;
                    _tasks.Add(et);
                    _sessState[conv] = "run";
                    Evt("EVT_START " + conv);
                    changed = true;
                }
                // 事件已经确认发出去了，键盘占位可以退场
                if (_pendingUntil > 0 && FindTask(PendingId) != null)
                {
                    RemoveTask(PendingId, true);
                    _pendingUntil = -1.0;
                    _pendingSince = -1.0;
                    changed = true;
                }
                return changed;
            }

            string key = conv;
            if (_evtAlias.ContainsKey(conv)) key = _evtAlias[conv];

            // 没有会话目录、也没看到这一轮的 start（事件被漏读、或普通问答根本没 start）：
            // 运行中允许补一个 ✓（用户刚问完就该看到对勾），
            // 但刚启动时只补 2 分钟内结束的，避免重启后凭空冒出一堆旧对勾。
            if (endOnly && FindTask(key) == null && FindTask(conv) == null && !HasSessionDir(conv))
            {
                if (_evtBoot && (evtTime == DateTime.MinValue || (DateTime.Now - evtTime).TotalSeconds > 120.0)) return false;
            }

            // 同一轮会成对发 r=0 / r=1 两条结束事件：只处理一次，
            // 也避免对勾被自动收掉后又被第二条结束事件补回来
            string cs = JStr(line, "chat_session_id");
            if (cs.Length > 0)
            {
                if (_evtEndGuard.ContainsKey(cs) && _now - _evtEndGuard[cs] < 300.0) return false;
                _evtEndGuard[cs] = _now;
                if (_evtEndGuard.Count > 300) _evtEndGuard.Clear();
            }

            bool cancel = JStr(line, "cancel_source").Length > 0 || JStr(line, "agent_error") == "1";
            if (endOnly)
            {
                DateTime seen;
                if (evtTime != DateTime.MinValue && _seenEnd.TryGetValue(conv, out seen) && evtTime <= seen.AddSeconds(2)) return false;
                if (evtTime != DateTime.MinValue)
                {
                    _seenEnd[conv] = evtTime;
                    SaveSeenEnd();
                }
            }
            if (cancel)
            {
                TaskItem ct = FindTask(key);
                if (ct != null && !ct.Done)
                {
                    RemoveTask(key, true);
                    NoteDoneBase(conv);
                    Evt("EVT_CANCEL " + key + " (" + conv + ")");
                    changed = true;
                }
                if (endOnly) return changed;
                _sessState[conv] = "done";
                _sessState[key] = "done";
                _evtAlias.Remove(conv);
                if (_pendingUntil > 0 && FindTask(PendingId) != null)
                {
                    RemoveTask(PendingId, true);
                    _pendingUntil = -1.0;
                    _pendingSince = -1.0;
                    changed = true;
                }
                return changed;
            }

            TaskItem t = FindTask(key);
            if (t == null && key != conv) t = FindTask(conv);
            // 有些 start 事件不带 conversation_id，只能先用 chat_session_id 命名一个临时占位；
            // 结束事件带着同一个 chat_session_id 回来，就把它认领过来改成真会话 id，
            // 否则同一个对话会同时顶着一个问号和一个对勾（多出来的那个问号就是这么来的）。
            if (t == null && cs.Length > 0) t = FindTask(cs);
            if (t != null)
            {
                if (!t.Done && t.Id != conv && FindTask(conv) == null)
                {
                    string oldId = t.Id;
                    _tasks.Remove(t);
                    _evtAlias[oldId] = conv;
                    t.Id = conv;
                    _tasks.Add(t);
                    Evt("EVT_END_FOLD " + oldId + " -> " + conv);
                    changed = true;
                }
                // 顺手清掉同一轮遗留的 chat_session_id 影子任务
                if (cs.Length > 0 && cs != t.Id && cs != conv)
                {
                    TaskItem sh = FindTask(cs);
                    if (sh != null && !sh.Done)
                    {
                        RemoveTask(cs, true);
                        Evt("EVT_SHADOW_DROP " + cs);
                        changed = true;
                    }
                }
                if (!t.Done)
                {
                    // 多智能体对话：主 Agent 这一轮说完了（“已交给子 Agent 去做…”），但 Organizer / 子 Agent
                    // 还在后台跑（看板还在刷新、前端日志里还有子 Agent 的动静）。这时不能把问号翻成 ✓
                    // （翻了还会被 AUTO_ACK 顺手收走）—— 先挂着（SubWait），等子 Agent 真的停下来，
                    // 由 FollowTick 的看护收尾。
                    if (SubagentAlive(t.Id))
                    {
                        t.SubWait = true;
                        t.EvtBound = true;
                        t.EvtStartAt = 0;
                        _sessState[conv] = "run";
                        _sessState[t.Id] = "run";
                        Evt("EVT_END_HOLD " + t.Id + " (" + conv + ")");
                        changed = true;
                    }
                    else
                    {
                        MarkDone(t.Id, null);
                        long sz = SessionLen(t.Id);
                        t.DoneSize = sz > 0 ? sz : (_sessSize.ContainsKey(t.Id) && _sessSize[t.Id] > 0 ? _sessSize[t.Id] : long.MaxValue);
                        if (!endOnly)
                        {
                            t.EvtBound = true;
                            t.EvtStartAt = 0;
                        }
                        Evt("EVT_END " + t.Id + " (" + conv + ")");
                        _sessState[conv] = "done";
                        _sessState[t.Id] = "done";
                        changed = true;
                    }
                }
                else
                {
                    if (!endOnly)
                    {
                        t.EvtBound = true;
                    }
                    _sessState[conv] = "done";
                    _sessState[t.Id] = "done";
                }
            }
            else
            {
                if (endOnly)
                {
                    if (SubagentAlive(conv))
                    {
                        // 没登记过这个对话（比如桌宠重启过），但它的子 Agent 还在跑：亮问号并挂起
                        MarkRunning(conv, null);
                        TaskItem h = FindTask(conv);
                        if (h != null)
                        {
                            h.EvtBound = true;
                            h.SubWait = true;
                            h.EvtStartAt = 0;
                        }
                        _sessState[conv] = "run";
                        Evt("EVT_END_HOLD_NEW " + conv);
                        return true;
                    }
                    // 桌宠没登记过这个对话（程序刚启动、或普通问答/云电脑任务没有会话目录）：
                    // 直接补一个未读对勾，之后靠「点开对话」或手点来收。
                    MarkDone(conv, null);
                    TaskItem nt = FindTask(conv);
                    if (nt != null)
                    {
                        long sz = SessionLen(conv);
                        nt.DoneSize = sz > 0 ? sz : long.MaxValue;
                        nt.EvtStartAt = 0;
                        nt.EvtBound = true;
                    }
                    Evt("EVT_END_NEW " + conv);
                    _sessState[conv] = "done";
                    return true;
                }

                // 没赶上看 start：只有一个在跑，就认为结束的是它；一个都没跑，就当普通问答补个 ✓
                TaskItem sole = null;
                int rc = 0;
                for (int i = 0; i < _tasks.Count; i++)
                {
                    if (!_tasks[i].Done) { rc++; sole = _tasks[i]; }
                }
                if (rc == 1 && sole != null)
                {
                    MarkDone(sole.Id, null);
                    sole.EvtBound = true;
                    sole.EvtStartAt = 0;
                    Evt("EVT_END_SOLE " + sole.Id + " (" + conv + ")");
                    changed = true;
                }
                else if (rc == 0)
                {
                    // 同一次结束，UI 会话 id 和任务会话 id 会各发一条 end（相隔几毫秒）：
                    // 后到的那条把刚才的 ✓ 改名收编，避免一个对话顶两个对勾
                    TaskItem just = null;
                    for (int i = 0; i < _tasks.Count; i++)
                    {
                        TaskItem d = _tasks[i];
                        if (d.Done && d.EvtBound && d.Id != conv && _now - d.DoneAt <= 5.0) { just = d; break; }
                    }
                    if (just != null)
                    {
                        string oldId = just.Id;
                        _tasks.Remove(just);
                        _evtAlias[oldId] = conv;
                        just.Id = conv;
                        just.DoneSize = 0;
                        _tasks.Add(just);
                        Evt("EVT_END_FOLD " + oldId + " -> " + conv);
                        changed = true;
                    }
                    else
                    {
                        MarkDone(conv, null);
                        TaskItem nt = FindTask(conv);
                        if (nt != null)
                        {
                            nt.EvtBound = true;
                            nt.EvtStartAt = 0;
                            nt.DoneSize = _sessSize.ContainsKey(conv) ? _sessSize[conv] : 0;
                        }
                        Evt("EVT_END_NEW " + conv);
                        changed = true;
                    }
                }
                _sessState[conv] = "done";
            }
            if (_pendingUntil > 0 && FindTask(PendingId) == null)
            {
                _pendingUntil = -1.0;
                _pendingSince = -1.0;
                changed = true;
            }
            return changed;
        }

        // 事件里先亮起的问号（id=conversation_id）如果 2 分钟内等到了真实会话目录，
        // 就把它改名成会话 id，仍算同一个标记，不重复计数。
        bool MergeEventTask(string sid, long size, DateTime mt)
        {
            TaskItem cand = null;
            for (int i = 0; i < _tasks.Count; i++)
            {
                TaskItem t = _tasks[i];
                if (!t.EvtBound || t.Done || t.EvtStartAt <= 0) continue;
                if (t.Cloud) continue;   // 云任务和本机会话目录无关，不能被别的轨迹合并
                if (t.Id == sid) continue;
                if (_now - t.EvtStartAt > 120.0) continue;
                // 会话目录必须是在这次发送之后才出现的，避免启动时把老会话抢过来
                if (t.EvtStartWall != DateTime.MinValue && mt < t.EvtStartWall.AddSeconds(-2)) continue;
                if (cand == null || t.EvtStartAt < cand.EvtStartAt) cand = t;
            }
            if (cand == null) return false;
            string oldId = cand.Id;
            _tasks.Remove(cand);
            _evtAlias[oldId] = sid;
            cand.Id = sid;
            cand.EvtStartAt = 0;
            cand.EvtStartWall = DateTime.MinValue;
            cand.BindSize = size;
            cand.BindMt = mt;
            _tasks.Add(cand);
            _sessState[sid] = "run";
            _sessSize[sid] = size;
            Evt("EVT_MERGE " + oldId + " -> " + sid);
            return true;
        }

        static bool IsDoubaoForeground()
        {
            try
            {
                IntPtr h = Native.GetForegroundWindow();
                if (h == IntPtr.Zero) return false;
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return false;
                Process p = Process.GetProcessById((int)pid);
                string n = p.ProcessName;
                if (n.Equals("DoubaoPet", StringComparison.OrdinalIgnoreCase)) return false;
                return n.StartsWith("Doubao", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        void RemoveDoneOnly()
        {
            bool removed = false;
            for (int i = _tasks.Count - 1; i >= 0; i--)
            {
                if (_tasks[i].Done) { _tasks.RemoveAt(i); removed = true; }
            }
            if (removed) SaveState();
        }

        static string Clean(string s)
        {
            if (s == null) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length > 14) s = s.Substring(0, 13) + "…";
            return s;
        }

        void ShowBubble(BubbleKind kind, string text, double seconds)
        {
            _now = (DateTime.Now - _start).TotalMilliseconds / 1000.0;
            _bubbleKind = kind;
            _bubbleText = text;
            _bubbleVisible = true;
            _bubbleShownAt = _now;
            _bubbleHideAt = _now + Math.Max(0.8, seconds);
            _cfg.LastText = text;
            RenderFrame();
        }

        Color CurrentColor()
        {
            return PetArt.StateColor(_state);
        }

        // ------------------------------------------------------------ 姿态
        class Pose
        {
            public double Angle;
            public double Dx;
            public double Dy;
            public double Sx = 1.0;
            public double Sy = 1.0;
            public bool Blink;
        }

        bool ComputeBlink(double now)
        {
            // 不做任何动作：永远睁眼，静止
            return false;
        }

        Pose ComputePose()
        {
            Pose p = new Pose();
            p.Blink = false;
            return p;
        }

        Matrix BuildPetMatrix(Pose p)
        {
            // 显式构造矩阵，避免 GDI+ 变换顺序歧义：
            // 以脚底 (CX,PIVOT_Y) 为支点 -> 缩放 -> 旋转 -> 平移
            double rad = p.Angle * Math.PI / 180.0;
            float cos = (float)Math.Cos(rad);
            float sin = (float)Math.Sin(rad);
            float sx = (float)p.Sx;
            float sy = (float)p.Sy;

            float a11 = cos * sx;
            float a12 = sin * sy;
            float a21 = -sin * sx;
            float a22 = cos * sy;
            float px = PetArt.CX;
            float py = PetArt.PIVOT_Y;
            float tx = px - (px * a11 + py * a21) + (float)p.Dx;
            float ty = py - (px * a12 + py * a22) + (float)p.Dy;
            return new Matrix(a11, a12, a21, a22, tx, ty);
        }

        static Matrix ScaleMatrix(Matrix m, float s)
        {
            float[] e = m.Elements;
            return new Matrix(e[0] * s, e[1] * s, e[2] * s, e[3] * s, e[4] * s, e[5] * s);
        }

        // ------------------------------------------------------------ 渲染
        void LoadSprites()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                _spriteRun = LoadResourceBitmap(asm, "pet_run.png");
                _spriteDone = LoadResourceBitmap(asm, "pet_done.png");
                if (_spriteDone == null) _spriteDone = _spriteRun;
                if (_spriteRun == null) return;

                float aspect = _spriteRun.Width / (float)_spriteRun.Height;
                float boxW = 280f, boxH = 196f;
                float h = boxH, w = h * aspect;
                if (w > boxW) { w = boxW; h = w / aspect; }
                _spriteRect = new RectangleF(PetArt.CX - w / 2f, PetArt.PIVOT_Y - h, w, h);
                _spriteDevScale = -1f;
                DetectEyes(_spriteRun);
            }
            catch
            {
                _spriteRun = null;
                _spriteDone = null;
            }
        }

        void PrepareSprites(float s)
        {
            if (_spriteRun == null) return;
            if (_spriteDevScale > 0f && Math.Abs(_spriteDevScale - s) < 0.001f) return;

            int w = (int)Math.Round(_spriteRect.Width * s);
            int h = (int)Math.Round(_spriteRect.Height * s);
            if (w < 8 || h < 8) return;

            if (_spriteRunDev != null) _spriteRunDev.Dispose();
            if (_spriteDoneDev != null) _spriteDoneDev.Dispose();
            _spriteRunDev = Downscale(_spriteRun, w, h);
            _spriteDoneDev = (_spriteDone == null || _spriteDone == _spriteRun)
                ? _spriteRunDev : Downscale(_spriteDone, w, h);
            _spriteDevScale = s;
        }

        static Bitmap Downscale(Bitmap src, int w, int h)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            b.SetResolution(96f, 96f);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            return b;
        }

        void DetectEyes(Bitmap b)
        {
            try
            {
                int y0 = (int)(b.Height * 0.28), y1 = (int)(b.Height * 0.46);
                int[] xa = new int[] { (int)(b.Width * 0.26), (int)(b.Width * 0.57) };
                int[] xb = new int[] { (int)(b.Width * 0.43), (int)(b.Width * 0.74) };

                for (int i = 0; i < 2; i++)
                {
                    int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1, cnt = 0;
                    for (int y = y0; y < y1; y++)
                    {
                        for (int x = xa[i]; x < xb[i]; x++)
                        {
                            Color p = b.GetPixel(x, y);
                            if (p.A < 60) continue;
                            if (p.R > 105 || p.G > 105 || p.B > 105) continue;
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                            cnt++;
                        }
                    }
                    if (cnt < 120 || maxX < 0) return;

                    float w = maxX - minX, h = maxY - minY;
                    if (w < b.Width * 0.04f || w > b.Width * 0.14f) return;
                    if (h < b.Height * 0.02f || h > b.Height * 0.10f) return;

                    _eyeC[i] = new PointF((minX + maxX) / 2f, (minY + maxY) / 2f);
                    _eyeRx[i] = w / 2f;
                    _eyeRy[i] = h / 2f;
                    _eyeSkin[i] = SampleSkin(b, _eyeC[i], Math.Max(_eyeRx[i], _eyeRy[i]));
                }
                _hasEyes = true;
            }
            catch
            {
                _hasEyes = false;
            }
        }

        static Color SampleSkin(Bitmap b, PointF c, float r)
        {
            long sr = 0, sg = 0, sb = 0;
            int n = 0;
            for (float a = 0; a < 6.2832f; a += 0.12f)
            {
                for (float rr = r * 1.9f; rr <= r * 3.2f; rr += r * 0.35f)
                {
                    int x = (int)(c.X + Math.Cos(a) * rr);
                    int y = (int)(c.Y + Math.Sin(a) * rr);
                    if (x < 0 || y < 0 || x >= b.Width || y >= b.Height) continue;
                    Color p = b.GetPixel(x, y);
                    if (p.A < 80) continue;
                    if (p.R < 150 && p.G < 140) continue;
                    sr += p.R; sg += p.G; sb += p.B; n++;
                }
            }
            if (n < 8) return Color.FromArgb(255, 247, 231, 196);
            return Color.FromArgb(255, (int)(sr / n), (int)(sg / n), (int)(sb / n));
        }

        bool UpdateAnim()
        {
            if (_spriteRun == null) return false;
            bool need = false;

            if (_now >= _nextBlinkAt)
            {
                _blinkOn = true;
                _blinkUntil = _now + 0.18;
                _nextBlinkAt = _now + 4.2 + _rng.NextDouble() * 2.8;
                need = true;
            }
            if (_blinkOn && _now >= _blinkUntil)
            {
                _blinkOn = false;
                need = true;
            }

            if (_now >= _nextBreathAt)
            {
                _breathStart = _now;
                _nextBreathAt = _now + 6.0;
            }
            double bt = _now - _breathStart;
            float dy = 0f;
            if (bt >= 0.0 && bt <= 3.0) dy = -2.0f * (float)Math.Sin(Math.PI * bt / 3.0);
            if (Math.Abs(dy - _breathDy) > 0.55f)
            {
                _breathDy = dy;
                need = true;
            }
            else if (dy == 0f && _breathDy != 0f)
            {
                _breathDy = 0f;
                need = true;
            }
            return need;
        }

        void DrawBlink(Graphics g)
        {
            if (!_hasEyes) return;
            float sx = _spriteRect.Width / _spriteRun.Width;
            float sy = _spriteRect.Height / _spriteRun.Height;
            for (int i = 0; i < 2; i++)
            {
                float cx = _spriteRect.X + _eyeC[i].X * sx;
                float cy = _spriteRect.Y + _breathDy + _eyeC[i].Y * sy;
                float rx = _eyeRx[i] * sx * 1.06f;
                float ry = _eyeRy[i] * sy * 1.06f;

                using (GraphicsPath patch = new GraphicsPath())
                {
                    patch.AddEllipse(cx - rx * 1.3f, cy - ry * 1.2f, rx * 2.6f, ry * 2.4f);
                    using (SolidBrush b = new SolidBrush(_eyeSkin[i])) g.FillPath(b, patch);
                }
                using (GraphicsPath lid = new GraphicsPath())
                {
                    lid.AddBezier(cx - rx * 1.15f, cy + ry * 0.25f,
                                  cx - rx * 0.50f, cy - ry * 1.00f,
                                  cx + rx * 0.50f, cy - ry * 1.00f,
                                  cx + rx * 1.15f, cy + ry * 0.25f);
                    using (Pen p = new Pen(_inkColor, Math.Max(1.4f, ry * 0.34f)))
                    {
                        p.LineJoin = LineJoin.Round;
                        g.DrawPath(p, lid);
                    }
                }
            }
        }

        static Bitmap LoadResourceBitmap(Assembly asm, string name)
        {
            using (Stream st = asm.GetManifestResourceStream(name))
            {
                if (st == null) return null;
                using (Image img = Image.FromStream(st))
                {
                    Bitmap b = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                    b.SetResolution(96f, 96f);
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.Clear(Color.Transparent);
                        g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
                    }
                    return b;
                }
            }
        }

        Bitmap SpriteForState()
        {
            if (_spriteRun == null) return null;
            return _state == PetState.Done ? _spriteDone : _spriteRun;
        }

        void EnsurePetBitmap()
        {
            if (_spriteRun != null)
            {
                if (_petBmp != null) { _petBmp.Dispose(); _petBmp = null; }
                return;
            }

            Color color = CurrentColor();
            double eff = _dpi * _userScale;
            int ss = eff >= 2.2 ? 3 : (eff >= 1.5 ? 2 : 1);

            if (_petBmp != null && _petState == _state && _petSS == ss && _petColor.ToArgb() == color.ToArgb())
            {
                return;
            }

            Bitmap open = RenderPetBitmap(color, false, ss);

            if (_petBmp != null) _petBmp.Dispose();
            if (_petBmpClosed != null) { _petBmpClosed.Dispose(); _petBmpClosed = null; }
            _petBmp = open;
            _petColor = color;
            _petState = _state;
            _petSS = ss;
        }

        Bitmap RenderPetBitmap(Color color, bool blink, int ss)
        {
            Bitmap bmp = new Bitmap(PetArt.LW * ss, PetArt.BOX_H * ss, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.ScaleTransform(ss, ss);
                g.TranslateTransform(0, -PetArt.BOX_Y);
                PetArt.DrawPet(g, _state, color, blink, _now);
            }
            return bmp;
        }

        void EnsureBubbleBitmap()
        {
            if (_bubbleBmp != null && _bubbleKind == BubbleKind.None) return;

            string key = ((int)_bubbleKind) + "|" + _bubbleText;
            if (_bubbleBmp != null && _bubbleKey == key) return;

            if (_bubbleBmp != null)
            {
                _bubbleBmp.Dispose();
                _bubbleBmp = null;
            }
            if (_bubbleKind == BubbleKind.None) return;

            const float ss = 2.5f;
            float textW;
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics mg = Graphics.FromImage(tmp))
            {
                StringFormat sf = StringFormat.GenericTypographic;
                SizeF sz = mg.MeasureString(_bubbleText, _fontBubble, new PointF(0, 0), sf);
                textW = (float)Math.Ceiling(sz.Width) + 10f;
            }

            float icon = _bubbleKind == BubbleKind.None ? 0f : 24f;
            float gap = icon > 0 ? 9f : 0f;
            float padL = 18f;
            float padR = 16f;
            float bw = padL + icon + gap + textW + padR;
            if (bw < 96f) bw = 96f;
            if (bw > PetArt.LW - 10) bw = PetArt.LW - 10;

            float bodyH = 50f;
            float tail = 11f;
            float bh = bodyH + tail;

            int pw = (int)Math.Ceiling(bw * ss);
            int ph = (int)Math.Ceiling(bh * ss);

            Bitmap bmp = new Bitmap(pw, ph, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(ss, ss);

                float tcx = bw / 2f;
                GraphicsPath bodyPath = RoundRect(0.6f, 0.6f, bw - 1.2f, bodyH - 1.2f, 14f);
                GraphicsPath tailPath = new GraphicsPath();
                tailPath.AddPolygon(new PointF[] {
                    new PointF(tcx - 10.5f, bodyH - 7f),
                    new PointF(tcx + 10.5f, bodyH - 7f),
                    new PointF(tcx, bodyH + tail)
                });

                // 投影
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(26, 0, 0, 0)))
                {
                    GraphicsPath sp = RoundRect(1.4f, 3.2f, bw - 2.8f, bodyH - 1.2f, 14f);
                    g.FillPath(sh, sp);
                    sp.Dispose();
                }

                // 白色气泡
                using (SolidBrush w = new SolidBrush(Color.White))
                {
                    g.FillPath(w, bodyPath);
                    g.FillPath(w, tailPath);
                }

                // 描边（先描主体，再补尾巴两侧，避免接缝）
                using (Pen pen = new Pen(Color.FromArgb(225, 228, 234), 1.2f))
                {
                    g.DrawPath(pen, bodyPath);
                    g.DrawLine(pen, tcx - 10.5f, bodyH - 7f, tcx, bodyH + tail);
                    g.DrawLine(pen, tcx + 10.5f, bodyH - 7f, tcx, bodyH + tail);
                }

                // 图标
                float iconCx = padL + 11f;
                float iconCy = bodyH / 2f;
                if (_bubbleKind == BubbleKind.Check || _bubbleKind == BubbleKind.Cross)
                {
                    Color fill = _bubbleKind == BubbleKind.Check ? Color.FromArgb(52, 199, 89) : Color.FromArgb(255, 69, 58);
                    using (SolidBrush br = new SolidBrush(fill))
                    {
                        g.FillEllipse(br, iconCx - 11f, iconCy - 11f, 22f, 22f);
                    }
                    using (Pen pen = new Pen(Color.White, 4.2f))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        if (_bubbleKind == BubbleKind.Check)
                        {
                            g.DrawLines(pen, new PointF[] {
                                new PointF(iconCx - 5.4f, iconCy - 0.2f),
                                new PointF(iconCx - 1.6f, iconCy + 3.6f),
                                new PointF(iconCx + 5.6f, iconCy - 3.8f)
                            });
                        }
                        else
                        {
                            g.DrawLine(pen, iconCx - 4.4f, iconCy - 4.4f, iconCx + 4.4f, iconCy + 4.4f);
                            g.DrawLine(pen, iconCx + 4.4f, iconCy - 4.4f, iconCx - 4.4f, iconCy + 4.4f);
                        }
                    }
                }
                else if (_bubbleKind == BubbleKind.Info)
                {
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(10, 132, 255)))
                    {
                        g.FillEllipse(br, iconCx - 11f, iconCy - 11f, 22f, 22f);
                    }
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush br = new SolidBrush(Color.White))
                    {
                        g.DrawString("i", _fontIcon, br, new RectangleF(iconCx - 11f, iconCy - 11f, 22f, 22f), sf);
                    }
                    sf.Dispose();
                }

                // 文字
                float textX = padL + icon + gap;
                StringFormat tf = new StringFormat();
                tf.Alignment = StringAlignment.Near;
                tf.LineAlignment = StringAlignment.Center;
                tf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(20, 22, 26)))
                {
                    g.DrawString(_bubbleText, _fontBubble, br,
                        new RectangleF(textX, 0f, bw - textX - 4f, bodyH), tf);
                }
                tf.Dispose();

                bodyPath.Dispose();
                tailPath.Dispose();
            }

            _bubbleBmp = bmp;
            _bubbleW = (int)Math.Round(bw);
            _bubbleH = (int)Math.Round(bh);
            _bubbleKey = key;
        }

        static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            if (r > w / 2f) r = w / 2f;
            if (r > h / 2f) r = h / 2f;
            p.AddArc(x, y, r * 2, r * 2, 180, 90);
            p.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
            p.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
            p.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
            p.CloseFigure();
            return p;
        }

        void RenderFrame()
        {
            if (!IsHandleCreated) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            if (_bmp == null || _bmp.Width != w || _bmp.Height != h)
            {
                if (_bmp != null) _bmp.Dispose();
                _bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            }

            float s = w / (float)PetArt.LW;
            PrepareSprites(s);
            Pose pose = ComputePose();

            EnsurePetBitmap();
            EnsureBubbleBitmap();

            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                Matrix view = new Matrix(s, 0f, 0f, s, 0f, 0f);
                g.Transform = view;

                DrawShadow(g, pose);

                Matrix old = _petMatrix;
                _petMatrix = BuildPetMatrix(pose);
                if (old != null) old.Dispose();

                Bitmap sprite = SpriteForState();
                if (sprite != null)
                {
                    RectangleF sr = _spriteRect;
                    sr.Y += _breathDy;
                    if (_spriteDevScale > 0f)
                    {
                        g.Transform = new Matrix();
                        Bitmap dev = (sprite == _spriteDone) ? _spriteDoneDev : _spriteRunDev;
                        if (dev != null)
                            g.DrawImage(dev, sr.X * s, sr.Y * s, dev.Width, dev.Height);
                        else
                            g.DrawImage(sprite, sr.X * s, sr.Y * s, sr.Width * s, sr.Height * s);
                        g.Transform = view;
                    }
                    else
                    {
                        g.Transform = view;
                        g.DrawImage(sprite, sr);
                    }
                    if (_blinkOn) DrawBlink(g);
                }
                else
                {
                    Matrix petWorld = ScaleMatrix(_petMatrix, s);
                    g.Transform = petWorld;
                    Bitmap petShot = (pose.Blink && _state == PetState.Running && _petBmpClosed != null) ? _petBmpClosed : _petBmp;
                    g.DrawImage(petShot,
                        new RectangleF(0f, PetArt.BOX_Y, PetArt.LW, PetArt.BOX_H),
                        new RectangleF(0f, 0f, petShot.Width, petShot.Height),
                        GraphicsUnit.Pixel);
                    petWorld.Dispose();
                }

                g.Transform = view;
                DrawTaskMarks(g);
                DrawBubble(g, s);

                view.Dispose();
            }

            PushLayered();
        }

        void DrawShadow(Graphics g, Pose p)
        {
            double lift = Math.Max(0.0, -p.Dy);
            double k = 1.0 - 0.28 * Math.Min(1.0, lift / 45.0);
            int alpha = (int)Math.Round(58.0 * (1.0 - 0.4 * Math.Min(1.0, lift / 45.0)));
            float cxs = (float)(PetArt.CX + p.Dx * 0.45f);
            RectangleF r = new RectangleF(cxs - 80f * (float)k, 340f, 160f * (float)k, 22f * (float)k);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(r);
                using (PathGradientBrush br = new PathGradientBrush(path))
                {
                    br.CenterColor = Color.FromArgb(alpha, 18, 22, 28);
                    br.SurroundColors = new Color[] { Color.FromArgb(0, 18, 22, 28) };
                    br.CenterPoint = new PointF(r.X + r.Width / 2f, r.Y + r.Height * 0.55f);
                    g.FillPath(br, path);
                }
            }
        }

        // 头顶标记：每个对话一个；运行中=白色问号，已完成未查看=绿色对勾
        class MarkHit
        {
            public string Id;
            public bool Done;
            public RectangleF Rect;
        }

        readonly List<MarkHit> _markHits = new List<MarkHit>();
        Font _fontMark;
        Font _fontMarkSmall;

        void DrawTaskMarks(Graphics g)
        {
            _markHits.Clear();
            int n = _tasks.Count;
            if (n == 0) return;

            int shown = n <= 5 ? n : 4;
            float gap = 42f;
            float cx0 = PetArt.CX - (shown * gap) / 2f + gap / 2f;
            float cy = 128f;
            float r = 17.5f;

            for (int i = 0; i < shown; i++)
            {
                TaskItem t = _tasks[i];
                float scale = 1f;

                float cx = cx0 + i * gap;
                float rr = r * scale;

                // 阴影
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(30, 20, 24, 30)))
                {
                    g.FillEllipse(sh, cx - rr + 1f, cy - rr + 2.4f, rr * 2f, rr * 2f);
                }

                if (t.Done)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(52, 199, 89)))
                    {
                        g.FillEllipse(b, cx - rr, cy - rr, rr * 2f, rr * 2f);
                    }
                    using (Pen p = new Pen(Color.FromArgb(70, 255, 255, 255), 1.2f))
                    {
                        g.DrawEllipse(p, cx - rr, cy - rr, rr * 2f, rr * 2f);
                    }
                    using (Pen p = new Pen(Color.White, 4.2f))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        g.DrawLines(p, new PointF[] {
                            new PointF(cx - 7.6f, cy + 0.6f),
                            new PointF(cx - 2.2f, cy + 6.3f),
                            new PointF(cx + 8.1f, cy - 7.1f)
                        });
                    }
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(b, cx - rr, cy - rr, rr * 2f, rr * 2f);
                    }
                    using (Pen p = new Pen(Color.FromArgb(228, 231, 236), 1.2f))
                    {
                        g.DrawEllipse(p, cx - rr, cy - rr, rr * 2f, rr * 2f);
                    }
                    if (_fontMark == null) _fontMark = MakeFont("Microsoft YaHei UI", 26.5f, FontStyle.Bold);
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(38, 42, 50)))
                    {
                        g.DrawString("?", _fontMark, b, new RectangleF(cx - rr, cy - rr - 1f, rr * 2f, rr * 2f), sf);
                    }
                    sf.Dispose();
                }

                MarkHit h = new MarkHit();
                h.Id = t.Id;
                h.Done = t.Done;
                h.Rect = new RectangleF(cx - rr - 2f, cy - rr - 2f, rr * 2f + 4f, rr * 2f + 4f);
                _markHits.Add(h);
            }

            if (n > 5)
            {
                float cx = cx0 + shown * gap + 1f;
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(30, 20, 24, 30)))
                {
                    g.FillEllipse(sh, cx - r + 1f, cy - r + 2.4f, r * 2f, r * 2f);
                }
                using (SolidBrush b = new SolidBrush(Color.White))
                {
                    g.FillEllipse(b, cx - r, cy - r, r * 2f, r * 2f);
                }
                using (Pen p = new Pen(Color.FromArgb(228, 231, 236), 1.2f))
                {
                    g.DrawEllipse(p, cx - r, cy - r, r * 2f, r * 2f);
                }
                if (_fontMark == null) _fontMark = MakeFont("Microsoft YaHei UI", 16f, FontStyle.Bold);
                if (_fontMarkSmall == null) _fontMarkSmall = MakeFont("Microsoft YaHei UI", 16f, FontStyle.Bold);
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(38, 42, 50)))
                {
                    g.DrawString("+" + (n - shown), _fontMarkSmall, b,
                        new RectangleF(cx - r, cy - r - 1f, r * 2f, r * 2f), sf);
                }
                sf.Dispose();
            }
        }

        void DrawBubble(Graphics g, float s)
        {
            if (!_bubbleVisible || _bubbleBmp == null) return;

            double bt = _now - _bubbleShownAt;
            double alpha = 1.0;
            if (bt < 0.12) alpha = bt / 0.12;
            double left = _bubbleHideAt - _now;
            if (left < 0.34) alpha = Math.Min(alpha, left / 0.34);
            if (alpha <= 0) return;
            if (alpha > 1) alpha = 1;

            PointF[] hp = new PointF[] { new PointF(PetArt.CX, PetArt.HEAD_Y) };
            _petMatrix.TransformPoints(hp);
            PointF head = hp[0];

            float tipY = head.Y - 7f;
            // 头顶有标记时，气泡整体抬高，避免压住问号/对勾
            if (_tasks.Count > 0) tipY = Math.Min(tipY, 113f);
            float bw = _bubbleW;
            float bh = _bubbleH;
            float cx = head.X;
            float x = cx - bw / 2f;
            float maxX = PetArt.LW - 6f - bw;
            if (maxX < 6f) maxX = 6f;
            if (x < 6f) x = 6f;
            if (x > maxX) x = maxX;
            cx = x + bw / 2f;
            float y = tipY - bh;

            double pop = bt < 0.30 ? EaseOutBack(Math.Min(1.0, bt / 0.30)) : 1.0;
            double k = 0.78 + 0.22 * pop;

            // 以气泡尾巴尖端为支点做弹出缩放
            float kk = (float)k;
            Matrix bm = new Matrix(kk, 0f, 0f, kk, cx * (1f - kk), tipY * (1f - kk));
            g.Transform = ScaleMatrix(bm, s);
            bm.Dispose();

            ColorMatrix cm = new ColorMatrix();
            cm.Matrix33 = (float)alpha;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                PointF[] dp = new PointF[] {
                    new PointF(x, y),
                    new PointF(x + bw, y),
                    new PointF(x, y + bh)
                };
                g.DrawImage(_bubbleBmp, dp,
                    new RectangleF(0f, 0f, _bubbleBmp.Width, _bubbleBmp.Height),
                    GraphicsUnit.Pixel, ia);
            }
        }

        static double EaseOutBack(double u)
        {
            double c1 = 1.70158;
            double c3 = c1 + 1.0;
            double p = u - 1.0;
            return 1.0 + c3 * p * p * p + c1 * p * p;
        }

        // 调试用：把当前帧存成 PNG（GET /snapshot）
        void SaveSnapshot()
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                Invoke(new Action(SaveSnapshot));
                return;
            }
            RenderFrame();
            if (_bmp == null) return;
            string path = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "snapshot.png");
            using (Bitmap copy = new Bitmap(_bmp.Width, _bmp.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(copy))
                {
                    g.Clear(Color.Transparent);
                    g.DrawImageUnscaled(_bmp, 0, 0);
                }
                copy.Save(path, ImageFormat.Png);
            }
        }

        // ------------------------------------------------------------ 交互
        bool HitTestPet(Point client)
        {
            float s = ClientSize.Width / (float)PetArt.LW;
            if (s <= 0) return false;
            PointF lp = new PointF(client.X / s, client.Y / s);

            if (_spriteRun != null)
            {
                Bitmap sp = SpriteForState();
                RectangleF r = _spriteRect;
                r.Y += _breathDy;
                RectangleF pad = new RectangleF(r.X - 8f, r.Y - 8f, r.Width + 16f, r.Height + 16f);
                if (!pad.Contains(lp)) return false;
                int px = (int)((lp.X - r.X) / r.Width * sp.Width);
                int py = (int)((lp.Y - r.Y) / r.Height * sp.Height);
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = px + dx;
                        int y = py + dy;
                        if (x >= 0 && y >= 0 && x < sp.Width && y < sp.Height && sp.GetPixel(x, y).A > 40) return true;
                    }
                }
                return false;
            }

            Matrix inv = _petMatrix.Clone();
            try
            {
                inv.Invert();
            }
            catch
            {
                return false;
            }
            PointF[] pts = new PointF[] { lp };
            inv.TransformPoints(pts);
            inv.Dispose();

            using (Pen tolerance = new Pen(Color.Black, 10f))
            {
                return PetArt.HitPath.IsVisible(pts[0]) || PetArt.HitPath.IsOutlineVisible(pts[0], tolerance);
            }
        }

        // 命中某个头顶标记；只有已完成的对勾可点（点=我已看过，标记消失）
        bool HitTestMark(Point client, out string id)
        {
            id = null;
            if (_tasks.Count == 0) return false;
            float s = ClientSize.Width / (float)PetArt.LW;
            if (s <= 0) return false;
            float lx = client.X / s;
            float ly = client.Y / s;
            for (int i = 0; i < _markHits.Count; i++)
            {
                if (_markHits[i].Done && _markHits[i].Rect.Contains(lx, ly))
                {
                    id = _markHits[i].Id;
                    return true;
                }
            }
            return false;
        }

        protected override void WndProc(ref Message m)
        {
            // 拔掉显示器 / 改分辨率后，把桌宠拉回可见区域，别让它留在屏幕外
            if (m.Msg == 0x007E)
            {
                int nx = Left;
                int ny = Top;
                ClampPosition(ref nx, ref ny, Width, Height);
                if (nx != Left || ny != Top)
                {
                    SetBounds(nx, ny, Width, Height);
                    _cfg.X = nx;
                    _cfg.Y = ny;
                    _cfg.Save();
                }
                // 改分辨率往往伴随 DWM 重排，顺手把置顶重新插一次
                RaiseTopmost();
            }
            if (m.Msg == Native.WM_NCHITTEST)
            {
                if (_dragging)
                {
                    m.Result = (IntPtr)Native.HTCLIENT;
                    return;
                }
                try
                {
                    int lp = m.LParam.ToInt32();
                    int sx = (short)(lp & 0xFFFF);
                    int sy = (short)((lp >> 16) & 0xFFFF);
                    Point cp = PointToClient(new Point(sx, sy));
                    string mid;
                    if (!HitTestPet(cp) && !HitTestMark(cp, out mid))
                    {
                        m.Result = (IntPtr)Native.HTTRANSPARENT;
                        return;
                    }
                }
                catch
                {
                }
                m.Result = (IntPtr)Native.HTCLIENT;
                return;
            }
            base.WndProc(ref m);
        }

        string _pendingAck;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                string mid;
                if (HitTestMark(new Point(e.X, e.Y), out mid))
                {
                    _pendingAck = mid;
                    _dragOffset = new Point(e.X, e.Y);
                    Capture = true;
                    return;
                }
                _dragCandidate = true;
                _dragging = false;
                _dragOffset = new Point(e.X, e.Y);
                Capture = true;
            }
            else if (e.Button == MouseButtons.Right)
            {
                RefreshMenu();
                _menu.Show(Cursor.Position);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!string.IsNullOrEmpty(_pendingAck) && e.Button == MouseButtons.Left)
            {
                if (Math.Abs(e.X - _dragOffset.X) + Math.Abs(e.Y - _dragOffset.Y) > 4) _pendingAck = null;
            }
            if (_dragCandidate && e.Button == MouseButtons.Left)
            {
                if (!_dragging)
                {
                    if (Math.Abs(e.X - _dragOffset.X) + Math.Abs(e.Y - _dragOffset.Y) > 3) _dragging = true;
                }
                if (_dragging)
                {
                    Point sp = Cursor.Position;
                    int nx = sp.X - _dragOffset.X;
                    int ny = sp.Y - _dragOffset.Y;
                    SetBounds(nx, ny, Width, Height);
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Capture = false;
            if (e.Button == MouseButtons.Left)
            {
                if (!string.IsNullOrEmpty(_pendingAck) && !_dragging)
                {
                    _now = (DateTime.Now - _start).TotalMilliseconds / 1000.0;
                    AckTask(_pendingAck);
                    RefreshBodyState();
                    RenderFrame();
                }
                _pendingAck = null;

                if (_dragging)
                {
                    _cfg.X = Left;
                    _cfg.Y = Top;
                    _cfg.Save();
                    // 拖完顺手插回置顶队首：有些程序会在拖拽期间把自己插到最上面
                    RaiseTopmost();
                }
                _dragCandidate = false;
                _dragging = false;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_suppressResize) return;
            if (IsHandleCreated) RenderFrame();
        }

        IntPtr KeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && !_dragging)
                {
                    int msg = (int)wParam;
                    if (msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN)
                    {
                        Native.KBDLLHOOKSTRUCT ks = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                        int vk = (int)ks.vkCode;

                        if (IsDoubaoForeground())
                        {
                            if (vk == Native.VK_RETURN)
                            {
                                bool shift = (Native.GetAsyncKeyState(Native.VK_SHIFT) & 0x8000) != 0;
                                if (!shift && _now - _lastTypeAt < 30.0)
                                {
                                    OnSendDetected(false);
                                    _lastTypeAt = -999.0;
                                }
                            }
                            else if (IsTypingKey(vk))
                            {
                                _lastTypeAt = _now;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return Native.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        static bool IsTypingKey(int vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return true;
            if (vk >= 0x30 && vk <= 0x39) return true;
            if (vk >= 0x60 && vk <= 0x6F) return true;
            if (vk == 0x20) return true;
            if (vk >= 0xBA && vk <= 0xC0) return true;
            if (vk >= 0xDB && vk <= 0xDE) return true;
            if (vk == 0xE5) return true;
            return false;
        }

        // 用户刚按下回车的瞬间：豆包可能还要十几秒才落盘，先把问号亮出来。
        // 这个问号只代表「可能发出去了」；等真实会话出现时会被它认领，认领不成就超时撤回。
        void OnSendDetected(bool fromEvent)
        {
            try
            {
                if (_pendingUntil > 0)
                {
                    // 已经在等落地了：只续时间；如果这次是事件日志确认的，升级为可信占位
                    TaskItem pe = FindTask(PendingId);
                    if (pe != null && fromEvent) pe.FromEvent = true;
                    _pendingUntil = _now + (fromEvent || (pe != null && pe.FromEvent) ? 1800.0 : 300.0);
                    Evt("SEND extend evt=" + fromEvent);
                    return;
                }

                TaskItem p = FindTask(PendingId);
                if (p == null)
                {
                    p = new TaskItem();
                    p.Id = PendingId;
                    p.CreateAt = _now;
                    p.PopAt = _now;
                    _tasks.Add(p);
                }
                p.Done = false;
                p.FromEvent = fromEvent;
                _pendingSince = _now;
                _pendingUntil = _now + (fromEvent ? 1800.0 : 300.0);
                Evt("SEND pending evt=" + fromEvent + " all=" + _tasks.Count);

                RefreshBodyState();
                RenderFrame();
            }
            catch
            {
            }
        }

        IntPtr MouseHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && Visible && (int)wParam == Native.WM_MOUSEWHEEL && !_dragging)
                {
                    Native.MSLLHOOKSTRUCT hs = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    Point sp = new Point(hs.pt.X, hs.pt.Y);
                    if (Bounds.Contains(sp))
                    {
                        Point cp = PointToClient(sp);
                        if (HitTestPet(cp))
                        {
                            int delta = (short)((hs.mouseData >> 16) & 0xFFFF);
                            if (delta == 0) return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                            // 直接滚轮 = 10% 一档；按住 Ctrl = 5% 微调
                            double step = ((Control.ModifierKeys & Keys.Control) == Keys.Control) ? 1.05 : 1.10;
                            ScaleBy(delta > 0 ? step : 1.0 / step);
                            return (IntPtr)1;
                        }
                    }
                }
            }
            catch
            {
            }
            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        void SaveSoon()
        {
            // 滚轮每格都会调 ScaleBy：300ms 内只真正写一次磁盘
            _saveAt = _now + 0.3;
        }

        void ScaleBy(double factor)
        {
            double oldScale = ClientSize.Width / (double)PetArt.LW;
            double target = _userScale * factor;
            if (target < 0.50) target = 0.50;
            if (target > 1.90) target = 1.90;
            if (Math.Abs(target - _userScale) < 0.004) return;

            double newScale = target * _dpi;
            int newW = (int)Math.Round(PetArt.LW * newScale);
            int newH = (int)Math.Round(PetArt.LH * newScale);

            double ax = Left + PetArt.CX * oldScale;
            double ay = Top + PetArt.PIVOT_Y * oldScale;
            int nx = (int)Math.Round(ax - PetArt.CX * newScale);
            int ny = (int)Math.Round(ay - PetArt.PIVOT_Y * newScale);

            ClampPosition(ref nx, ref ny, newW, newH);

            _userScale = target;
            _suppressResize = true;
            SetBounds(nx, ny, newW, newH);
            _suppressResize = false;

            _cfg.Scale = _userScale;
            _cfg.X = Left;
            _cfg.Y = Top;
            SaveSoon();

            RenderFrame();
        }

        void ClampPosition(ref int x, ref int y, int w, int h)
        {
            Rectangle wa = Screen.FromPoint(new Point(x + w / 2, y + h / 2)).WorkingArea;
            if (x + w > wa.Right) x = wa.Right - w;
            if (y + h > wa.Bottom) y = wa.Bottom - h;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            if (x < wa.Left - w / 3) x = wa.Left;
            if (y < wa.Top - h / 3) y = wa.Top;
        }

        void ApplyTopMost(bool on, bool save)
        {
            _cfg.TopMost = on;
            try
            {
                Native.SetWindowPos(Handle, (IntPtr)(on ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST),
                    0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            catch
            {
            }
            _lastRaise = DateTime.MinValue;
            if (_miTopMost != null) _miTopMost.Checked = on;
            if (save) _cfg.Save();
        }

        // 只把窗口重新插到置顶队列的最前面，不动位置、不抢焦点
        void RaiseTopmost()
        {
            try
            {
                Native.SetWindowPos(Handle, (IntPtr)Native.HWND_TOPMOST,
                    0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            catch
            {
            }
        }

        // 样式位说自己是置顶，不代表真的坐在置顶那一层。
        // 从最小化恢复窗口、任务栏重排这类操作之后，Windows 会把我们挪到普通层，
        // 但 WS_EX_TOPMOST 还留着 —— 这时候任何普通窗口都能盖住桌宠。
        // 判断方法：往上看，只要桌宠上面出现了「可见的普通窗口」，就说明它已经掉出置顶层。
        bool OutOfTopmostBand(out string who)
        {
            who = "";
            IntPtr h = Native.GetWindow(Handle, Native.GW_HWNDPREV);
            int guard = 0;
            while (h != IntPtr.Zero && guard < 12)
            {
                guard++;
                if (Native.IsWindowVisible(h))
                {
                    Native.RECT rc;
                    bool hasArea = Native.GetWindowRect(h, out rc) && rc.Right > rc.Left && rc.Bottom > rc.Top;
                    if (hasArea)
                    {
                        int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                        if ((ex & Native.WS_EX_TOPMOST) == 0)
                        {
                            StringBuilder sb = new StringBuilder(96);
                            Native.GetClassName(h, sb, 96);
                            who = sb.ToString() + " " + (rc.Right - rc.Left) + "x" + (rc.Bottom - rc.Top);
                            return true;
                        }
                    }
                }
                h = Native.GetWindow(h, Native.GW_HWNDPREV);
            }
            return false;
        }

        // 头顶是否被别的置顶窗口大面积压住。
        // 开始菜单、任务栏、全屏应用这类是用户主动叫出来的，不跟它们抢，
        // 否则桌宠会飘在开始菜单/全屏视频上面，反而更讨厌。
        bool ShouldRaise()
        {
            Rectangle pet;
            try { pet = Bounds; }
            catch { return false; }
            if (pet.Width <= 0 || pet.Height <= 0) return false;

            List<Rectangle> above = new List<Rectangle>();
            IntPtr h = Native.GetWindow(Handle, Native.GW_HWNDPREV);
            int guard = 0;
            while (h != IntPtr.Zero && guard < 16)
            {
                guard++;
                if (Native.IsWindowVisible(h))
                {
                    int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                    // 置顶窗口都是连在一起的；遇到第一个非置顶窗口，后面就不可能盖住我们了
                    if ((ex & Native.WS_EX_TOPMOST) == 0) break;
                    Native.RECT rc;
                    if (Native.GetWindowRect(h, out rc))
                    {
                        Rectangle r = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
                        if (r.Width > 0 && r.Height > 0 && r.IntersectsWith(pet))
                        {
                            if (IsShellWindow(h)) return false;
                            Rectangle mon = Screen.FromRectangle(r).Bounds;
                            // 铺满整个显示器的窗口 = 全屏应用/视频，不抢
                            if (r.Width >= mon.Width * 0.95 && r.Height >= mon.Height * 0.95) return false;
                            above.Add(r);
                        }
                    }
                }
                h = Native.GetWindow(h, Native.GW_HWNDPREV);
            }
            if (above.Count == 0) return false;

            const int cols = 7;
            const int rows = 9;
            int hit = 0;
            for (int i = 0; i < cols; i++)
            {
                int px = pet.Left + (int)((i + 0.5) * pet.Width / cols);
                for (int j = 0; j < rows; j++)
                {
                    int py = pet.Top + (int)((j + 0.5) * pet.Height / rows);
                    for (int k = 0; k < above.Count; k++)
                    {
                        if (above[k].Contains(px, py)) { hit++; break; }
                    }
                }
            }
            return (double)hit / (cols * rows) >= 0.5;
        }

        static bool IsShellWindow(IntPtr h)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                Native.GetClassName(h, sb, 256);
                string c = sb.ToString();
                return c == "Windows.UI.Core.CoreWindow"
                    || c == "XamlExplorerHostIslandWindow"
                    || c == "MultitaskingViewFrame"
                    || c == "TaskSwitcherWnd"
                    || c == "Shell_TrayWnd"
                    || c == "Shell_SecondaryTrayWnd"
                    || c == "Progman"
                    || c == "WorkerW";
            }
            catch
            {
                return false;
            }
        }

        // 真正的全屏应用/全屏视频：铺满整个显示器且没有标题栏。
        // 这种用户是主动切进去看的，不去抢；普通最大化窗口有标题栏，照抢。
        static bool IsFullScreenWindow(IntPtr h)
        {
            try
            {
                Native.RECT rc;
                if (!Native.GetWindowRect(h, out rc)) return false;
                Rectangle r = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
                Rectangle mon = Screen.FromHandle(h).Bounds;
                if (r.Width < mon.Width * 0.95 || r.Height < mon.Height * 0.95) return false;
                int style = Native.GetWindowLong(h, Native.GWL_STYLE);
                return (style & 0x00C00000) == 0;
            }
            catch
            {
                return false;
            }
        }

        void InstallForegroundWatch()
        {
            try
            {
                if (_fgHook != IntPtr.Zero) return;
                _fgProc = new Native.WinEventDelegate(OnForegroundChanged);
                _fgHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero, _fgProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
            }
            catch
            {
                _fgHook = IntPtr.Zero;
            }
        }

        // 用户点任务栏把窗口叫到前面时，Windows 会顺手把我们的置顶窗口排到它后面
        // （WS_EX_TOPMOST 位还留着），光靠 2 秒轮询会有一段可见的遮挡，这里当场补回去。
        void OnForegroundChanged(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            try
            {
                if (_cfg == null || !_cfg.TopMost) return;
                if (!IsHandleCreated || !Visible) return;
                if (hwnd != IntPtr.Zero)
                {
                    if (IsShellWindow(hwnd)) return;
                    if (IsFullScreenWindow(hwnd)) return;
                }

                int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
                bool bitLost = (ex & Native.WS_EX_TOPMOST) == 0;
                string who;
                bool bandLost = OutOfTopmostBand(out who);
                if (!bitLost && !bandLost) return;

                RaiseTopmost();
                if ((DateTime.Now - _lastSelfFix).TotalSeconds > 5)
                {
                    _lastSelfFix = DateTime.Now;
                    Evt("TOPMOST_FG " + (bitLost ? "bit" : who));
                }
            }
            catch
            {
            }
        }

        void TopWatchTick(object sender, EventArgs e)
        {
            try
            {
                if (_cfg == null || !_cfg.TopMost) return;
                if (!IsHandleCreated || !Visible) return;

                int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
                if ((ex & Native.WS_EX_TOPMOST) == 0)
                {
                    RaiseTopmost();
                    if ((DateTime.Now - _lastSelfFix).TotalSeconds > 5)
                    {
                        _lastSelfFix = DateTime.Now;
                        Evt("TOPMOST_FIX");
                    }
                    return;
                }

                // 样式位还在、但其实已经被排到普通窗口后面（从任务栏恢复窗口后最常见）
                string who;
                if (OutOfTopmostBand(out who))
                {
                    IntPtr fg = Native.GetForegroundWindow();
                    if (fg != IntPtr.Zero && IsFullScreenWindow(fg)) return;
                    RaiseTopmost();
                    if ((DateTime.Now - _lastSelfFix).TotalSeconds > 5)
                    {
                        _lastSelfFix = DateTime.Now;
                        Evt("TOPMOST_BAND " + who);
                    }
                    return;
                }

                if ((DateTime.Now - _lastRaise).TotalSeconds < 20) return;
                if (ShouldRaise())
                {
                    RaiseTopmost();
                    _lastRaise = DateTime.Now;
                    Evt("TOPMOST_RAISE");
                }
            }
            catch
            {
            }
        }

        // ------------------------------------------------------------ 菜单
        static ToolStripMenuItem Item(string text, EventHandler onClick)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            it.Click += onClick;
            return it;
        }

        void BuildMenu()
        {
            _menu = new ContextMenuStrip();
            _menu.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = true;
            _menu.BackColor = Color.White;
            _menu.Padding = new Padding(0, 4, 0, 4);

            _miToggle = new ToolStripMenuItem("隐藏桌宠");
            _miToggle.Click += delegate { TogglePet(); };
            _menu.Items.Add(_miToggle);

            ToolStripMenuItem size = new ToolStripMenuItem("调整大小");
            size.DropDownItems.Add(Item("放大 (+10%)", delegate { ScaleBy(1.10); }));
            size.DropDownItems.Add(Item("缩小 (-10%)", delegate { ScaleBy(1.0 / 1.10); }));
            size.DropDownItems.Add(Item("恢复默认大小 (100%)", delegate { ScaleBy(1.0 / _userScale); }));
            ToolStripMenuItem hint = new ToolStripMenuItem("按住 Ctrl 滚轮可微调");
            hint.Enabled = false;
            size.DropDownItems.Add(hint);
            size.DropDownItems.Add(new ToolStripSeparator());
            size.DropDownItems.Add(Item("小 (70%)", delegate { SetScalePreset(0.70); }));
            size.DropDownItems.Add(Item("标准 (100%)", delegate { SetScalePreset(1.00); }));
            size.DropDownItems.Add(Item("大 (130%)", delegate { SetScalePreset(1.30); }));
            size.DropDownItems.Add(Item("恢复默认", delegate { SetScalePreset(0.86); }));
            _menu.Items.Add(size);

            _miTopMost = new ToolStripMenuItem("始终置顶");
            _miTopMost.Checked = _cfg.TopMost;
            _miTopMost.CheckOnClick = false;
            _miTopMost.Click += delegate { ApplyTopMost(!_cfg.TopMost, true); };
            _menu.Items.Add(_miTopMost);

            ToolStripMenuItem follow = new ToolStripMenuItem("跟随豆包对话（自动）");
            follow.Checked = _cfg.Follow;
            follow.CheckOnClick = false;
            follow.Click += delegate
            {
                _cfg.Follow = !_cfg.Follow;
                follow.Checked = _cfg.Follow;
                _cfg.Save();
            };
            _menu.Items.Add(follow);

            ToolStripMenuItem autoAck = new ToolStripMenuItem("打开对话自动消勾");
            autoAck.Checked = _cfg.AutoAck;
            autoAck.CheckOnClick = false;
            autoAck.Click += delegate
            {
                _cfg.AutoAck = !_cfg.AutoAck;
                autoAck.Checked = _cfg.AutoAck;
                _cfg.Save();
            };
            _menu.Items.Add(autoAck);

            _miAutoStart = new ToolStripMenuItem("开机自动启动");
            _miAutoStart.Checked = IsAutoStart();
            _miAutoStart.CheckOnClick = false;
            _miAutoStart.Click += delegate
            {
                bool on = !IsAutoStart();
                SetAutoStart(on);
                _miAutoStart.Checked = on;
            };
            _menu.Items.Add(_miAutoStart);

            ToolStripMenuItem test = new ToolStripMenuItem("任务演示");
            test.DropDownItems.Add(Item("＋ 添加一个运行中对话", delegate { ApplyStatus("running", null, null, 0); }));
            test.DropDownItems.Add(Item("✓ 完成最近一个对话", delegate { ApplyStatus("done", null, null, 0); }));
            test.DropDownItems.Add(new ToolStripSeparator());
            test.DropDownItems.Add(Item("清除完成标记", delegate { ApplyStatus("ack", null, null, 0); }));
            test.DropDownItems.Add(Item("清空全部", delegate { ApplyStatus("clear", null, null, 0); }));
            _menu.Items.Add(test);

            _menu.Items.Add(new ToolStripSeparator());

            _miPort = new ToolStripMenuItem("监听端口：未启动");
            _miPort.Enabled = false;
            _menu.Items.Add(_miPort);

            _menu.Items.Add(Item("使用说明…", delegate { ShowHelp(); }));

            _menu.Items.Add(new ToolStripSeparator());

            _menu.Items.Add(Item("退出", delegate
            {
                _reallyExit = true;
                _cfg.X = Left;
                _cfg.Y = Top;
                _cfg.Save();
                SaveState();
                Close();
            }));

            _menu.Opening += delegate { RefreshMenu(); };
        }

        void RefreshMenu()
        {
            if (_miPort != null)
            {
                _miPort.Text = (_server != null && _server.Port > 0)
                    ? "监听端口：127.0.0.1:" + _server.Port
                    : "监听端口：未启动";
            }
            if (_miTopMost != null) _miTopMost.Checked = _cfg.TopMost;
            if (_miToggle != null) _miToggle.Text = Visible ? "隐藏桌宠" : "显示桌宠";
            if (_miAutoStart != null) _miAutoStart.Checked = IsAutoStart();
        }

        void SetupTray()
        {
            try
            {
                Icon ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                _tray = new NotifyIcon();
                _tray.Icon = ico != null ? ico : SystemIcons.Application;
                _tray.Text = "豆包桌面宠物";
                _tray.ContextMenuStrip = _menu;
                _tray.Visible = true;
                _tray.DoubleClick += delegate { TogglePet(); };
                Evt("TRAY_OK");
            }
            catch (Exception ex)
            {
                Evt("TRAY_FAIL " + ex.Message);
                _tray = null;
            }
        }

        void TogglePet()
        {
            if (Visible)
            {
                Hide();
            }
            else
            {
                Show();
                ApplyTopMost(_cfg.TopMost, false);
            }
            if (_miToggle != null) _miToggle.Text = Visible ? "隐藏桌宠" : "显示桌宠";
        }

        const string RunKeyPath = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        const string RunValueName = "DoubaoPet";

        bool IsAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                {
                    return k != null && k.GetValue(RunValueName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (k == null) return;
                    if (on) k.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunValueName, false);
                }
            }
            catch
            {
            }
        }

        void SetScalePreset(double target)
        {
            double factor = target / _userScale;
            ScaleBy(factor);
        }

        void ShowHelp()
        {
            string tip = "豆包桌面宠物 v1.1\n\n" +
                "· 头顶每个「?」= 1 个正在运行的对话；对话完成后变成绿色「✓」并保留\n" +
                "· 点一下绿色「✓」= 我已经看过，该标记消失\n" +
                "· 左键拖动移动、滚轮缩放、右键菜单可调大小/置顶/退出\n\n" +
                "本机接口：POST http://127.0.0.1:" + (_server != null ? _server.Port.ToString() : "8765") + "/\n" +
                "Content-Type: application/json\n\n" +
                "{\"status\":\"running\",\"id\":\"c1\"}   对话 c1 开始运行\n" +
                "{\"status\":\"done\",\"id\":\"c1\"}      对话 c1 完成（? 变绿 ✓）\n" +
                "{\"status\":\"ack\",\"id\":\"c1\"}       标记 c1 已看过（移除）\n" +
                "{\"status\":\"idle\"}                   清掉所有运行中标记\n" +
                "{\"status\":\"clear\"}                  清空全部标记\n\n" +
                "id 可省略；省略时按“一个默认对话”处理。也可用 GET：/status?status=done";
            MessageBox.Show(this, tip, "豆包桌面宠物", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ------------------------------------------------------------ 分层窗口
        void PushLayered()
        {
            if (_bmp == null) return;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = _bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(memDc, hBmp);

            Native.SIZE size = new Native.SIZE(_bmp.Width, _bmp.Height);
            Native.POINT src = new Native.POINT(0, 0);
            Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION();
            bf.BlendOp = Native.AC_SRC_OVER;
            bf.BlendFlags = 0;
            bf.SourceConstantAlpha = 255;
            bf.AlphaFormat = Native.AC_SRC_ALPHA;
            Native.UpdateLayeredWindow(Handle, screenDc, IntPtr.Zero, ref size, memDc, ref src, 0, ref bf, Native.ULW_ALPHA);

            Native.SelectObject(memDc, old);
            Native.DeleteObject(hBmp);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            bool systemClose = e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing;
            Evt("CLOSE reason=" + e.CloseReason + " tray=" + (_tray != null) + " exit=" + _reallyExit);
            if (!_reallyExit && !systemClose && _tray != null)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            try
            {
                _cfg.X = Left;
                _cfg.Y = Top;
                _cfg.Save();
                SaveState();
            }
            catch
            {
            }
            try { if (_timer != null) _timer.Stop(); }
            catch { }
            try { if (_topWatch != null) _topWatch.Stop(); }
            catch { }
            try { if (_server != null) _server.Stop(); }
            catch { }
            try
            {
                if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
            catch { }
            try
            {
                if (_fgHook != IntPtr.Zero) Native.UnhookWinEvent(_fgHook);
                _fgHook = IntPtr.Zero;
            }
            catch { }
            try
            {
                if (_kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_kbHook);
                _kbHook = IntPtr.Zero;
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_bmp != null) { _bmp.Dispose(); _bmp = null; }
                if (_petBmp != null) { _petBmp.Dispose(); _petBmp = null; }
                if (_bubbleBmp != null) { _bubbleBmp.Dispose(); _bubbleBmp = null; }
                if (_fontBubble != null) { _fontBubble.Dispose(); _fontBubble = null; }
                if (_fontIcon != null) { _fontIcon.Dispose(); _fontIcon = null; }
                if (_petMatrix != null) { _petMatrix.Dispose(); _petMatrix = null; }
                if (_menu != null) { _menu.Dispose(); _menu = null; }
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
            }
            base.Dispose(disposing);
        }
    }

    // ---------------------------------------------------------------- 入口
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { Native.TryEnableDpiAwareness(); }
            catch { }

            if (args.Length >= 2 && args[0] == "--export-icon")
            {
                try { IconMaker.Export(args[1]); }
                catch { }
                return;
            }

            bool created;
            Mutex mutex = new Mutex(true, "DoubaoPet_SingleInstance_2f7c1a", out created);
            if (!created)
            {
                try
                {
                    MessageBox.Show("豆包桌面宠物已经在运行啦。\n右键宠物可查看监听端口。", "豆包桌面宠物",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch { }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            PetForm.DebugMode = Array.IndexOf(args, "--debug") >= 0;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith("--evt-dir=", StringComparison.Ordinal))
                {
                    PetForm.EvtDirOverride = args[i].Substring("--evt-dir=".Length);
                }
            }
            try
            {
                Application.Run(new PetForm());
            }
            finally
            {
                GC.KeepAlive(mutex);
            }
        }
    }
}

