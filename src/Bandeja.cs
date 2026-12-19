// Programas en segundo plano: los iconos que Windows guarda detrás de "Mostrar iconos ocultos".
// Los programas anuncian su icono a la ventana "Shell_TrayWnd". Aquí se pone una ventana invisible
// con ese nombre delante de la de Windows: toma nota de cada aviso y se lo pasa intacto, de modo
// que la barra y las notificaciones de Windows siguen funcionando igual.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EscritorioDM
{
    class IconoBandeja
    {
        public IntPtr H;
        public uint Id, Mensaje, Version;
        public Guid Guia;
        public string Texto = "";
        public bool Oculto;
        public ImageSource Icono;
        public string Clave { get { return Guia != Guid.Empty ? Guia.ToString() : H + "|" + Id; } }
    }

    static class Bandeja
    {
        public static event Action Cambio; // llega en otro hilo
        static readonly Dictionary<string, IconoBandeja> iconos = new Dictionary<string, IconoBandeja>();
        static IntPtr mia, real;
        static Thread hilo;
        static VentanaProc proc; // referencia viva
        static DateTime anuncio;

        // Sonido, red, batería y centro de actividades: ya tienen su sitio en la barra.
        static readonly HashSet<Guid> deWindows = new HashSet<Guid>(new[] { "7820AE73-23E3-4229-82C1-E41CB67D5B9C", "7820AE74-23E3-4229-82C1-E41CB67D5B9C", "7820AE75-23E3-4229-82C1-E41CB67D5B9C", "7820AE76-23E3-4229-82C1-E41CB67D5B9C", "7820AE77-23E3-4229-82C1-E41CB67D5B9C", "7820AE78-23E3-4229-82C1-E41CB67D5B9C" }.Select(x => new Guid(x)));

        delegate IntPtr VentanaProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CLASE { public int cb; public uint estilo; public IntPtr proc; public int x1, x2; public IntPtr inst, icono, cursor, fondo; public string menu, nombre; public IntPtr chico; }
        [StructLayout(LayoutKind.Sequential)] struct COPIA { public IntPtr tipo; public int cb; public IntPtr datos; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassExW(ref CLASE c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowExW(int ex, string c, string t, uint s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr d);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetMessageW(out Nativo.MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref Nativo.MSG m);
        [DllImport("user32.dll")] static extern void PostQuitMessage(int c);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr f);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
        [DllImport("user32.dll")] static extern bool SendNotifyMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint m, uint a, IntPtr p);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);

        // La barra de tareas auténtica: la que pertenece a otro programa (explorer.exe).
        public static IntPtr Real()
        {
            IntPtr h = IntPtr.Zero;
            while ((h = Nativo.FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero)
                if (Nativo.RutaProceso(h).EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) return h;
            return IntPtr.Zero;
        }

        public static bool Activa { get { return hilo != null; } }

        // El aviso "se reinició la barra" lo mandamos nosotros al empezar: no hay que hacerle caso.
        public static bool AvisoPropio { get { return (DateTime.Now - anuncio).TotalSeconds < 5; } }

        public static void Activar(bool si)
        {
            if (si == (hilo != null)) return;
            if (!si)
            {
                hilo = null;
                Nativo.PostMessage(mia, 0x10, IntPtr.Zero, IntPtr.Zero);
                lock (iconos) iconos.Clear();
                return;
            }
            hilo = new Thread(Escuchar) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
        }

        static void Escuchar()
        {
            try
            {
                real = Real();
                if (proc == null) proc = Proc; // la clase de ventana se registra una sola vez
                CLASE c = new CLASE { nombre = "Shell_TrayWnd", proc = Marshal.GetFunctionPointerForDelegate(proc), inst = Nativo.GetModuleHandle(null) };
                c.cb = Marshal.SizeOf(typeof(CLASE));
                RegisterClassExW(ref c);
                mia = CreateWindowExW(0x08000088, "Shell_TrayWnd", "", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, c.inst, IntPtr.Zero);
                if (mia == IntPtr.Zero) { Registro.Escribir("No se pudo crear la bandeja", new System.ComponentModel.Win32Exception()); hilo = null; return; }
                foreach (uint m in new uint[] { 0x4A, 0x111 }) ChangeWindowMessageFilterEx(mia, m, 1, IntPtr.Zero);
                CLASE z = new CLASE { nombre = "TrayNotifyWnd", proc = c.proc, inst = c.inst, cb = c.cb };
                RegisterClassExW(ref z);
                zona = CreateWindowExW(0, "TrayNotifyWnd", "", 0x40000000, 0, 0, 24, 24, mia, IntPtr.Zero, c.inst, IntPtr.Zero);
                ThreadPool.QueueUserWorkItem(delegate { Calibrar(); });
                Primera();
                SetTimer(mia, new IntPtr(1), 1000, IntPtr.Zero);
                // Pide a los programas que ya estaban abiertos que vuelvan a anunciar su icono.
                anuncio = DateTime.Now;
                SendNotifyMessageW(new IntPtr(0xFFFF), Nativo.RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero);
                Nativo.MSG g;
                while (GetMessageW(out g, IntPtr.Zero, 0, 0) > 0) DispatchMessageW(ref g);
            }
            catch (Exception e) { Registro.Escribir("Bandeja", e); }
        }

        // Los programas toman la primera ventana con ese nombre: la nuestra debe ir delante.
        static void Primera()
        {
            if (Nativo.FindWindow("Shell_TrayWnd", null) != mia) Nativo.SetWindowPos(mia, Nativo.TOPMOST, 0, 0, 0, 0, Nativo.SWP_NOMOVE | Nativo.SWP_NOSIZE | Nativo.SWP_NOACTIVATE);
        }

        static IntPtr Pasar(uint m, IntPtr w, IntPtr l)
        {
            if (!Nativo.IsWindow(real)) real = Real();
            IntPtr r;
            return real != IntPtr.Zero && SendMessageTimeoutW(real, m, w, l, 2, 4000, out r) != IntPtr.Zero ? r : IntPtr.Zero;
        }

        static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            try
            {
                if (m == 0x4A)
                {
                    IntPtr sitio;
                    if (Ubicar(l, out sitio)) return sitio;
                    bool mio = false;
                    try { mio = Anotar(l); } catch (Exception e) { Registro.Escribir("Icono de bandeja", e); }
                    IntPtr r = Pasar(m, w, l);
                    // Si Windows ya conocía el icono responde que no; para el programa todo salió bien.
                    return r == IntPtr.Zero && mio ? new IntPtr(1) : r;
                }
                if (m == 0x113) { Primera(); return IntPtr.Zero; }
                if (m == 0x10) { DestroyWindow(h); return IntPtr.Zero; }
                if (m == 2 && h == zona) { zona = IntPtr.Zero; return IntPtr.Zero; }
                if (m == 2) { PostQuitMessage(0); return IntPtr.Zero; }
                if (m == 0x111 || (m >= 0x400 && m < 0xC000)) return Pasar(m, w, l);
            }
            catch { }
            return DefWindowProcW(h, m, w, l);
        }

        // ---- ¿Dónde está mi icono? ----
        // Muchos programas lo preguntan para abrir su menú al lado. La barra de Windows, escondida,
        // contestaría "en la esquina": se responde con el punto donde se hizo clic en nuestro panel.
        static RECT lugar; // último clic, en píxeles
        static bool porTamano; // según la versión, Windows espera la esquina opuesta o el tamaño
        [StructLayout(LayoutKind.Sequential)] struct IDENTIDAD { public int cb; public IntPtr h; public uint id; public Guid guia; }
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref IDENTIDAD i, out RECT r);

        static bool Ubicar(IntPtr l, out IntPtr respuesta)
        {
            respuesta = IntPtr.Zero;
            COPIA c = (COPIA)Marshal.PtrToStructure(l, typeof(COPIA));
            if (c.tipo != new IntPtr(3) || c.cb < 8 || c.datos == IntPtr.Zero || (uint)Marshal.ReadInt32(c.datos) != 0x34753423) return false;
            int que = Marshal.ReadInt32(c.datos, 4);
            RECT r = lugar;
            if (que != 1 && que != 2) return false;
            int x = que == 1 ? r.L : porTamano ? r.Ancho : r.R, y = que == 1 ? r.T : porTamano ? r.Alto : r.B;
            respuesta = new IntPtr((y << 16) | (x & 0xFFFF));
            return true;
        }

        // Se pregunta a sí mismo una vez, con datos conocidos, para saber cuál de las dos formas usa este Windows.
        static void Calibrar()
        {
            try
            {
                lugar = new RECT(300, 200, 324, 224);
                IDENTIDAD i = new IDENTIDAD { cb = Marshal.SizeOf(typeof(IDENTIDAD)), h = mia, id = 1 };
                RECT r;
                if (Shell_NotifyIconGetRect(ref i, out r) == 0 && r.L == 300 && r.R != 324) porTamano = true;
            }
            catch (Exception e) { Registro.Escribir("Posición de iconos", e); }
            Situar(Centro);
        }

        static POINT Centro { get { return new POINT { X = Nativo.GetSystemMetrics(0) - 200, Y = 14 }; } }

        // Otros programas miran dónde está la barra o su zona de iconos: las nuestras, invisibles, se ponen ahí.
        static void Situar(POINT p)
        {
            lugar = new RECT(p.X - 12, p.Y - 12, p.X + 12, p.Y + 12);
            Nativo.SetWindowPos(mia, IntPtr.Zero, lugar.L, lugar.T, 24, 24, Nativo.SWP_NOZORDER | Nativo.SWP_NOACTIVATE);
            if (zona != IntPtr.Zero) Nativo.SetWindowPos(zona, IntPtr.Zero, 0, 0, 24, 24, Nativo.SWP_NOZORDER | Nativo.SWP_NOACTIVATE);
        }
        static IntPtr zona;

        // Windows usa siempre el mismo formato, de 32 bits: firma, operación y NOTIFYICONDATA.
        static bool Anotar(IntPtr l)
        {
            COPIA c = (COPIA)Marshal.PtrToStructure(l, typeof(COPIA));
            if (c.tipo != new IntPtr(1) || c.cb < 296 || c.datos == IntPtr.Zero) return false;
            byte[] b = new byte[c.cb];
            Marshal.Copy(c.datos, b, 0, c.cb);
            if (BitConverter.ToUInt32(b, 0) != 0x34753423) return false;
            uint op = BitConverter.ToUInt32(b, 4), hay = BitConverter.ToUInt32(b, 20);
            if (op > 4) return false;
            IntPtr h = new IntPtr(BitConverter.ToInt32(b, 12));
            uint id = BitConverter.ToUInt32(b, 16);
            Guid guia = Guid.Empty;
            if ((hay & 0x20) != 0 && b.Length >= 960) { byte[] q = new byte[16]; Buffer.BlockCopy(b, 944, q, 0, 16); guia = new Guid(q); }
            string k = guia != Guid.Empty ? guia.ToString() : h + "|" + id;
            IconoBandeja i;
            lock (iconos)
            {
                iconos.TryGetValue(k, out i);
                if (op == 2) { if (iconos.Remove(k)) Avisar(); return true; }
                if (op == 3) return true;
                if (i == null) { i = new IconoBandeja { H = h, Id = id, Guia = guia }; iconos[k] = i; }
            }
            i.H = h; i.Id = id;
            if (op == 4) { if (b.Length >= 812) i.Version = BitConverter.ToUInt32(b, 808); return true; }
            if ((hay & 1) != 0) i.Mensaje = BitConverter.ToUInt32(b, 24);
            if ((hay & 4) != 0)
            {
                string s = Encoding.Unicode.GetString(b, 32, 256);
                int fin = s.IndexOf('\0');
                i.Texto = (fin >= 0 ? s.Substring(0, fin) : s).Trim();
            }
            if ((hay & 8) != 0 && (BitConverter.ToUInt32(b, 292) & 1) != 0) i.Oculto = (BitConverter.ToUInt32(b, 288) & 1) != 0;
            if ((hay & 2) != 0)
            {
                // Se copia ya: el programa puede destruir el suyo en cuanto respondamos.
                IntPtr ic = new IntPtr(BitConverter.ToInt32(b, 28));
                if (ic != IntPtr.Zero)
                    try
                    {
                        BitmapSource s = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ic, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        s.Freeze();
                        byte[] px = new byte[s.PixelWidth * s.PixelHeight * 4];
                        new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0).CopyPixels(px, s.PixelWidth * 4, 0);
                        i.Icono = px.Any(q => q != 0) ? s : null; // vacío: se usará el icono del programa
                    }
                    catch { }
            }
            Avisar();
            return true;
        }

        static void Avisar() { if (Cambio != null) Cambio(); }

        public static List<IconoBandeja> Lista()
        {
            lock (iconos)
            {
                foreach (string k in iconos.Where(x => !Nativo.IsWindow(x.Value.H)).Select(x => x.Key).ToList()) iconos.Remove(k); // programas que cerraron sin avisar
                return iconos.Values.Where(i => !i.Oculto && !deWindows.Contains(i.Guia)).ToList();
            }
        }

        // Le entrega el clic al programa, tal como lo haría la barra de Windows.
        public static void Clic(IconoBandeja i, bool derecho, bool doble)
        {
            uint pid;
            Nativo.GetWindowThreadProcessId(i.H, out pid);
            AllowSetForegroundWindow(pid); // para que su menú o su ventana pueda quedar delante
            POINT p;
            Nativo.GetCursorPos(out p);
            Situar(p);
            Action<uint> m = delegate(uint n)
            {
                if (i.Version >= 4) Nativo.PostMessage(i.H, i.Mensaje, new IntPtr((p.Y << 16) | (p.X & 0xFFFF)), new IntPtr((int)((i.Id << 16) | n)));
                else Nativo.PostMessage(i.H, i.Mensaje, new IntPtr((int)i.Id), new IntPtr((int)n));
            };
            m(0x200);
            if (derecho) { m(0x204); m(0x205); if (i.Version >= 3) m(0x7B); }
            else if (doble) { m(0x203); m(0x202); }
            else { m(0x201); m(0x202); if (i.Version >= 3) m(0x400); }
        }
    }

    // Algunos programas (G HUB, por ejemplo) no preguntan dónde se hizo clic y abren su menú en una
    // esquina. Durante un momento se mira si aparece una ventana suya lejos del mouse y se acerca.
    static class Acercador
    {
        static DispatcherTimer reloj;

        static List<IntPtr> Visibles(uint pid)
        {
            List<IntPtr> l = new List<IntPtr>();
            Nativo.EnumWindows(delegate(IntPtr h, IntPtr x)
            {
                uint p;
                Nativo.GetWindowThreadProcessId(h, out p);
                if (p == pid && Nativo.IsWindowVisible(h)) l.Add(h);
                return true;
            }, IntPtr.Zero);
            return l;
        }

        // alAbrir: se llama si lo que aparece es una ventana normal (OneDrive, por ejemplo) y no un menú.
        // Esas no van por encima de todo, así que el panel las taparía.
        public static void Vigilar(IntPtr dueno, bool acercar, Action<IntPtr> alAbrir)
        {
            if (reloj != null) reloj.Stop();
            uint pid;
            Nativo.GetWindowThreadProcessId(dueno, out pid);
            if (pid == 0) return;
            POINT c;
            Nativo.GetCursorPos(out c);
            // Solo interesa lo que aparezca a partir de ahora.
            Dictionary<IntPtr, RECT> antes = new Dictionary<IntPtr, RECT>();
            foreach (IntPtr h in Visibles(pid)) { RECT r; Nativo.GetWindowRect(h, out r); antes[h] = r; }
            DateTime fin = DateTime.Now.AddSeconds(2);
            Dictionary<IntPtr, int> veces = new Dictionary<IntPtr, int>();
            DispatcherTimer t = reloj = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) };
            t.Tick += delegate
            {
                if (DateTime.Now > fin) { t.Stop(); return; }
                foreach (IntPtr h in Visibles(pid))
                {
                    RECT r, a;
                    if (!Nativo.GetWindowRect(h, out r)) continue;
                    if (antes.TryGetValue(h, out a) && a.L == r.L && a.T == r.T && a.R == r.R && a.B == r.B) continue;
                    if (alAbrir != null && r.Ancho >= 120 && r.Alto >= 80 && (Nativo.GetWindowLong(h, Nativo.GWL_EXSTYLE) & 8) == 0)
                    {
                        string k = Nativo.Clase(h);
                        if (k != "#32768" && k != "tooltips_class32") { Action<IntPtr> f = alAbrir; alAbrir = null; f(h); }
                    }
                    if (!acercar) continue;
                    // Un menú: sin barra de título y de tamaño moderado. Las ventanas normales no se tocan.
                    if ((Nativo.GetWindowLong(h, Nativo.GWL_STYLE) & 0x00C00000) == 0x00C00000 || r.Ancho < 60 || r.Alto < 40 || r.Ancho > 900 || r.Alto > 1000) continue;
                    const int CERCA = 90;
                    if (c.X >= r.L - CERCA && c.X <= r.R + CERCA && c.Y >= r.T - CERCA && c.Y <= r.B + CERCA) continue;
                    int n;
                    veces.TryGetValue(h, out n);
                    if (n >= 6) continue; // insiste en su sitio: se deja
                    veces[h] = n + 1;
                    foreach (Monitor m in Nativo.Monitores())
                    {
                        if (c.X < m.Area.L || c.X >= m.Area.R || c.Y < m.Area.T || c.Y >= m.Area.B) continue;
                        // A la izquierda del mouse si a la derecha no cabe, como cualquier menú.
                        int x = c.X + r.Ancho > m.Area.R - 8 ? c.X - r.Ancho : c.X, y = Math.Min(c.Y, m.Area.B - r.Alto - 8);
                        Nativo.SetWindowPos(h, Nativo.TOPMOST, Math.Max(m.Area.L + 8, x), Math.Max(m.Area.T + 8, y), 0, 0, Nativo.SWP_NOSIZE | Nativo.SWP_NOACTIVATE);
                    }
                }
            };
            t.Start();
        }
    }

    // Panel que baja de la flecha de la barra.
    class PanelBandeja : VentanaBase
    {
        const double W = 320;
        static PanelBandeja abierto;
        public static bool ConMenu { get { return abierto != null && abierto.retenido; } }
        static DateTime cerradoEn;
        static readonly Dictionary<string, string> nombres = new Dictionary<string, string>();
        readonly StackPanel pila = new StackPanel(), filas = new StackPanel();
        bool cerrando, sucio, retenido, antes;
        DispatcherTimer vigia;

        public static void Alternar(Barra b)
        {
            if (!Bandeja.Activa) { BarraWindows.Asomar(); return; }
            if (abierto != null) { abierto.Cerrar(); return; }
            if ((DateTime.Now - cerradoEn).TotalMilliseconds < 250) return;
            abierto = new PanelBandeja(b);
            abierto.Show();
            Nativo.TraerAlFrente(abierto.Handle);
            abierto.Activate();
        }

        PanelBandeja(Barra b) : base(false, true)
        {
            Topmost = true;
            double e = b.Mon.Escala, mw = b.Mon.Area.Ancho / e, mh = b.Mon.Area.Alto / e, s = Estilo.SOMBRA, x = Math.Min(mw - W - 8, b.CentroBandeja - W / 2), y = Barra.ALTO + 8;
            Poner(b.Mon, x - s, y - s, W + 2 * s, double.NaN);
            SizeToContent = SizeToContent.Height;
            TextBlock t = Estilo.Txt("En segundo plano", 12.5, Estilo.Suave, true);
            t.Margin = new Thickness(8, 2, 0, 6);
            pila.Children.Add(t);
            pila.Children.Add(Movimiento.Rueda(new ScrollViewer { Content = filas, MaxHeight = mh - 230, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }));
            pila.Children.Add(new Border { Height = 1, Background = Estilo.Borde, Margin = new Thickness(6, 7, 6, 7) });
            pila.Children.Add(Pie("Ver la bandeja de Windows", delegate { Cerrar(); BarraWindows.Asomar(); }));
            pila.Children.Add(Pie("Administrador de tareas", delegate { Cerrar(); Aplicaciones.Abrir(null, "taskmgr.exe", false); }));
            FrameworkElement v = Estilo.Cristal(pila, 22, new Thickness(11, 12, 11, 10), Vidrio.Pincel(x, y, mw, mh));
            Content = v;
            Llenar();
            Loaded += delegate { Estilo.Aparecer(v, -10); };
            Action cambio = delegate { Dispatcher.BeginInvoke(new Action(Pronto)); };
            Bandeja.Cambio += cambio;
            Closed += delegate { Bandeja.Cambio -= cambio; };
        }

        static Border Pie(string s, Action a) { return Estilo.Boton(Estilo.Txt(s, 13, Estilo.Texto, false), new Thickness(8, 7, 8, 8), 9, a); }

        // Algunos programas animan su icono varias veces por segundo.
        void Pronto()
        {
            if (sucio || cerrando) return;
            sucio = true;
            Movimiento.Luego(250, delegate { sucio = false; if (!cerrando) Llenar(); });
        }

        static string Programa2(IntPtr h)
        {
            return NombreDe(Nativo.RutaProceso(h));
        }

        public static string NombreDe(string r)
        {
            string n;
            if (r.Length == 0) return "";
            if (nombres.TryGetValue(r, out n)) return n;
            App a = Aplicaciones.PorDestino(r);
            n = a != null ? a.Nombre : "";
            if (n.Length == 0) try { n = (FileVersionInfo.GetVersionInfo(r).FileDescription ?? "").Trim(); } catch { }
            if (n.Length == 0) n = System.IO.Path.GetFileNameWithoutExtension(r);
            return nombres[r] = n;
        }

        void Llenar()
        {
            filas.Children.Clear();
            var l = Bandeja.Lista().Select(i => new { i, n = Programa2(i.H) }).Select(x => new { x.i, n = x.n.Length > 0 ? x.n : x.i.Texto.Length > 0 ? x.i.Texto.Split('\n')[0].Trim() : "Programa" }).OrderBy(x => x.n, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (l.Count == 0) { TextBlock v = Estilo.Txt("Nada por ahora", 13, Estilo.Suave, false); v.Margin = new Thickness(8, 4, 0, 6); filas.Children.Add(v); }
            foreach (var x in l)
            {
                IconoBandeja i = x.i;
                DockPanel d = new DockPanel();
                Image im = new Image { Source = i.Icono, Width = 22, Height = 22, Margin = new Thickness(0, 0, 11, 0) };
                RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                if (i.Icono == null) Iconos.Pedir(Nativo.RutaProceso(i.H), (int)(22 * Nativo.EscalaMayor()), delegate(ImageSource q) { im.Source = q; });
                d.Children.Add(im);
                StackPanel s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                s.Children.Add(Estilo.Txt(x.n, 13.5, Estilo.Texto, false));
                string sub = string.Join(" · ", i.Texto.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(z => z.Trim()).Where(z => z.Length > 0));
                if (sub.Length > 0 && !string.Equals(sub, x.n, StringComparison.CurrentCultureIgnoreCase)) s.Children.Add(Estilo.Txt(sub, 11.5, Estilo.Suave, false));
                d.Children.Add(s);
                Border f = new Border { Child = d, MinHeight = 40, Padding = new Thickness(9, 5, 9, 6), CornerRadius = new CornerRadius(11), Background = Brushes.Transparent };
                if (i.Texto.Length > 0) f.ToolTip = Estilo.Pista(i.Texto);
                f.MouseEnter += delegate { Movimiento.Fondo(f, Estilo.Encima, 80); };
                f.MouseLeave += delegate { Movimiento.Fondo(f, Brushes.Transparent, 170); };
                bool doble = false;
                f.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs a) { doble = a.ClickCount == 2; };
                // El panel no se cierra aquí: se va solo cuando el programa toma el foco.
                f.MouseLeftButtonUp += delegate { retenido = false; if (vigia != null) { vigia.Stop(); vigia = null; } Acercador.Vigilar(i.H, false, Ceder); Bandeja.Clic(i, false, doble); };
                f.MouseRightButtonUp += delegate { Retener(); Acercador.Vigilar(i.H, true, Ceder); Bandeja.Clic(i, true, false); };
                filas.Children.Add(f);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Escape) Cerrar(); }
        protected override void OnDeactivated(EventArgs e) { base.OnDeactivated(e); if (!retenido) Cerrar(); }

        // Le deja el frente a la ventana que abrió el programa.
        void Ceder(IntPtr h)
        {
            Nativo.TraerAlFrente(h);
            Cerrar();
        }

        // Mientras el programa muestra su menú el panel sigue a la vista; se va con el siguiente clic fuera de él.
        void Retener()
        {
            retenido = antes = true;
            Nativo.GetAsyncKeyState(1); Nativo.GetAsyncKeyState(2); // olvida los clics anteriores
            if (vigia != null) return;
            vigia = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            vigia.Tick += delegate
            {
                bool abajo = (Nativo.GetAsyncKeyState(1) | Nativo.GetAsyncKeyState(2)) != 0, esc = Nativo.GetAsyncKeyState(0x1B) < 0;
                POINT p;
                RECT r;
                Nativo.GetCursorPos(out p);
                Nativo.GetWindowRect(Handle, out r);
                // El menú puede salir encima del panel: lo que cuenta es de quién es la ventana bajo el mouse.
                bool dentro = p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B && IsMouseOver;
                if (esc || (abajo && !antes && !dentro)) Cerrar();
                antes = abajo;
            };
            vigia.Start();
        }

        void Cerrar()
        {
            if (cerrando) return;
            cerrando = true;
            abierto = null;
            if (vigia != null) vigia.Stop();
            cerradoEn = DateTime.Now;
            Movimiento.Cerrar(this, -8);
        }
    }
}
