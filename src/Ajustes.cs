// Ajustes.cs
// Ajustes de la app guardados en un JSON pequeño: fuente (en línea
// o carpeta local), carpeta de la colección local, carpeta caché
// de descargas, ruta de VICE, último mes mirado y datos de
// conexión al MiSTer (IP, usuario y contraseña que introduce el
// usuario en la app; solo viven en local, nunca en el código ni
// en el repositorio). La contraseña va cifrada en el JSON con
// AES-GCM y una clave aleatoria en un fichero separado
// (clave-local.key, ver CifradoContrasena.cs): protege si se
// copia solo el JSON, no si se roba la carpeta completa.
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
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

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

    // Tema de la interfaz: "claro", "oscuro" o "sistema"
    // (seguir el tema del sistema operativo). Por defecto
    // claro, el aspecto de siempre, para no sorprender a
    // quien ya usa la app; se cambia en la cabecera.
    public string Tema { get; set; } = "claro";

    // Deja un valor de tema válido: cualquier cosa rara que
    // venga del JSON (o de una versión futura) cae a claro.
    public static string NormalizarTema(string? tema) =>
        tema?.Trim().ToLowerInvariant() switch
        {
            "oscuro" => "oscuro",
            "sistema" => "sistema",
            _ => "claro",
        };

    // Destino al lanzar: "vice" (este ordenador) o "mister"
    // (la MiSTer por red). Se elige junto al botón de lanzar.
    public string DestinoLanzamiento { get; set; } = "vice";

    // Datos de conexión a la MiSTer, introducidos por el usuario
    // en el diálogo «MiSTer…». Sin valores reales en el código:
    // el usuario de fábrica de MiSTer es root (la contraseña de
    // fábrica es pública y se sugiere en el diálogo, pero aquí
    // no se guarda ninguna hasta que el usuario la escriba).
    public string MisterHost { get; set; } = "";       // IP o nombre
    public int MisterPuerto { get; set; } = 22;        // SSH
    public string MisterUsuario { get; set; } = "root";

    // Contraseña en claro SOLO en memoria mientras la app corre.
    // JsonIgnore: jamás se escribe así en el JSON.
    [JsonIgnore]
    public string MisterContrasena { get; set; } = "";

    // La contraseña tal como va en el JSON: cifrada con AES-GCM
    // y la clave local separada («v1:<base64>», ver
    // CifradoContrasena.cs). Vacío = sin contraseña guardada.
    public string MisterContrasenaCifrada { get; set; } = "";

    // Si la contraseña guardada no se pudo descifrar al cargar
    // (falta la clave, está dañada o el cifrado fue manipulado),
    // aquí queda el motivo en español para enseñarlo y pedir
    // que se reintroduzca. No se guarda en el JSON.
    [JsonIgnore]
    public string? MisterContrasenaError { get; set; }

    // Ruta MGL del core C64 en la MiSTer, sin extensión ni fecha
    // (la documentación MGL: relativa a la raíz de la SD). Si se
    // usa un core renombrado, se cambia aquí.
    public string MisterCoreC64 { get; set; } = "_Computer/C64";

    // Huella SHA256 de la clave de host SSH de la MiSTer, fijada
    // en la primera conexión (TOFU). Si luego cambia, la app se
    // niega a conectar hasta borrarla en el diálogo: así una
    // contraseña no va a parar a otro aparato de la red.
    public string MisterHuellaHost { get; set; } = "";

    // Contacto opcional para el User-Agent que pide CSDb en sus
    // reglas del webservice (nombre del programa + cómo contactar).
    // Vacío = solo "ExploradorCSDb/1.3.4 (LencioAsimov)".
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
    public static string RutaAjustes
    {
        get
        {
            string juntoAlExe = Path.Combine(AppContext.BaseDirectory, "ajustes.json");
            if (File.Exists(juntoAlExe)) return juntoAlExe;
            return Path.Combine(CarpetaDatos, "ajustes.json");
        }
    }

    // Lee los ajustes; si no hay fichero o está dañado, devuelve
    // los de por defecto sin fallar. La contraseña se descifra
    // con la clave local separada; si no se puede, queda vacía
    // y el motivo en MisterContrasenaError (sin crashear).
    // Migración: un ajustes.json antiguo con la contraseña en
    // claro (campo MisterContrasena) se lee, se cifra y se
    // reescribe sin el claro.
    public static Ajustes Cargar()
    {
        try
        {
            string ruta = RutaAjustes;
            if (!File.Exists(ruta)) return new Ajustes();
            var nodo = JsonNode.Parse(File.ReadAllText(ruta)) as JsonObject;
            if (nodo == null) return new Ajustes();

            // Campo antiguo en claro, si lo hubiera. Se retira
            // del nodo antes de deserializar para que jamás
            // vuelva a escribirse así.
            string? contrasenaEnClaro = null;
            if (nodo.TryGetPropertyValue("MisterContrasena", out var legado))
            {
                contrasenaEnClaro = legado?.GetValue<string>();
                nodo.Remove("MisterContrasena");
            }

            var ajustes = nodo.Deserialize<Ajustes>() ?? new Ajustes();
            string cifrada = ajustes.MisterContrasenaCifrada ?? "";
            ajustes.MisterContrasenaCifrada = cifrada;
            if (cifrada.Length > 0)
            {
                try
                {
                    ajustes.MisterContrasena = CifradoContrasena.Descifrar(
                        cifrada, CifradoContrasena.RutaClavePara(ruta));
                }
                catch (InvalidOperationException ex)
                {
                    ajustes.MisterContrasena = "";
                    ajustes.MisterContrasenaError = ex.Message +
                        " Vuelve a introducirla en «MiSTer…».";
                }
                // Si además venía el claro antiguo, se reescribe
                // el JSON sin él (la cifrada manda).
                if (!string.IsNullOrEmpty(contrasenaEnClaro))
                    ajustes.Guardar();
            }
            else if (!string.IsNullOrEmpty(contrasenaEnClaro))
            {
                // Migración del claro antiguo: a memoria y a
                // reescribir cifrado, eliminando el claro.
                ajustes.MisterContrasena = contrasenaEnClaro;
                if (!ajustes.Guardar())
                    ajustes.MisterContrasenaError =
                        "La contraseña antigua en claro no se pudo " +
                        "cifrar al guardar; revisa los permisos de " +
                        "la carpeta de ajustes.";
            }
            return ajustes;
        }
        catch
        {
            // Ajustes ilegibles: se sigue con los de por defecto.
            return new Ajustes();
        }
    }

    // Guarda los ajustes creando la carpeta si hace falta. La
    // contraseña se cifra antes de escribir (clave local
    // separada); en el JSON nunca va en claro. Devuelve false
    // si no se pudo guardar (p. ej. carpeta de solo lectura o
    // clave local dañada): la app sigue funcionando, pero el
    // motivo queda en MisterContrasenaError si es del cifrado.
    public bool Guardar()
    {
        try
        {
            string ruta = RutaAjustes;
            Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            if (MisterContrasena.Length > 0)
            {
                try
                {
                    MisterContrasenaCifrada = CifradoContrasena.Cifrar(
                        MisterContrasena,
                        CifradoContrasena.RutaClavePara(ruta));
                    MisterContrasenaError = null;
                }
                catch (Exception ex)
                {
                    // No se pisa el cifrado anterior ni se escribe
                    // el claro: se guarda el resto y se avisa.
                    MisterContrasenaError =
                        "No pude cifrar la contraseña para guardarla: " +
                        ex.Message;
                    EscribirJson(ruta);
                    return false;
                }
            }
            else
            {
                MisterContrasenaCifrada = "";
            }
            EscribirJson(ruta);
            return true;
        }
        catch
        {
            // Si no se puede guardar (carpeta de solo lectura), la
            // app sigue funcionando; solo no recordará los ajustes.
            return false;
        }
    }

    // Escribe el JSON (sin la contraseña en claro, por el
    // JsonIgnore) y lo deja legible solo por su dueño donde el
    // sistema lo permite.
    private void EscribirJson(string ruta)
    {
        File.WriteAllText(ruta, JsonSerializer.Serialize(this,
            new JsonSerializerOptions { WriteIndented = true }));
        CifradoContrasena.RestringirPermisos(ruta);
    }
}
