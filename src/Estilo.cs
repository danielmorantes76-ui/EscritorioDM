// Aspecto: colores, "vidrio" hecho con el fondo de pantalla, iconos de línea y controles.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using Microsoft.Win32;

namespace EscritorioDM
{
    static class Estilo
    {
        public static readonly FontFamily Fuente = new FontFamily("Segoe UI Variable Text, Segoe UI, Inter, Noto Sans");
        public static bool Oscuro = true;
        public static readonly FontFamily Titular = new FontFamily("Segoe UI Variable Display, Segoe UI, Inter, Noto Sans");
        public static Brush Texto, Suave, Tinte, TinteMenu, Borde, Filo, Encima, Presionado, Campo, Acento, Tarjeta, Fondo, Verde, Rojo, Tenue, TinteDock, TinteVentana, TinteTitulo, Fila, Seleccion, Lateral, AcentoTexto;
        public static Color ColorAcento;
        public static event Action Cambio;

        static Brush B(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush x = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            x.Freeze();
            return x;
        }

        public static void Recalcular()
        {
            string t = Config.Actual.Tema;
            Oscuro = t == "oscuro" || (t != "claro" && WindowsOscuro());
            ColorAcento = LeerAcento();
            SolidColorBrush ac = new SolidColorBrush(ColorAcento);
            ac.Freeze();
            Acento = ac;
            AcentoTexto = Oscuro ? B(255, 92, 172, 255) : B(255, 0, 108, 228); // más legible en letras y trazos finos
            if (Oscuro)
            {
                Texto = B(255, 245, 245, 247); Suave = B(168, 235, 235, 245); Tenue = B(104, 235, 235, 245);
                Tinte = B(107, 20, 20, 30); TinteDock = B(97, 40, 40, 50); TinteMenu = B(200, 36, 36, 40);
                TinteVentana = B(184, 36, 36, 40); TinteTitulo = B(150, 48, 48, 54);
                Borde = B(23, 255, 255, 255); Filo = B(46, 255, 255, 255);
                Encima = B(31, 255, 255, 255); Presionado = B(51, 255, 255, 255); Campo = B(72, 0, 0, 0); Fila = B(9, 255, 255, 255);
                Tarjeta = B(22, 255, 255, 255); Fondo = B(255, 38, 38, 43); Verde = B(255, 48, 209, 88); Rojo = B(255, 255, 69, 58);
                Seleccion = B(217, 10, 132, 255); Lateral = B(20, 128, 128, 140);
            }
            else
            {
                Texto = B(255, 29, 29, 31); Suave = B(196, 60, 60, 67); Tenue = B(132, 60, 60, 67);
                Tinte = B(115, 255, 255, 255); TinteDock = B(82, 255, 255, 255); TinteMenu = B(214, 246, 246, 248);
                TinteVentana = B(199, 246, 246, 248); TinteTitulo = B(150, 236, 236, 240);
                Borde = B(23, 0, 0, 0); Filo = B(140, 255, 255, 255);
                Encima = B(15, 0, 0, 0); Presionado = B(28, 0, 0, 0); Campo = B(217, 255, 255, 255); Fila = B(7, 0, 0, 0);
                Tarjeta = B(160, 255, 255, 255); Fondo = B(255, 246, 246, 248); Verde = B(255, 40, 200, 64); Rojo = B(255, 255, 59, 48);
                Seleccion = B(230, 10, 132, 255); Lateral = B(20, 128, 128, 140);
            }
            if (Cambio != null) Cambio();
        }

        static bool WindowsOscuro()
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            return !(v is int) || (int)v == 0;
        }

        // Azul de iPad, el mismo de VesselPad.
        static Color LeerAcento() { return Oscuro ? Color.FromRgb(10, 132, 255) : Color.FromRgb(0, 122, 255); }

        static Brush Degradado(Color a, Color b)
        {
            LinearGradientBrush g = new LinearGradientBrush(a, b, 90);
            g.Freeze();
            return g;
        }

        public const double SOMBRA = 36; // espacio que ocupa la sombra alrededor de un panel

