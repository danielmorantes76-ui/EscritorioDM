// Ventana de ajustes. Los cambios se ven al momento; no hay botón "Aplicar".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EscritorioDM
{
    class Ajustes : VentanaMac
    {
        static Ajustes abierta;
        StackPanel lista, tarjeta;

        public static void Abrir()
        {
            if (abierta == null) abierta = new Ajustes();
            abierta.Mostrar();
        }

        Ajustes() : base("dm:ajustes", "Ajustes", 540, 700, false)
        {
            Closed += delegate { abierta = null; };
        }

        protected override void Construir()
        {
            Config c = Config.Actual;
            lista = new StackPanel { Margin = new Thickness(20, 2, 20, 22) };
            Titulo.Children.Add(Estilo.Txt("Ajustes", 14.5, Estilo.Texto, true));

            Seccion("Dock");
            Deslizador t = new Deslizador(32, 80, 4, c.TamIcono);
            t.Cambio += delegate(double v) { c.TamIcono = v; };
            t.Soltado += c.Aplicar;
            Fila("Tamaño de los iconos", null, t);
            Deslizador a = new Deslizador(1, 2, .1, c.Aumento);
            a.Cambio += delegate(double v) { c.Aumento = v; };
            a.Soltado += c.Aplicar;
            Fila("Aumento al pasar el mouse", null, a);
            Si("Ocultar automáticamente", null, c.AutoOcultarDock, delegate(bool v) { c.AutoOcultarDock = v; c.Aplicar(); });

            Si("Un dock en cada pantalla", "Aparece solo al conectar otro monitor", !c.DockSoloPrincipal, delegate(bool v) { c.DockSoloPrincipal = !v; c.Aplicar(); });
            Si("Solo las ventanas de su pantalla", "Cada dock marca como abierto lo que está en su monitor", c.DockPorPantalla, delegate(bool v) { c.DockPorPantalla = v; c.Aplicar(); });
            Si("Vistas previas de ventanas", "Al detener el mouse sobre un programa abierto", !c.SinPrevias, delegate(bool v) { c.SinPrevias = !v; c.Aplicar(); });
            int ef = !c.IconosUniformes ? 2 : c.EstiloFicha;
            Fila("Recuadro de los iconos", null, new Segmentos(new[] { "Vidrio", "Claro", "Ninguno" }, ef, delegate(int k) { c.IconosUniformes = k != 2; if (k != 2) c.EstiloFicha = k; c.Aplicar(); }));

            Seccion("Apariencia");
            string[] claves = { "auto", "claro", "oscuro" };
            Fila("Tema", null, new Segmentos(new[] { "Automático", "Claro", "Oscuro" }, Math.Max(0, Array.IndexOf(claves, c.Tema)), delegate(int k) { c.Tema = claves[k]; c.Aplicar(); }));
            WrapPanel fondos = new WrapPanel { Margin = new Thickness(12, 10, 8, 10) };
            for (int i = 0; i < Degradados.Nombres.Length; i++) fondos.Children.Add(Muestra(i));
            Border otra = new Border { Width = 66, Height = 42, CornerRadius = new CornerRadius(9), Background = Estilo.Encima, Margin = new Thickness(4), Cursor = Cursors.Hand, Child = new Viewbox { Child = Trazo.Crear(Trazo.Imagen, 20, Estilo.Texto), Width = 20, Height = 20 } };
            otra.ToolTip = Estilo.Pista("Elegir una imagen…");
            otra.MouseLeftButtonUp += delegate { Degradados.Elegir(); };
            fondos.Children.Add(otra);
            WrapPanel cols = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (Border b in Menu.Muestras(Carpetas.General, delegate(int k) { Carpetas.PonerGeneral(k); Rehacer(); })) cols.Children.Add(b);
            Fila("Color de las carpetas", null, cols);
            Seccion("Fondo de pantalla");
            tarjeta.Children.Add(fondos);

            Seccion("Barra y arranque");
            Si("Animación al iniciar", null, !c.SinPresentacion, delegate(bool v) { c.SinPresentacion = !v; c.Guardar(); });
            Si("Reloj de 24 horas", null, c.Hora24, delegate(bool v) { c.Hora24 = v; c.Aplicar(); });
            string auto = Festivos.PaisAuto();
            List<string> claves2 = new List<string> { "" };
            claves2.AddRange(new[] { "CO", "ES", "KR", "US", "MX", "AR", "PE", "EC", "CL", "VE", "PA", "BR", "FR", "IT", "DE", "GB", "PT" });
            string actual = c.Pais ?? "";
            TextBlock pt = Estilo.Txt(actual == "" ? "Automático (" + Festivos.NombrePais(auto) + ")" : Festivos.NombrePais(actual), 13, Estilo.Acento, true);
            Border pb = Estilo.Boton(pt, new Thickness(10, 5, 10, 6), 8, delegate
            {
                POINT p;
                Nativo.GetCursorPos(out p);
                Menu.Mostrar(claves2.Select(k => new Opcion { Texto = k == "" ? "Automático (" + Festivos.NombrePais(auto) + ")" : Festivos.NombrePais(k), Marcada = k == actual, Accion = delegate { c.Pais = k; c.Aplicar(); } }).ToList(), p.X, p.Y, false);
            });
            Fila("Festivos del calendario", null, pb);

            Seccion("Relojes de otras ciudades");
            StackPanel relojes = tarjeta;
            Si("Mostrar en la barra", null, c.MostrarCiudades, delegate(bool v) { c.MostrarCiudades = v; c.Aplicar(); });
            foreach (Ciudad z in c.Ciudades.ToList())
            {
                Ciudad cz = z;
                Border q = Estilo.Boton(Trazo.Crear(Trazo.Cerrar, 14, Estilo.Suave), new Thickness(6), 13, delegate { Relojes.Quitar(cz); });
                q.ToolTip = Estilo.Pista("Quitar");
                DateTime h;
                Fila(z.Nombre, Textos.En(z, out h) ? Textos.Hora(h) : "Zona horaria no disponible", q);
            }
            if (c.Ciudades.Count < Relojes.MAXIMO) Agregador();

            Seccion("Windows");
            Si("Ocultar la barra de tareas de Windows", "Emergencia: Ctrl + Alt + F12 la devuelve", c.OcultarBarraWindows, delegate(bool v) { c.OcultarBarraWindows = v; c.Aplicar(); });
            Si("La tecla Windows abre este Inicio", "Win+E, Win+D y las demás siguen igual", c.TeclaWindows, delegate(bool v) { c.TeclaWindows = v; c.Aplicar(); });
            Si("Usar Archivos como explorador", "Con Win+E y al abrir carpetas desde aquí", c.UsarArchivos, delegate(bool v) { c.UsarArchivos = v; c.Aplicar(); });
            Si("Ocultar los iconos del escritorio", "También con clic derecho en el fondo", c.OcultarIconos, delegate(bool v) { c.OcultarIconos = v; c.Aplicar(); });
            Si("Escritorio propio", "Iconos y menú con este estilo en lugar de los de Windows", !c.SinEscritorio, delegate(bool v) { c.SinEscritorio = !v; c.Aplicar(); });
            if (c.Quitados.Count > 0)
                Fila("Iconos quitados del escritorio", c.Quitados.Count + (c.Quitados.Count == 1 ? " icono. Su archivo sigue en su sitio" : " iconos. Sus archivos siguen en su sitio"), Estilo.Boton(Estilo.Txt("Devolver todos", 13, Estilo.AcentoTexto, true), new Thickness(10, 5, 10, 6), 8, delegate { Escritorio.Devolver(null); Rehacer(); }));
            Si("Alt + Tab propio", null, !c.SinAltTab, delegate(bool v) { c.SinAltTab = !v; c.Aplicar(); });
            Si("Programas en segundo plano", "La flecha de la barra muestra los iconos ocultos de Windows", !c.SinBandeja, delegate(bool v) { c.SinBandeja = !v; c.Aplicar(); });
            Si("Indicador de volumen propio", null, !c.SinIndicador, delegate(bool v) { c.SinIndicador = !v; c.Aplicar(); });
            if (c.Ocultas != null && c.Ocultas.Count > 0)
                Fila("Apps ocultas en Inicio", c.Ocultas.Count + (c.Ocultas.Count == 1 ? " oculta" : " ocultas"), Estilo.Boton(Estilo.Txt("Mostrar todas", 13, Estilo.AcentoTexto, true), new Thickness(10, 5, 10, 6), 8, delegate { c.Ocultas.Clear(); c.Aplicar(); }));
            Si("Esquina activa", "Mouse arriba a la izquierda: todas las ventanas", c.EsquinaActiva, delegate(bool v) { c.EsquinaActiva = v; c.Aplicar(); });
            Si("Iniciar con Windows", null, Config.InicioConWindows, delegate(bool v) { Config.InicioConWindows = v; });

            // Al cambiar algo la lista se rehace: se conserva por dónde iba.
            ScrollViewer sv = new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
            Movimiento.Rueda(sv);
            double y = altura;
            sv.Loaded += delegate
            {
                if (irARelojes) { irARelojes = false; sv.ScrollToVerticalOffset(relojes.TranslatePoint(new Point(0, -44), lista).Y); }
                else sv.ScrollToVerticalOffset(y);
            };
            sv.ScrollChanged += delegate { if (sv.IsLoaded) altura = sv.VerticalOffset; };
            Cuerpo.Content = sv;
        }

        double altura;
        static bool irARelojes;
        public static void AbrirRelojes()
        {
            irARelojes = true;
            if (abierta != null) abierta.Rehacer();
            Abrir();
        }

        // Caja para buscar una ciudad y agregarla.
        void Agregador()
        {
            StackPanel s = new StackPanel { Margin = new Thickness(16, 8, 14, 8) };
            TextBox t = new TextBox { FontSize = 13.5, FontFamily = Estilo.Fuente, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Estilo.Texto, CaretBrush = Estilo.Texto, SelectionBrush = Estilo.Acento, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
            TextBlock p = Estilo.Txt("Agregar ciudad…", 13.5, Estilo.Suave, false);
            p.Margin = new Thickness(11, 0, 0, 0);
            p.IsHitTestVisible = false;
            Grid g = new Grid { Height = 34 };
            g.Children.Add(p);
            g.Children.Add(t);
            s.Children.Add(new Border { Child = g, Background = Estilo.Campo, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) });
            StackPanel r = new StackPanel();
            s.Children.Add(r);
            t.TextChanged += delegate
            {
                p.Visibility = t.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
                r.Children.Clear();
                List<Ciudad> l = Relojes.Buscar(t.Text, 5);
                foreach (Ciudad x in l)
                {
                    Ciudad cx = x;
                    DateTime h;
                    DockPanel d = new DockPanel();
                    TextBlock hora = Estilo.Txt(Textos.En(x, out h) ? Textos.Hora(h) : "", 12.5, Estilo.Suave, false);
                    DockPanel.SetDock(hora, System.Windows.Controls.Dock.Right);
                    d.Children.Add(hora);
                    d.Children.Add(Estilo.Txt(x.Nombre, 13.5, Estilo.Texto, false));
                    r.Children.Add(Estilo.Boton(d, new Thickness(10, 6, 10, 7), 8, delegate { Relojes.Agregar(cx); }));
                }
                if (l.Count == 0 && t.Text.Trim().Length > 2) { TextBlock n = Estilo.Txt("No está en la lista. Prueba con una ciudad grande del mismo país.", 12, Estilo.Suave, false); n.TextWrapping = TextWrapping.Wrap; n.Margin = new Thickness(10, 7, 0, 3); r.Children.Add(n); }
                if (r.Children.Count > 0) Dispatcher.BeginInvoke(new Action(r.BringIntoView), System.Windows.Threading.DispatcherPriority.Loaded); // que no queden fuera de la vista
            };
            t.PreviewKeyDown += delegate(object o, KeyEventArgs k)
            {
                if (k.Key == Key.Escape && t.Text.Length > 0) { k.Handled = true; t.Text = ""; }
                else if (k.Key == Key.Enter) { k.Handled = true; Ciudad x = Relojes.Buscar(t.Text, 1).FirstOrDefault(); if (x != null) Relojes.Agregar(x); }
            };
            tarjeta.Children.Add(new Border { Height = 1, Background = Estilo.Borde, Margin = new Thickness(16, 0, 0, 0) });
            tarjeta.Children.Add(s);
        }

        static Border Muestra(int i)
        {
            Border b = new Border { Width = 66, Height = 42, CornerRadius = new CornerRadius(9), Background = Degradados.Pincel(i), BorderBrush = Estilo.Filo, BorderThickness = new Thickness(1), Margin = new Thickness(4), Cursor = Cursors.Hand };
            b.ToolTip = Estilo.Pista(Degradados.Nombres[i]);
            b.MouseEnter += delegate { b.BorderBrush = Estilo.Acento; };
            b.MouseLeave += delegate { b.BorderBrush = Estilo.Filo; };
            b.MouseLeftButtonUp += delegate { Degradados.Usar(i); };
            return b;
        }

        void Seccion(string s)
        {
            TextBlock t = Estilo.Txt(s.ToUpper(), 11.5, Estilo.Suave, false);
            t.Margin = new Thickness(16, 15, 0, 6);
            lista.Children.Add(t);
            tarjeta = new StackPanel();
            lista.Children.Add(new Border { Background = Estilo.Tarjeta, CornerRadius = new CornerRadius(13), Padding = new Thickness(0, 3, 0, 3), Child = tarjeta });
        }

        void Fila(string nombre, string detalle, UIElement control)
        {
            DockPanel d = new DockPanel { MinHeight = 40 };
            DockPanel.SetDock(control, System.Windows.Controls.Dock.Right);
            ((FrameworkElement)control).VerticalAlignment = VerticalAlignment.Center;
            d.Children.Add(control);
            StackPanel s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Estilo.Txt(nombre, 14, Estilo.Texto, false));
            if (detalle != null) s.Children.Add(Estilo.Txt(detalle, 12, Estilo.Suave, false));
            d.Children.Add(s);
            d.Margin = new Thickness(16, 4, 14, 4);
            if (tarjeta.Children.Count > 0) tarjeta.Children.Add(new Border { Height = 1, Background = Estilo.Borde, Margin = new Thickness(16, 0, 0, 0) });
            tarjeta.Children.Add(d);
        }

        void Si(string nombre, string detalle, bool v, Action<bool> f)
        {
            Interruptor i = new Interruptor(v);
            i.Cambio += f;
            Fila(nombre, detalle, i);
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Escape) Close(); }
    }

    // Los fondos de Tablet Deck, generados al tamaño exacto de la pantalla.
    static class Degradados
    {
        static Brush Mancha(double x, double y, double r, Color c)
        {
            return new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)) { Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = r, RadiusY = r * 1.25 };
        }

        public static readonly string[] Nombres = { "Anochecer", "Amanecer", "Aurora", "Océano", "Atardecer", "Lavanda", "Grafito" };

        // base de arriba, base de abajo, y cuatro luces: arriba izq., arriba der., abajo der., abajo izq.
        static readonly int[][] Colores =
        {
            new[] { 0x141530, 0x3B1F3F, 0x5B3FD1, 0xE2557B, 0xF39A4A, 0x1F7AE0 },
            new[] { 0xE9ECFF, 0xFFF1E3, 0x9FB7FF, 0xFFB3C7, 0xFFD3A1, 0xA7E3FF },
            new[] { 0x071A22, 0x0C2A2E, 0x18C29C, 0x3A6FF0, 0x7BE06A, 0x0E8F9E },
            new[] { 0x06142E, 0x0A2A4A, 0x1463D8, 0x22C3E6, 0x2E7BF0, 0x0B3F8F },
            new[] { 0x2A0F2E, 0x4A1A22, 0xB0307A, 0xFF7A45, 0xFFC257, 0x6A2BB8 },
            new[] { 0xECE6FF, 0xF6ECF9, 0xB9A2FF, 0xF3B6E6, 0xC6D4FF, 0x9FD0FF },
            new[] { 0x121316, 0x1C1E24, 0x3A3F4C, 0x2B3D55, 0x4A4550, 0x23303C }
        };

        static Color C(int v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); }

        public static Brush Pincel(int i)
        {
            int[] c = Colores[i];
            DrawingGroup g = new DrawingGroup();
            RectangleGeometry r = new RectangleGeometry(new Rect(0, 0, 16, 9));
            g.Children.Add(new GeometryDrawing(new LinearGradientBrush(C(c[0]), C(c[1]), 60), null, r));
            g.Children.Add(new GeometryDrawing(Mancha(.10, .95, .42, C(c[5])), null, r));
            g.Children.Add(new GeometryDrawing(Mancha(.70, 1.0, .50, C(c[4])), null, r));
            g.Children.Add(new GeometryDrawing(Mancha(.88, .22, .46, C(c[3])), null, r));
            g.Children.Add(new GeometryDrawing(Mancha(.12, .18, .56, C(c[2])), null, r));
            return new DrawingBrush(g) { Stretch = Stretch.Fill };
        }

        public static void Elegir()
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog { Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.heic|Todos|*.*", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
            if (d.ShowDialog() == true) { Nativo.PonerFondo(20, 0, d.FileName, 3); Vidrio.Revisar(); }
        }

        public static void Usar(int i)
        {
            try
            {
                int w = 1920, h = 1080;
                foreach (Monitor m in Nativo.Monitores()) if (m.Area.Ancho > w) { w = m.Area.Ancho; h = m.Area.Alto; }
                DrawingVisual v = new DrawingVisual();
                using (DrawingContext d = v.RenderOpen()) d.DrawRectangle(Pincel(i), null, new Rect(0, 0, w, h));
                System.Windows.Media.Imaging.RenderTargetBitmap b = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                b.Render(v);
                System.Windows.Media.Imaging.PngBitmapEncoder p = new System.Windows.Media.Imaging.PngBitmapEncoder();
                p.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
                string f = System.IO.Path.Combine(Config.Carpeta, "fondo-" + i + ".png");
                using (System.IO.FileStream s = System.IO.File.Create(f)) p.Save(s);
                Nativo.PonerFondo(20, 0, f, 3);
                Vidrio.Revisar();
            }
            catch (Exception e) { Registro.Escribir("Fondo de degradado", e); }
        }
    }
}
