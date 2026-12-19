// Archivos: explorador propio. Lee carpetas en segundo plano y dibuja solo lo visible,
// así que una carpeta con miles de archivos se mueve igual que una con diez.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EscritorioDM
{
    class Elem
    {
        public string Ruta, Nombre, Origen;
        public IntPtr Pidl; // solo en la papelera
        public bool Carpeta, Oculto, Pedido;
        public long Tam;
        public DateTime Fecha;
        public ImageSource Icono;
        public FormattedText Texto;
        public string ClaveTexto;
        public FormattedText Sombra;

        public static Elem De(FileSystemInfo f)
        {
            FileInfo a = f as FileInfo;
            return new Elem { Ruta = f.FullName, Nombre = f.Name, Carpeta = a == null, Tam = a == null ? -1 : a.Length, Fecha = f.LastWriteTime, Oculto = (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 };
        }

        public string Peso
        {
            get
            {
                if (Tam < 0) return "—";
                string[] u = { "B", "KB", "MB", "GB", "TB" };
                double v = Tam;
                int i = 0;
                while (v >= 1000 && i < 4) { v /= 1024; i++; }
                return v.ToString(i == 0 || v >= 100 ? "0" : "0.#") + " " + u[i];
            }
        }
    }

    class Archivos : VentanaMac
    {
        public const string PAPELERA = "papelera:";
        bool EnPapelera { get { return ruta == PAPELERA; } }
        string ruta, porElegir;
        readonly List<string> atras = new List<string>(), adelante = new List<string>();
        List<Elem> todos = new List<Elem>();
        readonly ListaArchivos lista = new ListaArchivos();
        TextBlock nombre, pie;
        TextBox buscar;
        StackPanel lateral, migas;
        Border bAtras, bAdelante;
        Grid centro;
        Grid cabecera;
        int turno;
        string orden = "nombre";
        bool descendente, ocultos, editando;
        FileSystemWatcher vigia;
        readonly DispatcherTimer refresco;

        static string Casa { get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }

        public Archivos(string inicial) : base("dm:archivos", "Archivos", 1040, 640, true)
        {
            ruta = inicial ?? Casa;
            lista.Cuadricula = !Config.Actual.ListaEnArchivos;
            refresco = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            refresco.Tick += delegate { refresco.Stop(); Leer(true); };
            lista.Abrir += Abrir;
            lista.CambioSel += Contar;
            lista.MenuPedido += MenuDe;
            lista.Soltado += Soltado;
            AllowDrop = true;
            Action cambio = delegate { Dispatcher.BeginInvoke(new Action(delegate { if (EnPapelera) Pronto(); })); };
            Papelera.Cambio += cambio;
            Action color = delegate { foreach (Elem e in todos) if (e.Carpeta) e.Pedido = false; lista.InvalidateVisual(); };
            Carpetas.Cambio += color;
            Closed += delegate { Carpetas.Cambio -= color; Papelera.Cambio -= cambio; turno++; if (vigia != null) vigia.Dispose(); };
            Loaded += delegate { Ir(ruta, false); lista.Focus(); };
        }

        public string Ruta { get { return ruta; } }
        public void Seleccionar(string r) { porElegir = r; }

        // ---------------- Interfaz ----------------
        protected override void Construir()
        {
            bAtras = Herramienta(Trazo.Izquierda, "Atrás", delegate { Volver(atras, adelante); });
            bAdelante = Herramienta(Trazo.Derecha, "Adelante", delegate { Volver(adelante, atras); });
            Titulo.Children.Add(bAtras);
            Titulo.Children.Add(bAdelante);

            string previo = buscar == null ? "" : buscar.Text;
            buscar = new TextBox
            {
                Width = 190, FontSize = 13, FontFamily = Estilo.Fuente, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Estilo.Texto,
                CaretBrush = Estilo.Texto, SelectionBrush = Estilo.Acento, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 4, 0)
            };
            Grid bg = new Grid { Height = 30 };
            System.Windows.Shapes.Path lp = Trazo.Crear(Trazo.Lupa, 15, Estilo.Suave);
            lp.HorizontalAlignment = HorizontalAlignment.Left;
            lp.Margin = new Thickness(8, 0, 0, 0);
            TextBlock pista = Estilo.Txt("Buscar", 13, Estilo.Suave, false);
            pista.Margin = new Thickness(30, 0, 0, 1);
            pista.IsHitTestVisible = false;
            buscar.TextChanged += delegate { pista.Visibility = buscar.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; Filtrar(); BuscarDentro(); };
            buscar.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { buscar.Text = ""; lista.Focus(); e.Handled = true; }
                else if (e.Key == Key.Down || e.Key == Key.Enter) { lista.Focus(); lista.Primero(); e.Handled = true; }
            };
            bg.Children.Add(lp); bg.Children.Add(pista); bg.Children.Add(buscar);
            Border bb = Activo(new Border { Child = bg, Background = Estilo.Campo, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) });
            DockPanel.SetDock(bb, System.Windows.Controls.Dock.Right);
            Titulo.Children.Add(bb);

            Border nueva = EnPapelera ? Herramienta(Trazo.Papelera, "Vaciar papelera", Vaciar) : Herramienta(Trazo.Nueva, "Nueva carpeta (Ctrl+Mayús+N)", NuevaCarpeta);
            DockPanel.SetDock(nueva, System.Windows.Controls.Dock.Right);
            Titulo.Children.Add(nueva);
            StackPanel vistas = new StackPanel { Orientation = Orientation.Horizontal };
            vistas.Children.Add(BotonVista(Trazo.Rejilla, true));
            vistas.Children.Add(BotonVista(Trazo.Lista, false));
            Border bv = Activo(new Border { Child = vistas, Background = Estilo.Encima, CornerRadius = new CornerRadius(9), Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0) });
            DockPanel.SetDock(bv, System.Windows.Controls.Dock.Right);
            Titulo.Children.Add(bv);

            nombre = Estilo.Txt("", 14.5, Estilo.Texto, true);
            nombre.Margin = new Thickness(9, 0, 8, 1);
            Titulo.Children.Add(nombre);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(204) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            lateral = new StackPanel { Margin = new Thickness(8, 10, 8, 10) };
            g.Children.Add(new Border
            {
                Background = Estilo.Lateral, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(0, 0, 1, 0),
                Child = Movimiento.Rueda(new ScrollViewer { Content = lateral, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false })
            });

            DockPanel der = new DockPanel();
            Grid.SetColumn(der, 1);
            cabecera = new Grid { Height = 28, Margin = new Thickness(0, 0, 0, 0) };
            DockPanel.SetDock(cabecera, System.Windows.Controls.Dock.Top);
            der.Children.Add(cabecera);
            DockPanel abajo = new DockPanel { Height = 28, Margin = new Thickness(10, 0, 14, 0) };
            pie = Estilo.Txt("", 12, Estilo.Suave, false);
            DockPanel.SetDock(pie, System.Windows.Controls.Dock.Right);
            abajo.Children.Add(pie);
            migas = new StackPanel { Orientation = Orientation.Horizontal };
            Border bm = new Border { Child = migas, Background = Brushes.Transparent, ClipToBounds = true };
            bm.MouseLeftButtonUp += delegate { EditarRuta(); };
            abajo.Children.Add(bm);
            Border ba = new Border { Child = abajo, Background = Estilo.TinteTitulo, BorderBrush = Estilo.Borde, BorderThickness = new Thickness(0, 1, 0, 0) };
            DockPanel.SetDock(ba, System.Windows.Controls.Dock.Bottom);
            der.Children.Add(ba);
            if (centro != null) centro.Children.Clear();
            centro = new Grid { ClipToBounds = true };
            centro.Children.Add(lista);
            der.Children.Add(centro);
            g.Children.Add(der);
            Cuerpo.Content = g;

            nombre.Text = NombreDe(ruta);
            bAtras.Opacity = atras.Count > 0 ? 1 : .35;
            bAdelante.Opacity = adelante.Count > 0 ? 1 : .35;
            lista.Retema();
            Cabecera();
            Lateral();
            Migas();
            Contar();
            if (previo.Length > 0) buscar.Text = previo;
        }

        Border BotonVista(string trazo, bool cuadricula)
        {
            bool on = lista.Cuadricula == cuadricula;
            Border b = new Border
            {
                Child = Trazo.Crear(trazo, 16, on ? Estilo.Texto : Estilo.Suave), Padding = new Thickness(9, 4, 9, 4), CornerRadius = new CornerRadius(7),
                Background = on ? Estilo.Presionado : Brushes.Transparent, Cursor = Cursors.Hand
            };
            b.ToolTip = Estilo.Pista(cuadricula ? "Iconos (Ctrl+1)" : "Lista (Ctrl+2)");
            b.MouseLeftButtonUp += delegate { Vista(cuadricula); };
            return b;
        }

        void Vista(bool cuadricula)
        {
            if (lista.Cuadricula == cuadricula) return;
            lista.Cuadricula = cuadricula;
            Config.Actual.ListaEnArchivos = !cuadricula;
            Config.Actual.Guardar();
            foreach (Elem e in todos) { e.Pedido = false; e.Icono = null; e.ClaveTexto = null; }
            Rehacer();
            lista.Focus();
        }

        void Cabecera()
        {
            cabecera.Children.Clear();
            cabecera.ColumnDefinitions.Clear();
            cabecera.Visibility = lista.Cuadricula ? Visibility.Collapsed : Visibility.Visible;
            string[] claves = { "nombre", "fecha", "tamaño" }, textos = { "Nombre", EnPapelera ? "Eliminado" : "Fecha de modificación", "Tamaño" };
            GridLength[] w = { new GridLength(1, GridUnitType.Star), new GridLength(ListaArchivos.FECHA), new GridLength(ListaArchivos.TAM) };
            for (int i = 0; i < 3; i++)
            {
                string k = claves[i];
                cabecera.ColumnDefinitions.Add(new ColumnDefinition { Width = w[i] });
                TextBlock t = Estilo.Txt(textos[i] + (orden == k ? descendente ? "  ↓" : "  ↑" : ""), 12, Estilo.Suave, orden == k);
                t.HorizontalAlignment = i == 2 ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                Border b = new Border { Child = t, Background = Brushes.Transparent, Padding = new Thickness(i == 0 ? 18 : 0, 0, i == 2 ? 18 : 0, 0) };
                b.MouseLeftButtonUp += delegate { if (orden == k) descendente = !descendente; else { orden = k; descendente = k != "nombre"; } Cabecera(); Filtrar(); };
                Grid.SetColumn(b, i);
                cabecera.Children.Add(b);
            }
            Border l = new Border { BorderBrush = Estilo.Borde, BorderThickness = new Thickness(0, 0, 0, 1), IsHitTestVisible = false };
            Grid.SetColumnSpan(l, 3);
            cabecera.Children.Add(l);
        }

        void Lateral()
        {
            lateral.Children.Clear();
            Encabezado("Favoritos");
            Sitio("Inicio", Trazo.Casa, Casa, null);
            Sitio("Escritorio", Trazo.Pantalla, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), null);
            Sitio("Documentos", Trazo.Documento, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), null);
            Sitio("Descargas", Trazo.Descarga, System.IO.Path.Combine(Casa, "Downloads"), null);
            Sitio("Imágenes", Trazo.Imagen, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), null);
            Sitio("Música", Trazo.Nota, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), null);
            Sitio("Videos", Trazo.Video, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), null);
            if (Config.Actual.Favoritos != null)
                foreach (string f in Config.Actual.Favoritos.ToList())
                {
                    if (!Directory.Exists(f)) continue;
                    string q = f;
                    Border b = FilaSitio(System.IO.Path.GetFileName(f.TrimEnd('\\')), Trazo.Carpeta, f, -1);
                    b.MouseRightButtonUp += delegate
                    {
                        POINT p;
                        Nativo.GetCursorPos(out p);
                        Menu.Mostrar(new[] { new Opcion { Texto = "Quitar de favoritos", Accion = delegate { Config.Actual.Favoritos.Remove(q); Config.Actual.Guardar(); Lateral(); } } }, p.X, p.Y, false);
                    };
                    lateral.Children.Add(b);
                }
            lateral.Children.Add(FilaSitio("Papelera", Trazo.Papelera, PAPELERA, -1));
            Encabezado("Ubicaciones");
            Sitio("OneDrive", Trazo.Nube, Environment.GetEnvironmentVariable("OneDriveConsumer"), null);
            string trabajo = Environment.GetEnvironmentVariable("OneDriveCommercial");
            if (!string.IsNullOrEmpty(trabajo)) Sitio(System.IO.Path.GetFileName(trabajo), Trazo.Nube, trabajo, null);
            StackPanel donde = new StackPanel();
            lateral.Children.Add(donde);
            // Se muestran los discos ya conocidos y se actualizan aparte: una unidad de red dormida puede tardar.
            List<Disco> vistos = discos;
            PonerDiscos(donde, vistos);
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Disco> l = new List<Disco>();
                foreach (DriveInfo u in DriveInfo.GetDrives())
                    try
                    {
                        if (!u.IsReady) continue;
                        string r = u.Name;
                        l.Add(new Disco { R = r, N = string.IsNullOrEmpty(u.VolumeLabel) ? "Disco " + r.Substring(0, 1) : u.VolumeLabel + " (" + r.Substring(0, 1) + ")", Uso = Math.Round(1 - (double)u.AvailableFreeSpace / Math.Max(1, u.TotalSize), 3) });
                    }
                    catch { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    discos = l;
                    if (vistos.Count != l.Count || !vistos.Zip(l, (x, y) => x.R == y.R && x.N == y.N && x.Uso == y.Uso).All(x => x)) PonerDiscos(donde, l);
                }));
            });
        }

        class Disco { public string N, R; public double Uso; }
        static List<Disco> discos = new List<Disco>();

        void PonerDiscos(StackPanel donde, List<Disco> l)
        {
            donde.Children.Clear();
            foreach (Disco d in l) donde.Children.Add(FilaSitio(d.N, Trazo.Disco, d.R, d.Uso));
        }

        bool Aqui(string r) { return string.Equals(r.TrimEnd('\\'), ruta.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        // Al navegar solo se mueve la marca; la lista no se rehace.
        void Marcar(Panel p)
        {
            foreach (UIElement u in p.Children)
            {
                Border b = u as Border;
                if (u is Panel) Marcar((Panel)u);
                else if (b != null && b.Tag is string) Movimiento.Fondo(b, Aqui((string)b.Tag) ? Estilo.Presionado : b.IsMouseOver ? Estilo.Encima : Brushes.Transparent, 150);
            }
        }

        void Encabezado(string s)
        {
            TextBlock t = Estilo.Txt(s, 11.5, Estilo.Tenue, true);
            t.Margin = new Thickness(10, lateral.Children.Count > 0 ? 16 : 2, 0, 5);
            lateral.Children.Add(t);
        }

        void Sitio(string n, string trazo, string r, object nada) { if (!string.IsNullOrEmpty(r) && Directory.Exists(r)) lateral.Children.Add(FilaSitio(n, trazo, r, -1)); }

        Border FilaSitio(string n, string trazo, string r, double uso)
        {
            DockPanel d = new DockPanel();
            d.Children.Add(Trazo.Crear(trazo, 18, Estilo.AcentoTexto));
            StackPanel s = new StackPanel { Margin = new Thickness(9, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Estilo.Txt(n, 13.5, Estilo.Texto, false));
            if (uso >= 0)
            {
                Grid g = new Grid { Height = 3, Margin = new Thickness(0, 4, 8, 1) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(uso, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - uso, GridUnitType.Star) });
                Border t = new Border { Background = Estilo.Presionado, CornerRadius = new CornerRadius(1.5) };
                Grid.SetColumnSpan(t, 2);
                g.Children.Add(t);
                g.Children.Add(new Border { Background = uso > .92 ? Estilo.Rojo : Estilo.Suave, CornerRadius = new CornerRadius(1.5) });
                s.Children.Add(g);
            }
            d.Children.Add(s);
            Border b = new Border { Child = d, Padding = new Thickness(9, 6, 4, 6), CornerRadius = new CornerRadius(7), Background = Aqui(r) ? Estilo.Presionado : Brushes.Transparent, Tag = r, AllowDrop = true };
            b.MouseEnter += delegate { if (!Aqui(r)) Movimiento.Fondo(b, Estilo.Encima, 80); };
            b.MouseLeave += delegate { if (!Aqui(r)) Movimiento.Fondo(b, Brushes.Transparent, 170); };
            b.MouseLeftButtonUp += delegate { Ir(r, true); };
            b.DragOver += delegate(object o, DragEventArgs e) { e.Effects = r == PAPELERA ? (e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Move : DragDropEffects.None) : ListaArchivos.Efecto(e, r); e.Handled = true; b.Background = Estilo.Seleccion; };
            b.DragLeave += delegate { b.Background = Aqui(r) ? Estilo.Presionado : Brushes.Transparent; };
            b.Drop += delegate(object o, DragEventArgs e) { e.Handled = true; b.Background = Brushes.Transparent; if (r == PAPELERA) { string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[]; if (fs != null) Acciones.Borrar(fs, false, Pronto); return; } Soltado(r, e.Data.GetData(DataFormats.FileDrop) as string[], ListaArchivos.Efecto(e, r)); };
            return b;
        }

        void Migas()
        {
            migas.Children.Clear();
            if (EnPapelera) { TextBlock tp = Estilo.Txt("Papelera de reciclaje", 12, Estilo.Suave, false); tp.Margin = new Thickness(6, 0, 0, 0); migas.Children.Add(tp); return; }
            List<string> partes = new List<string>();
            for (string p = ruta; !string.IsNullOrEmpty(p); p = System.IO.Path.GetDirectoryName(p)) partes.Insert(0, p);
            if (partes.Count > 6) partes.RemoveRange(0, partes.Count - 6);
            foreach (string p in partes)
            {
                string q = p, n = System.IO.Path.GetFileName(p);
                if (migas.Children.Count > 0) migas.Children.Add(Estilo.Txt("›", 13, Estilo.Tenue, false));
                migas.Children.Add(Estilo.Boton(Estilo.Txt(n.Length > 0 ? n : p.TrimEnd('\\'), 12, p == ruta ? Estilo.Texto : Estilo.Suave, false), new Thickness(6, 2, 6, 3), 5, delegate { Ir(q, true); }));
            }
        }

        void EditarRuta()
        {
            if (EnPapelera) return;
            TextBox t = new TextBox
            {
                Text = ruta, FontSize = 12.5, FontFamily = Estilo.Fuente, MinWidth = 420, Background = Brushes.Transparent, Foreground = Estilo.Texto, BorderThickness = new Thickness(0),
                CaretBrush = Estilo.Texto, SelectionBrush = Estilo.Acento, VerticalAlignment = VerticalAlignment.Center
            };
            migas.Children.Clear();
            migas.Children.Add(t);
            t.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { Migas(); lista.Focus(); e.Handled = true; }
                else if (e.Key == Key.Enter)
                {
                    string r = Environment.ExpandEnvironmentVariables(t.Text.Trim().Trim('"'));
                    e.Handled = true;
                    if (Directory.Exists(r)) { Ir(r, true); lista.Focus(); }
                    else if (File.Exists(r)) Aplicaciones.Abrir(null, r, false);
                    else t.Foreground = Estilo.Rojo;
                }
            };
            t.LostKeyboardFocus += delegate { Migas(); };
            Dispatcher.BeginInvoke(new Action(delegate { t.Focus(); t.SelectAll(); }), DispatcherPriority.Input);
        }

        void Contar()
        {
            if (pie == null) return;
            int n = lista.Items.Count, s = lista.Sel.Count;
            if (s == 0) { pie.Text = n == 1 ? "1 elemento" : n + " elementos"; return; }
            long t = lista.Sel.Where(e => e.Tam > 0).Sum(e => e.Tam);
            pie.Text = s + " de " + n + (t > 0 ? " · " + new Elem { Tam = t }.Peso : "");
        }

        // ---------------- Navegación ----------------
        void Ir(string r, bool historia)
        {
            if (historia && r != ruta) { atras.Add(ruta); adelante.Clear(); }
            bool cambia = EnPapelera != (r == PAPELERA);
            ruta = r;
            Title = NombreDe(r);
            if (cambia) Rehacer();
            nombre.Text = Title;
            if (buscar.Text.Length > 0) buscar.Text = "";
            bAtras.Opacity = atras.Count > 0 ? 1 : .35;
            bAdelante.Opacity = adelante.Count > 0 ? 1 : .35;
            Migas();
            if (!cambia) Marcar(lateral);
            Leer(false);
            Vigilar();
        }

        static string NombreDe(string r)
        {
            if (r == PAPELERA) return "Papelera";
            if (r == Casa) return "Inicio";
            string n = System.IO.Path.GetFileName(r.TrimEnd('\\'));
            return n.Length > 0 ? n : r.TrimEnd('\\');
        }

        void Volver(List<string> de, List<string> a)
        {
            if (de.Count == 0) return;
            string r = de[de.Count - 1];
            de.RemoveAt(de.Count - 1);
            a.Add(ruta);
            porElegir = ruta;
            Ir(r, false);
        }

        void Subir()
        {
            if (EnPapelera) return;
            string p = System.IO.Path.GetDirectoryName(ruta.TrimEnd('\\'));
            if (string.IsNullOrEmpty(p)) return;
            porElegir = ruta;
            Ir(p, true);
        }

        void Vigilar()
        {
            if (vigia != null) { vigia.Dispose(); vigia = null; }
            if (EnPapelera) return;
            try
            {
                vigia = new FileSystemWatcher(ruta);
                FileSystemEventHandler f = delegate { Dispatcher.BeginInvoke(new Action(delegate { if (!editando) { refresco.Stop(); refresco.Start(); } })); };
                vigia.Created += f; vigia.Deleted += f; vigia.Changed += f;
                vigia.Renamed += delegate { f(null, null); };
                vigia.EnableRaisingEvents = true;
            }
            catch { vigia = null; } // algunas unidades de red no lo permiten
        }

        void Leer(bool conservar)
        {
            int t = ++turno;
            string r = ruta;
            bool ver = ocultos;
            HashSet<string> sel = new HashSet<string>(lista.Sel.Select(e => e.Ruta));
            if (porElegir != null) { sel.Clear(); sel.Add(porElegir); }
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Elem> l = new List<Elem>();
                string error = null;
                if (r == PAPELERA) l = LeerPapelera();
                else try
                {
                    foreach (FileSystemInfo f in new DirectoryInfo(r).EnumerateFileSystemInfos())
                        try { Elem e = Elem.De(f); if (ver || !e.Oculto) l.Add(e); } catch { }
                }
                catch (UnauthorizedAccessException) { error = "No tienes permiso para ver esta carpeta"; }
                catch (Exception) { error = "No se puede abrir esta carpeta"; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (t != turno) return;
                    if (conservar && r != PAPELERA)
                    {
                        // Se reutiliza lo que no cambió: sin parpadeos.
                        Dictionary<string, Elem> antes = todos.ToDictionary(e => e.Ruta);
                        for (int i = 0; i < l.Count; i++) { Elem v; if (antes.TryGetValue(l[i].Ruta, out v) && v.Fecha == l[i].Fecha && v.Tam == l[i].Tam) l[i] = v; }
                    }
                    foreach (Elem e in todos) if (e.Pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(e.Pidl);
                    todos = l;
                    lista.Aviso = error ?? (r == PAPELERA ? "La papelera está vacía" : "Carpeta vacía");
                    lista.Sel.Clear();
                    foreach (Elem e in l) if (sel.Contains(e.Ruta)) lista.Sel.Add(e);
                    Filtrar();
                    if (!conservar) { lista.AlInicio(); Movimiento.Entrar(lista, 0, 10, 240); }
                    if (porElegir != null) { lista.MostrarSel(); porElegir = null; }
                }));
            });
        }

        void Filtrar()
        {
            string q = Aplicaciones.Normalizar(buscar.Text.Trim());
            IEnumerable<Elem> l = q.Length == 0 ? todos : todos.Where(e => Aplicaciones.Normalizar(e.Nombre).Contains(q));
            Poner(l);
        }

        void Poner(IEnumerable<Elem> l)
        {
            Comparison<Elem> c = delegate(Elem a, Elem b)
            {
                if (a.Carpeta != b.Carpeta) return a.Carpeta ? -1 : 1;
                int r = orden == "fecha" ? a.Fecha.CompareTo(b.Fecha) : orden == "tamaño" ? a.Tam.CompareTo(b.Tam) : 0;
                if (r == 0) r = Nativo.StrCmpLogicalW(a.Nombre, b.Nombre);
                return descendente ? -r : r;
            };
            List<Elem> x = l.ToList();
            x.Sort(c);
            lista.Poner(x);
            Contar();
        }

        // Busca también en subcarpetas, con límite, sin depender del índice de Windows.
        void BuscarDentro()
        {
            string q = Aplicaciones.Normalizar(buscar.Text.Trim()), r = ruta;
            int t = ++turno;
            if (q.Length < 2 || EnPapelera) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(250);
                List<Elem> l = new List<Elem>();
                Queue<string> cola = new Queue<string>();
                cola.Enqueue(r);
                Stopwatch s = Stopwatch.StartNew();
                while (cola.Count > 0 && l.Count < 400 && s.Elapsed.TotalSeconds < 12 && t == turno)
                    try
                    {
                        foreach (FileSystemInfo f in new DirectoryInfo(cola.Dequeue()).EnumerateFileSystemInfos())
                        {
                            if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) != 0) continue;
                            if (f is DirectoryInfo) cola.Enqueue(f.FullName);
                            if (Aplicaciones.Normalizar(f.Name).Contains(q)) l.Add(Elem.De(f));
                        }
                    }
                    catch { }
                Dispatcher.BeginInvoke(new Action(delegate { if (t == turno && buscar.Text.Length > 0) { lista.Aviso = "Sin resultados"; Poner(l); } }));
            });
        }

        // ---------------- Acciones ----------------
        void Abrir(Elem e)
        {
            if (EnPapelera) { Restaurar(); return; }
            if (!e.Carpeta) { Aplicaciones.Abrir(null, e.Ruta, false); return; }
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) new Archivos(e.Ruta).Mostrar();
            else Ir(e.Ruta, true);
        }

        string[] Elegidas { get { return lista.Sel.Select(e => e.Ruta).ToArray(); } }

        void Copiar(bool cortar)
        {
            if (lista.Sel.Count == 0 || EnPapelera) return;
            Acciones.Copiar(Elegidas, cortar);
            lista.Cortados = cortar ? new HashSet<string>(Elegidas) : new HashSet<string>();
            lista.InvalidateVisual();
        }

        void Pegar()
        {
            if (EnPapelera) return;
            if (Acciones.Pegar(ruta, Pronto)) lista.Cortados.Clear();
        }

        void Eliminar(bool definitivo)
        {
            if (lista.Sel.Count == 0) return;
            if (EnPapelera) { BorrarDePapelera(); return; }
            string[] fs = Elegidas;
            if (definitivo && !Dialogo.Preguntar(fs.Length == 1 ? "¿Eliminar «" + System.IO.Path.GetFileName(fs[0]) + "»?" : "¿Eliminar " + fs.Length + " elementos?", "No pasará por la papelera y no se podrá deshacer.", "Eliminar", "Cancelar")) return;
            // A la papelera. Si algo no cabe en ella, Windows avisa antes de borrarlo.
            Acciones.Borrar(fs, definitivo, Pronto);
        }

        void Pronto() { refresco.Stop(); refresco.Start(); }

        void Soltado(string destino, string[] fs, DragDropEffects ef)
        {
            if (fs == null || ef == DragDropEffects.None) return;
            destino = destino ?? ruta;
            if (destino == PAPELERA) { Acciones.Borrar(fs, false, Pronto); return; }
            string[] l = fs;
            string d = destino;
            bool mover = ef == DragDropEffects.Move;
            // Después de soltar, para no congelar la ventana de origen mientras se pregunta.
            Dispatcher.BeginInvoke(new Action(delegate { Acciones.Transferir(l, d, mover, Pronto); }));
        }

        // ---------------- Papelera ----------------
        static List<Elem> LeerPapelera()
        {
            List<Elem> l = new List<Elem>();
            try
            {
                foreach (Shell.IShellItem2 it in Shell.Enumerar("shell:RecycleBinFolder"))
                {
                    string real = Shell.Nombre(it, 0x80058000), n = Shell.Nombre(it, 0); // archivo físico y nombre original
                    if (n == null) continue;
                    Elem e = new Elem { Nombre = n, Ruta = real ?? n, Tam = -1, Origen = Shell.Origen(it), Pidl = Shell.Pidl(it) };
                    try
                    {
                        if (real != null)
                        {
                            e.Carpeta = Directory.Exists(real);
                            // Windows guarda junto a cada elemento ($R…) una ficha ($I…) creada al eliminarlo.
                            FichaPapelera f = Papelera.Leer(real);
                            if (f != null) { e.Nombre = f.Original; e.Fecha = f.Fecha; e.Tam = f.Tam; }
                            else { e.Fecha = File.GetLastWriteTime(real); if (!e.Carpeta) e.Tam = new FileInfo(real).Length; }
                        }
                    }
                    catch { }
                    // Windows da la ruta completa como nombre: se muestra solo el nombre y el resto queda como origen.
                    int corte = e.Nombre.LastIndexOf('\\');
                    if (corte > 0 && corte < e.Nombre.Length - 1) { e.Origen = e.Nombre.Substring(0, corte); e.Nombre = e.Nombre.Substring(corte + 1); }
                    l.Add(e);
                }
            }
            catch (Exception e) { Registro.Escribir("Papelera", e); }
            return l;
        }

        void Restaurar()
        {
            foreach (Elem e in lista.Sel.ToList())
            {
                string motivo = null;
                try
                {
                    FichaPapelera f = Papelera.Leer(e.Ruta);
                    if (f != null)
                    {
                        string d = f.Original;
                        if (File.Exists(d) || Directory.Exists(d))
                        {
                            if (Dialogo.Elegir("Ya existe «" + e.Nombre + "» en su lugar original", "Puedo restaurarlo con otro nombre, sin tocar el que ya está.", "Conservar ambos", "Cancelar") != 0) continue;
                            d = Papelera.Libre(d);
                        }
                        Papelera.Restaurar(e.Ruta, d);
                        continue;
                    }
                }
                catch (Exception x) { motivo = x.Message; Registro.Escribir("Restaurar " + e.Ruta, x); }
                if (motivo == null && MenuNativo.Orden(Handle, e.Pidl, "undelete")) continue; // sin ficha legible: lo intenta Windows
                Dialogo.Preguntar("No se pudo restaurar «" + e.Nombre + "»", motivo ?? "Windows no encontró de dónde venía.", "Entendido", null);
            }
            refresco.Start();
        }

        void BorrarDePapelera()
        {
            List<Elem> l = lista.Sel.ToList();
            if (!Dialogo.Preguntar(l.Count == 1 ? "¿Eliminar «" + l[0].Nombre + "» para siempre?" : "¿Eliminar " + l.Count + " elementos para siempre?", "Esta acción no se puede deshacer.", "Eliminar", "Cancelar")) return;
            List<string> fs = new List<string>();
            foreach (Elem e in l)
            {
                if (!Papelera.Es(e.Ruta)) continue; // solo se toca lo que está de verdad dentro de la papelera
                fs.Add(e.Ruta);
                string ficha = Papelera.RutaFicha(e.Ruta);
                if (File.Exists(ficha)) fs.Add(ficha);
            }
            if (fs.Count > 0) Acciones.Borrar(fs.ToArray(), true, Pronto);
        }

        void Vaciar()
        {
            if (todos.Count == 0) return;
            if (!Dialogo.Preguntar("¿Vaciar la papelera?", todos.Count == 1 ? "Se eliminará 1 elemento para siempre." : "Se eliminarán " + todos.Count + " elementos para siempre.", "Vaciar", "Cancelar")) return;
            IntPtr h = Handle;
            ThreadPool.QueueUserWorkItem(delegate { Nativo.SHEmptyRecycleBin(h, null, 1); Dispatcher.BeginInvoke(new Action(delegate { Leer(false); })); });
        }

        void NuevaCarpeta()
        {
            if (EnPapelera) return;
            string r = Acciones.CarpetaNueva(ruta);
            if (r == null) return;
            refresco.Stop();
            Elem x = Elem.De(new DirectoryInfo(r));
            todos.Add(x);
            lista.Sel.Clear();
            lista.Sel.Add(x);
            Filtrar();
            lista.MostrarSel();
            Renombrar();
        }

        // Cambia el nombre en el sitio, con el texto ya seleccionado (sin la extensión).
        void Renombrar()
        {
            if (lista.Sel.Count != 1 || editando || EnPapelera) return;
            Elem e = lista.Sel.First();
            lista.MostrarSel();
            Rect r = lista.RectNombre(e);
            if (r.IsEmpty) return;
            editando = true;
            TextBox t = new TextBox
            {
                Text = e.Nombre, FontSize = 13, FontFamily = Estilo.Fuente, Background = Estilo.Fondo, Foreground = Estilo.Texto, BorderBrush = Estilo.Acento, BorderThickness = new Thickness(2),
                SelectionBrush = Estilo.Acento, CaretBrush = Estilo.Texto, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(2, 1, 2, 1),
                Margin = new Thickness(Math.Max(0, r.X - 5), r.Y - 4, 0, 0), Width = Math.Max(120, r.Width + 10), TextAlignment = lista.Cuadricula ? TextAlignment.Center : TextAlignment.Left
            };
            centro.Children.Add(t);
            Action<bool> fin = null;
            fin = delegate(bool guardar)
            {
                if (!editando) return;
                editando = false;
                centro.Children.Remove(t);
                lista.Focus();
                if (!guardar) return;
                string r2 = Acciones.Renombrar(e.Ruta, e.Carpeta, t.Text);
                if (r2 == null) return;
                porElegir = r2;
                Leer(true);
            };
            t.PreviewKeyDown += delegate(object s, KeyEventArgs k)
            {
                if (k.Key == Key.Enter) { k.Handled = true; fin(true); }
                else if (k.Key == Key.Escape) { k.Handled = true; fin(false); }
            };
            t.LostKeyboardFocus += delegate { fin(true); };
            t.Focus();
            int punto = e.Carpeta ? -1 : e.Nombre.LastIndexOf('.');
            t.Select(0, punto > 0 ? punto : e.Nombre.Length);
        }

        void MenuDe(Elem e)
        {
            List<Opcion> l = new List<Opcion>();
            if (EnPapelera)
            {
                if (e != null)
                {
                    l.Add(new Opcion { Texto = "Restaurar", Accion = Restaurar });
                    if (!string.IsNullOrEmpty(e.Origen)) l.Add(new Opcion { Texto = "Estaba en " + e.Origen });
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = "Eliminar para siempre…", Accion = delegate { Eliminar(true); } });
                }
                l.Add(new Opcion { Texto = "Vaciar papelera…", Accion = Vaciar });
            }
            else if (e != null)
            {
                l.Add(new Opcion { Texto = "Abrir", Accion = delegate { foreach (Elem x in lista.Sel.Take(15).ToList()) { Abrir(x); if (x.Carpeta) break; } } });
                if (e.Carpeta) l.Add(new Opcion { Texto = "Abrir en ventana nueva", Accion = delegate { new Archivos(e.Ruta).Mostrar(); } });
                else l.Add(new Opcion { Texto = "Abrir con…", Accion = delegate { Process.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + e.Ruta); } });
                l.Add(new Opcion { Texto = "Vista rápida", Accion = delegate { Rapida.Alternar(this, lista); } });
                l.Add(Opcion.Linea);
                l.Add(new Opcion { Texto = "Cortar", Accion = delegate { Copiar(true); } });
                l.Add(new Opcion { Texto = "Copiar", Accion = delegate { Copiar(false); } });
                l.Add(new Opcion { Texto = "Copiar ruta", Accion = delegate { try { Clipboard.SetText(string.Join("\r\n", Elegidas)); } catch { } } });
                l.Add(Opcion.Linea);
                if (lista.Sel.Count == 1) l.Add(new Opcion { Texto = "Cambiar nombre", Accion = Renombrar });
                l.Add(new Opcion { Texto = "Mover a la papelera", Accion = delegate { Eliminar(false); } });
                l.Add(Opcion.Linea);
                if (e.Carpeta) { string[] cs = lista.Sel.Where(x => x.Carpeta).Select(x => x.Ruta).ToArray(); l.Add(Opcion.Colores(Carpetas.De(e.Ruta), delegate(int i) { Carpetas.Poner(cs, i); })); l.Add(Opcion.Linea); }
                if (e.Carpeta) l.Add(new Opcion { Texto = "Agregar a favoritos", Accion = delegate
                {
                    if (Config.Actual.Favoritos == null) Config.Actual.Favoritos = new List<string>();
                    if (!Config.Actual.Favoritos.Contains(e.Ruta)) Config.Actual.Favoritos.Add(e.Ruta);
                    Config.Actual.Guardar();
                    Lateral();
                } });
                l.Add(new Opcion { Texto = "Mantener en el dock", Accion = delegate { Programa.Fijar(new Fijado { Nombre = e.Carpeta ? e.Nombre : System.IO.Path.GetFileNameWithoutExtension(e.Nombre), Ruta = e.Ruta, Destino = Aplicaciones.DestinoDe(e.Ruta) }); } });
                l.Add(new Opcion { Texto = "Información", Accion = delegate { Informacion.Mostrar(e.Ruta); } });
                l.Add(new Opcion { Texto = "Más opciones de Windows…", Accion = delegate { MenuNativo.Mostrar(Handle, Elegidas); } });
            }
            else
            {
                bool hay = false;
                try { hay = Clipboard.ContainsFileDropList(); } catch { }
                l.Add(new Opcion { Texto = "Nueva carpeta", Accion = NuevaCarpeta });
                if (hay) l.Add(new Opcion { Texto = "Pegar", Accion = Pegar });
                l.Add(Opcion.Linea);
                foreach (string k in new[] { "nombre", "fecha", "tamaño" })
                {
                    string q = k;
                    l.Add(new Opcion { Texto = "Ordenar por " + k, Marcada = orden == k, Accion = delegate { orden = q; descendente = q != "nombre"; Cabecera(); Filtrar(); } });
                }
                l.Add(new Opcion { Texto = "Mostrar ocultos", Marcada = ocultos, Accion = delegate { ocultos = !ocultos; Leer(true); } });
                l.Add(Opcion.Linea);
                l.Add(new Opcion { Texto = "Abrir terminal aquí", Accion = delegate { Process.Start(new ProcessStartInfo("powershell.exe", "-NoExit") { WorkingDirectory = ruta }); } });
                l.Add(new Opcion { Texto = "Abrir en el Explorador de Windows", Accion = delegate { Process.Start("explorer.exe", "\"" + ruta + "\""); } });
                l.Add(new Opcion { Texto = "Información", Accion = delegate { Informacion.Mostrar(ruta); } });
            }
            POINT p;
            Nativo.GetCursorPos(out p);
            Menu.Mostrar(l, p.X, p.Y, false);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, may = (Keyboard.Modifiers & ModifierKeys.Shift) != 0, alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            Key k = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;
            if (ctrl && k == Key.F) { buscar.Focus(); buscar.SelectAll(); return; }
            if (ctrl && k == Key.W) { Close(); return; }
            if ((ctrl && k == Key.L) || (alt && k == Key.D)) { EditarRuta(); return; }
            if (alt && k == Key.Left) { Volver(atras, adelante); return; }
            if (alt && k == Key.Right) { Volver(adelante, atras); return; }
            if (alt && k == Key.Up) { Subir(); return; }
            if (Keyboard.FocusedElement is TextBox) { e.Handled = false; return; } // escribiendo
            if (ctrl && may && k == Key.N) NuevaCarpeta();
            else if (ctrl && k == Key.N) new Archivos(ruta).Mostrar();
            else if (ctrl && k == Key.C) Copiar(false);
            else if (ctrl && k == Key.X) Copiar(true);
            else if (ctrl && k == Key.V) Pegar();
            else if (ctrl && k == Key.H) { ocultos = !ocultos; Leer(true); }
            else if (ctrl && k == Key.D1) Vista(true);
            else if (ctrl && k == Key.D2) Vista(false);
            else if (k == Key.F2) Renombrar();
            else if (k == Key.F5) Leer(true);
            else if (k == Key.Delete) Eliminar(may);
            else if (k == Key.Back) Subir();
            else if (k == Key.Space) Rapida.Alternar(this, lista);
            else if (alt && k == Key.Enter && lista.Sel.Count > 0) Informacion.Mostrar(lista.Sel.First().Ruta);
            else e.Handled = lista.Tecla(k, ctrl, may);
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.ChangedButton == MouseButton.XButton1) Volver(atras, adelante);
            else if (e.ChangedButton == MouseButton.XButton2) Volver(adelante, atras);
        }
    }

    // Vista rápida con la barra espaciadora.
    class Rapida : VentanaBase
    {
        static Rapida abierta;
        readonly ListaArchivos lista;
        readonly Window madre;
        bool cerrando;

        public static void Alternar(Window madre, ListaArchivos l)
        {
            if (abierta != null) { abierta.Cerrar(); return; }
            if (l.Sel.Count == 0) return;
            abierta = new Rapida(madre, l);
            abierta.Mostrar();
            abierta.Show();
            abierta.Activate();
        }

        Rapida(Window m, ListaArchivos l) : base(false, true)
        {
            madre = m;
            lista = l;
            Owner = m;
            Width = 860 + 2 * Estilo.SOMBRA; Height = 640 + 2 * Estilo.SOMBRA;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        void Mostrar()
        {
            if (lista.Sel.Count == 0) { Cerrar(); return; }
            Elem e = lista.Sel.First();
            DockPanel d = new DockPanel();
            DockPanel cab = new DockPanel { Margin = new Thickness(6, 0, 6, 12), Background = Brushes.Transparent };
            cab.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { if (a.ButtonState == MouseButtonState.Pressed) DragMove(); };
            Border ab = new Border { Child = Estilo.Boton(Estilo.Txt("Abrir", 13, Brushes.White, true), new Thickness(14, 5, 14, 6), 8, delegate { Cerrar(); Aplicaciones.Abrir(null, e.Ruta, false); }), Background = Estilo.Acento, CornerRadius = new CornerRadius(8) };
            DockPanel.SetDock(ab, System.Windows.Controls.Dock.Right);
            cab.Children.Add(ab);
            StackPanel t = new StackPanel();
            t.Children.Add(Estilo.Txt(e.Nombre, 15, Estilo.Texto, true));
            t.Children.Add(Estilo.Txt((e.Carpeta ? "Carpeta" : e.Peso) + " · " + Textos.Fecha(e.Fecha) + " " + e.Fecha.Year + ", " + Textos.Hora(e.Fecha), 12, Estilo.Suave, false));
            cab.Children.Add(t);
            DockPanel.SetDock(cab, System.Windows.Controls.Dock.Top);
            d.Children.Add(cab);

            Grid g = new Grid();
            Image im = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
            g.Children.Add(im);
            string ext = System.IO.Path.GetExtension(e.Nombre).ToLowerInvariant();
            if (!e.Carpeta && ListaArchivos.EsTexto(ext) && e.Tam < 4000000)
            {
                TextBox tx = new TextBox
                {
                    IsReadOnly = true, Background = Estilo.Campo, Foreground = Estilo.Texto, BorderThickness = new Thickness(0), FontFamily = new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono"), FontSize = 12.5,
                    Padding = new Thickness(12), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap, Focusable = false
                };
                try { using (StreamReader r = new StreamReader(new FileStream(e.Ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), System.Text.Encoding.Default, true)) { char[] b = new char[200000]; int n = r.ReadBlock(b, 0, b.Length); tx.Text = new string(b, 0, n); } }
                catch (Exception x) { tx.Text = x.Message; }
                g.Children.Add(tx);
            }
            else
                // Windows genera la imagen: fotos, PDF, video, planos… según lo que haya instalado.
                Iconos.PedirArchivo(e.Carpeta ? Carpetas.Icono(e.Ruta) : e.Ruta, e.Carpeta ? Carpetas.Icono(e.Ruta) : "grande" + e.Ruta + e.Fecha.Ticks, e.Carpeta ? 256 : 1024, true, delegate(ImageSource s) { im.Source = s; });
            d.Children.Add(g);
            FrameworkElement c = Estilo.Cristal(d, 16, new Thickness(16, 14, 16, 16), Estilo.Fondo);
            Content = c;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            e.Handled = true;
            if (e.Key == Key.Space || e.Key == Key.Escape) Cerrar();
            else if (e.Key == Key.Enter) { string r = lista.Sel.Count > 0 ? lista.Sel.First().Ruta : null; Cerrar(); if (r != null) Aplicaciones.Abrir(null, r, false); }
            else if (lista.Tecla(e.Key, false, false)) Mostrar();
        }

        protected override void OnDeactivated(EventArgs e) { base.OnDeactivated(e); Cerrar(); }

        void Cerrar()
        {
            if (cerrando) return;
            cerrando = true;
            abierta = null;
            Close();
            madre.Activate();
            lista.Focus();
        }
    }

    // ---------------- Lista dibujada a mano ----------------
    class ListaArchivos : FrameworkElement
    {
        public const double FECHA = 170, TAM = 100;
        const double FILA = 34, CW = 118, CH = 122;
        public List<Elem> Items = new List<Elem>();
        public readonly HashSet<Elem> Sel = new HashSet<Elem>();
        public HashSet<string> Cortados = new HashSet<string>();
        public bool Cuadricula;
        public string Aviso = "";
        public event Action<Elem> Abrir, MenuPedido;
        public event Action CambioSel;
        public event Action<string, string[], DragDropEffects> Soltado;
        double desp, meta;
        bool animando, pulsado, banda, pendienteSolo;
        int foco = -1, ancla = -1, encima = -1, destino = -1;
        Point inicio, ahora;
        string tecleado = "";
        DateTime ultimaTecla;
        readonly double dpi = Nativo.EscalaMayor();

        public ListaArchivos()
        {
            Focusable = true;
            FocusVisualStyle = null;
            AllowDrop = true;
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        public void Retema() { foreach (Elem e in Items) e.ClaveTexto = null; InvalidateVisual(); }

        public void Poner(List<Elem> l)
        {
            Items = l;
            HashSet<Elem> hay = new HashSet<Elem>(l);
            Sel.RemoveWhere(e => !hay.Contains(e));
            foco = Sel.Count > 0 ? l.IndexOf(Sel.First()) : -1;
            encima = destino = -1;
            Ajustar();
            InvalidateVisual();
            Avisar();
        }

        void Avisar() { if (CambioSel != null) CambioSel(); }

        // ---- Geometría ----
        int Columnas { get { return Math.Max(1, (int)((ActualWidth - 20) / CW)); } }
        double AnchoCelda { get { return Cuadricula ? (ActualWidth - 20) / Columnas : ActualWidth; } }
        double AltoTotal { get { return Cuadricula ? Math.Ceiling(Items.Count / (double)Columnas) * CH + 20 : Items.Count * FILA + 8; } }

        Rect RectDe(int i)
        {
            if (!Cuadricula) return new Rect(0, 4 + i * FILA - desp, ActualWidth, FILA);
            int c = Columnas;
            return new Rect(10 + i % c * AnchoCelda, 10 + i / c * CH - desp, AnchoCelda, CH);
        }

        int En(Point p)
        {
            if (p.Y < 0 || p.Y > ActualHeight) return -1;
            int i;
            if (!Cuadricula) i = (int)Math.Floor((p.Y + desp - 4) / FILA);
            else
            {
                int c = (int)Math.Floor((p.X - 10) / AnchoCelda);
                if (c < 0 || c >= Columnas) return -1;
                i = (int)Math.Floor((p.Y + desp - 10) / CH) * Columnas + c;
                if (i >= 0 && i < Items.Count)
                {
                    Rect r = RectDe(i);
                    if (Math.Abs(p.X - (r.X + r.Width / 2)) > 50 || p.Y > r.Bottom - 6) return -1; // el aire entre iconos es "vacío"
                }
            }
            return i >= 0 && i < Items.Count ? i : -1;
        }

        public Rect RectNombre(Elem e)
        {
            int i = Items.IndexOf(e);
            if (i < 0) return Rect.Empty;
            Rect r = RectDe(i);
            return Cuadricula ? new Rect(r.X + 4, r.Y + 80, r.Width - 8, 20) : new Rect(50, r.Y + 7, Math.Min(360, ActualWidth - FECHA - TAM - 60), 20);
        }

        // ---- Desplazamiento suave ----
        void Ajustar()
        {
            double max = Math.Max(0, AltoTotal - ActualHeight);
            meta = Math.Max(0, Math.Min(max, meta));
            if (!animando) desp = meta;
        }

        public void AlInicio() { meta = desp = 0; InvalidateVisual(); }

        void Animar()
        {
            Ajustar();
            if (animando) return;
            animando = true;
            antes = TimeSpan.Zero;
            CompositionTarget.Rendering += Cuadro;
        }

        TimeSpan antes;
        void Cuadro(object s, EventArgs a)
        {
            TimeSpan t = ((RenderingEventArgs)a).RenderingTime;
            if (t == antes) return;
            double dt = antes == TimeSpan.Zero ? .016 : Math.Min(.05, (t - antes).TotalSeconds); // igual de rápido a 60 o a 144 Hz
            antes = t;
            desp = meta + (desp - meta) * Math.Exp(-18 * dt);
            if (Math.Abs(meta - desp) < .5) { desp = meta; animando = false; CompositionTarget.Rendering -= Cuadro; }
            InvalidateVisual();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e) { meta -= e.Delta * (Cuadricula ? .9 : .8); Animar(); e.Handled = true; }
        protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); foreach (Elem e in Items) e.ClaveTexto = null; Ajustar(); InvalidateVisual(); }

        void Ver(int i)
        {
            if (i < 0) return;
            Rect r = RectDe(i);
            double y = r.Y + desp;
            if (y < meta) meta = y - 6;
            else if (y + r.Height > meta + ActualHeight) meta = y + r.Height - ActualHeight + 6;
            Animar();
        }

        public void MostrarSel() { if (Sel.Count == 0) return; foco = Items.IndexOf(Sel.First()); ancla = foco; Ver(foco); desp = meta; InvalidateVisual(); }
        public void Primero() { if (Items.Count > 0 && Sel.Count == 0) Elegir(0, false, false); }

        // ---- Dibujo ----
        static FormattedText Formato(string s, double tam, Brush b, double ancho, int lineas, TextAlignment al)
        {
#pragma warning disable 618
            FormattedText t = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Estilo.Fuente, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), tam, b);
