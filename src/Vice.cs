// Vice.cs
// Lanzamiento de demos en VICE (x64sc) en el propio ordenador.
//
// ILanzador es la interfaz de "lanzar esta demo en algún sitio":
// ViceLanzador aquí mismo y MisterLanzador por red (Mister.cs).
// La ventana elige destino y no sabe más de cada uno.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace ExploradorCSDb;

// Un destino donde lanzar demos. Devuelve null si lanzó bien o un
// mensaje de error legible si no pudo. Es asíncrono porque la
// MiSTer implica red; progreso recibe mensajes para el estado.
public interface ILanzador
{
    string Nombre { get; }
    Task<string?> LanzarAsync(
        Demo demo, FicheroDemo fichero, Action<string> progreso);
}

// Lanza en VICE local con:  x64sc -autostart <fichero>
// No espera a que VICE cierre: la app sigue usable mientras la
// demo corre, y se pueden lanzar varias.
public class ViceLanzador : ILanzador
{
    private readonly Ajustes _ajustes;

    public ViceLanzador(Ajustes ajustes) => _ajustes = ajustes;

    public string Nombre => "VICE";

    // Ruta de VICE que se usaría ahora mismo (manual si está
    // puesta y existe; si no, la autodetectada), o null.
    public string? RutaVice => Detectar(_ajustes.RutaVice);

    public Task<string?> LanzarAsync(
        Demo demo, FicheroDemo fichero, Action<string> progreso)
    {
        // VICE es local e instantáneo: se resuelve al momento.
        return Task.FromResult(Lanzar(demo, fichero));
    }

    private string? Lanzar(Demo demo, FicheroDemo fichero)
    {
        string? vice = RutaVice;
        if (vice == null)
            return "No encuentro VICE (x64sc). Instálalo o indica su ruta con el botón «VICE…».";
        if (!File.Exists(fichero.RutaCompleta))
            return "El fichero ya no está en disco: " + fichero.RutaRelativa;
        try
        {
            var (programa, argumentos) = ConstruirComando(vice, fichero.RutaCompleta);
            var inicio = new ProcessStartInfo
            {
                FileName = programa,
                UseShellExecute = false,
                // Carpeta de la demo como directorio de trabajo, por
                // si la demo busca ficheros vecinos.
                WorkingDirectory = demo.CarpetaLocal ?? Path.GetDirectoryName(fichero.RutaCompleta)!,
            };
            foreach (string argumento in argumentos) inicio.ArgumentList.Add(argumento);
            Process.Start(inicio);
            return null;
        }
        catch (Exception ex)
        {
            return "No pude lanzar VICE: " + ex.Message;
        }
    }

    // Construye el comando de lanzamiento. Separado para que la
    // autoprueba lo compruebe sin abrir VICE de verdad.
    public static (string Programa, List<string> Argumentos) ConstruirComando(
        string rutaVice, string rutaFichero)
    {
        // -autostart carga y arranca el .prg/.d64/.crt/.tap solo.
        return (rutaVice, new List<string> { "-autostart", rutaFichero });
    }

    // El comando como texto para mostrarlo en la barra de estado,
    // con comillas donde hay espacios.
    public static string ComandoTexto(string rutaVice, string rutaFichero)
    {
        string Citar(string s) => s.Contains(' ') ? "\"" + s + "\"" : s;
        return Citar(rutaVice) + " -autostart " + Citar(rutaFichero);
    }

    // Busca VICE: primero la ruta manual de los ajustes, luego el
    // PATH y por último las rutas típicas de cada sistema.
    public static string? Detectar(string rutaManual)
    {
        // La ruta manual puede ser el ejecutable, la carpeta que lo
        // contiene o, en macOS, el paquete x64sc.app entero (es lo
        // que el selector de ficheros deja elegir, porque el
        // ejecutable va dentro del paquete). Se resuelve todo eso
        // al ejecutable real; si no, File.Exists sobre un .app da
        // falso y la app decía «no encuentro VICE» aunque la ruta
        // estuviera bien indicada.
        string? manual = ResolverRutaManual(rutaManual);
        if (manual != null) return manual;

        bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        string[] nombres = windows
            ? new[] { "x64sc.exe", "x64.exe" }
            : new[] { "x64sc", "x64" };

        // 1) En el PATH.
        string path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string carpeta in path.Split(Path.PathSeparator))
        {
            if (carpeta.Length == 0) continue;
            foreach (string nombre in nombres)
            {
                string candidata = Path.Combine(carpeta, nombre);
                if (File.Exists(candidata)) return candidata;
            }
        }

        // 2) Rutas típicas según el sistema.
        foreach (string candidata in RutasTipicas(nombres))
            if (File.Exists(candidata)) return candidata;

