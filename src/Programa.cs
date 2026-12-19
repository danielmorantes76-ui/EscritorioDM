// Arranque y coordinación.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("Escritorio DM")]
[assembly: AssemblyProduct("Escritorio DM")]
[assembly: AssemblyDescription("Escritorio, barra y dock para Windows")]
[assembly: AssemblyVersion("0.6.7.0")]

namespace EscritorioDM
{
    static class Programa
    {
        static readonly List<Barra> barras = new List<Barra>();
        static readonly List<Dock> docks = new List<Dock>();
        static Inicio inicio;
        static Application app;
        static string huella = "";
        static DispatcherTimer rearmar;

        public static string Ejecutable { get { return Assembly.GetExecutingAssembly().Location; } }

        static bool reinicio;

        public static int Correr(string[] args)
        {
            if (args.Length == 3 && args[0] == "--vigilante") { BarraWindows.EjecutarVigilante(int.Parse(args[1]), int.Parse(args[2])); return 0; }
            if (args.Length == 1 && args[0] == "--restaurar") { BarraWindows.RestauracionManual(); return 0; }
            int previo;
            if (args.Length == 2 && args[0] == "--reinicio" && int.TryParse(args[1], out previo))
            {
                reinicio = true;
                try { System.Diagnostics.Process.GetProcessById(previo).WaitForExit(10000); } catch { } // ya se cerró
            }
            try { Acelerar(); } catch { }

            bool unico;
            using (Mutex m = new Mutex(true, "EscritorioDM_unico", out unico))
            {
                if (!unico) return 0;
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Registro.Escribir("Error grave", e.ExceptionObject as Exception); try { IconosWindows.Ocultar(false); BarraWindows.Restaurar(); } catch { } Entrada.Fallo(e.ExceptionObject as Exception); };
                app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e) { Registro.Escribir("Error", e.Exception); e.Handled = true; };
                app.SessionEnding += delegate { BarraWindows.Restaurar(); };
                app.Startup += delegate
                {
                    try { Arrancar(); }
                    catch (Exception e)
                    {
                        // Antes quedaba abierto a medias y sin decir nada.
                        Registro.Escribir("No pudo arrancar", e);
                        try { IconosWindows.Ocultar(false); } catch { }
                        try { BarraWindows.Restaurar(); } catch { }
                        Entrada.Fallo(e);
                        Environment.Exit(1);
                    }
                };
                try { app.Run(); }
                finally { Config.GuardarPendiente(); IconosWindows.Ocultar(false); BarraWindows.Restaurar(); }
            }
            return 0;
        }

        // Windows recuerda qué código se usa al arrancar y lo prepara en paralelo la próxima vez.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Acelerar()
        {
            System.IO.Directory.CreateDirectory(Config.Carpeta);
            System.Runtime.ProfileOptimization.SetProfileRoot(Config.Carpeta);
            System.Runtime.ProfileOptimization.StartProfile("arranque.perfil");
        }

        // Lo que no es imprescindible: si este Windows no lo tiene, se anota y el resto sigue.
        static void Paso(string que, Action a)
        {
            try { a(); }
            catch (Exception e) { Registro.Escribir("Sin " + que, e); }
        }

        static void Arrancar()
        {
            Config.Cargar();
#if PRUEBA
            if (System.IO.File.Exists("C:\\falla.txt")) throw new InvalidOperationException("simulado");
#endif
            // La limpieza de memoria se reparte en ratos cortos para no cortar las animaciones.
            try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; } catch { }
            if (Config.Actual.Dock == null) Config.Actual.Dock = Dock.Iniciales();
            Estilo.Recalcular();
            if (!Config.Actual.Iniciado)
            {
                Config.Actual.OcultarBarraWindows = Dialogo.Preguntar("Bienvenido a Escritorio DM",
                    "¿Ocultar la barra de tareas de Windows mientras lo usas?\n" +
                    "Vuelve sola al salir. Si algo falla, Ctrl + Alt + F12 la devuelve.\n" +
                    "Puedes cambiarlo en Ajustes.", "Ocultar", "Dejarla");
                Config.Actual.Iniciado = true;
            }
            if (Config.Actual.Version == 2)
            {
                Config.Actual.Version = 3;
                int i = Config.Actual.Dock.FindIndex(f => f.AppId == "dm:archivos");
                if (!Config.Actual.Dock.Any(f => f.AppId == "dm:calendario")) Config.Actual.Dock.Insert(i + 1, new Fijado { Nombre = "Calendario", AppId = "dm:calendario" });
            }
            if (Config.Actual.Version < 2)
            {
                Config.Actual.Version = 3;
                Config.Actual.Dock.RemoveAll(f => f.AppId == "Microsoft.Windows.Explorer" || f.AppId == "dm:archivos");
                Config.Actual.Dock.Insert(0, new Fijado { Nombre = "Archivos", AppId = "dm:archivos" });
                Config.Actual.Dock.Insert(1, new Fijado { Nombre = "Calendario", AppId = "dm:calendario" });
            }
            Config.Actual.Guardar();
            Estilo.Recalcular();
            Paso("fondo", Vidrio.Revisar);
            if (!Config.Actual.SinPresentacion && !reinicio) Paso("presentación", Presentacion.Mostrar);
            Paso("ventanas", Ventanas.Iniciar);
            Paso("estado del sistema", EstadoSistema.Iniciar);
            Paso("lista de programas", delegate { Aplicaciones.Refrescar(true); });
            CrearVentanas(); // primero lo nuestro; la barra de Windows se oculta cuando ya hay con qué reemplazarla
            Paso("barra de Windows", delegate { BarraWindows.Aplicar(Config.Actual.OcultarBarraWindows); });
            inicio = new Inicio();
            app.Dispatcher.BeginInvoke(new Action(delegate { Movimiento.Luego(250, Presentacion.Terminar); Movimiento.Luego(2500, inicio.Preparar); Movimiento.Luego(1800, delegate { Bandeja.Activar(!Config.Actual.SinBandeja); }); }), DispatcherPriority.ApplicationIdle); // con los iconos ya cargados

            Teclado.AlPulsarWin = delegate { app.Dispatcher.BeginInvoke(new Action(AlternarInicio), DispatcherPriority.Input); };
            Teclado.AlCambiar = delegate(int n) { app.Dispatcher.BeginInvoke(new Action(delegate { if (n == 0 || n == 99) Cambiador.Soltar(n == 0); else Cambiador.Avanzar(n); }), DispatcherPriority.Send); };
            Teclado.AlVolumen = delegate(int vk) { app.Dispatcher.BeginInvoke(new Action(delegate { Indicador.Tecla(vk); }), DispatcherPriority.Input); };
            Teclado.AlPulsarWinE = delegate { app.Dispatcher.BeginInvoke(new Action(delegate { AbrirPropia("dm:archivos", null); }), DispatcherPriority.Input); };
            Teclado.Activar(Config.Actual.TeclaWindows || !Config.Actual.SinAltTab || !Config.Actual.SinIndicador);
            Config.Cambio += delegate
            {
                Estilo.Recalcular();
                BarraWindows.Aplicar(Config.Actual.OcultarBarraWindows);
                Teclado.Activar(Config.Actual.TeclaWindows || !Config.Actual.SinAltTab || !Config.Actual.SinIndicador);
                Bandeja.Activar(!Config.Actual.SinBandeja);
                AcomodarDocks();
                Escritorio.Aplicar(!Config.Actual.SinEscritorio);
            };
            BarraWindows.CambioAsomo += delegate { foreach (Dock d in docks) d.Despertar(); };
            Ventanas.CambioLista += RevisarPantallaCompleta;
            Ventanas.Movida += RevisarPantallaCompleta;
            Ventanas.CambioLista += Escritorio.RevisarFoco;
            Paso("agenda", Agenda.Iniciar);
            EstadoSistema.Cambio += RevisarEscala;
            EstadoSistema.Cambio += delegate { RevisarPantallaCompleta(); foreach (Dock d in docks) d.Comprobar(d.Mon.Handle != tapado); };
            Carpetas.Cambio += RefrescarDock;
            EstadoSistema.Cambio += Escritorio.Asegurar;
            Paso("fotos de ventanas", delegate { Fotos.Iniciar(delegate { return tapado != IntPtr.Zero; }); });
            Paso("ventanas de antes", Reabrir);
            bool llena = false;
            Papelera.Cambio += delegate { EnInterfaz(delegate { if (llena != Papelera.Llena) { llena = Papelera.Llena; RefrescarDock(); } }); };
            Paso("papelera", Papelera.Vigilar);
            SystemEvents.DisplaySettingsChanged += delegate { EnInterfaz(RevisarMonitores); };
            SystemEvents.UserPreferenceChanged += delegate(object s, UserPreferenceChangedEventArgs e)
            {
                if (e.Category == UserPreferenceCategory.Desktop || e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color)
                    EnInterfaz(Repintar);
            };
        }

        static void EnInterfaz(Action a) { app.Dispatcher.BeginInvoke(a, DispatcherPriority.Background); }


        static void Repintar()
        {
            // Windows avisa por muchos motivos; solo se redibuja si de verdad cambió algo.
            if (rearmar == null)
            {
                rearmar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                rearmar.Tick += delegate
                {
                    rearmar.Stop();
                    Vidrio.Revisar();
                    string k = HuellaTema();
                    if (k == huellaTema) return;
                    huellaTema = k;
                    Estilo.Recalcular();
                };
                huellaTema = HuellaTema();
            }
            rearmar.Stop();
            rearmar.Start();
        }

        static string huellaTema = "";
        static string HuellaTema()
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) + "|"
                + Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", 0);
        }

        static string Huella()
        {
            return string.Join(";", Nativo.Monitores().Select(m => m.Handle + ":" + m.Escala + ":" + m.Area.L + "," + m.Area.T + "," + m.Area.R + "," + m.Area.B).ToArray());
        }

        // Al conectar o quitar una pantalla Windows avisa varias veces mientras acomoda todo;
        // se revisa al momento y otra vez cuando ya se asentó.
        static DispatcherTimer asentar;
        static void RevisarMonitores()
        {
            if (asentar == null)
            {
                asentar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                asentar.Tick += delegate { asentar.Stop(); if (Huella() != huella) CrearVentanas(); else foreach (Dock d in docks) d.Reconfigurar(true); Vidrio.Revisar(); };
            }
            asentar.Stop();
            asentar.Start();
            if (Huella() != huella) CrearVentanas();
        }

        // Deja un dock en cada pantalla que lo lleva, sin tocar los que ya están bien.
        static void AcomodarDocks()
        {
            List<Monitor> ms = Nativo.Monitores().Where(Dock.Hay).ToList();
            foreach (Dock d in docks.ToArray())
                if (!ms.Any(m => m.Handle == d.Mon.Handle)) { docks.Remove(d); d.Close(); }
                else d.Reconfigurar(false);
            foreach (Monitor m in ms)
                if (!docks.Any(d => d.Mon.Handle == m.Handle)) { Dock n = new Dock(m); docks.Add(n); n.Show(); Presentacion.Encima(); }
        }

        static void CrearVentanas()
        {
            huella = Huella();
            foreach (Barra b in barras) b.Close();
            barras.Clear();
            foreach (Dock d in docks) d.Close();
            docks.Clear();
            foreach (Monitor m in Nativo.Monitores())
            {
                Barra b = new Barra(m);
                b.Show();
                Presentacion.Encima();
                barras.Add(b);
            }
            AcomodarDocks();
            Paso("escritorio", delegate { Escritorio.Aplicar(!Config.Actual.SinEscritorio); });
        }

        static IntPtr tapado = IntPtr.Zero;
        public static bool Tapado { get { return tapado != IntPtr.Zero; } }

        // Juegos y videos a pantalla completa quedan por encima de la barra y el dock.
        static void RevisarPantallaCompleta()
        {
            if (PanelBandeja.ConMenu) return; // el menú de algunos programas es una ventana transparente que ocupa todo
            IntPtr mon;
            bool si = Nativo.PantallaCompleta(Nativo.GetForegroundWindow(), out mon);
            IntPtr nuevo = si ? mon : IntPtr.Zero;
            if (nuevo == tapado) return;
            tapado = nuevo;
            OrdenarBarras();
        }

        public static void OrdenarBarras()
        {
            foreach (Barra b in barras) b.AlFrente(b.Mon.Handle != tapado);
            foreach (Dock d in docks) d.AlFrente(d.Mon.Handle != tapado);
        }

        public static void ExploradorReiniciado()
        {
            BarraWindows.ExploradorReiniciado();
            Escritorio.Aplicar(false);
            EnInterfaz(CrearVentanas);
        }

        // ---- Ventanas propias (Archivos, Ajustes) ----
        static readonly Dictionary<IntPtr, string> propias = new Dictionary<IntPtr, string>();
        public static string IdPropio(IntPtr h) { string s; return propias.TryGetValue(h, out s) ? s : null; }
        public static void Registrar(IntPtr h, string id) { propias[h] = id; }
        public static void Olvidar(IntPtr h) { propias.Remove(h); }

        public static void AbrirPropia(string id, string ruta)
        {
            if (id == "dm:ajustes") { Ajustes.Abrir(); return; }
            if (id == "dm:calendario") { VentanaCalendario.Abrir(null, false); return; }
            new Archivos(ruta).Mostrar();
        }

        // Abre la carpeta de un archivo y lo deja seleccionado.
        public static void Mostrar(string ruta)
        {
            if (!Config.Actual.UsarArchivos) { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + ruta + "\""); return; }
            Archivos a = new Archivos(System.IO.Path.GetDirectoryName(ruta));
            a.Seleccionar(ruta);
            a.Mostrar();
        }

        public static void CambioPantallas() { EnInterfaz(RevisarMonitores); }
        public static void AlternarInicio() { if (inicio != null) inicio.Alternar(); }
        public static void BarrasAlFrente() { foreach (Barra b in barras) b.AlFrente(true); foreach (Dock d in docks) d.AlFrente(true); }
        public static void RefrescarEstado() { foreach (Barra b in barras) b.Estado(); }
        public static void DiaNuevo() { RefrescarDock(); Agenda.Avisar(); }
        public static void RefrescarDock() { foreach (Dock d in docks) d.Refrescar(); }
        public static void Fijar(Fijado f) { Dock.Fijar(f); }

        // Si cambias la escala de Windows, el programa se vuelve a abrir solo para verse nítido.
        static int avisos;
        static void RevisarEscala()
        {
            if (!Pantallas.Caducada()) { avisos = 0; return; }
            // Se espera a que el cambio se asiente y a que no haya nada a medio responder.
            if (++avisos < 2 || Menu.HayAbierto || app.Windows.OfType<Dialogo>().Any()) return;
            EstadoSistema.Cambio -= RevisarEscala;
            Config.Actual.Reabrir = app.Windows.OfType<VentanaMac>().Select(w => w is Archivos ? ((Archivos)w).Ruta : w is Ajustes ? "dm:ajustes" : w is VentanaCalendario ? "dm:calendario" : null).Where(x => x != null).ToList();
            Config.Actual.Guardar();
            System.Diagnostics.Process.Start(Ejecutable, "--reinicio " + System.Diagnostics.Process.GetCurrentProcess().Id);
            Salir();
        }

        static void Reabrir()
        {
            List<string> l = Config.Actual.Reabrir;
            if (l == null) return;
            Config.Actual.Reabrir = null;
            Config.Actual.Guardar();
            if (!reinicio) return;
            foreach (string r in l) if (r.StartsWith("dm:")) AbrirPropia(r, null); else AbrirPropia("dm:archivos", r);
        }

        public static void Salir()
        {
            Teclado.Activar(false);
            Bandeja.Activar(false);
            Escritorio.Aplicar(false);
            foreach (Barra b in barras) b.Close();
            foreach (Dock d in docks) d.Close();
            BarraWindows.Restaurar();
            app.Shutdown();
        }
    }
}
