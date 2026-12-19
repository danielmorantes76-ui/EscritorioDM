// Reemplazos propios de piezas de Windows: Alt+Tab, indicador de volumen e información de archivos.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EscritorioDM
{
    // ---------------- Alt + Tab ----------------
    class Cambiador : VentanaBase
    {
        static Cambiador abierto;
        readonly List<Ventana> vs;
        readonly List<Border> celdas = new List<Border>();
        readonly TextBlock nombre;
        int sel;
        readonly DispatcherTimer vigia = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };

        public static void Avanzar(int paso)
        {
            if (abierto == null)
            {
                List<Ventana> l = Ventanas.Lista.Where(v => Nativo.IsWindow(v.H)).Take(18).ToList();
                if (l.Count == 0) return;
                // La actual va primero aunque haya otra fijada por encima.
                IntPtr act = Nativo.GetForegroundWindow();
                l = l.Where(v => v.H == act).Concat(l.Where(v => v.H != act)).ToList();
                // Desde el escritorio, la primera pulsación va a la última ventana usada, no a la segunda.
                bool desdeFuera = l[0].H != act && paso > 0;
                abierto = new Cambiador(l);
                abierto.Show();
                abierto.vigia.Start();
                if (desdeFuera) { abierto.Elegir(0); return; }
            }
            abierto.Elegir((abierto.sel + paso + abierto.vs.Count) % abierto.vs.Count);
        }

        public static void Soltar(bool ir)
        {
            Cambiador c = abierto;
            if (c == null) return;
            abierto = null;
            c.vigia.Stop();
            Teclado.FinCambio();
            if (ir) Nativo.Activar(c.vs[c.sel].H);
            c.Close();
        }

        Cambiador(List<Ventana> l) : base(true, true)
        {
            vs = l;
            // Si el aviso de "soltaron Alt" se pierde, igual se cierra.
            vigia.Tick += delegate { if ((Nativo.GetAsyncKeyState(0x12) & 0x8000) == 0) Soltar(true); };
            Topmost = true;
            const double C = 92;
            POINT p;
            Nativo.GetCursorPos(out p);
            Monitor m = null;
            foreach (Monitor x in Nativo.Monitores()) if (m == null || (p.X >= x.Area.L && p.X < x.Area.R && p.Y >= x.Area.T && p.Y < x.Area.B)) m = x;
            double e = m.Escala, mw = m.Area.Ancho / e, mh = m.Area.Alto / e, so = Estilo.SOMBRA;
            int cols = Math.Min(l.Count, (int)((mw - 120) / C)), filas = (int)Math.Ceiling(l.Count / (double)cols);
            double w = Math.Max(260, cols * C + 28), h = filas * C + 62, x0 = (mw - w) / 2, y0 = (mh - h) / 2;
            Poner(m, x0 - so, y0 - so, w + 2 * so, h + 2 * so);
            StackPanel s = new StackPanel();
            WrapPanel f = new WrapPanel { Width = cols * C, HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 0; i < l.Count; i++)
            {
                int k = i;
                App a = Aplicaciones.PorId(l[i].AppId) ?? Aplicaciones.PorDestino(l[i].Exe);
                string ic = a != null ? a.RutaIcono : l[i].AppId.StartsWith("dm:") ? l[i].AppId : "win:" + l[i].H + "|" + l[i].Exe;
                Image im = new Image { Width = 64, Height = 64 };
                RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                Iconos.Pedir(ic, (int)(64 * e), delegate(ImageSource q) { im.Source = q; });
                Border b = new Border { Width = C, Height = C, CornerRadius = new CornerRadius(18), Child = im, Background = Brushes.Transparent };
                b.MouseLeftButtonUp += delegate { Elegir(k); Soltar(true); };
                celdas.Add(b);
                f.Children.Add(b);
            }
            s.Children.Add(f);
            nombre = Estilo.Txt("", 14, Estilo.Texto, true);
            nombre.HorizontalAlignment = HorizontalAlignment.Center;
            nombre.MaxWidth = w - 40;
            nombre.Margin = new Thickness(0, 8, 0, 0);
            s.Children.Add(nombre);
            Content = Estilo.Cristal(s, 28, new Thickness(13), Vidrio.Pincel(x0, y0, mw, mh));
        }

        void Elegir(int i)
        {
            celdas[sel].Background = Brushes.Transparent;
            sel = i;
            celdas[sel].Background = Estilo.Presionado;
            nombre.Text = vs[sel].Titulo;
        }
    }

    // ---------------- Indicador de volumen ----------------
    class Indicador : VentanaBase
    {
        static Indicador uno;
        static DispatcherTimer fin;
        readonly ContentControl icono = new ContentControl { Focusable = false };
        readonly Border nivel = new Border { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Height = 6 };
        readonly TextBlock num;
        const double LARGO = 170;

        // Teclas de volumen: 0xAD silenciar, 0xAE bajar, 0xAF subir
        public static void Tecla(int vk)
        {
            if (vk == 0xAD) Volumen.AlternarMudo(); else Volumen.Sumar(vk == 0xAF ? 2 : -2);
            bool mudo;
            int v = Volumen.Leer(out mudo);
            if (v < 0) return;
            if (uno == null)
            {
                uno = new Indicador();
                uno.Show();
                fin = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
                fin.Tick += delegate { fin.Stop(); Movimiento.Cerrar(uno, -10); uno = null; };
            }
            uno.Poner(v, mudo);
            fin.Stop();
            fin.Start();
            Programa.RefrescarEstado();
        }

        Indicador() : base(true, true)
        {
            Topmost = true;
            IsHitTestVisible = false;
            Monitor m = Nativo.Monitores().First(x => x.Principal);
            const double W = 270, H = 44;
            double e = m.Escala, mw = m.Area.Ancho / e, mh = m.Area.Alto / e, s = Estilo.SOMBRA, x0 = (mw - W) / 2, y0 = Barra.ALTO + 12;
            Poner(m, x0 - s, y0 - s, W + 2 * s, H + 2 * s);
            StackPanel p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(icono);
            Grid g = new Grid { Width = LARGO, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Estilo.Presionado });
            nivel.Background = Estilo.Oscuro ? Brushes.White : Estilo.Acento;
            g.Children.Add(nivel);
            p.Children.Add(g);
            num = Estilo.Txt("", 13, Estilo.Texto, true);
            p.Children.Add(num);
            FrameworkElement c = Estilo.Cristal(p, 22, new Thickness(16, 0, 14, 0), Vidrio.Pincel(x0, y0, mw, mh));
            Content = c;
            Loaded += delegate { Estilo.Aparecer(c, -12); };
        }

        void Poner(int v, bool mudo)
        {
            icono.Content = Trazo.Crear(mudo || v == 0 ? Trazo.Mudo : v < 50 ? Trazo.VolumenBajo : Trazo.Volumen, 20, Estilo.Texto);
            nivel.Width = mudo ? 0 : LARGO * v / 100;
            num.Text = mudo ? "0" : v.ToString();
        }
    }

    // ---------------- Información de un archivo o carpeta ----------------
    class Informacion : VentanaMac
    {
        readonly string ruta;
        bool cerrada;

        public static void Mostrar(string r) { new Informacion(r).Mostrar(); }

        Informacion(string r) : base("dm:archivos", "Información", 380, 560, false)
        {
            ruta = r;
            Closed += delegate { cerrada = true; };
        }

        protected override void Construir()
        {
            Titulo.Children.Add(Estilo.Txt("Información", 14.5, Estilo.Texto, true));
            bool dir = Directory.Exists(ruta);
            FileSystemInfo f = dir ? (FileSystemInfo)new DirectoryInfo(ruta) : new FileInfo(ruta);
            StackPanel p = new StackPanel { Margin = new Thickness(22, 16, 22, 20) };
            Image im = new Image { Width = 96, Height = 96, Margin = new Thickness(0, 0, 0, 10) };
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
            Iconos.PedirArchivo(dir ? Carpetas.Icono(ruta) : ruta, dir ? Carpetas.Icono(ruta) : "grande" + ruta, 192, true, delegate(ImageSource s) { im.Source = s; });
            p.Children.Add(im);
            TextBlock n = Estilo.Txt(f.Name.Length > 0 ? f.Name : ruta, 16, Estilo.Texto, true);
            n.TextWrapping = TextWrapping.Wrap;
            n.TextAlignment = TextAlignment.Center;
            n.HorizontalAlignment = HorizontalAlignment.Center;
            n.Margin = new Thickness(0, 0, 0, 14);
            p.Children.Add(n);
            StackPanel t = new StackPanel();
            p.Children.Add(new Border { Child = t, Background = Estilo.Tarjeta, CornerRadius = new CornerRadius(13), Padding = new Thickness(14, 4, 14, 4) });
            string ext = Path.GetExtension(ruta).TrimStart('.').ToUpperInvariant();
            Dato(t, "Tipo", dir ? "Carpeta" : ext.Length > 0 ? "Archivo " + ext : "Archivo");
            TextBlock tam = Dato(t, "Tamaño", dir ? "Calculando…" : Peso(((FileInfo)f).Length));
            Dato(t, "Ubicación", Path.GetDirectoryName(ruta) ?? ruta);
            Dato(t, "Creado", Fecha(f.CreationTime));
            Dato(t, "Modificado", Fecha(f.LastWriteTime));
            if (!dir) Casilla(t, "Solo lectura", f, FileAttributes.ReadOnly);
            Casilla(t, "Oculto", f, FileAttributes.Hidden);
            Border mas = Estilo.Boton(Estilo.Txt("Propiedades avanzadas de Windows…", 13, Estilo.AcentoTexto, false), new Thickness(10, 7, 10, 8), 9, delegate { MenuNativo.Propiedades(ruta); });
            mas.HorizontalAlignment = HorizontalAlignment.Center;
            mas.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(mas);
            Cuerpo.Content = Movimiento.Rueda(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
            if (dir) ThreadPool.QueueUserWorkItem(delegate { Medir(tam); });
        }

        static string Peso(long b) { return new Elem { Tam = b }.Peso + " (" + b.ToString("N0") + " bytes)"; }
        static string Fecha(DateTime d) { return Textos.Fecha(d) + " " + d.Year + ", " + Textos.Hora(d); }

        static TextBlock Dato(StackPanel p, string n, string v)
        {
            DockPanel d = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            TextBlock a = Estilo.Txt(n, 13, Estilo.Suave, false);
            a.Width = 84;
            a.VerticalAlignment = VerticalAlignment.Top;
            d.Children.Add(a);
            TextBlock b = Estilo.Txt(v, 13, Estilo.Texto, false);
            b.TextWrapping = TextWrapping.Wrap;
            d.Children.Add(b);
            p.Children.Add(d);
            return b;
        }

        static void Casilla(StackPanel p, string n, FileSystemInfo f, FileAttributes a)
        {
            DockPanel d = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            Interruptor i = new Interruptor((f.Attributes & a) != 0);
            i.Cambio += delegate(bool v) { try { f.Refresh(); f.Attributes = v ? f.Attributes | a : f.Attributes & ~a; } catch (Exception e) { Dialogo.Preguntar("No se pudo cambiar", e.Message, "Entendido", null); } };
            DockPanel.SetDock(i, System.Windows.Controls.Dock.Right);
            d.Children.Add(i);
            d.Children.Add(Estilo.Txt(n, 13, Estilo.Suave, false));
            p.Children.Add(d);
        }

        void Medir(TextBlock t)
        {
            long b = 0, n = 0;
            Stack<string> pila = new Stack<string>();
            pila.Push(ruta);
            DateTime ult = DateTime.Now;
            while (pila.Count > 0 && !cerrada)
            {
                try
                {
                    foreach (FileSystemInfo f in new DirectoryInfo(pila.Pop()).EnumerateFileSystemInfos())
                    {
                        if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        FileInfo a = f as FileInfo;
                        if (a == null) pila.Push(f.FullName); else { b += a.Length; n++; }
                    }
                }
                catch { }
                if ((DateTime.Now - ult).TotalMilliseconds < 300) continue;
                ult = DateTime.Now;
                string s = Peso(b) + "…";
                Dispatcher.BeginInvoke(new Action(delegate { t.Text = s; }));
            }
            string z = Peso(b) + ", " + n.ToString("N0") + (n == 1 ? " archivo" : " archivos");
            Dispatcher.BeginInvoke(new Action(delegate { t.Text = z; }));
        }
    }

    // ---------------- Copiar, mover y borrar, con preguntas propias ----------------
    static class Acciones
    {
        public static void Copiar(string[] rutas, bool cortar)
        {
            if (rutas.Length == 0) return;
            System.Collections.Specialized.StringCollection c = new System.Collections.Specialized.StringCollection();
            c.AddRange(rutas);
            DataObject d = new DataObject();
            d.SetFileDropList(c);
            d.SetData("Preferred DropEffect", new MemoryStream(new byte[] { (byte)(cortar ? 2 : 5), 0, 0, 0 }));
            try { Clipboard.SetDataObject(d, true); } catch (Exception e) { Registro.Escribir("Portapapeles", e); }
        }

        // Devuelve true si lo pegado venía de "cortar".
        public static bool Pegar(string destino, Action fin)
        {
            try
            {
                if (!Clipboard.ContainsFileDropList()) return false;
                string[] fs = Clipboard.GetFileDropList().Cast<string>().ToArray();
                MemoryStream m = Clipboard.GetData("Preferred DropEffect") as MemoryStream;
                bool mover = m != null && (m.ReadByte() & 2) != 0;
                if (Transferir(fs, destino, mover, fin) && mover) Clipboard.Clear();
                return mover;
            }
            catch (Exception e) { Registro.Escribir("Pegar", e); return false; }
        }

        static bool Igual(string a, string b) { return string.Equals(a == null ? null : a.TrimEnd('\\'), b == null ? null : b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        public static bool Transferir(string[] fs, string destino, bool mover, Action fin)
        {
            foreach (string f in fs)
                if (Directory.Exists(f) && (Igual(f, destino) || destino.StartsWith(f.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
                { Dialogo.Preguntar("No se puede", "«" + Path.GetFileName(f) + "» no puede ir dentro de sí misma.", "Entendido", null); return false; }
            if (mover) fs = fs.Where(f => !Igual(Path.GetDirectoryName(f), destino)).ToArray();
            string[] mismas = fs.Where(f => Igual(Path.GetDirectoryName(f), destino)).ToArray();
            string[] chocan = fs.Except(mismas).Where(f => { string d = Path.Combine(destino, Path.GetFileName(f)); return File.Exists(d) || Directory.Exists(d); }).ToArray();
            string[] libres = fs.Except(mismas).Except(chocan).ToArray();
            int r = 1;
            if (chocan.Length > 0)
            {
                r = Dialogo.Elegir(chocan.Length == 1 ? "Ya existe «" + Path.GetFileName(chocan[0]) + "»" : "Ya existen " + chocan.Length + " de estos elementos",
                    chocan.Any(Directory.Exists) ? "Reemplazar combina las carpetas y sustituye los archivos que se llamen igual." : "¿Qué hago con lo que ya está en la carpeta de destino?", "Conservar ambos", "Reemplazar", "Omitir");
                if (r < 0) return false;
                if (r < 2) r = 1 - r; // 0 = reemplazar, 1 = conservar
            }
            uint op = mover ? 1u : 2u;
            if (mover) foreach (string f in libres) if (Directory.Exists(f)) Carpetas.Mudar(f, Path.Combine(destino, Path.GetFileName(f)));
            List<Nativo.SHFILEOP> l = new List<Nativo.SHFILEOP>();
            if (libres.Length > 0) l.Add(Orden(op, libres, destino, 0x40 | 0x200));
            if (mismas.Length > 0) l.Add(Orden(op, mismas, destino, 0x40 | 0x200 | 8));
            if (chocan.Length > 0 && r == 0) l.Add(Orden(op, chocan, destino, 0x40 | 0x200 | 0x10));
            if (chocan.Length > 0 && r == 1) l.Add(Orden(op, chocan, destino, 0x40 | 0x200 | 8));
            Correr(l, fin);
            return true;
        }

        // definitivo = sin pasar por la papelera. Si algo no cabe en ella, Windows avisa antes.
        public static void Borrar(string[] fs, bool definitivo, Action fin) { if (fs.Length > 0) Correr(new List<Nativo.SHFILEOP> { Orden(3, fs, null, definitivo ? 0x10 : 0x40 | 0x10 | 0x4000) }, fin); }

        static Nativo.SHFILEOP Orden(uint f, string[] de, string a, int b)
        {
            return new Nativo.SHFILEOP { func = f, de = string.Join("\0", de) + "\0\0", a = a == null ? null : a + "\0\0", banderas = (ushort)b };
        }

        // El trabajo lo hace Windows en otro hilo: progreso, permisos y "deshacer" incluidos.
        static void Correr(List<Nativo.SHFILEOP> l, Action fin)
        {
            Dispatcher ui = Application.Current.Dispatcher;
            Thread t = new Thread(delegate()
            {
                foreach (Nativo.SHFILEOP x in l)
                {
                    Nativo.SHFILEOP o = x;
                    int r = Nativo.SHFileOperation(ref o);
                    if (r != 0 && !o.anulada) Registro.Escribir("Operación " + o.func + " devolvió " + r, null);
                }
                if (fin != null) ui.BeginInvoke(fin);
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public static string CarpetaNueva(string donde)
        {
            string n = "Carpeta nueva", r = Path.Combine(donde, n);
            for (int i = 2; Directory.Exists(r) || File.Exists(r); i++) r = Path.Combine(donde, n + " " + i);
            try { Directory.CreateDirectory(r); return r; }
            catch (Exception e) { Dialogo.Preguntar("No se pudo crear la carpeta", e.Message, "Entendido", null); return null; }
        }

        // Devuelve la ruta final, o null si no se cambió.
        public static string Renombrar(string ruta, bool carpeta, string n)
        {
            n = n.Trim();
            if (n.Length == 0 || n == Path.GetFileName(ruta)) return null;
            if (n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Dialogo.Preguntar("Nombre no válido", "Un nombre no puede llevar  \\ / : * ? \" < > |", "Entendido", null); return null; }
            string d = Path.Combine(Path.GetDirectoryName(ruta), n);
            try { if (carpeta) { Directory.Move(ruta, d); Carpetas.Mudar(ruta, d); } else File.Move(ruta, d); return d; }
            catch (Exception x) { Dialogo.Preguntar("No se pudo cambiar el nombre", x.Message, "Entendido", null); return null; }
        }
    }
}
