// Modelos.cs
// Los datos con los que trabaja la app, vengan de donde vengan:
// del catálogo en línea de CSDb o de una carpeta local con la
// estructura 2026-MM/<tipo>/<fecha - nombre - grupo [id]>/.
//
// Una Demo es una release de tipo demo (Demo, One-File, Basic o
// Fake). Puede estar solo en el catálogo (sin descargar), ya
// descargada en la caché local, o venir de la colección local.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ExploradorCSDb;

// Un fichero de una demo que ya está en disco (caché o colección).
public class FicheroDemo
{
    // Ruta dentro de la carpeta de la demo, p. ej.
    // "The-Pumpkins-Breadbin-of-Horror/side1.d64" si venía en un zip.
    public string RutaRelativa { get; set; } = "";

    // Ruta completa en disco, para lanzarlo o abrirlo.
    public string RutaCompleta { get; set; } = "";

    // Tamaño en bytes.
    public long Bytes { get; set; }

    // Extensión en minúsculas con punto, p. ej. ".d64".
    [JsonIgnore]
    public string Extension => Path.GetExtension(RutaRelativa).ToLowerInvariant();

    // ¿Lo puede lanzar VICE directamente?
    [JsonIgnore]
    public bool EsLanzable => ColeccionLocal.ExtensionesLanzables.Contains(Extension);

    // Texto para la lista de ficheros: nombre y tamaño legible.
    [JsonIgnore]
    public string TextoLista =>
        (EsLanzable ? "▶ " : "    ") + RutaRelativa + "   ·   " + Formato.Tamano(Bytes);
}

// Un enlace de descarga de la ficha de CSDb (aún sin bajar, o ya
// bajado). Los internos son ficheros alojados en csdb.dk; los
// externos apuntan a webs de grupos/parties y la app no los baja
// automáticamente: se pueden abrir en el navegador.
public class EnlaceDescarga
{
    public string Url { get; set; } = "";

    // Nombre de fichero que se deduce de la URL.
    public string NombreFichero { get; set; } = "";

    // Veces descargado según CSDb, si la ficha lo dice.
    public string Descargas { get; set; } = "";

    // Interno = alojado en csdb.dk (getinternalfile.php).
    [JsonIgnore]
    public bool EsInterno =>
        Url.StartsWith("https://csdb.dk/getinternalfile.php/", StringComparison.OrdinalIgnoreCase) ||
        Url.StartsWith("http://csdb.dk/getinternalfile.php/", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public string TextoLista =>
        NombreFichero +
        (EsInterno ? "" : "   (enlace externo)") +
        (Descargas.Length > 0 ? "   ·   " + Descargas + " descargas" : "");
}

// Una demo (release) con todo lo que la app sabe de ella.
public class Demo
{
    // Id interno de CSDb, si se conoce (del catálogo o del [id]
    // del nombre de carpeta local).
    public int? IdCsdb { get; set; }

    public string Nombre { get; set; } = "";
    public string Grupo { get; set; } = "";

    // "C64 Demo", "C64 One-File Demo", "C64 Basic Demo" o "C64 Fake Demo".
    public string Tipo { get; set; } = "";

    // Fecha de release "2026-11-01" (puede venir incompleta de CSDb).
    public string Fecha { get; set; } = "";

    // Mes "2026-11", derivado de la fecha o de la carpeta.
    public string Mes { get; set; } = "";

    // Ficha web en CSDb.
    public string Url { get; set; } = "";

    // Carpeta local de la demo si ya está descargada o viene de la
    // colección local; null si solo está en el catálogo en línea.
    public string? CarpetaLocal { get; set; }

    // Ficheros presentes en disco (vacío si no está descargada).
    public List<FicheroDemo> Ficheros { get; set; } = new List<FicheroDemo>();

    // Enlaces de descarga de la ficha en línea (vacío hasta que se
    // pide la ficha, o si viene de la colección local).
    public List<EnlaceDescarga> Enlaces { get; set; } = new List<EnlaceDescarga>();

    // En la búsqueda global en todo CSDb, por qué coincidió:
    // "demo" (nombre de la release), "grupo" (grupo que la
    // publicó) o "demo y grupo". Vacío fuera de la búsqueda
    // global. No se guarda en ninguna caché: es solo para
    // enseñar en la lista de resultados.
    [JsonIgnore]
    public string CoincidenciaBusqueda { get; set; } = "";

    // Datos extra de la ficha en línea (webservice XML).
    public string? UrlCaptura { get; set; }     // captura de pantalla
    public string? RutaCaptura { get; set; }    // captura ya en caché
    public string? Evento { get; set; }         // party donde salió
    public string? Puesto { get; set; }         // puesto en la compo
    public List<string> Creditos { get; set; } = new List<string>();
    public bool FichaCargada { get; set; }      // ya se pidió la ficha

    // ¿Está en disco y tiene algo lanzable?
    [JsonIgnore]
    public bool Descargada => CarpetaLocal != null && Ficheros.Count > 0;

