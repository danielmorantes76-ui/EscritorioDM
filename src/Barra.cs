// Barra superior: app activa a la izquierda, reloj al centro, estado a la derecha.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EscritorioDM
{
    class Barra : VentanaBase
    {
        public const double ALTO = 30;
        public readonly Monitor Mon;
        uint msgBarra, msgExplorador;
        bool registrada;
        TextBlock app, titulo, reloj, bateria, volTexto;
        StackPanel ciudades, estado;
        ContentControl red, vol;
        DispatcherTimer minuto;
        DateTime hoyVisto, pintada;
        int ultRed = -1, ultVol = -2;
        bool ultMudo;

        public Barra(Monitor m) : base(true, true)
        {
            Mon = m;
            Title = "Barra superior";
            Topmost = true;
            Ubicar(m, m.Area.L, m.Area.T, m.Area.Ancho, Math.Round(ALTO * m.Escala));
            Construir();
            Ventanas.Cambio += MostrarActiva;
            Estilo.Cambio += Construir;
            Vidrio.Cambio += PintarFondo;
            minuto = new DispatcherTimer(DispatcherPriority.Normal);
            minuto.Tick += delegate { Hora(); };
            EstadoSistema.Cambio += Pintar;
            Hora();
            Pintar();
        }

        Border fondo, bandeja;
        public double CentroBandeja { get { return bandeja.TranslatePoint(new Point(bandeja.ActualWidth / 2, 0), this).X; } }

        void PintarFondo()
        {
            double e = Mon.Escala;
            fondo.Background = Vidrio.Pincel(0, 0, Mon.Area.Ancho / e, Mon.Area.Alto / e);
        }

        void Construir()
        {
            ultRed = -1; ultVol = -2;
            Thickness pad = new Thickness(8, 2, 8, 3), fuera = new Thickness(1, 3, 1, 3);
            DockPanel g = new DockPanel { LastChildFill = true, Margin = new Thickness(6, 0, 6, 0) };

            // Derecha, de afuera hacia adentro
            reloj = Estilo.Txt("", 13.5, Estilo.Texto, false);
            Derecha(g, Estilo.Boton(reloj, pad, 6, delegate { Calendario.Alternar(this); }), fuera);

            red = new ContentControl { Focusable = false };
            vol = new ContentControl { Focusable = false, Margin = new Thickness(11, 0, 0, 0) };
            volTexto = Estilo.Txt("", 12.5, Estilo.Texto, false);
            volTexto.Margin = new Thickness(4, 0, 0, 0);
            bateria = Estilo.Txt("", 12.5, Estilo.Texto, false);
            bateria.Margin = new Thickness(11, 0, 0, 0);
            estado = new StackPanel { Orientation = Orientation.Horizontal };
            estado.Children.Add(red); estado.Children.Add(vol); estado.Children.Add(volTexto); estado.Children.Add(bateria);
            Border es = Estilo.Boton(estado, pad, 6, delegate { Control.Alternar(this); });
            es.ToolTip = Estilo.Pista("Centro de control · la rueda cambia el volumen");
            es.MouseWheel += delegate(object s, MouseWheelEventArgs e) { Volumen.Sumar(e.Delta > 0 ? 2 : -2); Estado(); };
            es.MouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) { Volumen.AlternarMudo(); Estado(); } };
            Derecha(g, es, fuera);

            Border lu = Estilo.Boton(Trazo.Crear(Trazo.Lupa, 16, Estilo.Texto), new Thickness(7, 2, 7, 2), 6, Programa.AlternarInicio);
            lu.ToolTip = Estilo.Pista("Buscar (tecla Windows)");
            Derecha(g, lu, fuera);
            Border bj = Estilo.Boton(Trazo.Crear(Trazo.Bandeja, 16, Estilo.Texto), new Thickness(6, 2, 6, 2), 6, delegate { PanelBandeja.Alternar(this); });
            bandeja = bj;
            bj.ToolTip = Estilo.Pista("Programas en segundo plano");
            Derecha(g, bj, fuera);
            ciudades = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            ciudades.MouseRightButtonUp += delegate { MenuRelojes(); };
            Derecha(g, ciudades, new Thickness(0, 0, 8, 0));

            // Izquierda
            Border logo = Estilo.Boton(Marca(), new Thickness(9, 2, 9, 3), 6, MenuSistema);
            logo.Margin = fuera;
            g.Children.Add(logo);
            Border vv = Estilo.Boton(Trazo.Crear(Trazo.Ventanas, 17, Estilo.Texto), new Thickness(7, 2, 7, 2), 6, delegate { Vista.Alternar(Mon); });
            vv.ToolTip = Estilo.Pista("Ver todas las ventanas");
            vv.Margin = fuera;
            g.Children.Add(vv);
            app = Estilo.Txt("", 13.5, Estilo.Texto, true);
            app.Margin = new Thickness(8, 0, 0, 1);
            app.MaxWidth = 260;
            titulo = Estilo.Txt("", 13.5, Estilo.Suave, false);
            titulo.Margin = new Thickness(16, 0, 20, 1);
            g.Children.Add(app);
            g.Children.Add(titulo);

            fondo = new Border { Child = new Border { Background = Estilo.Tinte, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(0, 0, 0, 1), Child = g } };
            Grid todo = new Grid();
            todo.Children.Add(fondo);
            if (Config.Actual.EsquinaActiva)
            {
                Border esq = new Border { Width = 3, Height = 3, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                esq.MouseEnter += delegate { if (Mouse.LeftButton == MouseButtonState.Released) Vista.Alternar(Mon); };
                todo.Children.Add(esq);
            }
            Content = todo;
            PintarFondo();
            MostrarActiva();
            if (minuto != null) { Hora(); Pintar(); }
        }

        static void Derecha(DockPanel g, FrameworkElement x, Thickness margen)
        {
            x.Margin = margen;
            DockPanel.SetDock(x, System.Windows.Controls.Dock.Right);
            g.Children.Add(x);
        }

        // Si hay un logo.png junto al programa se usa; si no, las letras.
        static UIElement Marca()
        {
            ImageSource lg = Logo(54);
            if (lg != null)
            {
                Image i = new Image { Source = lg, Height = 18 };
                RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
                return i;
            }
            TextBlock t = Estilo.Txt("DM", 13.5, Estilo.Texto, true);
            t.FontWeight = FontWeights.Bold;
            return t;
        }

        public static ImageSource Logo(int alto)
        {
            string f = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Programa.Ejecutable), "logo.png");
            if (System.IO.File.Exists(f))
                try
                {
                    System.Windows.Media.Imaging.BitmapImage b = new System.Windows.Media.Imaging.BitmapImage();
                    b.BeginInit();
                    b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    b.DecodePixelHeight = alto;
                    b.UriSource = new Uri(f);
                    b.EndInit();
                    return b;
                }
                catch (Exception e) { Registro.Escribir("logo.png", e); }
            return null;
        }

        void MostrarActiva()
        {
            Ventana v = Ventanas.Activa;
            if (v == null) { app.Text = "Escritorio"; titulo.Text = ""; return; }
            string n = Ventanas.NombreDe(v);
            if (app.Text != n) app.Text = n;
            string t = v.Titulo;
            if (t.EndsWith(n, StringComparison.OrdinalIgnoreCase)) t = t.Substring(0, t.Length - n.Length).TrimEnd(' ', '-', '—', '–', '|');
            if (titulo.Text != t) titulo.Text = t;
        }

        // Se despierta solo cuando cambia el minuto.
        void Hora()
        {
            DateTime n = DateTime.Now;
            if (hoyVisto != n.Date) { if (hoyVisto != DateTime.MinValue && Mon.Principal) Dispatcher.BeginInvoke(new Action(Programa.DiaNuevo)); hoyVisto = n.Date; }
            pintada = n;
            reloj.Text = Textos.Fecha(n) + "   " + Textos.Hora(n);
            ciudades.Children.Clear();
            if (Config.Actual.MostrarCiudades)
                foreach (Ciudad c in Config.Actual.Ciudades)
                {
                    DateTime t;
                    if (!Textos.En(c, out t)) continue;
                    int dif = (t.Date - n.Date).Days;
                    TextBlock a = Estilo.Txt(c.Nombre, 12, Estilo.Suave, false);
                    a.Margin = new Thickness(12, 0, 5, 0);
                    ciudades.Children.Add(a);
                    ciudades.Children.Add(Estilo.Txt(Textos.Hora(t) + (dif > 0 ? " +" + dif : dif < 0 ? " " + dif : ""), 12, Estilo.Texto, false));
                }
            minuto.Interval = TimeSpan.FromMilliseconds(60000 - (n.Second * 1000 + n.Millisecond) + 20);
            minuto.Start();
        }

        public void Estado() { EstadoSistema.Pedir(); }

        void Pintar()
        {
            DateTime n = DateTime.Now;
            if (n.Minute != pintada.Minute || n.Date != pintada.Date || n.Hour != pintada.Hour) Hora(); // volvió de suspensión o cambió la hora
            int r = EstadoSistema.TipoRed;
            if (r != ultRed) { ultRed = r; red.Content = Trazo.Crear(r == 2 ? Trazo.Wifi : r == 1 ? Trazo.Cable : Trazo.SinRed, 16, Estilo.Texto); }
            bool mudo = EstadoSistema.Mudo;
            int v = EstadoSistema.Nivel;
            if (v != ultVol || mudo != ultMudo)
            {
                ultVol = v; ultMudo = mudo;
                vol.Content = Trazo.Crear(mudo || v <= 0 ? Trazo.Mudo : v < 50 ? Trazo.VolumenBajo : Trazo.Volumen, 16, Estilo.Texto);
                volTexto.Text = v < 0 || mudo ? "" : v + "%";
            }
            Nativo.ENERGIA e;
            if (Nativo.GetSystemPowerStatus(out e) && (e.Flag & 128) == 0 && e.Porcentaje <= 100)
            {
                bateria.Text = (e.AC == 1 ? "⚡" : "") + e.Porcentaje + "%";
                bateria.Foreground = e.Porcentaje <= 15 && e.AC != 1 ? Brushes.OrangeRed : Estilo.Texto;
                bateria.Visibility = Visibility.Visible;
            }
            else bateria.Visibility = Visibility.Collapsed;
        }

        static void MenuRelojes()
        {
            List<Opcion> l = new List<Opcion>();
            foreach (Ciudad c in Config.Actual.Ciudades) { Ciudad x = c; l.Add(new Opcion { Texto = "Quitar " + c.Nombre, Accion = delegate { Relojes.Quitar(x); } }); }
            l.Add(Opcion.Linea);
            l.Add(new Opcion { Texto = "Agregar ciudad…", Accion = Ajustes.AbrirRelojes });
            l.Add(new Opcion { Texto = "Ocultar relojes", Accion = delegate { Config.Actual.MostrarCiudades = false; Config.Actual.Aplicar(); } });
            POINT p;
            Nativo.GetCursorPos(out p);
            Menu.Mostrar(l, p.X, p.Y + 14, false);
        }

        void MenuSistema()
        {
            double e = Mon.Escala;
            Menu.Mostrar(MenuEnergia(true), Mon.Area.L + 8 * e, Mon.Area.T + (ALTO + 5) * e, false);
        }

        public static List<Opcion> MenuEnergia(bool completo)
        {
            List<Opcion> l = new List<Opcion>();
            if (completo)
            {
                l.Add(new Opcion { Texto = "Ajustes del escritorio…", Accion = Ajustes.Abrir });
                l.Add(new Opcion { Texto = "Configuración de Windows", Accion = delegate { Aplicaciones.Abrir(null, "ms-settings:", false); } });
                l.Add(new Opcion { Texto = "Administrador de tareas", Accion = delegate { Aplicaciones.Abrir(null, "taskmgr.exe", false); } });
                l.Add(Opcion.Linea);
            }
            l.Add(new Opcion { Texto = "Bloquear", Accion = delegate { Nativo.LockWorkStation(); } });
            l.Add(new Opcion { Texto = "Suspender", Accion = delegate { Nativo.SetSuspendState(false, false, false); } });
            l.Add(Opcion.Linea);
            l.Add(new Opcion { Texto = "Cerrar sesión…", Accion = delegate { Apagar("cerrar la sesión", "/l"); } });
            l.Add(new Opcion { Texto = "Reiniciar…", Accion = delegate { Apagar("reiniciar", "/r /t 0"); } });
            l.Add(new Opcion { Texto = "Apagar…", Accion = delegate { Apagar("apagar", "/s /t 0"); } });
            if (completo)
            {
                l.Add(Opcion.Linea);
                l.Add(new Opcion { Texto = "Reportar un problema…", Accion = Informe.Copiar });
                l.Add(new Opcion { Texto = "Salir y volver al escritorio de Windows", Accion = Programa.Salir });
            }
            return l;
        }

        static void Apagar(string que, string args)
        {
            if (!Dialogo.Preguntar("¿" + char.ToUpper(que[0]) + que.Substring(1) + "?", "Guarda tu trabajo antes de continuar.", char.ToUpper(que[0]) + que.Substring(1), "Cancelar")) return;
            ProcessStartInfo i = new ProcessStartInfo("shutdown.exe", args) { CreateNoWindow = true, UseShellExecute = false };
            Process.Start(i);
        }

        // ---- Espacio reservado arriba ----
        Nativo.APPBARDATA Datos()
        {
            Nativo.APPBARDATA d = new Nativo.APPBARDATA();
            d.cb = Marshal.SizeOf(typeof(Nativo.APPBARDATA));
            d.h = Handle; d.msg = msgBarra; d.borde = 1;
            return d;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            msgBarra = Nativo.RegisterWindowMessage("DM_Barra");
            msgExplorador = Nativo.RegisterWindowMessage("TaskbarCreated");
            Registrar();
        }

        void Registrar()
        {
            Nativo.APPBARDATA d = Datos();
            Nativo.SHAppBarMessage(0, ref d);
            registrada = true;
            Colocar();
        }

        void Colocar()
        {
            Nativo.APPBARDATA d = Datos();
            int alto = (int)Math.Round(ALTO * Mon.Escala);
            d.rc = new RECT(Mon.Area.L, Mon.Area.T, Mon.Area.R, Mon.Area.T + alto);
            Nativo.SHAppBarMessage(2, ref d);
            d.rc.B = d.rc.T + alto;
            Nativo.SHAppBarMessage(3, ref d);
        }

        protected override IntPtr Mensajes(IntPtr h, int m, IntPtr w, IntPtr l, ref bool listo)
        {
            if (m == msgBarra && msgBarra != 0 && (int)w == 1 && registrada) Colocar();
            else if (m == 0x7E && Mon.Principal) Programa.CambioPantallas(); // se conectó o quitó un monitor
            else if (m == msgExplorador && msgExplorador != 0 && Mon.Principal && !Bandeja.AvisoPropio) Programa.ExploradorReiniciado();
            else if (m == 0x21) { listo = true; return new IntPtr(3); }
            return IntPtr.Zero;
        }

        public void AlFrente(bool si)
        {
            Nativo.SetWindowPos(Handle, si ? Nativo.TOPMOST : Nativo.BOTTOM, 0, 0, 0, 0, Nativo.SWP_NOMOVE | Nativo.SWP_NOSIZE | Nativo.SWP_NOACTIVATE);
        }

        protected override void OnClosed(EventArgs e)
        {
            Ventanas.Cambio -= MostrarActiva;
            Estilo.Cambio -= Construir;
            Vidrio.Cambio -= PintarFondo;
            minuto.Stop();
            EstadoSistema.Cambio -= Pintar;
            if (registrada) { Nativo.APPBARDATA d = Datos(); Nativo.SHAppBarMessage(1, ref d); registrada = false; }
            base.OnClosed(e);
        }
    }

    static class Textos
    {
        static readonly CultureInfo Es = new CultureInfo("es-CO");
        public static CultureInfo Cultura { get { return Es; } }
        public static string Fecha(DateTime d) { return d.ToString("ddd", Es).TrimEnd('.') + " " + d.Day + " " + d.ToString("MMM", Es).TrimEnd('.'); }
        public static string Mes(DateTime d) { string s = d.ToString("MMMM yyyy", Es); return char.ToUpper(s[0]) + s.Substring(1); }
        public static string Hora(DateTime d)
        {
            if (Config.Actual.Hora24) return d.ToString("HH:mm");
            int h = d.Hour % 12;
            return (h == 0 ? 12 : h) + ":" + d.Minute.ToString("00") + (d.Hour < 12 ? " a. m." : " p. m.");
        }
        public static bool En(Ciudad c, out DateTime t)
        {
            try { t = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(c.Zona)); return true; }
            catch { t = DateTime.Now; return false; }
        }
    }

    // Calendario con las horas de las ciudades.
    class Calendario : VentanaBase
    {
        static Calendario abierto;
        static DateTime cerradoEn;
        readonly Barra barra;
        DateTime mes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        DateTime elegido = DateTime.Today;
        readonly StackPanel pila = new StackPanel { Width = 280 };
        bool cerrando;

        public static void Alternar(Barra b)
        {
            if (abierto != null) { abierto.Cerrar(); return; }
            // El clic que lo cerró no debe volver a abrirlo.
            if ((DateTime.Now - cerradoEn).TotalMilliseconds < 250) return;
            abierto = new Calendario(b);
            abierto.Show();
            Nativo.TraerAlFrente(abierto.Handle);
            abierto.Activate();
        }

        Calendario(Barra b) : base(false, true)
        {
            barra = b;
            Topmost = true;
            const double W = 320;
            double e = b.Mon.Escala;
            double mw = b.Mon.Area.Ancho / e, mh = b.Mon.Area.Alto / e, x = mw - W - 8, y = Barra.ALTO + 8, so = Estilo.SOMBRA;
            Poner(b.Mon, x - so, y - so, W + 2 * so, double.NaN); SizeToContent = SizeToContent.Height;
            FrameworkElement v = Estilo.Cristal(pila, 22, new Thickness(19, 16, 19, 12), Vidrio.Pincel(x, y, mw, mh));
            Content = v;
            Llenar();
            MouseWheel += delegate(object s, MouseWheelEventArgs a) { Mes(a.Delta > 0 ? -1 : 1); };
            Loaded += delegate { Estilo.Aparecer(v, -8); };
        }

        UIElement dias;
        void Mes(int n)
        {
            mes = mes.AddMonths(n);
            Llenar();
            Movimiento.Entrar((FrameworkElement)dias, n * 22, 0, 260);
        }

        void Llenar()
        {
            pila.Children.Clear();
            DockPanel cab = new DockPanel { Margin = new Thickness(6, 0, 0, 10) };
            Border sig = Estilo.Boton(Trazo.Crear(Trazo.Derecha, 17, Estilo.Texto), new Thickness(6), 8, delegate { Mes(1); });
            Border ant = Estilo.Boton(Trazo.Crear(Trazo.Izquierda, 17, Estilo.Texto), new Thickness(6), 8, delegate { Mes(-1); });
            DockPanel.SetDock(sig, System.Windows.Controls.Dock.Right);
            DockPanel.SetDock(ant, System.Windows.Controls.Dock.Right);
            cab.Children.Add(sig); cab.Children.Add(ant);
            cab.Children.Add(Estilo.Txt(Textos.Mes(mes), 15, Estilo.Texto, true));
            pila.Children.Add(cab);

            System.Windows.Controls.Primitives.UniformGrid u = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7 };
            foreach (string s in new[] { "L", "M", "M", "J", "V", "S", "D" }) u.Children.Add(Celda(s, Estilo.Suave, null, false));
            DateTime d = mes.AddDays(-(((int)mes.DayOfWeek + 6) % 7));
            for (int i = 0; i < 42; i++, d = d.AddDays(1))
            {
                bool hoy = d == DateTime.Today, este = d.Month == mes.Month;
                DateTime dia = d;
                string fiesta = Festivos.Del(d);
                bool libre = fiesta != null || d.DayOfWeek == DayOfWeek.Sunday;
                Border c = Celda(d.Day.ToString(), hoy ? Brushes.White : !este ? Estilo.Suave : libre ? Estilo.Rojo : Estilo.Texto, hoy ? Estilo.Rojo : d == elegido ? Estilo.Presionado : Brushes.Transparent, hoy);
                if (!este) c.Opacity = .5;
                if (fiesta != null) c.ToolTip = Estilo.Pista(fiesta);
                List<Evento> es = Agenda.Del(d);
                if (es.Count > 0)
                {
                    Grid g = new Grid();
                    TextBlock num = (TextBlock)c.Child;
                    c.Child = null;
                    g.Children.Add(num);
                    StackPanel puntos = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) };
                    foreach (Evento ev in es.Take(3)) puntos.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Background = hoy ? Brushes.White : ev.Pincel, Margin = new Thickness(1, 0, 1, 0) });
                    g.Children.Add(puntos);
                    c.Child = g;
                }
                c.Cursor = Cursors.Hand;
                c.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs a) { if (a.ClickCount == 2) { Cerrar(); VentanaCalendario.Abrir(dia, true); } else { elegido = dia; Llenar(); } };
                u.Children.Add(c);
            }
            pila.Children.Add(u);
            dias = u;

            // Lo que hay el día elegido
            string fd = Festivos.Del(elegido);
            List<Evento> del = Agenda.Del(elegido);
            StackPanel lista = new StackPanel { Margin = new Thickness(6, 4, 6, 4) };
            lista.Children.Add(Estilo.Txt(Textos.Fecha(elegido) + (fd != null ? " · " + fd : ""), 12.5, fd != null ? Estilo.Rojo : Estilo.Suave, true));
            foreach (Evento ev in del.Take(4))
            {
                DockPanel r = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
                r.Children.Add(new Border { Width = 4, Height = 16, CornerRadius = new CornerRadius(2), Background = ev.Pincel, Margin = new Thickness(0, 0, 8, 0) });
                TextBlock hh = Estilo.Txt(ev.TodoElDia ? "Todo el día" : Textos.Hora(ev.Desde), 12, Estilo.Suave, false);
                DockPanel.SetDock(hh, System.Windows.Controls.Dock.Right);
                r.Children.Add(hh);
                r.Children.Add(Estilo.Txt(ev.Titulo, 13, Estilo.Texto, false));
                lista.Children.Add(r);
            }
            if (del.Count > 4) lista.Children.Add(Estilo.Txt("y " + (del.Count - 4) + " más", 12, Estilo.Suave, false));
            pila.Children.Add(lista);
            System.Windows.Controls.Primitives.UniformGrid bt = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 4, 0, 2) };
            DateTime sel = elegido;
            bt.Children.Add(Estilo.Boton(Centrado("Nuevo evento"), new Thickness(6, 6, 6, 7), 9, delegate { Cerrar(); VentanaCalendario.Abrir(sel, true); }));
            bt.Children.Add(Estilo.Boton(Centrado("Abrir calendario"), new Thickness(6, 6, 6, 7), 9, delegate { Cerrar(); VentanaCalendario.Abrir(sel, false); }));
            pila.Children.Add(bt);

            List<Ciudad> relojes = Config.Actual.MostrarCiudades ? Config.Actual.Ciudades : new List<Ciudad>();
            if (relojes.Count > 0) pila.Children.Add(new Border { Height = 1, Background = Estilo.Borde, Margin = new Thickness(4, 6, 4, 7) });
            foreach (Ciudad c in relojes)
            {
                DateTime t;
                if (!Textos.En(c, out t)) continue;
                DockPanel f = new DockPanel { Height = 26, Margin = new Thickness(6, 0, 6, 0) };
                TextBlock h = Estilo.Txt(Textos.Fecha(t) + "   " + Textos.Hora(t), 13, Estilo.Texto, false);
                DockPanel.SetDock(h, System.Windows.Controls.Dock.Right);
                f.Children.Add(h);
                f.Children.Add(Estilo.Txt(c.Nombre, 13, Estilo.Suave, false));
                pila.Children.Add(f);
            }
            StackPanel nt = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            nt.Children.Add(Trazo.Crear(Trazo.Campana, 16, Estilo.AcentoTexto));
            TextBlock tx = Estilo.Txt("Notificaciones", 13, Estilo.AcentoTexto, false);
            tx.Margin = new Thickness(7, 0, 0, 0);
            nt.Children.Add(tx);
            Border bn = Estilo.Boton(nt, new Thickness(8), 9, delegate { Cerrar(); Nativo.WinMas(Environment.OSVersion.Version.Build >= 22000 ? 'N' : 'A'); });
            bn.Margin = new Thickness(0, 6, 0, 0);
            pila.Children.Add(bn);
        }

        static TextBlock Centrado(string s) { TextBlock t = Estilo.Txt(s, 13, Estilo.AcentoTexto, true); t.HorizontalAlignment = HorizontalAlignment.Center; return t; }

        static Border Celda(string s, Brush texto, Brush fondo, bool negrita)
        {
            TextBlock t = Estilo.Txt(s, 13, texto, negrita);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Height = 36, Width = 36, CornerRadius = new CornerRadius(18), Background = fondo, Child = t, Margin = new Thickness(2, 0, 2, 0) };
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Escape) Cerrar(); }
        protected override void OnDeactivated(EventArgs e) { base.OnDeactivated(e); Cerrar(); }

        void Cerrar()
        {
            if (cerrando) return;
            cerrando = true;
            abierto = null;
            cerradoEn = DateTime.Now;
            Movimiento.Cerrar(this, -8);
        }
    }
}
