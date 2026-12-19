// Lista de aplicaciones instaladas, iconos y búsqueda.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EscritorioDM
{
    class App
    {
        public string Nombre, Buscable, Id, Ruta, Destino;
        public string Clave { get { return Id ?? Ruta; } }
        public string RutaIcono { get { return Id != null && Id.StartsWith("dm:") ? Id : Id != null ? "shell:AppsFolder\\" + Id : Ruta; } }
    }

    static class Aplicaciones
    {
        static List<App> lista = new List<App>();
        static Dictionary<string, App> porId = new Dictionary<string, App>(), porDestino = new Dictionary<string, App>();
        public static List<App> Lista
        {
            get { return lista; }
            set
            {
                Dictionary<string, App> i = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase), d = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
                foreach (App a in value)
                {
                    if (a.Id != null && !i.ContainsKey(a.Id)) i[a.Id] = a;
                    if (a.Destino != null && !d.ContainsKey(a.Destino)) d[a.Destino] = a;
                }
                lista = value; porId = i; porDestino = d;
            }
        }
        public static event Action Cambio;
        static DateTime ultima = DateTime.MinValue;
        static int cargando;

        public static void Refrescar(bool forzar)
        {
            if (!forzar && (DateTime.Now - ultima).TotalMinutes < 2) return;
            if (Interlocked.Exchange(ref cargando, 1) == 1) return;
            Thread t = new Thread(delegate()
            {
                List<App> l = null;
                try { l = LeerCarpetaApps(); } catch (Exception e) { Registro.Escribir("Lista de apps", e); }
                try { if (l == null || l.Count == 0) l = LeerMenuInicio(); } catch (Exception e) { Registro.Escribir("Menú inicio", e); }
                ultima = DateTime.Now;
                Interlocked.Exchange(ref cargando, 0);
                if (l == null) return;
                l.Add(new App { Nombre = "Archivos", Buscable = "archivos explorador", Id = "dm:archivos" });
                l.Add(new App { Nombre = "Calendario", Buscable = "calendario eventos agenda festivos", Id = "dm:calendario" });
                l.Add(new App { Nombre = "Ajustes", Buscable = "ajustes del escritorio", Id = "dm:ajustes" });
                l = l.OrderBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
                Application app = Application.Current;
                if (app == null) return;
                app.Dispatcher.BeginInvoke(new Action(delegate
                {
                    bool igual = l.Count == Lista.Count && l.Zip(Lista, (a, b) => a.Clave == b.Clave).All(x => x);
                    if (igual) return;
                    Lista = l;
                    if (Cambio != null) Cambio();
                }));
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        // Carpeta virtual de Windows con todas las apps: de escritorio y de la Tienda.
        static List<App> LeerCarpetaApps()
        {
            List<App> l = new List<App>();
            foreach (Shell.IShellItem2 it in Shell.Enumerar("shell:AppsFolder"))
            {
                string id = Shell.Nombre(it, 0x80018001), nombre = Shell.Nombre(it, 0);
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(nombre) || id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                l.Add(new App { Nombre = nombre, Buscable = Normalizar(nombre), Id = id, Destino = Shell.Destino(it) });
            }
            return l;
        }

        static List<App> LeerMenuInicio()
        {
            List<App> l = new List<App>();
            HashSet<string> vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Environment.SpecialFolder f in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs })
            {
                string d = Environment.GetFolderPath(f);
                if (!Directory.Exists(d)) continue;
                foreach (string lnk in Directory.GetFiles(d, "*.lnk", SearchOption.AllDirectories))
                {
                    string n = Path.GetFileNameWithoutExtension(lnk);
                    if (vistos.Add(n)) l.Add(new App { Nombre = n, Buscable = Normalizar(n), Ruta = lnk, Destino = DestinoDe(lnk) });
                }
            }
            return l;
        }

        public static string DestinoDe(string ruta)
        {
            if (ruta == null) return null;
            if (!ruta.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return ruta;
            try
            {
                string t = Shell.DestinoLnk(ruta);
                return string.IsNullOrEmpty(t) ? null : t;
            }
            catch { return null; }
        }

        public static App PorId(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            App a;
            return porId.TryGetValue(id, out a) ? a : null;
        }

        public static App PorDestino(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null;
            App a;
            return porDestino.TryGetValue(exe, out a) ? a : null;
        }

        public static void Abrir(string id, string ruta, bool admin)
        {
            try
            {
                if (id != null && id.StartsWith("dm:")) { Programa.AbrirPropia(id, null); return; }
                if (id == null && ruta != null && Config.Actual.UsarArchivos && Directory.Exists(ruta)) { Programa.AbrirPropia("dm:archivos", ruta); return; }
                if (id != null && !admin) { Process.Start("explorer.exe", "shell:AppsFolder\\" + id); return; }
                ProcessStartInfo i = new ProcessStartInfo(ruta);
                i.UseShellExecute = true;
                if (admin) i.Verb = "runas";
                string d = null;
                try { d = Path.GetDirectoryName(ruta); } catch { }
                if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) i.WorkingDirectory = d;
                Process.Start(i);
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                if (e.NativeErrorCode == 1223) return; // el usuario canceló
                // En Windows 8.1 no están todas las páginas de Configuración: se abre el Panel de control.
                if (ruta != null && ruta.StartsWith("ms-settings:")) try { Process.Start("control.exe"); return; } catch { }
                Aviso(ruta ?? id, e);
            }
            catch (Exception e) { Aviso(ruta ?? id, e); }
        }

        static void Aviso(string que, Exception e)
        {
            Registro.Escribir("No se pudo abrir " + que, e);
            Dialogo.Preguntar("No se pudo abrir", que + "\n" + e.Message, "Entendido", null);
        }

        // ---- Búsqueda ----
        public static string Normalizar(string s)
        {
            StringBuilder b = new StringBuilder(s.Length);
            foreach (char c in s.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
            return b.ToString();
        }

        static int Puntaje(string n, string q)
        {
            if (n == q) return 1000;
            if (n.StartsWith(q, StringComparison.Ordinal)) return 800;
            string[] palabras = n.Split(new[] { ' ', '-', '.', '_', '(' }, StringSplitOptions.RemoveEmptyEntries);
            if (palabras.Any(p => p.StartsWith(q, StringComparison.Ordinal))) return 600;
            string iniciales = new string(palabras.Select(p => p[0]).ToArray());
            if (q.Length > 1 && iniciales.StartsWith(q, StringComparison.Ordinal)) return 500;
            if (n.Contains(q)) return 300;
            string[] partes = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length > 1 && partes.All(p => n.Contains(p))) return 250;
            return 0;
        }

        public static List<App> Buscar(string texto, int max)
        {
            string q = Normalizar(texto.Trim());
            if (q.Length == 0) return new List<App>();
            return Lista.Select(a => new { a, p = Puntaje(a.Buscable, q) })
                .Where(x => x.p > 0)
                .OrderByDescending(x => x.p + Math.Min(150, 10 * Config.Actual.UsosDe(x.a.Clave)))
                .ThenBy(x => x.a.Nombre.Length)
                .Take(max).Select(x => x.a).ToList();
        }

        // Índice de búsqueda de Windows: instantáneo y sin recorrer el disco.
        public static List<string> BuscarArchivos(string texto, int max)
        {
            List<string> l = new List<string>();
            string q = new string(texto.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.').ToArray()).Trim();
            if (q.Length < 2 || Type.GetType("Mono.Runtime") != null) return l;
            try
            {
                using (System.Data.OleDb.OleDbConnection cn = new System.Data.OleDb.OleDbConnection(
                    "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';"))
                {
                    cn.Open();
                    string sql = "SELECT TOP " + max + " System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:' AND CONTAINS(System.FileName, '\""
                        + q + "*\"') ORDER BY System.DateModified DESC";
                    using (System.Data.OleDb.OleDbCommand c = new System.Data.OleDb.OleDbCommand(sql, cn))
                    using (System.Data.OleDb.OleDbDataReader r = c.ExecuteReader())
                        while (r.Read())
                        {
                            string p = r[0] as string;
                            if (!string.IsNullOrEmpty(p)) l.Add(p);
                        }
                }
            }
            catch { } // el servicio de indexación puede estar apagado
            return l;
        }
    }

    // Carga iconos en un hilo aparte, para no frenar nunca la interfaz.
    static class Iconos
    {
        class Pedido { public string Ruta; public int Px; public string Clave; public bool Ficha, Mini, Crudo; public int Color; }

        // Las miniaturas del explorador se sueltan al pasar de 48 MB; los iconos de apps se quedan.
        static readonly Dictionary<string, ImageSource> apps = new Dictionary<string, ImageSource>(), archivos = new Dictionary<string, ImageSource>();
        static readonly Dictionary<string, DateTime> fallos = new Dictionary<string, DateTime>();
        static long peso;
        static readonly Dictionary<string, List<Action<ImageSource>>> esperando = new Dictionary<string, List<Action<ImageSource>>>();
        static readonly BlockingCollection<Pedido> cola = new BlockingCollection<Pedido>();
        static Thread hilo;

        public static void Pedir(string ruta, int px, Action<ImageSource> listo) { Pedir(ruta, ruta, px, false, false, listo); }

        // Para el explorador: sin ficha, con miniatura del contenido si se pide.
        public static void PedirArchivo(string ruta, string clave, int px, bool mini, Action<ImageSource> listo) { Pedir(ruta, clave, px, true, mini, listo); }

        // Llamar siempre desde el hilo de la interfaz.
        static void Pedir(string ruta, string clave, int px, bool crudo, bool mini, Action<ImageSource> listo)
        {
            if (string.IsNullOrEmpty(ruta)) return;
            bool ficha = !crudo && Config.Actual.IconosUniformes;
            string k = px + (ficha ? "|f" + Config.Actual.EstiloFicha + (Estilo.Oscuro ? "o|" : "c|") : mini ? "|m|" : "|") + clave;
            int color = crudo ? 0 : Carpetas.De(ruta);
            if (!crudo && color > 0) k += "|c" + color;
            if (ruta == "dm:calendario") k += DateTime.Today.DayOfYear;
            ImageSource img;
            Dictionary<string, ImageSource> cache = crudo ? archivos : apps;
            if (cache.TryGetValue(k, out img))
            {
                if (img != null) { listo(img); return; }
                // No hubo icono: quizá el programa aún se estaba instalando o abriendo. Se vuelve a probar al rato.
                DateTime fallo;
                if (fallos.TryGetValue(k, out fallo) && (DateTime.Now - fallo).TotalSeconds < 30) return;
            }
            List<Action<ImageSource>> l;
            if (esperando.TryGetValue(k, out l)) { l.Add(listo); return; }
            esperando[k] = new List<Action<ImageSource>> { listo };
            if (hilo == null)
            {
                hilo = new Thread(Trabajar);
                hilo.SetApartmentState(ApartmentState.STA);
                hilo.IsBackground = true;
                hilo.Priority = ThreadPriority.BelowNormal;
                hilo.Start();
            }
            cola.Add(new Pedido { Ruta = ruta, Px = px, Clave = k, Ficha = ficha, Mini = mini, Crudo = crudo, Color = color });
        }

        static void Trabajar()
        {
            foreach (Pedido p in cola.GetConsumingEnumerable())
            {
                ImageSource img = null;
                try { img = Hacer(p); } catch (Exception e) { Registro.Escribir("Icono de " + p.Ruta, e); }
                if (!Entregar(p, img)) return;
            }
        }

        static ImageSource Hacer(Pedido p)
        {
                ImageSource img = null;
                string ruta = p.Ruta;
                if (ruta.StartsWith("win:"))
                {
                    string[] partes = ruta.Substring(4).Split(new[] { '|' }, 2);
                    p.Ruta = partes[1];
                    // Sin icono en el ejecutable, se usa el que muestra la ventana.
                    if (!Nativo.TieneIcono(p.Ruta)) try { img = DeHandle(Nativo.IconoVentana(new IntPtr(long.Parse(partes[0])))); } catch { }
                }
                if (p.Ruta.StartsWith("dm:azul")) img = Ficha.Carpeta(p.Px, int.Parse(p.Ruta.Substring(7)));
                else if (p.Ruta.StartsWith("dm:")) img = Ficha.Propia(p.Ruta, p.Px);
                else if (p.Ficha && p.Ruta.IndexOf(':') == 1 && Directory.Exists(p.Ruta)) { img = Ficha.Propia("dm:carpeta" + p.Color, p.Px); p.Ficha = false; }
                // Las fichas parten del icono más grande y se reducen una sola vez, con filtro de calidad.
                int px = p.Ficha ? 256 : p.Px;
                // Al agrandar iconos antiguos Windows les dibuja un marco: se usa entonces el de 48, que viene limpio.
                try { if (img == null && !p.Ficha && !p.Mini && px > 48 && !p.Ruta.StartsWith("dm:")) { BitmapSource g = Extraer(p.Ruta, 256, false) as BitmapSource; if (g != null && Ficha.Enmarcado(g)) img = Extraer(p.Ruta, 48, false); } } catch { }
                try { if (img == null) img = Extraer(p.Ruta, px, p.Mini); } catch { }
                try { if (img == null && p.Mini) img = Imagen(p.Ruta, p.Px); } catch { }
                try { if (img == null) img = Respaldo(p.Ruta, px); } catch { }
                if (img == null && p.Crudo) img = Ficha.Documento(Path.GetExtension(p.Ruta), Math.Min(256, p.Px));
                try
                {
                    if (img != null && p.Ficha && !p.Ruta.StartsWith("dm:"))
                    {
                        // Windows enmarca los iconos antiguos al agrandarlos: se pide el tamaño original.
                        if (Ficha.Enmarcado((BitmapSource)img)) img = Extraer(p.Ruta, 48, false) ?? img;
                        img = Ficha.Componer((BitmapSource)img, p.Px);
                    }
                }
                catch (Exception e) { Registro.Escribir("Ficha de " + p.Ruta, e); }
                return img;
        }

        static bool Entregar(Pedido q, ImageSource img)
        {
                Application app = Application.Current;
                if (app == null) return false;
                app.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (q.Crudo)
                    {
                        BitmapSource b = img as BitmapSource;
                        if (peso > 48L << 20) { archivos.Clear(); peso = 0; }
                        if (b != null) peso += b.PixelWidth * b.PixelHeight * 4L;
                        archivos[q.Clave] = img;
                    }
                    else { if (apps.Count > 800) apps.Clear(); apps[q.Clave] = img; }
                    if (img == null) fallos[q.Clave] = DateTime.Now;
                    List<Action<ImageSource>> l = esperando[q.Clave];
                    esperando.Remove(q.Clave);
                    if (img != null) foreach (Action<ImageSource> a in l) a(img);
                }));
                return true;
        }

        static ImageSource DeHandle(IntPtr h)
        {
            if (h == IntPtr.Zero) return null;
            BitmapSource b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            b.Freeze();
            return b;
        }

        static ImageSource Imagen(string ruta, int px)
        {
            string e = Path.GetExtension(ruta).ToLowerInvariant();
            if (e != ".png" && e != ".jpg" && e != ".jpeg" && e != ".bmp" && e != ".gif") return null;
            BitmapImage b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = px;
            b.UriSource = new Uri(ruta);
            b.EndInit();
            b.Freeze();
            return b;
        }

        // Si el método moderno no da imagen, se lee el icono directamente del archivo.
        static ImageSource Respaldo(string ruta, int px)
        {
            string f = Aplicaciones.DestinoDe(ruta);
            if (f == null || !File.Exists(f)) return null;
            IntPtr[] h = new IntPtr[1];
            int[] id = new int[1];
            if (Nativo.PrivateExtractIcons(f, 0, px, px, h, id, 1, 0) < 1 || h[0] == IntPtr.Zero) return null;
            try
            {
                BitmapSource b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                b.Freeze();
                return b;
            }
            finally { Nativo.DestroyIcon(h[0]); }
        }

        public static ImageSource Extraer(string ruta, int px, bool mini)
        {
            Guid iid = typeof(Nativo.IShellItemImageFactory).GUID;
            Nativo.IShellItemImageFactory f;
            Nativo.SHCreateItemFromParsingName(ruta, IntPtr.Zero, ref iid, out f);
            IntPtr h = IntPtr.Zero;
            try
            {
                Nativo.SIZE s = new Nativo.SIZE { W = px, H = px };
                if (f.GetImage(s, mini ? 0 : 4, out h) != 0 || h == IntPtr.Zero) return null; // 4 = solo icono
                Nativo.BITMAP b = new Nativo.BITMAP();
                Nativo.GetObject(h, Marshal.SizeOf(typeof(Nativo.BITMAP)), ref b);
                int w = b.w, al = Math.Abs(b.h);
                Nativo.BITMAPINFOHEADER bi = new Nativo.BITMAPINFOHEADER();
                bi.sz = 40; bi.w = w; bi.h = -al; bi.planes = 1; bi.bpp = 32;
                byte[] px4 = new byte[w * al * 4];
                IntPtr dc = Nativo.GetDC(IntPtr.Zero);
                Nativo.GetDIBits(dc, h, 0, (uint)al, px4, ref bi, 0);
                Nativo.ReleaseDC(IntPtr.Zero, dc);
                bool alfa = false, color = false;
                for (int i = 0; i < px4.Length && !alfa; i++) if (px4[i] != 0) { color = true; alfa = (i & 3) == 3; }
                if (!color) return null;
                // Con alfa premultiplicado ningún color supera a su alfa. Si alguno lo hace, el icono
                // viene en alfa directo; leerlo mal deja un reborde claro alrededor.
                int directos = 0;
                for (int i = 0; alfa && i < px4.Length && directos < 4; i += 4)
                    if (px4[i + 3] < 250 && Math.Max(px4[i], Math.Max(px4[i + 1], px4[i + 2])) > px4[i + 3] + 3) directos++;
                PixelFormat formato = !alfa ? PixelFormats.Bgr32 : directos >= 4 ? PixelFormats.Bgra32 : PixelFormats.Pbgra32;
                BitmapSource r = BitmapSource.Create(w, al, 96, 96, formato, null, px4, w * 4);
                r.Freeze();
                return r;
            }
            finally
            {
                if (h != IntPtr.Zero) Nativo.DeleteObject(h);
                Marshal.ReleaseComObject(f);
            }
        }
    }
}