    // El fichero que se lanza con doble clic / botón principal.
    // Criterio (documentado también en el README):
    //   1. Por formato: disco (.d64/.g64/.x64, luego .d81) antes
    //      que cartucho (.crt), antes que programa (.prg), antes
    //      que cinta (.t64/.tap). Una demo multidisco o con
    //      cargador se lanza desde su disco; el .prg suelto suele
    //      ser la versión one-file o un extra.
    //   2. Dentro del mismo formato, el primer disco gana:
    //      side1/disk1/disco1/part1 o sufijo -a/_a/(a) suben,
    //      side2..9/disk2..9 bajan.
    //   3. A igualdad, ruta más corta y luego orden alfabético.
    [JsonIgnore]
    public FicheroDemo? FicheroPrincipal
    {
        get
        {
            var lanzables = Ficheros.Where(f => f.EsLanzable).ToList();
            if (lanzables.Count == 0) return null;
            return lanzables
                .OrderBy(f => PrioridadFormato(f.Extension))
                .ThenBy(f => PrioridadDisco(f.RutaRelativa))
                .ThenBy(f => f.RutaRelativa.Length)
                .ThenBy(f => f.RutaRelativa, StringComparer.OrdinalIgnoreCase)
                .First();
        }
    }

    private static int PrioridadFormato(string extension) => extension switch
    {
        ".d64" or ".g64" or ".x64" => 0,
        ".d81" => 1,
        ".crt" => 2,
        ".prg" => 3,
        ".t64" => 4,
        ".tap" => 5,
        _ => 9,
    };

    private static int PrioridadDisco(string ruta)
    {
        string nombre = Path.GetFileNameWithoutExtension(ruta).ToLowerInvariant();
        // Primer disco explícito: side1, disk 1, disco1, part1, cd1...
        if (Regex.IsMatch(nombre, @"(side|disk|disco|part|parte|cd|d)[\s._-]?1\b")) return 0;
        // Sufijo de cara A: -a, _a, (a), [a] al final.
        if (Regex.IsMatch(nombre, @"[\s._-][aA]$|[\(\[]a[\)\]]$")) return 0;
        // Discos siguientes: side2..9, disk2..9...
        if (Regex.IsMatch(nombre, @"(side|disk|disco|part|parte|cd)[\s._-]?[2-9]\b")) return 2;
        return 1;
    }

    // Nombre de carpeta con el mismo formato que la colección del
    // HP: "2026-11-01 - Rings Of Medusa - AMID [265613]".
    // La caché de descargas usa esta estructura para que todo sea
    // compatible con la colección local.
    public string NombreCarpeta()
    {
        // Fecha completa si la hay; si solo hay año y mes, el
        // día 01 como relleno; si solo hay año (demos antiguas
        // de la búsqueda global), el año tal cual.
        string fecha = Fecha.Length >= 10 ? Fecha
            : Mes.Length == 7 ? Mes + "-01"
            : Fecha.Length >= 4 ? Fecha
            : "sin-fecha";
        string texto = fecha + " - " + Nombre +
                       (Grupo.Length > 0 ? " - " + Grupo : "") +
                       (IdCsdb.HasValue ? " [" + IdCsdb.Value + "]" : "");
        return ColeccionLocal.LimpiarNombre(texto, 110);
    }

    // Ruta que ocuparía (u ocupa) en una raíz de colección/caché:
    // <raíz>/2026-11/C64 Basic Demo/2026-11-01 - ... [265613]/
    // Una demo de la búsqueda global aún sin ficha no conoce su
    // mes ni su tipo, y alguna antigua solo tiene año en CSDb:
    // en ese caso la carpeta va bajo «sin-fecha» para no mezclar
    // rutas a medias (al pedir la ficha se rellenan mes y tipo
    // y la ruta ya es la normal).
    public string RutaEnRaiz(string raiz) =>
        Path.Combine(raiz,
            Mes.Length == 7 ? Mes : "sin-fecha",
            Tipo.Length > 0 ? Tipo : "C64 Demo",
            NombreCarpeta());

    // Textos de la fila en la lista de demos. Los huecos se
    // saltan: un resultado de búsqueda global sin ficha aún no
    // tiene grupo, fecha ni tipo, pero sí su coincidencia.
    [JsonIgnore]
    public string TextoTitulo => Nombre;
    [JsonIgnore]
    public string TextoSubtitulo => string.Join("  ·  ",
        new[]
        {
            Grupo, Fecha, Tipo,
            CoincidenciaBusqueda.Length > 0
                ? "coincide por " + CoincidenciaBusqueda : "",
            Descargada ? "en disco" : "",
        }.Where(parte => parte.Length > 0));
}

// Formatos de texto pequeños compartidos por la interfaz.
public static class Formato
{
    // Tamaño legible: 508 B, 174,8 KiB, 3,2 MiB (coma decimal).
    public static string Tamano(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        double valor = bytes;
        string[] unidades = { "KiB", "MiB", "GiB" };
        int i = -1;
        while (valor >= 1024 && i < unidades.Length - 1)
        {
            valor /= 1024;
            i++;
        }
        return valor.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("es-ES"))
               + " " + unidades[i];
    }

    // Nombre del mes en español para los selectores: "noviembre 2026".
    public static string NombreMes(string mes)
    {
        string[] nombres = { "enero", "febrero", "marzo", "abril", "mayo", "junio",
                             "julio", "agosto", "septiembre", "octubre",
                             "noviembre", "diciembre" };
        var partes = mes.Split('-');
        if (partes.Length == 2 &&
            int.TryParse(partes[1], out int m) && m >= 1 && m <= 12)
            return nombres[m - 1] + " " + partes[0];
        return mes;
    }
}
