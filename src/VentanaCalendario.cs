// Calendario: mes y semana, con festivos, eventos que se arrastran y editor al lado.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EscritorioDM
{
    class VentanaCalendario : VentanaMac
    {
        static VentanaCalendario abierta;
        const double HORA = 48, MARGEN = 56;
        DateTime foco = DateTime.Today;
        bool semana;
        readonly Grid vista = new Grid();
        readonly Border lado = new Border { Width = 312, Visibility = Visibility.Collapsed };
        TextBlock titulo;

        public static void Abrir(DateTime? dia, bool nuevo)
        {
            if (abierta == null) abierta = new VentanaCalendario();
            if (dia != null) abierta.foco = dia.Value.Date;
            abierta.Mostrar();
            abierta.Pintar();
            if (nuevo) abierta.Editar(abierta.Nuevo(abierta.foco, null), null);
            else if (dia != null) abierta.Dia(dia.Value.Date);
        }

        VentanaCalendario() : base("dm:calendario", "Calendario", 1080, 720, true)
        {
            semana = Config.Actual.CalendarioSemana;
            Agenda.Cambio += Pintar;
            Closed += delegate { Agenda.Cambio -= Pintar; abierta = null; };
        }

        protected override void Construir()
        {
            titulo = Estilo.Txt("", 17, Estilo.Texto, true);
            titulo.FontFamily = Estilo.Titular;
            titulo.Margin = new Thickness(4, 0, 0, 1);
            Border mas = new Border { Child = Estilo.Boton(Estilo.Txt("Nuevo", 13, Brushes.White, true), new Thickness(14, 5, 14, 6), 8, delegate { Editar(Nuevo(foco, null), null); }), Background = Estilo.Acento, CornerRadius = new CornerRadius(8), Margin = new Thickness(8, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            StackPanel nav = new StackPanel { Orientation = Orientation.Horizontal };
            nav.Children.Add(Herramienta(Trazo.Izquierda, "Anterior", delegate { Mover(-1); }));
            nav.Children.Add(Estilo.Boton(Estilo.Txt("Hoy", 13, Estilo.Texto, false), new Thickness(10, 5, 10, 6), 8, delegate { foco = DateTime.Today; Pintar(); }));
            nav.Children.Add(Herramienta(Trazo.Derecha, "Siguiente", delegate { Mover(1); }));
            Segmentos seg = new Segmentos(new[] { "Mes", "Semana" }, semana ? 1 : 0, delegate(int k) { semana = k == 1; Config.Actual.CalendarioSemana = semana; Config.Actual.Guardar(); Rehacer(); });
            seg.VerticalAlignment = VerticalAlignment.Center;
            foreach (UIElement u in new UIElement[] { mas, nav, seg }) { Activo(u); DockPanel.SetDock(u, System.Windows.Controls.Dock.Right); Titulo.Children.Add(u); }
            Titulo.Children.Add(titulo);

            DockPanel d = new DockPanel();
            Panel pl = lado.Parent as Panel, pv = vista.Parent as Panel;
            if (pl != null) pl.Children.Remove(lado);
            if (pv != null) pv.Children.Remove(vista);
            lado.Background = Estilo.Lateral;
            lado.BorderBrush = Estilo.Borde;
            lado.BorderThickness = new Thickness(1, 0, 0, 0);
            DockPanel.SetDock(lado, System.Windows.Controls.Dock.Right);
            d.Children.Add(lado);
            d.Children.Add(vista);
            Cuerpo.Content = d;
            lado.Visibility = Visibility.Collapsed;
            Pintar();
        }

        void Mover(int n) { foco = semana ? foco.AddDays(7 * n) : new DateTime(foco.Year, foco.Month, 1).AddMonths(n); Pintar(); Movimiento.Entrar(vista, n * 30, 0, 280); }
        static DateTime Lunes(DateTime d) { return d.AddDays(-(((int)d.DayOfWeek + 6) % 7)); }

        void Pintar()
        {
            if (titulo == null) return;
            titulo.Text = Textos.Mes(foco);
            vista.Children.Clear();
            vista.RowDefinitions.Clear();
            vista.ColumnDefinitions.Clear();
            if (semana) Semana(); else Mes();
        }

        static readonly string[] DIAS = { "LUN", "MAR", "MIÉ", "JUE", "VIE", "SÁB", "DOM" };

        static FrameworkElement Numero(DateTime d, double tam, bool gris)
        {
            bool hoy = d == DateTime.Today, libre = d.DayOfWeek == DayOfWeek.Sunday || Festivos.Del(d) != null;
            TextBlock t = Estilo.Txt(d.Day.ToString(), tam, hoy ? Brushes.White : gris ? Estilo.Tenue : libre ? Estilo.Rojo : Estilo.Texto, hoy);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Child = t, MinWidth = tam * 1.9, Height = tam * 1.9, CornerRadius = new CornerRadius(tam), HorizontalAlignment = HorizontalAlignment.Left, Background = hoy ? Estilo.Rojo : Brushes.Transparent };
        }

        Border Chip(Evento e, DateTime dia, bool hora)
        {
            StackPanel s = new StackPanel { Orientation = Orientation.Horizontal };
            if (hora && !e.TodoElDia) s.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = e.Pincel, Margin = new Thickness(1, 0, 5, 0) });
            TextBlock t = Estilo.Txt(e.Titulo, 11.5, e.TodoElDia ? Brushes.White : Estilo.Texto, false);
            s.Children.Add(t);
            Border b = new Border { Child = s, Height = 19, Padding = new Thickness(5, 0, 4, 1), Margin = new Thickness(3, 1, 3, 1), CornerRadius = new CornerRadius(5), Background = e.TodoElDia ? e.Pincel : Brushes.Transparent, ClipToBounds = true, Cursor = Cursors.Hand };
            if (!e.TodoElDia) { b.MouseEnter += delegate { b.Background = Estilo.Encima; }; b.MouseLeave += delegate { b.Background = Brushes.Transparent; }; }
            b.ToolTip = Estilo.Pista(e.Titulo + (e.TodoElDia ? "" : " · " + Textos.Hora(e.Desde)) + (string.IsNullOrEmpty(e.Lugar) ? "" : " · " + e.Lugar));
            b.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs a) { a.Handled = true; Editar(e.Copia(), e.Cubre(dia)); };
            return b;
        }

        // ---------------- Mes ----------------
        void Mes()
        {
            DateTime uno = new DateTime(foco.Year, foco.Month, 1), ini = Lunes(uno);
            int filas = (int)Math.Ceiling(((uno.AddMonths(1) - ini).Days) / 7.0);
            vista.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            for (int f = 0; f < filas; f++) vista.RowDefinitions.Add(new RowDefinition());
            for (int c = 0; c < 7; c++)
            {
                vista.ColumnDefinitions.Add(new ColumnDefinition());
                TextBlock t = Estilo.Txt(DIAS[c], 11, Estilo.Suave, true);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                Grid.SetColumn(t, c);
                vista.Children.Add(t);
            }
            double alto = (Math.Max(300, (vista.ActualHeight > 0 ? vista.ActualHeight : 660)) - 30) / filas;
            for (int i = 0; i < filas * 7; i++)
            {
                DateTime d = ini.AddDays(i);
                bool otro = d.Month != foco.Month;
                StackPanel s = new StackPanel();
                DockPanel cab = new DockPanel { Margin = new Thickness(3, 3, 5, 1) };
                cab.Children.Add(Numero(d, 13.5, otro));
                string fiesta = Festivos.Del(d);
                if (fiesta != null)
                {
                    TextBlock t = Estilo.Txt(fiesta, 11, Estilo.Rojo, false);
                    t.Margin = new Thickness(4, 0, 0, 0);
                    if (otro) t.Opacity = .5;
                    t.ToolTip = Estilo.Pista(fiesta);
                    cab.Children.Add(t);
                }
                s.Children.Add(cab);
                List<Evento> es = Agenda.Del(d);
                int caben = Math.Max(1, (int)((alto - 34) / 21));
                int n = es.Count <= caben ? es.Count : caben - 1;
                foreach (Evento e in es.Take(n)) { Border c = Chip(e, d, true); if (otro) c.Opacity = .5; s.Children.Add(c); }
                if (es.Count > n) { TextBlock m = Estilo.Txt("+" + (es.Count - n) + " más", 11, Estilo.Suave, false); m.Margin = new Thickness(9, 1, 0, 0); s.Children.Add(m); }
                bool finde = i % 7 >= 5;
                Brush fondo = finde ? Estilo.Fila : Brushes.Transparent;
                Border b = new Border { Child = s, Background = fondo, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(i % 7 == 0 ? 0 : 1, 1, 0, 0), ClipToBounds = true };
                b.MouseEnter += delegate { b.Background = Estilo.Lateral; };
                b.MouseLeave += delegate { b.Background = fondo; };
                b.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs a) { if (a.ClickCount == 2) { foco = d; Editar(Nuevo(d, null), null); a.Handled = true; } };
                b.MouseLeftButtonUp += delegate { if (!(lado.Tag is Evento)) Dia(d); };
                Grid.SetRow(b, 1 + i / 7);
                Grid.SetColumn(b, i % 7);
                vista.Children.Add(b);
            }
            vista.SizeChanged -= AlCambiarTam;
            vista.SizeChanged += AlCambiarTam;
        }

        DispatcherTimer demora;
        void AlCambiarTam(object s, SizeChangedEventArgs a)
        {
            if (semana || Math.Abs(a.NewSize.Height - a.PreviousSize.Height) < 2) return;
            if (demora == null) { demora = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) }; demora.Tick += delegate { demora.Stop(); Pintar(); }; }
            demora.Stop();
            demora.Start();
        }

        // ---------------- Semana ----------------
        void Semana()
        {
            DateTime ini = Lunes(foco);
            vista.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            vista.RowDefinitions.Add(new RowDefinition());
            Grid cab = new Grid { Margin = new Thickness(MARGEN, 4, 0, 4) };
            Grid horas = new Grid { Height = 24 * HORA, Margin = new Thickness(MARGEN, 0, 0, 0) };
            for (int c = 0; c < 7; c++)
            {
                DateTime d = ini.AddDays(c);
                cab.ColumnDefinitions.Add(new ColumnDefinition());
                horas.ColumnDefinitions.Add(new ColumnDefinition());
                StackPanel s = new StackPanel();
                StackPanel n = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                n.Children.Add(Estilo.Txt(DIAS[c] + " ", 11, Estilo.Suave, true));
                n.Children.Add(Numero(d, 15, false));
                s.Children.Add(n);
                string fiesta = Festivos.Del(d);
                if (fiesta != null) { TextBlock t = Estilo.Txt(fiesta, 11, Estilo.Rojo, false); t.HorizontalAlignment = HorizontalAlignment.Center; t.ToolTip = Estilo.Pista(fiesta); s.Children.Add(t); }
                foreach (Evento e in Agenda.Del(d).Where(x => x.TodoElDia)) s.Children.Add(Chip(e, d, false));
                Grid.SetColumn(s, c);
                cab.Children.Add(s);
                Columna(horas, c, d);
            }
            vista.Children.Add(new Border { Child = cab, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(0, 0, 0, 1) });
            Canvas rotulos = new Canvas { Width = MARGEN, HorizontalAlignment = HorizontalAlignment.Left };
            for (int h = 1; h < 24; h++)
            {
                TextBlock t = Estilo.Txt(Textos.Hora(DateTime.Today.AddHours(h)).Replace(":00", ""), 11, Estilo.Suave, false);
                t.HorizontalAlignment = HorizontalAlignment.Right;
                Grid caja = new Grid { Width = MARGEN - 8 };
                caja.Children.Add(t);
                Canvas.SetTop(caja, h * HORA - 8);
                rotulos.Children.Add(caja);
            }
            Grid todo = new Grid();
            todo.Children.Add(rotulos);
            todo.Children.Add(horas);
            ScrollViewer sv = new ScrollViewer { Content = todo, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
            Grid.SetRow(sv, 1);
            Movimiento.Rueda(sv);
            vista.Children.Add(sv);
            double y = previo >= 0 ? previo : Math.Max(0, (Math.Min(DateTime.Now.Hour, 16) - 2) * HORA);
            sv.Loaded += delegate { sv.ScrollToVerticalOffset(y); };
            sv.ScrollChanged += delegate { previo = sv.VerticalOffset; };
        }

        double previo = -1;

        void Columna(Grid horas, int c, DateTime d)
        {
            Grid col = new Grid { Background = Brushes.Transparent };
            for (int h = 0; h < 24; h++) col.Children.Add(new Border { Height = 1, Background = Estilo.Borde, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, h * HORA, 0, 0) });
            Border borde = new Border { Child = col, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(1, 0, 0, 0), Background = c >= 5 ? Estilo.Fila : Brushes.Transparent };
            Grid.SetColumn(borde, c);
            horas.Children.Add(borde);
            col.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs a)
            {
                int m = (int)(a.GetPosition(col).Y / HORA * 2) * 30;
                foco = d;
                Editar(Nuevo(d, TimeSpan.FromMinutes(m)), null);
            };
            // Los que se cruzan se reparten el ancho.
            List<Evento> es = Agenda.Del(d).Where(x => !x.TodoElDia).ToList();
            List<double> fines = new List<double>();
            Dictionary<Evento, int> carril = new Dictionary<Evento, int>();
            foreach (Evento e in es)
            {
                double i = e.Desde.TimeOfDay.TotalMinutes;
                int k = fines.FindIndex(f => f <= i);
                if (k < 0) { k = fines.Count; fines.Add(0); }
                fines[k] = i + Math.Max(25, e.Minutos);
                carril[e] = k;
            }
            foreach (Evento e in es)
            {
                Evento ev = e;
                double i = e.Desde.TimeOfDay.TotalMinutes, dur = Math.Min(Math.Max(25, e.Minutos), 1440 - i);
                int cruces = es.Where(x => x.Desde.TimeOfDay.TotalMinutes < i + dur && x.Desde.TimeOfDay.TotalMinutes + Math.Max(25, x.Minutos) > i).Max(x => carril[x]) + 1;
                StackPanel s = new StackPanel();
                s.Children.Add(Estilo.Txt(e.Titulo, 12, Estilo.Texto, true));
                if (dur >= 45) s.Children.Add(Estilo.Txt(Textos.Hora(e.Desde) + (string.IsNullOrEmpty(e.Lugar) ? "" : " · " + e.Lugar), 11, Estilo.Suave, false));
                Color q = Agenda.Colores[Math.Abs(e.Color) % Agenda.Colores.Length];
                Grid celda = new Grid { Margin = new Thickness(0, i / 60 * HORA + 1, 4, 0), Height = dur / 60 * HORA - 2, VerticalAlignment = VerticalAlignment.Top };
                for (int k = 0; k < cruces; k++) celda.ColumnDefinitions.Add(new ColumnDefinition());
                Border b = new Border { Background = Estilo.Fondo, CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand };
                b.Child = new Border { Child = s, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(96, q.R, q.G, q.B)), BorderBrush = e.Pincel, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(6, 2, 4, 2), ClipToBounds = true };
                b.Margin = new Thickness(2, 0, 0, 0);
                Grid.SetColumn(b, carril[e]);
                celda.Children.Add(b);
                col.Children.Add(celda);
                Arrastrable(b, ev, d, horas);
            }
            if (d == DateTime.Today)
                col.Children.Add(new Border { Height = 2, Background = Estilo.Rojo, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, DateTime.Now.TimeOfDay.TotalHours * HORA - 1, 0, 0), IsHitTestVisible = false });
        }

        // Se arrastra a otra hora (de 15 en 15 minutos) o a otro día.
        void Arrastrable(Border b, Evento e, DateTime dia, Grid horas)
        {
            Point ini = new Point();
            bool abajo = false, mueve = false;
            b.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs a) { a.Handled = true; abajo = true; mueve = false; ini = a.GetPosition(horas); b.CaptureMouse(); };
            b.MouseMove += delegate(object o, MouseEventArgs a)
            {
                if (!abajo) return;
                Vector v = a.GetPosition(horas) - ini;
                if (!mueve && v.Length < 6) return;
                mueve = true;
                double an = horas.ActualWidth / 7;
                b.RenderTransform = new TranslateTransform(Math.Round(v.X / an) * an, Math.Round(v.Y / (HORA / 4)) * (HORA / 4));
                b.Opacity = .85;
                for (DependencyObject p = b; p != null && p != horas; p = VisualTreeHelper.GetParent(p)) if (p is UIElement) Panel.SetZIndex((UIElement)p, 9);
            };
            b.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs a)
            {
                a.Handled = true;
                if (!abajo) return;
                abajo = false;
                b.ReleaseMouseCapture();
                if (!mueve) { Editar(e.Copia(), dia); return; }
                Vector v = a.GetPosition(horas) - ini;
                int dias = (int)Math.Round(v.X / (horas.ActualWidth / 7)), min = (int)Math.Round(v.Y / (HORA / 4)) * 15;
                double hora = Math.Max(0, Math.Min(1425, e.Desde.TimeOfDay.TotalMinutes + min));
                Evento n = e.Copia();
                if (!string.IsNullOrEmpty(e.Repetir))
                {
                    int r = Dialogo.Elegir("¿Mover «" + e.Titulo + "»?", "Es un evento que se repite.", "Solo este día", "Toda la serie", "Cancelar");
                    if (r < 0 || r == 2) { Pintar(); return; }
                    if (r == 0)
                    {
                        // Ese día sale de la serie y queda como evento suelto.
                        Evento serie = e.Copia();
                        if (serie.Excepto == null) serie.Excepto = new List<string>();
                        serie.Excepto.Add(dia.ToString("yyyy-MM-dd"));
                        n.Id = null; n.Repetir = ""; n.Excepto = null;
                        n.Desde = dia.AddDays(dias).AddMinutes(hora);
                        Agenda.Poner(serie);
                        Agenda.Poner(n);
                        return;
                    }
                    if (n.Excepto != null) n.Excepto = n.Excepto.Select(x => DateTime.ParseExact(x, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(dias).ToString("yyyy-MM-dd")).ToList();
                }
                n.Desde = e.Desde.Date.AddDays(dias).AddMinutes(hora);
                Agenda.Poner(n);
            };
        }

        // ---------------- Panel lateral ----------------
        Evento Nuevo(DateTime d, TimeSpan? h)
        {
            TimeSpan t = h ?? (d.Date == DateTime.Today ? TimeSpan.FromHours(Math.Min(23, DateTime.Now.Hour + 1)) : TimeSpan.FromHours(9));
            return new Evento { Titulo = "", Desde = d.Date + t, Minutos = 60, Dias = 1, Repetir = "", Aviso = 10, Lugar = "", Notas = "" };
        }

        void Cerrar() { lado.Visibility = Visibility.Collapsed; lado.Child = null; lado.Tag = null; }

        void Dia(DateTime d)
        {
            foco = semana ? foco : d;
            StackPanel p = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };
            p.Children.Add(Cabeza(CultureInfo.GetCultureInfo("es-CO").TextInfo.ToTitleCase(d.ToString("dddd", CultureInfo.GetCultureInfo("es-CO"))) + " " + d.Day, Cerrar));
            string f = Festivos.Del(d);
            if (f != null) { TextBlock t = Estilo.Txt(f + " · festivo en " + Festivos.NombrePais(Festivos.Pais), 13, Estilo.Rojo, false); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 10); p.Children.Add(t); }
            List<Evento> es = Agenda.Del(d);
            foreach (Evento e in es)
            {
                Evento ev = e;
                DockPanel r = new DockPanel();
                r.Children.Add(new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = e.Pincel, Margin = new Thickness(0, 1, 10, 1) });
                StackPanel s = new StackPanel();
                s.Children.Add(Estilo.Txt(e.Titulo, 13.5, Estilo.Texto, true));
                s.Children.Add(Estilo.Txt(e.TodoElDia ? "Todo el día" : Textos.Hora(e.Desde) + " – " + Textos.Hora(e.Desde.AddMinutes(e.Minutos)), 12, Estilo.Suave, false));
                r.Children.Add(s);
                Border b = Estilo.Boton(r, new Thickness(8, 8, 8, 8), 9, delegate { Editar(ev.Copia(), ev.Cubre(d)); });
                b.Margin = new Thickness(-8, 0, -8, 2);
                p.Children.Add(b);
            }
            if (es.Count == 0 && f == null) { TextBlock t = Estilo.Txt("Sin eventos", 13, Estilo.Suave, false); t.Margin = new Thickness(0, 0, 0, 10); p.Children.Add(t); }
            Border nb = Estilo.Boton(Estilo.Txt("+  Nuevo evento", 13.5, Estilo.AcentoTexto, true), new Thickness(8, 8, 8, 9), 9, delegate { Editar(Nuevo(d, null), null); });
            nb.Margin = new Thickness(-8, 4, -8, 0);
            p.Children.Add(nb);
            lado.Child = p;
            lado.Tag = null;
            lado.Visibility = Visibility.Visible;
        }

        static FrameworkElement Cabeza(string s, Action cerrar)
        {
            DockPanel d = new DockPanel { Margin = new Thickness(0, 0, -6, 12) };
            Border x = Estilo.Boton(Trazo.Crear(Trazo.Cerrar, 16, Estilo.Suave), new Thickness(6), 14, cerrar);
            DockPanel.SetDock(x, System.Windows.Controls.Dock.Right);
            d.Children.Add(x);
            TextBlock t = Estilo.Txt(s, 18, Estilo.Texto, true);
            t.FontFamily = Estilo.Titular;
            d.Children.Add(t);
            return d;
        }

        static TextBox Campo(string v, string pista, bool largo, out Border caja)
        {
            TextBox t = new TextBox
            {
                Text = v ?? "", FontSize = 13.5, FontFamily = Estilo.Fuente, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Estilo.Texto, CaretBrush = Estilo.Texto, SelectionBrush = Estilo.Acento,
                VerticalContentAlignment = largo ? VerticalAlignment.Top : VerticalAlignment.Center, Padding = new Thickness(6, largo ? 6 : 0, 6, 0), AcceptsReturn = largo, TextWrapping = largo ? TextWrapping.Wrap : TextWrapping.NoWrap
            };
            TextBlock p = Estilo.Txt(pista, 13.5, Estilo.Tenue, false);
            p.Margin = new Thickness(9, largo ? 7 : 0, 0, 0);
            p.VerticalAlignment = largo ? VerticalAlignment.Top : VerticalAlignment.Center;
            p.IsHitTestVisible = false;
            p.Visibility = t.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            t.TextChanged += delegate { p.Visibility = t.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
            Grid g = new Grid { Height = largo ? 84 : 34 };
            g.Children.Add(p);
            g.Children.Add(t);
            caja = new Border { Child = g, Background = Estilo.Campo, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
            return t;
        }

        static FrameworkElement Fila(string n, FrameworkElement c)
        {
            DockPanel d = new DockPanel { Margin = new Thickness(0, 0, 0, 8), MinHeight = 34 };
            TextBlock t = Estilo.Txt(n, 13, Estilo.Suave, false);
            t.Width = 76;
            d.Children.Add(t);
            c.HorizontalAlignment = c is Interruptor ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            c.VerticalAlignment = VerticalAlignment.Center;
            d.Children.Add(c);
            return d;
        }

        static Border Lista(string[] textos, int elegido, Action<int> f)
        {
            TextBlock t = Estilo.Txt(textos[elegido], 13.5, Estilo.Texto, false);
            DockPanel d = new DockPanel();
            TextBlock fl = Estilo.Txt("⌄", 13, Estilo.Suave, true);
            DockPanel.SetDock(fl, System.Windows.Controls.Dock.Right);
            d.Children.Add(fl);
            d.Children.Add(t);
            int actual = elegido;
            Border b = new Border { Child = d, Height = 34, Padding = new Thickness(9, 0, 9, 1), Background = Estilo.Campo, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand };
            b.MouseLeftButtonUp += delegate
            {
                POINT p;
                Nativo.GetCursorPos(out p);
                Menu.Mostrar(textos.Select((x, i) => new Opcion { Texto = x, Marcada = i == actual, Accion = delegate { actual = i; t.Text = x; f(i); } }).ToList(), p.X, p.Y, false);
            };
            return b;
        }

        // Entiende 14:30, 2:30 pm, 2pm, 1430, 9
        static bool LeerHora(string s, out TimeSpan h)
        {
            h = TimeSpan.Zero;
            s = s.ToLowerInvariant().Replace(".", "").Replace(" ", "");
            bool pm = s.EndsWith("pm") || s.EndsWith("p"), am = s.EndsWith("am") || s.EndsWith("a");
            s = new string(s.Where(c => char.IsDigit(c) || c == ':').ToArray());
            if (s.Length == 0) return false;
            string[] p = s.Contains(":") ? s.Split(':') : s.Length > 2 ? new[] { s.Substring(0, s.Length - 2), s.Substring(s.Length - 2) } : new[] { s, "0" };
            int a, m;
            if (p.Length != 2 || !int.TryParse(p[0], out a) || !int.TryParse(p[1], out m) || a > 23 || m > 59) return false;
            if (pm && a < 12) a += 12;
            if (am && a == 12) a = 0;
            h = new TimeSpan(a, m, 0);
            return true;
        }

        static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-CO");
        static bool LeerFecha(string s, out DateTime d)
        {
            s = s.Trim();
            foreach (string f in new[] { "d/M/yyyy", "d/M/yy", "d/M", "d-M-yyyy", "yyyy-M-d", "d MMM yyyy", "d MMMM yyyy", "d MMM", "d MMMM" })
                if (DateTime.TryParseExact(s, f, Es, DateTimeStyles.None, out d)) return true;
            d = DateTime.Today;
            return false;
        }

        void Editar(Evento e, DateTime? repeticion)
        {
            bool nuevo = string.IsNullOrEmpty(e.Id);
            DateTime original = e.Desde.Date;
            StackPanel p = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };
            p.Children.Add(Cabeza(nuevo ? "Nuevo evento" : "Evento", Cerrar));
            Border c1, c2, c3, c4, c5, c6;
            TextBox ti = Campo(e.Titulo, "Título", false, out c1);
            ti.FontSize = 15;
            c1.Margin = new Thickness(0, 0, 0, 12);
            p.Children.Add(c1);

            TextBox fe = Campo(e.Desde.ToString("dd/MM/yyyy"), "día/mes/año", false, out c2);
            DockPanel df = new DockPanel();
            Action<int> pasar = delegate(int n) { DateTime d; if (LeerFecha(fe.Text, out d)) fe.Text = d.AddDays(n).ToString("dd/MM/yyyy"); };
            Border der = Estilo.Boton(Trazo.Crear(Trazo.Derecha, 15, Estilo.Suave), new Thickness(5), 8, delegate { pasar(1); }), izq = Estilo.Boton(Trazo.Crear(Trazo.Izquierda, 15, Estilo.Suave), new Thickness(5), 8, delegate { pasar(-1); });
            DockPanel.SetDock(der, System.Windows.Controls.Dock.Right);
            DockPanel.SetDock(izq, System.Windows.Controls.Dock.Right);
            df.Children.Add(der); df.Children.Add(izq); df.Children.Add(c2);
            p.Children.Add(Fila("Fecha", df));

            Interruptor td = new Interruptor(e.TodoElDia);
            p.Children.Add(Fila("Todo el día", td));

            TextBox hi = Campo(Textos.Hora(e.Desde), "hora", false, out c3), hf = Campo(Textos.Hora(e.Desde.AddMinutes(e.Minutos)), "hora", false, out c4);
            Grid gh = new Grid();
            gh.ColumnDefinitions.Add(new ColumnDefinition());
            gh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            gh.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(c4, 2);
            gh.Children.Add(c3); gh.Children.Add(c4);
            FrameworkElement fh = Fila("Hora", gh);
            p.Children.Add(fh);
            TextBox di = Campo(Math.Max(1, e.Dias).ToString(), "1", false, out c5);
            FrameworkElement fd = Fila("Días", c5);
            p.Children.Add(fd);
            Action ver = delegate { fh.Visibility = e.TodoElDia ? Visibility.Collapsed : Visibility.Visible; fd.Visibility = e.TodoElDia ? Visibility.Visible : Visibility.Collapsed; };
            td.Cambio += delegate(bool v) { e.TodoElDia = v; ver(); };
            ver();
            // Si se corre el inicio, el final lo acompaña.
            hi.LostKeyboardFocus += delegate { TimeSpan a; if (LeerHora(hi.Text, out a)) { hi.Text = Textos.Hora(DateTime.Today + a); hf.Text = Textos.Hora(DateTime.Today + a + TimeSpan.FromMinutes(e.Minutos)); } };

            string[] rk = { "", "dia", "semana", "mes", "año" };
            p.Children.Add(Fila("Repetir", Lista(new[] { "Nunca", "Cada día", "Cada semana", "Cada mes", "Cada año" }, Math.Max(0, Array.IndexOf(rk, e.Repetir ?? "")), delegate(int i) { e.Repetir = rk[i]; })));
            int[] ak = { -1, 0, 5, 10, 30, 60, 1440 };
            p.Children.Add(Fila("Aviso", Lista(new[] { "Sin aviso", "A la hora", "5 minutos antes", "10 minutos antes", "30 minutos antes", "1 hora antes", "1 día antes" }, Math.Max(0, Array.IndexOf(ak, e.Aviso)), delegate(int i) { e.Aviso = ak[i]; })));

            StackPanel co = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < Agenda.Colores.Length; i++)
            {
                int k = i;
                Border b = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Agenda.Colores[i]), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, BorderBrush = Estilo.Texto, BorderThickness = new Thickness(i == e.Color ? 2 : 0) };
                b.MouseLeftButtonUp += delegate { e.Color = k; foreach (Border x in co.Children) x.BorderThickness = new Thickness(x == b ? 2 : 0); };
                co.Children.Add(b);
            }
            p.Children.Add(Fila("Color", co));
            TextBox lu = Campo(e.Lugar, "Lugar", false, out c6);
            c6.Margin = new Thickness(0, 4, 0, 8);
            p.Children.Add(c6);
            Border c7;
            TextBox no = Campo(e.Notas, "Notas", true, out c7);
            p.Children.Add(c7);

            TextBlock error = Estilo.Txt("", 12.5, Estilo.Rojo, false);
            error.TextWrapping = TextWrapping.Wrap;
            error.Margin = new Thickness(0, 8, 0, 0);
            p.Children.Add(error);

            Action guardar = delegate
            {
                DateTime d;
                TimeSpan a = e.Desde.TimeOfDay, z = a;
                int n = 1;
                if (ti.Text.Trim().Length == 0) { error.Text = "Escribe un título."; ti.Focus(); return; }
                if (!LeerFecha(fe.Text, out d)) { error.Text = "No entiendo la fecha. Usa día/mes/año."; fe.Focus(); return; }
                if (e.TodoElDia && (!int.TryParse(di.Text, out n) || n < 1 || n > 60)) { error.Text = "Los días van de 1 a 60."; di.Focus(); return; }
                if (!e.TodoElDia)
                {
                    if (!LeerHora(hi.Text, out a)) { error.Text = "No entiendo la hora de inicio."; hi.Focus(); return; }
                    if (!LeerHora(hf.Text, out z)) { error.Text = "No entiendo la hora final."; hf.Focus(); return; }
                    int m = (int)(z - a).TotalMinutes;
                    e.Minutos = m > 0 ? m : m + 1440; // termina después de medianoche
                }
                e.Titulo = ti.Text.Trim(); e.Desde = d.Date + a; e.Dias = n; e.Lugar = lu.Text.Trim(); e.Notas = no.Text;
                foco = repeticion != null && e.Desde.Date == original ? repeticion.Value : d;
                Cerrar();
                Agenda.Poner(e);
            };
            System.Windows.Controls.Primitives.UniformGrid bs = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-4, 12, -4, 0) };
            if (!nuevo) bs.Children.Add(Accion("Eliminar", Estilo.Encima, Estilo.Rojo, delegate
            {
                int r = 1;
                if (!string.IsNullOrEmpty(e.Repetir) && repeticion != null) r = Dialogo.Elegir("¿Eliminar «" + e.Titulo + "»?", "Es un evento que se repite.", "Solo este día", "Toda la serie", "Cancelar");
                else if (!Dialogo.Preguntar("¿Eliminar «" + e.Titulo + "»?", "No se podrá deshacer.", "Eliminar", "Cancelar")) return;
                if (r < 0 || r == 2) return;
                Cerrar();
                Evento v = Agenda.Eventos.FirstOrDefault(x => x.Id == e.Id);
                if (v == null) return;
                if (r == 1) { Agenda.Quitar(v); return; }
                if (v.Excepto == null) v.Excepto = new List<string>();
                v.Excepto.Add(repeticion.Value.ToString("yyyy-MM-dd"));
                Agenda.Poner(v);
            }));
            bs.Children.Add(Accion("Guardar", Estilo.Acento, Brushes.White, guardar));
            p.Children.Add(bs);
            p.PreviewKeyDown += delegate(object s, KeyEventArgs k) { if (k.Key == Key.Enter && !no.IsKeyboardFocused) { k.Handled = true; guardar(); } else if (k.Key == Key.Escape) { k.Handled = true; Cerrar(); } };

            lado.Child = Movimiento.Rueda(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
            Movimiento.Entrar((FrameworkElement)lado.Child, 18, 0, 240);
            lado.Tag = e;
            lado.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(new Action(delegate { ti.Focus(); ti.CaretIndex = ti.Text.Length; }), DispatcherPriority.Input);
        }

        static Border Accion(string s, Brush fondo, Brush texto, Action a)
        {
            TextBlock t = Estilo.Txt(s, 13.5, texto, true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Background = fondo, CornerRadius = new CornerRadius(9), Margin = new Thickness(4, 0, 4, 0), Child = Estilo.Boton(t, new Thickness(8, 7, 8, 8), 9, a) };
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Left || e.Key == Key.PageUp) Mover(-1);
            else if (e.Key == Key.Right || e.Key == Key.PageDown) Mover(1);
            else if (e.Key == Key.Home) { foco = DateTime.Today; Pintar(); }
            else if (e.Key == Key.N && (Keyboard.Modifiers & ModifierKeys.Control) != 0) Editar(Nuevo(foco, null), null);
            else if (e.Key == Key.W && (Keyboard.Modifiers & ModifierKeys.Control) != 0) Close();
        }
    }
}
