// Última imagen de cada ventana, para mostrarla cuando está minimizada: Windows deja de
// entregar su contenido en ese momento. Se guardan en memoria, reducidas, y nunca en disco.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EscritorioDM
{
    static class Fotos
    {
        const int ANCHO = 900, ALTO = 620;
        [StructLayout(LayoutKind.Sequential)] struct INACTIVO { public int cb; public uint t; }
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref INACTIVO i);
        [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int a, IntPtr s, int sx, int sy, int sw, int sa, uint op);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
        [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr v);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int Marco(IntPtr h, int a, out RECT r, int cb);

        static readonly ConcurrentDictionary<IntPtr, byte[]> fotos = new ConcurrentDictionary<IntPtr, byte[]>();
        static readonly ConcurrentDictionary<IntPtr, bool> pendientes = new ConcurrentDictionary<IntPtr, bool>();
        static readonly BlockingCollection<IntPtr> cola = new BlockingCollection<IntPtr>();
        static readonly ConcurrentDictionary<IntPtr, Size> tamanos = new ConcurrentDictionary<IntPtr, Size>();
        public static event Action<IntPtr> Nueva; // en el hilo de la interfaz
        static Dispatcher interfaz;
        static Thread hilo;
        static DispatcherTimer pronto;
        static IntPtr anterior;
        static Func<bool> pausa; // con un juego o video a pantalla completa no se molesta
        static int vueltas;

        public static void Iniciar(Func<bool> enPausa)
        {
            pausa = enPausa;
            interfaz = Dispatcher.CurrentDispatcher;
            hilo = new Thread(Trabajar) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            pronto = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(900) };
            pronto.Tick += delegate { pronto.Stop(); if (Ventanas.Activa != null) Pedir(Ventanas.Activa.H); };
            Ventanas.CambioLista += AlCambiar;
            // Mientras se usa una ventana, su foto se renueva cada medio minuto.
            EstadoSistema.Cambio += Limpiar;
            EstadoSistema.Cambio += delegate { if (++vueltas % 10 == 0 && !Dock.EnMovimiento && Ventanas.Activa != null && !Quieto()) Pedir(Ventanas.Activa.H); };
            foreach (Ventana v in Ventanas.Lista) Pedir(v.H);
        }

        static void AlCambiar()
        {
            IntPtr h = Ventanas.Activa == null ? IntPtr.Zero : Ventanas.Activa.H;
            if (h == anterior) return;
            if (anterior != IntPtr.Zero) Pedir(anterior); // la que se deja: es como se la recuerda
            anterior = h;
            pronto.Stop();
            if (h != IntPtr.Zero) pronto.Start();
            HashSet<IntPtr> vivas = new HashSet<IntPtr>(Ventanas.Lista.Select(v => v.H));
            byte[] b;
            Size t;
            foreach (IntPtr k in fotos.Keys) if (!vivas.Contains(k)) { fotos.TryRemove(k, out b); tamanos.TryRemove(k, out t); }
        }

        // Nadie ha tocado el equipo en un minuto: no hay nada nuevo que guardar.
        static bool limpio;
        // Con el equipo quieto se devuelve a Windows la memoria que quedó de abrir paneles, imágenes e iconos.
        // Solo una vez por descanso: hacerlo mientras se usa el PC causaría tirones.
        static void Limpiar()
        {
            if (!Quieto()) { limpio = false; return; }
            if (limpio) return;
            limpio = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            });
        }

        static bool Quieto()
        {
            INACTIVO i = new INACTIVO { cb = 8 };
            return GetLastInputInfo(ref i) && unchecked((uint)Environment.TickCount - i.t) > 60000;
        }

        // Se guardan comprimidas (unos 80 KB en vez de 2 MB) y se abren solo al mostrarlas.
        public static BitmapSource De(IntPtr h)
        {
            byte[] b;
            if (!fotos.TryGetValue(h, out b)) return null;
            try
            {
                BitmapImage i = new BitmapImage();
                i.BeginInit();
                i.CacheOption = BitmapCacheOption.OnLoad;
                i.StreamSource = new System.IO.MemoryStream(b);
                i.EndInit();
                i.Freeze();
                return i;
            }
            catch { return null; }
        }

        // Tamaño real, en píxeles, que tenía la ventana al fotografiarla.
        public static bool Tamano(IntPtr h, out Size t) { return tamanos.TryGetValue(h, out t); }

        public static void Pedir(IntPtr h)
        {
            if (pausa != null && pausa()) return;
            if (Nativo.IsIconic(h) || !pendientes.TryAdd(h, true)) return;
            cola.Add(h);
        }

        static void Trabajar()
        {
            foreach (IntPtr h in cola.GetConsumingEnumerable())
            {
                bool x;
                try
                {
                    byte[] b = Tomar(h);
                    if (b != null)
                    {
                        fotos[h] = b;
                        IntPtr cual = h;
                        interfaz.BeginInvoke(new Action(delegate { if (Nueva != null) Nueva(cual); }));
                    }
                }
                catch (Exception e) { Registro.Escribir("Foto de ventana", e); }
                pendientes.TryRemove(h, out x);
            }
        }

        static byte[] px = new byte[0]; // se reutiliza: cada foto ocupa un par de megas mientras se procesa
        static readonly Dictionary<IntPtr, uint> huellas = new Dictionary<IntPtr, uint>();

        static byte[] Tomar(IntPtr h)
        {
            RECT r, m;
            if (!Nativo.IsWindow(h) || Nativo.IsIconic(h) || IsHungAppWindow(h) || !Nativo.GetWindowRect(h, out r)) return null;
            int w = r.Ancho, a = r.Alto;
            if (w < 80 || a < 60 || w > 12000 || a > 12000) return null;
            // Windows rodea las ventanas de un borde invisible: se recorta.
            if (Marco(h, 9, out m, 16) != 0 || m.Ancho < 60 || m.L < r.L || m.T < r.T || m.R > r.R || m.B > r.B) m = r;
            double k = Math.Min(1, Math.Min(ANCHO / (double)m.Ancho, ALTO / (double)m.Alto));
            int fw = Math.Max(1, (int)(m.Ancho * k)), fa = Math.Max(1, (int)(m.Alto * k));
            IntPtr dc = Nativo.GetDC(IntPtr.Zero), g = Nativo.CreateCompatibleDC(dc), c = Nativo.CreateCompatibleDC(dc), bg = Nativo.CreateCompatibleBitmap(dc, w, a), bc = Nativo.CreateCompatibleBitmap(dc, fw, fa);
            try
            {
                // Primero se le pide a la ventana que se dibuje; si entrega un cuadro liso, se copia lo que ya tiene dibujado.
                for (int via = 0; via < 2; via++)
                {
                    IntPtr vg = Nativo.SelectObject(g, bg), vc = Nativo.SelectObject(c, bc);
                    bool ok;
                    if (via == 0) ok = PrintWindow(h, g, 2); // 2 = también lo que dibuja la tarjeta gráfica
                    else
                    {
                        IntPtr suyo = GetWindowDC(h);
                        ok = suyo != IntPtr.Zero && StretchBlt(g, 0, 0, w, a, suyo, 0, 0, w, a, 0x00CC0020);
                        if (suyo != IntPtr.Zero) Nativo.ReleaseDC(h, suyo);
                    }
                    ok = ok && !Nativo.IsIconic(h);
                    if (ok)
                    {
                        SetStretchBltMode(c, 4);
                        SetBrushOrgEx(c, 0, 0, IntPtr.Zero);
                        StretchBlt(c, 0, 0, fw, fa, g, m.L - r.L, m.T - r.T, m.Ancho, m.Alto, 0x00CC0020);
                    }
                    Nativo.SelectObject(g, vg); Nativo.SelectObject(c, vc);
                    if (!ok) continue;
                    int total = fw * fa * 4;
                    if (px.Length < total) px = new byte[total];
                    Nativo.BITMAPINFOHEADER bi = new Nativo.BITMAPINFOHEADER();
                    bi.sz = 40; bi.w = fw; bi.h = -fa; bi.planes = 1; bi.bpp = 32;
                    if (Nativo.GetDIBits(dc, bc, 0, (uint)fa, px, ref bi, 0) == 0) continue;
                    // Si vino toda de un color, o casi toda negra, no sirve: aún no había dibujado o no se deja
                    // fotografiar (los programas abiertos como administrador, por ejemplo).
                    bool liso = true;
                    int negros = 0;
                    uint huella = 2166136261;
                    for (int i = 0; i < total; i += 4)
                    {
                        int az = px[i], ve = px[i + 1], ro = px[i + 2];
                        if (liso) liso = Math.Abs(az - px[0]) + Math.Abs(ve - px[1]) + Math.Abs(ro - px[2]) < 12;
                        if (az + ve + ro == 0) negros++;
                        huella = unchecked((huella ^ (uint)(az | ve << 8 | ro << 16)) * 16777619);
                    }
                    if (liso || negros > fw * (long)fa * .985) continue;
                    uint vieja;
                    if (huellas.TryGetValue(h, out vieja) && vieja == huella && fotos.ContainsKey(h)) return null; // no cambió nada
                    huellas[h] = huella;
                    if (huellas.Count > 200) huellas.Clear();
                    JpegBitmapEncoder j = new JpegBitmapEncoder { QualityLevel = 88 };
                    j.Frames.Add(BitmapFrame.Create(BitmapSource.Create(fw, fa, 96, 96, PixelFormats.Bgr32, null, px, fw * 4)));
                    tamanos[h] = new Size(m.Ancho, m.Alto);
                    using (System.IO.MemoryStream ms = new System.IO.MemoryStream()) { j.Save(ms); return ms.ToArray(); }
                }
                return null;
            }
            finally { Nativo.DeleteDC(g); Nativo.DeleteDC(c); Nativo.DeleteObject(bg); Nativo.DeleteObject(bc); Nativo.ReleaseDC(IntPtr.Zero, dc); }
        }

        // Imagen que llena su hueco sin deformarse, con las esquinas redondas.
        public static Border Cuadro(BitmapSource b, double w, double h, double radio)
        {
            ImageBrush i = new ImageBrush(b) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            return new Border { Width = w, Height = h, CornerRadius = new CornerRadius(radio), Background = i };
        }
    }
}
