// Color de las carpetas: uno general y, si se quiere, uno propio para cada una.
// Solo cambia cómo se ven en este programa; las carpetas no se modifican.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace EscritorioDM
{
    static class Carpetas
    {
        public static event Action Cambio;
        public static readonly string[] Nombres = { "Azul", "Turquesa", "Verde", "Amarillo", "Naranja", "Rojo", "Rosa", "Morado", "Gris" };
        public static readonly Color[] Colores =
        {
            Color.FromRgb(84, 170, 240), Color.FromRgb(38, 190, 190), Color.FromRgb(72, 190, 96), Color.FromRgb(245, 197, 58), Color.FromRgb(250, 146, 50),
            Color.FromRgb(238, 84, 84), Color.FromRgb(242, 112, 172), Color.FromRgb(150, 112, 236), Color.FromRgb(142, 150, 166)
        };

        static string K(string r) { return r.TrimEnd('\\').ToLowerInvariant(); }

        public static int General { get { return Valido(Config.Actual.ColorCarpetas); } }
        static int Valido(int i) { return i >= 0 && i < Colores.Length ? i : 0; }

        public static int De(string ruta)
        {
            int i;
            Dictionary<string, int> d = Config.Actual.Carpetas;
            return ruta != null && d != null && d.Count > 0 && d.TryGetValue(K(ruta), out i) ? Valido(i) : General;
        }

        // Cada color es un icono distinto: "dm:azul3".
        public static string Icono(string ruta) { return "dm:azul" + De(ruta); }

        public static void Poner(IEnumerable<string> rutas, int i)
        {
            foreach (string r in rutas) if (i == General) Config.Actual.Carpetas.Remove(K(r)); else Config.Actual.Carpetas[K(r)] = i;
            Avisar();
        }

        public static void PonerGeneral(int i) { Config.Actual.ColorCarpetas = i; Avisar(); }

        // Al mover o cambiar de nombre, el color va con la carpeta.
        public static void Mudar(string de, string a)
        {
            string x = K(de), y = K(a);
            List<string> l = Config.Actual.Carpetas.Keys.Where(k => k == x || k.StartsWith(x + "\\", StringComparison.Ordinal)).ToList();
            foreach (string k in l)
            {
                int c = Config.Actual.Carpetas[k];
                Config.Actual.Carpetas.Remove(k);
                Config.Actual.Carpetas[y + k.Substring(x.Length)] = c;
            }
            if (l.Count > 0) Config.Actual.GuardarLuego();
        }

        static void Avisar()
        {
            Config.Actual.Guardar();
            if (Cambio != null) Cambio();
        }
    }
}
