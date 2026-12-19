// Sonido: volumen de cada programa y ecualizador de seis bandas.
// Windows no deja ecualizar todo el sonido por sí solo: de eso se encarga Equalizer APO, si está
// instalado. Aquí se le escribe su ajuste en un archivo propio y él lo aplica al instante.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace EscritorioDM
{
    // ---------------- Volumen por programa ----------------
    class Suena
    {
        public string Ruta, Nombre, Clave;
        public bool DelSistema, Activo;
        public readonly List<object> Sesiones = new List<object>();

        public double Nivel
        {
            get { foreach (object o in Sesiones) try { float v; if (((Mezclador.ISimpleAudioVolume)o).GetMasterVolume(out v) == 0) return v * 100; } catch { } return 100; }
            set { foreach (object o in Sesiones) try { ((Mezclador.ISimpleAudioVolume)o).SetMasterVolume((float)Math.Max(0, Math.Min(1, value / 100)), IntPtr.Zero); } catch { } }
        }
        public bool Mudo
        {
            get { foreach (object o in Sesiones) try { bool m; if (((Mezclador.ISimpleAudioVolume)o).GetMute(out m) == 0) return m; } catch { } return false; }
            set { foreach (object o in Sesiones) try { ((Mezclador.ISimpleAudioVolume)o).SetMute(value, IntPtr.Zero); } catch { } }
        }
        public double Pico { get { float a = 0; foreach (object o in Sesiones) try { float v; if (((Mezclador.IAudioMeterInformation)o).GetPeakValue(out v) == 0) a = Math.Max(a, v); } catch { } return a; } }
        public void Soltar() { foreach (object o in Sesiones) try { Marshal.ReleaseComObject(o); } catch { } Sesiones.Clear(); }
    }

    static class Mezclador
    {
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2 { void x1(); void x2(); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e); }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int s);
            void x2(); void x3(); void x4(); void x5(); void x6(); void x7(); void x8(); void x9(); void x10(); void x11();
            [PreserveSig] int GetProcessId(out uint pid);
            [PreserveSig] int IsSystemSoundsSession();
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float v, IntPtr ctx);
            [PreserveSig] int GetMasterVolume(out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float v); }

        [StructLayout(LayoutKind.Sequential)] struct BASICA { public IntPtr a, b, c, d; public IntPtr pid, padre; }
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr p, int que, ref BASICA b, int cb, out int n);

        // WhatsApp, Teams y otros suenan desde el motor web de Edge: quien interesa es el programa que lo abrió.
        static string Dueno(uint pid)
        {
            string r = "";
            for (int i = 0; i < 5 && pid != 0; i++)
            {
                r = Nativo.RutaDePid(pid);
                if (!r.EndsWith("\\msedgewebview2.exe", StringComparison.OrdinalIgnoreCase)) break;
                IntPtr p = Nativo.OpenProcess(0x1000, false, pid);
                if (p == IntPtr.Zero) break;
                BASICA b = new BASICA();
                int n;
                bool ok = NtQueryInformationProcess(p, 0, ref b, Marshal.SizeOf(typeof(BASICA)), out n) == 0;
                Nativo.CloseHandle(p);
                if (!ok) break;
                pid = (uint)b.padre.ToInt64();
            }
            return r;
        }

        // Los juegos con antitrampas no dejan ver su ruta: al menos se sabe cómo se llaman.
        static string NombreDePid(uint pid)
        {
            try { using (System.Diagnostics.Process p = System.Diagnostics.Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return ""; }
        }

        static bool avisado;

        // Los programas con sonido abierto ahora mismo, uno por programa. Se miran todas las salidas
        // (parlantes, audífonos, monitor…), porque cada programa puede estar usando una distinta.
        public static List<Suena> Leer()
        {
            Dictionary<string, Suena> d = new Dictionary<string, Suena>(StringComparer.OrdinalIgnoreCase);
            object en = null;
            Volumen.IMMDeviceCollection todas = null;
            try
            {
                en = new Volumen.Enumerador();
                int cuantas;
                if (((Volumen.IMMDeviceEnumerator)en).EnumAudioEndpoints(0, 1, out todas) != 0 || todas == null) return new List<Suena>();
                todas.GetCount(out cuantas);
                for (int i = 0; i < cuantas; i++)
                {
                    Volumen.IMMDevice dis;
                    if (todas.Item(i, out dis) != 0 || dis == null) continue;
                    try { DeSalida(dis, d); }
                    catch (Exception e) { if (!avisado) { avisado = true; Registro.Escribir("Volumen por programa", e); } }
                    finally { Marshal.ReleaseComObject(dis); }
                }
            }
            catch (Exception e) { if (!avisado) { avisado = true; Registro.Escribir("Volumen por programa", e); } }
            finally { foreach (object o in new object[] { todas, en }) if (o != null) try { Marshal.ReleaseComObject(o); } catch { } }
            return d.Values.OrderBy(s => s.DelSistema ? 2 : s.Activo ? 0 : 1).ThenBy(s => s.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void DeSalida(Volumen.IMMDevice dis, Dictionary<string, Suena> d)
        {
            object man = null;
            IAudioSessionEnumerator lista = null;
            try
            {
                Guid iid = typeof(IAudioSessionManager2).GUID;
                if (dis.Activate(ref iid, 23, IntPtr.Zero, out man) != 0 || ((IAudioSessionManager2)man).GetSessionEnumerator(out lista) != 0) return;
                int n;
                lista.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    object o;
                    if (lista.GetSession(i, out o) != 0 || o == null) continue;
                    try
                    {
                        IAudioSessionControl2 c = (IAudioSessionControl2)o;
                        int estado;
                        uint pid;
                        c.GetState(out estado);
                        c.GetProcessId(out pid);
                        bool sis = c.IsSystemSoundsSession() == 0 || pid == 0;
                        if (estado == 2) { Marshal.ReleaseComObject(o); continue; } // terminó
                        string r = sis ? "" : Dueno(pid), nombre = sis ? "Sonidos de Windows" : r.Length > 0 ? PanelBandeja.NombreDe(r) : NombreDePid(pid);
                        if (nombre.Length == 0) nombre = "Programa " + pid;
                        string k = sis ? "" : r.Length > 0 ? r : "?" + nombre;
                        Suena s;
                        if (!d.TryGetValue(k, out s)) d[k] = s = new Suena { Clave = k, Ruta = r, DelSistema = sis, Nombre = nombre };
                        s.Sesiones.Add(o);
                        s.Activo |= estado == 1;
                    }
                    catch (Exception e)
                    {
                        Marshal.ReleaseComObject(o);
                        if (!avisado) { avisado = true; Registro.Escribir("Sesión de sonido", e); }
                    }
                }
            }
            finally { foreach (object o in new object[] { lista, man }) if (o != null) try { Marshal.ReleaseComObject(o); } catch { } }
        }
    }

    // ---------------- Ecualizador ----------------
    static class Ecualizador
    {
        public static readonly double[] Bandas = { 60, 170, 500, 1500, 5000, 12000 };
        public static readonly string[] Letreros = { "60", "170", "500", "1,5k", "5k", "12k" };
        public const double MAX = 12;
        public const string MIO = "Mi ajuste";
        public static readonly KeyValuePair<string, double[]>[] Sugeridos =
        {
            P("Plano", 0, 0, 0, 0, 0, 0), P("Música", 4, 2, -1, 0, 2.5, 4), P("Más graves", 7, 4.5, 1, 0, 0, 0), P("Más brillo", -1, 0, 0, 1.5, 4, 6),
            P("Voces claras", -4, -1, 2, 4.5, 3, 0), P("Cine", 5, 2, 0, 2, 2, 3), P("Juegos", 3, 0, -1.5, 2.5, 5, 3), P("Noche", -6, -2, 1.5, 3, 1, -2)
        };
        static KeyValuePair<string, double[]> P(string n, params double[] v) { return new KeyValuePair<string, double[]>(n, v); }

        public static string Nombre { get { string n = Config.Actual.Eq; return n == MIO || Sugeridos.Any(s => s.Key == n) ? n : "Plano"; } }
        public static double[] Actual
        {
            get
            {
                string n = Nombre;
                double[] v = n == MIO ? Config.Actual.EqMio : Sugeridos.First(s => s.Key == n).Value;
                return v != null && v.Length == Bandas.Length ? (double[])v.Clone() : new double[Bandas.Length];
            }
        }

        static string Carpeta
        {
            get
            {
                try
                {
                    using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (RegistryKey k = b.OpenSubKey(@"SOFTWARE\EqualizerAPO"))
                    {
                        string c = k == null ? null : k.GetValue("ConfigPath") as string;
                        if (c != null && Directory.Exists(c)) return c;
                    }
                }
                catch { }
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"EqualizerAPO\config");
                return Directory.Exists(d) ? d : null;
            }
        }
        public static bool Instalado { get { return Carpeta != null; } }

        // Curva suave que pasa por las seis bandas. t = 0…5
        public static double Curva(double[] v, double t)
        {
            int i = Math.Max(0, Math.Min(v.Length - 2, (int)Math.Floor(t)));
            double u = Math.Max(0, Math.Min(1, t - i));
            double a = v[Math.Max(0, i - 1)], b = v[i], c = v[i + 1], d = v[Math.Min(v.Length - 1, i + 2)];
            // Pendientes limitadas: la curva no se pasa de los puntos.
            double m1 = (b - a) * (c - b) <= 0 ? 0 : 2 * (b - a) * (c - b) / (c - a), m2 = (c - b) * (d - c) <= 0 ? 0 : 2 * (c - b) * (d - c) / (d - b);
            if (i == 0) m1 = (c - b) * .6;
            if (i == v.Length - 2) m2 = (c - b) * .6;
            double u2 = u * u, u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * b + (u3 - 2 * u2 + u) * m1 + (-2 * u3 + 3 * u2) * c + (u3 - u2) * m2;
        }

        public static string Texto(double[] v)
        {
            StringBuilder s = new StringBuilder("# Lo escribe Escritorio DM; se reemplaza al mover el ecualizador\r\n");
            if (v.All(x => Math.Abs(x) < .05)) return s.ToString();
            CultureInfo I = CultureInfo.InvariantCulture;
            List<string> l = new List<string>();
            double max = 0;
            for (int k = 0; k <= 20; k++)
            {
                double t = k / 4.0;
                int i = Math.Min(4, (int)t);
                double f = Bandas[i] * Math.Pow(Bandas[i + 1] / Bandas[i], t - i), g = Curva(v, t);
                max = Math.Max(max, g);
                l.Add(f.ToString("0.##", I) + " " + g.ToString("0.##", I));
            }
            // Se baja el conjunto lo que suba la banda más alta: así no distorsiona.
            if (max > 0) s.Append("Preamp: -" + max.ToString("0.##", I) + " dB\r\n");
            return s.Append("GraphicEQ: " + string.Join("; ", l) + "\r\n").ToString();
        }

        const string ARCHIVO = "EscritorioDM.txt";
        static DispatcherTimer pronto;

        public static void Elegir(string nombre, double[] mio)
        {
            Config.Actual.Eq = nombre;
            if (mio != null) Config.Actual.EqMio = mio;
            Config.Actual.GuardarLuego();
            if (pronto == null) { pronto = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) }; pronto.Tick += delegate { pronto.Stop(); Escribir(); }; }
            if (!pronto.IsEnabled) pronto.Start(); // mientras se arrastra se oye el cambio, sin escribir cien veces
        }

        static void Escribir()
        {
            string c = Carpeta;
            if (c == null) return;
            try
            {
                File.WriteAllText(Path.Combine(c, ARCHIVO), Texto(Actual), new UTF8Encoding(false));
                // En el archivo principal solo se agrega una línea; lo demás que tenga no se toca.
                string p = Path.Combine(c, "config.txt");
                string viejo = File.Exists(p) ? File.ReadAllText(p) : "";
                if (viejo.IndexOf("Include: " + ARCHIVO, StringComparison.OrdinalIgnoreCase) < 0)
                    File.AppendAllText(p, (viejo.Length > 0 && !viejo.EndsWith("\n") ? "\r\n" : "") + "Include: " + ARCHIVO + "\r\n");
            }
            catch (Exception e)
            {
                Registro.Escribir("Ecualizador", e);
                Dialogo.Preguntar("No se pudo guardar el ecualizador", "Windows no permitió escribir en la carpeta de Equalizer APO:\n" + c, "Entendido", null);
            }
        }

        public static void Instalar()
        {
            if (Dialogo.Preguntar("Falta una pieza para ecualizar", "Windows no tiene un ecualizador para todo el sonido. Equalizer APO es gratuito, de código abierto, y lo hace por dentro del sistema.\nAl instalarlo, marca tus parlantes o audífonos en la lista que aparece y reinicia el PC. Después, este ecualizador funcionará solo.", "Abrir la página", "Ahora no"))
                Aplicaciones.Abrir(null, "https://sourceforge.net/projects/equalizerapo/", false);
        }
    }

    // ---------------- Panel ----------------
    // Se despliega debajo del volumen: un renglón por programa y la curva del ecualizador.
    class PanelSonido : StackPanel
    {
        readonly StackPanel filas = new StackPanel();
        readonly DispatcherTimer vivo;
        List<Suena> lista = new List<Suena>();
        int vuelta;

        public PanelSonido(Action cerrarPanel)
        {
            Margin = new Thickness(0, 10, 0, 0);
            Children.Add(Movimiento.Rueda(new ScrollViewer { Content = filas, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }));
            DockPanel t = new DockPanel { Margin = new Thickness(8, 12, 0, 2) };
            TextBlock elegido = Estilo.Txt(Ecualizador.Nombre, 13, Estilo.AcentoTexto, true);
            Action alMenu = null;
            Border menu = Estilo.Boton(elegido, new Thickness(9, 4, 9, 5), 9, delegate { alMenu(); });
            DockPanel.SetDock(menu, System.Windows.Controls.Dock.Right);
            t.Children.Add(menu);
            t.Children.Add(Estilo.Txt("Ecualizador", 13, Estilo.Texto, true));
            Children.Add(t);
            CurvaEq q = new CurvaEq(Ecualizador.Actual) { Height = 118 };
            Children.Add(q);
            bool hay = Ecualizador.Instalado;
            if (!hay)
            {
                q.Visibility = Visibility.Collapsed; // sin el motor, un solo renglón discreto
                elegido.Text = "Activar…";
            }
            q.Cambio += delegate(double[] v) { elegido.Text = Ecualizador.MIO; Ecualizador.Elegir(Ecualizador.MIO, v); };
            // Los sugeridos aparecen aquí mismo, en lugar de la curva, y se van al elegir uno.
            WrapPanel sug = new WrapPanel { Margin = new Thickness(2, 6, 0, 4), Visibility = Visibility.Collapsed };
            sug.MouseLeave += delegate { q.Poner(Ecualizador.Actual); };
            Action<bool> ver = delegate(bool si)
            {
                if (si)
                {
                    sug.Children.Clear();
                    List<string> ns = Ecualizador.Sugeridos.Select(x => x.Key).ToList();
                    if (Config.Actual.EqMio != null) ns.Add(Ecualizador.MIO);
                    foreach (string n in ns)
                    {
                        string cual = n;
                        bool es = n == Ecualizador.Nombre;
                        Border b = Estilo.Boton(Estilo.Txt(n, 12.5, es ? Brushes.White : Estilo.Texto, es), new Thickness(11, 6, 11, 7), 14, delegate { Ecualizador.Elegir(cual, null); elegido.Text = cual; q.Poner(Ecualizador.Actual); sug.Visibility = Visibility.Collapsed; });
                        Border f = new Border { Child = b, CornerRadius = new CornerRadius(14), Background = es ? Estilo.Acento : Estilo.Tarjeta, Margin = new Thickness(0, 0, 6, 6) };
                        b.MouseEnter += delegate { q.Poner(cual == Ecualizador.MIO ? Config.Actual.EqMio : Ecualizador.Sugeridos.First(x => x.Key == cual).Value); }; // se ve la forma antes de elegir
                        sug.Children.Add(f);
                    }
                }
                sug.Visibility = si ? Visibility.Visible : Visibility.Collapsed;
            };
            alMenu = delegate
            {
                if (hay) { ver(sug.Visibility != Visibility.Visible); return; }
                cerrarPanel();
                Ecualizador.Instalar();
            };
            Children.Add(sug);

            vivo = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
            vivo.Tick += delegate
            {
                if (++vuelta % 28 == 0) Leer(); // cada dos segundos, por si algo empezó o dejó de sonar
                foreach (RenglonVolumen r in filas.Children.OfType<RenglonVolumen>()) r.Latir();
            };
            vivo.Start();
            Leer();
        }

        public void Soltar() { vivo.Stop(); foreach (Suena s in lista) s.Soltar(); lista.Clear(); }

        void Leer()
        {
            if (Mouse.LeftButton == MouseButtonState.Pressed) return;
            List<Suena> l = Mezclador.Leer();
#if PRUEBA
            if (l.Count == 0) foreach (string n in new[] { "Spotify", "Google Chrome", "Discord" }) l.Add(new Suena { Nombre = n, Clave = n, Ruta = "C:\\windows\\notepad.exe", Activo = true });
#endif
            // Los mismos programas conservan su renglón: nada parpadea.
            if (filas.Children.Count > 0 && l.Count == lista.Count && l.Select(s => s.Clave).OrderBy(s => s).SequenceEqual(lista.Select(s => s.Clave).OrderBy(s => s)))
            {
                foreach (RenglonVolumen r in filas.Children.OfType<RenglonVolumen>()) r.Cambiar(l.First(s => s.Clave == r.S.Clave));
                foreach (Suena s in lista) s.Soltar();
                lista = l;
                return;
            }
            foreach (Suena s in lista) s.Soltar();
            lista = l;
            filas.Children.Clear();
            foreach (Suena s in l) filas.Children.Add(new RenglonVolumen(s));
            if (l.Count == 0) { TextBlock v = Estilo.Txt("Ningún programa está sonando", 12.5, Estilo.Suave, false); v.Margin = new Thickness(8, 4, 0, 2); filas.Children.Add(v); }
        }
    }

    // El renglón entero es el control: se arrastra para el volumen y un clic en el icono lo silencia.
    class RenglonVolumen : FrameworkElement
    {
        public Suena S;
        ImageSource icono;
        double valor, pico;
        bool mudo, encima;

        public RenglonVolumen(Suena s)
        {
            Height = 36;
            Margin = new Thickness(0, 0, 0, 6);
            Cursor = Cursors.Hand;
            Cambiar(s);
            App a = s.Ruta.Length > 0 ? Aplicaciones.PorDestino(s.Ruta) : null;
            if (s.Ruta.Length > 0) Iconos.Pedir(a != null ? a.RutaIcono : s.Ruta, (int)(22 * Nativo.EscalaMayor()), delegate(ImageSource q) { icono = q; InvalidateVisual(); });
        }

        public void Cambiar(Suena s)
        {
            S = s;
            double v = Math.Round(s.Nivel);
            bool m = s.Mudo;
            if (v == valor && m == mudo) return;
            valor = v; mudo = m;
            InvalidateVisual();
        }

        public void Latir()
        {
            double p = mudo ? 0 : S.Pico, n = p > pico ? p : pico * .72; // sube de golpe y baja suave
            if (n < .01) n = 0;
            if (Math.Abs(n - pico) < .004) return;
            pico = n;
            InvalidateVisual();
        }

        static FormattedText F(string s, double t, Brush b, double max)
        {
#pragma warning disable 618
            FormattedText f = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Estilo.Fuente, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal), t, b);
