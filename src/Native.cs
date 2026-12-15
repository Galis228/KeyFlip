// KeyFlip — WinAPI.
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace KeyFlip
{
    static class Native
    {
        public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        public const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        public const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207, WM_XBUTTONDOWN = 0x20B;
        public const int WM_INPUTLANGCHANGEREQUEST = 0x50;
        public const uint LLKHF_INJECTED = 0x10;
        public const uint KEYEVENTF_KEYUP = 0x2, KEYEVENTF_UNICODE = 0x4;
        public const int INPUT_KEYBOARD = 1;
        public static readonly IntPtr Magic = new IntPtr(0x4B464C50); // "KFLP" — помечает наш собственный ввод

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public int type; public InputUnion u; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize, flags;
            public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint threadId);
        [DllImport("user32.dll")] public static extern int GetKeyboardLayoutList(int n, [Out] IntPtr[] list);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hwnd, ref POINT p);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int size, uint flags, IntPtr hkl);
        [DllImport("user32.dll")] public static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr hkl);

        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);

        // ---------------------------------------------------------------- ввод
        static INPUT Key(ushort vk, ushort scan, uint flags)
        {
            var i = new INPUT { type = INPUT_KEYBOARD };
            i.u.ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags, dwExtraInfo = Magic };
            return i;
        }

        /// <summary>Тесты: если не null, ввод не отправляется в систему, а пишется сюда.</summary>
        public static System.Collections.Generic.List<INPUT> Sent;
        public static bool SimCaps;

        public static void Send(System.Collections.Generic.List<INPUT> list)
        {
            if (Sent != null) { Sent.AddRange(list); return; }
            if (list.Count == 0) return;
            SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        public static void AddVk(System.Collections.Generic.List<INPUT> list, int vk, bool up)
        {
            list.Add(Key((ushort)vk, 0, up ? KEYEVENTF_KEYUP : 0));
        }

        public static void AddTap(System.Collections.Generic.List<INPUT> list, int vk)
        {
            AddVk(list, vk, false); AddVk(list, vk, true);
        }

        public static void AddText(System.Collections.Generic.List<INPUT> list, string text)
        {
            foreach (char c in text)
            {
                if (c == '\n') { AddTap(list, 0x0D); continue; }
                if (c == '\r') continue;
                if (c == '\t') { AddTap(list, 0x09); continue; }
                list.Add(Key(0, c, KEYEVENTF_UNICODE));
                list.Add(Key(0, c, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP));
            }
        }

        public static bool IsDown(int vk) { return Sent == null && (GetAsyncKeyState(vk) & 0x8000) != 0; }
        public static bool CapsOn() { return Sent != null ? SimCaps : (GetKeyState(0x14) & 1) != 0; }

        public static uint ForegroundThread(out IntPtr hwnd, out uint pid)
        {
            hwnd = GetForegroundWindow();
            return GetWindowThreadProcessId(hwnd, out pid);
        }

        public static IntPtr Foreground() { return Sent != null ? IntPtr.Zero : GetForegroundWindow(); }

        /// <summary>Окно на весь экран (полноэкранная игра, видео, презентация)?</summary>
        public static bool IsFullscreen(IntPtr hwnd)
        {
            if (Sent != null || hwnd == IntPtr.Zero) return false;
            try
            {
                int st;
                if (SHQueryUserNotificationState(out st) == 0 && st == 3) return true;   // QUNS_RUNNING_D3D_FULL_SCREEN
                var sb = new StringBuilder(64);
                GetClassName(hwnd, sb, 64);
                string cls = sb.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;   // рабочий стол
                if ((GetWindowLong(hwnd, -16) & 0x00C00000) == 0x00C00000) return false;           // обычное окно с заголовком (развёрнутое)
                RECT r;
                if (!GetWindowRect(hwnd, out r)) return false;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref mi)) return false;
                var m = mi.rcMonitor;
                return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
            }
            catch { return false; }
        }

        public static IntPtr CurrentLayout()
        {
            if (Sent != null) return IntPtr.Zero;
            IntPtr hwnd; uint pid;
            uint tid = ForegroundThread(out hwnd, out pid);
            return GetKeyboardLayout(tid);
        }

        /// <summary>Положение текстового курсора на экране (или null).</summary>
        public static System.Drawing.Rectangle? CaretRect()
        {
            IntPtr hwnd; uint pid;
            uint tid = ForegroundThread(out hwnd, out pid);
            var gi = new GUITHREADINFO();
            gi.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
            if (!GetGUIThreadInfo(tid, ref gi) || gi.hwndCaret == IntPtr.Zero) return null;
            var p = new POINT { X = gi.rcCaret.Left, Y = gi.rcCaret.Top };
            ClientToScreen(gi.hwndCaret, ref p);
            return new System.Drawing.Rectangle(p.X, p.Y, Math.Max(1, gi.rcCaret.Right - gi.rcCaret.Left), Math.Max(8, gi.rcCaret.Bottom - gi.rcCaret.Top));
        }

        /// <summary>Фокус в классическом поле ввода пароля?</summary>
        public static bool FocusIsPassword()
        {
            if (Sent != null) return false;
            IntPtr hwnd; uint pid;
            uint tid = ForegroundThread(out hwnd, out pid);
            var gi = new GUITHREADINFO();
            gi.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
            if (!GetGUIThreadInfo(tid, ref gi) || gi.hwndFocus == IntPtr.Zero) return false;
            var sb = new StringBuilder(64);
            GetClassName(gi.hwndFocus, sb, 64);
            string cls = sb.ToString().ToLowerInvariant();
            if (!cls.Contains("edit")) return false;
            return (GetWindowLong(gi.hwndFocus, -16) & 0x20) != 0; // ES_PASSWORD
        }
    }
}
