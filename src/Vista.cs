// Vista general: todas las ventanas a la vez, con miniaturas en vivo que dibuja el
// propio Windows (DWM). Las ventanas "vuelan" desde su sitio hasta la cuadrícula.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EscritorioDM
{
    class Vista : VentanaBase
    {
        class Carta
        {
            public byte Opacidad = 255;
            public Ventana V;
            public IntPtr Mini;
            public Rect Desde, Hasta; // en unidades WPF, relativas al monitor
            public Border Marco;
            public bool Minimizada;
            public Border Etiqueta;
            public Rect Antes; // de dónde viene al reacomodarse
        }

        const double ETIQUETA = 40, HUECO = 28;
        static Vista abierta;
        static DateTime cerradaEn;
        readonly Monitor mon;
        readonly double e;
        readonly Canvas lienzo = new Canvas();
        readonly List<Carta> cartas = new List<Carta>();
        readonly Stopwatch reloj = new Stopwatch();
        int sel = -1;
        bool cerrando;
        double desde; // cuánto se habían repartido las ventanas al cerrar

        public static void Alternar(Monitor m)
        {
            if (abierta != null) { abierta.Cerrar(); return; }
            if ((DateTime.Now - cerradaEn).TotalMilliseconds < 400) return;
            abierta = new Vista(m);
            abierta.Show();
            Nativo.TraerAlFrente(abierta.Handle);
            abierta.Activate();
            abierta.Empezar();
        }

        Vista(Monitor m) : base(false, false) // opaca: las miniaturas de Windows lo requieren
        {
            mon = m;
            e = m.Escala;
            Title = "Vista general";
            Topmost = true;
            Ubicar(m, m.Area.L, m.Area.T, m.Area.Ancho, m.Area.Alto);
            Background = Movimiento.Foto(m);
            Grid g = new Grid { Background = Vidrio.Pincel(0, 0, m.Area.Ancho / e, m.Area.Alto / e) };
            g.Children.Add(new Border { Background = new SolidColorBrush(Estilo.Oscuro ? Color.FromArgb(96, 20, 20, 30) : Color.FromArgb(90, 255, 255, 255)) });
            g.Children.Add(lienzo);
            g.Opacity = 0;
            g.BeginAnimation(OpacityProperty, Movimiento.A(1, 220));
            Content = g;
        }

        Rect RectDe(Ventana v, out bool min)
        {
            RECT r;
            min = Nativo.IsIconic(v.H);
            if (min)
            {
                Nativo.POSICION p = new Nativo.POSICION();
                p.cb = Marshal.SizeOf(typeof(Nativo.POSICION));
                Nativo.GetWindowPlacement(v.H, ref p);
                r = p.Normal;
                Size t;
                if (Fotos.Tamano(v.H, out t)) r = new RECT(r.L, r.T, r.L + (int)t.Width, r.T + (int)t.Height); // como se la vio por última vez (quizá maximizada)
            }
            else Nativo.GetWindowRect(v.H, out r);
            return new Rect((r.L - mon.Area.L) / e, (r.T - mon.Area.T) / e, Math.Max(120, r.Ancho / e), Math.Max(80, r.Alto / e));
        }

        void Empezar()
        {
            foreach (Ventana v in Ventanas.Lista)
            {
                Carta c = new Carta { V = v };
                c.Desde = RectDe(v, out c.Minimizada);
                cartas.Add(c);
            }
            Repartir();
            foreach (Carta c in cartas) Crear(c);
            if (cartas.Count == 0)
            {
                TextBlock t = Estilo.Txt("No hay ventanas abiertas", 24, Estilo.Suave, true);
                t.FontFamily = Estilo.Titular;
                t.HorizontalAlignment = HorizontalAlignment.Center;
                ((Grid)Content).Children.Add(t);
            }
            reloj.Start();
            CompositionTarget.Rendering += Cuadro;
            Ventanas.CambioLista += Reacomodar;
        }

        // Al cerrar una ventana desde aquí, las demás ocupan su lugar y la vista sigue abierta.
        bool moviendo;
        void Reacomodar()
        {
            if (cerrando) return;
            List<Carta> idas = cartas.Where(c => !Ventanas.Lista.Any(v => v.H == c.V.H)).ToList();
            if (idas.Count == 0) return;
            Elegir(-1);
            foreach (Carta c in idas)
            {
                if (c.Mini != IntPtr.Zero) { Nativo.DwmUnregisterThumbnail(c.Mini); c.Mini = IntPtr.Zero; }
                lienzo.Children.Remove(c.Marco);
                lienzo.Children.Remove(c.Etiqueta);
                cartas.Remove(c);
            }
            if (cartas.Count == 0) { Cerrar(); return; }
            foreach (Carta c in cartas) c.Antes = new Rect(Canvas.GetLeft(c.Marco) + 6, Canvas.GetTop(c.Marco) + 6, c.Marco.Width - 12, c.Marco.Height - 12);
            Repartir();
            moviendo = true;
            desde = 1;
            reloj.Restart();
            CompositionTarget.Rendering -= Cuadro;
            CompositionTarget.Rendering += Cuadro;
        }

        void Correr(double k)
        {
            foreach (Carta c in cartas)
            {
                Rect a = c.Antes, b = c.Hasta, r = new Rect(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k, a.Width + (b.Width - a.Width) * k, a.Height + (b.Height - a.Height) * k);
                c.Marco.Width = r.Width + 12; c.Marco.Height = r.Height + 12;
                Canvas.SetLeft(c.Marco, r.X - 6); Canvas.SetTop(c.Marco, r.Y - 6);
                Border foto = c.Marco.Child as Border;
                if (foto != null) { foto.Width = r.Width; foto.Height = r.Height; }
                c.Etiqueta.Width = r.Width;
                Canvas.SetLeft(c.Etiqueta, r.X); Canvas.SetTop(c.Etiqueta, r.Bottom + 9);
                Colocar(c, r);
            }
        }

        // Prueba con 1, 2, 3… filas y se queda con la que deja las ventanas más grandes.
        void Repartir()
        {
            int n = cartas.Count;
            if (n == 0) return;
            double w = mon.Area.Ancho / e - 120, h = mon.Area.Alto / e - 110, mejor = 0;
            int filas = 1;
            for (int f = 1; f <= n; f++)
            {
                double k = Escala2(f, w, h);
                if (k > mejor) { mejor = k; filas = f; }
            }
            mejor = Math.Min(mejor, .8);
            int por = (int)Math.Ceiling(n / (double)filas);
            List<List<Carta>> fs = Enumerable.Range(0, filas).Select(i => cartas.Skip(i * por).Take(por).ToList()).Where(l => l.Count > 0).ToList();
            double total = fs.Sum(l => l.Max(c => c.Desde.Height) * mejor + ETIQUETA) + HUECO * (fs.Count - 1);
            double y = 64 + Math.Max(0, (h - total) / 2);
            foreach (List<Carta> l in fs)
            {
                double ancho = l.Sum(c => c.Desde.Width * mejor) + HUECO * (l.Count - 1), x = 60 + (w - ancho) / 2, al = l.Max(c => c.Desde.Height) * mejor;
                foreach (Carta c in l)
                {
                    c.Hasta = new Rect(x, y + (al - c.Desde.Height * mejor) / 2, c.Desde.Width * mejor, c.Desde.Height * mejor);
                    x += c.Hasta.Width + HUECO;
                }
                y += al + ETIQUETA + HUECO;
            }
        }

        double Escala2(int filas, double w, double h)
        {
            int por = (int)Math.Ceiling(cartas.Count / (double)filas);
            double k = 9, altos = 0;
            int usadas = 0;
            for (int i = 0; i < cartas.Count; i += por)
            {
                List<Carta> l = cartas.Skip(i).Take(por).ToList();
                k = Math.Min(k, (w - HUECO * (l.Count - 1)) / l.Sum(c => c.Desde.Width));
                altos += l.Max(c => c.Desde.Height);
                usadas++;
            }
            return Math.Min(k, (h - usadas * ETIQUETA - HUECO * (usadas - 1)) / altos);
        }

        void Crear(Carta c)
        {
            App app = Aplicaciones.PorId(c.V.AppId) ?? Aplicaciones.PorDestino(c.V.Exe);
            string ic = app != null ? app.RutaIcono : "win:" + c.V.H + "|" + c.V.Exe;

            // Detrás de la miniatura: se ve si la ventana está minimizada.
            Image grande = new Image { Width = 72, Height = 72 };
            Iconos.Pedir(ic, (int)(72 * e), delegate(ImageSource s) { grande.Source = s; });
            c.Marco = new Border
            {
                Width = c.Hasta.Width + 12, Height = c.Hasta.Height + 12, CornerRadius = new CornerRadius(14), Background = Estilo.Campo,
                BorderThickness = new Thickness(3), BorderBrush = Brushes.Transparent, Child = grande, Cursor = Cursors.Hand
            };
            Canvas.SetLeft(c.Marco, c.Hasta.X - 6); Canvas.SetTop(c.Marco, c.Hasta.Y - 6);

            StackPanel p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            Image chico = new Image { Width = 22, Height = 22, Margin = new Thickness(0, 0, 8, 0) };
            Iconos.Pedir(ic, (int)(44 * e), delegate(ImageSource s) { chico.Source = s; });
            RenderOptions.SetBitmapScalingMode(chico, BitmapScalingMode.HighQuality);
            p.Children.Add(chico);
            TextBlock t = Estilo.Txt(c.V.Titulo, 13, Estilo.Texto, true);
            t.MaxWidth = Math.Max(60, c.Hasta.Width - 70);
            p.Children.Add(t);
            Border x = Estilo.Boton(Trazo.Crear(Trazo.Cerrar, 15, Estilo.Texto), new Thickness(5), 13, delegate
            {
                Nativo.PostMessage(c.V.H, 0x10, IntPtr.Zero, IntPtr.Zero);
                // Responde al instante; si el programa no se cierra, vuelve a verse normal.
                c.Marco.BeginAnimation(OpacityProperty, Movimiento.A(.35, 140));
                if (c.Mini != IntPtr.Zero) { c.Opacidad = 90; Colocar(c, c.Hasta); }
                Movimiento.Luego(2500, delegate
                {
                    if (cerrando || !cartas.Contains(c)) return;
                    c.Marco.BeginAnimation(OpacityProperty, Movimiento.A(1, 200));
                    c.Opacidad = 255; Colocar(c, c.Hasta);
                });
            });
            x.Margin = new Thickness(6, 0, 0, 0);
            p.Children.Add(x);
            Border et = new Border { Width = c.Hasta.Width, Height = 30, Child = p, Background = Brushes.Transparent };
            c.Etiqueta = et;
            Canvas.SetLeft(et, c.Hasta.X); Canvas.SetTop(et, c.Hasta.Bottom + 9);

            c.Marco.MouseEnter += delegate { Elegir(cartas.IndexOf(c)); };
            c.Marco.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; Ir(cartas.IndexOf(c)); };
            lienzo.Children.Add(c.Marco);
            lienzo.Children.Add(et);

            // Minimizada: su última foto. Las demás, en vivo.
            BitmapSource foto = c.Minimizada ? Fotos.De(c.V.H) : null;
            IntPtr id;
            if (foto != null) c.Marco.Child = Fotos.Cuadro(foto, c.Hasta.Width, c.Hasta.Height, 4);
            else if (Nativo.MiniaturaUtil(Handle, c.V.H, c.Desde.Width * e, out id)) { c.Mini = id; Poner(c, 0); }
        }

        void Poner(Carta c, double t)
        {
            if (c.Mini == IntPtr.Zero) return;
            Rect a = c.Desde, b = c.Hasta;
            Colocar(c, new Rect(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Width + (b.Width - a.Width) * t, a.Height + (b.Height - a.Height) * t));
        }

        void Colocar(Carta c, Rect r)
        {
            if (c.Mini == IntPtr.Zero) return;
            Nativo.MINIATURA p = new Nativo.MINIATURA();
            p.Campos = 1 | 4 | 8; // destino, opacidad, visible
            p.Destino = new RECT((int)(r.X * e), (int)(r.Y * e), (int)(r.Right * e), (int)(r.Bottom * e));
            p.Opacidad = c.Opacidad;
            p.Visible = true;
            Nativo.DwmUpdateThumbnailProperties(c.Mini, ref p);
        }

        void Cuadro(object s, EventArgs a)
        {
            double t = Math.Min(1, reloj.Elapsed.TotalMilliseconds / (cerrando ? 200 : 320)), k = 1 - Math.Pow(1 - t, cerrando ? 3 : 4);
            if (moviendo && !cerrando) { Correr(k); if (t >= 1) { moviendo = false; CompositionTarget.Rendering -= Cuadro; } return; }
            foreach (Carta c in cartas) Poner(c, cerrando ? desde * (1 - k) : desde = k);
            if (t < 1) return;
            CompositionTarget.Rendering -= Cuadro;
            if (!cerrando) return;
            foreach (Carta c in cartas) if (c.Mini != IntPtr.Zero) Nativo.DwmUnregisterThumbnail(c.Mini);
            Close();
        }

        void Elegir(int i)
        {
            if (sel >= 0) cartas[sel].Marco.BorderBrush = Brushes.Transparent;
            sel = i;
            if (sel >= 0) cartas[sel].Marco.BorderBrush = Estilo.Acento;
        }

        void Ir(int i)
        {
            IntPtr h = cartas[i].V.H;
            Cerrar();
            Nativo.Activar(h);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs a) { Cerrar(); }

        protected override void OnKeyDown(KeyEventArgs a)
        {
            int n = cartas.Count;
            if (a.Key == Key.Escape) Cerrar();
            else if (n > 0 && (a.Key == Key.Right || a.Key == Key.Tab || a.Key == Key.Down)) { Elegir((sel + 1) % n); a.Handled = true; }
            else if (n > 0 && (a.Key == Key.Left || a.Key == Key.Up)) Elegir((sel + n - (sel < 0 ? 0 : 1)) % n);
            else if (a.Key == Key.Enter && sel >= 0) Ir(sel);
        }

        protected override void OnDeactivated(EventArgs a) { base.OnDeactivated(a); Cerrar(); }

        void Cerrar()
        {
            if (cerrando) return;
            cerrando = true;
            abierta = null;
            cerradaEn = DateTime.Now;
            Ventanas.CambioLista -= Reacomodar;
            CompositionTarget.Rendering -= Cuadro;
            // Las ventanas vuelven a su sitio y todo se funde con lo que había detrás.
            IsHitTestVisible = false;
            ((UIElement)Content).BeginAnimation(OpacityProperty, Movimiento.A(0, 200));
            reloj.Restart();
            CompositionTarget.Rendering += Cuadro;
        }
    }
}
