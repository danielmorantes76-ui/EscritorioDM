// Seguimiento de ventanas abiertas, teclado global, volumen y red.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace EscritorioDM
{
    class Ventana
    {
        public IntPtr H;
        public string AppId, Exe, Titulo, Descripcion;
        public DateTime Vista;
    }

    // Se entera de los cambios por avisos de Windows: en reposo no consume CPU.
    static class Ventanas
    {
        public static List<Ventana> Lista = new List<Ventana>();
        public static Ventana Activa;
        public static event Action Cambio;       // algo cambió, aunque solo sea un título
        public static event Action CambioLista;  // se abrió, cerró o activó una ventana
        public static event Action Movida;       // la ventana activa cambió de tamaño o de sitio
        static string huella = "", huellaTitulos = "";
        static Nativo.WinEventProc procMovida;
        static DispatcherTimer movida;
        static IntPtr ganchoMovida, frente;
        static uint hiloFrente;
        static readonly Dictionary<IntPtr, Ventana> cache = new Dictionary<IntPtr, Ventana>();
        static Nativo.WinEventProc proc; // referencia viva para que no la recoja el GC
        static DispatcherTimer agrupador;

        public static void Iniciar()
        {
            agrupador = new DispatcherTimer(DispatcherPriority.Background);
            agrupador.Interval = TimeSpan.FromMilliseconds(70);
            agrupador.Tick += delegate { agrupador.Stop(); Leer(); };
            proc = Evento;
            procMovida = delegate(IntPtr hook, uint ev, IntPtr h, int idObj, int idChild, uint t, uint time) { if (idObj == 0 && h == frente && !movida.IsEnabled) movida.Start(); };
            movida = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
            movida.Tick += delegate { movida.Stop(); if (Movida != null) Movida(); };
            uint f = 0; // fuera de proceso
            Nativo.SetWinEventHook(0x3, 0x3, IntPtr.Zero, proc, 0, 0, f);
            Nativo.SetWinEventHook(0xB, 0xB, IntPtr.Zero, proc, 0, 0, f); // terminó de moverse (quizá a otra pantalla)
            Nativo.SetWinEventHook(0x16, 0x17, IntPtr.Zero, proc, 0, 0, f);
            Nativo.SetWinEventHook(0x8000, 0x8003, IntPtr.Zero, proc, 0, 0, f);
            Nativo.SetWinEventHook(0x800C, 0x800C, IntPtr.Zero, proc, 0, 0, f);
            Nativo.SetWinEventHook(0x8017, 0x8018, IntPtr.Zero, proc, 0, 0, f);
            Leer();
        }

        // Un programa que se cierra a la fuerza no siempre avisa.
        public static void Revisar() { if (Lista.Any(v => !Nativo.IsWindow(v.H))) agrupador.Start(); }

        static void Evento(IntPtr hook, uint ev, IntPtr h, int idObj, int idChild, uint t, uint time)
        {
            if (idObj != 0 || h == IntPtr.Zero || agrupador.IsEnabled) return;
            if (ev == 0x8001) { if (!cache.ContainsKey(h)) return; }
            else if (ev >= 0x8000 && Nativo.GetAncestor(h, 2) != h) return;
            else if (ev == 0x800C && !cache.ContainsKey(h)) return;
            agrupador.Start();
        }

        static bool EsDeUsuario(IntPtr h)
        {
            if (!Nativo.IsWindowVisible(h)) return false;
            int ex = Nativo.GetWindowLong(h, Nativo.GWL_EXSTYLE);
            bool app = (ex & Nativo.WS_EX_APPWINDOW) != 0;
            if (!app && (Nativo.GetWindow(h, 4) != IntPtr.Zero || (ex & (Nativo.WS_EX_TOOLWINDOW | Nativo.WS_EX_NOACTIVATE)) != 0)) return false;
            int oculta;
            if (Nativo.DwmGetWindowAttribute(h, 14, out oculta, 4) == 0 && oculta != 0) return false;
            uint pid;
            Nativo.GetWindowThreadProcessId(h, out pid);
            if (pid == Nativo.MiPid) return Programa.IdPropio(h) != null;
            string c = Nativo.Clase(h);
            return c != "Progman" && c != "WorkerW" && c != "Windows.UI.Core.CoreWindow";
        }

        static string Identificar(IntPtr h)
        {
            string a = Nativo.AppId(h);
            if (a.Length > 0 && Aplicaciones.PorId(a) != null) return a;
            string p = Nativo.AppIdProceso(h);
            if (p.Length > 0) return p;
            if (a.Length == 0 && Nativo.RutaProceso(h).EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) return "Microsoft.Windows.Explorer";
            return a;
        }

        // Nombre legible de la app dueña de una ventana.
        public static string NombreDe(Ventana v)
        {
            App a = Aplicaciones.PorId(v.AppId) ?? Aplicaciones.PorDestino(v.Exe);
            if (a != null) return a.Nombre;
            if (v.Descripcion == null)
            {
                v.Descripcion = "";
                try { v.Descripcion = (System.Diagnostics.FileVersionInfo.GetVersionInfo(v.Exe).FileDescription ?? "").Trim(); } catch { }
                if (v.Descripcion.Length == 0) v.Descripcion = v.Exe.Length > 0 ? System.IO.Path.GetFileNameWithoutExtension(v.Exe) : v.Titulo;
            }
            return v.Descripcion;
        }

        static void Leer()
        {
            List<Ventana> l = new List<Ventana>(); // en orden Z: la más reciente primero
            Nativo.EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                if (!EsDeUsuario(h)) return true;
                string t = Nativo.Texto(h);
                if (t.Length == 0) return true;
                Ventana v;
                if (!cache.TryGetValue(h, out v))
                {
                    string mia = Programa.IdPropio(h);
                    v = new Ventana { H = h, Exe = mia != null ? "" : Nativo.RutaProceso(h), AppId = mia ?? Identificar(h), Vista = DateTime.Now };
                    cache[h] = v;
                }
                else if (v.AppId.Length == 0 && (DateTime.Now - v.Vista).TotalSeconds < 5) v.AppId = Identificar(h);
                v.Titulo = t;
                l.Add(v);
                return true;
            }, IntPtr.Zero);
            HashSet<IntPtr> vivas = new HashSet<IntPtr>(l.Select(v => v.H));
            foreach (IntPtr h in cache.Keys.Where(k => !vivas.Contains(k)).ToList()) cache.Remove(h);
            Lista = l;
            IntPtr f = Nativo.GetForegroundWindow();
            uint pid, hilo = Nativo.GetWindowThreadProcessId(f, out pid);
            Seguir(f, hilo, pid);
            Ventana a = l.FirstOrDefault(v => v.H == f);
            if (Escritorio.Es(f)) Activa = null;
            else if (a != null || pid != Nativo.MiPid || (Activa != null && l.All(v => v.H != Activa.H))) Activa = a;
            // Muchos avisos no cambian nada visible: solo se redibuja lo que hace falta.
            string clave = f + "|" + (Activa == null ? IntPtr.Zero : Activa.H) + "|" + string.Join(";", l.Select(v => v.H + v.AppId)), t2 = string.Join("\n", l.Select(v => v.Titulo));
            bool lista = clave != huella;
            if (!lista && t2 == huellaTitulos) return;
            huella = clave; huellaTitulos = t2;
            if (lista && CambioLista != null) CambioLista();
            if (Cambio != null) Cambio();
        }

        // Así se sabe cuándo un video o juego pasa a pantalla completa sin cambiar de ventana.
        // Solo se escucha el hilo de la ventana activa: escuchar todo el sistema sale caro.
        static void Seguir(IntPtr f, uint hilo, uint pid)
        {
            frente = f;
            if (hilo == hiloFrente) return;
            hiloFrente = hilo;
            if (ganchoMovida != IntPtr.Zero) Nativo.UnhookWinEvent(ganchoMovida);
            ganchoMovida = hilo == 0 || pid == Nativo.MiPid ? IntPtr.Zero : Nativo.SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, procMovida, pid, hilo, 0);
        }
    }

    // Pulsar y soltar la tecla Windows sola abre Inicio. Win+E, Win+D, etc. siguen igual.
    static class Teclado
    {
        static IntPtr hook;
        static Nativo.HookProc proc;
        static Dispatcher hilo;
        static bool abajo, combinada;
        public static Action AlPulsarWin, AlPulsarWinE;
        public static Action<int> AlCambiar, AlVolumen; // Alt+Tab: +1, -1, 0 = soltar, 99 = cancelar
        static bool cambiando;
        public static void FinCambio() { cambiando = false; }

        public static void Activar(bool si)
        {
            if (si == (hilo != null)) return;
            if (!si)
            {
                Dispatcher d = hilo;
                hilo = null;
                d.BeginInvoke(new Action(delegate { Nativo.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; d.BeginInvokeShutdown(DispatcherPriority.Normal); }));
                return;
            }
            ManualResetEvent listo = new ManualResetEvent(false);
            // Hilo propio: el teclado nunca espera a la interfaz.
            Thread t = new Thread(delegate()
            {
                hilo = Dispatcher.CurrentDispatcher;
                proc = Tecla;
                hook = Nativo.SetWindowsHookEx(13, proc, Nativo.GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero) Registro.Escribir("No se pudo capturar la tecla Windows", null);
                listo.Set();
                Dispatcher.Run();
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.Highest;
            t.Start();
            listo.WaitOne();
        }

        static IntPtr Tecla(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                Nativo.KBD k = (Nativo.KBD)Marshal.PtrToStructure(l, typeof(Nativo.KBD));
                bool simulada = (k.flags & 0x10) != 0;
                bool baja = (int)w == 0x100 || (int)w == 0x104;
                if (!simulada && !Config.Actual.SinIndicador && k.vk >= 0xAD && k.vk <= 0xAF)
                {
                    if (baja && AlVolumen != null) AlVolumen((int)k.vk);
                    return new IntPtr(1);
                }
                if (!simulada && !Config.Actual.SinAltTab && AlCambiar != null)
                {
                    bool alt = (k.flags & 0x20) != 0 || (Nativo.GetAsyncKeyState(0x12) & 0x8000) != 0;
                    if (k.vk == 0x09 && alt && baja)
                    {
                        // Tecla inerte: evita que al soltar Alt se active el menú del programa.
                        if (!cambiando) Nativo.Enviar(Nativo.Tecla(0xE8, false), Nativo.Tecla(0xE8, true));
                        cambiando = true;
                        AlCambiar((Nativo.GetAsyncKeyState(0x10) & 0x8000) != 0 ? -1 : 1);
                        return new IntPtr(1);
                    }
                    if (cambiando && baja && k.vk == 0x1B) { cambiando = false; AlCambiar(99); return new IntPtr(1); }
                    if (cambiando && !baja && (k.vk == 0xA4 || k.vk == 0xA5 || k.vk == 0x12)) { cambiando = false; AlCambiar(0); }
                }
                if (!simulada && Config.Actual.TeclaWindows)
                {
                    if (k.vk == 0x5B || k.vk == 0x5C)
                    {
                        if (baja)
                        {
                            // Tras Win+L Windows se queda con el aviso de soltar: se pregunta si de verdad seguía pulsada.
                            if (!abajo || (Nativo.GetAsyncKeyState((int)k.vk) & 0x8000) == 0) { abajo = true; combinada = false; }
                        }
                        else
                        {
                            bool sola = abajo && !combinada;
                            abajo = false;
                            if (sola)
                            {
                                // Una tecla inerte intercalada evita que se abra el Inicio de Windows.
                                Nativo.Enviar(Nativo.Tecla(0xE8, false), Nativo.Tecla(0xE8, true), Nativo.Tecla((ushort)k.vk, true));
                                if (AlPulsarWin != null) AlPulsarWin();
                                return new IntPtr(1);
                            }
                        }
                    }
                    else if (baja)
                    {
                        combinada = true;
                        if (abajo && k.vk == 0x45 && AlPulsarWinE != null && Config.Actual.UsarArchivos)
                        {
                            Nativo.Enviar(Nativo.Tecla(0xE8, false), Nativo.Tecla(0xE8, true));
                            AlPulsarWinE();
                            return new IntPtr(1);
                        }
                    }
                }
            }
            return Nativo.CallNextHookEx(hook, code, w, l);
        }
    }

    static class Volumen
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] public class Enumerador { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flujo, int estado, out IMMDeviceCollection c); [PreserveSig] int GetDefaultAudioEndpoint(int flujo, int rol, out IMMDevice d); }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            void x1(); void x2(); void x3(); void x4();
            [PreserveSig] int SetMasterVolumeLevelScalar(float v, IntPtr ctx);
            void x5();
            [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            void x6(); void x7(); void x8(); void x9();
            [PreserveSig] int SetMute(bool m, IntPtr ctx);
            [PreserveSig] int GetMute(out bool m);
        }

        static bool Con(Action<IAudioEndpointVolume> f)
        {
            object en = null, vol = null;
            IMMDevice d = null;
            try
            {
                en = new Enumerador();
                if (((IMMDeviceEnumerator)en).GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null) return false;
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                if (d.Activate(ref iid, 23, IntPtr.Zero, out vol) != 0) return false;
                f((IAudioEndpointVolume)vol);
                return true;
            }
            catch { return false; }
            finally
            {
                if (vol != null) Marshal.ReleaseComObject(vol);
                if (d != null) Marshal.ReleaseComObject(d);
                if (en != null) Marshal.ReleaseComObject(en);
            }
        }

        // -1 = no hay dispositivo de sonido
        public static int Leer(out bool mudo)
        {
            float v = 0;
            bool m = false;
            bool ok = Con(delegate(IAudioEndpointVolume a) { a.GetMasterVolumeLevelScalar(out v); a.GetMute(out m); });
            mudo = m;
            return ok ? (int)Math.Round(v * 100) : -1;
        }

        public static void Sumar(int pct)
        {
            Con(delegate(IAudioEndpointVolume a)
            {
                float v;
                a.GetMasterVolumeLevelScalar(out v);
                a.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(1, v + pct / 100f)), IntPtr.Zero);
                if (pct > 0) a.SetMute(false, IntPtr.Zero);
            });
        }

        public static void Poner(double pct)
        {
            Con(delegate(IAudioEndpointVolume a) { a.SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, pct / 100)), IntPtr.Zero); if (pct > 0) a.SetMute(false, IntPtr.Zero); });
        }

        public static void AlternarMudo()
        {
            Con(delegate(IAudioEndpointVolume a) { bool m; a.GetMute(out m); a.SetMute(!m, IntPtr.Zero); });
        }
    }

    // Brillo de la pantalla integrada (portátiles). En monitores externos no está disponible.
    static class Brillo
    {
        public static int Leer()
        {
            try
            {
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                    foreach (System.Management.ManagementObject o in s.Get()) return Convert.ToInt32(o["CurrentBrightness"]);
            }
            catch { }
            return -1;
        }

        public static void Poner(int pct)
        {
            try
            {
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                    foreach (System.Management.ManagementObject o in s.Get()) o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)pct });
            }
            catch { }
        }
    }

    static class Red
    {
        // 0 sin red, 1 cable, 2 wifi
        public static int Tipo()
        {
            try
            {
                int r = 0;
                foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (n.GetIPProperties().GatewayAddresses.Count == 0) continue;
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return 2;
                    r = 1;
                }
                return r;
            }
            catch { return 0; }
        }
    }
}

