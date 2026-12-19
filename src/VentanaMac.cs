// Ventana con semáforo, barra de título alta y vidrio. Es una ventana normal de Windows
// por dentro: se acopla a los lados, se maximiza, tiene sombra y usa la tarjeta gráfica.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace EscritorioDM
{
    class VentanaMac : Window
    {
        public IntPtr Handle;
        readonly string id;
        readonly Grid raiz = new Grid();
        readonly Border marco;
        ImageBrush vidrio;
        protected readonly DockPanel Titulo = new DockPanel { Height = 48 };
        protected readonly ContentControl Cuerpo = new ContentControl { Focusable = false };

        public VentanaMac(string id, string titulo, double ancho, double alto, bool redimensionable)
        {
            this.id = id;
            Title = titulo;
            // En pantallas pequeñas se ajusta para que quepa entera.
            Rect libre = SystemParameters.WorkArea;
            if (libre.Width > 200) { ancho = Math.Min(ancho, libre.Width - 16); alto = Math.Min(alto, libre.Height - 16); }
            Width = ancho; Height = alto;
            MinWidth = redimensionable ? Math.Min(520, ancho) : ancho; MinHeight = redimensionable ? 320 : 200;
            ResizeMode = redimensionable ? ResizeMode.CanResize : ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Estilo.Fuente;
            UseLayoutRounding = true;
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
            });
            marco = new Border { Child = raiz };
            Content = marco;
            LocationChanged += delegate { Alinear(); };
            SizeChanged += delegate { Alinear(); };
            StateChanged += delegate
            {
                // Maximizada, Windows la deja unos píxeles fuera de la pantalla.
                raiz.Margin = WindowState == WindowState.Maximized ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 4) : new Thickness(0);
                Alinear();
            };
            Vidrio.Cambio += Revestir;
            Estilo.Cambio += Rehacer;
            Closed += delegate { Vidrio.Cambio -= Revestir; Estilo.Cambio -= Rehacer; Programa.Olvidar(Handle); };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Handle = new WindowInteropHelper(this).Handle;
            Programa.Registrar(Handle, id);
            int redondo = 2;
            Nativo.DwmSetWindowAttribute(Handle, 33, ref redondo, 4); // esquinas redondas en Windows 11
            Revestir();
        }

        // Las clases hijas construyen aquí su interfaz; se repite al cambiar de tema.
        protected virtual void Construir() { }

        protected void Rehacer()
        {
            Titulo.Children.Clear();
            raiz.Children.Clear();
            raiz.RowDefinitions.Clear();
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            raiz.RowDefinitions.Add(new RowDefinition());
            raiz.Background = Estilo.TinteVentana;
            Border viejo = Titulo.Parent as Border;
            if (viejo != null) viejo.Child = null;
            raiz.Children.Add(new Border { Child = Titulo, Background = Estilo.TinteTitulo, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(0, 0, 0, 1) });
            Grid.SetRow(Cuerpo, 1);
            raiz.Children.Add(Cuerpo);
            StackPanel luces = Semaforo();
            Titulo.Children.Add(luces);
            Construir();
            Revestir();
        }

        protected static T Activo<T>(T e) where T : UIElement { WindowChrome.SetIsHitTestVisibleInChrome(e, true); return e; }

        StackPanel Semaforo()
        {
            StackPanel s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(13, 0, 10, 0), Background = Brushes.Transparent };
            string[] signos = { "M3.6,3.6 L8.4,8.4 M8.4,3.6 L3.6,8.4", "M3,6 H9", "M6,3 V9 M3,6 H9" };
            Color[] c = { Color.FromRgb(255, 95, 87), Color.FromRgb(254, 188, 46), Color.FromRgb(40, 200, 64) };
            Path[] p = new Path[3];
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                Grid g = new Grid { Width = 21, Height = 30, Background = Brushes.Transparent };
                bool util = k < 2 || ResizeMode == ResizeMode.CanResize;
                g.Children.Add(new Ellipse { Width = 13, Height = 13, Fill = util ? new SolidColorBrush(c[i]) : Estilo.Presionado, Stroke = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), StrokeThickness = .5 });
                p[i] = new Path { Data = Geometry.Parse(signos[i]), Stroke = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), StrokeThickness = 1.3, Width = 12, Height = 12, Visibility = Visibility.Hidden, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                if (util) g.Children.Add(p[i]);
                g.MouseLeftButtonDown += delegate(object o, System.Windows.Input.MouseButtonEventArgs e) { e.Handled = true; };
                g.MouseLeftButtonUp += delegate
                {
                    if (k == 0) Close();
                    else if (k == 1) WindowState = WindowState.Minimized;
                    else if (util) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                };
                s.Children.Add(g);
            }
            s.MouseEnter += delegate { foreach (Path q in p) q.Visibility = Visibility.Visible; };
            s.MouseLeave += delegate { foreach (Path q in p) q.Visibility = Visibility.Hidden; };
            return Activo(s);
        }

        // ---- Vidrio: el fondo desenfocado queda fijo a la pantalla mientras la ventana se mueve ----
        void Revestir()
        {
            if (Handle == IntPtr.Zero) return;
            Monitor m = MiMonitor();
            double e = m.Escala; // la medida de WPF solo existe en Windows recientes
            vidrio = Vidrio.Pincel(0, 0, m.Area.Ancho / e, m.Area.Alto / e).Clone();
            marco.Background = vidrio;
            Alinear();
        }

        Monitor MiMonitor()
        {
            IntPtr h = Nativo.MonitorFromWindow(Handle, 2);
            Monitor r = null;
            foreach (Monitor m in Nativo.Monitores()) if (r == null || m.Handle == h) r = m;
            return r;
        }

        void Alinear()
        {
            if (vidrio == null || WindowState == WindowState.Minimized) return;
            RECT r;
            Nativo.GetWindowRect(Handle, out r);
            Monitor m = MiMonitor();
            double e = m.Escala; // la medida de WPF solo existe en Windows recientes
            vidrio.Viewport = new Rect((m.Area.L - r.L) / e, (m.Area.T - r.T) / e, m.Area.Ancho / e, m.Area.Alto / e);
        }

        public void Mostrar()
        {
            if (raiz.Children.Count == 0) Rehacer();
            Show();
            Nativo.Activar(Handle);
            Activate();
        }

        // Botón de la barra de título.
        protected static Border Herramienta(string trazo, string pista, Action a)
        {
            Border b = Estilo.Boton(Trazo.Crear(trazo, 18, Estilo.Texto), new Thickness(7, 6, 7, 6), 8, a);
            b.ToolTip = Estilo.Pista(pista);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Margin = new Thickness(1, 0, 1, 0);
            return Activo(b);
        }
    }
}
