// Preferencias del usuario: %APPDATA%\EscritorioDM\config.json
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Win32;

namespace EscritorioDM
{
    [DataContract]
    class Fijado
    {
        [DataMember] public string Nombre;
        [DataMember] public string AppId;    // identificador de la app en Windows
        [DataMember] public string Ruta;     // archivo, carpeta, .exe o .lnk
        [DataMember] public string Destino;  // .exe al que apunta (para reconocer sus ventanas)
        [DataMember] public List<Fijado> Grupo; // si no es nulo, es un grupo
        [DataMember] public bool Separador;
        [DataMember] public string Clave;       // identifica a los grupos

        public string RutaIcono { get { return AppId != null ? AppId.StartsWith("dm:") ? AppId : "shell:AppsFolder\\" + AppId : Ruta; } }
    }

    [DataContract]
    class Ciudad
    {
        [DataMember] public string Nombre;
        [DataMember] public string Zona;
    }

    [DataContract]
    class Config
    {
        [DataMember] public bool Iniciado;
        [DataMember] public bool OcultarBarraWindows;
        [DataMember] public bool TeclaWindows;
        [DataMember] public bool AutoOcultarDock;
        [DataMember] public double TamIcono;
        [DataMember] public double Aumento;
        [DataMember] public int Version;
        [DataMember] public bool SinPresentacion;
        [DataMember] public bool SinPrevias;
        [DataMember] public bool DockSoloPrincipal;   // falso: un dock en cada pantalla
        [DataMember] public bool DockPorPantalla;     // cada dock muestra solo las ventanas de su pantalla
        [DataMember] public int EstiloFicha;   // 0 vidrio, 1 claro
        [DataMember] public List<string> Favoritos;
        [DataMember] public Dictionary<string, string> Lugares; // escritorio: ruta -> pantalla|columna|fila
        [DataMember] public bool SinBandeja, SinEscritorio, SinAltTab, SinIndicador, CalendarioSemana;
        [DataMember] public List<string> Quitados; // iconos que no se muestran aquí; sus archivos siguen en el escritorio real
        [DataMember] public List<string> Reabrir;  // ventanas propias que vuelven tras reiniciarse solo
        [DataMember] public int ColorCarpetas;
        [DataMember] public Dictionary<string, int> Carpetas; // ruta -> color propio
        [DataMember] public List<Widget> Widgets;
        [DataMember] public bool SonidoAbierto;   // el panel rápido recuerda si se desplegó el sonido
        [DataMember] public string Eq;             // nombre del ajuste elegido
        [DataMember] public double[] EqMio;        // el hecho a mano
        [DataMember] public bool OcultarIconos;   // escritorio limpio: solo el fondo
        [DataMember] public List<string> Ocultas;  // apps que no se muestran en Inicio
        [DataMember] public string Pais;          // vacío = automático
        [DataMember] public bool ExploradorWindows;
        [DataMember] public bool ListaEnArchivos;
        public bool UsarArchivos { get { return !ExploradorWindows; } set { ExploradorWindows = !value; } }
        [DataMember] public bool SinFichas;
        [DataMember] public bool SinEsquina;
        public bool IconosUniformes { get { return !SinFichas; } set { SinFichas = !value; } }
        public bool EsquinaActiva { get { return !SinEsquina; } set { SinEsquina = !value; } }
        [DataMember] public string Tema;     // auto | oscuro | claro
        [DataMember] public bool MostrarCiudades;
        [DataMember] public bool Hora24;
        [DataMember] public List<Ciudad> Ciudades;
        [DataMember] public List<Fijado> Dock;
        [DataMember] public Dictionary<string, int> Usos;

        public static Config Actual;
        public static event Action Cambio;

        public static string Carpeta
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EscritorioDM"); }
        }

        static string Archivo { get { return Path.Combine(Carpeta, "config.json"); } }