#pragma warning restore 618
            t.MaxTextWidth = Math.Max(10, ancho);
            t.MaxLineCount = lineas;
            t.Trimming = TextTrimming.CharacterEllipsis;
            t.TextAlignment = al;
            return t;
        }

        static readonly HashSet<string> conMiniatura = new HashSet<string> { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".tif", ".tiff", ".svg", ".pdf", ".mp4", ".mov", ".avi", ".mkv", ".dwg", ".psd" };
        static readonly HashSet<string> propio = new HashSet<string> { ".exe", ".lnk", ".ico", ".url", ".appref-ms", ".scr", ".cur" };
        static readonly HashSet<string> texto = new HashSet<string> { ".txt", ".md", ".log", ".json", ".xml", ".csv", ".py", ".pyw", ".cs", ".js", ".ts", ".html", ".css", ".ini", ".cfg", ".bat", ".ps1", ".yml", ".yaml", ".sql", ".c", ".cpp", ".h", ".java", ".sh", ".toml" };
        public static bool EsTexto(string ext) { return texto.Contains(ext); }

        void PedirIcono(Elem e)
        {
            if (e.Pedido) return;
            e.Pedido = true;
            string ext = e.Carpeta ? "" : System.IO.Path.GetExtension(e.Nombre).ToLowerInvariant();
            bool mini = Cuadricula && conMiniatura.Contains(ext);
            // Un icono por tipo de archivo: mil documentos comparten la misma imagen.
            string clave = mini ? e.Ruta + e.Fecha.Ticks : e.Carpeta || propio.Contains(ext) || ext.Length == 0 ? e.Ruta : "tipo" + ext;
            Iconos.PedirArchivo(e.Carpeta ? Carpetas.Icono(e.Ruta) : e.Ruta, e.Carpeta ? Carpetas.Icono(e.Ruta) : clave, (int)((Cuadricula ? 64 : 22) * dpi), mini, delegate(ImageSource s) { e.Icono = s; InvalidateVisual(); });
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (Items.Count == 0)
            {
                FormattedText v = Formato(Aviso, 16, Estilo.Tenue, ActualWidth, 1, TextAlignment.Left);
                d.DrawText(v, new Point((ActualWidth - v.Width) / 2, ActualHeight / 2 - 12));
                return;
            }
            int cols = Cuadricula ? Columnas : 1;
            double alto = Cuadricula ? CH : FILA;
            int a = Math.Max(0, (int)Math.Floor((desp - 10) / alto)) * cols, b = Math.Min(Items.Count, ((int)Math.Ceiling((desp + ActualHeight) / alto) + 1) * cols);
            for (int i = a; i < b; i++)
            {
                Elem e = Items[i];
                PedirIcono(e);
                Rect r = RectDe(i);
                bool sel = Sel.Contains(e), gris = Cortados.Contains(e.Ruta) || e.Oculto;
                if (gris) d.PushOpacity(.5);
                if (Cuadricula) Celda(d, e, r, sel, i);
                else Renglon(d, e, r, sel, i);
                if (gris) d.Pop();
            }
            if (banda)
            {
                Rect q = new Rect(inicio, ahora);
                Color c = Estilo.ColorAcento;
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(46, c.R, c.G, c.B)), new Pen(Estilo.Acento, 1), q, 3, 3);
            }
            double total = AltoTotal;
            if (total > ActualHeight + 1) // barra fina
            {
                double h = Math.Max(36, ActualHeight * ActualHeight / total), y = (ActualHeight - h) * desp / (total - ActualHeight);
                d.DrawRoundedRectangle(Estilo.Tenue, null, new Rect(ActualWidth - 8, y + 2, 5, h - 4), 2.5, 2.5);
            }
        }

        void Celda(DrawingContext d, Elem e, Rect r, bool sel, int i)
        {
            double cx = r.X + r.Width / 2;
            if (destino == i) d.DrawRoundedRectangle(Estilo.Seleccion, null, new Rect(cx - 42, r.Y + 2, 84, 76), 12, 12);
            else if (sel) d.DrawRoundedRectangle(Estilo.Presionado, null, new Rect(cx - 42, r.Y + 2, 84, 76), 12, 12);
            else if (encima == i) d.DrawRoundedRectangle(Estilo.Encima, null, new Rect(cx - 42, r.Y + 2, 84, 76), 12, 12);
            if (e.Icono != null)
            {
                double k = 64 / Math.Max(e.Icono.Width, e.Icono.Height), w = e.Icono.Width * k, h = e.Icono.Height * k;
                d.DrawImage(e.Icono, new Rect(cx - w / 2, r.Y + 8 + (64 - h) / 2, w, h));
            }
            string ck = (sel ? "s" : "n") + (int)r.Width;
            if (e.ClaveTexto != ck) { e.Texto = Formato(e.Nombre, 12.5, sel ? Brushes.White : Estilo.Texto, r.Width - 14, 2, TextAlignment.Center); e.ClaveTexto = ck; }
            if (sel)
            {
                double w = Math.Min(r.Width - 6, e.Texto.Width + 14);
                d.DrawRoundedRectangle(Estilo.Seleccion, null, new Rect(cx - w / 2, r.Y + 81, w, e.Texto.Height + 4), 6, 6);
            }
            d.DrawText(e.Texto, new Point(r.X + 7, r.Y + 83));
        }

        void Renglon(DrawingContext d, Elem e, Rect r, bool sel, int i)
        {
            Rect f = new Rect(8, r.Y + .5, Math.Max(0, r.Width - 20), FILA - 1);
            if (sel || destino == i) d.DrawRoundedRectangle(Estilo.Seleccion, null, f, 7, 7);
            else if (encima == i) d.DrawRoundedRectangle(Estilo.Encima, null, f, 7, 7);
            else if (i % 2 == 1) d.DrawRoundedRectangle(Estilo.Fila, null, f, 7, 7);
            if (e.Icono != null) d.DrawImage(e.Icono, new Rect(18, r.Y + 6, 22, 22));
            Brush b = sel ? Brushes.White : Estilo.Texto, s = sel ? Brushes.White : Estilo.Suave;
            string ck = (sel ? "S" : "N") + (int)r.Width;
            if (e.ClaveTexto != ck) { e.Texto = Formato(e.Nombre, 13.5, b, r.Width - FECHA - TAM - 62, 1, TextAlignment.Left); e.ClaveTexto = ck; }
            d.DrawText(e.Texto, new Point(50, r.Y + (FILA - e.Texto.Height) / 2));
            FormattedText t = Formato(Textos.Fecha(e.Fecha) + " " + e.Fecha.Year + ", " + Textos.Hora(e.Fecha), 12.5, s, FECHA - 8, 1, TextAlignment.Left);
            d.DrawText(t, new Point(r.Width - FECHA - TAM, r.Y + (FILA - t.Height) / 2));
            FormattedText p = Formato(e.Peso, 12.5, s, TAM - 22, 1, TextAlignment.Left);
            d.DrawText(p, new Point(r.Width - 22 - p.Width, r.Y + (FILA - p.Height) / 2));
        }

        // ---- Selección ----
        void Elegir(int i, bool ctrl, bool may)
        {
            if (may && ancla >= 0)
            {
                if (!ctrl) Sel.Clear();
                for (int k = Math.Min(ancla, i); k <= Math.Max(ancla, i) && k < Items.Count; k++) Sel.Add(Items[k]);
            }
            else if (ctrl) { if (!Sel.Remove(Items[i])) Sel.Add(Items[i]); ancla = i; }
            else { Sel.Clear(); Sel.Add(Items[i]); ancla = i; }
            foco = i;
            InvalidateVisual();
            Avisar();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            e.Handled = true;
            inicio = ahora = e.GetPosition(this);
            int i = En(inicio);
            if (e.ClickCount == 2) { if (i >= 0 && Abrir != null) Abrir(Items[i]); return; }
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, may = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            pulsado = true;
            pendienteSolo = false;
            if (i < 0) { if (!ctrl && !may) { Sel.Clear(); Avisar(); } banda = true; CaptureMouse(); InvalidateVisual(); return; }
            // Si ya estaba elegido, se espera: quizá se quiere arrastrar todo el grupo.
            if (Sel.Contains(Items[i]) && !ctrl && !may) pendienteSolo = true;
            else Elegir(i, ctrl, may);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (banda)
            {
                ahora = p;
                Rect q = new Rect(inicio, ahora);
                Sel.Clear();
                for (int i = 0; i < Items.Count; i++)
                {
                    Rect r = RectDe(i);
                    if (Cuadricula) r = new Rect(r.X + r.Width / 2 - 40, r.Y + 6, 80, 92);
                    if (r.IntersectsWith(q)) Sel.Add(Items[i]);
                }
                Avisar();
                InvalidateVisual();
                return;
            }
            if (pulsado && e.LeftButton == MouseButtonState.Pressed && (p - inicio).Length > 6 && Sel.Count > 0 && Sel.First().Pidl == IntPtr.Zero)
            {
                pulsado = pendienteSolo = false;
                StringCollection c = new StringCollection();
                c.AddRange(Sel.Select(x => x.Ruta).ToArray());
                DataObject d = new DataObject();
                d.SetFileDropList(c);
                DragDrop.DoDragDrop(this, d, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                return;
            }
            int k = En(p);
            if (k != encima) { encima = k; InvalidateVisual(); }
        }

        protected override void OnMouseLeave(MouseEventArgs e) { if (encima >= 0) { encima = -1; InvalidateVisual(); } }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (banda) { banda = false; ReleaseMouseCapture(); InvalidateVisual(); }
            else if (pendienteSolo && pulsado) { int i = En(e.GetPosition(this)); if (i >= 0) Elegir(i, false, false); }
            pulsado = false;
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            Focus();
            int i = En(e.GetPosition(this));
            if (i >= 0 && !Sel.Contains(Items[i])) Elegir(i, false, false);
            if (i < 0) { Sel.Clear(); Avisar(); InvalidateVisual(); }
            if (MenuPedido != null) MenuPedido(i >= 0 ? Items[i] : null);
        }

        public bool Tecla(Key k, bool ctrl, bool may)
        {
            int c = Cuadricula ? Columnas : 1, n = Items.Count;
            if (n == 0) return false;
            if (ctrl && k == Key.A) { Sel.Clear(); foreach (Elem e in Items) Sel.Add(e); Avisar(); InvalidateVisual(); return true; }
            int i = foco;
            switch (k)
            {
                case Key.Down: i += foco < 0 ? 1 : c; break;
                case Key.Up: i -= c; break;
                case Key.Right: if (!Cuadricula) return false; i++; break;
                case Key.Left: if (!Cuadricula) return false; i--; break;
                case Key.Home: i = 0; break;
                case Key.End: i = n - 1; break;
                case Key.PageDown: i += c * (int)(ActualHeight / (Cuadricula ? CH : FILA)); break;
                case Key.PageUp: i -= c * (int)(ActualHeight / (Cuadricula ? CH : FILA)); break;
                case Key.Enter: if (Sel.Count > 0 && Abrir != null) Abrir(Sel.First()); return true;
                case Key.Escape: Sel.Clear(); Avisar(); InvalidateVisual(); return true;
                default: return false;
            }
            i = Math.Max(0, Math.Min(n - 1, i));
            Elegir(i, false, may);
            Ver(i);
            return true;
        }

        // Escribir salta al primer nombre que empiece así.
        protected override void OnTextInput(TextCompositionEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
            if ((DateTime.Now - ultimaTecla).TotalSeconds > 1) tecleado = "";
            ultimaTecla = DateTime.Now;
            tecleado += Aplicaciones.Normalizar(e.Text);
            int i = Items.FindIndex(x => Aplicaciones.Normalizar(x.Nombre).StartsWith(tecleado, StringComparison.Ordinal));
            if (i >= 0) { Elegir(i, false, false); Ver(i); }
        }

        // ---- Soltar ----
        public static DragDropEffects Efecto(DragEventArgs e, string destino)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None;
            string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
            bool mismoDisco = fs != null && fs.Length > 0 && destino != null && string.Equals(System.IO.Path.GetPathRoot(fs[0]), System.IO.Path.GetPathRoot(destino), StringComparison.OrdinalIgnoreCase);
            bool copiar = (e.KeyStates & DragDropKeyStates.ControlKey) != 0 || (!mismoDisco && (e.KeyStates & DragDropKeyStates.ShiftKey) == 0);
            DragDropEffects r = copiar ? DragDropEffects.Copy : DragDropEffects.Move;
            return (e.AllowedEffects & r) != 0 ? r : e.AllowedEffects & DragDropEffects.Copy;
        }

        string Carpeta(int i) { return i >= 0 && Items[i].Carpeta && !Sel.Contains(Items[i]) ? Items[i].Ruta : null; }
        string Aqui { get { return Items.Count > 0 ? System.IO.Path.GetDirectoryName(Items[0].Ruta) : null; } }

        protected override void OnDragOver(DragEventArgs e)
        {
            e.Handled = true;
            int i = En(e.GetPosition(this));
            string c = Carpeta(i);
            int n = c != null ? i : -1;
            if (n != destino) { destino = n; InvalidateVisual(); }
            e.Effects = Efecto(e, c ?? Aqui);
        }

        protected override void OnDragLeave(DragEventArgs e) { destino = -1; InvalidateVisual(); }

        protected override void OnDrop(DragEventArgs e)
        {
            e.Handled = true;
            string c = Carpeta(En(e.GetPosition(this)));
            destino = -1;
            InvalidateVisual();
            if (Soltado != null) Soltado(c, e.Data.GetData(DataFormats.FileDrop) as string[], Efecto(e, c ?? Aqui));
        }
    }

    // El menú de siempre de Windows, con lo que agregan 7-Zip, antivirus, CAD, etc.
    static class MenuNativo
    {
        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder
        {
            void ParseDisplayName_(); void EnumObjects_(); void BindToObject_(); void BindToStorage_(); void CompareIDs_(); void CreateViewObject_(); void GetAttributesOf_();
            [PreserveSig] int GetUIObjectOf(IntPtr h, uint n, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] ids, ref Guid iid, IntPtr res, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu2
        {
            [PreserveSig] int QueryContextMenu(IntPtr menu, uint i, uint primero, uint ultimo, uint f);
            [PreserveSig] int InvokeCommand(ref INVOCAR c);
            [PreserveSig] int GetCommandString(IntPtr id, uint t, IntPtr r, IntPtr s, uint n);
            [PreserveSig] int HandleMenuMsg(uint m, IntPtr w, IntPtr l);
        }

        [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu
        {
            [PreserveSig] int QueryContextMenu(IntPtr menu, uint i, uint primero, uint ultimo, uint f);
            [PreserveSig] int InvokeCommand(ref INVOCAR c);
            [PreserveSig] int GetCommandString(IntPtr id, uint t, IntPtr r, IntPtr s, uint n);
        }

        [StructLayout(LayoutKind.Sequential)] struct INVOCAR { public int cb, mascara; public IntPtr h, verbo, par, dir; public int mostrar, tecla; public IntPtr icono; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct EJECUTAR
        {
            public int cb; public uint mascara; public IntPtr h;
            [MarshalAs(UnmanagedType.LPWStr)] public string verbo, archivo, par, dir;
            public int mostrar; public IntPtr inst, lista; [MarshalAs(UnmanagedType.LPWStr)] public string clase; public IntPtr kClase; public uint tecla; public IntPtr icono, proceso;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string n, IntPtr bc, out IntPtr pidl, uint i, out uint o);
        [DllImport("shell32.dll")] static extern int SHBindToParent(IntPtr pidl, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellFolder f, out IntPtr ultimo);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool ShellExecuteEx(ref EJECUTAR e);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr h);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr m, uint f, int x, int y, IntPtr h, IntPtr p);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHObjectProperties(IntPtr h, uint tipo, string objeto, string pagina);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        // Con algunas carpetas (la del usuario, por ejemplo) Windows rechaza la primera vía, así
        // que se prueban otras: la función propia de propiedades y, si no, se le pide al explorador.
        public static void Propiedades(string ruta)
        {
            EJECUTAR e = new EJECUTAR();
            e.cb = Marshal.SizeOf(typeof(EJECUTAR));
            e.mascara = 0xC | 0x400; // por lista de identificadores, sin avisos de error de Windows
            e.verbo = "properties";
            e.archivo = ruta;
            e.mostrar = 5;
            if (ShellExecuteEx(ref e)) return;
            if (SHObjectProperties(IntPtr.Zero, 2, ruta, null)) return;
            try { PorExplorador(ruta); }
            catch (Exception x)
            {
                Registro.Escribir("Propiedades de " + ruta, x);
                Dialogo.Preguntar("No se pudieron abrir las propiedades", "Windows no deja abrir las propiedades avanzadas de este elemento desde aquí.", "Entendido", null);
            }
        }

        static object Llamar(object o, string n, BindingFlags f, params object[] a) { return o.GetType().InvokeMember(n, f, null, o, a); }

        // El escritorio de Windows sigue vivo debajo: su proceso abre la ventana en nuestro lugar.
        static void PorExplorador(string ruta)
        {
            object vs = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
            object[] a = { 0, Type.Missing, 8, 0, 1 };
            ParameterModifier m = new ParameterModifier(5);
            m[0] = m[1] = m[3] = true;
            object w = vs.GetType().InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, vs, a, new[] { m }, null, null);
            if (w == null) throw new InvalidOperationException("El explorador no responde");
            object sh = Llamar(Llamar(w, "Document", BindingFlags.GetProperty), "Application", BindingFlags.GetProperty);
            string padre = Path.GetDirectoryName(ruta.TrimEnd('\\'));
            object el;
            if (string.IsNullOrEmpty(padre)) el = Llamar(Llamar(sh, "NameSpace", BindingFlags.InvokeMethod, ruta), "Self", BindingFlags.GetProperty);
            else el = Llamar(Llamar(sh, "NameSpace", BindingFlags.InvokeMethod, padre), "ParseName", BindingFlags.InvokeMethod, Path.GetFileName(ruta.TrimEnd('\\')));
            if (el == null) throw new FileNotFoundException(ruta);
            AllowSetForegroundWindow(-1);
            Llamar(el, "InvokeVerb", BindingFlags.InvokeMethod, "properties");
        }

        // Ejecuta una orden del shell ("undelete") sobre un elemento.
        public static bool Orden(IntPtr h, IntPtr pidl, string verbo)
        {
            if (pidl == IntPtr.Zero) return false;
            IntPtr menu = CreatePopupMenu(), v = Marshal.StringToHGlobalAnsi(verbo);
            try
            {
                Guid iSf = typeof(IShellFolder).GUID, iCm = typeof(IContextMenu).GUID;
                IShellFolder f;
                IntPtr u;
                object cm;
                if (SHBindToParent(pidl, ref iSf, out f, out u) != 0 || f.GetUIObjectOf(h, 1, new[] { u }, ref iCm, IntPtr.Zero, out cm) != 0) return false;
                IContextMenu c = (IContextMenu)cm;
                c.QueryContextMenu(menu, 0, 1, 0x7FFF, 0);
                INVOCAR i = new INVOCAR();
                i.cb = Marshal.SizeOf(typeof(INVOCAR));
                i.h = h;
                i.verbo = v;
                i.mostrar = 1;
                return c.InvokeCommand(ref i) == 0;
            }
            catch (Exception e) { Registro.Escribir("Orden " + verbo, e); return false; }
            finally { DestroyMenu(menu); Marshal.FreeHGlobal(v); }
        }

        public static void Mostrar(IntPtr h, string[] rutas)
        {
            List<IntPtr> pidls = new List<IntPtr>();
            IntPtr menu = IntPtr.Zero;
            System.Windows.Interop.HwndSource src = System.Windows.Interop.HwndSource.FromHwnd(h);
            System.Windows.Interop.HwndSourceHook gancho = null;
            try
            {
                Guid iSf = typeof(IShellFolder).GUID, iCm = typeof(IContextMenu).GUID;
                IShellFolder padre = null;
                List<IntPtr> hijos = new List<IntPtr>();
                foreach (string r in rutas)
                {
                    IntPtr p, u;
                    uint o;
                    if (SHParseDisplayName(r, IntPtr.Zero, out p, 0, out o) != 0) continue;
                    pidls.Add(p);
                    IShellFolder f;
                    if (SHBindToParent(p, ref iSf, out f, out u) != 0) continue;
                    if (padre == null) padre = f;
                    hijos.Add(u);
                }
                if (padre == null) return;
                object cm;
                if (padre.GetUIObjectOf(h, (uint)hijos.Count, hijos.ToArray(), ref iCm, IntPtr.Zero, out cm) != 0) return;
                IContextMenu c = (IContextMenu)cm;
                IContextMenu2 c2 = cm as IContextMenu2; // dibuja los submenús con iconos, si lo tiene
                menu = CreatePopupMenu();
                c.QueryContextMenu(menu, 0, 1, 0x7FFF, 0x100); // con opciones extendidas
                gancho = delegate(IntPtr hw, int m, IntPtr w, IntPtr l, ref bool listo)
                {
                    if (c2 != null && (m == 0x117 || m == 0x2B || m == 0x2C)) { c2.HandleMenuMsg((uint)m, w, l); listo = m != 0x117; return listo ? new IntPtr(1) : IntPtr.Zero; }
                    return IntPtr.Zero;
                };
                src.AddHook(gancho);
                POINT pt;
                Nativo.GetCursorPos(out pt);
                Nativo.TraerAlFrente(h); // Windows cierra el menú si su dueño no tiene el foco
                int id = TrackPopupMenuEx(menu, 0x100, pt.X, pt.Y, h, IntPtr.Zero);
                if (id > 0)
                {
                    INVOCAR v = new INVOCAR();
                    v.cb = Marshal.SizeOf(typeof(INVOCAR));
                    v.h = h;
                    v.verbo = new IntPtr(id - 1);
                    v.mostrar = 1;
                    c.InvokeCommand(ref v);
                }
            }
            catch (Exception e) { Registro.Escribir("Menú de Windows", e); }
            finally
            {
                if (gancho != null) src.RemoveHook(gancho);
                if (menu != IntPtr.Zero) DestroyMenu(menu);
                foreach (IntPtr p in pidls) Marshal.FreeCoTaskMem(p);
            }
        }
    }
}
