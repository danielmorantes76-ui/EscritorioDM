// Oculta la barra de tareas de Windows y garantiza que siempre vuelva.
// El "vigilante" es un segundo proceso mínimo: si el escritorio se cierra o falla,
// restaura la barra. También atiende Ctrl+Alt+F12 aunque el escritorio esté congelado.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace EscritorioDM
{
    static class BarraWindows
    {
        static bool oculta;
        static int estadoOriginal;
        static Process vigilante;
        static DateTime lanzado;
        static DispatcherTimer asomo;
        static DateTime asomoDesde;
        public static bool Asomada { get { return asomo != null && asomo.IsEnabled; } }
        public static event Action CambioAsomo;

        static List<IntPtr> Barras()
        {
            List<IntPtr> l = new List<IntPtr>();
            IntPtr h = Bandeja.Real();
            if (h != IntPtr.Zero) l.Add(h);
            IntPtr s = IntPtr.Zero;
            while ((s = Nativo.FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) l.Add(s);
            return l;
        }

        static Nativo.APPBARDATA Datos()
        {
            Nativo.APPBARDATA d = new Nativo.APPBARDATA();
            d.cb = Marshal.SizeOf(typeof(Nativo.APPBARDATA));
            d.h = Bandeja.Real();
            return d;
        }

        static int Estado()
        {
            Nativo.APPBARDATA d = Datos();
            return (int)Nativo.SHAppBarMessage(4, ref d);
        }

        static void PonerEstado(int e)
        {
            Nativo.APPBARDATA d = Datos();
            d.l = new IntPtr(e);
            Nativo.SHAppBarMessage(10, ref d);
        }

        public static void Aplicar(bool ocultar)
        {
            if (ocultar && !oculta)
            {
                estadoOriginal = Estado();
                Process viejo = vigilante;
                vigilante = null;
                try { if (viejo != null) viejo.Kill(); } catch { }
                LanzarVigilante();
                oculta = true;
                // Autoocultar libera el espacio que reserva; luego se esconde la ventana.
                PonerEstado(estadoOriginal | 1);
                Reforzar();
            }
            else if (!ocultar && oculta) Restaurar();
        }

        // Windows a veces vuelve a mostrar su barra por su cuenta.
        public static void Reforzar()
        {
            if (!oculta || Asomada) return;
            foreach (IntPtr h in Barras())
                if (Nativo.IsWindowVisible(h)) Nativo.ShowWindowAsync(h, 0);
        }

        // Se llama cuando explorer.exe se reinicia.
        public static void ExploradorReiniciado()
        {
            if (!oculta) return;
            PonerEstado(estadoOriginal | 1);
            Reforzar();
        }

        public static void Restaurar()
        {
            if (!oculta) return;
            oculta = false;
            if (asomo != null) asomo.Stop();
            RestaurarA(estadoOriginal);
            Process v = vigilante;
            vigilante = null;
            try { if (v != null && !v.HasExited) v.Kill(); } catch { }
            if (IconosWindows.Activo) Proteger();
        }

        static void RestaurarA(int estado)
        {
            foreach (IntPtr h in Barras()) Nativo.ShowWindow(h, 5);
            PonerEstado(estado);
            IconosWindows.Devolver();
        }

        // Muestra la barra de Windows un momento, para usar la bandeja del sistema.
        public static void Asomar()
        {
            if (!oculta) { Nativo.WinMas('B'); return; }
            foreach (IntPtr h in Barras()) Nativo.ShowWindow(h, 8);
            if (asomo == null)
            {
                asomo = new DispatcherTimer();
                asomo.Interval = TimeSpan.FromMilliseconds(400);
                asomo.Tick += delegate { RevisarAsomo(); };
            }
            asomoDesde = DateTime.Now;
            asomo.Start();
            if (CambioAsomo != null) CambioAsomo();
            Nativo.WinMas('B');
        }

        static void RevisarAsomo()
        {
            if ((DateTime.Now - asomoDesde).TotalSeconds < 4) return;
            POINT p;
            Nativo.GetCursorPos(out p);
            foreach (IntPtr h in Barras())
            {
                RECT r;
                Nativo.GetWindowRect(h, out r);
                if (p.X >= r.L && p.X < r.R && p.Y >= r.T - 8 && p.Y < r.B) return;
            }
            string c = Nativo.Clase(Nativo.GetForegroundWindow());
            if (c == "Shell_TrayWnd" || c == "TopLevelWindowForOverflowXamlIsland" || c == "NotifyIconOverflowWindow" || c == "#32768")
                if ((DateTime.Now - asomoDesde).TotalSeconds < 20) return;
            asomo.Stop();
            Reforzar();
            if (CambioAsomo != null) CambioAsomo();
        }

        // ---------------- Vigilante ----------------
        public static void Proteger()
        {
            if (vigilante != null) return;
            if (!oculta) estadoOriginal = Estado();
            LanzarVigilante();
        }

        static void LanzarVigilante()
        {
            try
            {
                ProcessStartInfo i = new ProcessStartInfo(Programa.Ejecutable,
                    "--vigilante " + Process.GetCurrentProcess().Id + " " + estadoOriginal);
                i.UseShellExecute = false;
                Process v = Process.Start(i);
                vigilante = v;
                lanzado = DateTime.Now;
                v.EnableRaisingEvents = true;
                v.Exited += delegate { 
                {
                    if (vigilante != v) return;
                    vigilante = null;
                    if (!oculta && !IconosWindows.Activo) return;
                    // Si algo lo cierra una y otra vez (un antivirus, por ejemplo), no se insiste sin pausa.
                    System.Threading.Thread.Sleep((DateTime.Now - lanzado).TotalSeconds < 10 ? 15000 : 200);
                    if (vigilante == null && (oculta || IconosWindows.Activo)) LanzarVigilante();
                } };
            }
            catch (Exception e) { Registro.Escribir("No se pudo iniciar el vigilante", e); }
        }

        public static void EjecutarVigilante(int pid, int estado)
        {
            // Solo llamadas nativas y un hilo: casi sin memoria y nada que pueda fallar.
            IntPtr padre = Nativo.OpenProcess(0x100001, false, (uint)pid); // esperar + terminar
            if (padre == IntPtr.Zero) { RestaurarA(estado); return; }
            Nativo.RegisterHotKey(IntPtr.Zero, 1, 0x4003, 0x7B); // Ctrl + Alt + F12
            IntPtr[] h = { padre };
            while (Nativo.MsgWaitForMultipleObjects(1, h, false, 0xFFFFFFFF, 0x4FF) == 1)
            {
                Nativo.MSG m;
                while (Nativo.PeekMessage(out m, IntPtr.Zero, 0, 0, 1))
                    if (m.m == 0x0312) Nativo.TerminateProcess(padre, 99);
            }
            RestaurarA(estado);
        }

        // Para "Restaurar barra.bat": funciona aunque no haya nada más abierto.
        public static void RestauracionManual() { RestaurarA(Estado() & ~1); }
    }
}
