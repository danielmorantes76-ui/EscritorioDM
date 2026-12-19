// Ciudades para los relojes de la barra. Las horas de verano las pone Windows.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EscritorioDM
{
    static class Relojes
    {
        public const int MAXIMO = 6;

        // Zona horaria de Windows : ciudades
        const string TABLA =
            "SA Pacific Standard Time:Bogotá,Medellín,Cali,Barranquilla,Cartagena,Lima,Quito,Guayaquil,Ciudad de Panamá,Kingston;" +
            "Venezuela Standard Time:Caracas,Maracaibo;SA Western Standard Time:La Paz,San Juan,Santo Domingo,Manaos;Pacific SA Standard Time:Santiago de Chile;" +
            "Argentina Standard Time:Buenos Aires,Córdoba,Rosario;Montevideo Standard Time:Montevideo;Paraguay Standard Time:Asunción;E. South America Standard Time:São Paulo,Río de Janeiro,Brasilia;" +
            "Central America Standard Time:San José,Ciudad de Guatemala,San Salvador,Tegucigalpa,Managua;Central Standard Time (Mexico):Ciudad de México,Guadalajara,Monterrey;Eastern Standard Time (Mexico):Cancún;Cuba Standard Time:La Habana;" +
            "Eastern Standard Time:Nueva York,Miami,Washington,Boston,Atlanta,Orlando,Toronto,Montreal;Central Standard Time:Houston,Chicago,Dallas,Nueva Orleans;Mountain Standard Time:Denver,Calgary;US Mountain Standard Time:Phoenix;" +
            "Pacific Standard Time:Los Ángeles,San Francisco,Seattle,Las Vegas,Vancouver;Alaskan Standard Time:Anchorage;Hawaiian Standard Time:Honolulu;" +
            "Romance Standard Time:Madrid,Barcelona,Valencia,Sevilla,París,Lyon,Bruselas,Copenhague;GMT Standard Time:Londres,Dublín,Lisboa,Edimburgo,Las Palmas;" +
            "W. Europe Standard Time:Roma,Milán,Berlín,Múnich,Fráncfort,Ámsterdam,Viena,Zúrich,Ginebra,Estocolmo,Oslo;Central Europe Standard Time:Praga,Budapest,Belgrado;Central European Standard Time:Varsovia,Zagreb;" +
            "GTB Standard Time:Atenas,Bucarest;FLE Standard Time:Kiev,Helsinki;Turkey Standard Time:Estambul;Russian Standard Time:Moscú;Greenwich Standard Time:Reikiavik,Dakar;" +
            "Morocco Standard Time:Casablanca;Egypt Standard Time:El Cairo;South Africa Standard Time:Johannesburgo,Ciudad del Cabo;W. Central Africa Standard Time:Lagos,Argel;E. Africa Standard Time:Nairobi;" +
            "Israel Standard Time:Jerusalén,Tel Aviv;Arab Standard Time:Riad,Kuwait,Doha;Arabian Standard Time:Dubái,Abu Dabi;Iran Standard Time:Teherán;Pakistan Standard Time:Karachi;" +
            "India Standard Time:Nueva Delhi,Bombay,Bangalore;SE Asia Standard Time:Bangkok,Yakarta,Hanói;Singapore Standard Time:Singapur,Kuala Lumpur,Manila;China Standard Time:Pekín,Shanghái,Hong Kong;Taipei Standard Time:Taipéi;" +
            "Korea Standard Time:Seúl,Busan;Tokyo Standard Time:Tokio,Osaka;W. Australia Standard Time:Perth;AUS Eastern Standard Time:Sídney,Melbourne;E. Australia Standard Time:Brisbane;New Zealand Standard Time:Auckland,Wellington;UTC:UTC";

        static List<Ciudad> todas;
        public static List<Ciudad> Todas
        {
            get
            {
                if (todas == null)
                    todas = TABLA.Split(';').SelectMany(l => l.Split(':')[1].Split(',').Select(n => new Ciudad { Nombre = n, Zona = l.Split(':')[0] })).OrderBy(c => c.Nombre, StringComparer.CurrentCulture).ToList();
                return todas;
            }
        }

        public static List<Ciudad> Buscar(string q, int max)
        {
            q = Aplicaciones.Normalizar(q.Trim());
            if (q.Length == 0) return new List<Ciudad>();
            return Todas.Select(c => new { c, n = Aplicaciones.Normalizar(c.Nombre) }).Where(x => x.n.Contains(q)).OrderBy(x => x.n.StartsWith(q) ? 0 : 1).Take(max).Select(x => x.c).ToList();
        }

        public static void Quitar(Ciudad c)
        {
            Config.Actual.Ciudades.Remove(c);
            Config.Actual.Aplicar();
        }

        public static void Agregar(Ciudad c)
        {
            if (Config.Actual.Ciudades.Count >= MAXIMO || Config.Actual.Ciudades.Any(x => x.Nombre == c.Nombre)) return;
            Config.Actual.Ciudades.Add(new Ciudad { Nombre = c.Nombre, Zona = c.Zona });
            Config.Actual.MostrarCiudades = true;
            Config.Actual.Aplicar();
        }
    }
}
