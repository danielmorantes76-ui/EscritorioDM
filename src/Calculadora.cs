// Cálculos y conversiones directamente en el buscador: "12*(3+4)^2", "15% de 200", "150 psi a bar".
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EscritorioDM
{
    class Calculadora
    {
        string s;
        int i;

        public static string Resolver(string t)
        {
            t = t.Trim().ToLowerInvariant();
            string c = Convertir(t);
            if (c != null) return c;
            if (!t.Any(char.IsDigit) || !t.Any(x => "+-*/^×÷(%".IndexOf(x) >= 0)) return null;
            try
            {
                Calculadora k = new Calculadora { s = t.Replace("% de ", "%*").Replace(" ", "").Replace(',', '.').Replace('×', '*').Replace('÷', '/') };
                double v = k.Suma();
                if (k.i != k.s.Length || double.IsNaN(v) || double.IsInfinity(v)) return null;
                return Num(v);
            }
            catch (FormatException) { return null; }
        }

        static string Num(double v) { return v.ToString("0.##########", CultureInfo.CurrentCulture); }
        static string Corto(double v) { return v == 0 ? "0" : Math.Abs(v) >= 1e-3 && Math.Abs(v) < 1e9 ? double.Parse(v.ToString("G7", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture).ToString("0.#######", CultureInfo.CurrentCulture) : v.ToString("G6", CultureInfo.CurrentCulture); }

        char C { get { return i < s.Length ? s[i] : '\0'; } }

        double Suma()
        {
            double v = Producto();
            while (C == '+' || C == '-') v = s[i++] == '+' ? v + Producto() : v - Producto();
            return v;
        }

        double Producto()
        {
            double v = Signo();
            while (C == '*' || C == '/') v = s[i++] == '*' ? v * Signo() : v / Signo();
            return v;
        }

        double Signo()
        {
            if (C == '-') { i++; return -Signo(); }
            if (C == '+') { i++; return Signo(); }
            double b = Atomo();
            while (C == '%') { i++; b /= 100; } // 15% de 200, 80*25%
            if (C == '^') { i++; return Math.Pow(b, Signo()); }
            return b;
        }

        double Atomo()
        {
            if (C == '(')
            {
                i++;
                double v = Suma();
                if (C != ')') throw new FormatException();
                i++;
                return v;
            }
            int a = i;
            if (char.IsLetter(C))
            {
                while (char.IsLetter(C)) i++;
                string n = s.Substring(a, i - a);
                if (n == "pi") return Math.PI;
                if (n == "e") return Math.E;
                if (C != '(') throw new FormatException();
                double v = Atomo();
                switch (n)
                {
                    case "raiz": case "sqrt": return Math.Sqrt(v);
                    case "sin": case "sen": return Math.Sin(v * Math.PI / 180); // en grados
                    case "cos": return Math.Cos(v * Math.PI / 180);
                    case "tan": return Math.Tan(v * Math.PI / 180);
                    case "ln": return Math.Log(v);
                    case "log": return Math.Log10(v);
                }
                throw new FormatException();
            }
            while (char.IsDigit(C) || C == '.') i++;
            if (a == i) throw new FormatException();
            return double.Parse(s.Substring(a, i - a), CultureInfo.InvariantCulture);
        }

        static readonly Dictionary<string, double>[] Unidades =
        {
            U("mm", 1e-3, "cm", 1e-2, "m", 1, "km", 1e3, "in", .0254, "pulg", .0254, "ft", .3048, "mi", 1609.344),
            U("pa", 1, "kpa", 1e3, "mpa", 1e6, "bar", 1e5, "psi", 6894.757293168, "atm", 101325, "kg/cm2", 98066.5),
            U("g", 1e-3, "kg", 1, "t", 1e3, "lb", .45359237, "oz", .028349523125),
            U("n", 1, "kn", 1e3, "kgf", 9.80665, "lbf", 4.4482216152605),
            U("ml", 1e-3, "l", 1, "m3", 1e3, "gal", 3.785411784, "ft3", 28.316846592)
        };

        static Dictionary<string, double> U(params object[] p)
        {
            Dictionary<string, double> d = new Dictionary<string, double>();
            for (int i = 0; i < p.Length; i += 2) d[(string)p[i]] = Convert.ToDouble(p[i + 1]);
            return d;
        }

        static string Convertir(string t)
        {
            string[] p = t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 4 || (p[2] != "a" && p[2] != "en" && p[2] != "to")) return null;
            double v;
            if (!double.TryParse(p[0].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null;
            string de = p[1].TrimStart('°'), a = p[3].TrimStart('°');
            string temp = "cfk";
            if (de.Length == 1 && a.Length == 1 && temp.Contains(de) && temp.Contains(a))
            {
                double c = de == "c" ? v : de == "f" ? (v - 32) / 1.8 : v - 273.15;
                return Corto(a == "c" ? c : a == "f" ? c * 1.8 + 32 : c + 273.15) + " " + (a == "k" ? "K" : "°" + a.ToUpper());
            }
            foreach (Dictionary<string, double> u in Unidades)
                if (u.ContainsKey(de) && u.ContainsKey(a)) return Corto(v * u[de] / u[a]) + " " + p[3];
            return null;
        }
    }
}
