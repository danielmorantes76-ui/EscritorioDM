// Paneles que salen del dock: vistas previas de ventanas, grupos tipo iPhone y carpetas.
// Aparecen al pasar el mouse y se van solos al alejarlo, sin quitarle el foco a tu programa.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EscritorioDM
{
    class PanelDock : VentanaBase
    {
        static PanelDock abierto;
        static DispatcherTimer espera;
        static Action pendiente;
        protected readonly Monitor Mon;
        protected readonly double E;
        readonly string clave;
        readonly DispatcherTimer vigia;
        int fuera;
        protected bool Retenido; // mientras se escribe un nombre no se cierra
        bool cerrando;

        // El dock no se esconde mientras se usa algo que salió de él.
        public static bool AbiertoEn(Monitor m) { return abierto != null && abierto.Mon.Handle == m.Handle; }
        public static string Clave { get { return abierto == null ? null : abierto.clave; } }

        // El mouse se detuvo sobre un elemento del dock.
        // haciaArriba: el mouse va camino del panel; rozar el icono vecino no debe cerrarlo ni cambiarlo.
        public static void Programar(Action abrir, int ms, bool haciaArriba = false)
        {
            if (espera == null)
            {
                espera = new DispatcherTimer();
                espera.Tick += delegate { espera.Stop(); Action a = pendiente; pendiente = null; if (a != null) a(); };
            }
            espera.Stop();
            pendiente = abrir;
            if (abrir == null) return;
            // Si ya hay un panel abierto, pasar al siguiente es inmediato.
            espera.Interval = TimeSpan.FromMilliseconds(abierto != null ? (haciaArriba ? 280 : 60) : ms);
            espera.Start();
        }

        public static void CerrarAbierto() { Programar(null, 0); if (abierto != null) abierto.Cerrar(); }

        protected PanelDock(Monitor m, string clave, bool transparente) : base(true, transparente)
        {
            Mon = m;
            E = m.Escala;
            this.clave = clave;
            Topmost = true;
            vigia = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            vigia.Tick += delegate { Vigilar(); };
        }

        protected void Abrir()
        {
            if (abierto != null) abierto.Cerrar();
            abierto = this;
            Show();
            vigia.Start();
        }

        void Vigilar()
        {
            if (Retenido || Menu.HayAbierto || Mouse.LeftButton == MouseButtonState.Pressed) { fuera = 0; return; }
            POINT p;
            RECT r;
            Nativo.GetCursorPos(out p);
            Nativo.GetWindowRect(Handle, out r);
            int m = (int)(10 * E), abajo = (int)(EscritorioDM.Dock.AltoReservado * E);
            bool dentro = (p.X >= r.L - m && p.X < r.R + m && p.Y >= r.T - m && p.Y < Mon.Area.B - abajo + m) ||
                          (p.Y >= Mon.Area.B - abajo && p.Y < Mon.Area.B && EscritorioDM.Dock.SobreElemento(clave));
            fuera = dentro ? 0 : fuera + 1;
            if (fuera > 3) Cerrar();
        }

        // Borde inferior del panel: justo encima de los iconos aumentados.
        protected double Base { get { return Mon.Area.Alto / E - EscritorioDM.Dock.AltoReservado - Config.Actual.TamIcono * (Config.Actual.Aumento - 1) - 2; } }

        protected virtual void AlCerrar() { }

        public void Cerrar()
        {
            if (cerrando) return;
            cerrando = true;
            vigia.Stop();
            if (abierto == this) abierto = null;
            EscritorioDM.Dock.DespertarTodos();
            AlCerrar();
            Movimiento.Cerrar(this, 10);
        }
    }

    // ---------------- Vistas previas ----------------
    class Previas : PanelDock
    {
        const double W = 224, H = 140, PAD = 12;
        int minis;
        readonly Dictionary<IntPtr, Grid> huecos = new Dictionary<IntPtr, Grid>();
        readonly DispatcherTimer fresco = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };

        public static void Mostrar(Monitor m, Elemento e, double centro)
        {
            if (e.Ventanas.Count == 0) { CerrarAbierto(); return; }
            new Previas(m, e, centro);
        }

        // Las miniaturas en vivo de Windows obligan a una ventana de esquinas rectas. Con fotos
        // que se renuevan mientras está abierta se ve casi igual, y abiertas y minimizadas quedan iguales.
        Previas(Monitor m, Elemento e, double centro) : base(m, e.Clave, true)
        {
            List<Ventana> vs = e.Ventanas.Take(Math.Max(1, (int)((m.Area.Ancho / E - 40) / (W + PAD)))).ToList();
            double w = vs.Count * (W + PAD) + PAD, h = H + 44 + PAD, mw = m.Area.Ancho / E, mh = m.Area.Alto / E, so = Estilo.SOMBRA;
            double x = Math.Max(8, Math.Min(mw - w - 8, centro - w / 2)), y = Base - h;
            Poner(m, x - so, y - so, w + 2 * so, h + 2 * so);
            Canvas c = new Canvas();
            for (int i = 0; i < vs.Count; i++) Carta(c, vs[i], e, PAD + i * (W + PAD));
            Content = Estilo.Cristal(c, 22, new Thickness(0), Vidrio.Pincel(x, y, mw, mh));
            Fotos.Nueva += AlLlegar;
            fresco.Tick += delegate { Renovar(); };
            fresco.Start();
            Renovar();
            Abrir();
        }

        void Renovar() { if (Dock.EnMovimiento && minis++ < 4) { Movimiento.Luego(200, delegate { if (fresco.IsEnabled) Renovar(); }); return; } minis = 0; foreach (IntPtr h in huecos.Keys) Fotos.Pedir(h); }

        void AlLlegar(IntPtr h) { if (huecos.ContainsKey(h)) Pintar(h); }

        void Pintar(IntPtr h)
        {
            BitmapSource f = Fotos.De(h);
            if (f == null) return;
            Grid g = huecos[h];
            double k = Math.Min(W / f.PixelWidth, H / f.PixelHeight);
            g.Children.Clear();
            g.Children.Add(Fotos.Cuadro(f, f.PixelWidth * k, f.PixelHeight * k, 10));
        }

        void Carta(Canvas c, Ventana v, Elemento e, double x)
        {
            DockPanel t = new DockPanel { Width = W, Height = 30 };
            Border cerrar = Estilo.Boton(Trazo.Crear(Trazo.Cerrar, 14, Estilo.Texto), new Thickness(5), 12, delegate { Nativo.PostMessage(v.H, 0x10, IntPtr.Zero, IntPtr.Zero); Cerrar(); });
            DockPanel.SetDock(cerrar, System.Windows.Controls.Dock.Right);
            t.Children.Add(cerrar);
            TextBlock n = Estilo.Txt(v.Titulo, 12.5, Estilo.Texto, false);
            n.Margin = new Thickness(8, 0, 4, 0);
            t.Children.Add(n);
            Grid g = new Grid { Width = W, Height = H };
            if (e.Icono != null) g.Children.Add(new Image { Source = e.Icono, Width = 52, Height = 52 });
            huecos[v.H] = g;
            Pintar(v.H);
            StackPanel s = new StackPanel();
            s.Children.Add(t);
            s.Children.Add(new Border { Background = Estilo.Encima, CornerRadius = new CornerRadius(12), Child = g });
            Border b = new Border { Child = s, Padding = new Thickness(5), CornerRadius = new CornerRadius(17), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.Background = Estilo.Encima; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate { IntPtr h = v.H; Cerrar(); Nativo.Activar(h); };
            Canvas.SetLeft(b, x - 6);
            Canvas.SetTop(b, 6);
            c.Children.Add(b);
        }

        protected override void AlCerrar() { fresco.Stop(); Fotos.Nueva -= AlLlegar; }
    }

    // ---------------- Grupos y carpetas ----------------
    class PanelGrupo : PanelDock
    {
        const double CELDA = 98, ALTO = 100;
        const int COLS = 5;
        readonly Fijado grupo;
        readonly string carpeta;
        readonly double centro;
        readonly StackPanel cuerpo = new StackPanel();
        readonly Dictionary<Border, Fijado> celdas = new Dictionary<Border, Fijado>();
        Grid titulo;
        Border arrastrado;
        Point inicio;
        bool moviendo, primera = true;

        public static void Mostrar(Monitor m, Elemento e, double centro)
        {
            if (Clave == e.Clave) return;
            PanelGrupo p = new PanelGrupo(m, e, centro);
            if (p.carpeta == null) p.Armar(p.grupo.Grupo);
            else p.LeerCarpeta();
        }

        PanelGrupo(Monitor m, Elemento e, double centro) : base(m, e.Clave, true)
        {
            this.centro = centro;
            grupo = e.Fijado;
            if (grupo.Grupo == null) carpeta = e.Ruta;
            AllowDrop = carpeta == null;
            DragOver += delegate(object s, DragEventArgs a) { a.Effects = a.Data.GetDataPresent(DataFormats.FileDrop) ? a.AllowedEffects & (DragDropEffects.Link | DragDropEffects.Copy) : DragDropEffects.None; a.Handled = true; };
            Drop += delegate(object s, DragEventArgs a) { a.Handled = true; foreach (string f in (a.Data.GetData(DataFormats.FileDrop) as string[]) ?? new string[0]) grupo.Grupo.Add(EscritorioDM.Dock.DesdeArchivo(f)); Cambio(); };
        }

        // Los más recientes primero, como las pilas de Mac.
        void LeerCarpeta()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Fijado> l = new List<Fijado>();
                try
                {
                    l = new DirectoryInfo(carpeta).EnumerateFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                        .OrderByDescending(f => f.LastWriteTime).Take(20).Select(f => new Fijado { Nombre = f.Name, Ruta = f.FullName }).ToList();
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(delegate { Armar(l); }));
            });
        }

        void Cambio() { Config.Actual.Guardar(); Armar(grupo.Grupo); Programa.RefrescarDock(); }

        void Armar(List<Fijado> l)
        {
            cuerpo.Children.Clear();
            celdas.Clear();
            int cols = Math.Max(3, Math.Min(COLS, l.Count(f => !f.Separador)));
            double w = cols * CELDA + 28, h = 48 + 22;

            titulo = new Grid { Height = 34, Margin = new Thickness(8, 0, 4, 6) };
            Titulo();
            cuerpo.Children.Add(titulo);

            WrapPanel fila = null;
            int n = 0;
            Action cerrarFila = delegate { if (fila != null) { h += Math.Ceiling(n / (double)cols) * ALTO; fila = null; n = 0; } };
            foreach (Fijado f in l)
            {
                if (f.Separador)
                {
                    cerrarFila();
                    cuerpo.Children.Add(Separador(f));
                    h += 34;
                    continue;
                }
                if (fila == null) { fila = new WrapPanel { Width = cols * CELDA }; cuerpo.Children.Add(fila); }
                fila.Children.Add(Celda(f));
                n++;
            }
            cerrarFila();
            if (l.Count == 0)
            {
                TextBlock v = Estilo.Txt(carpeta != null ? "Carpeta vacía" : "Arrastra aquí programas, archivos o carpetas", 13, Estilo.Suave, false);
                v.HorizontalAlignment = HorizontalAlignment.Center;
                v.TextWrapping = TextWrapping.Wrap;
                v.TextAlignment = TextAlignment.Center;
                cuerpo.Children.Add(new Border { Height = ALTO, Child = v });
                h += ALTO;
            }
            double mw = Mon.Area.Ancho / E, mh = Mon.Area.Alto / E, so = Estilo.SOMBRA;
            bool rueda = h > Base - Barra.ALTO - 20;
            h = Math.Min(h, Base - Barra.ALTO - 20);
            double x = Math.Max(8, Math.Min(mw - w - 8, centro - w / 2)), y = Base - h;
            Poner(Mon, x - so, y - so, w + 2 * so, h + 2 * so);
            ScrollViewer viejo = cuerpo.Parent as ScrollViewer;
            if (viejo != null) viejo.Content = null;
            ScrollViewer sv = new ScrollViewer { Content = cuerpo, VerticalScrollBarVisibility = rueda ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled, Focusable = false };
            Movimiento.Rueda(sv);
            FrameworkElement c = Estilo.Cristal(sv, 24, new Thickness(13, 10, 13, 10), Vidrio.Pincel(x, y, mw, mh));
            Content = c;
            if (!primera) return;
            primera = false;
            Abrir();
            // Se despliega creciendo desde su icono.
            c.RenderTransformOrigin = new Point((centro - x + so) / (w + 2 * so), 1);
            ScaleTransform t = new ScaleTransform(.6, .6);
            c.RenderTransform = t;
            Duration d = new Duration(TimeSpan.FromMilliseconds(240));
            System.Windows.Media.Animation.IEasingFunction s = new System.Windows.Media.Animation.BackEase { Amplitude = .28, EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            t.BeginAnimation(ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(.6, 1, d) { EasingFunction = s });
            t.BeginAnimation(ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(.6, 1, d) { EasingFunction = s });
            c.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(130))));
        }

        void Titulo()
        {
            titulo.Children.Clear();
            TextBlock t = Estilo.Txt(grupo.Nombre, 15, Estilo.Texto, true);
            Border b = new Border { Child = t, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left };
            if (carpeta == null)
            {
                b.Cursor = Cursors.IBeam;
                b.MouseLeftButtonUp += delegate { Escribir(titulo, grupo, Titulo); };
            }
            titulo.Children.Add(b);
            Border m = carpeta != null
                ? Estilo.Boton(Estilo.Txt("Abrir", 13, Estilo.AcentoTexto, true), new Thickness(10, 4, 10, 5), 8, delegate { Cerrar(); Aplicaciones.Abrir(null, carpeta, false); })
                : Estilo.Boton(Estilo.Txt("+", 18, Estilo.Suave, false), new Thickness(9, 0, 9, 3), 8, delegate
                {
                    En(new List<Opcion>
                    {
                        new Opcion { Texto = "Agregar separador", Accion = delegate { grupo.Grupo.Add(new Fijado { Nombre = "Sección", Separador = true }); Cambio(); } },
                        new Opcion { Texto = "Agregar programa o archivo…", Accion = delegate
                        {
                            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, DereferenceLinks = false };
                            if (d.ShowDialog() != true) return;
                            foreach (string f in d.FileNames) grupo.Grupo.Add(EscritorioDM.Dock.DesdeArchivo(f));
                            Config.Actual.Guardar();
                            Programa.RefrescarDock();
                        } }
                    });
                });
            m.HorizontalAlignment = HorizontalAlignment.Right;
            titulo.Children.Add(m);
        }

        // Cambia un nombre en el sitio. Solo entonces el panel toma el teclado.
        void Escribir(Grid donde, Fijado f, Action listo)
        {
            Retenido = true;
            TextBox t = new TextBox
            {
                Text = f.Nombre, FontSize = 14, FontFamily = Estilo.Fuente, Background = Estilo.Campo, Foreground = Estilo.Texto, BorderBrush = Estilo.Acento, BorderThickness = new Thickness(1.5),
                CaretBrush = Estilo.Texto, SelectionBrush = Estilo.Acento, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(4, 1, 4, 1), Margin = new Thickness(-6, 2, 40, 2)
            };
            donde.Children.Clear();
            donde.Children.Add(t);
            bool hecho = false;
            Action<bool> fin = delegate(bool si)
            {
                if (hecho) return;
                hecho = true;
                Retenido = false;
                if (si && t.Text.Trim().Length > 0) { f.Nombre = t.Text.Trim(); Config.Actual.Guardar(); Programa.RefrescarDock(); }
                listo();
            };
            t.PreviewKeyDown += delegate(object s, KeyEventArgs k) { if (k.Key == Key.Enter) { k.Handled = true; fin(true); } else if (k.Key == Key.Escape) { k.Handled = true; fin(false); } };
            t.LostKeyboardFocus += delegate { fin(true); };
            Nativo.TraerAlFrente(Handle);
            Activate();
            t.Focus();
            t.SelectAll();
        }

        // ───── NOMBRE ─────
        FrameworkElement Separador(Fijado f)
        {
            Grid g = new Grid { Height = 34, Background = Brushes.Transparent };
            Action pintar = null;
            pintar = delegate
            {
                g.Children.Clear();
                g.ColumnDefinitions.Clear();
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                for (int i = 0; i < 3; i += 2)
                {
                    Border l = new Border { Height = 1, Background = Estilo.Presionado, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 2, 8, 0) };
                    Grid.SetColumn(l, i);
                    g.Children.Add(l);
                }
                TextBlock t = Estilo.Txt(f.Nombre.ToUpper(), 11, Estilo.Suave, true);
                Grid.SetColumn(t, 1);
                g.Children.Add(t);
            };
            pintar();
            Action editar = delegate { g.ColumnDefinitions.Clear(); Escribir(g, f, pintar); };
            g.MouseLeftButtonUp += delegate { if (!Retenido) editar(); };
            g.MouseRightButtonUp += delegate
            {
                En(new List<Opcion>
                {
                    new Opcion { Texto = "Cambiar nombre", Accion = editar },
                    new Opcion { Texto = "Subir", Accion = delegate { Correr(f, -1); } },
                    new Opcion { Texto = "Bajar", Accion = delegate { Correr(f, 1); } },
                    Opcion.Linea,
                    new Opcion { Texto = "Quitar separador", Accion = delegate { grupo.Grupo.Remove(f); Cambio(); } }
                });
            };
            return g;
        }

        void Correr(Fijado f, int d)
        {
            int i = grupo.Grupo.IndexOf(f), j = i + d;
            if (j < 0 || j >= grupo.Grupo.Count) return;
            grupo.Grupo.RemoveAt(i);
            grupo.Grupo.Insert(j, f);
            Cambio();
        }

        Border Celda(Fijado f)
        {
            StackPanel s = new StackPanel();
            Grid g = new Grid { Width = 54, Height = 54 };
            TextBlock l = Estilo.Txt(f.Nombre.Length > 0 ? f.Nombre.Substring(0, 1).ToUpper() : "", 22, Estilo.Texto, true);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(l);
            Action<ImageSource> poner = delegate(ImageSource i)
            {
                g.Children.Clear();
                Image im = new Image { Source = i, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                g.Children.Add(im);
            };
            int px = (int)(54 * E);
            if (carpeta == null) Iconos.Pedir(f.RutaIcono, px, poner);
            else if (Directory.Exists(f.Ruta)) Iconos.PedirArchivo(Carpetas.Icono(f.Ruta), Carpetas.Icono(f.Ruta), px, false, poner);
            else Iconos.PedirArchivo(f.Ruta, f.Ruta, px, true, poner);
            s.Children.Add(g);
            TextBlock t = Estilo.Txt(f.Nombre, 12, Estilo.Texto, false);
            t.MaxWidth = CELDA - 12;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Margin = new Thickness(0, 7, 0, 0);
            s.Children.Add(t);
            Border b = new Border { Child = s, Width = CELDA, Height = ALTO, Padding = new Thickness(0, 10, 0, 0), CornerRadius = new CornerRadius(14), Background = Brushes.Transparent };
            if (f.Nombre.Length > 13) b.ToolTip = Estilo.Pista(f.Nombre);
            celdas[b] = f;
            b.MouseEnter += delegate { b.Background = Estilo.Encima; };
            b.MouseLeave += delegate { if (b != arrastrado) b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs a) { arrastrado = b; moviendo = false; inicio = a.GetPosition(this); b.CaptureMouse(); };
            b.MouseMove += delegate(object o, MouseEventArgs a)
            {
                if (arrastrado != b || carpeta != null) return;
                Vector d = a.GetPosition(this) - inicio;
                if (!moviendo && d.Length < 8) return;
                moviendo = true;
                b.RenderTransform = new TranslateTransform(d.X, d.Y);
                b.Opacity = .8;
                Panel.SetZIndex(b, 9);
            };
            b.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs a)
            {
                if (arrastrado != b) return;
                b.ReleaseMouseCapture();
                arrastrado = null;
                if (!moviendo) { Cerrar(); Aplicaciones.Abrir(f.AppId, f.Ruta, false); return; }
                // Cae en el lugar de la celda más cercana.
                Point p = a.GetPosition(this);
                Border cerca = celdas.Keys.Where(k => k != b).OrderBy(k => (k.TranslatePoint(new Point(CELDA / 2, ALTO / 2), this) - p).Length).FirstOrDefault();
                if (cerca != null && (cerca.TranslatePoint(new Point(CELDA / 2, ALTO / 2), this) - p).Length < CELDA * 1.2)
                {
                    bool despues = p.X > cerca.TranslatePoint(new Point(CELDA / 2, 0), this).X;
                    Fijado otro = celdas[cerca];
                    grupo.Grupo.Remove(f);
                    grupo.Grupo.Insert(grupo.Grupo.IndexOf(otro) + (despues ? 1 : 0), f);
                }
                Cambio();
            };
            b.MouseRightButtonUp += delegate
            {
                List<Opcion> l2 = new List<Opcion> { new Opcion { Texto = "Abrir", Accion = delegate { Cerrar(); Aplicaciones.Abrir(f.AppId, f.Ruta, false); } } };
                if (f.Ruta != null && f.AppId == null) l2.Add(new Opcion { Texto = "Mostrar en la carpeta", Accion = delegate { Cerrar(); Programa.Mostrar(f.Ruta); } });
                if (carpeta == null)
                {
                    l2.Add(Opcion.Linea);
                    l2.Add(new Opcion { Texto = "Sacar al dock", Accion = delegate { grupo.Grupo.Remove(f); Cambio(); Programa.Fijar(f); } });
                    l2.Add(new Opcion { Texto = "Quitar del grupo", Accion = delegate { grupo.Grupo.Remove(f); Cambio(); } });
                }
                En(l2);
            };
            return b;
        }

        static void En(List<Opcion> l)
        {
            POINT p;
            Nativo.GetCursorPos(out p);
            Menu.Mostrar(l, p.X, p.Y, true);
        }
    }

    // ---------------- Animación de inicio ----------------
    class Presentacion : VentanaBase
    {
        static IntPtr mia;
        static volatile bool listo;

        // Corre en su propio hilo: el resto del programa puede cargar sin frenar la animación.
        public static void Mostrar()
        {
            Monitor m = Nativo.Monitores().First(x => x.Principal);
            double e = m.Escala;
            Brush fondo = Vidrio.Pincel(0, 0, m.Area.Ancho / e, m.Area.Alto / e);
            System.Threading.ManualResetEvent visible = new System.Threading.ManualResetEvent(false);
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                try
                {
                    Presentacion p = new Presentacion(m, fondo);
                    p.ContentRendered += delegate { visible.Set(); };
                    p.Closed += delegate { mia = IntPtr.Zero; Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background); };
                    p.Show();
                    mia = p.Handle;
                    Dispatcher.Run();
                }
                catch (Exception x) { Registro.Escribir("Presentación", x); }
                finally { mia = IntPtr.Zero; visible.Set(); }
            });
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.IsBackground = true;
            t.Priority = System.Threading.ThreadPriority.AboveNormal;
            t.Start();
            visible.WaitOne(1500); // así no asoma el escritorio a medio armar
        }

        // Las ventanas que se crean mientras tanto quedan debajo.
        public static void Encima()
        {
            IntPtr h = mia;
            if (h != IntPtr.Zero) Nativo.SetWindowPos(h, Nativo.TOPMOST, 0, 0, 0, 0, Nativo.SWP_NOMOVE | Nativo.SWP_NOSIZE | Nativo.SWP_NOACTIVATE);
        }

        // El escritorio ya está armado: se puede descubrir.
        public static void Terminar() { listo = true; }

        Presentacion(Monitor m, Brush fondo) : base(true, true)
        {
            Topmost = true;
            Ubicar(m, m.Area.L, m.Area.T, m.Area.Ancho, m.Area.Alto);
            IsHitTestVisible = false;
            Grid g = new Grid { Background = fondo };
            g.Children.Add(new Border { Background = new SolidColorBrush(Estilo.Oscuro ? Color.FromArgb(110, 10, 10, 18) : Color.FromArgb(90, 255, 255, 255)) });
            Content = g;
            ContentRendered += delegate
            {
                FrameworkElement marca = Marca();
                ScaleTransform z = new ScaleTransform(1, 1);
                marca.RenderTransformOrigin = new Point(.5, .5);
                marca.RenderTransform = z;
                g.Children.Add(marca);
                TimeSpan ini = TimeSpan.Zero, fin = TimeSpan.Zero;
                EventHandler paso = null;
                paso = delegate(object o, EventArgs a)
                {
                    TimeSpan t = ((RenderingEventArgs)a).RenderingTime;
                    if (ini == TimeSpan.Zero) ini = t;
                    double s = (t - ini).TotalSeconds;
                    if (fin == TimeSpan.Zero)
                    {
                        if (s < 1.35 || (!listo && s < 8)) return;
                        fin = t;
                    }
                    // La marca se acerca y todo se desvanece sobre el escritorio ya listo.
                    double k = Math.Min(1, (t - fin).TotalSeconds / .5), u = k * k * (3 - 2 * k);
                    z.ScaleX = z.ScaleY = 1 + .2 * u;
                    g.Opacity = 1 - u;
                    if (k < 1) return;
                    CompositionTarget.Rendering -= paso;
                    Close();
                };
                CompositionTarget.Rendering += paso;
            };
        }

        static FrameworkElement Marca()
        {
            Brush tinta = Estilo.Oscuro ? Brushes.White : new SolidColorBrush(Color.FromRgb(29, 29, 31));
            Duration rapido = new Duration(TimeSpan.FromMilliseconds(500));
            ImageSource logo = Barra.Logo(400);
            if (logo != null)
            {
                Image i = new Image { Source = logo, Height = 200, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
                RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
                i.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, rapido) { BeginTime = TimeSpan.FromMilliseconds(120) });
                return i;
            }
            // Sin logo: las letras se trazan y luego se rellenan.
#pragma warning disable 618
            FormattedText t = new FormattedText("DM", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Estilo.Titular, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 150, tinta);
#pragma warning restore 618
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path
            {
                Data = t.BuildGeometry(new Point(0, 0)), Stroke = tinta, StrokeThickness = 3, Fill = tinta.Clone(), StrokeDashArray = new DoubleCollection { 320, 320 }, StrokeDashOffset = 320,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            p.Fill.Opacity = 0;
            p.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, new System.Windows.Media.Animation.DoubleAnimation(320, 0, new Duration(TimeSpan.FromMilliseconds(950))) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut } });
            p.Fill.BeginAnimation(Brush.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, rapido) { BeginTime = TimeSpan.FromMilliseconds(700) });
            return p;
        }
    }
}
