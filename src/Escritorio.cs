// El escritorio: iconos en cuadrícula sobre tu fondo, en cada pantalla. Sustituye los iconos
// y el menú de Windows. La ventana vive siempre al fondo, detrás de todo.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EscritorioDM
{
    static class IconosWindows
    {
        static bool ocultos;
        public static bool Activo { get { return ocultos; } }

        static IntPtr Lista()
        {
            IntPtr v = Nativo.FindWindowEx(Nativo.FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null), w = IntPtr.Zero;
            while (v == IntPtr.Zero && (w = Nativo.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero) v = Nativo.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
            return v == IntPtr.Zero ? IntPtr.Zero : Nativo.FindWindowEx(v, IntPtr.Zero, "SysListView32", null);
        }

        public static void Ocultar(bool si)
        {
            if (!si && !ocultos) return;
            ocultos = si;
            if (si) BarraWindows.Proteger();
            IntPtr l = Lista();
            if (l != IntPtr.Zero) Nativo.ShowWindowAsync(l, si ? 0 : 5);
        }

        // Al iniciar sesión el escritorio de Windows puede aparecer después que este.
        public static void Reforzar()
        {
            if (!ocultos) return;
            IntPtr l = Lista();
            if (l != IntPtr.Zero && Nativo.IsWindowVisible(l)) Nativo.ShowWindowAsync(l, 0);
        }

        // La usa también el vigilante, en otro proceso.
        public static void Devolver() { IntPtr l = Lista(); if (l != IntPtr.Zero) Nativo.ShowWindowAsync(l, 5); }
    }

    class Escritorio : VentanaBase
    {
        static readonly List<Escritorio> todos = new List<Escritorio>();
        static List<Elem> elems = new List<Elem>();
        static List<FileSystemWatcher> vigias;
        static DispatcherTimer refresco;
        static Dictionary<Elem, int[]> forma; // del grupo: distancia de cada icono al que se agarró
        static Vector dentro;                 // punto de ese icono por el que se agarró
        static Elem[] arrastrados; // se mueven dentro del escritorio, entre pantallas incluidas
        static string huella = "";

        readonly Monitor mon;
        readonly Lienzo lienzo;
        readonly Muestra muestra = new Muestra();
        readonly List<WidgetVista> widgets = new List<WidgetVista>(); // cada uno en su propia ventana
        readonly Grid raiz = new Grid();
        bool alFrente;

        static string Mio { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
        static string Comun { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory); } }

        public static bool Es(IntPtr h) { return todos.Any(e => e.Handle == h || e.widgets.Any(w => w.Marco != null && w.Marco.Handle == h)); }
        public bool AlFrente { get { return alFrente; } }

        // ---- Vida ----
        public static void Aplicar(bool si)
        {
            // Cambiar un ajuste cualquiera no debe hacer parpadear los iconos.
            string k = !si ? "" : string.Join(";", Nativo.Monitores().Select(m => m.Handle + "," + m.Area.L + "," + m.Area.T + "," + m.Area.R + "," + m.Area.B + "," + m.Escala + "," + (Dock.Hay(m) && !Config.Actual.AutoOcultarDock ? Dock.AltoReservado : 0)));
            if (si && k == huella && todos.Count > 0) { foreach (Escritorio e in todos) e.lienzo.Repartir(); return; }
            huella = k;
            foreach (Escritorio e in todos.ToList()) e.Close();
            todos.Clear();
            if (!si) { IconosWindows.Ocultar(Config.Actual.OcultarIconos); return; }
            foreach (Monitor m in Nativo.Monitores()) { Escritorio e = new Escritorio(m); todos.Add(e); e.Show(); Presentacion.Encima(); }
            IconosWindows.Ocultar(true);
            PonerWidgets(null);
            Asegurar();
            if (vigias == null)
            {
                refresco = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                refresco.Tick += delegate { refresco.Stop(); Leer(); };
                vigias = new List<FileSystemWatcher>();
                Podar();
                foreach (string d in new[] { Mio, Comun })
                    try
                    {
                        FileSystemWatcher v = new FileSystemWatcher(d);
                        FileSystemEventHandler f = delegate { refresco.Dispatcher.BeginInvoke(new Action(Pronto)); };
                        v.Error += delegate { refresco.Dispatcher.BeginInvoke(new Action(Pronto)); };
                        v.Created += f; v.Deleted += f; v.Changed += f;
                        v.Renamed += delegate(object s, RenamedEventArgs a) { refresco.Dispatcher.BeginInvoke(new Action(delegate { Heredar(a.OldFullPath, a.FullPath); Pronto(); })); };
                        v.EnableRaisingEvents = true;
                        vigias.Add(v);
                    }
                    catch { }
            }
            Leer();
        }

        static void Pronto() { refresco.Stop(); refresco.Start(); }

        // Al cambiar de nombre, conserva su lugar.
        static void Heredar(string de, string a)
        {
            if (Config.Actual.Quitados.Contains(de) && !Config.Actual.Quitados.Contains(a)) Config.Actual.Quitados.Add(a);
            string p;
            // Word, Excel y otros guardan con un archivo temporal que luego toma el nombre del
            // original: por eso el lugar anterior no se olvida aquí (lo hace Podar al iniciar).
            if (Config.Actual.Lugares.ContainsKey(a) || !Config.Actual.Lugares.TryGetValue(de, out p)) return;
            Config.Actual.Lugares[a] = p;
            Config.Actual.GuardarLuego();
        }

        // Solo cambia lo que se ve aquí: los archivos no se tocan.
        static void Quitar(string[] rutas)
        {
            Config.Actual.Quitados.AddRange(rutas.Except(Config.Actual.Quitados));
            Config.Actual.Guardar();
            Leer();
        }

        public static void Devolver(string ruta) // null = todos
        {
            if (ruta == null) Config.Actual.Quitados.Clear(); else Config.Actual.Quitados.Remove(ruta);
            Config.Actual.Guardar();
            if (todos.Count > 0) Leer();
        }

        static void MenuQuitados()
        {
            List<Opcion> l = Config.Actual.Quitados.Take(18).Select(x => new Opcion { Texto = "Devolver " + Path.GetFileNameWithoutExtension(x), Accion = delegate { Devolver(x); } }).ToList();
            l.Add(Opcion.Linea);
            l.Add(new Opcion { Texto = "Devolver todos", Accion = delegate { Devolver(null); } });
            POINT p;
            Nativo.GetCursorPos(out p);
            Menu.Mostrar(l, p.X, p.Y, false);
        }

        static void Podar()
        {
            Config.Actual.Quitados.RemoveAll(x => !File.Exists(x) && !Directory.Exists(x));
            foreach (string s in Config.Actual.Lugares.Keys.Where(x => !File.Exists(x) && !Directory.Exists(x)).ToList()) Config.Actual.Lugares.Remove(s);
        }

        static void Leer()
        {
            Dictionary<string, Elem> antes = elems.ToDictionary(e => e.Ruta);
            List<Elem> l = new List<Elem>();
            foreach (string d in new[] { Mio, Comun })
                try
                {
                    foreach (FileSystemInfo f in new DirectoryInfo(d).EnumerateFileSystemInfos())
                    {
                        if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        Elem v;
                        l.Add(antes.TryGetValue(f.FullName, out v) && v.Fecha == f.LastWriteTime ? v : Elem.De(f));
                    }
                }
                catch { }
            elems = l.Where(e => !Config.Actual.Quitados.Contains(e.Ruta, StringComparer.OrdinalIgnoreCase)).ToList();
            foreach (Escritorio e in todos) e.lienzo.Repartir();
        }

        // El escritorio va debajo de todos los programas. Si alguno quedó detrás (estaba abierto antes
        // de empezar, por ejemplo), se vuelve a mandar al fondo.
        public static void Asegurar()
        {
            foreach (Escritorio e in todos)
            {
                if (e.alFrente || e.Handle == IntPtr.Zero) continue;
                bool mal = false;
                int tope = 0;
                for (IntPtr h = Nativo.GetWindow(e.Handle, 2); h != IntPtr.Zero && !mal && tope++ < 400; h = Nativo.GetWindow(h, 2))
                {
                    if (!Nativo.IsWindowVisible(h)) continue;
                    uint pid;
                    Nativo.GetWindowThreadProcessId(h, out pid);
                    string c = Nativo.Clase(h);
                    mal = pid != Nativo.MiPid && Nativo.Texto(h).Length > 0 && c != "Progman" && c != "WorkerW" && !c.StartsWith("Shell_");
                }
                if (!mal) continue;
                Nativo.SetWindowPos(e.Handle, Nativo.BOTTOM, 0, 0, 0, 0, Nativo.SWP_NOMOVE | Nativo.SWP_NOSIZE | Nativo.SWP_NOACTIVATE);
                foreach (WidgetVista w in e.widgets) if (w.Marco != null) w.Marco.Ordenar();
            }
        }

        // Windows "Mostrar escritorio" levanta el suyo: el nuestro sube con él.
        public static void RevisarFoco()
        {
            string c = Nativo.Clase(Nativo.GetForegroundWindow());
            bool si = c == "WorkerW" || c == "Progman";
            bool subio = false;
            foreach (Escritorio e in todos)
            {
                if (e.alFrente == si) continue;
                e.alFrente = si;
                Nativo.SetWindowPos(e.Handle, si ? Nativo.TOPMOST : Nativo.BOTTOM, 0, 0, 0, 0, Nativo.SWP_NOMOVE | Nativo.SWP_NOSIZE | Nativo.SWP_NOACTIVATE);
                foreach (WidgetVista w in e.widgets) if (w.Marco != null) w.Marco.Ordenar();
                subio |= si;
            }
            if (subio) Programa.OrdenarBarras(); // el dock y la barra siguen por delante
        }

        Escritorio(Monitor m) : base(false, true)
        {
            mon = m;
            Title = "Escritorio";
            ShowActivated = false;
            AllowDrop = true;
            double e = m.Escala, arriba = Barra.ALTO, abajo = Dock.Hay(m) && !Config.Actual.AutoOcultarDock ? Dock.AltoReservado : 0;
            Poner(m, 0, arriba, m.Area.Ancho / e, m.Area.Alto / e - arriba - abajo);
            lienzo = new Lienzo(this);
            raiz.Children.Add(lienzo);
            raiz.Children.Add(muestra);
            Content = raiz;
        }

        protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Nativo.SinDueno(Handle); }

        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr h, despues; public int x, y, cx, cy; public uint f; }

        protected override IntPtr Mensajes(IntPtr h, int m, IntPtr w, IntPtr l, ref bool listo)
        {
            if (m == 0x46 && !alFrente) // aunque reciba el foco, no sube
            {
                WINDOWPOS p = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
                p.despues = Nativo.BOTTOM;
                p.f &= ~Nativo.SWP_NOZORDER;
                Marshal.StructureToPtr(p, l, false);
            }
            return IntPtr.Zero;
        }

        protected override void OnClosed(EventArgs e) { base.OnClosed(e); lienzo.Soltar(); }
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { base.OnClosing(e); foreach (WidgetVista w in widgets) w.Soltar(); widgets.Clear(); }

        // ---- Widgets ----
        static string ClaveDe(Monitor m) { return m.Principal ? "P" : m.Area.L + "," + m.Area.T; }
        public Monitor Mon { get { return mon; } }
        public Size Espacio { get { return new Size(raiz.ActualWidth, raiz.ActualHeight); } }

        public static void PonerWidgets(Widget nuevo)
        {
            if (todos.Count == 0) return;
            HashSet<string> hay = new HashSet<string>(todos.Select(x => ClaveDe(x.mon)));
            foreach (Escritorio e in todos)
            {
                string yo = ClaveDe(e.mon);
                List<Widget> l = Config.Actual.Widgets.Where(w => hay.Contains(w.Pantalla ?? "") ? w.Pantalla == yo : e.mon.Principal).ToList();
                if (e.Handle == IntPtr.Zero || e.Espacio.Width < 100) continue; // aún no se ha mostrado
                foreach (WidgetVista v in e.widgets.ToList()) if (!l.Contains(v.W)) { v.Soltar(); e.widgets.Remove(v); }
                foreach (Widget w in l)
                {
                    WidgetVista v = e.widgets.FirstOrDefault(x => x.W == w);
                    bool recien = v == null;
                    if (recien) { v = new WidgetVista(w, e); e.widgets.Add(v); }
                    v.Colocar();
                    if (recien && w == nuevo) v.Aparecer();
                }
                e.lienzo.Repartir();
            }
            Medidor.Ajustar();
        }

        public static bool WidgetsALaVista { get { return todos.Any(e => e.widgets.Any(w => !w.Tapado)); } }

        // Al soltar un widget en otra pantalla, se queda en ella.
        public static Escritorio En(POINT p) { return todos.FirstOrDefault(e => p.X >= e.mon.Area.L && p.X < e.mon.Area.R && p.Y >= e.mon.Area.T && p.Y < e.mon.Area.B); }
        public string Clave { get { return ClaveDe(mon); } }
        public IEnumerable<Rect> Ocupado(Widget menos) { return widgets.Where(v => v.W != menos).Select(v => v.Zona); }
        public static Escritorio Principal { get { return todos.FirstOrDefault(e => e.mon.Principal) ?? todos.FirstOrDefault(); } }
        public void Senalar(Rect? q) { muestra.Huecos = q == null ? new List<Rect>() : new List<Rect> { q.Value }; muestra.Radio = q == null ? 14 : 24; muestra.InvalidateVisual(); }


        // Los huecos donde caerá cada icono. El grupo que sigue al mouse va aparte, en Sombra.
        // Va en una capa aparte para no redibujar todo el escritorio en cada movimiento.
        class Muestra : FrameworkElement
        {
            public List<Rect> Huecos = new List<Rect>();
            public double Radio = 14;
            static readonly Brush Relleno = Quieto(Color.FromArgb(38, 255, 255, 255));
            static readonly Pen Borde = new Pen(Quieto(Color.FromArgb(150, 255, 255, 255)), 1.4);
            static Brush Quieto(Color c) { SolidColorBrush b = new SolidColorBrush(c); b.Freeze(); return b; }

            public Muestra() { IsHitTestVisible = false; }

            public void Limpiar()
            {
                Sombra.Ocultar();
                if (Huecos.Count == 0) return;
                Huecos.Clear();
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext g)
            {
                foreach (Rect q in Huecos) g.DrawRoundedRectangle(Relleno, Borde, q, Radio, Radio);
            }
        }

        // ---------------- Superficie ----------------
        class Lienzo : FrameworkElement
        {
            readonly Escritorio d;
            readonly List<Elem> mios = new List<Elem>();
            readonly Dictionary<Elem, int[]> sitio = new Dictionary<Elem, int[]>(); // columna (desde la derecha), fila
            readonly HashSet<Elem> sel = new HashSet<Elem>();
            readonly double dpi;
            double k = 1; // se encoge si no caben todos los iconos
            double CW { get { return 104 * k; } }
            double CH { get { return 112 * k; } }
            Elem encima, destino;
            Point inicio, ahora;
            bool pulsado, banda, solo, editando;

            public Lienzo(Escritorio e)
            {
                d = e;
                dpi = e.mon.Escala;
                Focusable = true;
                FocusVisualStyle = null;
                AllowDrop = true;
                SizeChanged += delegate { PonerWidgets(null); };
                Estilo.Cambio += Retema;
                Carpetas.Cambio += Retema;
            }

            public void Soltar() { Estilo.Cambio -= Retema; Carpetas.Cambio -= Retema; }
            void Retema() { foreach (Elem e in mios) { e.Pedido = false; e.ClaveTexto = null; } InvalidateVisual(); }
            string Pantalla { get { return d.mon.Principal ? "P" : d.mon.Area.L + "," + d.mon.Area.T; } }
            int Cols { get { return Math.Max(1, (int)((ActualWidth - 16) / CW)); } }
            int Filas { get { return Math.Max(1, (int)((ActualHeight - 16) / CH)); } }

            public void Repartir()
            {
                if (ActualWidth < 10) return;
                mios.Clear();
                sitio.Clear();
                if (Config.Actual.OcultarIconos) { sel.Clear(); encima = null; InvalidateVisual(); return; }
                HashSet<string> pantallas = new HashSet<string>(todos.Select(x => x.lienzo.Pantalla));
                HashSet<int> usadas = new HashSet<int>();
                List<Elem> libres = new List<Elem>();
                int aqui2 = elems.Count(e =>
                {
                    string z;
                    string[] v = Config.Actual.Lugares.TryGetValue(e.Ruta, out z) ? z.Split('|') : null;
                    return v != null && pantallas.Contains(v[0]) ? v[0] == Pantalla : d.mon.Principal;
                });
                double antes = k;
                foreach (double x in new[] { 1, .88, .78, .68, .6, .52 }) { k = x; Tapar(); if (Cols * Filas - tapadas.Count >= aqui2) break; }
                if (k != antes) foreach (Elem e in elems) e.Pedido = false; // iconos a su nuevo tamaño
                foreach (Elem e in elems)
                {
                    string p;
                    string[] q = Config.Actual.Lugares.TryGetValue(e.Ruta, out p) ? p.Split('|') : null;
                    bool aqui = q != null && pantallas.Contains(q[0]) ? q[0] == Pantalla : d.mon.Principal;
                    if (!aqui) continue;
                    mios.Add(e);
                    int c, f;
                    if (q != null && q.Length == 3 && q[0] == Pantalla && int.TryParse(q[1], out c) && int.TryParse(q[2], out f) && c < Cols && f < Filas && !tapadas.Contains(c * 1000 + f) && usadas.Add(c * 1000 + f)) sitio[e] = new[] { c, f };
                    else libres.Add(e);
                }
                // Lo nuevo ocupa huecos desde arriba a la derecha, como en Mac.
                libres.Sort(delegate(Elem a, Elem b) { return a.Carpeta != b.Carpeta ? (a.Carpeta ? -1 : 1) : Nativo.StrCmpLogicalW(a.Nombre, b.Nombre); });
                int n = 0;
                usadas.UnionWith(tapadas);
                foreach (Elem e in libres)
                {
                    while (n < Cols * Filas && usadas.Contains(n / Filas * 1000 + n % Filas)) n++;
                    if (n >= Cols * Filas) break;
                    usadas.Add(n / Filas * 1000 + n % Filas);
                    sitio[e] = new[] { n / Filas, n % Filas };
                }
                sel.RemoveWhere(e => !sitio.ContainsKey(e));
                InvalidateVisual();
            }

            // Celdas que quedan debajo de un widget: los iconos se corren a otro hueco.
            readonly HashSet<int> tapadas = new HashSet<int>();
            void Tapar()
            {
                tapadas.Clear();
                foreach (Rect z in d.Ocupado(null))
                    for (int i = 0; i < Cols; i++)
                        for (int j = 0; j < Filas; j++)
                        {
                            Rect q = Celda(new[] { i, j });
                            if (z.IntersectsWith(new Rect(q.X + 14 * k, q.Y + 6 * k, q.Width - 28 * k, q.Height - 16 * k))) tapadas.Add(i * 1000 + j);
                        }
            }

            void Ordenar(Comparison<Elem> orden)
            {
                foreach (Elem e in mios) Config.Actual.Lugares.Remove(e.Ruta);
                List<Elem> l = mios.ToList();
                l.Sort(delegate(Elem a, Elem b) { return a.Carpeta != b.Carpeta ? (a.Carpeta ? -1 : 1) : orden(a, b); });
                for (int i = 0, z = 0; i < l.Count && z < Cols * Filas; z++)
                {
                    if (tapadas.Contains(z / Filas * 1000 + z % Filas)) continue;
                    Config.Actual.Lugares[l[i++].Ruta] = Pantalla + "|" + z / Filas + "|" + z % Filas;
                }
                Config.Actual.Guardar();
                Repartir();
            }

            Rect RectDe(Elem e) { int[] s = sitio[e]; return new Rect(ActualWidth - 8 - (s[0] + 1) * CW, 8 + s[1] * CH, CW, CH); }

            Elem En(Point p)
            {
                foreach (Elem e in mios)
                {
                    if (!sitio.ContainsKey(e)) continue;
                    Rect r = RectDe(e);
                    if (p.X > r.X + 12 * k && p.X < r.Right - 12 * k && p.Y > r.Y + 2 && p.Y < r.Bottom - 6) return e;
                }
                return null;
            }

            static string Visible(Elem e)
            {
                string x = Path.GetExtension(e.Nombre).ToLowerInvariant();
                return !e.Carpeta && (x == ".lnk" || x == ".url") ? Path.GetFileNameWithoutExtension(e.Nombre) : e.Nombre;
            }

            void Pedir(Elem e)
            {
                if (e.Pedido) return;
                e.Pedido = true;
                string x = Path.GetExtension(e.Nombre).ToLowerInvariant();
                int px = (int)Math.Round(62 * k * dpi);
                Action<ImageSource> listo = delegate(ImageSource s) { e.Icono = s; InvalidateVisual(); };
                if (!e.Carpeta && (x == ".lnk" || x == ".exe" || x == ".url" || x == ".appref-ms")) Iconos.Pedir(e.Ruta, px, listo);
                else Iconos.PedirArchivo(e.Carpeta ? Carpetas.Icono(e.Ruta) : e.Ruta, e.Carpeta ? Carpetas.Icono(e.Ruta) : e.Ruta + e.Fecha.Ticks, px, !e.Carpeta, listo);
            }

            protected override void OnRender(DrawingContext g)
            {
                g.DrawRectangle(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), null, new Rect(RenderSize)); // recibe el mouse
                foreach (Elem e in mios)
                {
                    if (!sitio.ContainsKey(e)) continue;
                    Pedir(e);
                    Rect r = RectDe(e);
                    double cx = Math.Round(r.X + r.Width / 2);
                    bool va = arrastrados != null && forma != null && forma.ContainsKey(e), s = sel.Contains(e) && !va;
                    if (va) g.PushOpacity(.28);
                    Rect caja = new Rect(cx - 39 * k, r.Y + 2, 78 * k, 72 * k);
                    if (destino == e) g.DrawRoundedRectangle(Estilo.Seleccion, null, caja, 14, 14);
                    else if (s || encima == e) g.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(s ? 70 : 36), 255, 255, 255)), null, caja, 14, 14);
                    if (e.Icono != null)
                    {
                        double t2 = 62 * k, f = t2 / Math.Max(e.Icono.Width, e.Icono.Height), w = e.Icono.Width * f, h = e.Icono.Height * f;
                        g.DrawImage(e.Icono, new Rect(Math.Round(cx - w / 2), Math.Round(r.Y + 7 * k + (t2 - h) / 2), w, h));
                    }
                    if (e.ClaveTexto != "d" + k) { e.Texto = Formato(Visible(e), Brushes.White); e.Sombra = Formato(Visible(e), Oscura); e.ClaveTexto = "d" + k; }
                    Point t = new Point(r.X + 2, r.Y + 77 * k);
                    if (s) { double w = Math.Min(CW - 2, e.Texto.Width + 12); g.DrawRoundedRectangle(Estilo.Seleccion, null, new Rect(cx - w / 2, t.Y - 1, w, e.Texto.Height + 3), 6, 6); }
                    else
                    {
                        FormattedText sombra = e.Sombra; // legible sobre cualquier fondo
                        g.DrawText(sombra, new Point(t.X, t.Y + 1));
                        g.DrawText(sombra, new Point(t.X + .7, t.Y + .5));
                        g.DrawText(sombra, new Point(t.X - .7, t.Y + .5));
                    }
                    g.DrawText(e.Texto, t);
                    if (va) g.Pop();
                }
            }

            static readonly Brush Oscura = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
            double Letra { get { return k > .9 ? 12.5 : k > .7 ? 11.5 : 10.5; } }
            FormattedText Formato(string s, Brush b)
            {
#pragma warning disable 618
                FormattedText t = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Estilo.Fuente, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal), Letra, b)
                { MaxTextWidth = CW - 4, MaxLineCount = 2, TextAlignment = TextAlignment.Center, Trimming = TextTrimming.None };
