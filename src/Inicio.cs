// Inicio: pantalla completa sobre el fondo desenfocado, iconos grandes por páginas.
// Basta escribir para buscar: apps, archivos, cálculos, conversiones o la web.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace EscritorioDM
{
    class Inicio : VentanaBase
    {
        const double CW = 150, CH = 146, ICONO = 84;
        readonly Grid raiz = new Grid();
        readonly StackPanel resultados = new StackPanel { Width = 620 };
        readonly Canvas paginas = new Canvas();
        readonly StackPanel puntos = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        readonly TranslateTransform corrido = new TranslateTransform();
        readonly Grid capa = new Grid();      // carpeta abierta
        Grid zona;
        ScrollViewer rollo;
        TextBox caja;
        TextBlock pista;
        readonly List<Border> filas = new List<Border>();
        readonly List<Action> acciones = new List<Action>();
        int sel = -1, turno, pagina, total = 1;
        bool visible, pendiente = true, saliendo;
        string medida = "";
        DateTime cerradoEn;
        double rueda;
        POINT quieto;
        readonly DispatcherTimer espera;
        Monitor mon;

        public Inicio() : base(false, false) // opaca: la dibuja la tarjeta gráfica
        {
            Title = "Inicio";
            Topmost = true;
            espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
            espera.Tick += delegate { espera.Stop(); BuscarArchivos(); };
            Content = raiz;
            Construir();
            Aplicaciones.Cambio += delegate { pendiente = true; if (visible) Refrescar(); else Movimiento.Luego(600, Preparar); };
            Estilo.Cambio += delegate { Construir(); pendiente = true; };
        }

        static Border Redondo(string trazo, string pista, Action a)
        {
            Border b = Estilo.Boton(Trazo.Crear(trazo, 19, Estilo.Texto), new Thickness(10), 20, a);
            b.ToolTip = Estilo.Pista(pista);
            return new Border { Child = b, CornerRadius = new CornerRadius(20), Background = Estilo.Encima, BorderBrush = Estilo.Filo, BorderThickness = new Thickness(1), Margin = new Thickness(8, 0, 0, 0) };
        }

        void Construir()
        {
            raiz.Children.Clear();
            DockPanel d = new DockPanel();
            // ---- Arriba: buscador al centro, ajustes y energía a la derecha ----
            Grid arriba = new Grid { Height = 44, Margin = new Thickness(40, 34, 40, 0) };
            Grid b = new Grid();
            System.Windows.Shapes.Path lupa = Trazo.Crear(Trazo.Lupa, 18, Estilo.Suave);
            lupa.HorizontalAlignment = HorizontalAlignment.Left;
            lupa.Margin = new Thickness(17, 0, 0, 0);
            pista = Estilo.Txt("Buscar", 16, Estilo.Texto, false);
            pista.Opacity = .6;
            pista.Margin = new Thickness(46, 0, 0, 1);
            pista.IsHitTestVisible = false;
            caja = new TextBox
            {
                FontSize = 16, FontFamily = Estilo.Fuente, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Estilo.Texto,
                CaretBrush = Estilo.Texto, SelectionBrush = Estilo.Acento, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(42, 0, 14, 1), FocusVisualStyle = null
            };
            caja.TextChanged += delegate { pista.Visibility = caja.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Refrescar(); };
            b.Children.Add(lupa); b.Children.Add(pista); b.Children.Add(caja);
            arriba.Children.Add(new Border { Child = b, Width = 420, HorizontalAlignment = HorizontalAlignment.Center, Background = Estilo.Encima, BorderBrush = Estilo.Filo, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(22) });
            StackPanel der = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            der.Children.Add(Redondo(Trazo.Ajustes, "Ajustes del escritorio", delegate { Cerrar(); Ajustes.Abrir(); }));
            Border en = null;
            en = Redondo(Trazo.Apagar, "Energía", delegate { Point p = en.PointToScreen(new Point(8, 48)); Menu.Mostrar(Barra.MenuEnergia(false), p.X, p.Y, false); });
            der.Children.Add(en);
            arriba.Children.Add(der);
            DockPanel.SetDock(arriba, System.Windows.Controls.Dock.Top);
            d.Children.Add(arriba);

            // ---- Abajo: puntos de página ----
            Panel pp = puntos.Parent as Panel;
            if (pp != null) pp.Children.Remove(puntos);
            Grid pie = new Grid { Height = 30 };
            pie.Children.Add(puntos);
            DockPanel.SetDock(pie, System.Windows.Controls.Dock.Bottom);
            d.Children.Add(pie);

            // ---- Centro ----
            if (zona != null) zona.Children.Clear();
            if (rollo != null) rollo.Content = null;
            zona = new Grid { ClipToBounds = true, Background = Brushes.Transparent };
            paginas.RenderTransform = corrido;
            zona.MouseLeftButtonUp += delegate { if (caja.Text.Length == 0) Cerrar(); };
            zona.Children.Add(paginas);
            rollo = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = resultados, Focusable = false, Margin = new Thickness(0, 26, 0, 0) };
            Movimiento.Rueda(rollo);
            zona.Children.Add(rollo);
            d.Children.Add(zona);
            raiz.Children.Add(d);
            capa.Children.Clear();
            capa.Visibility = Visibility.Collapsed;
            raiz.Children.Add(capa);
            medida = "";
        }

        // Arma las páginas fuera de la vista, para que la primera vez abra tan rápido como las demás.
        public void Preparar()
        {
            if (visible || saliendo || !pendiente || Aplicaciones.Lista.Count == 0) return;
            Monitor m = Nativo.Monitores().First(x => x.Principal);
            Olvidar();
            Left = -32000; Top = -32000;
            Medir(m);
            ShowActivated = false;
            Show();
            UpdateLayout();
            Llenar();
            UpdateLayout();
            Hide();
            ShowActivated = true;
        }

        void Medir(Monitor m)
        {
            double e = m.Escala;
            if (Left == -32000) { Width = m.Area.Ancho / e; Height = m.Area.Alto / e; }
            raiz.Margin = new Thickness(0);
            ((FrameworkElement)raiz.Children[0]).Margin = new Thickness(0, Barra.ALTO, 0, EscritorioDM.Dock.Hay(m) ? EscritorioDM.Dock.AltoReservado + 4 : 20);
        }

        public void Alternar()
        {
            if (visible) { Cerrar(); return; }
            if ((DateTime.Now - cerradoEn).TotalMilliseconds < 250) return;
            Abrir();
        }

        void Abrir()
        {
            Menu.CerrarAbierto();
            PanelDock.CerrarAbierto();
            POINT c;
            Nativo.GetCursorPos(out c);
            mon = null;
            foreach (Monitor m in Nativo.Monitores())
                if (mon == null || (c.X >= m.Area.L && c.X < m.Area.R && c.Y >= m.Area.T && c.Y < m.Area.B)) mon = m;
            double e = mon.Escala, mw = mon.Area.Ancho / e, mh = mon.Area.Alto / e;
            saliendo = false;
            Background = Movimiento.Foto(mon);
            Poner(mon, 0, 0, mw, mh);
            Medir(mon);
            Grid fondo = new Grid { Background = Vidrio.Pincel(0, 0, mw, mh) };
            fondo.Children.Add(new Border { Background = new SolidColorBrush(Estilo.Oscuro ? Color.FromArgb(92, 12, 12, 20) : Color.FromArgb(140, 250, 250, 255)) });
            if (raiz.Children.Count > 2) raiz.Children.RemoveAt(2);
            Panel.SetZIndex(fondo, -1);
            raiz.Children.Add(fondo);
            fondo.MouseLeftButtonUp += delegate { Cerrar(); };
            visible = true;
            capa.Visibility = Visibility.Collapsed;
            caja.Text = "";
            raiz.BeginAnimation(OpacityProperty, null);
            raiz.Opacity = 0;
            Show();
            Asentar();
            UpdateLayout();
            pagina = 0;
            Refrescar();
            Programa.BarrasAlFrente(); // la barra y el dock siguen a la vista
            Nativo.TraerAlFrente(Handle);
            Programa.BarrasAlFrente();
            Activate();
            caja.Focus();
            Keyboard.Focus(caja);
            if (pagina < paginas.Children.Count) Movimiento.Congelar((FrameworkElement)paginas.Children[pagina], 300);
            // Los iconos se acercan suavemente mientras aparece el fondo.
            Duration t = new Duration(TimeSpan.FromMilliseconds(240));
            IEasingFunction s = new QuinticEase { EasingMode = EasingMode.EaseOut };
            ScaleTransform z = new ScaleTransform(1.08, 1.08);
            zona.RenderTransformOrigin = new Point(.5, .5);
            zona.RenderTransform = z;
            z.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.08, 1, t) { EasingFunction = s });
            z.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.08, 1, t) { EasingFunction = s });
            raiz.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(170))));
            Aplicaciones.Refrescar(false);
        }

        public void Cerrar()
        {
            if (!visible) return;
            visible = false;
            turno++;
            cerradoEn = DateTime.Now;
            if (pagina < paginas.Children.Count) Movimiento.Congelar((FrameworkElement)paginas.Children[pagina], 200);
            // Se aleja y se funde con lo que había detrás.
            saliendo = true;
            ScaleTransform z = zona.RenderTransform as ScaleTransform;
            if (z != null) { z.BeginAnimation(ScaleTransform.ScaleXProperty, Movimiento.A(1.06, 150)); z.BeginAnimation(ScaleTransform.ScaleYProperty, Movimiento.A(1.06, 150)); }
            DoubleAnimation o = Movimiento.A(0, 150);
            o.Completed += delegate { if (!saliendo) return; saliendo = false; Hide(); Background = null; };
            raiz.BeginAnimation(OpacityProperty, o);
        }

        protected override void OnDeactivated(EventArgs e)
        {
            base.OnDeactivated(e);
            Dispatcher.BeginInvoke(new Action(delegate { if (visible && !IsActive && !Menu.HayAbierto) Cerrar(); }), DispatcherPriority.Background);
        }

        // ---------------- Páginas ----------------
        // Desinstaladores, manuales y enlaces no ocupan lugar; se siguen encontrando al buscar.
        static readonly string[] ruido = { "desinstalar", "uninstall", "readme", "leeme", "release notes", "notas de la version", "website", "sitio web", "pagina web", "manual", "documentation", "documentacion", "user guide", "about ", "license", "licencia", "help", "ayuda de", "faq" };
        static readonly string[] sinApp = { ".url", ".chm", ".txt", ".html", ".htm", ".pdf", ".rtf", ".md" };
        static readonly string[] deWindows = { "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}", "{F38BF404-1D43-42F2-9305-67DE0B28FC23}" };

        static bool EsRuido(App a)
        {
            string d = (a.Destino ?? a.Id ?? "").ToLowerInvariant();
            return ruido.Any(r => a.Buscable.StartsWith(r) || (r.Length > 5 && a.Buscable.Contains(r))) || sinApp.Any(x => d.EndsWith(x));
        }

        static bool EsUtilidad(App a)
        {
            if (a.Id != null && deWindows.Any(g => a.Id.StartsWith(g, StringComparison.OrdinalIgnoreCase))) return true;
            string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return a.Id == null || !a.Id.StartsWith("dm:") ? a.Destino != null && a.Destino.StartsWith(w + "\\", StringComparison.OrdinalIgnoreCase) && !a.Destino.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase) : false;
        }

        void Llenar()
        {
            double w = zona.ActualWidth, h = zona.ActualHeight;
            int cols = Math.Max(3, Math.Min(8, (int)((w - 120) / CW))), fs = Math.Max(2, Math.Min(5, (int)((h - 20) / CH)));
            string m = cols + "x" + fs + "|" + w + "|" + h;
            if (!pendiente && m == medida) { IrA(0, false); return; }
            pendiente = false;
            medida = m;
            List<string> ocultas = Config.Actual.Ocultas ?? new List<string>();
            List<App> todas = Aplicaciones.Lista.Where(a => !ocultas.Contains(a.Clave) && !EsRuido(a)).ToList();
            List<App> utiles = todas.Where(EsUtilidad).ToList(), apps = todas.Except(utiles).ToList();
            List<FrameworkElement> cosas = apps.Select(a => (FrameworkElement)Mosaico(a)).ToList();
            if (utiles.Count > 0) cosas.Add(Carpeta("Utilidades", utiles));
            List<App> res = Aplicaciones.Lista.Where(a => !ocultas.Contains(a.Clave) && EsRuido(a)).ToList();
            if (res.Count > 0) cosas.Add(Carpeta("Otros", res));

            paginas.Children.Clear();
            puntos.Children.Clear();
            int por = cols * fs;
            total = Math.Max(1, (int)Math.Ceiling(cosas.Count / (double)por));
            double aw = Math.Min(w - 80, cols * CW * 1.12), ah = Math.Min(h - 10, fs * CH * 1.08);
            for (int p = 0; p < total; p++)
            {
                System.Windows.Controls.Primitives.UniformGrid g = new System.Windows.Controls.Primitives.UniformGrid { Columns = cols, Rows = fs, Width = aw, Height = ah };
                foreach (FrameworkElement f in cosas.Skip(p * por).Take(por)) g.Children.Add(f);
                Canvas.SetLeft(g, p * w + (w - aw) / 2);
                Canvas.SetTop(g, (h - ah) / 2 + 4);
                paginas.Children.Add(g);
                int k = p;
                System.Windows.Shapes.Ellipse o = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Estilo.Texto };
                Border b = new Border { Child = o, Padding = new Thickness(5, 10, 5, 10), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                b.MouseLeftButtonUp += delegate { IrA(k, true); };
                puntos.Children.Add(b);
            }
            puntos.Visibility = total > 1 ? Visibility.Visible : Visibility.Hidden;
            IrA(Math.Min(pagina, total - 1), false);
        }

        void IrA(int p, bool suave)
        {
            pagina = Math.Max(0, Math.Min(total - 1, p));
            double x = -pagina * zona.ActualWidth;
            if (suave) foreach (FrameworkElement g in paginas.Children) Movimiento.Congelar(g, 430);
            if (suave) corrido.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, new Duration(TimeSpan.FromMilliseconds(380))) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } });
            else { corrido.BeginAnimation(TranslateTransform.XProperty, null); corrido.X = x; }
            for (int i = 0; i < puntos.Children.Count; i++) puntos.Children[i].Opacity = i == pagina ? .95 : .35;
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            base.OnPreviewMouseWheel(e);
            if (resultados.Visibility == Visibility.Visible && rollo.Visibility == Visibility.Visible || capa.Visibility == Visibility.Visible) return;
            e.Handled = true;
            if (Math.Sign(e.Delta) != Math.Sign(rueda)) rueda = 0;
            rueda += e.Delta;
            if (Math.Abs(rueda) < 120) return; // los touchpads mandan pasos pequeños
            IrA(pagina - Math.Sign(rueda), true);
            rueda = 0;
        }

        static TextBlock Rotulo(string s)
        {
            TextBlock t = Estilo.Txt(s, 13.5, Estilo.Texto, false);
            t.MaxWidth = CW - 14;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Margin = new Thickness(0, 9, 0, 0);
            return t;
        }

        static Border Celda(UIElement icono, string nombre, Action clic)
        {
            StackPanel s = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
            ScaleTransform z = new ScaleTransform(1, 1);
            ((FrameworkElement)icono).RenderTransform = z;
            ((FrameworkElement)icono).RenderTransformOrigin = new Point(.5, .5);
            s.Children.Add(icono);
            s.Children.Add(Rotulo(nombre));
            Border b = new Border { Child = s, Background = Brushes.Transparent };
            Action<double, int> a = delegate(double v, int ms)
            {
                DoubleAnimation an = new DoubleAnimation(v, new Duration(TimeSpan.FromMilliseconds(ms))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                z.BeginAnimation(ScaleTransform.ScaleXProperty, an);
                z.BeginAnimation(ScaleTransform.ScaleYProperty, an);
            };
            bool abajo = false;
            s.MouseEnter += delegate { a(1.08, 140); };
            s.MouseLeave += delegate { abajo = false; a(1, 180); };
            s.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { abajo = true; a(.92, 80); e.Handled = true; };
            s.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; if (!abajo) return; abajo = false; a(1, 120); clic(); };
            return b;
        }

        static FrameworkElement Imagen(string ruta, double tam, string nombre)
        {
            Grid g = new Grid { Width = tam, Height = tam, HorizontalAlignment = HorizontalAlignment.Center };
            TextBlock l = Estilo.Txt(nombre.Length > 0 ? nombre.Substring(0, 1).ToUpper() : "", tam * .42, Estilo.Texto, true);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(new Border { Background = Estilo.Encima, CornerRadius = new CornerRadius(tam * .24), Margin = new Thickness(tam * .05), Child = l });
            Iconos.Pedir(ruta, (int)Math.Ceiling(tam * Nativo.EscalaMayor()), delegate(ImageSource s)
            {
                g.Children.Clear();
                Image im = new Image { Source = s, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                g.Children.Add(im);
            });
            return g;
        }

        Border Mosaico(App a)
        {
            Border b = Celda(Imagen(a.RutaIcono, ICONO, a.Nombre), a.Nombre, delegate { Cerrar(); AbrirApp(a); });
            if (a.Nombre.Length > 18) b.ToolTip = Estilo.Pista(a.Nombre);
            b.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; MenuApp(a); };
            return b;
        }

        Border Carpeta(string nombre, List<App> l)
        {
            Grid g = new Grid { Width = ICONO, Height = ICONO, HorizontalAlignment = HorizontalAlignment.Center };
            g.Children.Add(Imagen("dm:grupo", ICONO, ""));
            System.Windows.Controls.Primitives.UniformGrid u = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Width = ICONO * .68, Height = ICONO * .68, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            foreach (App a in l.Take(9)) u.Children.Add(Imagen(a.RutaIcono, ICONO * .21, ""));
            g.Children.Add(u);
            return Celda(g, nombre, delegate { AbrirCarpeta(nombre, l); });
        }

        void AbrirCarpeta(string nombre, List<App> l)
        {
            capa.Children.Clear();
            Border velo = new Border { Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)) };
            velo.MouseLeftButtonUp += delegate { capa.Visibility = Visibility.Collapsed; };
            capa.Children.Add(velo);
            int cols = Math.Max(3, Math.Min(6, l.Count));
            WrapPanel w = new WrapPanel { Width = cols * CW };
            foreach (App a in l) { Border b = Mosaico(a); b.Width = CW; b.Height = CH; w.Children.Add(b); }
            DockPanel d = new DockPanel();
            TextBlock t = Estilo.Txt(nombre, 24, Estilo.Texto, true);
            t.FontFamily = Estilo.Titular;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Margin = new Thickness(0, 4, 0, 12);
            DockPanel.SetDock(t, System.Windows.Controls.Dock.Top);
            d.Children.Add(t);
            d.Children.Add(Movimiento.Rueda(new ScrollViewer { Content = w, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }));
            double e = mon.Escala, mw = mon.Area.Ancho / e, mh = mon.Area.Alto / e, an = cols * CW + 48, al = Math.Min(mh - 300, Math.Ceiling(l.Count / (double)cols) * CH + 84);
            FrameworkElement c = Estilo.Cristal(d, 34, new Thickness(24, 18, 24, 18), Vidrio.Pincel((mw - an) / 2, (mh - al) / 2, mw, mh));
            c.Width = an; c.Height = al;
            c.Margin = new Thickness(0);
            capa.Children.Add(c);
            capa.Visibility = Visibility.Visible;
            Estilo.Aparecer(c, 24);
        }

        // ---------------- Búsqueda ----------------
        void Refrescar()
        {
            espera.Stop();
            turno++;
            string q = caja.Text.Trim();
            bool buscando = q.Length > 0;
            paginas.Visibility = buscando ? Visibility.Collapsed : Visibility.Visible;
            rollo.Visibility = resultados.Visibility = buscando ? Visibility.Visible : Visibility.Collapsed;
            puntos.Opacity = buscando ? 0 : 1;
            if (!buscando) { Llenar(); return; }

            Nativo.GetCursorPos(out quieto);
            capa.Visibility = Visibility.Collapsed;
            rollo.ScrollToTop();
            resultados.Children.Clear();
            filas.Clear(); acciones.Clear(); sel = -1;
            string calc = Calculadora.Resolver(q);
            if (calc != null)
                Fila(calc, "Enter copia el resultado", null, Trazo.Calculo, delegate { try { Clipboard.SetText(calc); } catch { } }, null);
            foreach (App a in Aplicaciones.Buscar(q, 6))
            {
                App x = a;
                Fila(a.Nombre, "Aplicación", a.RutaIcono, null, delegate { AbrirApp(x); }, delegate { MenuApp(x); });
            }
            foreach (Evento ev in Agenda.Eventos.Where(v => Aplicaciones.Normalizar(v.Titulo).Contains(Aplicaciones.Normalizar(q))).Take(3))
            {
                Evento v = ev;
                Fila(ev.Titulo, "Evento · " + Textos.Fecha(ev.Desde) + (ev.TodoElDia ? "" : ", " + Textos.Hora(ev.Desde)), "dm:calendario", null, delegate { VentanaCalendario.Abrir(v.Desde, false); }, null);
            }
            Fila("Buscar “" + q + "” en la web", "Navegador", null, Trazo.Globo, delegate { Aplicaciones.Abrir(null, "https://www.google.com/search?q=" + Uri.EscapeDataString(q), false); }, null);
            Elegir(0);
            if (q.Length > 1) espera.Start();
        }

        void BuscarArchivos()
        {
            string q = caja.Text.Trim();
            int t = turno;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> l = Aplicaciones.BuscarArchivos(q, 10);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (t != turno || !visible || l.Count == 0) return;
                    TextBlock tit = Estilo.Txt("Archivos", 12.5, Estilo.Suave, true);
                    tit.Margin = new Thickness(16, 12, 0, 5);
                    resultados.Children.Add(tit);
                    foreach (string f in l)
                    {
                        string r = f;
                        Fila(Path.GetFileName(f), Path.GetDirectoryName(f), Directory.Exists(f) ? "dm:carpeta" : f, null, delegate { Aplicaciones.Abrir(null, r, false); }, delegate
                        {
                            MenuEn(new List<Opcion>
                            {
                                new Opcion { Texto = "Abrir", Accion = delegate { Cerrar(); Aplicaciones.Abrir(null, r, false); } },
                                new Opcion { Texto = "Mostrar en la carpeta", Accion = delegate { Cerrar(); Programa.Mostrar(r); } },
                                new Opcion { Texto = "Copiar ruta", Accion = delegate { try { Clipboard.SetText(r); } catch { } } }
                            });
                        });
                    }
                }));
            });
        }

        void Fila(string nombre, string detalle, string icono, string trazo, Action accion, Action menu)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            if (trazo != null) { System.Windows.Shapes.Path p = Trazo.Crear(trazo, 26, Estilo.Texto); p.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(p); }
            else g.Children.Add(Imagen(icono, 44, nombre));
            StackPanel t = new StackPanel { Margin = new Thickness(6, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Estilo.Txt(nombre, 15.5, Estilo.Texto, false));
            TextBlock dt = Estilo.Txt(detalle, 12, Estilo.Texto, false);
            dt.Opacity = .7;
            t.Children.Add(dt);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            Border f = new Border { Child = g, Height = 62, CornerRadius = new CornerRadius(16), Background = Brushes.Transparent };
            int i = filas.Count;
            filas.Add(f);
            acciones.Add(accion);
            f.MouseMove += delegate
            {
                // Los resultados aparecen bajo un mouse quieto: eso no cuenta como elegir.
                POINT q; Nativo.GetCursorPos(out q);
                if (q.X == quieto.X && q.Y == quieto.Y) return;
                if (sel != i) Elegir(i);
            };
            f.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Ejecutar(i); };
            if (menu != null) f.MouseRightButtonUp += delegate { menu(); };
            resultados.Children.Add(f);
        }

        void Elegir(int i)
        {
            if (sel >= 0 && sel < filas.Count) filas[sel].Background = Brushes.Transparent;
            sel = i;
            if (sel >= 0 && sel < filas.Count) filas[sel].Background = Estilo.Presionado;
        }

        void Ejecutar(int i)
        {
            if (i < 0 || i >= acciones.Count) return;
            Action a = acciones[i];
            Cerrar();
            a();
        }

        static void AbrirApp(App a)
        {
            Config.Actual.SumarUso(a.Clave);
            Aplicaciones.Abrir(a.Id, a.Ruta, false);
        }

        void MenuApp(App a)
        {
            List<Opcion> l = new List<Opcion> { new Opcion { Texto = "Abrir", Accion = delegate { Cerrar(); AbrirApp(a); } } };
            if (a.Destino != null && a.Destino.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(a.Destino))
            {
                l.Add(new Opcion { Texto = "Abrir como administrador", Accion = delegate { Cerrar(); Aplicaciones.Abrir(null, a.Destino, true); } });
                l.Add(new Opcion { Texto = "Mostrar en la carpeta", Accion = delegate { Cerrar(); Programa.Mostrar(a.Destino); } });
            }
            l.Add(Opcion.Linea);
            l.Add(new Opcion { Texto = "Mantener en el dock", Accion = delegate { Programa.Fijar(new Fijado { Nombre = a.Nombre, AppId = a.Id, Ruta = a.Ruta ?? a.Destino, Destino = a.Destino }); Activate(); } });
            l.Add(new Opcion { Texto = "Ocultar de Inicio", Accion = delegate
            {
                if (Config.Actual.Ocultas == null) Config.Actual.Ocultas = new List<string>();
                Config.Actual.Ocultas.Add(a.Clave);
                Config.Actual.Guardar();
                capa.Visibility = Visibility.Collapsed;
                pendiente = true;
                Activate();
                Refrescar();
            } });
            l.Add(new Opcion { Texto = "Desinstalar…", Accion = delegate { Cerrar(); Aplicaciones.Abrir(null, "ms-settings:appsfeatures", false); } });
            MenuEn(l);
        }

        static void MenuEn(List<Opcion> l)
        {
            POINT p;
            Nativo.GetCursorPos(out p);
            Menu.Mostrar(l, p.X, p.Y, false);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            bool buscando = caja.Text.Length > 0;
            e.Handled = true;
            if (e.Key == Key.Escape) { if (capa.Visibility == Visibility.Visible) capa.Visibility = Visibility.Collapsed; else if (buscando) caja.Text = ""; else Cerrar(); }
            else if (e.Key == Key.Enter && buscando) Ejecutar(sel);
            else if (buscando && (e.Key == Key.Down || e.Key == Key.Up) && filas.Count > 0)
            {
                Elegir((sel + (e.Key == Key.Down ? 1 : filas.Count - 1)) % filas.Count);
                filas[sel].BringIntoView();
            }
            else if (!buscando && (e.Key == Key.Right || e.Key == Key.PageDown)) IrA(pagina + 1, true);
            else if (!buscando && (e.Key == Key.Left || e.Key == Key.PageUp)) IrA(pagina - 1, true);
            else e.Handled = false;
        }
    }
}
