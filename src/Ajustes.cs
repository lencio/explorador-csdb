// Ajustes.cs
// Ajustes de la app guardados en un JSON pequeño: fuente (en línea
// o carpeta local), carpeta de la colección local, carpeta caché
// de descargas, ruta de VICE y último mes mirado.
//
// Dónde vive el JSON:
//   - Si junto al ejecutable ya existe un ajustes.json, se usa ese
//     (modo portable: la app y sus ajustes viajan juntos).
//   - Si no, en la carpeta de datos del usuario:
//       Windows: %APPDATA%\ExploradorCSDb\
//       macOS:   ~/Library/Application Support/ExploradorCSDb/
//       Linux:   ~/.config/ExploradorCSDb/
//   En esa misma carpeta de datos van las cachés de catálogo,
//   fichas y capturas; la caché de demos descargadas también por
//   defecto (subcarpeta "cache"), aunque se puede cambiar.

using System;
using System.IO;
using System.Text.Json;

namespace ExploradorCSDb;

public class Ajustes
{
    // "enlinea" (catálogo de csdb.dk) o "local" (carpeta CSDB).
    public string Fuente { get; set; } = "enlinea";

    // Carpeta raíz de la colección local (la carpeta CSDB).
    public string CarpetaLocal { get; set; } = "";

    // Carpeta caché donde se descargan las demos al lanzarlas.
    // Vacío = la de por defecto en la carpeta de datos.
    public string CarpetaCache { get; set; } = "";

    // Ruta manual de VICE (x64sc). Vacío = autodetectar.
    public string RutaVice { get; set; } = "";

    // Último mes mirado en línea, "2026-11".
    public string Mes { get; set; } = "";

    // Contacto opcional para el User-Agent que pide CSDb en sus
    // reglas del webservice (nombre del programa + cómo contactar).
    // Vacío = solo "ExploradorCSDb/1.1 (LencioAsimov)".
    public string Contacto { get; set; } = "";

    // Carpeta de datos de la app (cachés y ajustes). Se puede
    // forzar con la variable de entorno EXPLORADORCSDb_DATOS,
    // útil para pruebas sin tocar los datos reales.
    public static string CarpetaDatos
    {
        get
        {
            string? forzada = Environment.GetEnvironmentVariable("EXPLORADORCSDB_DATOS");
            if (!string.IsNullOrWhiteSpace(forzada)) return forzada;
            string baseDatos = Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData);
            return Path.Combine(baseDatos, "ExploradorCSDb");
        }
    }

    // Caché de demos descargadas que se usa de verdad.
    public string CacheEfectiva =>
        CarpetaCache.Length > 0 ? CarpetaCache : Path.Combine(CarpetaDatos, "cache");

    // Subcarpetas de caché de catálogo/fichas/capturas.
    public static string CacheCatalogo => Path.Combine(CarpetaDatos, "cache-catalogo");
    public static string CacheFichas => Path.Combine(CarpetaDatos, "cache-fichas");
    public static string CacheCapturas => Path.Combine(CarpetaDatos, "cache-capturas");

    // Ruta del JSON de ajustes según la regla portable/datos.
    private static string RutaAjustes
    {
        get
        {
            string juntoAlExe = Path.Combine(AppContext.BaseDirectory, "ajustes.json");
            if (File.Exists(juntoAlExe)) return juntoAlExe;
            return Path.Combine(CarpetaDatos, "ajustes.json");
        }
    }

    // Lee los ajustes; si no hay fichero o está dañado, devuelve
    // los de por defecto sin fallar.
    public static Ajustes Cargar()
    {
        try
        {
            string ruta = RutaAjustes;
            if (File.Exists(ruta))
            {
                var ajustes = JsonSerializer.Deserialize<Ajustes>(
                    File.ReadAllText(ruta));
                if (ajustes != null) return ajustes;
            }
        }
        catch
        {
            // Ajustes ilegibles: se sigue con los de por defecto.
        }
        return new Ajustes();
    }

    // Guarda los ajustes creando la carpeta si hace falta.
    public void Guardar()
    {
        try
        {
            string ruta = RutaAjustes;
            Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            File.WriteAllText(ruta, JsonSerializer.Serialize(this,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Si no se puede guardar (carpeta de solo lectura), la
            // app sigue funcionando; solo no recordará los ajustes.
        }
    }
}
