// Informe para quien prueba el programa: se copia al portapapeles y cada uno decide si lo pega.
// No se envía nada por internet.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using Microsoft.Win32;

namespace EscritorioDM
{
    static class Informe
    {
        static string Texto()
        {
            StringBuilder s = new StringBuilder();
            s.AppendLine("Escritorio DM " + Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
            const string k = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            s.AppendLine(Registry.GetValue(k, "ProductName", "Windows") + " " + (Registry.GetValue(k, "DisplayVersion", null) ?? Registry.GetValue(k, "ReleaseId", "")) + ", compilación " + Registry.GetValue(k, "CurrentBuildNumber", "?") + "." + Registry.GetValue(k, "UBR", "?"));
            s.AppendLine(".NET " + Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Version", "?"));
            s.AppendLine("Pantallas: " + string.Join("; ", Nativo.Monitores().Select(m => m.Area.Ancho + "x" + m.Area.Alto + " al " + Math.Round(m.Escala * 100) + " %")));
            Config c = Config.Actual;
            s.AppendLine("Tema " + c.Tema + ", barra de Windows " + (c.OcultarBarraWindows ? "oculta" : "visible") + ", widgets " + c.Widgets.Count + (c.AutoOcultarDock ? ", dock automático" : ""));
            System.Collections.Generic.List<Suena> son = Mezclador.Leer();
            s.AppendLine("Sonido: " + (son.Count == 0 ? "nada" : string.Join(", ", son.Select(x => x.Nombre + (x.Activo ? " (activo)" : "")))) + (Ecualizador.Instalado ? "; con Equalizer APO" : ""));
            foreach (Suena x in son) x.Soltar();
            string f = Path.Combine(Config.Carpeta, "errores.log");
            s.AppendLine().AppendLine("Últimos errores:");
            string[] l = File.Exists(f) ? File.ReadAllLines(f) : new string[0];
            s.AppendLine(l.Length == 0 ? "ninguno" : string.Join("\r\n", l.Skip(Math.Max(0, l.Length - 60))));
            s.AppendLine().AppendLine("Qué estaba haciendo: ");
            // Sin el nombre de usuario ni el del equipo.
            string t = s.ToString(), u = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (u.Length > 3) t = Cambiar(t, u, "%USERPROFILE%");
            if (Environment.UserName.Length > 2) t = Cambiar(t, Environment.UserName, "(usuario)");
            if (Environment.MachineName.Length > 2) t = Cambiar(t, Environment.MachineName, "(equipo)");
            return t;
        }

        static string Cambiar(string t, string de, string a) { return System.Text.RegularExpressions.Regex.Replace(t, System.Text.RegularExpressions.Regex.Escape(de), a, System.Text.RegularExpressions.RegexOptions.IgnoreCase); }

        public static void Copiar()
        {
            try
            {
                Clipboard.SetText(Texto());
                Dialogo.Preguntar("Informe copiado", "Pégalo en el grupo y cuenta qué estabas haciendo. Si puedes, agrega una captura.\nLleva la versión, tus pantallas y los últimos errores, sin tu nombre de usuario. Puede incluir nombres de archivos: revísalo antes de enviarlo.", "Entendido", null);
            }
            catch (Exception e) { Dialogo.Preguntar("No se pudo copiar el informe", e.Message, "Entendido", null); }
        }
    }
}