namespace EscritorioDM
{
    // Red y sonido para todas las barras. Se consulta en segundo plano y una sola vez,
    // haya una pantalla o tres; la red, solo cuando Windows avisa que cambió.
    static class EstadoSistema
    {
        public static int TipoRed, Nivel = -1;
        public static bool Mudo;
        public static event Action Cambio;
        static DispatcherTimer reloj;
        static Dispatcher ui;
        static int ocupado, pendiente, redVieja = 1;

        public static void Iniciar()
        {
            ui = Dispatcher.CurrentDispatcher;
            NetworkChange.NetworkAddressChanged += delegate { redVieja = 1; Pedir(); };
            NetworkChange.NetworkAvailabilityChanged += delegate { redVieja = 1; Pedir(); };
            int n = 0;
            reloj = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
            reloj.Tick += delegate
            {
                if (++n % 20 == 0) redVieja = 1; // por si algún aviso se pierde
                BarraWindows.Reforzar();
                IconosWindows.Reforzar();
                Ventanas.Revisar();
                Pedir();
                if (Cambio != null) Cambio();
            };
            reloj.Start();
            Pedir();
        }

        public static void Pedir()
        {
            pendiente = 1;
            if (Interlocked.Exchange(ref ocupado, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                while (true)
                {
                    while (Interlocked.Exchange(ref pendiente, 0) == 1)
                    {
                        int r = Interlocked.Exchange(ref redVieja, 0) == 1 ? Red.Tipo() : TipoRed;
                        bool m;
                        int v = Volumen.Leer(out m);
                        if (r == TipoRed && v == Nivel && m == Mudo) continue;
                        ui.BeginInvoke(new Action(delegate { TipoRed = r; Nivel = v; Mudo = m; if (Cambio != null) Cambio(); }));
                    }
                    ocupado = 0;
                    if (pendiente == 0 || Interlocked.Exchange(ref ocupado, 1) == 1) return;
                }
            });
        }
    }
}