        // Panel de vidrio con sombra. (x,y) = posición del panel dentro de su monitor.
        public static FrameworkElement Cristal(UIElement dentro, double radio, Thickness relleno, Brush fondo)
        {
            CornerRadius r = new CornerRadius(radio);
            Grid g = new Grid { Margin = new Thickness(SOMBRA) };
            // La sombra va en una capa aparte: no se recalcula cuando cambia el contenido.
            g.Children.Add(new Border
            {
                CornerRadius = r, Background = Brushes.Black, Margin = new Thickness(1), IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 34, ShadowDepth = 9, Direction = 270, Opacity = Oscuro ? .5 : .26, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance },
                CacheMode = new BitmapCache()
            });
            g.Children.Add(new Border { CornerRadius = r, Background = fondo });
            g.Children.Add(new Border { CornerRadius = r, Background = TinteMenu, BorderBrush = Filo, BorderThickness = new Thickness(1), Padding = relleno, Child = dentro });
            return g;
        }

        public static ToolTip Pista(string s)
        {
            FrameworkElementFactory b = new FrameworkElementFactory(typeof(Border));
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            b.SetValue(Border.BackgroundProperty, new SolidColorBrush(Oscuro ? Color.FromRgb(44, 44, 46) : Color.FromRgb(250, 250, 253)));
            b.SetValue(Border.BorderBrushProperty, Borde);
            b.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            b.SetValue(Border.PaddingProperty, new Thickness(10, 6, 10, 7));
            b.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            return new ToolTip
            {
                Content = Txt(s, 12.5, Texto, false), HasDropShadow = false,
                Template = new ControlTemplate(typeof(ToolTip)) { VisualTree = b }
            };
        }

        public static TextBlock Txt(string s, double tam, Brush b, bool negrita)
        {
            return new TextBlock
            {
                Text = s, FontFamily = Fuente, FontSize = tam, Foreground = b,
                FontWeight = negrita ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
            };
        }

        // Elemento con fondo que se ilumina al pasar el mouse.
        public static Border Boton(UIElement dentro, Thickness relleno, double radio, Action clic)
        {
            Border b = new Border { Child = dentro, Padding = relleno, CornerRadius = new CornerRadius(radio), Background = Brushes.Transparent };
            bool abajo = false;
            b.MouseEnter += delegate { Movimiento.Fondo(b, Encima, 90); };
            b.MouseLeave += delegate
            {
                Movimiento.Fondo(b, Brushes.Transparent, 190); abajo = false;
                // Con espera: al abrirse un panel, Windows avisa una salida aunque el mouse siga encima.
                if (!ToolTipService.GetIsEnabled(b)) Movimiento.Luego(900, delegate { if (!b.IsMouseOver) ToolTipService.SetIsEnabled(b, true); });
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                b.Background = Presionado; abajo = true; e.Handled = true;
                // Tras el clic la pista sobra, y taparía el menú o el panel que se abre.
                ToolTip tt = b.ToolTip as ToolTip;
                if (tt != null) tt.IsOpen = false;
                ToolTipService.SetIsEnabled(b, false);
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!abajo) return;
                abajo = false;
                Movimiento.Fondo(b, Encima, 160);
                e.Handled = true;
                if (clic != null) clic();
            };
            return b;
        }

        public static void Aparecer(FrameworkElement e, double desdeY)
        {
            TranslateTransform t = new TranslateTransform(0, desdeY);
            e.RenderTransform = t;
            Duration d = new Duration(TimeSpan.FromMilliseconds(230));
            IEasingFunction s = new QuinticEase { EasingMode = EasingMode.EaseOut };
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(desdeY, 0, d) { EasingFunction = s });
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, d) { EasingFunction = s });
        }
    }

    // Iconos dibujados con líneas: se ven igual en cualquier Windows y a cualquier escala.
    static class Trazo
    {
        public const string Lupa = "M10.5,3.5 A7,7 0 1 1 10.49,3.5 M15.6,15.6 L20.5,20.5";
        public const string Wifi = "M2.5,9.5 A13.5,13.5 0 0 1 21.5,9.5 M5.8,13 A8.8,8.8 0 0 1 18.2,13 M9,16.4 A4.3,4.3 0 0 1 15,16.4 M12,19.6 L12,19.7";
        public const string Cable = "M4,4 H20 V15 H4 Z M9,20 H15 M12,15 V20";
        public const string SinRed = "M12,3 A9,9 0 1 1 11.99,3 M5.8,5.8 L18.2,18.2";
        public const string Volumen = "M3,9.5 H6.5 L11,5.5 V18.5 L6.5,14.5 H3 Z M14.5,9 A4.5,4.5 0 0 1 14.5,15 M17.3,6.2 A8.5,8.5 0 0 1 17.3,17.8";
        public const string VolumenBajo = "M3,9.5 H6.5 L11,5.5 V18.5 L6.5,14.5 H3 Z M14.5,9 A4.5,4.5 0 0 1 14.5,15";
        public const string Mudo = "M3,9.5 H6.5 L11,5.5 V18.5 L6.5,14.5 H3 Z M15,9.5 L20,14.5 M20,9.5 L15,14.5";
        public const string Bandeja = "M6,14.5 L12,8.5 L18,14.5";
        public const string Izquierda = "M14.5,6 L8.5,12 L14.5,18";
        public const string Derecha = "M9.5,6 L15.5,12 L9.5,18";
        public const string Campana = "M6,17 V11 A6,6 0 0 1 18,11 V17 L19.5,18.5 H4.5 Z M10,21 H14";
        public const string Ajustes = "M4,7 H13 M18,7 H20 M4,17 H6 M11,17 H20 M15.5,4.6 A2.4,2.4 0 1 1 15.49,4.6 M8.5,14.6 A2.4,2.4 0 1 1 8.49,14.6";
        public const string Mezcla = "M6,4 V9 M6,14 V20 M12,4 V13 M12,18 V20 M18,4 V6 M18,11 V20 M6,9 A2.5,2.5 0 1 1 5.99,9 M12,13 A2.5,2.5 0 1 1 11.99,13 M18,6 A2.5,2.5 0 1 1 17.99,6";
        public const string Apagar = "M12,3.5 V12 M7.2,6.6 A7.6,7.6 0 1 0 16.8,6.6";
        public const string Candado = "M6,11 H18 V20 H6 Z M8.5,11 V8 A3.5,3.5 0 0 1 15.5,8 V11";
        public const string Calculo = "M6,3.5 H18 V20.5 H6 Z M9,7.5 H15 M9,12 H9.1 M12,12 H12.1 M15,12 H15.1 M9,16 H9.1 M12,16 H12.1 M15,16 H15.1";
        public const string Ventanas = "M5.5,5 H9.5 A1.5,1.5 0 0 1 11,6.5 V9.5 A1.5,1.5 0 0 1 9.5,11 H5.5 A1.5,1.5 0 0 1 4,9.5 V6.5 A1.5,1.5 0 0 1 5.5,5 M15.5,5 H18.5 A1.5,1.5 0 0 1 20,6.5 V12.5 A1.5,1.5 0 0 1 18.5,14 H15.5 A1.5,1.5 0 0 1 14,12.5 V6.5 A1.5,1.5 0 0 1 15.5,5 M5.5,14 H9.5 A1.5,1.5 0 0 1 11,15.5 V17.5 A1.5,1.5 0 0 1 9.5,19 H5.5 A1.5,1.5 0 0 1 4,17.5 V15.5 A1.5,1.5 0 0 1 5.5,14 M15,18 H19";
        public const string Bluetooth = "M7,7.5 L17,16 L12,20.5 V3.5 L17,8 L7,16.5";
        public const string Luna = "M19.5,14.2 A8,8 0 1 1 9.8,4.5 A6.4,6.4 0 0 0 19.5,14.2 Z";
        public const string Recorte = "M8,4 H6 A2,2 0 0 0 4,6 V8 M16,4 H18 A2,2 0 0 1 20,6 V8 M4,16 V18 A2,2 0 0 0 6,20 H8 M20,16 V18 A2,2 0 0 1 18,20 H16 M12,9 A3,3 0 1 1 11.99,9";
        public const string Sol = "M12,8 A4,4 0 1 1 11.99,8 M12,3 V4 M12,20 V21 M3,12 H4 M20,12 H21 M5.6,5.6 L6.3,6.3 M17.7,17.7 L18.4,18.4 M5.6,18.4 L6.3,17.7 M17.7,6.3 L18.4,5.6";
        public const string Cerrar = "M7,7 L17,17 M17,7 L7,17";
        public const string Papelera = "M5,7 H19 M10,7 V5 A1,1 0 0 1 11,4 H13 A1,1 0 0 1 14,5 V7 M7,7 L7.8,18.2 A1.8,1.8 0 0 0 9.6,20 H14.4 A1.8,1.8 0 0 0 16.2,18.2 L17,7 M10.4,11 V16 M13.6,11 V16";
        public const string Lista = "M8.5,6.5 H20 M8.5,12 H20 M8.5,17.5 H20 M4.3,6.5 H4.4 M4.3,12 H4.4 M4.3,17.5 H4.4";
        public const string Rejilla = "M5,5 H10 V10 H5 Z M14,5 H19 V10 H14 Z M5,14 H10 V19 H5 Z M14,14 H19 V19 H14 Z";
        public const string Carpeta = "M3,7.5 A2,2 0 0 1 5,5.5 H9.2 L11.4,7.8 H19 A2,2 0 0 1 21,9.8 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 Z";
        public const string Casa = "M4,11 L12,4 L20,11 M6,9.5 V19 H18 V9.5 M10,19 V14 H14 V19";
        public const string Pantalla = "M3,5 H21 V16 H3 Z M9,20 H15 M12,16 V20";
        public const string Documento = "M6,3 H14 L18.5,7.5 V21 H6 Z M14,3 V7.5 H18.5 M9,12 H15.5 M9,16 H15.5";
        public const string Descarga = "M12,4 V15 M7.5,11 L12,15.5 L16.5,11 M5,19.5 H19";
        public const string Imagen = "M4,5 H20 V19 H4 Z M4,16 L9,11 L13,15 L16,12.5 L20,16 M15.5,9 A.8,.8 0 1 1 15.49,9";
        public const string Nota = "M9,17.5 V6 L19,4 V15.5 M6.5,15.2 A2.4,2.4 0 1 1 6.49,15.2 M16.5,13.2 A2.4,2.4 0 1 1 16.49,13.2";
        public const string Video = "M4,6 H15 V18 H4 Z M15,10.5 L20.5,7.5 V16.5 L15,13.5";
        public const string Disco = "M6,5 H18 L21,14 V19 H3 V14 Z M3,14 H21 M17,16.6 H17.1";
        public const string Nube = "M7.5,18.5 A4.3,4.3 0 0 1 7,9.9 A5.5,5.5 0 0 1 17.6,9.2 A4.7,4.7 0 0 1 17.5,18.5 Z";
        public const string Nueva = "M3,7.5 A2,2 0 0 1 5,5.5 H9.2 L11.4,7.8 H19 A2,2 0 0 1 21,9.8 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 Z M12,10.5 V16.5 M9,13.5 H15";
        public const string Globo = "M12,3 A9,9 0 1 1 11.99,3 M3,12 H21 M12,3 C7.5,8 7.5,16 12,21 C16.5,16 16.5,8 12,3";

        public static Path Crear(string d, double tam, Brush b)
        {
            Path p = new Path
            {
                Data = Geometry.Parse(d), Stroke = b, StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                Width = 24, Height = 24
            };
            p.LayoutTransform = new ScaleTransform(tam / 24, tam / 24);
            p.VerticalAlignment = VerticalAlignment.Center;
            return p;
        }
    }

    // El fondo de pantalla se desenfoca UNA sola vez, en pequeño. Da el aspecto de
    // vidrio sin gastar tarjeta gráfica mientras se usa el equipo.
    static class Vidrio
    {
        const int ANCHO = 200;
        static string clave;
        static byte[] baseRgb;
        static int bw, bh;
        static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
        public static event Action Cambio;

        static string RutaFondo()
        {
            StringBuilder s = new StringBuilder(600);
            Nativo.SystemParametersInfo(0x73, 600, s, 0);
            string f = s.ToString();
            if (f.Length > 0 && File.Exists(f)) return f;
            string t = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
            return f.Length > 0 && File.Exists(t) ? t : null;
        }

        public static void Revisar()
        {
            string f = RutaFondo();
            string k = f == null ? "color" : f + File.GetLastWriteTimeUtc(f).Ticks;
            if (k == clave) return;
            clave = k;
            cache.Clear();
            baseRgb = null;
            try
            {
                if (f != null)
                {
                    BitmapImage b = new BitmapImage();
                    using (FileStream s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        b.BeginInit();
                        b.CacheOption = BitmapCacheOption.OnLoad;
                        b.DecodePixelWidth = ANCHO;
                        b.StreamSource = s;
                        b.EndInit();
                    }
                    FormatConvertedBitmap c = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
                    bw = c.PixelWidth; bh = c.PixelHeight;
                    baseRgb = new byte[bw * bh * 4];
                    c.CopyPixels(baseRgb, bw * 4, 0);
                }
            }
            catch (Exception e) { Registro.Escribir("Fondo de pantalla", e); baseRgb = null; }
            if (baseRgb == null)
            {
                Color c = SystemColors.DesktopColor;
                bw = bh = 8;
                baseRgb = new byte[bw * bh * 4];
                for (int i = 0; i < baseRgb.Length; i += 4) { baseRgb[i] = c.B; baseRgb[i + 1] = c.G; baseRgb[i + 2] = c.R; }
            }
            if (Cambio != null) Cambio();
        }

        // Imagen desenfocada que cubre un monitor de las medidas dadas.
        public static BitmapSource Para(double ancho, double alto)
        {
            if (baseRgb == null) Revisar();
            string k = Math.Round(ancho / alto, 2).ToString();
            BitmapSource r;
            if (cache.TryGetValue(k, out r)) return r;
            double prop = ancho / alto;
            int cw = bw, ch = bh;
            if ((double)bw / bh > prop) cw = Math.Max(1, (int)(bh * prop)); else ch = Math.Max(1, (int)(bw / prop));
            int ox = (bw - cw) / 2, oy = (bh - ch) / 2;
            byte[] a = new byte[cw * ch * 4];
            for (int y = 0; y < ch; y++) Buffer.BlockCopy(baseRgb, ((y + oy) * bw + ox) * 4, a, y * cw * 4, cw * 4);
            int radio = Math.Max(1, cw / 24);
            for (int i = 0; i < 3; i++) { Caja(a, cw, ch, radio, true); Caja(a, cw, ch, radio, false); }
            for (int i = 0; i < a.Length; i += 4) // un poco más de color, como en Mac
            {
                double l = a[i] * .11 + a[i + 1] * .59 + a[i + 2] * .30;
                for (int j = 0; j < 3; j++) a[i + j] = (byte)Math.Max(0, Math.Min(255, l + (a[i + j] - l) * 1.6));
                a[i + 3] = 255;
            }
            r = BitmapSource.Create(cw, ch, 96, 96, PixelFormats.Bgr32, null, a, cw * 4);
            r.Freeze();
            cache[k] = r;
            return r;
        }

        static void Caja(byte[] a, int w, int h, int r, bool horizontal)
        {
            int n = horizontal ? w : h, m = horizontal ? h : w, paso = horizontal ? 4 : w * 4, otro = horizontal ? w * 4 : 4;
            byte[] tmp = new byte[n];
            for (int j = 0; j < m; j++)
                for (int c = 0; c < 3; c++)
                {
                    int o = j * otro + c, suma = 0;
                    for (int i = 0; i < n; i++) tmp[i] = a[o + i * paso];
                    for (int i = -r; i <= r; i++) suma += tmp[Math.Max(0, Math.Min(n - 1, i))];
                    for (int i = 0; i < n; i++)
                    {
                        a[o + i * paso] = (byte)(suma / (2 * r + 1));
                        suma += tmp[Math.Min(n - 1, i + r + 1)] - tmp[Math.Max(0, i - r)];
                    }
                }
        }

        // Pincel alineado con el fondo real. (x,y) = posición del elemento en su monitor.
        public static ImageBrush Pincel(double x, double y, double monW, double monH)
        {
            ImageBrush b = new ImageBrush(Para(monW, monH));
            b.Stretch = Stretch.Fill;
            b.ViewportUnits = BrushMappingMode.Absolute;
            b.Viewport = new Rect(-x, -y, monW, monH);
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.Linear);
            b.Freeze();
            return b;
        }
    }

    // Ventana sin bordes que no aparece en Alt+Tab. Trabaja en píxeles reales.
    class VentanaBase : Window
    {
        public IntPtr Handle;
        protected bool SinFoco;
        public double Escala = 1;

        public VentanaBase(bool sinFoco, bool transparente)
        {
            SinFoco = sinFoco;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = !sinFoco;
            AllowsTransparency = transparente;
            if (transparente) Background = Brushes.Transparent;
            FontFamily = Estilo.Fuente;
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            Handle = new WindowInteropHelper(this).Handle; // antes del aviso: quien lo escucha ya la necesita
            base.OnSourceInitialized(e);
            Nativo.EstiloHerramienta(Handle, SinFoco);
            HwndSource src = HwndSource.FromHwnd(Handle);
            Escala = src.CompositionTarget.TransformToDevice.M11;
            src.AddHook(Mensajes);
            if (!Pantallas.PorMonitor || lugar == null) return;
            if (!double.IsNaN(lugar[2])) Width = lugar[2];
            if (!double.IsNaN(lugar[3])) Height = lugar[3];
            Asentar();
        }

        double[] lugar; // x, y, ancho y alto dentro de su monitor, a la escala de ese monitor
        Monitor suyo;

        // Coloca la ventana en un monitor. Alto sin valor (NaN) = el que pida el contenido.
        public void Poner(Monitor m, double x, double y, double w, double h)
        {
            lugar = new[] { x, y, w, h };
            suyo = m;
            if (Handle != IntPtr.Zero && Pantallas.PorMonitor) { Asentar(); return; }
            // Antes de existir, WPF mide con la escala del sistema; luego Asentar la corrige.
            double s = EscalaSistema(), k = m.Escala / s;
            Left = m.Area.L / s + x * k; Top = m.Area.T / s + y * k;
            if (!double.IsNaN(w)) Width = w * k;
            if (!double.IsNaN(h)) Height = h * k;
        }

        protected void Olvidar() { lugar = null; }

        // Fija la posición en píxeles reales: vale para cualquier mezcla de escalas.
        protected void Asentar()
        {
            if (!Pantallas.PorMonitor || Handle == IntPtr.Zero || lugar == null) return;
            double e = suyo.Escala;
            bool todo = !double.IsNaN(lugar[2]) && !double.IsNaN(lugar[3]);
            for (int i = 0; i < 2; i++) // la primera vez puede cambiar de monitor y Windows reajusta el tamaño
                Nativo.SetWindowPos(Handle, IntPtr.Zero, suyo.Area.L + (int)Math.Round(lugar[0] * e), suyo.Area.T + (int)Math.Round(lugar[1] * e),
                    todo ? (int)Math.Round(lugar[2] * e) : 0, todo ? (int)Math.Round(lugar[3] * e) : 0, Nativo.SWP_NOZORDER | Nativo.SWP_NOACTIVATE | (todo ? 0 : Nativo.SWP_NOSIZE));
        }

        protected override void OnContentRendered(EventArgs e) { base.OnContentRendered(e); Asentar(); }

        protected virtual IntPtr Mensajes(IntPtr h, int m, IntPtr w, IntPtr l, ref bool listo) { return IntPtr.Zero; }

        static double escalaSistema; // no cambia mientras el programa está abierto
        public static double EscalaSistema() { return escalaSistema > 0 ? escalaSistema : (escalaSistema = LeerEscala()); }

        static double LeerEscala()
        {
            IntPtr dc = Nativo.GetDC(IntPtr.Zero);
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHdc(dc))
            {
                double e = g.DpiX / 96.0;
                Nativo.ReleaseDC(IntPtr.Zero, dc);
                return e <= 0 ? 1 : e;
            }
        }

        // Igual, con medidas en píxeles de la pantalla.
        public void Ubicar(Monitor m, double x, double y, double w, double h)
        {
            double e = m.Escala;
            Poner(m, (x - m.Area.L) / e, (y - m.Area.T) / e, w / e, h / e);
        }
    }

    // ---- Menú contextual propio ----
    class Opcion
    {
        public string Texto;
        public Action Accion;
        public bool Marcada;
        public static Opcion Linea { get { return new Opcion(); } }
        public Action<int> Color; // fila de colores para las carpetas
        public int Actual;
        public Deslizador Barra; // fila con un deslizador: se ve al momento, sin cerrar el menú
        public static Opcion Nivel(string texto, double v, Action<double> alMover, Action alSoltar)
        {
            Deslizador d = new Deslizador(0, 100, 5, v) { Width = 120 };
            d.Cambio += alMover;
            d.Soltado += alSoltar;
            return new Opcion { Texto = texto, Barra = d };
        }
        public static Opcion Colores(int actual, Action<int> f) { return new Opcion { Texto = "", Actual = actual, Color = f }; }
    }

    class Menu : VentanaBase
    {
        static Menu abierto;
        readonly StackPanel pila = new StackPanel();
        readonly List<Border> filas = new List<Border>();
        readonly List<Action> acciones = new List<Action>();
        int sel = -1;
        bool cerrando;

        // (x,y) en píxeles. arriba = el menú crece hacia arriba desde ese punto.
        public static void Mostrar(IEnumerable<Opcion> ops, double x, double y, bool arriba)
        {
            CerrarAbierto();
            Menu m = new Menu(ops);
            abierto = m;
            m.Abrir(x, y, arriba);
        }

        public static void CerrarAbierto() { if (abierto != null) abierto.Cerrar(); }
        public static bool HayAbierto { get { return abierto != null; } }

        Menu(IEnumerable<Opcion> ops) : base(false, true)
        {
            Topmost = true;
            bool pideLinea = false;
            foreach (Opcion o in ops)
            {
                if (o.Texto == null) { pideLinea = pila.Children.Count > 0; continue; }
                if (pideLinea) pila.Children.Add(new Border { Height = 1, Background = Estilo.Borde, Margin = new Thickness(10, 5, 10, 5) });
                pideLinea = false;
                if (o.Barra != null)
                {
                    StackPanel fb = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(25, 3, 8, 3) };
                    TextBlock tb = Estilo.Txt(o.Texto, 13, Estilo.Texto, false);
                    tb.Margin = new Thickness(0, 0, 8, 1);
                    fb.Children.Add(tb); fb.Children.Add(o.Barra);
                    pila.Children.Add(fb);
                    continue;
                }
                if (o.Color != null) { pila.Children.Add(Paleta(o)); continue; }
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                if (o.Marcada) g.Children.Add(Estilo.Txt("•", 15, Estilo.AcentoTexto, true));
                TextBlock t = Estilo.Txt(o.Texto, 13, o.Accion == null ? Estilo.Suave : Estilo.Texto, false);
                t.MaxWidth = 320;
                Grid.SetColumn(t, 1);
                g.Children.Add(t);
                Border f = new Border { Child = g, Padding = new Thickness(7, 7, 18, 8), CornerRadius = new CornerRadius(9), Background = Brushes.Transparent };
                pila.Children.Add(f);
                if (o.Accion == null) continue;
                int i = filas.Count;
                filas.Add(f);
                acciones.Add(o.Accion);
                f.MouseEnter += delegate { Elegir(i); };
                f.MouseLeave += delegate { Elegir(-1); };
                f.MouseLeftButtonUp += delegate { Ejecutar(i); };
            }
            pila.MinWidth = 180;
        }

        UIElement Paleta(Opcion o)
        {
            StackPanel p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 4, 8, 4) };
            foreach (Border b in Muestras(o.Actual, delegate(int i) { Hecho(delegate { o.Color(i); }); })) p.Children.Add(b);
            return p;
        }

        // Círculos de color, con un aro en el elegido. Los usan el menú y Ajustes.
        public static List<Border> Muestras(int actual, Action<int> f)
        {
            List<Border> l = new List<Border>();
            for (int i = 0; i < Carpetas.Colores.Length; i++)
            {
                int k = i;
                ScaleTransform z = new ScaleTransform(1, 1);
                Border b = new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1.6), BorderBrush = i == actual ? Estilo.Texto : Brushes.Transparent, Padding = new Thickness(2), Cursor = Cursors.Hand,
                    Background = Brushes.Transparent, Child = new Border { CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Carpetas.Colores[i]) }, RenderTransform = z, RenderTransformOrigin = new Point(.5, .5), ToolTip = Estilo.Pista(Carpetas.Nombres[i])
                };
                b.MouseEnter += delegate { z.BeginAnimation(ScaleTransform.ScaleXProperty, Movimiento.A(1.2, 110)); z.BeginAnimation(ScaleTransform.ScaleYProperty, Movimiento.A(1.2, 110)); };
                b.MouseLeave += delegate { z.BeginAnimation(ScaleTransform.ScaleXProperty, Movimiento.A(1, 160)); z.BeginAnimation(ScaleTransform.ScaleYProperty, Movimiento.A(1, 160)); };
                b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; f(k); };
                l.Add(b);
            }
            return l;
        }

        void Abrir(double x, double y, bool arriba)
        {
            double s = Estilo.SOMBRA;
            pila.Measure(new Size(600, 2000));
            double w = Math.Ceiling(Math.Max(pila.MinWidth, pila.DesiredSize.Width)) + 20, h = pila.DesiredSize.Height + 14;
            Monitor mon = null;
            foreach (Monitor m in Nativo.Monitores())
                if (mon == null || (x >= m.Area.L && x < m.Area.R && y >= m.Area.T && y < m.Area.B)) mon = m;
            double e = mon.Escala, mw = mon.Area.Ancho / e, mh = mon.Area.Alto / e;
            double px = Math.Max(6, Math.Min((x - mon.Area.L) / e, mw - w - 6)), py = (y - mon.Area.T) / e - (arriba ? h : 0);
            py = Math.Max(6, Math.Min(py, mh - h - 6));
            FrameworkElement c = Estilo.Cristal(pila, 15, new Thickness(6), Vidrio.Pincel(px, py, mw, mh));
            Content = c;
            Poner(mon, px - s, py - s, w + 2 * s, h + 2 * s);
            previa = Nativo.GetForegroundWindow();
            Show();
            Nativo.TraerAlFrente(Handle);
            Activate();
            Estilo.Aparecer(c, arriba ? 8 : -8);
        }

        void Elegir(int i)
        {
            if (sel >= 0 && sel != i) Movimiento.Fondo(filas[sel], Brushes.Transparent, 160);
            sel = i;
            if (sel >= 0) Movimiento.Fondo(filas[sel], Estilo.Encima, 60);
        }

        void Ejecutar(int i)
        {
            Hecho(acciones[i]);
        }

        void Hecho(Action a)
        {
            // Al elegir se cierra de una vez: si siguiera desvaneciéndose, al irse le quitaría
            // el foco a lo que se acaba de abrir (el menú de Windows, la caja de cambiar nombre…).
            cerrando = true;
            if (abierto == this) abierto = null;
            Devolver();
            Close();
            Application.Current.Dispatcher.BeginInvoke(a, System.Windows.Threading.DispatcherPriority.Background);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Cerrar();
            else if (e.Key == Key.Down && filas.Count > 0) Elegir((sel + 1) % filas.Count);
            else if (e.Key == Key.Up && filas.Count > 0) Elegir((sel + filas.Count - (sel < 0 ? 0 : 1)) % filas.Count);
            else if (e.Key == Key.Enter && sel >= 0) Ejecutar(sel);
        }

        protected override void OnDeactivated(EventArgs e) { base.OnDeactivated(e); Cerrar(); }

        void Cerrar()
        {
            if (cerrando) return;
            cerrando = true;
            if (abierto == this) abierto = null;
            Devolver();
            Movimiento.Cerrar(this, 0);
        }

        // El teclado vuelve a quien lo tenía antes de abrir el menú.
        IntPtr previa;
        void Devolver()
        {
            if (previa != IntPtr.Zero && Nativo.GetForegroundWindow() == Handle && Nativo.IsWindowVisible(previa)) Nativo.TraerAlFrente(previa);
            previa = IntPtr.Zero;
        }
    }

    // ---- Controles de la ventana de ajustes ----
    class Interruptor : Border
    {
        readonly Ellipse bola;
        readonly TranslateTransform mov = new TranslateTransform();
        bool valor;
        public event Action<bool> Cambio;

        public Interruptor(bool v)
        {
            valor = v;
            Width = 48; Height = 29;
            CornerRadius = new CornerRadius(14.5);
            Focusable = true;
            Cursor = Cursors.Hand;
            bola = new Ellipse { Width = 25, Height = 25, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2), RenderTransform = mov };
            Child = bola;
            mov.X = v ? 19 : 0;
            Background = v ? Estilo.Verde : Estilo.Presionado;
            MouseLeftButtonUp += delegate { Alternar(); };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Space || e.Key == Key.Enter) { Alternar(); e.Handled = true; } };
        }

        void Alternar()
        {
            valor = !valor;
            Movimiento.Fondo(this, valor ? Estilo.Verde : Estilo.Presionado, 180);
            mov.BeginAnimation(TranslateTransform.XProperty, Movimiento.A(valor ? 19 : 0, 180));
            bool v = valor;
            // Primero se ve el cambio, después se aplica: muchos ajustes redibujan la ventana.
            Movimiento.Luego(190, delegate { if (v == valor && Cambio != null) Cambio(v); });
        }
    }

    // Selector de opciones en una sola pieza, con la elegida en relieve.
    class Segmentos : Border
    {
        public Segmentos(string[] textos, int elegido, Action<int> alElegir)
        {
            CornerRadius = new CornerRadius(9);
            Background = Estilo.Oscuro ? Estilo.Campo : Estilo.Presionado; // en claro, para que se note la pastilla blanca
            Padding = new Thickness(2);
            StackPanel p = new StackPanel { Orientation = Orientation.Horizontal };
            Brush relieve = Estilo.Oscuro ? new SolidColorBrush(Color.FromRgb(99, 99, 102)) : Brushes.White;
            TranslateTransform corre = new TranslateTransform();
            Border pastilla = new Border { CornerRadius = new CornerRadius(7), Background = relieve, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = corre, Height = 28 };
            bool ido = false;
            p.SizeChanged += delegate { if (ido || elegido < 0 || elegido >= p.Children.Count) return; FrameworkElement q = (FrameworkElement)p.Children[elegido]; pastilla.Width = q.ActualWidth; corre.X = q.TranslatePoint(new Point(0, 0), p).X; };
            for (int i = 0; i < textos.Length; i++)
            {
                int k = i;
                TextBlock t = Estilo.Txt(textos[i], 12.5, Estilo.Texto, i == elegido);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                Border b = new Border { Child = t, Height = 28, MinWidth = 74, Padding = new Thickness(12, 0, 12, 1), CornerRadius = new CornerRadius(7), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                b.MouseLeftButtonUp += delegate
                {
                    if (k == elegido || ido) return;
                    ido = true;
                    corre.BeginAnimation(TranslateTransform.XProperty, Movimiento.A(b.TranslatePoint(new Point(0, 0), p).X, 170));
                    pastilla.BeginAnimation(WidthProperty, Movimiento.A(b.ActualWidth, 170));
                    Movimiento.Luego(150, delegate { alElegir(k); });
                };
                p.Children.Add(b);
            }
            Grid capas = new Grid();
            capas.Children.Add(pastilla);
            capas.Children.Add(p);
            Child = capas;
        }
    }

    class Deslizador : FrameworkElement
    {
        readonly double min, max, paso;
        double valor;
        public event Action<double> Cambio;
        public event Action Soltado;

        public Deslizador(double min, double max, double paso, double v)
        {
            this.min = min; this.max = max; this.paso = paso; valor = v;
            Height = 24; Width = 170;
            Focusable = true;
            FocusVisualStyle = null;
            Cursor = Cursors.Hand;
        }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth - 16, x = 8 + w * (valor - min) / (max - min), y = ActualHeight / 2;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            d.DrawRoundedRectangle(Estilo.Presionado, null, new Rect(8, y - 2, w, 4), 2, 2);
            d.DrawRoundedRectangle(Estilo.Acento, null, new Rect(8, y - 2, Math.Max(0, x - 8), 4), 2, 2);
            d.DrawEllipse(Brushes.White, new Pen(Estilo.Borde, .5), new Point(x, y), 9, 9);
        }

        void Poner(double v)
        {
            v = Math.Max(min, Math.Min(max, min + Math.Round((v - min) / paso) * paso));
            if (Math.Abs(v - valor) < 1e-9) return;
            valor = v;
            InvalidateVisual();
            if (Cambio != null) Cambio(v);
        }

        void Desde(MouseEventArgs e) { Poner(min + (e.GetPosition(this).X - 8) / (ActualWidth - 16) * (max - min)); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Focus(); Desde(e); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Desde(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsMouseCaptured) return; ReleaseMouseCapture(); if (Soltado != null) Soltado(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int s = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
            if (s == 0) return;
            Poner(valor + s * paso);
            if (Soltado != null) Soltado();
            e.Handled = true;
        }
    }

    // Pregunta con dos botones, en el estilo del escritorio.
    class Dialogo : VentanaBase
    {
        bool si;

        int elegida = -1;

        public static bool Preguntar(string titulo, string texto, string aceptar, string cancelar)
        {
            Dialogo d = new Dialogo(titulo, texto, aceptar, cancelar);
            d.ShowDialog();
            return d.si;
        }

        // Varias salidas, una debajo de otra. Devuelve su número, o -1 si se cerró.
        public static int Elegir(string titulo, string texto, params string[] opciones)
        {
            Dialogo d = new Dialogo(titulo, texto, null, null);
            StackPanel p = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            for (int i = 0; i < opciones.Length; i++)
            {
                int k = i;
                TextBlock t = Estilo.Txt(opciones[i], 14, i == 0 ? Brushes.White : Estilo.Texto, true);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                p.Children.Add(new Border { Background = i == 0 ? Estilo.Acento : Estilo.Campo, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 8), Child = Estilo.Boton(t, new Thickness(10, 9, 10, 10), 12, delegate { d.elegida = k; d.Close(); }) });
            }
            d.pila.Children.Add(p);
            d.ShowDialog();
            return d.elegida;
        }

        readonly StackPanel pila = new StackPanel { Width = 360 };

        Dialogo(string titulo, string texto, string aceptar, string cancelar) : base(false, true)
        {
            Topmost = true;
            Title = titulo;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            StackPanel p = pila;
            TextBlock t = Estilo.Txt(titulo, 19, Estilo.Texto, true);
            t.FontFamily = Estilo.Titular;
            t.TextWrapping = TextWrapping.Wrap;
            p.Children.Add(t);
            foreach (string l in texto.Split('\n'))
            {
                TextBlock b = Estilo.Txt(l, 13.5, Estilo.Suave, false);
                b.TextWrapping = TextWrapping.Wrap;
                b.Margin = new Thickness(0, 8, 0, 0);
                p.Children.Add(b);
            }
            System.Windows.Controls.Primitives.UniformGrid g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-5, 22, -5, 0) };
            if (cancelar != null) g.Children.Add(Boton(cancelar, false));
            if (aceptar != null) { g.Children.Add(Boton(aceptar, true)); p.Children.Add(g); }
            Border f = new Border { Background = Estilo.Fondo };
            Content = Estilo.Cristal(p, 24, new Thickness(26, 24, 26, 22), f.Background);
            Loaded += delegate { Nativo.TraerAlFrente(Handle); Activate(); Focus(); Estilo.Aparecer((FrameworkElement)Content, 14); };
        }

        Border Boton(string s, bool acepta)
        {
            TextBlock t = Estilo.Txt(s, 14, acepta ? Brushes.White : Estilo.Texto, true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            Border b = Estilo.Boton(t, new Thickness(10, 9, 10, 10), 12, delegate { si = acepta; Close(); });
            return new Border { Child = b, CornerRadius = new CornerRadius(12), Background = acepta ? Estilo.Acento : Estilo.Campo, Margin = new Thickness(5, 0, 5, 0) };
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { si = true; elegida = 0; Close(); }
            else if (e.Key == Key.Escape) Close();
        }
    }

    // Convierte cualquier icono en una ficha de esquinas suaves, teñida con su color.
    // Se compone una sola vez y queda en memoria.
    static class Ficha
    {
        public static readonly Geometry Forma = Crear();

        static Geometry Crear() // superelipse de lado 1
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
                for (int i = 0; i < 96; i++)
                {
                    double a = i * Math.PI * 2 / 96, x = Math.Cos(a), y = Math.Sin(a);
                    Point p = new Point(.5 + .5 * Math.Sign(x) * Math.Pow(Math.Abs(x), .42), .5 + .5 * Math.Sign(y) * Math.Pow(Math.Abs(y), .42));
                    if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
                }
            g.Freeze();
            return g;
        }

        static Color Mezcla(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        // Placa con degradado, brillo arriba y sombra suave debajo.
        static void Placa(DrawingContext d, Rect r, Color arriba, Color abajo)
        {
            for (int i = 4; i >= 1; i--)
            {
                d.PushTransform(new MatrixTransform(r.Width + i * r.Width * .012, 0, 0, r.Height + i * r.Height * .012, r.X - i * r.Width * .006, r.Y + r.Height * .018 + i * r.Height * .005));
                d.DrawGeometry(new SolidColorBrush(Color.FromArgb(22, 0, 0, 0)), null, Forma);
                d.Pop();
            }
            d.PushTransform(new MatrixTransform(r.Width, 0, 0, r.Height, r.X, r.Y));
            d.DrawGeometry(new LinearGradientBrush(arriba, abajo, 80), null, Forma);
            LinearGradientBrush brillo = new LinearGradientBrush();
            brillo.StartPoint = new Point(0, 0); brillo.EndPoint = new Point(0, 1);
            brillo.GradientStops.Add(new GradientStop(Color.FromArgb(56, 255, 255, 255), 0));
            brillo.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), .46));
            d.DrawGeometry(brillo, null, Forma);
            d.PushClip(Forma);
            d.DrawGeometry(null, new Pen(new LinearGradientBrush(Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90), .035), Forma);
            d.Pop();
            d.Pop();
        }

        // Placa de vidrio: deja ver el fondo, con el borde iluminado arriba.
        static void Cristal(DrawingContext d, Rect r, double fuerza)
        {
            Func<double, byte> A = v => (byte)Math.Min(255, v * fuerza);
            d.PushTransform(new MatrixTransform(r.Width, 0, 0, r.Height, r.X, r.Y));
            d.DrawGeometry(new LinearGradientBrush(Color.FromArgb(A(78), 255, 255, 255), Color.FromArgb(A(30), 255, 255, 255), 70), null, Forma);
            RadialGradientBrush luz = new RadialGradientBrush(Color.FromArgb(A(70), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)) { Center = new Point(.25, 0), GradientOrigin = new Point(.25, 0), RadiusX = .9, RadiusY = .6 };
            d.DrawGeometry(luz, null, Forma);
            LinearGradientBrush filo = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            filo.GradientStops.Add(new GradientStop(Color.FromArgb(190, 255, 255, 255), 0));
            filo.GradientStops.Add(new GradientStop(Color.FromArgb(36, 255, 255, 255), .45));
            filo.GradientStops.Add(new GradientStop(Color.FromArgb(120, 255, 255, 255), 1));
            d.PushClip(Forma);
            d.DrawGeometry(null, new Pen(filo, .04), Forma);
            d.Pop();
            d.Pop();
        }

        // ¿Es un icono pequeño al que Windows le puso un marco alrededor?
        public static bool Enmarcado(BitmapSource b)
        {
            int w = b.PixelWidth, h = b.PixelHeight;
            byte[] p = new byte[w * h * 4];
            new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0).CopyPixels(p, w * 4, 0);
            Func<int, int, int> al = (x, y) => p[(y * w + x) * 4 + 3];
            int x0 = -1;
            for (int x = 0; x < w / 4 && x0 < 0; x++) if (al(x, h / 2) > 20) x0 = x;
            if (x0 < 0) return false;
            int borde = 0, dentro = 0, n = 0, m = x0 + Math.Max(3, w / 16);
            for (int i = x0 + 2; i < w - x0 - 2 && i < h; i++)
            {
                n++;
                if (al(i, x0) > 20 && al(x0, i) > 20) borde++;
                if (i >= m && i < w - m && al(i, m) < 20) dentro++;
            }
            return n > 0 && borde > n * .92 && dentro > n * .5;
        }

        static Rect Marco(int px) { return new Rect(px * .045, px * .025, px * .91, px * .91); }

        static ImageSource Pintar(int px, Action<DrawingContext> f)
        {
            DrawingVisual v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (DrawingContext d = v.RenderOpen()) f(d);
            RenderTargetBitmap r = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
            r.Render(v);
            r.Freeze();
            return r;
        }

        // Página con la extensión, cuando Windows no tiene icono para ese tipo.
        public static ImageSource Documento(string ext, int px)
        {
            return Pintar(px, delegate(DrawingContext d)
            {
                d.PushTransform(new MatrixTransform(px / 64.0, 0, 0, px / 64.0, 0, 0));
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(44, 0, 0, 0)), null, new Rect(11.5, 5, 41, 55.5), 4, 4);
                d.DrawGeometry(new LinearGradientBrush(Colors.White, Color.FromRgb(232, 234, 240), 90), null, Geometry.Parse("M15,3 H39 L52,16 V55 A4,4 0 0 1 48,59 H16 A4,4 0 0 1 12,55 V7 A4,4 0 0 1 15,3 Z"));
                d.DrawGeometry(new SolidColorBrush(Color.FromRgb(200, 205, 216)), null, Geometry.Parse("M39,3 L52,16 H42 A3,3 0 0 1 39,13 Z"));
                string s = ext.TrimStart('.').ToUpperInvariant();
                if (s.Length > 5) s = s.Substring(0, 5);
                if (s.Length > 0)
                {
#pragma warning disable 618
                    FormattedText t = new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Estilo.Fuente, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), s.Length > 3 ? 10 : 12, new SolidColorBrush(Color.FromRgb(120, 128, 146)));
