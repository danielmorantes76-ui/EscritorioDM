// Escala de cada monitor. Este archivo se ejecuta antes de cargar la interfaz:
// la forma de escalar un programa solo se puede elegir una vez, al arrancar.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EscritorioDM
{
    static class Entrada
    {
        [STAThread]
        static int Main(string[] args)
        {
            // Nada de lo que falte en un Windows anterior puede impedir que abra; y si no abre, lo dice.
            try { Pantallas.Preparar(); } catch { }
            try { return Seguir(args); }
            catch (Exception e) { Fallo(e); return 1; }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr h, string t, string c, uint f);
        static bool avisado;

        // Sin usar nada de la interfaz: puede ser justo lo que falló.
        public static void Fallo(Exception e)
        {
            if (avisado) return;
            avisado = true;
            string w = Environment.OSVersion.Version.ToString(), n = "?";
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (k != null) w = k.GetValue("ProductName", "Windows") + " " + k.GetValue("DisplayVersion", k.GetValue("ReleaseId", "")) + ", compilación " + k.GetValue("CurrentBuildNumber", "?");
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                    if (k != null) n = k.GetValue("Version", "?") + " (" + k.GetValue("Release", "?") + ")";
            }
            catch { }
            string d = e == null ? "Error desconocido" : e.ToString();
            if (d.Length > 1200) d = d.Substring(0, 1200) + "…";
            MessageBoxW(IntPtr.Zero, "Escritorio DM no pudo abrir en este equipo. Tu escritorio de Windows sigue como estaba.\n\n" +
                "Para reportarlo, envía una captura de este mensaje, o pulsa Ctrl + C y pégalo en el grupo.\n\n" + w + "\n.NET " + n + "\n\n" + d, "Escritorio DM " + System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3), 0x50010);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Seguir(string[] args) { return Programa.Correr(args); }
    }

    static class Pantallas
    {
        // Con todas las pantallas a la misma escala se usa el modo sencillo de Windows.
        // Si difieren, cada ventana se dibuja a la escala del monitor donde está.
        public static bool PorMonitor;
        static bool puede;
        static uint alEmpezar = 96;

        delegate bool MonitorProc(IntPtr m, IntPtr dc, IntPtr r, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int tipo, out uint x, out uint y);
        static readonly IntPtr SISTEMA = new IntPtr(-2), MONITOR = new IntPtr(-4);

        static uint Dpi(IntPtr m) { uint x, y; return GetDpiForMonitor(m, 0, out x, out y) == 0 && x > 0 ? x : 96; }

        // Escalas verdaderas, aunque el programa trabaje en el modo sencillo.
        static List<uint> Reales()
        {
            IntPtr antes = SetThreadDpiAwarenessContext(MONITOR);
            try
            {
                List<uint> l = new List<uint>();
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, IntPtr r, IntPtr p) { l.Add(Dpi(m)); return true; }, IntPtr.Zero);
                return l;
            }
            finally { if (antes != IntPtr.Zero) SetThreadDpiAwarenessContext(antes); }
        }

        public static void Preparar()
        {
            try
            {
#if PRUEBA
                if (System.IO.File.Exists("C:\\antiguo.txt")) throw new EntryPointNotFoundException("simulado");
#endif
                IntPtr antes = SetThreadDpiAwarenessContext(SISTEMA);
                alEmpezar = GetDpiForSystem();
                if (antes != IntPtr.Zero) SetThreadDpiAwarenessContext(antes);
                bool distintas = Reales().Any(d => d != alEmpezar);
#if PRUEBA
                distintas |= System.IO.File.Exists("C:\\pormonitor.txt");
#endif
                puede = true;
                if (distintas)
                {
                    EscalaPorPantalla();
                    PorMonitor = SetProcessDpiAwarenessContext(MONITOR);
                    puede = PorMonitor; // si este Windows no lo permite, no se insiste
                }
                if (!PorMonitor && !SetProcessDpiAwarenessContext(SISTEMA)) SetProcessDPIAware();
            }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); } // Windows anterior a 2016
            catch (DllNotFoundException) { SetProcessDPIAware(); }
        }

        // Por su nombre: en el .NET que trae Windows 8.1 esta clase no existe, y mencionarla directamente impedía abrir.
        static void EscalaPorPantalla()
        {
            Type t = Type.GetType("System.AppContext");
            if (t != null) t.GetMethod("SetSwitch").Invoke(null, new object[] { "Switch.System.Windows.DoNotScaleForDpiChanges", false });
        }

        public static double Escala(IntPtr monitor, double sistema) { return PorMonitor ? Dpi(monitor) / 96.0 : sistema; }

        // ¿Cambió la escala de alguna pantalla de un modo que exige volver a empezar?
        public static bool Caducada()
        {
            if (!puede || PorMonitor) return false;
            try { return Reales().Any(d => d != alEmpezar); } catch { return false; }
        }
    }
}
