// Transiciones compartidas: todo entra, sale y se desplaza con la misma suavidad.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace EscritorioDM
{
    static class Movimiento
    {
        static readonly IEasingFunction Salida = Quieta(new CubicEase { EasingMode = EasingMode.EaseOut }), Larga = Quieta(new QuinticEase { EasingMode = EasingMode.EaseOut });
        static IEasingFunction Quieta(EasingFunctionBase e) { e.Freeze(); return e; }

        public static DoubleAnimation A(double v, int ms) { return new DoubleAnimation(v, new Duration(TimeSpan.FromMilliseconds(ms))) { EasingFunction = Salida }; }

        // Cambia el color de fondo sin saltos.
        public static void Fondo(Border b, Brush hacia, int ms)
        {
            SolidColorBrush h = hacia as SolidColorBrush, hoy = b.Background as SolidColorBrush;
            if (h == null || (hoy == null && b.Background != null)) { b.Background = hacia; return; }
            Color a = hoy == null ? Colors.Transparent : hoy.Color, z = h.Color;
            if (a.A == 0) a = Color.FromArgb(0, z.R, z.G, z.B);
            if (z.A == 0) z = Color.FromArgb(0, a.R, a.G, a.B);
            SolidColorBrush n = new SolidColorBrush(a);
            b.Background = n; // siempre uno nuevo: así se corta cualquier animación anterior
            if (a == z) return;
            n.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(z, new Duration(TimeSpan.FromMilliseconds(ms))) { EasingFunction = Salida });
        }

        // Contenido nuevo: llega deslizándose un poco mientras aparece.
        public static void Entrar(FrameworkElement e, double x, double y, int ms)
        {
            TranslateTransform t = new TranslateTransform(x, y);
            e.RenderTransform = t;
            if (x != 0) t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, 0, new Duration(TimeSpan.FromMilliseconds(ms))) { EasingFunction = Larga });
            if (y != 0) t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, 0, new Duration(TimeSpan.FromMilliseconds(ms))) { EasingFunction = Larga });
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(ms * 2 / 3))));
        }

        // Los paneles flotantes se desvanecen antes de cerrarse.
        public static void Cerrar(Window w, double y)
        {
            FrameworkElement c = w.Content as FrameworkElement;
            if (c == null || !w.AllowsTransparency || !w.IsLoaded) { w.Close(); return; }
            w.IsHitTestVisible = false;
            TranslateTransform t = new TranslateTransform();
            c.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, A(y, 130));
            DoubleAnimation o = A(0, 130);
            o.Completed += delegate { w.Close(); };
            c.BeginAnimation(UIElement.OpacityProperty, o);
        }

        // Mientras algo grande se mueve se usa una imagen suya: así no se vuelve a dibujar cada letra en cada cuadro.
        public static void Congelar(FrameworkElement e, int ms)
        {
            BitmapCache c = new BitmapCache(Nativo.EscalaMayor());
            e.CacheMode = c;
            Luego(ms, delegate { if (e.CacheMode == c) e.CacheMode = null; });
        }

        // Espera a que termine una animación corta antes de aplicar el cambio.
        public static void Luego(int ms, Action a)
        {
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); a(); };
            t.Start();
        }

        // Rueda con inercia en vez de saltos de tres renglones.
        public static ScrollViewer Rueda(ScrollViewer s)
        {
            double meta = 0, pos = 0;
            bool anda = false;
            TimeSpan antes = TimeSpan.Zero;
            EventHandler paso = null;
            paso = delegate(object o, EventArgs e)
            {
                TimeSpan t = ((RenderingEventArgs)e).RenderingTime;
                if (t == antes) return;
                double dt = antes == TimeSpan.Zero ? .016 : Math.Min(.05, (t - antes).TotalSeconds);
                antes = t;
                pos = meta + (pos - meta) * Math.Exp(-15 * dt);
                if (Math.Abs(pos - meta) < .4 || !s.IsLoaded) { pos = meta; anda = false; CompositionTarget.Rendering -= paso; }
                s.ScrollToVerticalOffset(pos);
            };
            s.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e)
            {
                if (s.ScrollableHeight <= 0) return;
                e.Handled = true;
                if (!anda) { meta = pos = s.VerticalOffset; antes = TimeSpan.Zero; }
                meta = Math.Max(0, Math.Min(s.ScrollableHeight, meta - e.Delta * .85));
                if (anda || Math.Abs(meta - pos) < .5) return;
                anda = true;
                CompositionTarget.Rendering += paso;
            };
            return s;
        }

        // Foto de una pantalla. Las vistas a pantalla completa parten de ella y vuelven a ella:
        // así son ventanas opacas, que dibuja la tarjeta gráfica, y aun así se funden con lo que hay detrás.
        public static Brush Foto(Monitor m)
        {
            IntPtr dc = Nativo.GetDC(IntPtr.Zero), mem = Nativo.CreateCompatibleDC(dc), bmp = Nativo.CreateCompatibleBitmap(dc, m.Area.Ancho, m.Area.Alto);
            try
            {
                IntPtr viejo = Nativo.SelectObject(mem, bmp);
                Nativo.BitBlt(mem, 0, 0, m.Area.Ancho, m.Area.Alto, dc, m.Area.L, m.Area.T, 0x00CC0020);
                Nativo.SelectObject(mem, viejo);
                BitmapSource b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                b.Freeze();
                ImageBrush i = new ImageBrush(b) { Stretch = Stretch.Fill };
                i.Freeze();
                return i;
            }
            catch (Exception e) { Registro.Escribir("Foto de pantalla", e); return Brushes.Black; }
            finally { Nativo.DeleteObject(bmp); Nativo.DeleteDC(mem); Nativo.ReleaseDC(IntPtr.Zero, dc); }
        }
    }
}
