// Llamadas a la API de Windows usadas por todo el programa.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Linq;
using System.Text;

namespace EscritorioDM
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int L, T, R, B;
        public RECT(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; }
        public int Ancho { get { return R - L; } }
        public int Alto { get { return B - T; } }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    class Monitor
    {
        public IntPtr Handle;
        public RECT Area;
        public bool Principal;
        public double Escala = 1;
    }

    static class Nativo
    {
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        public delegate bool MonitorProc(IntPtr m, IntPtr dc, ref RECT r, IntPtr l);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int idObj, int idChild, uint thread, uint time);
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int c);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr mod, WinEventProc p, uint pid, uint tid, uint f);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint tid);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] i, int cb);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint quitar);
        [DllImport("user32.dll")] public static extern uint MsgWaitForMultipleObjects(uint n, IntPtr[] h, bool todos, uint ms, uint mascara);
        [DllImport("kernel32.dll")] public static extern bool TerminateProcess(IntPtr h, uint c);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleBitmap(IntPtr h, int w, int a);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr h, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr d, int x, int y, int w, int a, IntPtr s, int sx, int sy, uint op);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr h);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint a, uint n, StringBuilder s, uint f);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string s);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, uint f, StringBuilder s, ref uint n);
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out ENERGIA e);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int cb);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] public static extern int StrCmpLogicalW(string a, string b);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHFileOperation(ref SHFILEOP o);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode)] public static extern bool PonerFondo(uint a, uint n, string s, uint f);
        [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr destino, IntPtr origen, out IntPtr id);
        [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr id, ref MINIATURA p);
        [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref POSICION p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint ms, out IntPtr r);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out SIZE s);
        // Algunas ventanas minimizadas conservan su contenido; se usa solo si viene a tamaño real.
        public static bool MiniaturaUtil(IntPtr destino, IntPtr h, double ancho, out IntPtr id)
        {
            if (DwmRegisterThumbnail(destino, h, out id) != 0) return false;
            SIZE s;
            if (!IsIconic(h) || (DwmQueryThumbnailSourceSize(id, out s) == 0 && s.W > ancho * .6 && s.H > 80)) return true;
            DwmUnregisterThumbnail(id);
            id = IntPtr.Zero;
            return false;
        }
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int cb);
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr h, string r, uint f);
        [DllImport("shell32.dll")] public static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore ps);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        public static extern void SHCreateItemFromParsingName(string n, IntPtr bc, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int PrivateExtractIcons(string f, int i, int cx, int cy, IntPtr[] h, int[] id, int n, int flags);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint n, byte[] bits, ref BITMAPINFOHEADER bi, uint u);
        [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int cb, ref BITMAP b);
        [DllImport("ole32.dll")] public static extern int PropVariantClear(ref PROPVARIANT p);
        [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hib, bool force, bool ev);

        [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; }
        [StructLayout(LayoutKind.Sequential)] public struct ENERGIA { public byte AC, Flag, Porcentaje, Res; public int Vida, Total; }
        [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cb; public IntPtr h; public uint msg; public uint borde; public RECT rc; public IntPtr l; }
        [StructLayout(LayoutKind.Sequential)] public struct BITMAP { public int t, w, h, wb; public short p, bpp; public IntPtr bits; }
        [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int sz, w, h; public short planes, bpp; public int comp, szi, xp, yp, used, imp; public int c0, c1, c2; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)] public struct MINIATURA { public int Campos; public RECT Destino, Origen; public byte Opacidad; public bool Visible, SoloCliente; }
        [StructLayout(LayoutKind.Sequential)] public struct POSICION { public int cb, f, cmd; public POINT min, max; public RECT Normal; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEOP { public IntPtr h; public uint func; [MarshalAs(UnmanagedType.LPWStr)] public string de, a; public ushort banderas; public bool anulada; public IntPtr mapa; [MarshalAs(UnmanagedType.LPWStr)] public string titulo; }
        [StructLayout(LayoutKind.Sequential)] public struct KBD { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] public struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public UNION u; }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PROPERTYKEY { public Guid f; public uint id; }
        [StructLayout(LayoutKind.Sequential)] public struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p, p2; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
            [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int Commit();
        }

        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE s, int flags, out IntPtr hbmp);
        }

        public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x8000000;
        public static readonly IntPtr TOPMOST = new IntPtr(-1), BOTTOM = new IntPtr(1);
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;

        public static readonly uint MiPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        public static string Texto(IntPtr h)
        {
            StringBuilder s = new StringBuilder(400);
            GetWindowText(h, s, 400);
            return s.ToString();
        }

        public static string Clase(IntPtr h)
        {
            StringBuilder s = new StringBuilder(200);
            GetClassName(h, s, 200);
            return s.ToString();
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        // WPF les pone una ventana dueña escondida, y ninguna ventana puede ir por debajo de su dueña:
        // sin soltarla, "al fondo" no es de verdad el fondo.
        public static void SinDueno(IntPtr h) { SetWindowLongPtr(h, -8, IntPtr.Zero); }

        public static void EstiloHerramienta(IntPtr h, bool sinFoco)
        {
            int ex = GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW;
            if (sinFoco) ex |= WS_EX_NOACTIVATE;
            SetWindowLong(h, GWL_EXSTYLE, ex & ~WS_EX_APPWINDOW);
        }

        public static List<Monitor> Monitores()
        {
            List<Monitor> l = new List<Monitor>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref RECT r, IntPtr p)
            {
                // El monitor principal siempre tiene su esquina en (0,0).
                l.Add(new Monitor { Handle = m, Area = r, Principal = r.L == 0 && r.T == 0 });
                return true;
            }, IntPtr.Zero);
