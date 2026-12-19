// Centro de control: red, Bluetooth, tema, sonido y brillo en un solo panel.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace EscritorioDM
{
    class Control : VentanaBase
    {
        const double W = 344;
        static Control abierto;
        static DateTime cerradoEn;
        readonly Barra barra;
        readonly StackPanel pila = new StackPanel { Width = W - 32 };
        readonly Border hueco = new Border();
        bool cerrando;

        public static void Alternar(Barra b)
        {
            if (abierto != null) { abierto.Cerrar(); return; }
            if ((DateTime.Now - cerradoEn).TotalMilliseconds < 250) return;
            abierto = new Control(b);
            abierto.Show();
            Nativo.TraerAlFrente(abierto.Handle);
            abierto.Activate();
        }

        Control(Barra b) : base(false, true)
        {
            barra = b;
            Topmost = true;
            Llenar();
            double e = b.Mon.Escala, mw = b.Mon.Area.Ancho / e, mh = b.Mon.Area.Alto / e, s = Estilo.SOMBRA;
            double x = mw - W - 8, y = Barra.ALTO + 8;
            Poner(b.Mon, x - s, y - s, W + 2 * s, double.NaN);
            SizeToContent = SizeToContent.Height;
            FrameworkElement v = Estilo.Cristal(pila, 26, new Thickness(15), Vidrio.Pincel(x, y, mw, mh));
            Content = v;
            Loaded += delegate { Estilo.Aparecer(v, -10); };
        }

        void Llenar()
        {
            int r = EstadoSistema.TipoRed;
            System.Windows.Controls.Primitives.UniformGrid g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-5, -5, -5, 5) };
            g.Children.Add(Ficha2(r == 1 ? Trazo.Cable : r == 2 ? Trazo.Wifi : Trazo.SinRed, "Red", r == 2 ? "Wi-Fi" : r == 1 ? "Cable" : "Sin conexión", r > 0, delegate { Ir("ms-availablenetworks:"); }));
            g.Children.Add(Ficha2(Trazo.Bluetooth, "Bluetooth", "Dispositivos", false, delegate { Ir("ms-settings:bluetooth"); }));
            g.Children.Add(Ficha2(Trazo.Luna, "Modo oscuro", Estilo.Oscuro ? "Activado" : "Desactivado", Estilo.Oscuro, CambiarTema));
            g.Children.Add(Ficha2(Trazo.Recorte, "Captura", "Recortar", false, delegate
            {
                Cerrar();
                Nativo.Enviar(Nativo.Tecla(0x5B, false), Nativo.Tecla(0x10, false), Nativo.Tecla(0x53, false), Nativo.Tecla(0x53, true), Nativo.Tecla(0x10, true), Nativo.Tecla(0x5B, true));
            }));
            pila.Children.Add(g);

            bool mudo;
            int vol = Volumen.Leer(out mudo);
            Grueso dv = new Grueso(Trazo.Volumen, mudo ? 0 : Math.Max(0, vol), vol >= 0);
            dv.Cambio += delegate(double v) { Volumen.Poner(v); barra.Estado(); };
            bool abierto2 = Config.Actual.SonidoAbierto;
            DockPanel fila = new DockPanel();
            Action alternar = null;
            Border mas = Estilo.Boton(Trazo.Crear(Trazo.Mezcla, 19, Estilo.Texto), new Thickness(12.5), 22, delegate { alternar(); });
            mas.ToolTip = Estilo.Pista("Volumen por programa y ecualizador");
            Border mf = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = Estilo.Tarjeta, Child = mas, Margin = new Thickness(9, 0, 0, 0) };
            DockPanel.SetDock(mf, System.Windows.Controls.Dock.Right);
            fila.Children.Add(mf);
            fila.Children.Add(dv);
            pila.Children.Add(fila);
            Border detalle = new Border();
            pila.Children.Add(detalle);
            Action<bool> desplegar = delegate(bool si)
            {
                mf.Background = si ? Estilo.Presionado : Estilo.Tarjeta;
                PanelSonido viejo = detalle.Child as PanelSonido;
                if (viejo != null) viejo.Soltar();
                detalle.Child = null;
                if (!si) return;
                PanelSonido ps = new PanelSonido(Cerrar);
                detalle.Child = ps;
                Movimiento.Entrar(ps, 0, -8, 200);
            };
            alternar = delegate { Config.Actual.SonidoAbierto = !Config.Actual.SonidoAbierto; Config.Actual.GuardarLuego(); desplegar(Config.Actual.SonidoAbierto); };
            if (abierto2) Loaded += delegate { Dispatcher.BeginInvoke(new Action(delegate { if (!cerrando) desplegar(true); }), System.Windows.Threading.DispatcherPriority.Background); };
            Closed += delegate { PanelSonido q = detalle.Child as PanelSonido; if (q != null) q.Soltar(); };
            pila.Children.Add(hueco);
            // El brillo puede tardar en responder: se agrega cuando llega.
            ThreadPool.QueueUserWorkItem(delegate
            {
                int b = Brillo.Leer();
                if (b < 0) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Grueso db = new Grueso(Trazo.Sol, b, true) { Margin = new Thickness(0, 10, 0, 0) };
                    int ultimo = b, ocupado = 0;
                    db.Cambio += delegate(double v)
                    {
                        ultimo = Math.Max(5, (int)v);
                        if (Interlocked.Exchange(ref ocupado, 1) == 1) return;
                        ThreadPool.QueueUserWorkItem(delegate { int p; do { p = ultimo; Brillo.Poner(p); } while (p != ultimo); ocupado = 0; });
                    };
                    hueco.Child = db;
                }));
            });

            DockPanel pie = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
            Nativo.ENERGIA en;
            string bat = Nativo.GetSystemPowerStatus(out en) && (en.Flag & 128) == 0 && en.Porcentaje <= 100 ? "Batería " + en.Porcentaje + "%" + (en.AC == 1 ? ", cargando" : "") : Environment.MachineName;
            TextBlock t = Estilo.Txt(bat, 12.5, Estilo.Suave, false);
            t.Margin = new Thickness(6, 0, 0, 0);
            pie.Children.Add(t);
            foreach (Border b in new[]
            {
                Icono(Trazo.Ajustes, "Configuración de Windows", delegate { Ir("ms-settings:"); }),
                Icono(Trazo.Candado, "Bloquear", delegate { Cerrar(); Nativo.LockWorkStation(); }),
                Icono(Trazo.Ventanas, "Panel rápido de Windows", delegate { Cerrar(); Nativo.WinMas('A'); })
            }) { DockPanel.SetDock(b, System.Windows.Controls.Dock.Right); pie.Children.Add(b); }
            pila.Children.Add(pie);
        }

        static Border Icono(string d, string pista, Action a)
        {
            Border b = Estilo.Boton(Trazo.Crear(d, 19, Estilo.Texto), new Thickness(8), 17, a);
            b.ToolTip = Estilo.Pista(pista);
            return b;
        }

        static Border Ficha2(string trazo, string nombre, string detalle, bool activa, Action a)
        {
            StackPanel s = new StackPanel { Orientation = Orientation.Horizontal };
            System.Windows.Shapes.Path p = Trazo.Crear(trazo, 18, activa ? Brushes.White : Estilo.Texto);
            p.HorizontalAlignment = HorizontalAlignment.Center;
            s.Children.Add(new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = activa ? Estilo.Acento : Estilo.Presionado, Child = p });
            StackPanel t = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Estilo.Txt(nombre, 13, Estilo.Texto, true));
            t.Children.Add(Estilo.Txt(detalle, 11.5, Estilo.Suave, false));
            s.Children.Add(t);
            Border b = Estilo.Boton(s, new Thickness(10, 11, 8, 11), 20, a);
            return new Border { Margin = new Thickness(5), CornerRadius = new CornerRadius(20), Background = Estilo.Tarjeta, Child = b };
        }

        void Ir(string uri) { Cerrar(); Aplicaciones.Abrir(null, uri, false); }

        void CambiarTema()
        {
            int claro = Estilo.Oscuro ? 1 : 0;
            Cerrar();
            if (Config.Actual.Tema != "auto") { Config.Actual.Tema = "auto"; Config.Actual.Guardar(); }
            const string k = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            Registry.SetValue(k, "SystemUsesLightTheme", claro, RegistryValueKind.DWord);
            Registry.SetValue(k, "AppsUseLightTheme", claro, RegistryValueKind.DWord);
            Estilo.Recalcular();
            // Avisa a las demás apps, sin esperar por las que no respondan.
            ThreadPool.QueueUserWorkItem(delegate { IntPtr r; Nativo.SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 200, out r); });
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

        // Deslizador ancho, como en el teléfono.
        class Grueso : FrameworkElement
        {
            readonly Geometry icono;
            double valor;
            public event Action<double> Cambio;

            public Grueso(string trazo, double v, bool activo)
            {
                icono = Geometry.Parse(trazo);
                valor = v;
                Height = 44;
                Cursor = Cursors.Hand;
                IsEnabled = activo;
                if (!activo) Opacity = .45;
            }

            protected override void OnRender(DrawingContext d)
            {
                Rect r = new Rect(RenderSize);
                d.PushClip(new RectangleGeometry(r, 22, 22));
                d.DrawRectangle(Estilo.Tarjeta, null, r);
                double x = r.Width * valor / 100;
                d.DrawRectangle(Estilo.Oscuro ? Brushes.White : Estilo.Acento, null, new Rect(0, 0, x, r.Height));
                d.Pop();
                Brush b = x > 34 ? (Estilo.Oscuro ? new SolidColorBrush(Color.FromRgb(44, 44, 46)) : Brushes.White) : Estilo.Texto;
                d.PushTransform(new MatrixTransform(.8, 0, 0, .8, 14, r.Height / 2 - 9.6));
                d.DrawGeometry(null, new Pen(b, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, icono);
                d.Pop();
            }

            void Desde(MouseEventArgs e)
            {
                double v = Math.Round(Math.Max(0, Math.Min(1, e.GetPosition(this).X / ActualWidth)) * 100);
                if (v == valor) return;
                valor = v;
                InvalidateVisual();
                if (Cambio != null) Cambio(v);
            }

            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Desde(e); }
            protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Desde(e); }
            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
            protected override void OnMouseWheel(MouseWheelEventArgs e)
            {
                valor = Math.Max(0, Math.Min(100, valor + (e.Delta > 0 ? 4 : -4)));
                InvalidateVisual();
                if (Cambio != null) Cambio(valor);
            }
        }
    }
}
