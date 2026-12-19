// Dock inferior: apps fijadas y abiertas, aumento al pasar el mouse, arrastrar y soltar.
// Se dibuja a mano y solo mientras algo se mueve; quieto no gasta CPU ni GPU.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace EscritorioDM
{
    class Elemento
    {
        public string Clave, Nombre, AppId, Ruta, Destino;
        public bool Fijo, Inicio, Papelera, Quitando;
        public List<Ventana> Ventanas = new List<Ventana>(), Lejos = new List<Ventana>(); // Lejos: en otra pantalla
        public ImageSource Icono, Nitido;       // Nitido: al tamaño exacto de reposo, sin reescalar
        public Fijado Fijado;
        public IntPtr Propia;
        public bool EsGrupo { get { return Fijado != null && Fijado.Grupo != null; } }
        public ImageSource[] Dentro;             // iconos que se ven en la ficha de un grupo
        public bool EsCarpeta;
        public double Aparicion, X, Tam, Salto, Corr; // Corr = lo que falta para llegar a su sitio
        //  // Salto = segundos que le quedan de rebote
        public string RutaIcono { get { return EsGrupo ? "dm:grupo" : Inicio ? "dm:inicio" : Papelera ? (EscritorioDM.Papelera.Llena ? "dm:papelera-llena" : "dm:papelera") : AppId != null && AppId.StartsWith("dm:") ? AppId : Propia != IntPtr.Zero && AppId == null ? "win:" + Propia + "|" + Ruta : AppId != null ? "shell:AppsFolder\\" + AppId : Ruta; } }
    }

    class Dock : VentanaBase
    {
        readonly Monitor mon;
        public Monitor Mon { get { return mon; } }
        readonly Lienzo lienzo;
        uint msgBarra;
        bool registrada;

        public Dock(Monitor m) : base(true, true)
        {
            mon = m;
            Title = "Dock";
            Topmost = true;
            AllowDrop = true;
            lienzo = new Lienzo(this, m);
            Content = lienzo;
            Dimensionar();
        }

        void Dimensionar()
        {
            double e = mon.Escala;
            double alto = Config.Actual.TamIcono * Config.Actual.Aumento + 92;
            // Solo tan ancha como haga falta: Windows copia la ventana entera en cada cuadro de la animación.
            int w = ancho <= 0 ? mon.Area.Ancho : Math.Min(mon.Area.Ancho, (int)(ancho * e));
            if ((mon.Area.Ancho - w) % 2 != 0) w--;
            X0 = (mon.Area.Ancho - w) / 2 / e;
            Ubicar(mon, mon.Area.L + (mon.Area.Ancho - w) / 2, mon.Area.B - alto * e, w, alto * e);
        }

        double ancho;
        public double X0; // distancia del borde de la pantalla a la ventana

        void Ajustar(double contenido)
        {
            // De 240 en 240 para no cambiar de tamaño con cada programa que se abre.
            double w = Math.Ceiling((contenido + 2 * (2.6 * Config.Actual.TamIcono * (Config.Actual.Aumento - 1) + 130)) / 240) * 240;
            if (w == ancho) return;
            ancho = w;
            Dimensionar();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            msgBarra = Nativo.RegisterWindowMessage("DM_Dock");
            Reservar();
        }

        public void Reconfigurar(bool forzar)
        {
            Dimensionar();
            if (forzar || reservado != Reserva) Reservar(); // reservar de nuevo mueve las ventanas maximizadas
            lienzo.Reconstruir();
        }

        public void Refrescar() { lienzo.Reconstruir(); }
        static readonly List<Lienzo> vivos = new List<Lienzo>();
        public static bool SobreElemento(string clave) { return vivos.Any(l => l.Sobre(clave)); }
        // Todos los docks muestran lo mismo: lo que se cambia en uno se ve en los demás.
        static void Todos() { foreach (Lienzo l in vivos.ToArray()) l.Reconstruir(); }
        public static bool Hay(Monitor m) { return m.Principal || !Config.Actual.DockSoloPrincipal; }
        public static Fijado DesdeArchivo(string f) { return Lienzo.DesdeArchivo(f); }

        public static void DespertarTodos() { foreach (Lienzo l in vivos.ToArray()) l.Animar(); }
        public void Despertar() { lienzo.Animar(); }

        double reservado = -1;
        static double Reserva { get { return Config.Actual.AutoOcultarDock ? 0 : AltoReservado; } }
        public static double AltoReservado { get { return Config.Actual.TamIcono + 36; } }

        Nativo.APPBARDATA Datos()
        {
            Nativo.APPBARDATA d = new Nativo.APPBARDATA();
            d.cb = Marshal.SizeOf(typeof(Nativo.APPBARDATA));
            d.h = Handle;
            d.msg = msgBarra;
            d.borde = 3;
            return d;
        }

        // Pide a Windows que las ventanas maximizadas no tapen el dock.
        public void Reservar()
        {
            Nativo.APPBARDATA d = Datos();
            bool quiere = !Config.Actual.AutoOcultarDock;
            reservado = Reserva;
            if (registrada) Nativo.SHAppBarMessage(1, ref d);
            registrada = quiere;
            if (!quiere) return;
            Nativo.SHAppBarMessage(0, ref d);
            Colocar();
        }

        int intentos;
        bool forzada;
        // Cada pocos segundos: si otro programa dejó el dock detrás o Windows olvidó su espacio, se corrige.
        // Mientras se mueve, lo que pueda esperar espera.
        static int UltimoCuadro;
        public static bool EnMovimiento { get { return unchecked(Environment.TickCount - UltimoCuadro) < 150; } }

        public void Comprobar(bool visible)
        {
            if (Handle == IntPtr.Zero) return;
            if (visible && (Nativo.GetWindowLong(Handle, Nativo.GWL_EXSTYLE) & 8) == 0) AlFrente(true);
            RECT r;
            if (Config.Actual.AutoOcultarDock || !Nativo.Libre(mon.Handle, out r)) return;
            if (r.B <= mon.Area.B - (int)(AltoReservado * mon.Escala) + 2) { intentos = 0; return; }
            intentos++;
            if (intentos == 1) { Registro.Escribir("Windows no tenía reservado el espacio del dock; se pide otra vez", null); Reservar(); }
            if (intentos != 2) return;
            Registro.Escribir("Windows no atiende la reserva; se fija la zona libre", null);
            forzada = true;
            Nativo.PonerLibre(new RECT(mon.Area.L, mon.Area.T + (int)(Barra.ALTO * mon.Escala), mon.Area.R, mon.Area.B - (int)(AltoReservado * mon.Escala)));
        }

        void Colocar()
        {
            Nativo.APPBARDATA d = Datos();
            int alto = (int)(AltoReservado * mon.Escala);
            d.rc = new RECT(mon.Area.L, mon.Area.B - alto, mon.Area.R, mon.Area.B);
            Nativo.SHAppBarMessage(2, ref d);
            d.rc.T = d.rc.B - alto;
            Nativo.SHAppBarMessage(3, ref d);
        }

        protected override IntPtr Mensajes(IntPtr h, int m, IntPtr w, IntPtr l, ref bool listo)
        {
            if (m == msgBarra && msgBarra != 0 && (int)w == 1 && registrada) Colocar();
            if (m == 0x21) { listo = true; return new IntPtr(3); } // clic sin robar el foco
            return IntPtr.Zero;
        }

        protected override void OnClosed(EventArgs e)
        {
            if (registrada) { Nativo.APPBARDATA d = Datos(); Nativo.SHAppBarMessage(1, ref d); registrada = false; }
            if (forzada) Nativo.PonerLibre(mon.Area);
            lienzo.Soltar();
            base.OnClosed(e);
        }

        public void AlFrente(bool si)
        {
            Nativo.SetWindowPos(Handle, si ? Nativo.TOPMOST : Nativo.BOTTOM, 0, 0, 0, 0, Nativo.SWP_NOMOVE | Nativo.SWP_NOSIZE | Nativo.SWP_NOACTIVATE);
        }

        public static bool Fijar(Fijado f)
        {
            if (Config.Actual.Dock.Any(x => (f.AppId != null && x.AppId == f.AppId) || (f.Ruta != null && x.Ruta == f.Ruta))) return false;
            Config.Actual.Dock.Add(f);
            Config.Actual.Guardar();
            Todos();
            return true;
        }

        class Lienzo : FrameworkElement
        {
            readonly Dock dueño;
            readonly Monitor mon;
            readonly List<Elemento> items = new List<Elemento>();
            readonly Stopwatch reloj = new Stopwatch();
            TimeSpan antes;
            bool animando, dentro, pulsado, arrastrando;
            double velFoco, velOcultar;
            double foco;          // 0 = reposo, 1 = aumento completo
            double mouseX = -1, suaveX = -1;
            double ocultar, pastX, pastW;
            Elemento tocado, bajado, soltarSobre;
            Point inicio;
            ImageBrush vidrio;
            Pen borde, lineaPen;

            double T = Config.Actual.TamIcono;

            // Si no caben todos, los iconos se encogen lo justo, como en Mac.
            double Cabida(int n)
            {
                double pedido = Config.Actual.TamIcono, libre = mon.Area.Ancho / mon.Escala - 24 - 14 - 2 * MARGEN;
                double t = Math.Floor((libre - n * HUECO) / (n + 2.6 * (Config.Actual.Aumento - 1)));
                return Math.Max(16, Math.Min(pedido, t));
            }
            const double HUECO = 8, MARGEN = 8, PISO = 10, RADIO = 24;

            public Lienzo(Dock d, Monitor m)
            {
                dueño = d;
                vivos.Add(this);
                mon = m;
                RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
                Ventanas.CambioLista += Reconstruir;
                Aplicaciones.Cambio += Reconstruir;
                Estilo.Cambio += Retema;
                Vidrio.Cambio += Pintar;
                SizeChanged += delegate { Pintar(); };
                Loaded += delegate { Reconstruir(); };
                dueño.DragOver += SobreSoltar;
                dueño.DragLeave += delegate { soltarSobre = null; dentro = false; Animar(); };
                dueño.Drop += AlSoltar;
            }

            public void Soltar()
            {
                vivos.Remove(this);
                Ventanas.CambioLista -= Reconstruir;
                Aplicaciones.Cambio -= Reconstruir;
                Estilo.Cambio -= Retema;
                Vidrio.Cambio -= Pintar;
                Parar();
            }

            void Retema() { Pintar(); Reconstruir(); }

            void Pintar()
            {
                double e = mon.Escala, mw = mon.Area.Ancho / e, mh = mon.Area.Alto / e;
                vidrio = Vidrio.Pincel(dueño.X0, mh - ActualHeight, mw, mh);
                borde = new Pen(Estilo.Filo, 1); borde.Freeze();
                lineaPen = new Pen(Estilo.Borde, 1.5); lineaPen.Freeze();
                InvalidateVisual();
            }

            // ---- Contenido: une lo fijado con lo que está abierto ----
            static string Llave(Fijado f) { return "f:" + (f.Clave ?? f.AppId ?? f.Ruta); }
            public bool Sobre(string clave) { return tocado != null && tocado.Clave == clave; }

            // Se pregunta una vez y en otro hilo: una carpeta de red o de la nube puede tardar segundos en responder.
            static readonly Dictionary<string, bool> carpetas = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            static bool EsUnaCarpeta(string r)
            {
                bool si;
                if (carpetas.TryGetValue(r, out si)) return si;
                carpetas[r] = si = Path.GetExtension(r).Length == 0; // mientras tanto, lo más probable
                System.Windows.Threading.Dispatcher ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    bool de = Directory.Exists(r);
                    if (de != si) ui.BeginInvoke(new Action(delegate { carpetas[r] = de; Todos(); }));
                });
                return si;
            }

            static Elemento DeFijado(Fijado f)
            {
                return new Elemento
                {
                    Clave = Llave(f), Fijado = f, EsCarpeta = f.Grupo == null && f.AppId == null && f.Ruta != null && EsUnaCarpeta(f.Ruta), Nombre = f.Nombre, AppId = f.AppId, Ruta = f.Ruta, Destino = f.Destino, Fijo = true
                };
            }

            static bool Corresponde(Elemento e, Ventana v, App app)
            {
                if (e.Inicio || e.Papelera) return false;
                if (e.AppId != null && string.Equals(e.AppId, v.AppId, StringComparison.OrdinalIgnoreCase)) return true;
                if (app != null && e.AppId != null) return e.AppId == app.Id;
                if (e.Destino == null || !string.Equals(e.Destino, v.Exe, StringComparison.OrdinalIgnoreCase)) return false;
                return !v.Exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
            }

            public void Reconstruir()
            {
                if (arrastrando || Config.Actual.Dock == null) return;
                List<Elemento> quiero = new List<Elemento> { new Elemento { Clave = "inicio", Nombre = "Inicio", Inicio = true, Fijo = true } };
                foreach (Fijado f in Config.Actual.Dock) quiero.Add(DeFijado(f));
                foreach (Ventana v in Ventanas.Lista)
                {
                    App app = Aplicaciones.PorId(v.AppId) ?? Aplicaciones.PorDestino(v.Exe);
                    Elemento e = quiero.FirstOrDefault(x => Corresponde(x, v, app));
                    if (Config.Actual.DockPorPantalla && !Nativo.EnMonitor(v.H, mon)) { if (e != null) e.Lejos.Add(v); continue; }
                    if (e == null)
                    {
                        string k = "v:" + (app != null ? app.Clave : v.Exe.Length > 0 ? v.Exe : v.H.ToString());
                        e = quiero.FirstOrDefault(x => x.Clave == k);
                        if (e == null)
                        {
                            e = new Elemento
                            {
                                Clave = k, AppId = app != null ? app.Id : null, Ruta = app != null ? app.Ruta ?? app.Destino : v.Exe,
                                Destino = v.Exe, Nombre = app != null ? app.Nombre : Ventanas.NombreDe(v), Propia = v.H
                            };
                            quiero.Add(e);
                        }
                    }
                    e.Ventanas.Add(v);
                }
                // Las sueltas mantienen un orden estable: el de llegada.
                List<Elemento> sueltas = quiero.Where(x => !x.Fijo).OrderBy(x => { int i = items.FindIndex(y => y.Clave == x.Clave); return i < 0 ? 9999 : i; }).ToList();
                quiero = quiero.Where(x => x.Fijo).Concat(sueltas).ToList();
                quiero.Add(new Elemento { Clave = "papelera", Nombre = "Papelera", Papelera = true, Fijo = true });

                bool primera = items.Count == 0;
                List<Elemento> nuevo = new List<Elemento>();
                foreach (Elemento q in quiero)
                {
                    Elemento v = items.FirstOrDefault(x => x.Clave == q.Clave);
                    if (v != null)
                    {
                        if (v.Ventanas.Count < q.Ventanas.Count) v.Salto = Math.Min(v.Salto, .35);
                        v.Ventanas = q.Ventanas; v.Lejos = q.Lejos; v.Nombre = q.Nombre; v.Quitando = false; v.AppId = q.AppId; v.Ruta = q.Ruta; v.Destino = q.Destino; v.Fijado = q.Fijado; v.EsCarpeta = q.EsCarpeta;
                        nuevo.Add(v);
                    }
                    else { q.Aparicion = primera ? -.35 * nuevo.Count : 0; nuevo.Add(q); } // entran en cascada
                }
                // Las que se van se encogen antes de desaparecer.
                for (int i = 0; i < items.Count; i++)
                    if (!nuevo.Contains(items[i])) { items[i].Quitando = true; nuevo.Insert(Math.Min(i, nuevo.Count), items[i]); }
                T = Cabida(quiero.Count);
                Deslizar(delegate { items.Clear(); items.AddRange(nuevo); });
                dueño.Ajustar((T + HUECO) * quiero.Count + 14 + 2 * MARGEN);

                int px = (int)Math.Ceiling(T * Config.Actual.Aumento * mon.Escala);
                foreach (Elemento e in items)
                {
                    Elemento q = e;
                    Iconos.Pedir(e.RutaIcono, px, delegate(ImageSource i) { q.Icono = i; InvalidateVisual(); });
                    Iconos.Pedir(e.RutaIcono, (int)Math.Round(T * mon.Escala), delegate(ImageSource i) { q.Nitido = i; InvalidateVisual(); });
                    if (!e.EsGrupo) continue;
                    List<Fijado> g = e.Fijado.Grupo.Where(f => !f.Separador).Take(4).ToList();
                    ImageSource[] dentro = new ImageSource[g.Count];
                    q.Dentro = dentro;
                    for (int k = 0; k < g.Count; k++)
                    {
                        int n = k;
                        Iconos.Pedir(g[k].RutaIcono, px / 2, delegate(ImageSource i) { dentro[n] = i; InvalidateVisual(); });
                    }
                }
                Animar();
                InvalidateVisual();
            }

            // Cambia el orden y deja que cada icono se deslice desde donde estaba.
            void Deslizar(Action cambio)
            {
                Dictionary<Elemento, double> antes = new Dictionary<Elemento, double>();
                foreach (Elemento e in items) antes[e] = e.X + e.Corr;
                cambio();
                if (ActualWidth < 10) return;
                Acomodar();
                foreach (Elemento e in items)
                {
                    double x;
                    if (antes.TryGetValue(e, out x) && e.Aparicion > .9) e.Corr = x - e.X;
                }
                Animar();
            }

            // ---- Animación ----
            // Muelle con freno: arranca y frena suave, sin rebotar ni depender de los cuadros por segundo.
            static bool Muelle(ref double v, ref double vel, double meta, double w, double dt)
            {
                double x = v - meta, t = (vel + w * x) * dt, e = Math.Exp(-w * dt);
                vel = (vel - w * t) * e;
                v = meta + (x + t) * e;
                if (Math.Abs(v - meta) > .002 || Math.Abs(vel) > .03) return true;
                v = meta; vel = 0;
                return false;
            }

            public void Animar()
            {
                if (animando) return;
                animando = true;
                reloj.Restart();
                antes = TimeSpan.Zero;
                CompositionTarget.Rendering += Cuadro;
            }

            void Parar()
            {
                if (!animando) return;
                animando = false;
                CompositionTarget.Rendering -= Cuadro;
            }

            static double Hacia(double v, double meta, double rapidez, double dt)
            {
                double r = meta + (v - meta) * Math.Exp(-rapidez * dt);
                return Math.Abs(r - meta) < .002 ? meta : r;
            }

#if PRUEBA
            int cuadros; double peor, dtReal;
#endif
            void Cuadro(object s, EventArgs a)
            {
                // La hora del cuadro que se va a ver, no la de este instante: sin ella el movimiento tiembla.
                TimeSpan ahora = ((RenderingEventArgs)a).RenderingTime;
                if (antes == TimeSpan.Zero) antes = ahora - TimeSpan.FromMilliseconds(16);
                if (ahora == antes) return;
                double dt = Math.Min(.05, (ahora - antes).TotalSeconds);
#if PRUEBA
                dtReal = (ahora - antes).TotalSeconds;
#endif
                antes = ahora;
                bool mueve = false;

                double metaFoco = dentro && !arrastrando ? 1 : 0;
                if (Muelle(ref foco, ref velFoco, metaFoco, 24, dt)) mueve = true;
                if (dentro)
                {
                    if (suaveX < 0 || foco < .02) suaveX = mouseX;
                    suaveX = Hacia(suaveX, mouseX, 48, dt);
                    if (suaveX != mouseX) mueve = true;
                }
                bool esconder = BarraWindows.Asomada || (Config.Actual.AutoOcultarDock && !dentro && !arrastrando && !PanelDock.AbiertoEn(mon));
                if (Muelle(ref ocultar, ref velOcultar, esconder ? 1 : 0, 19, dt)) mueve = true;

                for (int i = items.Count - 1; i >= 0; i--)
                {
                    Elemento e = items[i];
                    double meta = e.Quitando ? 0 : 1;
                    e.Aparicion = Hacia(e.Aparicion, meta, 14, dt);
                    if (e.Aparicion != meta) mueve = true;
                    if (e.Quitando && e.Aparicion < .02) { items.RemoveAt(i); mueve = true; continue; }
                    if (e.Corr != 0) { e.Corr = Hacia(e.Corr, 0, 17, dt); if (Math.Abs(e.Corr) < .3) e.Corr = 0; mueve = true; }
                    if (e.Salto > 0) { e.Salto = Math.Max(0, e.Salto - dt); mueve = true; }
                }
                UltimoCuadro = Environment.TickCount;
                InvalidateVisual();
#if PRUEBA
                cuadros++; peor = Math.Max(peor, dtReal);
                if (!mueve) { if (cuadros > 20) System.IO.File.AppendAllText("C:\\fps.txt", cuadros + " cuadros en " + reloj.Elapsed.TotalSeconds.ToString("0.00") + " s, peor " + (peor * 1000).ToString("0") + " ms\r\n"); cuadros = 0; peor = 0; }
#endif
                if (!mueve) Parar();
            }

            double AnchoDe(Elemento e) { return (T + HUECO) * Math.Max(0, e.Aparicion); }
            bool Separador(int i) { return i > 0 && items[i].Papelera; }

            void Acomodar()
            {
                // 1) posiciones en reposo  2) tamaños según la distancia al mouse
                // 3) se corre todo para que el icono bajo el mouse no se escape.
                double total = 0;
                for (int i = 0; i < items.Count; i++) total += AnchoDe(items[i]) + (Separador(i) ? 14 : 0);
                double x0 = (ActualWidth - total) / 2, x = x0, gx = 0, marca = 0, radio = (T + HUECO) * 2.6;
                double mx = Math.Max(x0, Math.Min(x0 + total, suaveX));
                for (int i = 0; i < items.Count; i++)
                {
                    Elemento e = items[i];
                    if (Separador(i))
                    {
                        if (mx >= x && mx < x + 14) marca = gx + mx - x;
                        x += 14; gx += 14;
                    }
                    double w = AnchoDe(e), c = x + w / 2, d = Math.Abs(c - mx) / radio;
                    double aum = d < 1 ? Math.Pow(Math.Cos(d * Math.PI / 2), 2) : 0;
                    double esc = 1 + (Config.Actual.Aumento - 1) * aum * foco;
                    double ap = Math.Max(0, e.Aparicion);
                    e.Tam = T * esc * ap;
                    double gw = e.Tam + HUECO * ap;
                    e.X = gx + HUECO * ap / 2;
                    if (mx >= x && mx <= x + w) marca = gx + (w > 0 ? (mx - x) / w : 0) * gw;
                    x += w; gx += gw;
                }
                double inicioX = foco > 0 ? mx - marca : x0;
                foreach (Elemento e in items) e.X += inicioX;
                pastX = inicioX - MARGEN;
                pastW = gx + MARGEN * 2;
            }

            protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }

            protected override void OnRender(DrawingContext d)
            {
                if (vidrio == null || items.Count == 0 || ActualWidth < 10) return;
                Acomodar();
                double altoP = T + 22, baja = ocultar * (altoP + PISO + 2);
                double piso = ActualHeight - PISO + baja, techo = piso - altoP;

                if (Config.Actual.AutoOcultarDock) // franja casi invisible que detecta el mouse
                    d.DrawRectangle(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), null, new Rect(0, ActualHeight - 3, ActualWidth, 3));
                if (ocultar >= 1) return;

                Rect r = new Rect(Math.Round(pastX) + .5, techo + .5, Math.Round(pastW), altoP - 1);
                for (int i = 1; i <= 9; i += 2) // sombra suave y barata
                    d.DrawRoundedRectangle(Sombra, null, new Rect(r.X - i, r.Y - i + 3, r.Width + 2 * i, r.Height + 2 * i), RADIO + i, RADIO + i);
                d.DrawRoundedRectangle(vidrio, null, r, RADIO, RADIO);
                d.DrawRoundedRectangle(Estilo.TinteDock, borde, r, RADIO, RADIO);

                double baseY = piso - 12;
                for (int i = 0; i < items.Count; i++)
                {
                    Elemento e = items[i];
                    if (Separador(i))
                    {
                        double sx = Math.Round(e.X - HUECO / 2 - 7) + .5;
                        d.DrawLine(lineaPen, new Point(sx, techo + 18), new Point(sx, piso - 18));
                    }
                    double y = baseY - e.Tam, x = e.X + e.Corr;
                    if (e.Salto > 0) y -= Math.Abs(Math.Sin(e.Salto * Math.PI / .55)) * 16 * Math.Min(1, e.Salto / .5);
                    if (arrastrando && e == bajado) { x = mouseX - e.Tam / 2; y -= 10; }
                    Rect ir = new Rect(x, y, Math.Max(0, e.Tam), Math.Max(0, e.Tam));
                    if (soltarSobre == e) d.DrawRoundedRectangle(Estilo.Presionado, null, Rect.Inflate(ir, 3, 3), 12, 12);
                    if (e.Aparicion <= 0) continue;
                    if (e.Icono != null)
                    {
                        if (pulsado && e == bajado && !arrastrando) d.PushOpacity(.65);
                        if (e.Nitido != null && Math.Abs(e.Tam - T) < .01)
                        {
                            double es = mon.Escala, lado = Math.Round(T * es) / es;
                            ir = new Rect(Math.Round(ir.X * es) / es, Math.Round(ir.Y * es) / es, lado, lado);
                            d.DrawImage(e.Nitido, ir);
                        }
                        else d.DrawImage(e.Icono, ir);
                        if (e.EsGrupo && e.Dentro != null)
                            for (int j = 0; j < e.Dentro.Length; j++)
                            {
                                double s = ir.Width * .34, o = ir.Width * .145;
                                if (e.Dentro[j] != null) d.DrawImage(e.Dentro[j], new Rect(ir.X + o + j % 2 * (s + ir.Width * .03), ir.Y + ir.Width * .125 + j / 2 * (s + ir.Width * .03), s, s));
                            }
                        if (pulsado && e == bajado && !arrastrando) d.Pop();
                    }
                    else DibujarLetra(d, ir, e.Nombre);

                    int n = Math.Min(3, e.Ventanas.Count);
                    if (n > 0 && e.Aparicion > .5)
                    {
                        bool act = Ventanas.Activa != null && e.Ventanas.Any(v => v.H == Ventanas.Activa.H);
                        double cx = x + e.Tam / 2, py = piso - 5.5;
                        if (act) d.DrawRoundedRectangle(Estilo.Acento, null, new Rect(cx - 7, py - 1.5, 14, 3), 1.5, 1.5);
                        else for (int j = 0; j < n; j++) d.DrawEllipse(Estilo.Suave, null, new Point(cx + (j - (n - 1) / 2.0) * 6, py), 1.8, 1.8);
                    }
                }
                if (tocado != null && dentro && !arrastrando && foco > .5 && PanelDock.Clave != tocado.Clave) DibujarNombre(d, tocado, baseY);
            }

            static Brush Sombra { get { return Estilo.Oscuro ? SombraO : SombraC; } }
            static readonly Brush SombraO = Congelar(new SolidColorBrush(Color.FromArgb(12, 0, 0, 0))), SombraC = Congelar(new SolidColorBrush(Color.FromArgb(5, 0, 0, 0)));
            static Brush Congelar(Brush b) { b.Freeze(); return b; }

            static FormattedText Formato(string s, double tam, Brush b)
            {
#pragma warning disable 618
                return new FormattedText(s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(Estilo.Fuente, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal), tam, b);
#pragma warning restore 618
            }

            static void DibujarLetra(DrawingContext d, Rect r, string nombre)
            {
                if (r.Width < 4) return;
                d.DrawRoundedRectangle(Estilo.Presionado, null, r, r.Width * .24, r.Width * .24);
                if (string.IsNullOrEmpty(nombre)) return;
                FormattedText t = Formato(nombre.Substring(0, 1).ToUpper(), r.Width * .48, Estilo.Texto);
                d.DrawText(t, new Point(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
            }

            FormattedText rotulo;
            string nombreDe;
            Brush nombreEn;
            void DibujarNombre(DrawingContext d, Elemento e, double baseY)
            {
                if (nombreDe != e.Nombre || nombreEn != Estilo.Texto)
                {
                    nombreDe = e.Nombre; nombreEn = Estilo.Texto;
                    rotulo = Formato(e.Nombre ?? "", 12.5, Estilo.Texto);
                    rotulo.MaxTextWidth = 320; rotulo.MaxLineCount = 1; rotulo.Trimming = TextTrimming.CharacterEllipsis;
                }
                FormattedText t = rotulo;
                double w = Math.Ceiling(t.Width) + 22, h = 26;
                double x = Math.Round(Math.Max(6, Math.Min(ActualWidth - w - 6, e.X + e.Tam / 2 - w / 2)));
                double y = Math.Round(Math.Max(1, baseY - e.Tam - h - 8));
                Rect r = new Rect(x + .5, y + .5, w, h);
                d.DrawRoundedRectangle(vidrio, null, r, 9, 9);
                d.DrawRoundedRectangle(Estilo.TinteMenu, borde, r, 9, 9);
                d.DrawText(t, new Point(x + 11, y + (h - t.Height) / 2));
            }

            // ---- Mouse ----
            Elemento En(double x)
            {
                foreach (Elemento e in items)
                    if (!e.Quitando && x >= e.X - HUECO / 2 && x < e.X + e.Tam + HUECO / 2) return e;
                return null;
            }

            double mouseY;
            void Mover(Point p)
            {
                mouseX = p.X;
                bool sube = p.Y < mouseY - .5;
                mouseY = p.Y;
                if (!dentro) { dentro = true; if (foco < .02) suaveX = mouseX; }
                Elemento e = En(p.X);
                if (e != tocado)
                {
                    tocado = e;
                    InvalidateVisual();
                    if (!arrastrando && !pulsado) PanelDock.Programar(Panel(e), 380, sube);
                }
                Animar();
            }

            Action Panel(Elemento e)
            {
                if (e == null || Menu.HayAbierto) return null;
                if (e.EsGrupo) return delegate { AbrirGrupo(e); };
                if (e.Ventanas.Count > 0 && !Config.Actual.SinPrevias) return delegate { if (tocado == e && !pulsado) { Previas.Mostrar(mon, e, dueño.X0 + e.X + e.Tam / 2); InvalidateVisual(); } };
                return PanelDock.Clave == null ? null : new Action(PanelDock.CerrarAbierto);
            }

            void AbrirGrupo(Elemento e) { PanelGrupo.Mostrar(mon, e, dueño.X0 + e.X + e.Tam / 2); InvalidateVisual(); }

            protected override void OnMouseMove(MouseEventArgs a)
            {
                Point p = a.GetPosition(this);
                if (pulsado && !arrastrando && bajado != null && bajado.Fijo && !bajado.Inicio && !bajado.Papelera && Math.Abs(p.X - inicio.X) > 8)
                {
                    arrastrando = true;
                    PanelDock.CerrarAbierto();
                    CaptureMouse();
                }
                Mover(p);
                if (!arrastrando) return;
                int i = items.IndexOf(bajado), j = items.FindIndex(e => e != bajado && e.Fijo && !e.Inicio && !e.Papelera && p.X > e.X && p.X < e.X + e.Tam);
                if (j >= 0) Deslizar(delegate { items.RemoveAt(i); items.Insert(j, bajado); });
                InvalidateVisual();
            }

            protected override void OnMouseLeave(MouseEventArgs e)
            {
                if (arrastrando) return;
                dentro = false; tocado = null; pulsado = false;
                PanelDock.Programar(null, 0);
                Animar();
            }

            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs a)
            {
                inicio = a.GetPosition(this);
                bajado = En(inicio.X);
                pulsado = bajado != null;
                InvalidateVisual();
            }

            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs a)
            {
                if (arrastrando)
                {
                    arrastrando = pulsado = false;
                    ReleaseMouseCapture();
                    bajado.Corr = mouseX - bajado.Tam / 2 - bajado.X; // se asienta desde donde se soltó
                    List<Fijado> orden = new List<Fijado>();
                    foreach (Elemento e in items)
                    {
                        Fijado f = Config.Actual.Dock.FirstOrDefault(x => Llave(x) == e.Clave);
                        if (f != null) orden.Add(f);
                    }
                    Config.Actual.Dock = orden;
                    Config.Actual.Guardar();
                    Todos();
                    return;
                }
                bool ok = pulsado && En(a.GetPosition(this).X) == bajado;
                pulsado = false;
                InvalidateVisual();
                if (ok) Clic(bajado, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            }

            protected override void OnMouseDown(MouseButtonEventArgs a)
            {
                base.OnMouseDown(a);
                if (a.ChangedButton != MouseButton.Middle) return;
                Elemento e = En(a.GetPosition(this).X);
                if (e != null) Clic(e, true);
            }

            void Clic(Elemento e, bool nueva)
            {
                if (e.EsGrupo || (e.EsCarpeta && !nueva)) { if (PanelDock.Clave == e.Clave) { if (e.EsCarpeta) PanelDock.CerrarAbierto(); } else AbrirGrupo(e); return; }
                PanelDock.CerrarAbierto();
                if (e.Inicio) { Programa.AlternarInicio(); return; }
                if (e.Papelera) { if (Config.Actual.UsarArchivos) Programa.AbrirPropia("dm:archivos", Archivos.PAPELERA); else Process.Start("explorer.exe", "shell:RecycleBinFolder"); return; }
                if (e.Ventanas.Count == 0 && e.Lejos.Count > 0 && !nueva) { Nativo.Activar(e.Lejos[0].H); return; }
                if (e.Ventanas.Count == 0 || nueva) { Lanzar(e); return; }
                IntPtr act = Ventanas.Activa == null ? IntPtr.Zero : Ventanas.Activa.H;
                int i = e.Ventanas.FindIndex(v => v.H == act);
                if (i < 0) Nativo.Activar(e.Ventanas[0].H);
                else if (e.Ventanas.Count == 1) Nativo.ShowWindowAsync(act, 6);
                else Nativo.Activar(e.Ventanas[e.Ventanas.Count - 1].H); // varias: rota entre ellas
            }

            void Lanzar(Elemento e)
            {
                e.Salto = 2.2;
                Animar();
                Config.Actual.SumarUso(e.AppId ?? e.Ruta);
                Aplicaciones.Abrir(e.AppId, e.Ruta, false);
            }

            protected override void OnMouseRightButtonUp(MouseButtonEventArgs a)
            {
                Elemento e = En(a.GetPosition(this).X);
                PanelDock.CerrarAbierto();
                List<Opcion> l = new List<Opcion>();
                if (e != null && e.EsGrupo)
                {
                    l.Add(new Opcion { Texto = "Abrir grupo", Accion = delegate { AbrirGrupo(e); } });
                    l.Add(new Opcion { Texto = "Sacar todo al dock", Accion = delegate { Deshacer(e); } });
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = "Eliminar grupo", Accion = delegate { if (e.Fijado.Grupo.Count == 0 || Dialogo.Preguntar("¿Eliminar el grupo «" + e.Nombre + "»?", "Solo se quitan los accesos. Tus programas y archivos no se tocan.", "Eliminar", "Cancelar")) Desfijar(e); } });
                }
                else
                if (e != null && e.Papelera)
                {
                    l.Add(new Opcion { Texto = "Abrir", Accion = delegate { Clic(e, false); } });
                    l.Add(new Opcion { Texto = "Vaciar papelera…", Accion = delegate
                    {
                        if (!EscritorioDM.Papelera.Llena) { Dialogo.Preguntar("La papelera está vacía", "No hay nada que eliminar.", "Entendido", null); return; }
                        if (Dialogo.Preguntar("¿Vaciar la papelera?", "Lo que contiene se borrará del PC para siempre.", "Vaciar", "Cancelar"))
                            System.Threading.ThreadPool.QueueUserWorkItem(delegate { Nativo.SHEmptyRecycleBin(IntPtr.Zero, null, 1); EscritorioDM.Papelera.Revisar(); });
                    } });
                }
                else if (e != null && !e.Inicio)
                {
                    foreach (Ventana v in e.Ventanas.Take(12))
                    {
                        IntPtr h = v.H;
                        l.Add(new Opcion { Texto = v.Titulo, Marcada = Ventanas.Activa != null && Ventanas.Activa.H == h, Accion = delegate { Nativo.Activar(h); } });
                    }
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = e.Ventanas.Count > 0 ? "Nueva ventana" : "Abrir", Accion = delegate { Lanzar(e); } });
                    string exe = e.Destino;
                    if (exe != null && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe))
                    {
                        l.Add(new Opcion { Texto = "Abrir como administrador", Accion = delegate { Aplicaciones.Abrir(null, exe, true); } });
                        l.Add(new Opcion { Texto = "Mostrar en la carpeta", Accion = delegate { Programa.Mostrar(exe); } });
                    }
                    l.Add(Opcion.Linea);
                    if (e.Fijo)
                    {
                        foreach (Fijado g in Config.Actual.Dock.Where(x => x.Grupo != null))
                        {
                            Fijado gg = g;
                            l.Add(new Opcion { Texto = "Mover a «" + g.Nombre + "»", Accion = delegate { gg.Grupo.Add(e.Fijado); Desfijar(e); } });
                        }
                        l.Add(new Opcion { Texto = "Crear grupo con este", Accion = delegate { NuevoGrupo(e); } });
                    }
                    if (e.Fijo) l.Add(new Opcion { Texto = "Quitar del dock", Accion = delegate { Desfijar(e); } });
                    else l.Add(new Opcion { Texto = "Mantener en el dock", Accion = delegate { Dock.Fijar(new Fijado { Nombre = e.Nombre, AppId = e.AppId, Ruta = e.Ruta, Destino = e.Destino }); } });
                    if (e.Ventanas.Count > 0)
                    {
                        List<Ventana> vs = e.Ventanas;
                        l.Add(new Opcion { Texto = vs.Count == 1 ? "Cerrar ventana" : "Cerrar las " + vs.Count + " ventanas", Accion = delegate { foreach (Ventana v in vs) Nativo.PostMessage(v.H, 0x10, IntPtr.Zero, IntPtr.Zero); } });
                    }
                }
                else
                {
                    l.Add(new Opcion { Texto = "Nuevo grupo", Accion = delegate { NuevoGrupo(null); } });
                    l.Add(new Opcion { Texto = "Ocultar dock automáticamente", Marcada = Config.Actual.AutoOcultarDock, Accion = delegate { Config.Actual.AutoOcultarDock = !Config.Actual.AutoOcultarDock; Config.Actual.Aplicar(); } });
                    l.Add(new Opcion { Texto = "Administrador de tareas", Accion = delegate { Aplicaciones.Abrir(null, "taskmgr.exe", false); } });
                    l.Add(Opcion.Linea);
                    l.Add(new Opcion { Texto = "Ajustes del escritorio…", Accion = Ajustes.Abrir });
                }
                double esc = mon.Escala;
                double px = e != null ? e.X : a.GetPosition(this).X;
                Menu.Mostrar(l, mon.Area.L + (dueño.X0 + px) * esc, mon.Area.B - (T + 38) * esc, true);
            }

            void NuevoGrupo(Elemento e)
            {
                Fijado g = new Fijado { Nombre = "Grupo", Grupo = new List<Fijado>(), Clave = "g" + DateTime.Now.Ticks };
                int i = Config.Actual.Dock.Count;
                if (e != null) { i = Config.Actual.Dock.IndexOf(e.Fijado); Config.Actual.Dock.Remove(e.Fijado); g.Grupo.Add(e.Fijado); }
                Config.Actual.Dock.Insert(Math.Max(0, i), g);
                Config.Actual.Guardar();
                Todos();
            }

            void Deshacer(Elemento e)
            {
                int i = Config.Actual.Dock.IndexOf(e.Fijado);
                Config.Actual.Dock.RemoveAt(i);
                Config.Actual.Dock.InsertRange(i, e.Fijado.Grupo.Where(f => !f.Separador && !Config.Actual.Dock.Any(y => Llave(y) == Llave(f))));
                Config.Actual.Guardar();
                Todos();
            }

            void Desfijar(Elemento e)
            {
                Config.Actual.Dock.RemoveAll(x => Llave(x) == e.Clave);
                Config.Actual.Guardar();
                Todos();
            }

            // ---- Soltar archivos: sobre una app los abre con ella; en un hueco se fijan ----
            void SobreSoltar(object s, DragEventArgs a)
            {
                a.Handled = true;
                if (!a.Data.GetDataPresent(DataFormats.FileDrop)) { a.Effects = DragDropEffects.None; return; }
                Mover(a.GetPosition(this));
                string[] fs = a.Data.GetData(DataFormats.FileDrop) as string[];
                Elemento e = tocado;
                bool fijable = fs != null && fs.All(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase));
                bool abreCon = e != null && e.EsGrupo || e != null && !fijable && !e.Papelera && e.Destino != null && e.Destino.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                if (e != null && e.Papelera) abreCon = true;
                Elemento n = abreCon ? e : null;
                if (n != soltarSobre) { soltarSobre = n; InvalidateVisual(); }
                a.Effects = (e != null && e.Papelera ? DragDropEffects.Move : DragDropEffects.Link) & a.AllowedEffects;
                if (a.Effects == DragDropEffects.None) a.Effects = DragDropEffects.Copy & a.AllowedEffects;
            }

            void AlSoltar(object s, DragEventArgs a)
            {
                a.Handled = true;
                string[] fs = a.Data.GetData(DataFormats.FileDrop) as string[];
                Elemento con = soltarSobre;
                soltarSobre = null;
                dentro = false;
                Animar();
                if (fs == null) return;
                if (con != null && con.Papelera)
                {
                    a.Effects = DragDropEffects.None; // lo borra este programa, no el origen
                    Dispatcher.BeginInvoke(new Action(delegate { Acciones.Borrar(fs, false, null); }));
                    return;
                }
                if (con != null && con.EsGrupo)
                {
                    foreach (string f in fs) con.Fijado.Grupo.Add(DesdeArchivo(f));
                    Config.Actual.Guardar();
                    Todos();
                    return;
                }
                if (con != null)
                {
                    try { Process.Start(con.Destino, string.Join(" ", fs.Select(f => "\"" + f + "\""))); }
                    catch (Exception e) { Registro.Escribir("Abrir con " + con.Destino, e); }
                    return;
                }
                foreach (string f in fs) Dock.Fijar(DesdeArchivo(f));
            }

            public static Fijado DesdeArchivo(string f)
            {
                string d = Aplicaciones.DestinoDe(f);
                App app = d == null ? null : Aplicaciones.PorDestino(d);
                if (app != null) return new Fijado { Nombre = app.Nombre, AppId = app.Id, Ruta = app.Ruta ?? f, Destino = d };
                string n = Directory.Exists(f) ? new DirectoryInfo(f).Name : Path.GetFileNameWithoutExtension(f);
                return new Fijado { Nombre = n, Ruta = f, Destino = d };
            }
        }

        // Primera vez: se traen los programas que ya estaban anclados en la barra de Windows.
        public static List<Fijado> Iniciales()
        {
            List<Fijado> l = new List<Fijado>
            {
                new Fijado { Nombre = "Archivos", AppId = "dm:archivos" }
            };
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            if (Directory.Exists(d))
                foreach (string f in Directory.GetFiles(d, "*.lnk"))
                {
                    string t = Aplicaciones.DestinoDe(f);
                    if (t == null || t.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(t)) continue;
                    l.Add(new Fijado { Nombre = Path.GetFileNameWithoutExtension(f), Ruta = f, Destino = t });
                }
            l.Add(new Fijado { Nombre = "Descargas", Ruta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") });
            return l;
        }
    }
}