#if PRUEBA
            string falso = Environment.GetEnvironmentVariable("DM_MONITORES");
            if (System.IO.File.Exists("C:\\monitores.txt")) falso = System.IO.File.ReadAllText("C:\\monitores.txt").Trim();
            if (!string.IsNullOrEmpty(falso))
            {
                l.Clear();
                foreach (string q in falso.Split(';')) { string[] n = q.Split(','); l.Add(new Monitor { Handle = new IntPtr(l.Count + 1), Area = new RECT(int.Parse(n[0]), int.Parse(n[1]), int.Parse(n[2]), int.Parse(n[3])), Principal = l.Count == 0 }); }
            }
#endif
            double sistema = VentanaBase.EscalaSistema();
            foreach (Monitor x in l) x.Escala = Pantallas.Escala(x.Handle, sistema);
            return l;
        }

        // La pantalla más fina manda: un icono se reduce bien, pero no se agranda.
        public static double EscalaMayor() { return Monitores().Max(m => m.Escala); }

        public static bool EnMonitor(IntPtr h, Monitor m)
        {
#if PRUEBA
            RECT r; GetWindowRect(h, out r);
            int cx = (r.L + r.R) / 2;
            return cx >= m.Area.L && cx < m.Area.R;
#else
            return MonitorFromWindow(h, 2) == m.Handle;
#endif
        }

        // ---- Teclado simulado ----
        public static INPUT Tecla(ushort vk, bool sube)
        {
            INPUT i = new INPUT();
            i.type = 1;
            i.u.ki.vk = vk;
            i.u.ki.flags = sube ? 2u : 0u;
            if (vk == 0x5B || vk == 0x5C) i.u.ki.flags |= 1; // extendida
            return i;
        }

        public static void Enviar(params INPUT[] t) { SendInput((uint)t.Length, t, Marshal.SizeOf(typeof(INPUT))); }

        public static void WinMas(char c)
        {
            Enviar(Tecla(0x5B, false), Tecla((ushort)c, false), Tecla((ushort)c, true), Tecla(0x5B, true));
        }

        // ---- Ventanas ----
        public static void TraerAlFrente(IntPtr h)
        {
            if (SetForegroundWindow(h) && GetForegroundWindow() == h) return;
            // Una tecla inofensiva nos da derecho a cambiar el foco.
            Enviar(Tecla(0xE8, false), Tecla(0xE8, true));
            SetForegroundWindow(h);
        }

        public static void Activar(IntPtr h)
        {
            if (IsIconic(h)) ShowWindowAsync(h, 9);
            TraerAlFrente(h);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref uint n, StringBuilder s);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr Preguntar(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "ExtractIconExW")] static extern uint ContarIconos(string f, int i, IntPtr a, IntPtr b, uint n);

        // Las apps de la Tienda (WhatsApp, Bloc de notas…) se identifican por su proceso, no por su ventana.
        public static string AppIdProceso(IntPtr h)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            return RutaDePid(pid);
        }

        public static string RutaDePid(uint pid)
        {
            IntPtr p = OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return "";
            try
            {
                uint n = 260;
                StringBuilder s = new StringBuilder((int)n);
                return GetApplicationUserModelId(p, ref n, s) == 0 ? s.ToString() : "";
            }
            catch (EntryPointNotFoundException) { return ""; }
            finally { CloseHandle(p); }
        }

        public static bool TieneIcono(string exe) { return !string.IsNullOrEmpty(exe) && ContarIconos(exe, -1, IntPtr.Zero, IntPtr.Zero, 0) > 0; }

        // El icono que la propia ventana declara. No se debe destruir: es de ella.
        public static IntPtr IconoVentana(IntPtr h)
        {
            IntPtr r;
            foreach (int t in new[] { 1, 2, 0 })
                if (Preguntar(h, 0x7F, new IntPtr(t), IntPtr.Zero, 2, 150, out r) != IntPtr.Zero && r != IntPtr.Zero) return r;
            r = GetClassLongPtr(h, -14);
            return r != IntPtr.Zero ? r : GetClassLongPtr(h, -34);
        }

        public static string RutaProceso(IntPtr h)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            IntPtr p = OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return "";
            try
            {
                StringBuilder s = new StringBuilder(1024);
                uint n = 1024;
                return QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : "";
            }
            finally { CloseHandle(p); }
        }

        public static string AppId(IntPtr h)
        {
            try
            {
                Guid iid = typeof(IPropertyStore).GUID;
                IPropertyStore ps;
                if (SHGetPropertyStoreForWindow(h, ref iid, out ps) != 0 || ps == null) return "";
                PROPERTYKEY k = new PROPERTYKEY();
                k.f = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
                k.id = 5;
                PROPVARIANT v;
                string r = "";
                if (ps.GetValue(ref k, out v) == 0)
                {
                    if (v.vt == 31 && v.p != IntPtr.Zero) r = Marshal.PtrToStringUni(v.p);
                    PropVariantClear(ref v);
                }
                Marshal.ReleaseComObject(ps);
                return r ?? "";
            }
            catch { return ""; }
        }

        [StructLayout(LayoutKind.Sequential)] struct INFOMON { public int cb; public RECT todo, libre; public uint f; }
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref INFOMON i);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);

        // Zona que Windows deja a las ventanas maximizadas.
        public static bool Libre(IntPtr monitor, out RECT r)
        {
            INFOMON i = new INFOMON();
            i.cb = Marshal.SizeOf(typeof(INFOMON));
            bool ok = GetMonitorInfo(monitor, ref i);
            r = i.libre;
            return ok;
        }

        [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint a, uint n, ref RECT r, uint f);
        // Último recurso si Windows no atiende la reserva: se le indica la zona libre directamente.
        public static void PonerLibre(RECT r) { SystemParametersInfoW(0x2F, 0, ref r, 2); }

        public static bool PantallaCompleta(IntPtr h, out IntPtr monitor)
        {
            monitor = IntPtr.Zero;
            if (h == IntPtr.Zero || !IsWindowVisible(h) || IsIconic(h)) return false;
            string c = Clase(h);
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "#32769" || c == "XamlExplorerHostIslandWindow" || c == "Windows.UI.Core.CoreWindow") return false;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == MiPid) return false;
            if ((GetWindowLong(h, GWL_EXSTYLE) & 0x80) != 0) return false; // ventana auxiliar (menús, superposiciones)
            // Maximizada y con marco: es una ventana normal, aunque llegue a tapar todo.
            if (IsZoomed(h) && (GetWindowLong(h, GWL_STYLE) & 0x00C40000) != 0) return false;
            RECT r;
            if (!GetWindowRect(h, out r)) return false;
            monitor = MonitorFromWindow(h, 2);
            // Una ventana maximizada normal deja libre la barra; una de pantalla completa no.
            foreach (Monitor m in Monitores())
                if (m.Handle == monitor)
                    return r.L <= m.Area.L && r.T <= m.Area.T && r.R >= m.Area.R && r.B >= m.Area.B;
            return false;
        }
    }
}