        static Config PorDefecto()
        {
            Config c = new Config();
            c.OcultarBarraWindows = true;
            c.TeclaWindows = true;
            c.TamIcono = 52;
            c.Aumento = 1.5;
            c.Tema = "auto";
            c.MostrarCiudades = true;
            c.Hora24 = false;
            return c;
        }

        void Completar()
        {
            if (TamIcono < 32 || TamIcono > 80) TamIcono = 52;
            if (Aumento < 1 || Aumento > 2) Aumento = 1.5;
            if (string.IsNullOrEmpty(Tema)) Tema = "auto";
            if (Lugares == null) Lugares = new Dictionary<string, string>();
            if (Carpetas == null) Carpetas = new Dictionary<string, int>();
            if (Widgets == null) Widgets = new List<Widget>();
            if (Quitados == null) Quitados = new List<string>();
            if (Usos == null) Usos = new Dictionary<string, int>();
            if (Ciudades == null) Ciudades = new List<Ciudad>(); // se agregan con clic derecho en el reloj
        }

        public static void Cargar()
        {
            Config c = null;
            try
            {
                if (File.Exists(Archivo))
                    using (FileStream f = File.OpenRead(Archivo))
                        c = (Config)new DataContractJsonSerializer(typeof(Config)).ReadObject(f);
            }
            catch (Exception e)
            {
                Registro.Escribir("Config dañada; se guarda copia y se usan valores por defecto", e);
                try { File.Copy(Archivo, Archivo + ".dañada", true); } catch { }
            }
            if (c == null) c = PorDefecto();
            c.Completar();
            Actual = c;
        }

        // Escribe primero a un temporal: un apagón nunca deja el archivo a medias.
        public void Guardar()
        {
            try
            {
                Directory.CreateDirectory(Carpeta);
                string tmp = Archivo + ".tmp";
                using (FileStream f = File.Create(tmp))
                    new DataContractJsonSerializer(typeof(Config)).WriteObject(f, this);
                if (File.Exists(Archivo)) File.Replace(tmp, Archivo, null);
                else File.Move(tmp, Archivo);
            }
            catch (Exception e) { Registro.Escribir("No se pudo guardar la configuración", e); }
        }

        // Para cambios menudos: se juntan y se escriben una vez, sin frenar lo que se está abriendo.
        static System.Windows.Threading.DispatcherTimer luego;
        public void GuardarLuego()
        {
            if (luego == null)
            {
                luego = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
                luego.Tick += delegate { luego.Stop(); Actual.Guardar(); };
            }
            luego.Stop();
            luego.Start();
        }
        public static void GuardarPendiente() { if (luego != null && luego.IsEnabled) { luego.Stop(); Actual.Guardar(); } }

        public void Aplicar()
        {
            Guardar();
            if (Cambio != null) Cambio();
        }

        public void SumarUso(string clave)
        {
            if (string.IsNullOrEmpty(clave)) return;
            int n;
            Usos.TryGetValue(clave, out n);
            Usos[clave] = n + 1;
            GuardarLuego();
        }

        public int UsosDe(string clave)
        {
            int n;
            return clave != null && Usos.TryGetValue(clave, out n) ? n : 0;
        }

        const string RUN = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool InicioConWindows
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RUN))
                    return k != null && k.GetValue("EscritorioDM") != null;
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RUN))
                {
                    if (value) k.SetValue("EscritorioDM", "\"" + Programa.Ejecutable + "\"");
                    else k.DeleteValue("EscritorioDM", false);
                }
            }
        }
    }

    static class Registro
    {
        static readonly object llave = new object();

        public static void Escribir(string texto, Exception e)
        {
            try
            {
                lock (llave)
                {
                    Directory.CreateDirectory(Config.Carpeta);
                    string f = Path.Combine(Config.Carpeta, "errores.log");
                    if (File.Exists(f) && new FileInfo(f).Length > 500000) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + texto
                        + (e == null ? "" : "\r\n" + e) + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
        }
    }
}