        return null;
    }

    // Convierte lo que el usuario eligió a mano en el ejecutable
    // real de VICE, o null si ahí no hay ningún x64sc/x64.
    public static string? ResolverRutaManual(string ruta)
    {
        // El selector de macOS puede devolver el paquete con barra
        // final (…/x64sc.app/): sin quitarla, la comprobación de
        // «.app» falla y no se encuentra el ejecutable de dentro.
        ruta = ruta.TrimEnd('/', '\\');
        if (ruta.Length == 0) return null;
        if (File.Exists(ruta)) return ruta;
        if (!Directory.Exists(ruta)) return null;

        bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        string[] nombres = windows
            ? new[] { "x64sc.exe", "x64.exe" }
            : new[] { "x64sc", "x64" };

        // Paquete .app de macOS: el ejecutable va en
        // Contents/MacOS y se llama como el paquete sin .app.
        if (ruta.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            string nombre = Path.GetFileNameWithoutExtension(ruta);
            string dentro = Path.Combine(ruta, "Contents", "MacOS", nombre);
            if (File.Exists(dentro)) return dentro;
            foreach (string n in nombres)
            {
                string candidata = Path.Combine(ruta, "Contents", "MacOS", n);
                if (File.Exists(candidata)) return candidata;
            }
            return null;
        }

        // Carpeta cualquiera: buscar el ejecutable dentro, o un
        // paquete x64sc.app/x64.app dentro de ella.
        foreach (string n in nombres)
        {
            string candidata = Path.Combine(ruta, n);
            if (File.Exists(candidata)) return candidata;
            string paquete = Path.Combine(ruta, n + ".app",
                "Contents", "MacOS", n);
            if (File.Exists(paquete)) return paquete;
        }
        return null;
    }

    private static IEnumerable<string> RutasTipicas(string[] nombres)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // Instalaciones habituales de VICE para Windows:
            // C:\Program Files\VICE, C:\VICE, y las carpetas
            // GTK3VICE-* que deja el zip oficial al descomprimir.
            var raices = new List<string>();
            foreach (string variable in new[] { "ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA" })
            {
                string? valor = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrEmpty(valor)) raices.Add(valor);
            }
            raices.Add(@"C:\");
            foreach (string raiz in raices)
            {
                foreach (string sub in new[] { "VICE", "GTK3VICE", @"VICE\bin", @"GTK3VICE\bin" })
                    foreach (string nombre in nombres)
                        yield return Path.Combine(raiz, sub, nombre);
                // Carpetas GTK3VICE-3.x dentro de la raíz.
                string[] carpetas;
                try { carpetas = Directory.GetDirectories(raiz, "GTK3VICE*"); }
                catch { carpetas = Array.Empty<string>(); }
                foreach (string carpeta in carpetas.OrderByDescending(c => c))
                {
                    foreach (string nombre in nombres)
                    {
                        yield return Path.Combine(carpeta, "bin", nombre);
                        yield return Path.Combine(carpeta, nombre);
                    }
                }
            }
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            // La app oficial de macOS y Homebrew (Intel y Apple Silicon).
            foreach (string nombre in nombres)
            {
                yield return "/Applications/VICE/" + nombre + ".app/Contents/MacOS/" + nombre;
                yield return "/Applications/" + nombre + ".app/Contents/MacOS/" + nombre;
                yield return "/opt/homebrew/bin/" + nombre;
                yield return "/usr/local/bin/" + nombre;
            }
            // El zip oficial deja una carpeta vice-<arch>-gtk3-<versión>
            // en /Applications con bin/x64sc y x64sc.app dentro (así
            // queda al descomprimir el zip oficial: vice-arm64-gtk3-3.10). Se buscan esas
            // carpetas para autodetectarlo sin indicar ruta.
            foreach (string raiz in new[]
            {
                "/Applications",
                Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.UserProfile),
                    "Applications"),
            })
            {
                string[] carpetas;
                try { carpetas = Directory.GetDirectories(raiz, "vice*"); }
                catch { carpetas = Array.Empty<string>(); }
                foreach (string carpeta in carpetas.OrderByDescending(c => c))
                    foreach (string nombre in nombres)
                    {
                        yield return Path.Combine(carpeta, "bin", nombre);
                        yield return Path.Combine(carpeta, nombre + ".app",
                            "Contents", "MacOS", nombre);
                    }
            }
        }
        else
        {
            // Linux: paquetes de la distro, instalación manual y snap.
            foreach (string nombre in nombres)
            {
                yield return "/usr/bin/" + nombre;
                yield return "/usr/local/bin/" + nombre;
                yield return "/snap/bin/" + nombre;
            }
        }
    }
}
