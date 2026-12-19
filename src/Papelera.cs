// Lee y restaura elementos de la papelera. Windows guarda cada uno en dos archivos:
// $Rxxxx (el contenido) y $Ixxxx (la ficha: ruta original, tamaño y fecha).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace EscritorioDM
{
    class FichaPapelera
    {
        public string Original;
        public long Tam;
        public DateTime Fecha;
    }

    static class Papelera
    {
        public static event Action Cambio; // llega en otro hilo
        public static volatile bool Llena;
        static readonly List<FileSystemWatcher> vigias = new List<FileSystemWatcher>();
        static Timer pronto, repaso;

        // Es la misma papelera de Windows: se mira la carpeta que guarda en cada disco para este usuario.
        static List<string> Carpetas()
        {
            string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
            List<string> l = new List<string>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try { string c = Path.Combine(d.Name, "$Recycle.Bin", sid); if (d.DriveType == DriveType.Fixed && Directory.Exists(c)) l.Add(c); } catch { }
            return l;
        }

        public static void Vigilar()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    pronto = new Timer(delegate { Revisar(); });
                    foreach (string c in Carpetas())
                    {
                        FileSystemWatcher v = new FileSystemWatcher(c);
                        FileSystemEventHandler f = delegate { pronto.Change(300, Timeout.Infinite); };
                        v.Created += f; v.Deleted += f;
                        v.Error += delegate { pronto.Change(1000, Timeout.Infinite); };
                        v.InternalBufferSize = 32768;
                        v.EnableRaisingEvents = true;
                        vigias.Add(v);
                    }
                    Revisar();
                    repaso = new Timer(delegate { Repasar(); }, null, 60000, 60000);
                }
                catch (Exception e) { Registro.Escribir("Vigilar papelera", e); }
            });
        }

        public static void Revisar()
        {
            Llena = HayAlgo();
            if (Cambio != null) Cambio();
        }

        // Por si se perdió un aviso (al vaciar miles de archivos de golpe, por ejemplo).
        static void Repasar()
        {
            bool si = HayAlgo();
            if (si != Llena) Revisar();
        }

        [StructLayout(LayoutKind.Sequential)] struct CUENTA { public int cb; public long bytes, n; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string raiz, ref CUENTA c);

        // A veces quedan fichas sueltas ($I) de archivos que ya no están: Windows no las muestra
        // y aquí tampoco cuentan. Solo vale la ficha que conserva su contenido ($R).
        static bool HayAlgo()
        {
            bool si = false;
            foreach (string c in Carpetas())
                try { if (Directory.EnumerateFiles(c, "$I*").Any(ConContenido)) { si = true; break; } } catch { }
            if (!si) return false;
            CUENTA q = new CUENTA { cb = Marshal.SizeOf(typeof(CUENTA)) };
            return SHQueryRecycleBin(null, ref q) != 0 || q.n > 0; // la última palabra la tiene Windows
        }

        static bool ConContenido(string ficha)
        {
            string r = Path.Combine(Path.GetDirectoryName(ficha), "$R" + Path.GetFileName(ficha).Substring(2));
            return (File.Exists(r) || Directory.Exists(r)) && Leer(r) != null;
        }

        public static bool Es(string r)
        {
            return r != null && Path.GetFileName(r).StartsWith("$R", StringComparison.OrdinalIgnoreCase) && r.IndexOf("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string RutaFicha(string r) { return Path.Combine(Path.GetDirectoryName(r), "$I" + Path.GetFileName(r).Substring(2)); }

        public static FichaPapelera Leer(string r)
        {
            try
            {
                if (!Es(r) || !File.Exists(RutaFicha(r))) return null;
                byte[] b = File.ReadAllBytes(RutaFicha(r));
                if (b.Length < 28) return null;
                long v = BitConverter.ToInt64(b, 0);
                int ini, n;
                if (v == 2) { ini = 28; n = Math.Min(BitConverter.ToInt32(b, 24) * 2, b.Length - 28); } // Windows 10 y 11
                else if (v == 1) { ini = 24; n = b.Length - 24; }
                else return null;
                string s = Encoding.Unicode.GetString(b, ini, n);
                int fin = s.IndexOf('\0');
                if (fin >= 0) s = s.Substring(0, fin);
                if (s.Length < 4 || !Path.IsPathRooted(s)) return null;
                return new FichaPapelera { Original = s, Tam = BitConverter.ToInt64(b, 8), Fecha = DateTime.FromFileTime(BitConverter.ToInt64(b, 16)) };
            }
            catch { return null; }
        }

        // "nombre (2).ext" si el lugar original ya está ocupado.
        public static string Libre(string d)
        {
            string c = Path.GetDirectoryName(d), n = Path.GetFileNameWithoutExtension(d), x = Path.GetExtension(d);
            for (int i = 2; File.Exists(d) || Directory.Exists(d); i++) d = Path.Combine(c, n + " (" + i + ")" + x);
            return d;
        }

        // Lanza una excepción con el motivo si no se puede. La ficha se borra solo cuando lo demás salió bien.
        public static void Restaurar(string r, string destino)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destino));
            if (Directory.Exists(r)) Directory.Move(r, destino); else File.Move(r, destino);
            try { File.Delete(RutaFicha(r)); } catch { }
        }
    }
}
