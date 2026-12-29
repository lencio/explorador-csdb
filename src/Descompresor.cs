// Descompresor.cs
// Descompresión de los formatos que trae CSDb, sobre todo en las
// demos antiguas: .zip, .tar.gz, .tgz, .tar, .rar, .7z y .gz suelto
// (p. ej. «fc_-_rambo_selector.d64.gz», que sin descomprimir no
// es lanzable en VICE). Zip/gzip/tar con la librería estándar
// de .NET (System.IO.Compression y System.Formats.Tar);
// .rar/.7z se leen con SharpCompress (código gestionado, MIT).
// .lha sigue sin soporte: no se encontró lector .NET mantenido.
//
// Seguridad: ninguna ruta extraída puede salir de la carpeta de
// la demo (zip-slip / tar-slip): las entradas que escapan se
// saltan. Se ignoran __MACOSX y .DS_Store.
//
// Para no re-extraer en cada selección, cada archivo ya
// descomprimido deja una marca vacía «.explorador-descomprimido-
// <nombre>» junto a él (la lista de ficheros la oculta). En el
// .gz suelto la marca es el propio fichero descomprimido.

using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using SharpCompress.Archives;

namespace ExploradorCSDb;

public static class Descompresor
{
    // Prefijo de las marcas de «ya descomprimido».
    public const string PrefijoMarca = ".explorador-descomprimido-";

    // ¿Es un formato comprimido que sabemos abrir?
    public static bool EsComprimido(string nombre)
    {
        string n = nombre.ToLowerInvariant();
        return n.EndsWith(".zip") || n.EndsWith(".tar.gz") ||
               n.EndsWith(".tgz") || n.EndsWith(".tar") ||
               n.EndsWith(".rar") || n.EndsWith(".7z") ||
               n.EndsWith(".gz");
    }

    // Descomprime todos los comprimidos pendientes de la carpeta
    // de una demo (recursivo, con anidamiento limitado: un tar.gz
    // puede traer un .d64.gz dentro). Devuelve las rutas relativas
    // extraídas. Un archivo corrupto no rompe nada: se salta.
    public static List<string> DescomprimirPendientes(string carpeta)
    {
        var extraidos = new List<string>();
        if (!Directory.Exists(carpeta)) return extraidos;
        DescomprimirPendientes(carpeta, carpeta, extraidos, profundidad: 0);
        return extraidos;
    }

    private static void DescomprimirPendientes(
        string carpetaDemo, string carpeta, List<string> extraidos,
        int profundidad)
    {
        if (profundidad > 3) return;
        List<string> comprimidos;
        try
        {
            comprimidos = Directory
                .EnumerateFiles(carpeta, "*", SearchOption.AllDirectories)
                .Where(r => EsComprimido(Path.GetFileName(r)))
                .ToList();
        }
        catch
        {
            return; // carpeta ilegible: nada que hacer
        }

        foreach (string ruta in comprimidos)
        {
            try
            {
                var nuevos = DescomprimirUno(ruta, carpetaDemo);
                extraidos.AddRange(nuevos);
                // Lo recién extraído puede traer otro comprimido
                // dentro (p. ej. .tar.gz con un .prg.gz): otra pasada
                // acotada sobre la misma carpeta.
                if (nuevos.Count > 0)
                    DescomprimirPendientes(carpetaDemo, carpeta,
                        extraidos, profundidad + 1);
            }
            catch
            {
                // Archivo corrupto o ilegible: se deja como está;
                // la demo simplemente no tendrá ese fichero lanzable.
            }
        }
    }

    // Descomprime un archivo concreto dentro de la carpeta de la
    // demo, si aún no estaba descomprimido. Devuelve las rutas
    // relativas (a la carpeta de la demo) de lo extraído; lista
    // vacía si no era un formato conocido o ya estaba hecho.
    public static List<string> DescomprimirUno(string ruta, string carpetaDemo)
    {
        string nombre = Path.GetFileName(ruta);
        string n = nombre.ToLowerInvariant();
        string carpeta = Path.GetDirectoryName(Path.GetFullPath(ruta))!;

        if (n.EndsWith(".zip"))
            return ConMarca(ruta, carpetaDemo,
                () => ExtraerZip(ruta, carpeta));
        if (n.EndsWith(".tar.gz") || n.EndsWith(".tgz"))
            return ConMarca(ruta, carpetaDemo,
                () => ExtraerTar(ruta, carpeta, conGzip: true));
        if (n.EndsWith(".tar"))
            return ConMarca(ruta, carpetaDemo,
                () => ExtraerTar(ruta, carpeta, conGzip: false));
        if (n.EndsWith(".rar") || n.EndsWith(".7z"))
            return ConMarca(ruta, carpetaDemo,
                () => ExtraerRar7z(ruta, carpeta));
        if (n.EndsWith(".gz"))
        {
            // .gz suelto: «nombre.d64.gz» -> «nombre.d64» junto a él.
            string destino = ruta.Substring(0, ruta.Length - 3);
            if (File.Exists(destino)) return new List<string>();
            using (var entrada = File.OpenRead(ruta))
            using (var gzip = new GZipStream(entrada, CompressionMode.Decompress))
            using (var salida = File.Create(destino))
                gzip.CopyTo(salida);
            return new List<string>
                { Path.GetRelativePath(carpetaDemo, destino) };
        }
        return new List<string>();
    }

