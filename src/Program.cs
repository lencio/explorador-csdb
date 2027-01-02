// Program.cs
// Punto de entrada de la aplicación.
//
// Uso normal: abre la ventana del Explorador CSDb.
// Opciones:
//   --carpeta <ruta>   abre en modo carpeta local con esa raíz CSDB
//   --mes 2026-11      abre el catálogo en línea de ese mes
//   --demo 265613      selecciona esa demo al abrir (si está cargada)
//   --autoprueba [carpeta]
//                      sin ventana: comprueba parseo de catálogo y
//                      ficha, escaneo local, criterio de fichero
//                      principal, comando de VICE y extracción zip.
//                      Sin red. Sale con código 0 (bien) o 1 (mal).
//   --autoprueba-red 2026-11
//                      como la anterior pero contra CSDb de verdad:
//                      baja el catálogo del mes, una ficha y una
//                      demo pequeña a una caché temporal, con las
//                      pausas de prudencia de la app.
//   --autoprueba-busqueda "Booze Design"
//                      búsqueda global en todo CSDb contra el
//                      servidor de verdad, con conteos por vía
//                      (nombre de demo y grupo) y una ficha.

using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace ExploradorCSDb;

// Opciones de arranque leídas de la línea de comandos.
public static class OpcionesArranque
{
    public static string? Carpeta;
    public static string? Mes;
    public static int? DemoId;
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Modos sin ventana primero.
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--autoprueba")
                return Autoprueba.Ejecutar(
                    i + 1 < args.Length ? args[i + 1] : null);
            if (args[i] == "--autoprueba-red")
                return Autoprueba.EjecutarRed(
                    i + 1 < args.Length ? args[i + 1] : "2026-11");
            if (args[i] == "--autoprueba-busqueda")
                return Autoprueba.EjecutarBusquedaRed(
                    i + 1 < args.Length ? args[i + 1] : "Booze Design");
            if (args[i] == "--carpeta" && i + 1 < args.Length)
                OpcionesArranque.Carpeta = args[++i];
            else if (args[i] == "--mes" && i + 1 < args.Length)
                OpcionesArranque.Mes = args[++i];
            else if (args[i] == "--demo" && i + 1 < args.Length &&
                     int.TryParse(args[i + 1], out int id))
            {
                OpcionesArranque.DemoId = id;
                i++;
            }
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}

// La aplicación Avalonia: tema Fluent en claro y ventana principal.
public class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime escritorio)
            escritorio.MainWindow = new VentanaPrincipal();
        base.OnFrameworkInitializationCompleted();
    }
}