#pragma warning restore 618
                    d.DrawText(t, new Point(32 - t.Width / 2, 42 - t.Height / 2));
                }
                d.Pop();
            });
        }

        // Carpeta azul del explorador.
        public static ImageSource Carpeta(int px, int color)
        {
            Color m = Carpetas.Colores[color], cl = Colors.White, os = Colors.Black;
            return Pintar(px, delegate(DrawingContext d)
            {
                d.PushTransform(new MatrixTransform(px / 64.0, 0, 0, px / 64.0, 0, 0));
                Brush atras = new LinearGradientBrush(Color.FromRgb(74, 163, 236), Color.FromRgb(48, 132, 214), 90), frente = new LinearGradientBrush(Color.FromRgb(133, 206, 252), Color.FromRgb(84, 170, 240), 90);
                if (color > 0) { atras = new LinearGradientBrush(Mezcla(m, os, .10), Mezcla(m, os, .24), 90); frente = new LinearGradientBrush(Mezcla(m, cl, .42), Mezcla(m, cl, .04), 90); }
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), null, new Rect(4.5, 14, 55, 42.5), 6, 6);
                d.DrawGeometry(atras, null, Geometry.Parse("M4,15 A5,5 0 0 1 9,10 H22 C25,10 26,15 30,15 H55 A5,5 0 0 1 60,20 V48 H4 Z"));
                d.DrawRoundedRectangle(frente, null, new Rect(4, 20, 56, 35), 5.5, 5.5);
                d.DrawRoundedRectangle(null, new Pen(new LinearGradientBrush(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90), 1), new Rect(4.5, 20.5, 55, 34), 5, 5);
                d.Pop();
            });
        }

        static Brush Lado(params object[] p) // degradado horizontal: posición, color, posición, color…
        {
            LinearGradientBrush b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            for (int i = 0; i < p.Length; i += 2) b.GradientStops.Add(new GradientStop((Color)p[i + 1], Convert.ToDouble(p[i])));
            return b;
        }

        // Hoja arrugada: puntas vivas, bordes curvos y dos dobleces, uno a la luz y otro en sombra.
        static void Hoja(DrawingContext d, double x, double y, double t, double giro, double ancho, double tono)
        {
            Func<double, Color> g = n => { double v = Math.Max(0, Math.Min(255, n - tono)); return Color.FromRgb((byte)v, (byte)Math.Min(255, v + 1), (byte)Math.Min(255, v + 4)); };
            d.PushTransform(new TranslateTransform(x, y));
            d.PushTransform(new RotateTransform(giro));
            d.PushTransform(new ScaleTransform(t * ancho, t));
            d.DrawGeometry(new SolidColorBrush(Color.FromArgb(34, 60, 70, 92)), null, Geometry.Parse("M-.98,.62 Q-.5,.2 -.66,-.5 Q-.05,-.25 .38,-.9 Q.48,-.2 1.06,.06 Q.56,.36 .66,1.02 Q.02,.66 -.98,.62 Z"));
            d.DrawGeometry(new LinearGradientBrush(g(255), g(226), 65), null, Geometry.Parse("M-1,.5 Q-.55,.1 -.7,-.6 Q-.1,-.35 .35,-1 Q.45,-.3 1,-.05 Q.5,.25 .6,.9 Q0,.55 -1,.5 Z"));
            d.DrawGeometry(new LinearGradientBrush(g(236), g(196), 80), null, Geometry.Parse("M.35,-1 Q.45,-.3 1,-.05 Q.5,.25 .6,.9 Q.38,.3 .05,.04 Q.28,-.4 .35,-1 Z"));
            d.DrawGeometry(new LinearGradientBrush(g(222), g(244), 40), null, Geometry.Parse("M-1,.5 Q-.4,.28 .05,.04 Q.38,.3 .6,.9 Q0,.55 -1,.5 Z"));
            d.DrawGeometry(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), null, Geometry.Parse("M-.7,-.6 Q-.1,-.35 .35,-1 Q.26,-.46 .05,.04 Q-.14,-.34 -.7,-.6 Z"));
            d.Pop(); d.Pop(); d.Pop();
        }

        // Montón de hojas, de atrás hacia delante: x, y, tamaño, giro, ancho, tono.
        static readonly double[][] Monton =
        {
            new[] { 20.5, 11.4, 7.2, -38, 1.1, 46 }, new[] { 43.5, 11, 7.4, 34, 1.1, 50 }, new[] { 32, 9.8, 7.8, 160, 1.15, 40 }, new[] { 26, 9.2, 7.2, 8, 1, 20 }, new[] { 38.5, 9.4, 7, -22, 1.05, 24 },
            new[] { 17.6, 13.4, 6.4, 70, 1.05, 30 }, new[] { 46.6, 13, 6.6, -75, 1.05, 28 }, new[] { 25, 13, 7.2, 205, 1.1, 10 }, new[] { 39.6, 13.2, 7.4, 148, 1.1, 8 }, new[] { 32.4, 12.6, 7.6, -8, 1.15, 0 }
        };

        // Cesto liso de plástico blanco, con luz suave. Con algo dentro asoman bolas de papel.
        static void Cesto(DrawingContext d, int px, bool lleno)
        {
            Func<int, Color> g = n => Color.FromRgb((byte)n, (byte)Math.Min(255, n + 1), (byte)Math.Min(255, n + 4));
            d.PushTransform(new ScaleTransform(px / 64.0, px / 64.0));
            d.PushTransform(new ScaleTransform(.97, .97, 32, 62));
            Geometry cuerpo = Geometry.Parse("M10.2,11.6 C12,17.2 52,17.2 53.8,11.6 L49.3,51 C48.8,55.8 46.6,58.2 42.4,59.1 C36,60.4 28,60.4 21.6,59.1 C17.4,58.2 15.2,55.8 14.7,51 Z");
            Geometry boca = new EllipseGeometry(new Point(32, 11.4), 21.8, 5);
            for (int i = 5; i >= 1; i--) d.DrawEllipse(new SolidColorBrush(Color.FromArgb(17, 0, 0, 0)), null, new Point(32, 58.8), 14 + i * 1.7, 1.2 + i * .75);
            // Interior
            d.DrawGeometry(Lado(0, g(196), .22, g(226), .55, g(242), .85, g(228), 1, g(200)), null, boca);
            d.DrawGeometry(new LinearGradientBrush(Color.FromArgb(70, 120, 128, 142), Color.FromArgb(0, 120, 128, 142), 90), null, boca);
            d.DrawGeometry(null, new Pen(new SolidColorBrush(g(250)), .9), boca);
            if (lleno)
            {
                // Nada sale por los lados del cesto
                d.PushClip(Geometry.Parse("M11.6,-4 H52.4 V14 H11.6 Z"));
                foreach (double[] h in Monton) Hoja(d, h[0], h[1], h[2], h[3], h[4], h[5]);
                d.Pop();
            }
            // Pared: luz a la izquierda, sombra tenue al centro y reflejo a la derecha
            d.DrawGeometry(Lado(0, g(196), .05, g(222), .17, g(250), .36, g(240), .58, g(224), .78, g(236), .91, g(247), .97, g(222), 1, g(194)), null, cuerpo);
            d.PushClip(cuerpo);
            // Sombra bajo el borde y claridad en la base, como si la luz atravesara el plástico
            LinearGradientBrush alto = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            alto.GradientStops.Add(new GradientStop(Color.FromArgb(34, 96, 104, 122), 0));
            alto.GradientStops.Add(new GradientStop(Color.FromArgb(0, 96, 104, 122), .16));
            alto.GradientStops.Add(new GradientStop(Color.FromArgb(20, 96, 104, 122), .66));
            alto.GradientStops.Add(new GradientStop(Color.FromArgb(200, 255, 255, 255), .87));
            alto.GradientStops.Add(new GradientStop(Color.FromArgb(60, 226, 230, 238), 1));
            d.DrawRectangle(alto, null, new Rect(8, 12, 48, 48));
            if (lleno) // el papel se insinúa a través de la pared
            {
                d.PushOpacity(.30);
                foreach (double[] h in new[] { new[] { 22.0, 25, 9, 15, 1, 40 }, new[] { 41.0, 24, 9.5, -30, 1, 46 }, new[] { 31.5, 31, 9, 190, 1, 40 }, new[] { 22.5, 40, 8, 120, 1, 44 }, new[] { 40.5, 39, 8.5, 60, 1, 40 }, new[] { 20.5, 52, 7.6, -20, 1.1, 58 }, new[] { 43.5, 51.5, 7.8, 25, 1.1, 60 }, new[] { 32, 45.5, 8, 75, 1, 48 }, new[] { 26.5, 54, 7.4, 165, 1.15, 52 }, new[] { 37.5, 54.5, 7.4, -150, 1.15, 54 }, new[] { 32, 55.5, 6.6, 10, 1.2, 44 } }) Hoja(d, h[0], h[1], h[2], h[3], h[4], h[5]);
                d.Pop();
            }
            d.Pop();
            d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(60, 120, 128, 146)), .5), cuerpo);
            // Borde delantero, fino y brillante
            d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(70, 120, 128, 146)), .6), Geometry.Parse("M10.3,12.6 C12.2,18.2 51.8,18.2 53.7,12.6"));
            d.DrawGeometry(null, new Pen(Brushes.White, 1.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Geometry.Parse("M10.2,11.6 C12,17.2 52,17.2 53.8,11.6"));
            d.Pop();
            d.Pop();
        }

        // Iconos propios del escritorio ("dm:archivos", "dm:inicio"…).
        public static ImageSource Propia(string id, int px)
        {
            return Pintar(px, delegate(DrawingContext d)
            {
                Rect r = Marco(px);
                double s = r.Width;
                int tono = 0;
                if (id.StartsWith("dm:carpeta") && id.Length > 10) { tono = int.Parse(id.Substring(10)); id = "dm:carpeta"; }
                bool llena = id == "dm:papelera-llena";
                if (llena) id = "dm:papelera";
                Color a, b;
                string glifo = null;
                Brush tinta = Brushes.White;
                bool relleno = false, vidrio = Config.Actual.EstiloFicha == 0 && (id == "dm:carpeta" || id == "dm:papelera" || id == "dm:grupo");
                switch (id)
                {
                    case "dm:inicio": a = Color.FromRgb(139, 123, 255); b = Color.FromRgb(79, 70, 229); break;
                    case "dm:archivos": a = Color.FromRgb(125, 211, 252); b = Color.FromRgb(43, 127, 232); glifo = Trazo.Carpeta; relleno = true; break;
                    case "dm:grupo": a = Color.FromRgb(236, 238, 244); b = Color.FromRgb(206, 210, 222); glifo = "M0,0"; break;
                    case "dm:carpeta": a = Colors.White; b = Color.FromRgb(214, 232, 248); glifo = Trazo.Carpeta; relleno = true; tinta = new SolidColorBrush(Color.FromRgb(58, 146, 232)); break;
                    case "dm:calendario": a = b = Colors.White; break;
                    case "dm:ajustes": a = Color.FromRgb(163, 170, 184); b = Color.FromRgb(75, 83, 99); glifo = Trazo.Ajustes; break;
                    default: a = Colors.White; b = Color.FromRgb(222, 225, 232); glifo = Trazo.Papelera; tinta = new SolidColorBrush(Color.FromRgb(98, 104, 118)); break;
                }
                if (vidrio && id == "dm:carpeta" && Estilo.Oscuro) tinta = new SolidColorBrush(Color.FromRgb(160, 214, 255));
                if (tono > 0) tinta = new SolidColorBrush(vidrio && Estilo.Oscuro ? Mezcla(Carpetas.Colores[tono], Colors.White, .35) : Carpetas.Colores[tono]);
                if (vidrio && id == "dm:papelera") tinta = Estilo.Oscuro ? Brushes.White : new SolidColorBrush(Color.FromRgb(70, 74, 86));
                if (id == "dm:papelera") { Cesto(d, px, llena); return; }
                if (id == "dm:calendario")
                {
                    Placa(d, r, Colors.White, Color.FromRgb(236, 236, 240));
#pragma warning disable 618
                    Func<string, double, Color, FontWeight, FormattedText> tx = (q, z, col, peso) => new FormattedText(q, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Estilo.Titular, FontStyles.Normal, peso, FontStretches.Normal), z, new SolidColorBrush(col));
#pragma warning restore 618
                    FormattedText m = tx(DateTime.Today.ToString("ddd", new System.Globalization.CultureInfo("es-CO")).TrimEnd('.').ToUpper(), s * .19, Color.FromRgb(255, 59, 48), FontWeights.Bold), n = tx(DateTime.Today.Day.ToString(), s * .56, Color.FromRgb(29, 29, 31), FontWeights.Light);
                    d.DrawText(m, new Point(r.X + (s - m.Width) / 2, r.Y + s * .10));
                    d.DrawText(n, new Point(r.X + (s - n.Width) / 2, r.Y + s * .60 - n.Height / 2));
                    return;
                }
                if (vidrio) Cristal(d, r, 1); else Placa(d, r, a, b);
                if (glifo == null)
                    for (int i = 0; i < 9; i++)
                        d.DrawEllipse(Brushes.White, null, new Point(r.X + s / 2 + (i % 3 - 1) * s * .19, r.Y + s / 2 + (i / 3 - 1) * s * .19), s * .06, s * .06);
                else
                {
                    double k = s * .64 / 24;
                    d.PushTransform(new MatrixTransform(k, 0, 0, k, r.X + s * .18, r.Y + s * .18));
                    d.DrawGeometry(relleno ? tinta : null, new Pen(tinta, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(glifo));
                    d.Pop();
                }
            });
        }

        // Reduce por promedio de área, con los colores pesados por su transparencia:
        // bordes suaves y sin halos. Si hay que agrandar, devuelve el recorte tal cual.
        static BitmapSource Reducir(byte[] p, int w, int x0, int y0, int rw, int rh, int tw, int th)
        {
            tw = Math.Max(1, tw); th = Math.Max(1, th);
            if (tw > rw || th > rh) { tw = rw; th = rh; }
            byte[] o = new byte[tw * th * 4];
            double kx = rw / (double)tw, ky = rh / (double)th;
            for (int y = 0; y < th; y++)
            {
                double ya = y * ky, yb = ya + ky;
                for (int x = 0; x < tw; x++)
                {
                    double xa = x * kx, xb = xa + kx, sb = 0, sg = 0, sr = 0, sa = 0, area = 0;
                    for (int j = (int)ya; j < yb - 1e-9 && j < rh; j++)
                    {
                        double fy = Math.Min(j + 1, yb) - Math.Max(j, ya);
                        for (int i = (int)xa; i < xb - 1e-9 && i < rw; i++)
                        {
                            double f = fy * (Math.Min(i + 1, xb) - Math.Max(i, xa));
                            int q = ((y0 + j) * w + x0 + i) * 4;
                            double a = p[q + 3] * f;
                            sb += p[q] * a; sg += p[q + 1] * a; sr += p[q + 2] * a; sa += a; area += f;
                        }
                    }
                    int d = (y * tw + x) * 4;
                    if (area <= 0) continue;
                    o[d] = (byte)(sb / area / 255 + .5); o[d + 1] = (byte)(sg / area / 255 + .5); o[d + 2] = (byte)(sr / area / 255 + .5); o[d + 3] = (byte)(sa / area + .5);
                }
            }
            BitmapSource r = BitmapSource.Create(tw, th, 96, 96, PixelFormats.Pbgra32, null, o, tw * 4);
            r.Freeze();
            return r;
        }

        public static ImageSource Componer(BitmapSource ic, int px)
        {
            int w = ic.PixelWidth, h = ic.PixelHeight;
            byte[] p = new byte[w * h * 4];
            new FormatConvertedBitmap(ic, PixelFormats.Bgra32, null, 0).CopyPixels(p, w * 4, 0);
            double sr = 0, sg = 0, sb = 0, peso = 0, luz = 0, n = 0;
            for (int i = 0; i < p.Length; i += 4)
            {
                if (p[i + 3] < 100) continue;
                int mx = Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])), mn = Math.Min(p[i], Math.Min(p[i + 1], p[i + 2]));
                double k = (mx - mn) / 255.0 + .01;
                sb += p[i] * k; sg += p[i + 1] * k; sr += p[i + 2] * k; peso += k;
                luz += p[i] * .11 + p[i + 1] * .59 + p[i + 2] * .3; n++;
            }
            Color c = peso > 0 ? Color.FromRgb((byte)(sr / peso), (byte)(sg / peso), (byte)(sb / peso)) : Colors.Gray;
            luz = n > 0 ? luz / n : 128;
            int m = Math.Max(1, w / 12);
            // Se recorta el margen transparente: cada programa trae uno distinto.
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            double opacos = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    byte al = p[(y * w + x) * 4 + 3];
                    if (al < 24) continue;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                    opacos += al / 255.0;
                }
            if (x1 < 0) { x0 = y0 = 0; x1 = w - 1; y1 = h - 1; }
            int rw = x1 - x0 + 1, rh = y1 - y0 + 1;
            // Un cuadrado redondeado casi macizo ya es una ficha: no se mete dentro de otra.
            bool yaFicha = opacos / (rw * (double)rh) > .9 && Math.Abs(rw - rh) <= Math.Max(rw, rh) * .08 && rw > w * .5;
            Func<int, int, bool> lleno = (x, y) => p[(y * w + x) * 4 + 3] > 220;
            bool completo = lleno(m, m) && lleno(w - 1 - m, m) && lleno(m, h - 1 - m) && lleno(w - 1 - m, h - 1 - m);
            return Pintar(px, delegate(DrawingContext d)
            {
                Rect r = Marco(px);
                if (yaFicha)
                {
                    // Color del borde, para rellenar las esquinas que nuestra forma deja ver.
                    int q = ((y0 + rh / 2) * w + x0 + Math.Max(1, rw / 16)) * 4;
                    Color f = Color.FromRgb(p[q + 2], p[q + 1], p[q]);
                    Placa(d, r, f, f);
                    d.PushTransform(new MatrixTransform(r.Width, 0, 0, r.Height, r.X, r.Y));
                    d.PushClip(Forma);
                    int lado = (int)Math.Ceiling(r.Width * 1.04);
                    d.DrawImage(Reducir(p, w, x0, y0, rw, rh, lado, lado), new Rect(-.02, -.02, 1.04, 1.04));
                    d.Pop();
                    d.Pop();
                    return;
                }
                if (completo) // ya trae su propio fondo: solo se recorta a la forma
                {
                    Placa(d, r, c, c);
                    d.PushTransform(new MatrixTransform(r.Width, 0, 0, r.Height, r.X, r.Y));
                    d.PushClip(Forma);
                    int lado = (int)Math.Ceiling(r.Width);
                    d.DrawImage(Reducir(p, w, 0, 0, w, h, lado, lado), new Rect(0, 0, 1, 1));
                    d.Pop();
                    d.Pop();
                    return;
                }
                // Icono claro sobre placa de color; el resto, sobre placa blanca.
                if (Config.Actual.EstiloFicha == 0) Cristal(d, r, luz < 70 && Estilo.Oscuro ? 2.4 : Estilo.Oscuro ? 1 : 1.9);
                else if (luz > 205) Placa(d, r, Color.FromRgb(120, 128, 146), Color.FromRgb(62, 68, 84));
                else Placa(d, r, Colors.White, Mezcla(Color.FromRgb(226, 229, 237), c, .10));
                // Mismo peso visual para todos: los alargados no quedan diminutos ni los redondos enormes.
                double t = r.Width * .72, k = t / Math.Max(rw, rh), iw = Math.Round(rw * k), ih = Math.Round(rh * k);
                d.DrawImage(Reducir(p, w, x0, y0, rw, rh, (int)iw, (int)ih), new Rect(Math.Round(r.X + (r.Width - iw) / 2), Math.Round(r.Y + (r.Height - ih) / 2), iw, ih));
            });
        }
    }
}