#pragma warning restore 618
                t.MaxLineCount = 3;
                bool larga = t.Height > 2.5 * Letra * Estilo.Fuente.LineSpacing;
                t.MaxLineCount = 2;
                if (larga) t.Trimming = TextTrimming.CharacterEllipsis;
                return t;
            }

            // ---- Mouse ----
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs a)
            {
                Focus();
                inicio = ahora = a.GetPosition(this);
                Elem e = En(inicio);
                foreach (Escritorio o in todos) if (o != d && o.lienzo.sel.Count > 0) { o.lienzo.sel.Clear(); o.lienzo.InvalidateVisual(); }
                if (a.ClickCount == 2) { if (e != null) Abrir(e); return; }
                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                pulsado = true;
                solo = false;
                if (e == null) { if (!ctrl) sel.Clear(); banda = true; CaptureMouse(); }
                else if (ctrl) { if (!sel.Remove(e)) sel.Add(e); }
                else if (sel.Contains(e)) solo = true;
                else { sel.Clear(); sel.Add(e); }
                InvalidateVisual();
            }

            [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);

            protected override void OnMouseMove(MouseEventArgs a)
            {
                Point p = a.GetPosition(this);
                if (banda)
                {
                    ahora = p;
                    Rect q = new Rect(inicio, ahora);
                    Banda.Mostrar(d, q);
                    // Solo se redibuja el escritorio si cambia lo seleccionado.
                    HashSet<Elem> n2 = new HashSet<Elem>(sitio.Keys.Where(x => { Rect r = RectDe(x); return new Rect(r.X + 18 * k, r.Y + 6, r.Width - 36 * k, 88 * k).IntersectsWith(q); }));
                    if (n2.SetEquals(sel)) return;
                    sel.Clear();
                    sel.UnionWith(n2);
                    InvalidateVisual();
                    return;
                }
                if (pulsado && a.LeftButton == MouseButtonState.Pressed && (p - inicio).Length > 6 && sel.Count > 0)
                {
                    pulsado = solo = false;
                    // El grupo conserva su forma: se guarda dónde está cada icono respecto al que se agarró.
                    Elem asido = En(inicio) ?? sel.First();
                    if (!sitio.ContainsKey(asido)) return;
                    arrastrados = sel.Where(x => sitio.ContainsKey(x)).OrderBy(x => x == asido ? 0 : 1).ToArray();
                    int[] o0 = sitio[asido];
                    forma = arrastrados.ToDictionary(x => x, x => new[] { sitio[x][0] - o0[0], sitio[x][1] - o0[1] });
                    dentro = inicio - RectDe(asido).TopLeft;
                    encima = null;
                    InvalidateVisual();
                    StringCollection c = new StringCollection();
                    c.AddRange(arrastrados.Select(x => x.Ruta).ToArray());
                    DataObject o = new DataObject();
                    o.SetFileDropList(c);
                    // Seguro: si el botón ya se soltó y nadie avisó, un movimiento mínimo del mouse termina el arrastre.
                    DispatcherTimer seguro = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(60) };
                    int sueltos = 0;
                    seguro.Tick += delegate { if (Nativo.GetAsyncKeyState(1) < 0 || Nativo.GetAsyncKeyState(2) < 0) sueltos = 0; else if (++sueltos >= 2) { int s1 = sueltos % 2 == 0 ? 1 : -1; mouse_event(1, s1, 0, 0, IntPtr.Zero); } };
                    seguro.Start();
                    try { DragDrop.DoDragDrop(this, o, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); }
                    finally { seguro.Stop(); arrastrados = null; forma = null; foreach (Escritorio x in todos) { x.muestra.Limpiar(); x.lienzo.plan = null; x.lienzo.InvalidateVisual(); } }
                    return;
                }
                Elem n = En(p);
                if (n != encima) { encima = n; InvalidateVisual(); }
            }

            protected override void OnLostMouseCapture(MouseEventArgs a) { if (banda) { banda = false; pulsado = false; } Banda.Ocultar(); }

            protected override void OnMouseLeave(MouseEventArgs a) { if (encima != null) { encima = null; InvalidateVisual(); } }

            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs a)
            {
                if (banda) { banda = false; Banda.Ocultar(); ReleaseMouseCapture(); }
                else if (solo) { Elem e = En(a.GetPosition(this)); sel.Clear(); if (e != null) sel.Add(e); }
                pulsado = solo = false;
                InvalidateVisual();
            }

            protected override void OnDragOver(DragEventArgs a)
            {
                a.Handled = true;
                Elem e = En(a.GetPosition(this));
                Elem n = e != null && e.Carpeta && (arrastrados == null || !arrastrados.Contains(e)) ? e : null;
                if (n != destino) { destino = n; InvalidateVisual(); }
                Anticipar(a.GetPosition(this), n != null, a.Data);
                a.Effects = arrastrados != null && n == null ? DragDropEffects.Move & a.AllowedEffects : ListaArchivos.Efecto(a, n != null ? n.Ruta : Mio);
            }

            protected override void OnDragLeave(DragEventArgs a) { destino = null; plan = null; celda = -1; d.muestra.Limpiar(); InvalidateVisual(); }

            Dictionary<string, int[]> plan; // dónde quedaría cada cosa si se soltara ahora
            int celda = -1;
            Point ultimo;

            int[] CeldaEn(Point p) { return new[] { Math.Max(0, Math.Min(Cols - 1, (int)((ActualWidth - 8 - p.X) / CW))), Math.Max(0, Math.Min(Filas - 1, (int)((p.Y - 8) / CH))) }; }

            void Anticipar(Point p, bool enCarpeta, IDataObject datos)
            {
                if (p == ultimo && plan != null) return; // este aviso se repite aunque el mouse esté quieto
                ultimo = p;
                int[] c = CeldaEn(p);
                int n = enCarpeta ? -2 : c[0] * 1000 + c[1];
                if (n != celda || plan == null)
                {
                    celda = n;
                    List<string> rutas;
                    if (arrastrados != null) rutas = arrastrados.Select(x => x.Ruta).ToList();
                    else
                    {
                        string[] fs = datos.GetData(DataFormats.FileDrop) as string[];
                        rutas = fs == null ? new List<string>() : fs.Select(x => Path.Combine(Mio, Path.GetFileName(x))).ToList();
                    }
                    plan = Planear(rutas, c);
                    d.muestra.Huecos = enCarpeta ? new List<Rect>() : plan.Values.Select(v => { Rect q = Celda(v); return new Rect(Math.Round(q.X + CW / 2 - 39 * k), q.Y + 2, 78 * k, 72 * k); }).ToList();
                    d.muestra.InvalidateVisual();
                }
                if (arrastrados == null) { Sombra.Ocultar(); return; }
                if (Sombra.Sirve(d, arrastrados, enCarpeta)) { Sombra.Mover(p); return; } // mismo dibujo: solo se mueve su ventana
                List<KeyValuePair<Rect, ImageSource>> l = new List<KeyValuePair<Rect, ImageSource>>();
                    foreach (Elem e in arrastrados.Take(60))
                    {
                        if (e.Icono == null) continue;
                        double t = (enCarpeta ? 40 : 62) * k, f = t / Math.Max(e.Icono.Width, e.Icono.Height), w = e.Icono.Width * f, h = e.Icono.Height * f;
                        // Sobre una carpeta el grupo se junta: va a entrar en ella.
                        double gx = enCarpeta ? 0 : -forma[e][0] * CW, gy = enCarpeta ? 0 : forma[e][1] * CH;
                        Vector o = -dentro; // respecto al mouse
                        l.Add(new KeyValuePair<Rect, ImageSource>(new Rect(o.X + gx + (CW - w) / 2, o.Y + gy + 7 * k + (t - h) / 2, w, h), e.Icono));
                    }
                Sombra.Dibujar(d, arrastrados, enCarpeta, l, p);
            }

            Rect Celda(int[] v) { return new Rect(ActualWidth - 8 - (v[0] + 1) * CW, 8 + v[1] * CH, CW, CH); }

            // Reparte las cosas alrededor de la celda c. Un grupo mantiene su forma; si algo choca
            // con un icono que no se mueve, toma el hueco libre más cercano.
            Dictionary<string, int[]> Planear(List<string> rutas, int[] c)
            {
                HashSet<string> mias = new HashSet<string>(rutas);
                HashSet<int> ocupadas = new HashSet<int>(sitio.Where(x => !mias.Contains(x.Key.Ruta)).Select(x => x.Value[0] * 1000 + x.Value[1]));
                ocupadas.UnionWith(tapadas);
                Dictionary<string, int[]> quiero = new Dictionary<string, int[]>();
                if (arrastrados != null && forma != null)
                {
                    // Si el grupo se sale por un borde, se corre entero hacia dentro.
                    int a0 = forma.Values.Min(v => v[0]), a1 = forma.Values.Max(v => v[0]), b0 = forma.Values.Min(v => v[1]), b1 = forma.Values.Max(v => v[1]);
                    int x = Math.Max(-a0, Math.Min(Cols - 1 - a1, c[0])), y = Math.Max(-b0, Math.Min(Filas - 1 - b1, c[1]));
                    foreach (Elem e in arrastrados) quiero[e.Ruta] = new[] { Math.Max(0, Math.Min(Cols - 1, x + forma[e][0])), Math.Max(0, Math.Min(Filas - 1, y + forma[e][1])) };
                }
                else
                    for (int i = 0; i < rutas.Count; i++) { int z = c[0] * Filas + c[1] + i; quiero[rutas[i]] = new[] { Math.Min(Cols - 1, z / Filas), z % Filas }; }

                Dictionary<string, int[]> r = new Dictionary<string, int[]>();
                List<string> faltan = new List<string>();
                foreach (KeyValuePair<string, int[]> q in quiero) // primero, los que caben justo donde toca
                    if (ocupadas.Add(q.Value[0] * 1000 + q.Value[1])) r[q.Key] = q.Value; else faltan.Add(q.Key);
                foreach (string f in faltan)
                {
                    int[] v = quiero[f], mejor = null;
                    double dist = double.MaxValue;
                    for (int i = 0; i < Cols; i++)
                        for (int j = 0; j < Filas; j++)
                        {
                            double m = (i - v[0]) * (i - v[0]) + (j - v[1]) * (j - v[1]);
                            if (m < dist && !ocupadas.Contains(i * 1000 + j)) { dist = m; mejor = new[] { i, j }; }
                        }
                    if (mejor == null) continue;
                    ocupadas.Add(mejor[0] * 1000 + mejor[1]);
                    r[f] = mejor;
                }
                return r;
            }

            protected override void OnDrop(DragEventArgs a)
            {
                a.Handled = true;
                Point p = a.GetPosition(this);
                Elem n = destino;
                destino = null;
                InvalidateVisual();
                string[] fs = a.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs == null) return;
                d.muestra.Limpiar();
                plan = null;
                celda = -1;
                int[] c = CeldaEn(p);
                if (n == null && arrastrados != null) { Colocar(arrastrados.Select(x => x.Ruta).ToList(), c); a.Effects = DragDropEffects.None; return; }
                string donde = n != null ? n.Ruta : Mio;
                DragDropEffects ef = ListaArchivos.Efecto(a, donde);
                a.Effects = DragDropEffects.None; // quien mueve es el programa, no el origen
                if (n == null) Colocar(fs.Select(x => Path.Combine(Mio, Path.GetFileName(x))).ToList(), c);
                Dispatcher.BeginInvoke(new Action(delegate { Acciones.Transferir(fs, donde, ef == DragDropEffects.Move, Leer); }));
            }

            // Deja los elementos donde la vista previa los mostraba.
            void Colocar(List<string> rutas, int[] c)
            {
                Dictionary<string, int[]> r = Planear(rutas, c);
                // Los demás quedan fijos donde están, para que no se corran.
                foreach (KeyValuePair<Elem, int[]> x in sitio) Config.Actual.Lugares[x.Key.Ruta] = Pantalla + "|" + x.Value[0] + "|" + x.Value[1];
                foreach (KeyValuePair<string, int[]> x in r) Config.Actual.Lugares[x.Key] = Pantalla + "|" + x.Value[0] + "|" + x.Value[1];
                Config.Actual.Guardar();
                foreach (Escritorio e in todos) e.lienzo.Repartir();
            }

            // ---- Acciones ----
            static void Abrir(Elem e) { Aplicaciones.Abrir(null, e.Ruta, false); }
            string[] Rutas { get { return sel.Select(e => e.Ruta).ToArray(); } }

            void Renombrar()
            {
                if (sel.Count != 1 || editando) return;
                Elem e = sel.First();
                Rect r = RectDe(e);
                editando = true;
                string ext = Visible(e) != e.Nombre ? Path.GetExtension(e.Nombre) : "";
                TextBox t = new TextBox
                {
                    Text = Visible(e), FontSize = Letra, FontFamily = Estilo.Fuente, Background = Estilo.Fondo, Foreground = Estilo.Texto, BorderBrush = Estilo.Acento, BorderThickness = new Thickness(2), SelectionBrush = Estilo.Acento, CaretBrush = Estilo.Texto,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, TextAlignment = TextAlignment.Center, Width = CW + 16, Margin = new Thickness(Math.Max(0, r.X - 8), r.Y + 74 * k, 0, 0)
                };
                d.raiz.Children.Add(t);
                Action<bool> fin = delegate(bool si)
                {
                    if (!editando) return;
                    editando = false;
                    d.raiz.Children.Remove(t);
                    Focus();
                    if (si && t.Text.Trim().Length > 0) Acciones.Renombrar(e.Ruta, e.Carpeta, t.Text.Trim() + ext);
                };
                t.PreviewKeyDown += delegate(object s, KeyEventArgs te) { if (te.Key == Key.Enter) { te.Handled = true; fin(true); } else if (te.Key == Key.Escape) { te.Handled = true; fin(false); } };
                t.LostKeyboardFocus += delegate { fin(true); };
                t.Focus();
                int punto = e.Carpeta || ext.Length > 0 ? -1 : t.Text.LastIndexOf('.');
                t.Select(0, punto > 0 ? punto : t.Text.Length);
            }

            void NuevaCarpeta(Point p)
            {
                string r = Acciones.CarpetaNueva(Mio);
                if (r == null) return;
                Colocar(new List<string> { r }, CeldaEn(p));
                refresco.Stop();
                Leer();
                sel.Clear();
                Elem e = mios.FirstOrDefault(x => x.Ruta == r);
                if (e == null) return;
                sel.Add(e);
                InvalidateVisual();
                d.Activate();
                Renombrar();
            }

            protected override void OnMouseRightButtonUp(MouseButtonEventArgs a)
            {
                Focus();
                Point p = a.GetPosition(this);
                Elem e = En(p);
                if (e == null) sel.Clear();
                else if (!sel.Contains(e)) { sel.Clear(); sel.Add(e); }
                InvalidateVisual();
                List<Opcion> l = new List<Opcion>();
                if (e != null)
                {
                    l.Add(new Opcion { Texto = "Abrir", Accion = delegate { foreach (Elem x in sel.Take(15).ToList()) Abrir(x); } });
                    if (!e.Carpeta) l.Add(new Opcion { Texto = "Mostrar en la carpeta", Accion = delegate { string t = Aplicaciones.DestinoDe(e.Ruta); Programa.Mostrar(t != null && (File.Exists(t) || Directory.Exists(t)) ? t : e.Ruta); } });
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = "Cortar", Accion = delegate { Acciones.Copiar(Rutas, true); } });
                    l.Add(new Opcion { Texto = "Copiar", Accion = delegate { Acciones.Copiar(Rutas, false); } });
                    if (sel.Count == 1) l.Add(new Opcion { Texto = "Cambiar nombre", Accion = delegate { d.Activate(); Renombrar(); } });
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = "Quitar de este escritorio", Accion = delegate { Quitar(Rutas); } });
                    l.Add(new Opcion { Texto = sel.Count == 1 ? "Eliminar el archivo…" : "Eliminar los archivos…", Accion = PreguntarBorrar });
                    if (sel.Any(x => x.Carpeta)) { string[] cs = sel.Where(x => x.Carpeta).Select(x => x.Ruta).ToArray(); l.Add(Opcion.Linea); l.Add(Opcion.Colores(Carpetas.De(cs[0]), delegate(int i) { Carpetas.Poner(cs, i); })); }
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = "Mantener en el dock", Accion = delegate { Programa.Fijar(Dock.DesdeArchivo(e.Ruta)); } });
                    l.Add(new Opcion { Texto = "Información", Accion = delegate { Informacion.Mostrar(e.Ruta); } });
                    l.Add(new Opcion { Texto = "Más opciones de Windows…", Accion = delegate { MenuNativo.Mostrar(d.Handle, Rutas); } });
                }
                else
                {
                    bool hay = false;
                    try { hay = Clipboard.ContainsFileDropList(); } catch { }
                    bool limpio = Config.Actual.OcultarIconos;
                    l.Add(new Opcion { Texto = limpio ? "Mostrar iconos" : "Ocultar iconos", Accion = delegate { Config.Actual.OcultarIconos = !limpio; Config.Actual.Guardar(); foreach (Escritorio x in todos) x.lienzo.Repartir(); } });
                    if (Config.Actual.Quitados.Count > 0) l.Add(new Opcion { Texto = "Iconos quitados (" + Config.Actual.Quitados.Count + ")…", Accion = MenuQuitados });
                    if (!limpio) l.Add(new Opcion { Texto = "Nueva carpeta", Accion = delegate { NuevaCarpeta(p); } });
                    if (hay) l.Add(new Opcion { Texto = "Pegar", Accion = delegate { Acciones.Pegar(Mio, Leer); } });
                    if (!limpio)
                    {
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = "Ordenar por nombre", Accion = delegate { Ordenar((x, y) => Nativo.StrCmpLogicalW(x.Nombre, y.Nombre)); } });
                    l.Add(new Opcion { Texto = "Ordenar por fecha", Accion = delegate { Ordenar((x, y) => y.Fecha.CompareTo(x.Fecha)); } });
                    l.Add(new Opcion { Texto = "Ordenar por tipo", Accion = delegate { Ordenar((x, y) => { int r = string.Compare(Path.GetExtension(x.Nombre), Path.GetExtension(y.Nombre), StringComparison.OrdinalIgnoreCase); return r != 0 ? r : Nativo.StrCmpLogicalW(x.Nombre, y.Nombre); }); } });
                    }
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = "Widgets…", Accion = Galeria.Abrir });
                    l.Add(new Opcion { Texto = "Cambiar fondo…", Accion = Ajustes.Abrir });
                    l.Add(new Opcion { Texto = "Resolución y pantallas", Accion = delegate { Aplicaciones.Abrir(null, "ms-settings:display", false); } });
                    l.Add(new Opcion { Texto = "Abrir en Archivos", Accion = delegate { Programa.AbrirPropia("dm:archivos", Mio); } });
                }
                POINT c;
                Nativo.GetCursorPos(out c);
                Menu.Mostrar(l, c.X, c.Y, false);
            }

            // Quitar el icono de aquí y borrar el archivo son cosas distintas: se dice claro cuál es cuál.
            void PreguntarBorrar()
            {
                string[] rs = Rutas;
                if (rs.Length == 0) return;
                int n = Dialogo.Elegir(rs.Length == 1 ? "¿Qué hago con «" + Visible(sel.First()) + "»?" : "¿Qué hago con estos " + rs.Length + " elementos?",
                    "Quitar solo lo esconde aquí: el archivo sigue en el escritorio de Windows.\nMover a la papelera borra el archivo real.", "Quitar de este escritorio", "Mover a la papelera", "Cancelar");
                if (n == 0) Quitar(rs);
                else if (n == 1) Acciones.Borrar(rs, false, Leer);
            }

            protected override void OnKeyDown(KeyEventArgs a)
            {
                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, may = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                a.Handled = true;
                if (a.Key == Key.F2) Renombrar();
                else if (a.Key == Key.F5) Leer();
                else if (a.Key == Key.Enter) foreach (Elem e in sel.Take(15).ToList()) Abrir(e);
                else if (a.Key == Key.Delete && sel.Count > 0)
                {
                    if (!may) PreguntarBorrar();
                    else if (Dialogo.Preguntar(sel.Count == 1 ? "¿Eliminar «" + Visible(sel.First()) + "»?" : "¿Eliminar " + sel.Count + " elementos?", "No pasará por la papelera y no se podrá deshacer.", "Eliminar", "Cancelar")) Acciones.Borrar(Rutas, true, Leer);
                }
                else if (ctrl && a.Key == Key.C) Acciones.Copiar(Rutas, false);
                else if (ctrl && a.Key == Key.X) Acciones.Copiar(Rutas, true);
                else if (ctrl && a.Key == Key.V) Acciones.Pegar(Mio, Leer);
                else if (ctrl && a.Key == Key.A) { foreach (Elem e in sitio.Keys) sel.Add(e); InvalidateVisual(); }
                else if (a.Key == Key.Escape) { sel.Clear(); InvalidateVisual(); }
                else if (a.Key == Key.Left || a.Key == Key.Right || a.Key == Key.Up || a.Key == Key.Down)
                {
                    if (sitio.Count == 0) return;
                    Elem e = sel.FirstOrDefault() ?? sitio.OrderBy(x => x.Value[0]).ThenBy(x => x.Value[1]).First().Key;
                    int[] s = sitio[e];
                    int dx = a.Key == Key.Left ? 1 : a.Key == Key.Right ? -1 : 0, dy = a.Key == Key.Down ? 1 : a.Key == Key.Up ? -1 : 0;
                    Elem n = sel.Count == 0 ? e : sitio.Where(x => dx != 0 ? Math.Sign(x.Value[0] - s[0]) == dx : Math.Sign(x.Value[1] - s[1]) == dy && x.Value[0] == s[0])
                        .OrderBy(x => Math.Abs(x.Value[0] - s[0]) * (dx != 0 ? 1 : 9) + Math.Abs(x.Value[1] - s[1]) * (dy != 0 ? 1 : 3)).Select(x => x.Key).FirstOrDefault();
                    if (n != null) { sel.Clear(); sel.Add(n); InvalidateVisual(); }
                }
                else a.Handled = false;
            }
        }
    }

    // Los iconos que siguen al mouse al arrastrar. Es una ventana que se dibuja una vez y se mueve.
    class Sombra : VentanaBase
    {
        static Sombra una;
        readonly Dibujo dibujo = new Dibujo();
        Escritorio donde;
        object grupo;
        bool junto;
        Rect caja;

        class Dibujo : FrameworkElement
        {
            public List<KeyValuePair<Rect, ImageSource>> Iconos = new List<KeyValuePair<Rect, ImageSource>>();
            public Point Origen;
            protected override void OnRender(DrawingContext g)
            {
                g.PushTransform(new TranslateTransform(-Origen.X, -Origen.Y));
                g.PushOpacity(.82);
                foreach (KeyValuePair<Rect, ImageSource> i in Iconos) g.DrawImage(i.Value, i.Key);
                g.Pop();
                g.Pop();
            }
        }

        Sombra() : base(true, true) { Topmost = true; IsHitTestVisible = false; Content = dibujo; Title = "Arrastre"; }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Nativo.SetWindowLong(Handle, Nativo.GWL_EXSTYLE, Nativo.GetWindowLong(Handle, Nativo.GWL_EXSTYLE) | 0x20); // el mouse la atraviesa
        }

        protected override IntPtr Mensajes(IntPtr h, int m, IntPtr w, IntPtr l, ref bool listo)
        {
            if (m == 0x84) { listo = true; return new IntPtr(-1); } // como si no estuviera: lo de debajo recibe el mouse
            return base.Mensajes(h, m, w, l, ref listo);
        }

        public static bool Sirve(Escritorio d, object grupo, bool junto) { return una != null && una.IsVisible && una.donde == d && una.grupo == grupo && una.junto == junto; }

        public static void Dibujar(Escritorio d, object grupo, bool junto, List<KeyValuePair<Rect, ImageSource>> l, Point p)
        {
            if (l.Count == 0) { Ocultar(); return; }
            if (una == null) una = new Sombra();
            una.donde = d; una.grupo = grupo; una.junto = junto;
            Rect c = l[0].Key;
            foreach (KeyValuePair<Rect, ImageSource> i in l) c.Union(i.Key);
            una.caja = c;
            una.dibujo.Iconos = l;
            una.dibujo.Origen = c.TopLeft;
            una.dibujo.InvalidateVisual();
            una.Poner(d.Mon, p.X + c.X, p.Y + c.Y + Barra.ALTO, Math.Ceiling(c.Width), Math.Ceiling(c.Height));
            if (!una.IsVisible) una.Show();
            Mover(p);
        }

        public static void Mover(Point p)
        {
            double e = una.donde.Mon.Escala;
            Nativo.SetWindowPos(una.Handle, IntPtr.Zero, una.donde.Mon.Area.L + (int)Math.Round((p.X + una.caja.X) * e), una.donde.Mon.Area.T + (int)Math.Round((p.Y + una.caja.Y + Barra.ALTO) * e), 0, 0, Nativo.SWP_NOSIZE | Nativo.SWP_NOZORDER | Nativo.SWP_NOACTIVATE);
        }

        public static void Ocultar() { if (una != null && una.IsVisible) una.Hide(); }
    }

    // El rectángulo de selección. Ventana sencilla de Windows, de un color y semitransparente: cambiarla
    // de tamaño casi no cuesta, mientras que pintarla en el escritorio obligaba a recomponer toda la pantalla.
    static class Banda
    {
        delegate IntPtr Proceso(IntPtr h, uint m, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CLASE { public int cb; public uint estilo; public IntPtr proc; public int x1, x2; public IntPtr inst, icono, cursor, fondo; public string menu, nombre; public IntPtr chico; }
        [StructLayout(LayoutKind.Sequential)] struct PINTURA { public IntPtr dc; public int borrar; public RECT r; public int a, b; public long c, d, e, f; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassExW(ref CLASE c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string c, string t, uint s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr d);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint c, byte a, uint f);
        [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out PINTURA p);
        [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref PINTURA p);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, ref RECT r, IntPtr b);
        [DllImport("user32.dll")] static extern int FrameRect(IntPtr dc, ref RECT r, IntPtr b);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint c);

        static IntPtr h, relleno, borde;
        static Proceso proc; // referencia viva
        static bool visible;

        static IntPtr Proc(IntPtr v, uint m, IntPtr w, IntPtr l)
        {
            if (m == 0x14) return new IntPtr(1); // se pinta todo de una vez: no parpadea
            if (m == 0x0F)
            {
                PINTURA p;
                RECT r;
                IntPtr dc = BeginPaint(v, out p);
                GetClientRect(v, out r);
                FillRect(dc, ref r, relleno);
                FrameRect(dc, ref r, borde);
                EndPaint(v, ref p);
                return IntPtr.Zero;
            }
            return DefWindowProcW(v, m, w, l);
        }

        static bool Crear()
        {
            if (h != IntPtr.Zero && Nativo.IsWindow(h)) return true;
            if (proc == null)
            {
                proc = Proc;
                Color c = Estilo.ColorAcento;
                relleno = CreateSolidBrush((uint)(c.R | c.G << 8 | c.B << 16));
                borde = CreateSolidBrush(0xFFFFFF);
                CLASE k = new CLASE { nombre = "EscritorioDM.Banda", estilo = 3, proc = Marshal.GetFunctionPointerForDelegate(proc), inst = Nativo.GetModuleHandle(null) };
                k.cb = Marshal.SizeOf(typeof(CLASE));
                RegisterClassExW(ref k);
            }
            // por capas + atravesable + sin foco + fuera de Alt+Tab
            h = CreateWindowExW(0x080800A0, "EscritorioDM.Banda", "", 0x80000000, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, Nativo.GetModuleHandle(null), IntPtr.Zero);
            if (h == IntPtr.Zero) return false;
            SetLayeredWindowAttributes(h, 0, 92, 2);
            int redondo = 3; // esquinas pequeñas en Windows 11
            Nativo.DwmSetWindowAttribute(h, 33, ref redondo, 4);
            return true;
        }

        public static void Mostrar(Escritorio d, Rect q)
        {
            q.Intersect(new Rect(d.Espacio));
            if (q.IsEmpty || q.Width < 2 || q.Height < 2 || !Crear()) { Ocultar(); return; }
            double e = d.Mon.Escala;
            uint f = Nativo.SWP_NOACTIVATE;
            IntPtr tras = IntPtr.Zero;
            if (visible) f |= Nativo.SWP_NOZORDER;
            else
            {
                // Justo encima del escritorio: no tapa las ventanas abiertas.
                f |= 0x40;
                tras = d.AlFrente ? Nativo.TOPMOST : Nativo.GetWindow(d.Handle, 3);
                // Desde la segunda vez ya está ahí. Pedirle a Windows que la ponga detrás de sí misma falla y no se mostraría.
                if (tras == h) tras = Nativo.GetWindow(h, 3);
                if (!d.AlFrente && (tras == IntPtr.Zero || (Nativo.GetWindowLong(tras, Nativo.GWL_EXSTYLE) & 8) != 0)) tras = new IntPtr(-2);
            }
            int x = d.Mon.Area.L + (int)(q.X * e), y = d.Mon.Area.T + (int)((q.Y + Barra.ALTO) * e), w = Math.Max(1, (int)(q.Width * e)), a = Math.Max(1, (int)(q.Height * e));
            // Si la ventana de referencia se cerró justo ahora, se muestra igual, sin cambiar el orden.
            if (!Nativo.SetWindowPos(h, tras, x, y, w, a, f)) Nativo.SetWindowPos(h, IntPtr.Zero, x, y, w, a, f | Nativo.SWP_NOZORDER);
            visible = true;
        }

        public static void Ocultar()
        {
            if (!visible) return;
            visible = false;
            // Cada rectángulo estrena ventana: así siempre nace encima del escritorio, aunque este haya cambiado de sitio.
            DestroyWindow(h);
            h = IntPtr.Zero;
        }
    }
}
