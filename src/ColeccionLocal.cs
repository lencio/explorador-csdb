// ColeccionLocal.cs
// Lectura de una colección local con la estructura que se descarga
// en el HP (y que la propia caché de la app reproduce):
//
//   <raíz>/2026-11/C64 Demo/2026-11-01 - Nombre - Grupo [265512]/
//       info.txt + ficheros de la release (comprimidos ya
//       extraídos o por extraer: .zip/.tar.gz/.gz…,
//       puede haber subcarpetas)
//
// El escaneo es tolerante: meses o tipos que falten, carpetas
// ajenas y releases sin info.txt (se deduce del nombre de la
// carpeta) no rompen nada; simplemente se ignoran o se rellenan
// con lo que haya.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ExploradorCSDb;

public static class ColeccionLocal
{
    // Los cuatro tipos de release que la app considera demos.
    public static readonly string[] TiposDemo =
    {
        "C64 Demo", "C64 One-File Demo", "C64 Basic Demo", "C64 Fake Demo",
    };

    // Extensiones que VICE lanza directamente con -autostart.
    public static readonly HashSet<string> ExtensionesLanzables =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".prg", ".d64", ".d81", ".crt", ".t64", ".tap", ".g64", ".x64",
        };

    // Deja un texto apto para nombre de carpeta/fichero, igual que
    // el script de descarga: caracteres prohibidos a "-", espacios
    // colapsados y longitud máxima.
    public static string LimpiarNombre(string texto, int maximo)
    {
        string limpio = Regex.Replace(texto, @"[/\\:*?""<>|\x00-\x1f]", "-");
        limpio = Regex.Replace(limpio, @"\s+", " ").Trim(' ', '.');
        if (limpio.Length > maximo) limpio = limpio.Substring(0, maximo).Trim(' ', '.');
        return limpio.Length > 0 ? limpio : "sin-nombre";
    }

    // ¿La carpeta contiene meses 2026-MM? Sirve para aceptar tanto
    // la raíz CSDB como su carpeta madre si dentro hay un CSDB/.
    private static bool TieneMeses(string carpeta)
    {
        try
        {
            return Directory.EnumerateDirectories(carpeta)
                .Any(d => Regex.IsMatch(Path.GetFileName(d), @"^\d{4}-\d{2}$"));
        }
        catch
        {
            return false;
        }
    }

    // Ajusta la raíz elegida por el usuario: si apunta a la carpeta
    // madre y dentro hay CSDB/ con meses, usa esa; si apunta a un
    // mes concreto, escanea solo ese mes.
    public static string NormalizarRaiz(string carpeta)
    {
        if (TieneMeses(carpeta)) return carpeta;
        string hija = Path.Combine(carpeta, "CSDB");
        if (Directory.Exists(hija) && TieneMeses(hija)) return hija;
        return carpeta;
    }

    // Escanea la colección y devuelve las demos ordenadas por
    // fecha descendente (y nombre a igualdad).
    public static List<Demo> Escanear(string raizElegida)
    {
        var demos = new List<Demo>();
        if (!Directory.Exists(raizElegida)) return demos;
        string raiz = NormalizarRaiz(raizElegida);

        // Carpetas de mes: o los hijos 2026-MM de la raíz, o la
        // propia raíz si el usuario apuntó a un mes.
        var carpetasMes = new List<string>();
        if (Regex.IsMatch(Path.GetFileName(raiz.TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                @"^\d{4}-\d{2}$"))
        {
            carpetasMes.Add(raiz);
        }
        else
        {
            carpetasMes.AddRange(Directory.EnumerateDirectories(raiz)
                .Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d{4}-\d{2}$")));
        }

        foreach (string carpetaMes in carpetasMes.OrderBy(d => d))
        {
            string mes = Path.GetFileName(carpetaMes);
            foreach (string carpetaTipo in Directory.EnumerateDirectories(carpetaMes))
            {
                string tipo = Path.GetFileName(carpetaTipo);
                foreach (string carpetaDemo in Directory.EnumerateDirectories(carpetaTipo))
                {
                    var demo = LeerCarpetaDemo(carpetaDemo, mes, tipo);
                    if (demo != null) demos.Add(demo);
                }
            }
        }

        return demos
            .OrderByDescending(d => d.Fecha, StringComparer.Ordinal)
            .ThenBy(d => d.Nombre, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Lee una carpeta de demo: info.txt si existe; si no, deduce
    // fecha/nombre/grupo/id del nombre de la carpeta.
    // Devuelve null si la carpeta está vacía del todo (ajena).
    public static Demo? LeerCarpetaDemo(string carpeta, string mes, string tipo)
    {
        var demo = new Demo
        {
            Mes = mes,
            Tipo = tipo,
            CarpetaLocal = carpeta,
            FichaCargada = true, // en local no hay ficha que pedir
        };

        string rutaInfo = Path.Combine(carpeta, "info.txt");
        if (File.Exists(rutaInfo))
        {
            // Formato del script de descarga:
            //   Nombre: ... / Tipo: ... / Fecha: ... / Grupo: ...
            //   CSDb: https://csdb.dk/release/?id=265613
            //   Ficheros: (lista; los ficheros reales se leen del disco)
            foreach (string linea in File.ReadLines(rutaInfo))
            {
                if (linea.StartsWith("Nombre: ")) demo.Nombre = linea.Substring(8).Trim();
                else if (linea.StartsWith("Tipo: ")) demo.Tipo = linea.Substring(6).Trim();
                else if (linea.StartsWith("Fecha: ")) demo.Fecha = linea.Substring(7).Trim();
                else if (linea.StartsWith("Grupo: ")) demo.Grupo = linea.Substring(7).Trim();
                else if (linea.StartsWith("CSDb: ")) demo.Url = linea.Substring(6).Trim();
            }
        }

        // Nombre de carpeta: "2026-11-01 - Nombre - Grupo [265613]".
        // Rellena lo que el info.txt no haya dado (o todo si falta).
        string nombreCarpeta = Path.GetFileName(carpeta);
        var m = Regex.Match(nombreCarpeta,
            @"^(\d{4}-\d{2}-\d{2}) - (.+?)(?: - (.+?))?(?: \[(\d+)\])?$");
        if (m.Success)
        {
            if (demo.Fecha.Length == 0) demo.Fecha = m.Groups[1].Value;
            if (demo.Nombre.Length == 0) demo.Nombre = m.Groups[2].Value.Trim();
            if (demo.Grupo.Length == 0 && m.Groups[3].Success)
                demo.Grupo = m.Groups[3].Value.Trim();
            if (m.Groups[4].Success)
                demo.IdCsdb = int.Parse(m.Groups[4].Value);
        }
        if (demo.Nombre.Length == 0) demo.Nombre = nombreCarpeta;
        if (demo.Fecha.Length == 0) demo.Fecha = mes;
        if (demo.Mes.Length == 0 && demo.Fecha.Length >= 7)
            demo.Mes = demo.Fecha.Substring(0, 7);
        if (demo.Url.Length == 0 && demo.IdCsdb.HasValue)
            demo.Url = "https://csdb.dk/release/?id=" + demo.IdCsdb.Value;

        demo.Ficheros = ListarFicheros(carpeta);
        // Si no hay nada lanzable pero sí comprimidos (.d64.gz y
        // similares, típicos en demos antiguas), se descomprimen
        // en su carpeta y se vuelve a listar.
        if (!demo.Ficheros.Any(f => f.EsLanzable) &&
            demo.Ficheros.Any(f => Descompresor.EsComprimido(f.RutaRelativa)))
        {
            Descompresor.DescomprimirPendientes(carpeta);
            demo.Ficheros = ListarFicheros(carpeta);
        }
        if (demo.Ficheros.Count == 0 && !File.Exists(rutaInfo)) return null;
        return demo;
    }

    // Ficheros reales de la carpeta, recursivo (los comprimidos
    // extraídos
    // dejan subcarpetas), sin info.txt ni basura de macOS.
    public static List<FicheroDemo> ListarFicheros(string carpeta)
    {
        var ficheros = new List<FicheroDemo>();
        if (!Directory.Exists(carpeta)) return ficheros;
        foreach (string ruta in Directory.EnumerateFiles(
                     carpeta, "*", SearchOption.AllDirectories))
        {
            string relativa = Path.GetRelativePath(carpeta, ruta);
            string nombre = Path.GetFileName(ruta);
            if (nombre.Equals("info.txt", StringComparison.OrdinalIgnoreCase)) continue;
            // Marcas de «ya descomprimido» del Descompresor: fuera.
            if (nombre.StartsWith(Descompresor.PrefijoMarca)) continue;
            if (nombre == ".DS_Store") continue;
            if (relativa.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Contains("__MACOSX")) continue;
            ficheros.Add(new FicheroDemo
            {
                RutaRelativa = relativa,
                RutaCompleta = ruta,
                Bytes = new FileInfo(ruta).Length,
            });
        }
        return ficheros
            .OrderByDescending(f => f.EsLanzable)
            .ThenBy(f => f.RutaRelativa, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Escribe el info.txt con el mismo formato del script de
    // descarga, para que la caché y la colección sean compatibles.
    public static void EscribirInfoTxt(Demo demo, IEnumerable<string> lineasFicheros)
    {
        if (demo.CarpetaLocal == null) return;
        var lineas = new List<string>
        {
            "Nombre: " + demo.Nombre,
            "Tipo: " + demo.Tipo,
            "Fecha: " + demo.Fecha,
            "Grupo: " + demo.Grupo,
            "CSDb: " + demo.Url,
            "Ficheros:",
        };
        lineas.AddRange(lineasFicheros);
        File.WriteAllLines(Path.Combine(demo.CarpetaLocal, "info.txt"), lineas);
    }
}
