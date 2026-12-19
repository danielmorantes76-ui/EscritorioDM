// Widgets del escritorio: tarjetas de vidrio que se ponen, se quitan, se mueven y cambian de
// tamaño y color. Los datos del equipo se leen en otro hilo y solo si algún widget los necesita.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace EscritorioDM
{
    [DataContract]
    class Widget
    {
        [DataMember] public string Tipo;
        [DataMember] public int Tam;         // 0 pequeño, 1 ancho, 2 grande
        [DataMember] public int X, Y;        // en pasos de la cuadrícula
        [DataMember] public string Pantalla;
        [DataMember] public int Color;       // 0 = el propio de cada tipo; 1… = paleta
        [DataMember] public int Fondo;       // 0 vidrio, 1 con color
        [DataMember] public int Transparencia; // 0 a 100
        public bool Suelto { get { return Transparencia >= 65; } } // casi sin fondo: letra blanca con sombra
        [DataMember] public string Dato;     // disco o ciudad
        [DataMember] public string Texto;    // de la nota
    }

    class TipoWidget
    {
        public string Id, Nombre, Detalle;
        public int Color;
        public int[] Tams;

        public static readonly TipoWidget[] Todos =
        {
            new TipoWidget { Id = "sistema", Nombre = "Sistema", Detalle = "CPU, RAM, gráfica y disco juntos", Color = 0, Tams = new[] { 0, 1, 2 } },
            new TipoWidget { Id = "cpu", Nombre = "CPU", Detalle = "Uso del procesador", Color = 4, Tams = new[] { 0, 1 } },
            new TipoWidget { Id = "ram", Nombre = "RAM", Detalle = "Memoria en uso", Color = 7, Tams = new[] { 0, 1 } },
            new TipoWidget { Id = "gpu", Nombre = "Gráfica", Detalle = "Uso de la tarjeta gráfica", Color = 2, Tams = new[] { 0, 1 } },
            new TipoWidget { Id = "disco", Nombre = "Disco", Detalle = "Espacio usado y libre", Color = 0, Tams = new[] { 0, 1, 2 } },
            new TipoWidget { Id = "red", Nombre = "Red", Detalle = "Velocidad de bajada y subida", Color = 1, Tams = new[] { 0, 1 } },
            new TipoWidget { Id = "reloj", Nombre = "Reloj", Detalle = "Tu hora o la de otra ciudad", Color = 4, Tams = new[] { 0, 1, 2 } },
            new TipoWidget { Id = "fecha", Nombre = "Calendario", Detalle = "Hoy, próximos eventos y mes", Color = 5, Tams = new[] { 0, 1, 2 } },
            new TipoWidget { Id = "nota", Nombre = "Nota", Detalle = "Escribe directamente en el escritorio", Color = 3, Tams = new[] { 0, 1, 2 } },
            new TipoWidget { Id = "bateria", Nombre = "Batería", Detalle = "Carga del portátil", Color = 2, Tams = new[] { 0 } }
        };
        public static TipoWidget De(string id) { return Todos.FirstOrDefault(t => t.Id == id) ?? Todos[0]; }
        public static bool Sirve(TipoWidget t) { return t.Id != "bateria" || Medidor.HayBateria; }
    }

    // ---------------- Datos del equipo ----------------
    static class Medidor
    {
        public const int PUNTOS = 40;
        public static double Cpu, Ram, RamTotal, Bajada, Subida;
        public static double Gpu = -1; // -1: Windows no lo informa
        public static int Bateria = -1;
        public static bool Cargando;
        public static Unidad[] Discos = new Unidad[0];
        // Copia de los datos de un disco: preguntarle al disco mientras se dibuja congelaría todo si está dormido.
        public class Unidad { public string Name, VolumeLabel = ""; public long TotalSize, TotalFreeSpace; }

        static Unidad[] LeerDiscos()
        {
            List<Unidad> l = new List<Unidad>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize <= 0) continue;
                    Unidad u = new Unidad { Name = d.Name, TotalSize = d.TotalSize, TotalFreeSpace = d.TotalFreeSpace };
                    try { u.VolumeLabel = d.VolumeLabel ?? ""; } catch { }
                    l.Add(u);
                }
                catch { }
            return l.ToArray();
        }
        public static readonly Dictionary<string, List<double>> Historia = new Dictionary<string, List<double>> { { "cpu", new List<double>() }, { "ram", new List<double>() }, { "gpu", new List<double>() }, { "red", new List<double>() }, { "sube", new List<double>() } };
        public static event Action Cambio;
        static DispatcherTimer reloj;
        static int ocupado, vuelta;
        static long cpuLibre, cpuTotal, baja, sube, cuando;
        static IntPtr consulta, contador;
        static bool sinGpu, leyendoDiscos;
        static HashSet<string> quieren = new HashSet<string>();
        public static bool Galeria;

        [StructLayout(LayoutKind.Sequential)] struct MEMORIA { public int cb, carga; public ulong total, libre, a, b, c, d, e; }
        [StructLayout(LayoutKind.Sequential)] struct ENERGIA { public byte red, estado, carga, x; public int vida, llena; }
        [StructLayout(LayoutKind.Sequential)] struct VALOR { public IntPtr nombre; public uint estado; public double v; }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long libre, out long nucleo, out long usuario);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORIA m);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out ENERGIA e);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string f, IntPtr d, out IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr q, string ruta, IntPtr d, out IntPtr c);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArrayW(IntPtr c, uint f, ref int cb, out int n, IntPtr b);

        public static bool HayBateria { get { ENERGIA e; return GetSystemPowerStatus(out e) && (e.estado & 128) == 0 && e.carga <= 100; } }

        // El reloj solo corre si hay algo que medir.
        public static void Ajustar()
        {
            HashSet<string> q = new HashSet<string>(Config.Actual.Widgets.Select(w => w.Tipo).Where(t => t != "nota" && t != "reloj" && t != "fecha"));
            if (Galeria) foreach (TipoWidget t in TipoWidget.Todos) q.Add(t.Id);
            bool nuevos = q.Any(t => !quieren.Contains(t));
            quieren = q;
            if (Discos.Length == 0 && !leyendoDiscos && (q.Contains("disco") || q.Contains("sistema")))
            {
                leyendoDiscos = true;
                Dispatcher ui = Dispatcher.CurrentDispatcher;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Unidad[] l = new Unidad[0];
                    try { l = LeerDiscos(); } catch { }
                    ui.BeginInvoke(new Action(delegate { leyendoDiscos = false; if (l.Length > 0) Discos = l; if (Cambio != null) Cambio(); }), DispatcherPriority.Background);
                });
            }
            if (q.Count == 0) { if (reloj != null) reloj.Stop(); return; }
            if (reloj == null)
            {
                reloj = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
                reloj.Tick += delegate { if (!Programa.Tapado && (Galeria || Escritorio.WidgetsALaVista)) Medir(); }; // tapados, o con un juego a pantalla completa, se descansa
            }
            if (!reloj.IsEnabled) reloj.Start();
            else if (!nuevos) return;
            Medir(); // el widget recién puesto no espera a la siguiente vuelta
        }

        static void Medir()
        {
            if (Interlocked.Exchange(ref ocupado, 1) == 1) return;
            HashSet<string> q = quieren;
            Dispatcher ui = Dispatcher.CurrentDispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    bool todo = q.Contains("sistema");
                    double c = 0, r = 0, rt = 0, g = -1, b = 0, s = 0;
                    Unidad[] ds = null;
                    if (todo || q.Contains("cpu")) c = LeerCpu();
                    if (todo || q.Contains("ram")) { MEMORIA m = new MEMORIA(); m.cb = Marshal.SizeOf(typeof(MEMORIA)); if (GlobalMemoryStatusEx(ref m)) { rt = m.total / 1073741824.0; r = (m.total - m.libre) / 1073741824.0; } }
                    if (todo || q.Contains("gpu")) g = vuelta % 2 == 0 || vuelta < 3 ? LeerGpu() : Gpu; // es la lectura más cara
                    if (q.Contains("red")) LeerRed(out b, out s);
                    if ((todo || q.Contains("disco")) && (vuelta % 15 == 0 || Discos.Length == 0)) ds = LeerDiscos();
                    ENERGIA e;
                    int bat = -1; bool carga = false;
                    if (q.Contains("bateria") && GetSystemPowerStatus(out e) && e.carga <= 100) { bat = e.carga; carga = e.red == 1; }
                    vuelta++;
                    Action aplicar = null;
                    int esperas = 0;
                    aplicar = delegate
                    {
                        if (Dock.EnMovimiento && esperas++ < 12) { Movimiento.Luego(180, aplicar); return; }
                        Cpu = c; Ram = r; RamTotal = rt; Gpu = g; Bajada = b; Subida = s; Bateria = bat; Cargando = carga;
                        if (ds != null) Discos = ds;
                        Anotar("cpu", c); Anotar("ram", rt > 0 ? r / rt * 100 : 0); Anotar("gpu", Math.Max(0, g)); Anotar("red", b); Anotar("sube", s);
                        if (Cambio != null) Cambio();
                        ocupado = 0;
                    };
                    ui.BeginInvoke(aplicar, DispatcherPriority.Background);
                }
                catch (Exception x) { Registro.Escribir("Medidor", x); ocupado = 0; }
            });
        }

        static void Anotar(string k, double v) { List<double> l = Historia[k]; l.Add(v); if (l.Count > PUNTOS) l.RemoveAt(0); }

        static double LeerCpu()
        {
            long l, n, u;
            if (!GetSystemTimes(out l, out n, out u)) return 0;
            long t = n + u, dt = t - cpuTotal, dl = l - cpuLibre; // el del núcleo ya incluye el tiempo libre
            bool primera = cpuTotal == 0;
            cpuTotal = t; cpuLibre = l;
            return primera || dt <= 0 ? 0 : Math.Max(0, Math.Min(100, 100.0 * (dt - dl) / dt));
        }

        // Como el Administrador de tareas: se suma por tipo de motor (3D, video, copia…) y vale el más ocupado.
        static double LeerGpu()
        {
            if (sinGpu) return -1;
            if (consulta == IntPtr.Zero)
            {
                if (PdhOpenQueryW(null, IntPtr.Zero, out consulta) != 0 || PdhAddEnglishCounterW(consulta, "\\GPU Engine(*)\\Utilization Percentage", IntPtr.Zero, out contador) != 0) { sinGpu = true; return -1; }
                PdhCollectQueryData(consulta);
                return 0;
            }
            if (PdhCollectQueryData(consulta) != 0) return -1;
            int cb = 0, n;
            PdhGetFormattedCounterArrayW(contador, 0x200, ref cb, out n, IntPtr.Zero);
            if (cb <= 0) return 0;
            IntPtr m = Marshal.AllocHGlobal(cb);
            try
            {
                if (PdhGetFormattedCounterArrayW(contador, 0x200, ref cb, out n, m) != 0) return 0;
                Dictionary<string, double> d = new Dictionary<string, double>();
                int paso = Marshal.SizeOf(typeof(VALOR));
                for (int i = 0; i < n; i++)
                {
                    VALOR v = (VALOR)Marshal.PtrToStructure(new IntPtr(m.ToInt64() + i * paso), typeof(VALOR));
                    if (v.estado > 1 || double.IsNaN(v.v)) continue;
                    string k = Marshal.PtrToStringUni(v.nombre) ?? "";
                    int p = k.IndexOf("_luid", StringComparison.Ordinal); // sin el proceso
                    k = p >= 0 ? k.Substring(p) : k;
                    double x;
                    d.TryGetValue(k, out x);
                    d[k] = x + v.v;
                }
                return d.Count == 0 ? 0 : Math.Min(100, d.Values.Max());
            }
            finally { Marshal.FreeHGlobal(m); }
        }

        static NetworkInterface[] redes;
        static string redesAntes = "";

        static void LeerRed(out double b, out double s)
        {
            long r = 0, e = 0;
            // Buscar los adaptadores cuesta mucho más que leer sus contadores: se hace cada medio minuto.
            if (redes == null || vuelta % 15 == 0)
                redes = NetworkInterface.GetAllNetworkInterfaces().Where(i =>
                {
                    // Solo las que salen de verdad a una red: las virtuales contarían lo mismo dos veces.
                    if (i.OperationalStatus != OperationalStatus.Up || i.NetworkInterfaceType == NetworkInterfaceType.Loopback || i.NetworkInterfaceType == NetworkInterfaceType.Tunnel) return false;
                    try { return i.GetIPProperties().GatewayAddresses.Any(); } catch { return false; }
                }).ToArray();
            string cuales = string.Join(",", redes.Select(i => i.Id));
            if (cuales != redesAntes) { redesAntes = cuales; cuando = 0; } // cambió de red: se empieza a contar de nuevo
            foreach (NetworkInterface i in redes)
                try { IPv4InterfaceStatistics t = i.GetIPv4Statistics(); r += t.BytesReceived; e += t.BytesSent; } catch { }
            long ya = System.Diagnostics.Stopwatch.GetTimestamp();
            double dt = cuando == 0 ? 0 : (ya - cuando) / (double)System.Diagnostics.Stopwatch.Frequency;
            b = dt > 0 && r >= baja ? (r - baja) / dt : 0;
            s = dt > 0 && e >= sube ? (e - sube) / dt : 0;
            baja = r; sube = e; cuando = ya;
        }

        public static string Velocidad(double v)
        {
            return v < 1024 * 1000 ? (v / 1024).ToString("0") + " KB/s" : (v / 1048576).ToString(v < 10485760 ? "0.0" : "0", Textos.Cultura) + " MB/s";
        }
        public static string Tamano(double b) { double g = b / 1073741824.0; return g >= 1000 ? (g / 1024).ToString("0.0", Textos.Cultura) + " TB" : g.ToString("0") + " GB"; }
    }

    // ---------------- Dibujo ----------------
    // Todo el contenido de un widget se pinta de una vez: así cuesta muy poco actualizarlo.
    class Cara : FrameworkElement
    {
        public readonly Widget W;
        readonly TipoWidget tipo;
        string pintado;
        DrawingContext g;
        Brush T, S, Pista;
        Color C;

        public Cara(Widget w) { W = w; tipo = TipoWidget.De(w.Tipo); IsHitTestVisible = false; }

        public static Color ColorDe(Widget w) { int i = w.Color > 0 ? w.Color - 1 : TipoWidget.De(w.Tipo).Color; return Carpetas.Colores[Math.Max(0, Math.Min(Carpetas.Colores.Length - 1, i))]; }

        static Brush P(Color c, double a) { SolidColorBrush b = new SolidColorBrush(Color.FromArgb((byte)(a * 255), c.R, c.G, c.B)); b.Freeze(); return b; }
        static Color Mezcla(Color a, Color b, double k) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k)); }

        // Se redibuja solo si cambió algo de lo que muestra.
        public void Revisar()
        {
            string k;
            switch (W.Tipo)
            {
                case "reloj": case "fecha": k = DateTime.Now.ToString("yyyyMMddHHmm"); break;
                case "cpu": k = W.Tam > 0 ? null : Medidor.Cpu.ToString("0"); break;
                case "ram": k = W.Tam > 0 ? null : Medidor.Ram.ToString("0.0"); break;
                case "gpu": k = W.Tam > 0 ? null : Medidor.Gpu.ToString("0"); break;
                case "red": k = W.Tam > 0 ? null : Medidor.Velocidad(Medidor.Bajada) + Medidor.Velocidad(Medidor.Subida); break;
                case "sistema": k = Medidor.Cpu.ToString("0") + "|" + Medidor.Ram.ToString("0.0") + "|" + Medidor.Gpu.ToString("0") + "|" + string.Join("|", Medidor.Discos.Select(d => d.Name + d.TotalFreeSpace / 1000000000)); break;
                case "bateria": k = Medidor.Bateria + "" + Medidor.Cargando; break;
                case "disco": k = string.Join("|", Medidor.Discos.Select(d => d.Name + d.TotalFreeSpace / 100000000)); break;
                default: k = ""; break;
            }
            if (k != null && k == pintado) return;
            pintado = k;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            g = dc;
            C = ColorDe(W);
            bool suelto = W.Suelto;
            T = suelto ? Brushes.White : Estilo.Texto;
            S = suelto ? P(Colors.White, .78) : Estilo.Suave;
            Pista = P(suelto || Estilo.Oscuro ? Colors.White : Colors.Black, suelto ? .24 : .11);
            double w = ActualWidth, h = ActualHeight;
            if (w < 20) return;
            try
            {
                switch (W.Tipo)
                {
                    case "cpu": Medida(w, h, Medidor.Cpu, "CPU", Environment.ProcessorCount + " hilos", "cpu"); break;
                    case "ram": Medida(w, h, Pct(Medidor.Ram, Medidor.RamTotal), "RAM", Medidor.Ram.ToString(W.Tam == 0 ? "0" : "0.0", Textos.Cultura) + (W.Tam == 0 ? "/" : " de ") + Math.Ceiling(Medidor.RamTotal - .3) + " GB", "ram"); break;
                    case "gpu": Medida(w, h, Medidor.Gpu, "Gráfica", Medidor.Gpu < 0 ? "Sin datos" : "", "gpu"); break;
                    case "bateria": Medida(w, h, Medidor.Bateria, "Batería", Medidor.Cargando ? "Cargando" : "", null); break;
                    case "disco": Disco(w, h); break;
                    case "sistema": Sistema(w, h); break;
                    case "red": Red2(w, h); break;
                    case "reloj": Reloj(w, h); break;
                    case "fecha": Fecha(w, h); break;
                }
            }
            catch (Exception e) { Registro.Escribir("Widget " + W.Tipo, e); }
        }

        static double Pct(double a, double b) { return b > 0 ? a / b * 100 : 0; }

        // ---- Piezas ----
        FormattedText F(string s, double tam, Brush b, int peso, double max)
        {
            FontFamily f = tam >= 17 ? Estilo.Titular : Estilo.Fuente;
#pragma warning disable 618
            FormattedText t = new FormattedText(s, Textos.Cultura, FlowDirection.LeftToRight, new Typeface(f, FontStyles.Normal, FontWeight.FromOpenTypeWeight(peso), FontStretches.Normal), tam, b);
#pragma warning restore 618
            if (max > 0) { t.MaxTextWidth = max; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; }
            return t;
        }

        // ancla: 0 izquierda, .5 centro, 1 derecha. y = parte alta del texto.
        double Escribe(string s, double x, double y, double tam, Brush b, int peso, double ancla, double max)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            FormattedText t = F(s, tam, b, peso, max);
            double px = x - t.Width * ancla;
            if (W.Suelto) g.DrawText(F(s, tam, P(Colors.Black, .35), peso, max), new Point(px, y + 1));
            g.DrawText(t, new Point(px, y));
            return t.Width;
        }

        static Geometry Arco(double cx, double cy, double r, double desde, double barrido)
        {
            Func<double, Point> p = a => new Point(cx + r * Math.Cos(a * Math.PI / 180), cy + r * Math.Sin(a * Math.PI / 180));
            StreamGeometry s = new StreamGeometry();
            using (StreamGeometryContext c = s.Open())
            {
                c.BeginFigure(p(desde), false, false);
                double hasta = Math.Min(359.9, barrido);
                c.ArcTo(p(desde + hasta), new Size(r, r), 0, hasta > 180, SweepDirection.Clockwise, true, false);
            }
            s.Freeze();
            return s;
        }

        Pen Lapiz(Brush b, double grueso) { return new Pen(b, grueso) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; }

        Brush Degradado(Color c)
        {
            LinearGradientBrush b = new LinearGradientBrush(Mezcla(c, Colors.White, .28), c, 60);
            b.Freeze();
            return b;
        }

        // Si algo está casi lleno avisa en rojo, salvo que se haya elegido un color a mano.
        Color Segun(Color c, double v) { return W.Color == 0 && v >= 90 && W.Tipo != "bateria" ? Color.FromRgb(242, 92, 92) : c; }

        void Anillo(double cx, double cy, double r, double grueso, double v, Color c, bool entero)
        {
            double a0 = entero ? -90 : 135, total = entero ? 359.9 : 270;
            g.DrawGeometry(null, Lapiz(Pista, grueso), Arco(cx, cy, r, a0, total));
            if (v > .5) g.DrawGeometry(null, Lapiz(Degradado(Segun(c, v)), grueso), Arco(cx, cy, r, a0, total * Math.Min(100, v) / 100));
        }

        void Barra2(double x, double y, double w, double h, double v, Color c)
        {
            g.DrawRoundedRectangle(Pista, null, new Rect(x, y, w, h), h / 2, h / 2);
            if (v > 0) g.DrawRoundedRectangle(Degradado(Segun(c, v)), null, new Rect(x, y, Math.Max(h, w * Math.Min(100, v) / 100), h), h / 2, h / 2);
        }

        void Curva(Rect q, List<double> l, double max, Color c, bool relleno)
        {
            if (l.Count < 2) { g.DrawLine(Lapiz(Pista, 1.6), q.BottomLeft, q.BottomRight); return; }
            double paso = q.Width / (Medidor.PUNTOS - 1), x0 = q.Right - paso * (l.Count - 1);
            Func<int, Point> p = i => new Point(x0 + i * paso, q.Bottom - q.Height * Math.Max(0, Math.Min(1, l[i] / max)));
            Func<bool, Geometry> hacer = delegate(bool cerrada)
            {
                StreamGeometry s = new StreamGeometry();
                using (StreamGeometryContext z = s.Open())
                {
                    z.BeginFigure(p(0), cerrada, cerrada);
                    for (int i = 1; i < l.Count; i++)
                    {
                        Point a = p(i - 1), b = p(i);
                        double m = (a.X + b.X) / 2;
                        z.BezierTo(new Point(m, a.Y), new Point(m, b.Y), b, true, true);
                    }
                    if (cerrada) { z.LineTo(new Point(q.Right, q.Bottom), false, false); z.LineTo(new Point(x0, q.Bottom), false, false); }
                }
                s.Freeze();
                return s;
            };
            if (relleno)
            {
                LinearGradientBrush f = new LinearGradientBrush(Color.FromArgb(92, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90);
                g.DrawGeometry(f, null, hacer(true));
            }
            g.DrawGeometry(null, Lapiz(P(Mezcla(c, Colors.White, .15), 1), 2), hacer(false));
        }

        // ---- Widgets ----
        void Medida(double w, double h, double v, string nombre, string detalle, string historia)
        {
            double cx = 74, cy = W.Tam == 0 ? 67 : 74, r = W.Tam == 0 ? 44 : 46;
            Anillo(cx, cy, r, 8.5, v, C, false);
            string n = v < 0 ? "—" : Math.Round(v) + "%";
            bool dos = W.Tam == 0 && detalle.Length > 0 && W.Tipo != "cpu";
            Escribe(n, cx, cy - (dos ? 20 : 15), 23, T, 600, .5, 0);
            if (dos) Escribe(detalle, cx, cy + 9, 10.5, S, 400, .5, 0);
            if (W.Tam == 0) { Escribe(nombre, cx, 115, 13, T, 500, .5, 0); return; }
            Escribe(nombre, 146, 20, 15, T, 600, 0, w - 164);
            Escribe(detalle, 146, 41, 12, S, 400, 0, w - 164);
            if (historia != null) Curva(new Rect(146, 68, w - 166, 56), Medidor.Historia[historia], 100, C, true);
        }

        void Disco(double w, double h)
        {
            Medidor.Unidad[] ds = Medidor.Discos;
            Medidor.Unidad d = ds.FirstOrDefault(x => x.Name == W.Dato) ?? ds.FirstOrDefault(x => Environment.SystemDirectory.StartsWith(x.Name, StringComparison.OrdinalIgnoreCase)) ?? ds.FirstOrDefault();
            if (d == null) { Escribe("Leyendo discos…", w / 2, h / 2 - 8, 12.5, S, 400, .5, w - 20); return; }
            if (W.Tam == 0)
            {
                double v = Pct(d.TotalSize - d.TotalFreeSpace, d.TotalSize);
                Anillo(74, 67, 44, 8.5, v, C, false);
                Escribe(Math.Round(v) + "%", 74, 47, 23, T, 600, .5, 0);
                Escribe(Medidor.Tamano(d.TotalFreeSpace), 74, 76, 10.5, S, 400, .5, 0);
                Escribe("Disco " + d.Name.TrimEnd('\\'), 74, 115, 13, T, 500, .5, 0);
                return;
            }
            Escribe(W.Tam == 1 ? "Discos" : "Almacenamiento", 20, 17, 15, T, 600, 0, w - 40);
            int caben = W.Tam == 1 ? 2 : 5;
            List<Medidor.Unidad> l = ds.OrderBy(x => x == d ? 0 : 1).Take(caben).ToList();
            double y = W.Tam == 1 ? 47 : 54, paso = W.Tam == 1 ? 45 : 49;
            foreach (Medidor.Unidad x in l)
            {
                double v = Pct(x.TotalSize - x.TotalFreeSpace, x.TotalSize);
                string n = x.VolumeLabel;
                Escribe((n.Length > 0 ? n : "Disco") + " (" + x.Name.TrimEnd('\\') + ")", 20, y, 12.5, T, 500, 0, w - 150);
                Escribe(Medidor.Tamano(x.TotalFreeSpace) + " libres", w - 20, y + .5, 11.5, S, 400, 1, 0);
                Barra2(20, y + 22, w - 40, 6.5, v, C);
                y += paso;
            }
        }

        void Sistema(double w, double h)
        {
            Medidor.Unidad d = Medidor.Discos.FirstOrDefault(x => Environment.SystemDirectory.StartsWith(x.Name, StringComparison.OrdinalIgnoreCase)) ?? Medidor.Discos.FirstOrDefault();
            double disco = 0;
            try { if (d != null) disco = Pct(d.TotalSize - d.TotalFreeSpace, d.TotalSize); } catch { }
            string[] n = { "CPU", "RAM", "Gráfica", "Disco" };
            double[] v = { Medidor.Cpu, Pct(Medidor.Ram, Medidor.RamTotal), Medidor.Gpu, disco };
            // Con un color elegido, los cuatro son tonos de ese color.
            Color[] c = W.Color == 0 ? new[] { Carpetas.Colores[4], Carpetas.Colores[7], Carpetas.Colores[2], Carpetas.Colores[0] }
                : new[] { C, Mezcla(C, Colors.White, .22), Mezcla(C, Colors.White, .42), Mezcla(C, Colors.Black, .18) };
            if (W.Tam == 0)
            {
                for (int i = 0; i < 4; i++)
                {
                    double y = 19 + i * 29.5;
                    Escribe(n[i], 17, y, 12, T, 500, 0, 0);
                    Escribe(v[i] < 0 ? "—" : Math.Round(v[i]) + "%", w - 17, y, 12, S, 500, 1, 0);
                    Barra2(17, y + 18.5, w - 34, 5, v[i], c[i]);
                }
                return;
            }
            bool ancho = W.Tam == 1;
            for (int i = 0; i < 4; i++)
            {
                double cx = ancho ? 46 + i * (w - 92) / 3 : i % 2 == 0 ? w * .27 : w * .73, cy = ancho ? 63 : i < 2 ? 82 : 220, r = ancho ? 27 : 46;
                Anillo(cx, cy, r, ancho ? 6 : 8.5, v[i], c[i], ancho);
                Escribe(v[i] < 0 ? "—" : Math.Round(v[i]) + (ancho ? "" : "%"), cx, cy - (ancho ? 10.5 : 15), ancho ? 16 : 23, T, 600, .5, 0);
                Escribe(n[i], cx, ancho ? 105 : cy + 45, ancho ? 12 : 13, ancho ? S : T, 500, .5, 0);
            }
        }

        void Red2(double w, double h)
        {
            Color c2 = Mezcla(C, Estilo.Oscuro || W.Suelto ? Colors.White : Colors.Black, Estilo.Oscuro || W.Suelto ? .5 : .35);
            if (W.Tam == 0)
            {
                Escribe("Red", 18, 15, 13, T, 600, 0, 0);
                Flecha(24, 57, C, true); Escribe(Medidor.Velocidad(Medidor.Bajada), 38, 46, 16, T, 600, 0, 0);
                Escribe("Bajada", 38, 67, 11, S, 400, 0, 0);
                Flecha(24, 104, c2, false); Escribe(Medidor.Velocidad(Medidor.Subida), 38, 93, 16, T, 600, 0, 0);
                Escribe("Subida", 38, 114, 11, S, 400, 0, 0);
                return;
            }
            Escribe("Red", 20, 17, 15, T, 600, 0, 0);
            double x = w - 20;
            x -= Escribe(Medidor.Velocidad(Medidor.Subida), x, 19, 12, S, 500, 1, 0) + 11;
            Flecha(x, 27, c2, false);
            x -= 15;
            x -= Escribe(Medidor.Velocidad(Medidor.Bajada), x, 19, 12, T, 600, 1, 0) + 11;
            Flecha(x, 27, C, true);
            double max = Math.Max(120000, Math.Max(Medidor.Historia["red"].DefaultIfEmpty(0).Max(), Medidor.Historia["sube"].DefaultIfEmpty(0).Max())) * 1.1;
            Rect q = new Rect(20, 54, w - 40, 72);
            Curva(q, Medidor.Historia["red"], max, C, true);
            Curva(q, Medidor.Historia["sube"], max, c2, false);
        }

        void Flecha(double x, double y, Color c, bool abajo)
        {
            double d = abajo ? 1 : -1;
            Pen p = Lapiz(P(c, 1), 2);
            g.DrawLine(p, new Point(x, y - 5 * d), new Point(x, y + 5 * d));
            g.DrawLine(p, new Point(x - 4, y + 1 * d), new Point(x, y + 5 * d));
            g.DrawLine(p, new Point(x + 4, y + 1 * d), new Point(x, y + 5 * d));
        }

        void Reloj(double w, double h)
        {
            DateTime t = DateTime.Now;
            Ciudad ciudad = string.IsNullOrEmpty(W.Dato) ? null : Config.Actual.Ciudades.FirstOrDefault(c => c.Nombre == W.Dato);
            if (ciudad != null) Textos.En(ciudad, out t);
            if (W.Tam == 1)
            {
                string s = Textos.Hora(t), sufijo = "";
                int corte = s.IndexOf(' ');
                if (corte > 0) { sufijo = s.Substring(corte + 1); s = s.Substring(0, corte); }
                double a = F(s, 62, T, 300, 0).Width, b = sufijo.Length > 0 ? F(sufijo, 15, S, 500, 0).Width + 8 : 0, x = (w - a - b) / 2;
                Escribe(s, x, 18, 62, T, 300, 0, 0);
                Escribe(sufijo, x + a + 8, 66, 15, P(Mezcla(C, Colors.White, .2), 1), 600, 0, 0);
                string pie = t.ToString("dddd d 'de' MMMM", Textos.Cultura);
                Escribe((ciudad != null ? ciudad.Nombre + " · " : "") + (ciudad != null ? pie : char.ToUpper(pie[0]) + pie.Substring(1)), w / 2, 106, 13, S, 500, .5, w - 30);
                return;
            }
            double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 14, k = r / 60;
            for (int i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6, l = i % 3 == 0 ? 8 * k : 4.5 * k;
                Point p1 = new Point(cx + Math.Sin(a) * r, cy - Math.Cos(a) * r), p2 = new Point(cx + Math.Sin(a) * (r - l), cy - Math.Cos(a) * (r - l));
                g.DrawLine(Lapiz(i % 3 == 0 ? T : Pista2, (i % 3 == 0 ? 2.2 : 1.6) * Math.Sqrt(k)), p1, p2);
            }
            if (ciudad != null) Escribe(ciudad.Nombre, cx, cy + r * .36, 11 * Math.Sqrt(k), S, 500, .5, r * 1.2);
            else if (W.Tam == 2) Escribe(Textos.Fecha(t), cx, cy + r * .36, 15, S, 500, .5, 0);
            double ah = (t.Hour % 12 + t.Minute / 60.0) * Math.PI / 6, am = t.Minute * Math.PI / 30;
            g.DrawLine(Lapiz(T, 4.6 * Math.Sqrt(k)), new Point(cx, cy), new Point(cx + Math.Sin(ah) * r * .5, cy - Math.Cos(ah) * r * .5));
            g.DrawLine(Lapiz(Degradado(C), 3.2 * Math.Sqrt(k)), new Point(cx, cy), new Point(cx + Math.Sin(am) * r * .78, cy - Math.Cos(am) * r * .78));
            g.DrawEllipse(T, null, new Point(cx, cy), 4.2 * Math.Sqrt(k), 4.2 * Math.Sqrt(k));
            g.DrawEllipse(P(C, 1), null, new Point(cx, cy), 1.9 * Math.Sqrt(k), 1.9 * Math.Sqrt(k));
        }
        Brush Pista2 { get { return W.Suelto ? P(Colors.White, .5) : Estilo.Tenue; } }

        void Fecha(double w, double h)
        {
            DateTime hoy = DateTime.Today;
            Brush c = P(Mezcla(C, Colors.White, Estilo.Oscuro ? .15 : 0), 1);
            string dia = hoy.ToString("dddd", Textos.Cultura), mes = hoy.ToString("MMMM", Textos.Cultura);
            if (W.Tam < 2)
            {
                double cx = W.Tam == 0 ? w / 2 : 74;
                Escribe(char.ToUpper(dia[0]) + dia.Substring(1), cx, 17, 13.5, c, 600, .5, 130);
                Escribe(hoy.Day.ToString(), cx, 30, 58, T, 300, .5, 0);
                Escribe(char.ToUpper(mes[0]) + mes.Substring(1), cx, 110, 13, S, 500, .5, 130);
                if (W.Tam == 0) return;
                // Lo próximo: hoy y los seis días siguientes.
                g.DrawLine(new Pen(Pista, 1), new Point(146.5, 20), new Point(146.5, h - 20));
                double y = 20;
                int n = 0;
                for (int i = 0; i < 7 && n < 3; i++)
                {
                    DateTime x = hoy.AddDays(i);
                    string f = Festivos.Del(x);
                    if (f != null) { Cita(f, i == 0 ? "Hoy · festivo" : Cuando(x, i) + " · festivo", C, ref y, w); n++; }
                    foreach (Evento e in Agenda.Del(x))
                    {
                        if (n >= 3) break;
                        if (i == 0 && !e.TodoElDia && x.Date + e.Desde.TimeOfDay + TimeSpan.FromMinutes(Math.Max(30, e.Minutos)) < DateTime.Now) continue;
                        Cita(e.Titulo, Cuando(x, i) + (e.TodoElDia ? "" : ", " + Textos.Hora(e.Desde)), Agenda.Colores[Math.Abs(e.Color) % Agenda.Colores.Length], ref y, w);
                        n++;
                    }
                }
                if (n == 0) { Escribe("Nada pendiente", 162, h / 2 - 17, 13, T, 500, 0, w - 180); Escribe("en los próximos días", 162, h / 2 + 2, 11.5, S, 400, 0, w - 180); }
                return;
            }
            Escribe(Textos.Mes(hoy), 22, 18, 17, T, 600, 0, w - 40);
            double cw = (w - 28) / 7, y0 = 52;
            DateTime uno = new DateTime(hoy.Year, hoy.Month, 1);
            int hueco = ((int)uno.DayOfWeek + 6) % 7;
            int filas = (hueco + DateTime.DaysInMonth(hoy.Year, hoy.Month) + 6) / 7;
            double ch = (h - y0 - 34) / filas;
            for (int i = 0; i < 7; i++) Escribe("LMXJVSD"[i].ToString(), 14 + cw * (i + .5), y0, 11, S, 600, .5, 0);
            for (int d = 1; d <= DateTime.DaysInMonth(hoy.Year, hoy.Month); d++)
            {
                int p = hueco + d - 1;
                double x = 14 + cw * (p % 7 + .5), y = y0 + 22 + ch * (p / 7 + .5);
                DateTime f = uno.AddDays(d - 1);
                bool es = f == hoy, libre = p % 7 == 6 || Festivos.Del(f) != null;
                if (es) g.DrawEllipse(Degradado(C), null, new Point(x, y), 14, 14);
                Escribe(d.ToString(), x, y - 9.5, 13, es ? Brushes.White : libre ? c : T, es ? 700 : 500, .5, 0);
                if (!es && Agenda.Del(f).Count > 0) g.DrawEllipse(c, null, new Point(x, y + 11.5), 1.8, 1.8);
            }
        }

        static string Cuando(DateTime x, int i) { if (i < 2) return i == 0 ? "Hoy" : "Mañana"; string s = x.ToString("dddd", Textos.Cultura); return char.ToUpper(s[0]) + s.Substring(1); }

        void Cita(string titulo, string sub, Color c, ref double y, double w)
        {
            g.DrawRoundedRectangle(P(c, 1), null, new Rect(160, y + 2, 3.4, 27), 1.7, 1.7);
            Escribe(string.IsNullOrEmpty(titulo) ? "Evento" : titulo, 171, y - 1, 12.5, T, 600, 0, w - 186);
            Escribe(sub, 171, y + 15.5, 11, S, 400, 0, w - 186);
            y += 38;
        }
    }

    // ---------------- Tarjeta ----------------
    class WidgetVista : Grid
    {
        public const double PASO = 18, HUECO = 14, MARGEN = 18;
        public readonly Widget W;
        readonly Escritorio dueno;
        readonly Border sombra, vidrio, tinte;
        public readonly Flotante Marco; // su ventana; nulo en la galería
        double x0, y0;   // su sitio en el escritorio
        double dx, dy;   // desplazamiento mientras se arrastra
        Cara cara;
        TextBox titulo, nota; // la primera línea es el título
        TextBlock pista;
        POINT agarre;
        bool pulsado, moviendo;
        DispatcherTimer minuto;

        public static Size Medidas(int tam) { double c = PASO * 9 - HUECO, g = PASO * 18 - HUECO; return new Size(tam == 0 ? c : g, tam == 2 ? g : c); }

        public Rect Zona { get { Size s = Medidas(W.Tam); return new Rect(x0, y0, s.Width, s.Height); } }

        // Sin escritorio (dueno nulo) es una muestra de la galería.
        public WidgetVista(Widget w, Escritorio d)
        {
            W = w;
            dueno = d;
            Background = Brushes.Transparent; // aunque no tenga fondo, se puede agarrar
            x0 = y0 = -1;
            sombra = new Border { CornerRadius = new CornerRadius(24), Background = Brushes.Black, Margin = new Thickness(1), IsHitTestVisible = false, Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Direction = 270, Opacity = .28, RenderingBias = RenderingBias.Performance } };
            vidrio = new Border { CornerRadius = new CornerRadius(24) };
            tinte = new Border { CornerRadius = new CornerRadius(24), BorderThickness = new Thickness(1) };
            // El vidrio se guarda ya pintado: al cambiar un número solo se dibuja el número.
            Grid fondo = new Grid { IsHitTestVisible = false, CacheMode = new BitmapCache(d == null ? Nativo.EscalaMayor() : d.Mon.Escala) };
            fondo.Children.Add(sombra); fondo.Children.Add(vidrio); fondo.Children.Add(tinte);
            Children.Add(fondo);
            Armar();
            if (d != null) Marco = new Flotante(this, d);
            Estilo.Cambio += Vestir;
            Vidrio.Cambio += Vestir;
            Carpetas.Cambio += Vestir;
            Medidor.Cambio += Revisar;
            Agenda.Cambio += Repintar;
            if (w.Tipo == "reloj" || w.Tipo == "fecha")
            {
                minuto = new DispatcherTimer(DispatcherPriority.Background);
                minuto.Tick += delegate { Al(); if (cara != null) cara.Revisar(); };
                Al();
                minuto.Start();
            }
        }

        void Al() { minuto.Interval = TimeSpan.FromMilliseconds(60050 - DateTime.Now.Second * 1000 - DateTime.Now.Millisecond); }
        void Revisar() { if (cara != null && !Tapado) cara.Revisar(); }

        // Con una ventana maximizada encima no se ve: no se gasta nada en él.
        public bool Tapado { get { return dueno != null && !dueno.AlFrente && Ventanas.Activa != null && Nativo.IsZoomed(Ventanas.Activa.H) && Nativo.MonitorFromWindow(Ventanas.Activa.H, 2) == dueno.Mon.Handle; } }
        void Repintar() { if (cara != null) cara.InvalidateVisual(); }

        public void Soltar()
        {
            Estilo.Cambio -= Vestir; Vidrio.Cambio -= Vestir; Carpetas.Cambio -= Vestir; Medidor.Cambio -= Revisar; Agenda.Cambio -= Repintar;
            if (minuto != null) minuto.Stop();
            if (Marco != null) Marco.Close();
        }

        void Armar()
        {
            Size s = Medidas(W.Tam);
            Width = s.Width; Height = s.Height;
            if (cara != null) Children.Remove(cara);
            cara = null;
            if (W.Tipo == "nota") { if (nota == null) ArmarNota(); }
            else { cara = new Cara(W); Children.Add(cara); }
            Vestir();
        }

        TextBox Renglones(string t, double tam, bool negrita, Thickness m)
        {
            TextBox b = new TextBox
            {
                Text = t, AcceptsReturn = true, Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = tam, FontFamily = Estilo.Fuente, FontWeight = negrita ? FontWeights.SemiBold : FontWeights.Normal, ContextMenu = null,
                Margin = m, Padding = new Thickness(0), SelectionBrush = Estilo.Acento, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, IsHitTestVisible = dueno != null
            };
            b.PreviewMouseLeftButtonDown += delegate { if (Marco != null && !Marco.IsActive) Marco.Activate(); };
            b.TextChanged += delegate { NotaCambio(); };
            return b;
        }

        // Se escribe de corrido: Enter baja del título al texto, y borrar al comienzo del texto sube.
        void ArmarNota()
        {
            string t = (W.Texto ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            int c = t.IndexOf('\n');
            titulo = Renglones(c < 0 ? t : t.Substring(0, c), 15, true, new Thickness(16, 15, 14, 0));
            titulo.VerticalAlignment = VerticalAlignment.Top;
            nota = Renglones(c < 0 ? "" : t.Substring(c + 1).Replace("\n", "\r\n"), 13.5, false, new Thickness(16, 40, 14, 14));
            nota.TextWrapping = TextWrapping.Wrap;
            nota.MaxLength = 20000;
            nota.SetValue(TextBlock.LineHeightProperty, 19.0);
            pista = Estilo.Txt("Nueva nota", 15, Estilo.Suave, true);
            pista.Margin = new Thickness(18, 15, 14, 0);
            pista.VerticalAlignment = VerticalAlignment.Top;
            pista.IsHitTestVisible = false;
            titulo.PreviewKeyDown += delegate(object o, KeyEventArgs a)
            {
                if (a.Key == Key.Down) { nota.Focus(); nota.CaretIndex = 0; a.Handled = true; }
                else if (a.Key == Key.Escape) { a.Handled = true; Keyboard.ClearFocus(); }
            };
            nota.PreviewKeyDown += delegate(object o, KeyEventArgs a)
            {
                bool inicio = nota.CaretIndex == 0 && nota.SelectionLength == 0;
                if (a.Key == Key.Back && inicio)
                {
                    // La primera línea del texto se une al título.
                    string x = nota.Text;
                    int f = x.IndexOf('\n'), k = titulo.Text.Length;
                    string sube = f < 0 ? x : x.Substring(0, f).TrimEnd('\r');
                    partiendo = true;
                    titulo.Text += sube;
                    nota.Text = f < 0 ? "" : x.Substring(f + 1);
                    partiendo = false;
                    titulo.Focus(); titulo.CaretIndex = k;
                    NotaCambio();
                    a.Handled = true;
                }
                else if (a.Key == Key.Up && nota.GetLineIndexFromCharacterIndex(nota.CaretIndex) <= 0) { titulo.Focus(); titulo.CaretIndex = Math.Min(titulo.Text.Length, nota.CaretIndex); a.Handled = true; }
                else if (a.Key == Key.Escape) { a.Handled = true; Keyboard.ClearFocus(); }
            };
            // Una nota en blanco empieza por el título, se haga clic donde se haga.
            nota.GotKeyboardFocus += delegate { if (titulo.Text.Length + nota.Text.Length == 0) Dispatcher.BeginInvoke(new Action(delegate { if (titulo.Text.Length + nota.Text.Length == 0) titulo.Focus(); }), DispatcherPriority.Input); };
            Children.Add(pista); Children.Add(titulo); Children.Add(nota);
            NotaCambio();
        }

        bool partiendo;
        void NotaCambio()
        {
            if (partiendo || titulo == null || nota == null || pista == null) return;
            int c = titulo.Text.IndexOf('\n');
            if (c >= 0)
            {
                // Enter, o un texto pegado de varias líneas: lo que sobra del título baja.
                string t = titulo.Text, resto = t.Substring(c + 1);
                partiendo = true;
                titulo.Text = t.Substring(0, c).TrimEnd('\r');
                if (nota.Text.Length > 0 || resto.Length > 0) nota.Text = nota.Text.Length == 0 ? resto : resto + "\r\n" + nota.Text;
                partiendo = false;
                nota.Focus();
                nota.CaretIndex = resto.IndexOf('\n') >= 0 ? resto.Length : 0;
            }
            pista.Visibility = titulo.Text.Length + nota.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            string todo = nota.Text.Length == 0 ? titulo.Text : titulo.Text + "\n" + nota.Text.Replace("\r\n", "\n");
            if (todo == (W.Texto ?? "")) return;
            W.Texto = todo;
            if (dueno != null) Config.Actual.GuardarLuego();
        }

        static Color Entre(Color a, Color b, double k) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k)); }

        // Colores según el tema, el fondo de pantalla y lo elegido.
        void Vestir()
        {
            Color c = Cara.ColorDe(W);
            bool suelto = W.Suelto, papel = nota != null && W.Fondo == 1;
            sombra.Visibility = W.Transparencia > 0 ? Visibility.Collapsed : Visibility.Visible; // se vería a través del vidrio
            vidrio.Opacity = tinte.Opacity = 1 - Math.Max(0, Math.Min(100, W.Transparencia)) / 100.0;
            {
                Alinear();
                Color b = Estilo.Oscuro ? Color.FromRgb(34, 34, 40) : Color.FromRgb(248, 248, 250);
                double k = W.Fondo == 1 ? (Estilo.Oscuro ? .46 : .42) : .05;
                Color m = Color.FromRgb((byte)(b.R + (c.R - b.R) * k), (byte)(b.G + (c.G - b.G) * k), (byte)(b.B + (c.B - b.B) * k));
                Color n = Color.FromRgb((byte)(b.R + (c.R - b.R) * k * .55), (byte)(b.G + (c.G - b.G) * k * .55), (byte)(b.B + (c.B - b.B) * k * .55));
                byte a = (byte)(W.Fondo == 1 ? 205 : Estilo.Oscuro ? 150 : 176);
                tinte.Background = new LinearGradientBrush(Color.FromArgb(a, m.R, m.G, m.B), Color.FromArgb(a, n.R, n.G, n.B), 70);
                tinte.BorderBrush = Estilo.Filo;
                if (papel)
                {
                    // Papel de color claro con tinta del mismo tono. Nunca se mezcla con oscuro: ahí nacía el marrón.
                    Color v = W.Color == 0 ? Color.FromRgb(255, 208, 48) : c; // el amarillo de las notas de siempre
                    Color p1 = Entre(v, Colors.White, .62), p2 = Entre(v, Colors.White, .42);
                    tinte.Background = new LinearGradientBrush(Color.FromArgb(246, p1.R, p1.G, p1.B), Color.FromArgb(246, p2.R, p2.G, p2.B), 90);
                    tinte.BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255));
                }
            }
            if (nota != null)
            {
                SolidColorBrush tinta = new SolidColorBrush(Entre(c, Color.FromRgb(24, 20, 16), .86)), tenue = new SolidColorBrush(Entre(c, Color.FromRgb(24, 20, 16), .58));
                bool hoja = papel && !suelto;
                nota.Foreground = nota.CaretBrush = titulo.CaretBrush = suelto ? Brushes.White : hoja ? tinta : Estilo.Texto;
                // En vidrio, el título lleva el color; en papel, la tinta.
                titulo.Foreground = suelto ? Brushes.White : hoja ? tinta : new SolidColorBrush(Estilo.Oscuro ? Entre(c, Colors.White, .25) : Entre(c, Colors.Black, .42));
                pista.Foreground = suelto ? Brushes.White : hoja ? tenue : Estilo.Suave;
            }
            Repintar();
        }

        void Alinear()
        {
            if (dueno == null) { vidrio.Background = Vidrio.Pincel(260, 180, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight); return; }
            double e = dueno.Mon.Escala;
            vidrio.Background = Vidrio.Pincel(x0 + dx, y0 + dy + Barra.ALTO, dueno.Mon.Area.Ancho / e, dueno.Mon.Area.Alto / e);
        }

        // ---- Lugar ----
        static Rect RectDe(int x, int y, int tam) { Size s = Medidas(tam); return new Rect(MARGEN + x * PASO, MARGEN + y * PASO, s.Width, s.Height); }

        // El sitio libre más cercano a (x, y), sin pisar otros widgets ni salirse.
        static bool Buscar(Escritorio e, Widget w, int x, int y, out int rx, out int ry)
        {
            Size s = Medidas(w.Tam), t = e.Espacio;
            int mx = Math.Max(0, (int)((t.Width - MARGEN - s.Width - 4) / PASO)), my = Math.Max(0, (int)((t.Height - MARGEN - s.Height - 4) / PASO));
            x = Math.Max(0, Math.Min(mx, x)); y = Math.Max(0, Math.Min(my, y));
            List<Rect> o = e.Ocupado(w).Select(q => new Rect(q.X - HUECO + 1, q.Y - HUECO + 1, q.Width + 2 * HUECO - 2, q.Height + 2 * HUECO - 2)).ToList();
            rx = x; ry = y;
            double mejor = double.MaxValue;
            for (int i = 0; i <= mx; i++)
                for (int j = 0; j <= my; j++)
                {
                    double d = (i - x) * (i - x) + (j - y) * (j - y);
                    if (d >= mejor) continue;
                    Rect q = RectDe(i, j, w.Tam);
                    if (o.Any(z => z.IntersectsWith(q))) continue;
                    mejor = d; rx = i; ry = j;
                }
            return mejor < double.MaxValue;
        }

        public void Colocar()
        {
            if (dueno.Espacio.Width < 100) return;
            Size s = Medidas(W.Tam), t = dueno.Espacio;
            int mx = Math.Max(0, (int)((t.Width - MARGEN - s.Width - 4) / PASO)), my = Math.Max(0, (int)((t.Height - MARGEN - s.Height - 4) / PASO));
            Rect r = RectDe(Math.Max(0, Math.Min(mx, W.X)), Math.Max(0, Math.Min(my, W.Y)), W.Tam);
            bool igual = r.X == x0 && r.Y == y0;
            x0 = r.X; y0 = r.Y;
            if (!igual) Alinear();
            Marco.Ubicar(x0, y0, s);
        }

        public void Aparecer()
        {
            ScaleTransform z = new ScaleTransform(.86, .86);
            RenderTransformOrigin = new Point(.5, .5);
            RenderTransform = z;
            Opacity = 0;
            BeginAnimation(OpacityProperty, Movimiento.A(1, 200));
            z.BeginAnimation(ScaleTransform.ScaleXProperty, Movimiento.A(1, 260));
            z.BeginAnimation(ScaleTransform.ScaleYProperty, Movimiento.A(1, 260));
        }

        public static bool Agregar(string tipo)
        {
            Escritorio e = Escritorio.Principal;
            if (e == null) return false;
            TipoWidget t = TipoWidget.De(tipo);
            Widget w = new Widget { Tipo = tipo, Tam = tipo == "sistema" || tipo == "nota" ? 1 : 0, Pantalla = e.Clave, Fondo = tipo == "nota" ? 1 : 0 };
            int x, y;
            if (!Buscar(e, w, 0, 0, out x, out y)) return false;
            w.X = x; w.Y = y;
            Config.Actual.Widgets.Add(w);
            Config.Actual.Guardar();
            Escritorio.PonerWidgets(w);
            return true;
        }

        // ---- Mouse ----
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs a)
        {
            if (dueno == null) return;
            a.Handled = true;
            if (a.ClickCount == 2) { pulsado = false; Abrir(); return; }
            Nativo.GetCursorPos(out agarre);
            pulsado = true;
            CaptureMouse();
        }

        Escritorio donde;
        int alineado;
        int px, py, ux = -999, uy;
        Escritorio ue;
        protected override void OnMouseMove(MouseEventArgs a)
        {
            if (!pulsado) return;
            POINT p;
            Nativo.GetCursorPos(out p);
            Vector v = new Vector((p.X - agarre.X) / dueno.Mon.Escala, (p.Y - agarre.Y) / dueno.Mon.Escala);
            if (!moviendo)
            {
                if (v.Length < 5) return;
                moviendo = true;
                BeginAnimation(OpacityProperty, Movimiento.A(.9, 120));
            }
            dx = v.X; dy = v.Y;
            Marco.Mover(x0 + dx, y0 + dy); // se mueve la ventana: no hay que repintar nada
            if (Environment.TickCount - alineado > 60) { alineado = Environment.TickCount; Alinear(); }
            Escritorio e = Escritorio.En(p) ?? dueno;
            if (donde != null && donde != e) donde.Senalar(null);
            donde = e;
            // Dónde caería: en otra pantalla se cuenta desde el mouse.
            double x = x0 + v.X, y = y0 + v.Y;
            if (e != dueno) { x = (p.X - e.Mon.Area.L) / e.Mon.Escala - Width / 2; y = (p.Y - e.Mon.Area.T) / e.Mon.Escala - Barra.ALTO - Height / 2; }
            int qx = (int)Math.Round((x - MARGEN) / PASO), qy = (int)Math.Round((y - MARGEN) / PASO);
            if (qx == ux && qy == uy && e == ue) return; // sigue sobre el mismo hueco
            ux = qx; uy = qy; ue = e;
            if (Buscar(e, W, qx, qy, out px, out py)) e.Senalar(RectDe(px, py, W.Tam));
            else { px = W.X; py = W.Y; donde = dueno; }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs a)
        {
            if (!pulsado) return;
            pulsado = false;
            bool movio = moviendo;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (!movio) return;
            Terminar(true);
        }
        protected override void OnLostMouseCapture(MouseEventArgs a) { if (pulsado) { pulsado = false; if (moviendo) Terminar(false); } }

        void Terminar(bool si)
        {
            moviendo = false;
            ue = null;
            if (donde != null) donde.Senalar(null);
            BeginAnimation(OpacityProperty, Movimiento.A(1, 160));
            Escritorio e = donde ?? dueno;
            donde = null;
            if (si) { W.X = px; W.Y = py; W.Pantalla = e.Clave; Config.Actual.Guardar(); }
            if (si && e != dueno) { Escritorio.PonerWidgets(W); return; }
            // Se desliza hasta su hueco.
            double ax = x0 + dx, ay = y0 + dy;
            dx = dy = 0;
            Escritorio.PonerWidgets(null);
            Alinear();
            Marco.Deslizar(ax, ay, x0, y0);
        }

        // Doble clic: lleva a donde se ve con detalle.
        void Abrir()
        {
            switch (W.Tipo)
            {
                case "cpu": case "ram": case "gpu": case "sistema": case "red": Aplicaciones.Abrir(null, "taskmgr.exe", false); break;
                case "disco": Medidor.Unidad d = Medidor.Discos.FirstOrDefault(x => x.Name == W.Dato) ?? Medidor.Discos.FirstOrDefault(); if (d != null) Programa.AbrirPropia("dm:archivos", d.Name); break;
                case "fecha": VentanaCalendario.Abrir(null, false); break;
            }
        }

        protected override void OnPreviewMouseRightButtonUp(MouseButtonEventArgs a)
        {
            if (dueno == null) return;
            a.Handled = true;
            TipoWidget t = TipoWidget.De(W.Tipo);
            List<Opcion> l = new List<Opcion>();
            string[] tams = { "Pequeño", "Ancho", "Grande" };
            if (t.Tams.Length > 1) foreach (int i in t.Tams) { int k = i; l.Add(new Opcion { Texto = tams[k], Marcada = W.Tam == k, Accion = delegate { Cambiar(k); } }); }
            l.Add(Opcion.Linea);
            if (W.Tipo == "disco" && W.Tam == 0 && Medidor.Discos.Length > 1)
                foreach (Medidor.Unidad x in Medidor.Discos.Take(8)) { string n = x.Name; l.Add(new Opcion { Texto = "Disco " + n.TrimEnd('\\'), Marcada = W.Dato == n, Accion = delegate { W.Dato = n; Guardar(); } }); }
            if (W.Tipo == "reloj")
            {
                l.Add(new Opcion { Texto = "Hora local", Marcada = string.IsNullOrEmpty(W.Dato), Accion = delegate { W.Dato = null; Guardar(); } });
                foreach (Ciudad c in Config.Actual.Ciudades.Take(8)) { string n = c.Nombre; l.Add(new Opcion { Texto = n, Marcada = W.Dato == n, Accion = delegate { W.Dato = n; Guardar(); } }); }
            }
            l.Add(Opcion.Linea);
            string[] fondos = { "Vidrio", W.Tipo == "nota" ? "Papel" : "Con color" };
            for (int i = 0; i < 2; i++) { int k = i; l.Add(new Opcion { Texto = fondos[k], Marcada = W.Fondo == k, Accion = delegate { W.Fondo = k; Guardar(); } }); }
            l.Add(Opcion.Linea);
            l.Add(Opcion.Colores(W.Color - 1, delegate(int i) { W.Color = i + 1; Guardar(); }));
            l.Add(Opcion.Nivel("Transparencia", W.Transparencia, delegate(double v) { W.Transparencia = (int)v; Vestir(); }, Config.Actual.Guardar));
            if (W.Color != 0) l.Add(new Opcion { Texto = "Color original", Accion = delegate { W.Color = 0; Guardar(); } });
            l.Add(Opcion.Linea);
            l.Add(new Opcion { Texto = "Añadir otro widget…", Accion = Galeria.Abrir });
            l.Add(new Opcion { Texto = "Quitar", Accion = Quitar });
            POINT p;
            Nativo.GetCursorPos(out p);
            Menu.Mostrar(l, p.X, p.Y, false);
        }

        void Guardar() { Config.Actual.Guardar(); Vestir(); }

        void Cambiar(int tam)
        {
            if (W.Tam == tam) return;
            int viejo = W.Tam, x, y;
            W.Tam = tam;
            if (!Buscar(dueno, W, W.X, W.Y, out x, out y)) { W.Tam = viejo; Dialogo.Preguntar("No cabe en el escritorio", "Quita o mueve algún widget y vuelve a intentarlo.", "Entendido", null); return; }
            W.X = x; W.Y = y;
            Armar();
            Config.Actual.Guardar();
            Escritorio.PonerWidgets(null);
            Aparecer();
        }

        void Quitar()
        {
            if (W.Tipo == "nota" && !string.IsNullOrWhiteSpace(W.Texto) && !Dialogo.Preguntar("¿Quitar esta nota?", "Su texto se perderá.", "Quitar", "Cancelar")) return;
            Config.Actual.Widgets.Remove(W);
            Config.Actual.Guardar();
            IsHitTestVisible = false;
            System.Windows.Media.Animation.DoubleAnimation a = Movimiento.A(0, 150);
            a.Completed += delegate { Escritorio.PonerWidgets(null); };
            BeginAnimation(OpacityProperty, a);
        }
    }

    // La ventana de un widget: pequeña, transparente y siempre justo encima del escritorio.
    class Flotante : VentanaBase
    {
        const double S = 26; // sitio para la sombra
        readonly Escritorio dueno;
        bool mostrada;

        public Flotante(WidgetVista w, Escritorio d) : base(false, true)
        {
            dueno = d;
            Title = "Widget";
            ShowActivated = false;
            w.Margin = new Thickness(S);
            w.HorizontalAlignment = HorizontalAlignment.Left;
            w.VerticalAlignment = VerticalAlignment.Top;
            Content = w;
        }

        protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Nativo.SinDueno(Handle); }

        public void Ubicar(double x, double y, Size s)
        {
            Poner(dueno.Mon, x - S, y - S + Barra.ALTO, s.Width + 2 * S, s.Height + 2 * S);
            if (mostrada) return;
            mostrada = true;
            Show();
            Ordenar();
        }

        public void Mover(double x, double y)
        {
            double e = dueno.Mon.Escala;
            Nativo.SetWindowPos(Handle, IntPtr.Zero, dueno.Mon.Area.L + (int)Math.Round((x - S) * e), dueno.Mon.Area.T + (int)Math.Round((y - S + Barra.ALTO) * e), 0, 0, Nativo.SWP_NOSIZE | Nativo.SWP_NOZORDER | Nativo.SWP_NOACTIVATE);
        }

        // Va de un punto a otro frenando al llegar.
        public void Deslizar(double ax, double ay, double bx, double by)
        {
            System.Diagnostics.Stopwatch t = System.Diagnostics.Stopwatch.StartNew();
            Mover(ax, ay);
            EventHandler f = null;
            f = delegate
            {
                double k = Math.Min(1, t.Elapsed.TotalMilliseconds / 200), q = 1 - Math.Pow(1 - k, 3);
                Mover(ax + (bx - ax) * q, ay + (by - ay) * q);
                if (k >= 1) CompositionTarget.Rendering -= f;
            };
            CompositionTarget.Rendering += f;
        }

        public void Ordenar()
        {
            if (Handle != IntPtr.Zero) Nativo.SetWindowPos(Handle, dueno.AlFrente ? Nativo.TOPMOST : Nativo.BOTTOM, 0, 0, 0, 0, Nativo.SWP_NOMOVE | Nativo.SWP_NOSIZE | Nativo.SWP_NOACTIVATE);
        }

        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr h, despues; public int x, y, cx, cy; public uint f; }

        protected override IntPtr Mensajes(IntPtr h, int m, IntPtr w, IntPtr l, ref bool listo)
        {
            if (m == 0x46 && !dueno.AlFrente && mostrada)
            {
                WINDOWPOS p = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
                if ((p.f & Nativo.SWP_NOZORDER) == 0)
                {
                    // Aunque reciba un clic no tapa a los programas: queda entre ellos y el escritorio.
                    IntPtr antes = Nativo.GetWindow(dueno.Handle, 3);
                    if (antes == h) antes = Nativo.GetWindow(h, 3); // ya está ahí: detrás de la misma de siempre
                    p.despues = antes == IntPtr.Zero || (Nativo.GetWindowLong(antes, Nativo.GWL_EXSTYLE) & 8) != 0 ? new IntPtr(-2) : antes;
                    Marshal.StructureToPtr(p, l, false);
                }
            }
            return base.Mensajes(h, m, w, l, ref listo);
        }
    }

    // ---------------- Galería ----------------
    class Galeria : VentanaMac
    {
        static Galeria abierta;
        readonly List<WidgetVista> vistas = new List<WidgetVista>();

        public static void Abrir()
        {
            if (Escritorio.Principal == null) { Dialogo.Preguntar("El escritorio está apagado", "Los widgets viven en él. Actívalo en Ajustes para poder ponerlos.", "Entendido", null); return; }
            if (abierta == null) abierta = new Galeria();
            abierta.Mostrar();
        }

        Galeria() : base("dm:ajustes", "Widgets", 742, 640, false)
        {
            Medidor.Galeria = true;
            Medidor.Ajustar();
            Closed += delegate { abierta = null; Limpiar(); Medidor.Galeria = false; Medidor.Ajustar(); };
        }

        void Limpiar() { foreach (WidgetVista v in vistas) v.Soltar(); vistas.Clear(); }

        protected override void Construir()
        {
            Limpiar();
            Titulo.Children.Add(Estilo.Txt("Widgets", 14.5, Estilo.Texto, true));
            WrapPanel p = new WrapPanel { Margin = new Thickness(18, 4, 4, 18) };
            foreach (TipoWidget t in TipoWidget.Todos.Where(TipoWidget.Sirve)) p.Children.Add(Ficha2(t));
            StackPanel s = new StackPanel();
            TextBlock a = Estilo.Txt("Haz clic en uno para ponerlo. En el escritorio, arrástralo para moverlo y usa el clic derecho para cambiar tamaño, color o quitarlo.", 13, Estilo.Suave, false);
            a.TextWrapping = TextWrapping.Wrap;
            a.Margin = new Thickness(24, 2, 24, 12);
            s.Children.Add(a);
            s.Children.Add(p);
            Cuerpo.Content = Movimiento.Rueda(new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
        }

        Border Ficha2(TipoWidget t)
        {
            WidgetVista v = new WidgetVista(new Widget { Tipo = t.Id, Fondo = t.Id == "nota" ? 1 : 0, Texto = t.Id == "nota" ? "Pendientes\nComprar café\nLlamar a mamá" : null }, null);
            v.HorizontalAlignment = HorizontalAlignment.Center;
            vistas.Add(v);
            Border mas = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Estilo.Acento, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -7, -7, 0), Opacity = 0, IsHitTestVisible = false };
            System.Windows.Shapes.Path cruz = Trazo.Crear("M12,6 V18 M6,12 H18", 16, Brushes.White);
            cruz.HorizontalAlignment = HorizontalAlignment.Center;
            mas.Child = cruz;
            Grid g = new Grid { Width = v.Width, Height = v.Height, HorizontalAlignment = HorizontalAlignment.Center };
            g.Children.Add(v); g.Children.Add(mas);
            StackPanel s = new StackPanel();
            s.Children.Add(g);
            TextBlock n = Estilo.Txt(t.Nombre, 13.5, Estilo.Texto, true);
            n.HorizontalAlignment = HorizontalAlignment.Center;
            n.Margin = new Thickness(0, 10, 0, 1);
            s.Children.Add(n);
            TextBlock d = Estilo.Txt(t.Detalle, 11.5, Estilo.Suave, false);
            d.TextWrapping = TextWrapping.Wrap; d.TextAlignment = TextAlignment.Center; d.Height = 32;
            s.Children.Add(d);
            Border b = new Border { Width = 172, Padding = new Thickness(6, 12, 6, 4), CornerRadius = new CornerRadius(20), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = s };
            b.MouseEnter += delegate { Movimiento.Fondo(b, Estilo.Encima, 90); mas.BeginAnimation(OpacityProperty, Movimiento.A(1, 110)); };
            b.MouseLeave += delegate { Movimiento.Fondo(b, Brushes.Transparent, 170); mas.BeginAnimation(OpacityProperty, Movimiento.A(0, 170)); };
            b.MouseLeftButtonUp += delegate { if (!WidgetVista.Agregar(t.Id)) Dialogo.Preguntar("No cabe otro widget", "Quita alguno del escritorio para hacer lugar.", "Entendido", null); };
            return b;
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Escape) Close(); }
    }
}
