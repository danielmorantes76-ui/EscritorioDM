// Eventos, festivos y recordatorios. Todo queda en tu equipo: %APPDATA%\EscritorioDM\eventos.json
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace EscritorioDM
{
    [DataContract]
    class Evento
    {
        [DataMember] public string Id, Titulo, Lugar, Notas;
        [DataMember] public string Inicio;        // 2026-12-18T14:30, hora local
        [DataMember] public int Minutos;          // duración
        [DataMember] public bool TodoElDia;
        [DataMember] public int Dias;             // solo si es de todo el día
        [DataMember] public string Repetir;       // "", dia, semana, mes, año
        [DataMember] public int Aviso;            // minutos antes; -1 sin aviso
        [DataMember] public int Color;
        [DataMember] public List<string> Excepto; // días borrados de una serie

        const string F = "yyyy-MM-ddTHH:mm";
        public DateTime Desde
        {
            get { DateTime d; return DateTime.TryParseExact(Inicio, F, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.Today; }
            set { Inicio = value.ToString(F, CultureInfo.InvariantCulture); }
        }

        // ¿Empieza una repetición este día?
        bool Empieza(DateTime dia)
        {
            DateTime i = Desde.Date;
            if (dia < i || (Excepto != null && Excepto.Contains(dia.ToString("yyyy-MM-dd")))) return false;
            if (dia == i) return true;
            // Si el mes no tiene ese día (31, 29 de febrero) se usa el último.
            int d = Math.Min(i.Day, DateTime.DaysInMonth(dia.Year, dia.Month));
            switch (Repetir)
            {
                case "dia": return true;
                case "semana": return dia.DayOfWeek == i.DayOfWeek;
                case "mes": return dia.Day == d;
                case "año": return dia.Month == i.Month && dia.Day == d;
                default: return false;
            }
        }

        // Día en que empezó la repetición que cubre "dia", o null.
        public DateTime? Cubre(DateTime dia)
        {
            for (int k = 0; k < (TodoElDia ? Math.Max(1, Dias) : 1); k++) if (Empieza(dia.AddDays(-k))) return dia.AddDays(-k);
            return null;
        }

        public Brush Pincel { get { return new SolidColorBrush(Agenda.Colores[Math.Abs(Color) % Agenda.Colores.Length]); } }
        public Evento Copia() { Evento e = (Evento)MemberwiseClone(); if (Excepto != null) e.Excepto = new List<string>(Excepto); return e; }
    }

    static class Agenda
    {
        public static readonly Color[] Colores =
        {
            Color.FromRgb(10, 132, 255), Color.FromRgb(48, 200, 90), Color.FromRgb(255, 159, 10), Color.FromRgb(255, 69, 88), Color.FromRgb(175, 100, 245), Color.FromRgb(40, 190, 200)
        };
        public static List<Evento> Eventos = new List<Evento>();
        public static event Action Cambio;
        static DispatcherTimer reloj;
        static DateTime ultimo;
        static string Archivo { get { return Path.Combine(Config.Carpeta, "eventos.json"); } }

        public static void Iniciar()
        {
            try
            {
                if (File.Exists(Archivo))
                    using (FileStream f = File.OpenRead(Archivo)) Eventos = (List<Evento>)new DataContractJsonSerializer(typeof(List<Evento>)).ReadObject(f) ?? Eventos;
            }
            catch (Exception e)
            {
                // Nunca se pisa un archivo que no se pudo leer.
                Registro.Escribir("eventos.json", e);
                try { File.Copy(Archivo, Archivo + "." + DateTime.Now.Ticks + ".copia"); } catch { }
            }
            ultimo = DateTime.Now.AddMinutes(-5);
            reloj = new DispatcherTimer(DispatcherPriority.Background);
            reloj.Tick += delegate { Revisar(); };
            Revisar();
            SystemEvents.PowerModeChanged += delegate(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) reloj.Dispatcher.BeginInvoke(new Action(Revisar)); };
            SystemEvents.TimeChanged += delegate { reloj.Dispatcher.BeginInvoke(new Action(Revisar)); };
        }

        static void Guardar()
        {
            try
            {
                Directory.CreateDirectory(Config.Carpeta);
                string t = Archivo + ".tmp";
                using (FileStream f = File.Create(t)) new DataContractJsonSerializer(typeof(List<Evento>)).WriteObject(f, Eventos);
                if (File.Exists(Archivo)) File.Replace(t, Archivo, null); else File.Move(t, Archivo);
            }
            catch (Exception e) { Registro.Escribir("No se pudieron guardar los eventos", e); Dialogo.Preguntar("No se pudo guardar el evento", e.Message, "Entendido", null); }
            if (Cambio != null) Cambio();
            Revisar();
        }

        public static void Poner(Evento e)
        {
            if (string.IsNullOrEmpty(e.Id)) e.Id = Guid.NewGuid().ToString("N");
            int i = Eventos.FindIndex(x => x.Id == e.Id);
            if (i < 0) Eventos.Add(e); else Eventos[i] = e;
            Guardar();
        }

        public static void Avisar() { if (Cambio != null) Cambio(); }

        public static void Quitar(Evento e) { Eventos.RemoveAll(x => x.Id == e.Id); Guardar(); }

        public static List<Evento> Del(DateTime dia)
        {
            return Eventos.Where(e => e.Cubre(dia.Date) != null).OrderBy(e => e.TodoElDia ? 0 : 1).ThenBy(e => e.Desde.TimeOfDay).ToList();
        }

        // Calcula el próximo aviso y duerme hasta entonces: no revisa a cada rato.
        static void Revisar()
        {
            if (reloj == null) return;
            reloj.Stop();
            DateTime ahora = DateTime.Now, prox = ahora.AddHours(1);
            if (ultimo > ahora) ultimo = ahora;
            foreach (Evento e in Eventos)
            {
                if (e.Aviso < 0) continue;
                for (int k = 0; k <= e.Aviso / 1440 + 2; k++)
                {
                    DateTime dia = ahora.Date.AddDays(k - 1);
                    DateTime? c = e.Cubre(dia);
                    if (c == null || c.Value != dia) continue;
                    DateTime t = (e.TodoElDia ? dia.AddHours(9) : dia + e.Desde.TimeOfDay).AddMinutes(-e.Aviso);
                    if (t > ultimo && t <= ahora) Aviso.Mostrar(e, e.TodoElDia ? dia : dia + e.Desde.TimeOfDay);
                    else if (t > ahora && t < prox) prox = t;
                }
            }
            ultimo = ahora;
            reloj.Interval = TimeSpan.FromMilliseconds(Math.Max(200, (prox - DateTime.Now).TotalMilliseconds + 50));
            reloj.Start();
        }
    }

    // Festivos de 247 países, guardados dentro del programa. No consulta internet.
    static class Festivos
    {
        static Dictionary<DateTime, string> tabla;
        static string pais;
        static List<string> paises;

        // Zonas horarias que delatan un viaje: si la del equipo no corresponde al país
        // configurado en Windows, manda la zona.
        static readonly Dictionary<string, string> Zonas = new Dictionary<string, string>
        {
            { "SA Pacific Standard Time", "CO PE EC PA JM" }, { "Romance Standard Time", "ES FR BE DK" }, { "Korea Standard Time", "KR" }, { "Tokyo Standard Time", "JP" },
            { "GMT Standard Time", "GB IE PT" }, { "W. Europe Standard Time", "DE IT NL CH AT SE NO LU" }, { "Central Europe Standard Time", "CZ HU SK SI RS" }, { "Central European Standard Time", "PL HR BA MK" },
            { "Venezuela Standard Time", "VE" }, { "Argentina Standard Time", "AR" }, { "Pacific SA Standard Time", "CL" }, { "E. South America Standard Time", "BR" }, { "SA Western Standard Time", "BO DO PR" },
            { "Central Standard Time (Mexico)", "MX" }, { "Eastern Standard Time", "US CA" }, { "Central Standard Time", "US CA" }, { "Mountain Standard Time", "US CA" }, { "Pacific Standard Time", "US CA" },
            { "Central America Standard Time", "GT CR SV HN NI" }, { "Montevideo Standard Time", "UY" }, { "Paraguay Standard Time", "PY" }, { "Cuba Standard Time", "CU" },
            { "Turkey Standard Time", "TR" }, { "China Standard Time", "CN HK" }, { "India Standard Time", "IN" }, { "AUS Eastern Standard Time", "AU" }, { "New Zealand Standard Time", "NZ" }, { "Arabian Standard Time", "AE" }
        };

        static string auto;
        static DateTime autoEn;
        public static string PaisAuto()
        {
            if (auto == null || (DateTime.Now - autoEn).TotalSeconds > 30 || autoEn > DateTime.Now) { auto = LeerPais(); autoEn = DateTime.Now; }
            return auto;
        }

        static string LeerPais()
        {
            string p = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\International\Geo", "Name", null) as string;
            if (string.IsNullOrEmpty(p) || p.Length != 2) try { p = RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch { p = "CO"; }
            string z;
            if (Zonas.TryGetValue(TimeZoneInfo.Local.Id, out z) && !z.Split(' ').Contains(p)) return z.Substring(0, 2);
            return p;
        }

        public static string Pais { get { return string.IsNullOrEmpty(Config.Actual.Pais) ? PaisAuto() : Config.Actual.Pais; } }
        public static string NombrePais(string c) { try { return new RegionInfo(c).DisplayName; } catch { return c; } }

        static IEnumerable<string> Lineas()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("festivos.gz"))
            using (GZipStream g = new GZipStream(s, CompressionMode.Decompress))
            using (StreamReader r = new StreamReader(g, Encoding.UTF8))
            {
                string l;
                while ((l = r.ReadLine()) != null) yield return l;
            }
        }

        public static List<string> Paises { get { return paises ?? (paises = Lineas().Where(l => l[0] == '#').Select(l => l.Substring(1)).ToList()); } }

        public static string Del(DateTime d)
        {
            string p = Pais;
            if (tabla == null || pais != p)
            {
                Dictionary<DateTime, string> t = new Dictionary<DateTime, string>();
                try
                {
                    bool dentro = false;
                    foreach (string l in Lineas())
                    {
                        if (l[0] == '#') { if (dentro) break; dentro = l == "#" + p; continue; }
                        if (dentro) t[DateTime.ParseExact(l.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture)] = l.Substring(9);
                    }
                }
                catch (Exception e) { Registro.Escribir("Festivos", e); }
                tabla = t;
                pais = p;
            }
            string n;
            return tabla.TryGetValue(d.Date, out n) ? n : null;
        }
    }

    // Recordatorio arriba a la derecha.
    class Aviso : VentanaBase
    {
        static readonly List<Aviso> abiertos = new List<Aviso>();
        readonly int puesto; // el primer hueco libre: así no se montan al cerrar uno de los de arriba

        public static void Mostrar(Evento e, DateTime cuando)
        {
            string d = e.TodoElDia ? Textos.Fecha(cuando) + ", todo el día" : (cuando.Date == DateTime.Today ? "Hoy" : Textos.Fecha(cuando)) + ", " + Textos.Hora(cuando);
            new Aviso(e.Titulo, d + (string.IsNullOrEmpty(e.Lugar) ? "" : " · " + e.Lugar), e.Pincel, delegate
            {
                DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
                t.Tick += delegate { t.Stop(); Mostrar(e, cuando); };
                t.Start();
            }).Salir();
        }

        Aviso(string titulo, string detalle, Brush color, Action posponer) : base(true, true)
        {
            Topmost = true;
            while (abiertos.Any(a => a.puesto == puesto)) puesto++;
            const double W = 344, H = 118;
            Monitor m = Nativo.Monitores().First(x => x.Principal);
            double e = m.Escala, mw = m.Area.Ancho / e, mh = m.Area.Alto / e, s = Estilo.SOMBRA, x0 = mw - W - 10, y = Barra.ALTO + 10 + puesto * (H + 10);
            Poner(m, x0 - s, y - s, W + 2 * s, H + 2 * s);
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            DockPanel d = new DockPanel();
            System.Windows.Shapes.Path p = Trazo.Crear(Trazo.Campana, 20, Brushes.White);
            p.HorizontalAlignment = HorizontalAlignment.Center;
            d.Children.Add(new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(11), Background = color, Child = p, Margin = new Thickness(0, 0, 12, 0) });
            StackPanel t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Estilo.Txt(titulo, 14.5, Estilo.Texto, true));
            t.Children.Add(Estilo.Txt(detalle, 12.5, Estilo.Suave, false));
            d.Children.Add(t);
            g.Children.Add(d);
            System.Windows.Controls.Primitives.UniformGrid b = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-3, 8, -3, 0) };
            b.Children.Add(Boton("Posponer 10 min", delegate { posponer(); Movimiento.Cerrar(this, -12); }));
            b.Children.Add(Boton("Listo", delegate { Movimiento.Cerrar(this, -12); }));
            Grid.SetRow(b, 1);
            g.Children.Add(b);
            FrameworkElement c = Estilo.Cristal(g, 20, new Thickness(14, 12, 14, 12), Vidrio.Pincel(x0, y, mw, mh));
            Content = c;
            Loaded += delegate { Estilo.Aparecer(c, -14); };
            Closed += delegate { abiertos.Remove(this); };
        }

        static Border Boton(string s, Action a)
        {
            TextBlock t = Estilo.Txt(s, 12.5, Estilo.Texto, true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Background = Estilo.Encima, CornerRadius = new CornerRadius(9), Margin = new Thickness(3, 0, 3, 0), Child = Estilo.Boton(t, new Thickness(6, 5, 6, 6), 9, a) };
        }

        void Salir() { abiertos.Add(this); Show(); System.Media.SystemSounds.Asterisk.Play(); }
    }
}