#pragma warning restore 618
            if (max > 0) { f.MaxTextWidth = max; f.MaxLineCount = 1; f.Trimming = TextTrimming.CharacterEllipsis; }
            return f;
        }

        protected override void OnRender(DrawingContext d)
        {
            Rect r = new Rect(RenderSize);
            double x = r.Width * valor / 100;
            d.PushClip(new RectangleGeometry(r, 13, 13));
            d.DrawRectangle(Estilo.Tarjeta, null, r);
            if (!mudo)
            {
                d.DrawRectangle(Estilo.Presionado, null, new Rect(0, 0, x, r.Height));
                if (pico > 0) d.DrawRectangle(Estilo.Acento, null, new Rect(0, r.Height - 2.5, x * Math.Min(1, pico), 2.5)); // lo que suena ahora
            }
            d.Pop();
            d.PushOpacity(mudo ? .4 : 1);
            Rect q = new Rect(11, 7, 22, 22);
            if (icono != null) d.DrawImage(icono, q);
            else Trazado(d, Trazo.Volumen, q, Estilo.Texto);
            d.Pop();
            string num = mudo ? "Silenciado" : Math.Round(valor) + "%";
            FormattedText n = F(num, 12, Estilo.Suave, 0);
            bool dice = mudo || encima || IsMouseCaptured;
            FormattedText t = F(S.Nombre, 13, mudo ? Estilo.Suave : Estilo.Texto, Math.Max(40, r.Width - 56 - (dice ? n.Width + 10 : 0)));
            d.DrawText(t, new Point(43, (r.Height - t.Height) / 2 - .5));
            if (dice) d.DrawText(n, new Point(r.Width - 12 - n.Width, (r.Height - n.Height) / 2));
        }

        static void Trazado(DrawingContext d, string s, Rect q, Brush b)
        {
            d.PushTransform(new MatrixTransform(q.Width / 24, 0, 0, q.Height / 24, q.X, q.Y));
            d.DrawGeometry(null, new Pen(b, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(s));
            d.Pop();
        }

        void Poner(double v)
        {
            v = Math.Round(Math.Max(0, Math.Min(100, v)));
            if (v == valor && !mudo) return;
            if (mudo) { mudo = false; S.Mudo = false; }
            valor = v;
            S.Nivel = v;
            InvalidateVisual();
        }

        double x0;
        bool enIcono;
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            x0 = e.GetPosition(this).X;
            enIcono = x0 < 38;
            CaptureMouse();
            if (!enIcono) Poner(x0 / ActualWidth * 100);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!IsMouseCaptured) return;
            double x = e.GetPosition(this).X;
            if (enIcono && Math.Abs(x - x0) < 5) return;
            enIcono = false;
            Poner(x / ActualWidth * 100);
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!IsMouseCaptured) return;
            ReleaseMouseCapture();
            if (enIcono) { mudo = !mudo; S.Mudo = mudo; }
            InvalidateVisual();
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { e.Handled = true; Poner(valor + (e.Delta > 0 ? 4 : -4)); }
        protected override void OnMouseEnter(MouseEventArgs e) { encima = true; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { encima = false; InvalidateVisual(); }
    }

    // La curva es el ecualizador: se arrastran sus seis puntos. Doble clic deja uno en cero.
    class CurvaEq : FrameworkElement
    {
        double[] v, desde, hasta;
        DateTime cuando;
        int toca = -1;
        bool anima;
        public event Action<double[]> Cambio;

        public CurvaEq(double[] inicial) { v = (double[])inicial.Clone(); Cursor = Cursors.Hand; Unloaded += delegate { Parar(); }; }

        // Pasa de una forma a otra con suavidad.
        public void Poner(double[] n)
        {
            if (n == null || IsMouseCaptured) return;
            desde = (double[])v.Clone(); hasta = (double[])n.Clone();
            cuando = DateTime.Now;
            if (!anima) { anima = true; CompositionTarget.Rendering += Cuadro; }
        }
        void Parar() { if (anima) { anima = false; CompositionTarget.Rendering -= Cuadro; } }
        void Cuadro(object s, EventArgs e)
        {
            double t = Math.Min(1, (DateTime.Now - cuando).TotalMilliseconds / 220), k = 1 - Math.Pow(1 - t, 3);
            for (int i = 0; i < v.Length; i++) v[i] = desde[i] + (hasta[i] - desde[i]) * k;
            InvalidateVisual();
            if (t >= 1) Parar();
        }

        double Alto { get { return ActualHeight - 22; } }
        double X(double t) { return 22 + (ActualWidth - 44) * t / 5; }
        double Y(double g) { return 8 + (Alto - 16) * (.5 - g / (2 * Ecualizador.MAX)); }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRoundedRectangle(Estilo.Tarjeta, null, new Rect(0, 0, ActualWidth, Alto), 14, 14);
            Pen cero = new Pen(Estilo.Borde, 1);
            d.DrawLine(cero, new Point(14, Math.Round(Y(0)) + .5), new Point(ActualWidth - 14, Math.Round(Y(0)) + .5));
            StreamGeometry linea = new StreamGeometry(), area = new StreamGeometry();
            using (StreamGeometryContext a = linea.Open())
            using (StreamGeometryContext b = area.Open())
            {
                b.BeginFigure(new Point(X(0), Y(0)), true, true);
                for (int i = 0; i <= 80; i++)
                {
                    Point p = new Point(X(i / 16.0), Y(Ecualizador.Curva(v, i / 16.0)));
                    if (i == 0) a.BeginFigure(p, false, false); else a.LineTo(p, true, true);
                    b.LineTo(p, false, false);
                }
                b.LineTo(new Point(X(5), Y(0)), false, false);
            }
            Color c = Estilo.ColorAcento;
            d.DrawGeometry(new SolidColorBrush(Color.FromArgb(46, c.R, c.G, c.B)), null, area);
            d.DrawGeometry(null, new Pen(Estilo.Acento, 2.2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, linea);
            for (int i = 0; i < v.Length; i++)
            {
                Point p = new Point(X(i), Y(v[i]));
                bool es = toca == i;
                d.DrawEllipse(Brushes.White, new Pen(Estilo.Acento, es ? 2.4 : 2), p, es ? 7 : 4.6, es ? 7 : 4.6);
#pragma warning disable 618
                FormattedText t = new FormattedText(es ? (v[i] > .04 ? "+" : "") + v[i].ToString("0.#", Textos.Cultura) + " dB" : Ecualizador.Letreros[i], CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(Estilo.Fuente, FontStyles.Normal, es ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), 10.5, es ? Estilo.Texto : Estilo.Suave);
#pragma warning restore 618
                d.DrawText(t, new Point(X(i) - t.Width / 2, Alto + 5));
            }
        }

        int Cerca(Point p) { return Math.Max(0, Math.Min(v.Length - 1, (int)Math.Round((p.X - 22) / (ActualWidth - 44) * 5))); }

        void Mover(double g)
        {
            g = Math.Max(-Ecualizador.MAX, Math.Min(Ecualizador.MAX, Math.Round(g * 2) / 2));
            if (Math.Abs(g) < .7) g = 0; // se pega al centro
            if (g == v[toca]) return;
            v[toca] = g;
            InvalidateVisual();
            if (Cambio != null) Cambio((double[])v.Clone());
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            Parar();
            toca = Cerca(e.GetPosition(this));
            if (e.ClickCount == 2) { Mover(0); return; }
            CaptureMouse();
            Mover((.5 - (e.GetPosition(this).Y - 8) / (Alto - 16)) * 2 * Ecualizador.MAX);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (IsMouseCaptured) { Mover((.5 - (p.Y - 8) / (Alto - 16)) * 2 * Ecualizador.MAX); return; }
            int n = Cerca(p);
            if (n != toca) { toca = n; InvalidateVisual(); }
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) ReleaseMouseCapture(); }
        protected override void OnMouseLeave(MouseEventArgs e) { if (!IsMouseCaptured) { toca = -1; InvalidateVisual(); } }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { e.Handled = true; toca = Cerca(e.GetPosition(this)); Parar(); Mover(v[toca] + (e.Delta > 0 ? 1 : -1)); }
    }
}