    // Extrae un zip/tar solo si no tiene marca de ya descomprimido,
    // y deja la marca al terminar. Las rutas devueltas son
    // relativas a la carpeta de la demo.
    private static List<string> ConMarca(
        string ruta, string carpetaDemo, Func<List<string>> extraer)
    {
        string carpeta = Path.GetDirectoryName(Path.GetFullPath(ruta))!;
        string marca = Path.Combine(carpeta,
            PrefijoMarca + Path.GetFileName(ruta));
        if (File.Exists(marca)) return new List<string>();
        var relativosACarpeta = extraer();
        File.WriteAllBytes(marca, Array.Empty<byte>());
        return relativosACarpeta
            .Select(r => Path.GetRelativePath(carpetaDemo,
                Path.Combine(carpeta, r)))
            .ToList();
    }

    // Ruta destino segura dentro de la carpeta, o null si la
    // entrada intenta escapar (../, rutas absolutas…).
    private static string? DestinoSeguro(string carpeta, string nombreEntrada)
    {
        string raizSegura = Path.GetFullPath(carpeta) +
                            Path.DirectorySeparatorChar;
        string destino = Path.GetFullPath(
            Path.Combine(carpeta, nombreEntrada));
        return destino.StartsWith(raizSegura, StringComparison.Ordinal)
            ? destino
            : null;
    }

    private static bool EsBasuraMac(string rutaEntrada, string nombre) =>
        rutaEntrada.Contains("__MACOSX") || nombre == ".DS_Store";

    // Extrae un zip en su carpeta. Rutas relativas a esa carpeta.
    public static List<string> ExtraerZip(string rutaZip, string carpeta)
    {
        var extraidos = new List<string>();
        using var archivo = ZipFile.OpenRead(rutaZip);
        foreach (var entrada in archivo.Entries)
        {
            if (entrada.Name.Length == 0) continue; // carpeta
            if (EsBasuraMac(entrada.FullName, entrada.Name)) continue;
            string? destino = DestinoSeguro(carpeta, entrada.FullName);
            if (destino == null) continue; // zip-slip: se salta
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            entrada.ExtractToFile(destino, overwrite: true);
            extraidos.Add(Path.GetRelativePath(carpeta, destino));
        }
        return extraidos;
    }

    // Extrae un tar (con gzip si es .tar.gz/.tgz) en su carpeta.
    // Rutas relativas a esa carpeta. Solo ficheros normales: los
    // enlaces simbólicos y demás tipos se saltan (seguridad).
    public static List<string> ExtraerTar(
        string rutaTar, string carpeta, bool conGzip)
    {
        var extraidos = new List<string>();
        using var fichero = File.OpenRead(rutaTar);
        using Stream flujo = conGzip
            ? new GZipStream(fichero, CompressionMode.Decompress)
            : fichero;
        using var lector = new TarReader(flujo);
        TarEntry? entrada;
        while ((entrada = lector.GetNextEntry()) != null)
        {
            if (entrada.EntryType != TarEntryType.RegularFile &&
                entrada.EntryType != TarEntryType.V7RegularFile)
                continue;
            string nombre = Path.GetFileName(entrada.Name);
            if (nombre.Length == 0) continue;
            if (EsBasuraMac(entrada.Name, nombre)) continue;
            string? destino = DestinoSeguro(carpeta, entrada.Name);
            if (destino == null) continue; // tar-slip: se salta
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            if (entrada.DataStream == null) continue;
            using (var salida = File.Create(destino))
                entrada.DataStream.CopyTo(salida);
            extraidos.Add(Path.GetRelativePath(carpeta, destino));
        }
        return extraidos;
    }

    // Extrae un .rar o .7z en su carpeta con SharpCompress.
    // Solo ficheros normales, con la misma protección anti-slip
    // que zip/tar: cualquier ruta que escape se salta.
    public static List<string> ExtraerRar7z(string ruta, string carpeta)
    {
        var extraidos = new List<string>();
        // OpenArchive es el nombre actual en SharpCompress
        // (antes Open); detecta .rar/.7z por el contenido.
        using var archivo = ArchiveFactory.OpenArchive(ruta);
        foreach (var entrada in archivo.Entries)
        {
            if (entrada.IsDirectory) continue;
            string clave = entrada.Key ?? "";
            string nombre = Path.GetFileName(clave);
            if (nombre.Length == 0) continue;
            if (EsBasuraMac(clave, nombre)) continue;
            string? destino = DestinoSeguro(carpeta, clave);
            if (destino == null) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            using (var flujo = entrada.OpenEntryStream())
            using (var salida = File.Create(destino))
                flujo.CopyTo(salida);
            extraidos.Add(Path.GetRelativePath(carpeta, destino));
        }
        return extraidos;
    }
}
