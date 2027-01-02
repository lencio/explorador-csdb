// Autoprueba.cs
// Verificación sin ventana, para comprobar la app sin abrir la GUI:
//
//   ExploradorCSDb --autoprueba [carpetaCSDB]
//     Sin red: parsea un listado y una ficha de ejemplo incrustados,
//     comprueba el criterio de fichero principal, la construcción
//     del comando de VICE, la descompresión (zip, .gz, .tar.gz,
//     .rar, .7z), la lógica MiSTer (MGL, validación, rutas) y el
//     escaneo de
//     una colección local (la carpeta dada, o una sintética).
//     Imprime conteos por mes/tipo. Código 0 si todo va bien.
//
//   ExploradorCSDb --autoprueba-red 2026-11
//     Contra CSDb de verdad, con las pausas de la app: baja el
//     catálogo del mes, la ficha de una demo pequeña conocida y la
//     demo a una caché temporal, y comprueba el resultado.
//
//   ExploradorCSDb --autoprueba-busqueda "Booze Design"
//     Búsqueda global en todo CSDb contra el servidor de verdad:
//     por nombre de demo y por grupo, con conteos por vía, y la
//     ficha del primer resultado (o de «Edge of Disgrace» si
//     sale) para comprobar que rellena grupo, tipo, fecha y mes.

using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace ExploradorCSDb;

public static class Autoprueba
{
    private static int _bien;
    private static int _mal;

    private static void Comprobar(bool condicion, string descripcion)
    {
        if (condicion)
        {
            _bien++;
            Console.WriteLine("  OK   " + descripcion);
        }
        else
        {
            _mal++;
            Console.WriteLine("  MAL  " + descripcion);
        }
    }

    public static int Ejecutar(string? carpetaLocal)
    {
        Console.WriteLine("Autoprueba del Explorador CSDb (sin red)");
        ProbarParseoListado();
        ProbarBusquedaGlobal();
        ProbarParseoFicha();
        ProbarFicheroPrincipal();
        ProbarComandoVice();
        ProbarExtraccionZip();
        ProbarDescompresionGzTar();
        ProbarDescompresionRar7z();
        ProbarCifradoContrasena();
        ProbarMister();
        ProbarEscaneoLocal(carpetaLocal);
        Console.WriteLine("Resultado: " + _bien + " bien, " + _mal + " mal.");
        return _mal == 0 ? 0 : 1;
    }

    // Listado HTML mínimo con el mismo formato que latestreleases.php:
    // dos demos del mes, una de otro tipo y una de otro mes.
    private static void ProbarParseoListado()
    {
        Console.WriteLine("Parseo del catálogo (listado HTML):");
        const string html = @"
<table>
<tr><td><a href=""/release/?id=265613"">Rings Of Medusa</a></td>
<td><a href=""/group/?id=12421"">AMID</a></td>
<td><a href=""/releases/?releasetype_id=5"">C64 Basic Demo</a></td>
<td>2026-11-01</td></tr>
<tr><td><a href=""/release/?id=265952"">Tainted Elastic Scroller</a></td>
<td><a href=""/group/?id=1"">Strate</a></td>
<td><a href=""/releases/?releasetype_id=4"">C64 One-File Demo</a></td>
<td>2026-11-15</td></tr>
<tr><td><a href=""/release/?id=999"">Un juego</a></td>
<td><a href=""/group/?id=2"">Grupo</a></td>
<td><a href=""/releases/?releasetype_id=1"">C64 Game</a></td>
<td>2026-11-10</td></tr>
<tr><td><a href=""/release/?id=888"">Demo de octubre</a></td>
<td><a href=""/group/?id=3"">Grupo</a></td>
<td><a href=""/releases/?releasetype_id=3"">C64 Demo</a></td>
<td>2026-10-31</td></tr>
</table>";
        var demos = ClienteCsdb.ParsearListado(html, "2026-11");
        Comprobar(demos.Count == 2, "solo las 2 demos de noviembre (fuera juego y octubre)");
        Comprobar(demos[0].Nombre == "Tainted Elastic Scroller",
            "orden por fecha descendente");
        Comprobar(demos[1].Grupo == "AMID" && demos[1].IdCsdb == 265613,
            "grupo e id extraídos de la fila");

        // Mes antiguo (1988): demos sin día conocido ("1988-06-??")
        // entran con fecha "1988-06", y el listado se considera
        // completo solo si llega a antes del día 1 del mes.
        const string htmlAntiguo = @"
<table>
<tr><td><a href=""/release/?id=100"">Demo Ochentera</a></td>
<td><a href=""/group/?id=5"">Grupo Viejo</a></td>
<td><a href=""/releases/?releasetype_id=4"">C64 One-File Demo</a></td>
<td>1988-06-??</td></tr>
<tr><td><a href=""/release/?id=101"">Otra Ochentera</a></td>
<td><a href=""/group/?id=6"">Otro Grupo</a></td>
<td><a href=""/releases/?releasetype_id=3"">C64 Demo</a></td>
<td>1988-06-15</td></tr>
<tr><td><a href=""/release/?id=102"">Un crack de mayo</a></td>
<td><a href=""/group/?id=7"">Crackers</a></td>
<td><a href=""/releases/?releasetype_id=9"">C64 Crack</a></td>
<td>1988-05-31</td></tr>
</table>";
        var antiguas = ClienteCsdb.ParsearListado(htmlAntiguo, "1988-06");
        Comprobar(antiguas.Count == 2, "1988-06: las 2 demos, fuera el crack");
        Comprobar(antiguas.Any(d => d.Fecha == "1988-06"),
            "sin día conocido: fecha queda 1988-06");
        Comprobar(ClienteCsdb.ListadoCubreMes(htmlAntiguo, "1988-06"),
            "listado que llega a mayo cubre junio de 1988");
        Comprobar(!ClienteCsdb.ListadoCubreMes(html, "2026-10"),
            "listado cortado no cubre el mes (habría que pedir más)");
    }

    // Búsqueda global sin red: URLs de las dos vías, parseo de
    // la página de resultados (fuera la barra lateral), fusión
    // sin duplicados con coincidencia «demo y grupo», y la
    // ficha rellenando mes/tipo de un resultado que solo traía
    // id y nombre.
    private static void ProbarBusquedaGlobal()
    {
        Console.WriteLine("Búsqueda global en todo CSDb (sin red):");

        string urlNombre = ClienteCsdb.UrlBusquedaGlobal(
            "Edge of Disgrace", porGrupo: false, tipo: null);
        Comprobar(urlNombre.StartsWith(
                      "https://csdb.dk/search/advancedresult.php?") &&
                  urlNombre.Contains("form%5Brelease_name%5D=" +
                                     "Edge%20of%20Disgrace") &&
                  !urlNombre.Contains("group_name"),
            "URL por nombre de demo, sin vía de grupo");
        Comprobar(urlNombre.Contains("rrelease_type%5B%5D=1") &&
                  urlNombre.Contains("rrelease_type%5B%5D=2") &&
                  urlNombre.Contains("rrelease_type%5B%5D=22") &&
                  urlNombre.Contains("rrelease_type%5B%5D=24") &&
                  urlNombre.Contains("showprpage=100"),
            "los 4 tipos demo y 100 resultados por vía");
        string urlGrupo = ClienteCsdb.UrlBusquedaGlobal(
            "Booze Design", porGrupo: true, tipo: "C64 Demo");
        Comprobar(urlGrupo.Contains("form%5Bgroup_name%5D=" +
                                    "Booze%20Design") &&
                  urlGrupo.Contains("form%5Brelease_group_rel%5D=on") &&
                  urlGrupo.Contains("rrelease_type%5B%5D=1") &&
                  !urlGrupo.Contains("rrelease_type%5B%5D=2"),
            "URL por grupo con release_group_rel y un solo tipo");

        // Página de resultados con el formato de CSDb: total,
        // bloque «Showing» con dos demos (una repetida) y la
        // barra lateral «Top Demos» tras el <hr>, que no cuenta.
        const string html = @"
<html><body>
Found: 137 matches<br>
Showing 1 - 100<br>
<table>
<tr><td><a href=""/release/?id=100001"">Edge of Disgrace</a></td></tr>
<tr><td><a href=""/release/?id=100001"">Edge of Disgrace</a></td></tr>
<tr><td><a href=""/release/?id=99999"">Otra &amp; Demo</a></td></tr>
</table>
<hr>
Top Demos: <a href=""/release/?id=555"">De la barra lateral</a>
</body></html>";
        var (total, demos) = ClienteCsdb.ParsearBusquedaGlobal(html, "demo");
        Comprobar(total == 137, "total de la vía leído (137)");
        Comprobar(demos.Count == 2 &&
                  demos[0].Nombre == "Edge of Disgrace" &&
                  demos[0].IdCsdb == 100001 &&
                  demos[1].Nombre == "Otra & Demo",
            "resultados sin duplicar y sin barra lateral");
        Comprobar(demos.All(d => d.CoincidenciaBusqueda == "demo" &&
                                 d.Grupo.Length == 0 &&
                                 d.Tipo.Length == 0 &&
                                 d.Mes.Length == 0),
            "resultado solo con id, nombre y coincidencia");
        Comprobar(demos[0].TextoSubtitulo == "coincide por demo",
            "subtítulo sin huecos antes de la ficha");

        // Fusión de las dos vías: la que coincide por ambas
        // queda «demo y grupo» y no se duplica.
        var porGrupo = new List<Demo>
        {
            new Demo { IdCsdb = 100001, Nombre = "Edge of Disgrace",
                       CoincidenciaBusqueda = "grupo" },
            new Demo { IdCsdb = 777, Nombre = "Aardvark",
                       CoincidenciaBusqueda = "grupo" },
        };
        var fusion = ClienteCsdb.FusionarResultadosBusqueda(demos, porGrupo);
        Comprobar(fusion.Count == 3 &&
                  fusion.First(d => d.IdCsdb == 100001)
                      .CoincidenciaBusqueda == "demo y grupo" &&
                  fusion[0].Nombre == "Aardvark",
            "fusión sin duplicados, «demo y grupo», orden por nombre");

        // La ficha rellena grupo, tipo, fecha y mes del
        // resultado global (para su carpeta en la caché).
        const string xml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<CSDbData><Release><ID>100001</ID><Name>Edge of Disgrace</Name>
<Type>C64 Demo</Type><ReleaseDay>25</ReleaseDay>
<ReleaseMonth>10</ReleaseMonth><ReleaseYear>2008</ReleaseYear>
<ReleasedBy><Group><ID>2002</ID><Name>Booze Design</Name></Group></ReleasedBy>
<DownloadLinks><DownloadLink>
<Link>https://csdb.dk/getinternalfile.php/1/edge.zip</Link>
<Downloads>10</Downloads><Status>Ok</Status></DownloadLink>
</DownloadLinks></Release></CSDbData>";
        var resultado = fusion.First(d => d.IdCsdb == 100001);
        ClienteCsdb.AplicarFicha(resultado,
            ClienteCsdb.ParsearFichaXml(xml, resultado));
        Comprobar(resultado.Grupo == "Booze Design" &&
                  resultado.Tipo == "C64 Demo" &&
                  resultado.Fecha == "2008-10-25" &&
                  resultado.Mes == "2008-10",
            "la ficha rellena grupo, tipo, fecha y mes");
        Comprobar(resultado.RutaEnRaiz("/cache") ==
                  Path.Combine("/cache", "2008-10", "C64 Demo",
                      "2008-10-25 - Edge of Disgrace - Booze Design [100001]"),
            "carpeta en caché como una demo del mes");
        Comprobar(resultado.TextoSubtitulo.Contains("Booze Design") &&
                  resultado.TextoSubtitulo.Contains("coincide por demo y grupo"),
            "subtítulo completo tras la ficha");

        // Demo antigua solo con año: fecha «1988», sin mes, y
        // su carpeta va bajo «sin-fecha» sin romperse.
        const string xmlAntigua = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<CSDbData><Release><ID>42</ID><Name>Demo Ochentera</Name>
<Type>C64 One-File Demo</Type><ReleaseDay>0</ReleaseDay>
<ReleaseMonth>0</ReleaseMonth><ReleaseYear>1988</ReleaseYear>
</Release></CSDbData>";
        var antigua = new Demo { IdCsdb = 42, Nombre = "Demo Ochentera",
                                 CoincidenciaBusqueda = "grupo" };
        ClienteCsdb.AplicarFicha(antigua,
            ClienteCsdb.ParsearFichaXml(xmlAntigua, antigua));
        Comprobar(antigua.Fecha == "1988" && antigua.Mes.Length == 0 &&
                  antigua.RutaEnRaiz("/cache").Contains(
                      Path.Combine("sin-fecha", "C64 One-File Demo")),
            "solo año: fecha 1988 y carpeta bajo sin-fecha");
    }

    // Ficha XML mínima con el formato del webservice.
    private static void ProbarParseoFicha()
    {
        Console.WriteLine("Parseo de la ficha (webservice XML):");
        const string xml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<CSDbData><Release><ID>265613</ID><Name>Rings Of Medusa</Name>
<Type>C64 Basic Demo</Type><ReleaseDay>1</ReleaseDay>
<ReleaseMonth>11</ReleaseMonth><ReleaseYear>2026</ReleaseYear>
<ScreenShot>https://csdb.dk/gfx/releases/265000/265613.png</ScreenShot>
<ReleasedBy><Group><ID>12421</ID><Name>AMID</Name></Group></ReleasedBy>
<Credits><Credit><CreditType>Code</CreditType>
<Handle><ID>33869</ID><Handle>Harvey</Handle></Handle></Credit></Credits>
<DownloadLinks><DownloadLink>
<Link>https://csdb.dk/getinternalfile.php/284737/rings_of_medusa_-_harvey_of_amid.prg</Link>
<Downloads>89</Downloads><Status>Ok</Status></DownloadLink>
<DownloadLink><Link>https://example.org/externo.zip</Link>
<Downloads>3</Downloads><Status>Ok</Status></DownloadLink>
</DownloadLinks></Release></CSDbData>";
        var baseDemo = new Demo { IdCsdb = 265613, Mes = "2026-11" };
        var ficha = ClienteCsdb.ParsearFichaXml(xml, baseDemo);
        Comprobar(ficha.Nombre == "Rings Of Medusa" && ficha.Fecha == "2026-11-01",
            "nombre y fecha de la ficha");
        Comprobar(ficha.Grupo == "AMID", "grupo de la ficha");
        Comprobar(ficha.UrlCaptura != null && ficha.UrlCaptura.EndsWith("265613.png"),
            "URL de captura");
        Comprobar(ficha.Creditos.Count == 1 && ficha.Creditos[0] == "Code: Harvey",
            "créditos resumidos");
        Comprobar(ficha.Enlaces.Count == 2 && ficha.Enlaces[0].EsInterno &&
                  !ficha.Enlaces[1].EsInterno,
            "enlace interno y externo distinguidos");
        Comprobar(ficha.Enlaces[0].NombreFichero ==
                  "rings_of_medusa_-_harvey_of_amid.prg",
            "nombre de fichero desde la URL");
    }

    // Criterio de fichero principal: disco antes que prg, side1
    // antes que side2, crt antes que prg.
    private static void ProbarFicheroPrincipal()
    {
        Console.WriteLine("Criterio de fichero principal:");
        Demo ConFicheros(params string[] nombres) => new Demo
        {
            Ficheros = nombres.Select(n => new FicheroDemo
            {
                RutaRelativa = n, RutaCompleta = "/tmp/" + n, Bytes = 100,
            }).ToList(),
        };
        Comprobar(ConFicheros("demo.prg", "musica.sid").FicheroPrincipal!.RutaRelativa
                  == "demo.prg", "one-file: el .prg");
        Comprobar(ConFicheros("side2.d64", "side1.d64", "extra.prg")
                      .FicheroPrincipal!.RutaRelativa == "side1.d64",
            "multidisco: side1 antes que side2 y que el .prg");
        Comprobar(ConFicheros("demo.prg", "demo.crt").FicheroPrincipal!.RutaRelativa
                  == "demo.crt", "cartucho antes que programa");
        Comprobar(ConFicheros("notas.txt", "musica.sid").FicheroPrincipal == null,
            "sin lanzable: null");
    }

    private static void ProbarComandoVice()
    {
        Console.WriteLine("Comando de lanzamiento en VICE:");
        var (programa, argumentos) = ViceLanzador.ConstruirComando(
            "/usr/bin/x64sc", "/home/usuario/CSDB/mi demo.d64");
        Comprobar(programa == "/usr/bin/x64sc" &&
                  argumentos.Count == 2 && argumentos[0] == "-autostart" &&
                  argumentos[1] == "/home/usuario/CSDB/mi demo.d64",
            "x64sc -autostart <fichero> con la ruta intacta");
        Comprobar(ViceLanzador.ComandoTexto(programa, argumentos[1]) ==
                  "/usr/bin/x64sc -autostart \"/home/usuario/CSDB/mi demo.d64\"",
            "texto del comando con comillas si hay espacios");
        string? detectado = ViceLanzador.Detectar("");
        Console.WriteLine("  VICE autodetectado en esta máquina: " +
                          (detectado ?? "(ninguno)"));

        // Ruta manual en macOS: se elige el paquete x64sc.app y
        // debe resolverse al ejecutable de Contents/MacOS. Es el
        // fallo visto el 2026-12-27 («no encuentra VICE»
        // con la ruta bien indicada).
        string temporal = Path.Combine(Path.GetTempPath(),
            "explorador-csdb-vice-" + Guid.NewGuid().ToString("N"));
        string ejecutable = Path.Combine(temporal, "x64sc.app",
            "Contents", "MacOS", "x64sc");
        Directory.CreateDirectory(Path.GetDirectoryName(ejecutable)!);
        File.WriteAllText(ejecutable, "falso");
        try
        {
            Comprobar(ViceLanzador.ResolverRutaManual(
                          Path.Combine(temporal, "x64sc.app")) == ejecutable,
                "paquete x64sc.app resuelto a Contents/MacOS/x64sc");
            Comprobar(ViceLanzador.ResolverRutaManual(temporal) == ejecutable,
                "carpeta con x64sc.app dentro resuelta igual");
            Comprobar(ViceLanzador.ResolverRutaManual(
                          Path.Combine(temporal, "x64sc.app") + "/") == ejecutable,
                "paquete x64sc.app con barra final resuelto igual");
            Comprobar(ViceLanzador.ResolverRutaManual(
                          Path.Combine(temporal, "no-existe")) == null,
                "ruta inexistente: null");
        }
        finally { Directory.Delete(temporal, recursive: true); }
    }

    // Extracción zip con subcarpeta y un intento de zip-slip.
    private static void ProbarExtraccionZip()
    {
        Console.WriteLine("Extracción de zip:");
        string temporal = Path.Combine(Path.GetTempPath(),
            "explorador-csdb-autoprueba-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporal);
        try
        {
            string rutaZip = Path.Combine(temporal, "demo.zip");
            using (var zip = ZipFile.Open(rutaZip, ZipArchiveMode.Create))
            {
                var entrada = zip.CreateEntry("demo/disco1.d64");
                using (var w = new StreamWriter(entrada.Open())) w.Write("D64");
                var mala = zip.CreateEntry("../fuera.txt");
                using (var w = new StreamWriter(mala.Open())) w.Write("mal");
            }
            var extraidos = ClienteCsdb.ExtraerZip(rutaZip, temporal);
            Comprobar(extraidos.Count == 1 &&
                      File.Exists(Path.Combine(temporal, "demo", "disco1.d64")),
                "extrae con subcarpeta");
            Comprobar(!File.Exists(Path.Combine(
                          Path.GetDirectoryName(temporal)!, "fuera.txt")),
                "zip-slip bloqueado");
        }
        finally
        {
            Directory.Delete(temporal, recursive: true);
        }
    }

    // Descompresión de formatos antiguos: .d64.gz suelto (el caso
    // «Rambo Music Selector», CSDb #10253), .tar.gz con un .prg
    // dentro y un intento de tar-slip, y .tgz. Tras descomprimir,
    // el contenido cuenta como lanzable y repetir no re-extrae.
    private static void ProbarDescompresionGzTar()
    {
        Console.WriteLine("Descompresión .gz / .tar.gz / .tgz:");
        string temporal = Path.Combine(Path.GetTempPath(),
            "explorador-csdb-autoprueba-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporal);
        try
        {
            // .gz suelto: fc_-_rambo_selector.d64.gz -> .d64 lanzable.
            string rutaGz = Path.Combine(temporal, "fc_-_rambo_selector.d64.gz");
            using (var fichero = File.Create(rutaGz))
            using (var gzip = new GZipStream(fichero, CompressionLevel.Optimal))
                gzip.Write(new byte[174848], 0, 174848); // tamaño de un .d64
            var extraidos = Descompresor.DescomprimirPendientes(temporal);
            string rutaD64 = Path.Combine(temporal, "fc_-_rambo_selector.d64");
            Comprobar(extraidos.Count == 1 && File.Exists(rutaD64) &&
                      new FileInfo(rutaD64).Length == 174848,
                ".d64.gz suelto descomprimido a .d64");
            var ficheros = ColeccionLocal.ListarFicheros(temporal);
            Comprobar(ficheros.Any(f => f.EsLanzable &&
                          f.RutaRelativa.EndsWith(".d64")),
                "el .d64 descomprimido cuenta como lanzable");
            Comprobar(Descompresor.DescomprimirPendientes(temporal).Count == 0,
                "repetir no re-descomprime el .gz");

            // .tar.gz con subcarpeta y un intento de tar-slip.
            string carpetaTar = Path.Combine(temporal, "contar");
            Directory.CreateDirectory(carpetaTar);
            string rutaTarGz = Path.Combine(carpetaTar, "demo.tar.gz");
            using (var fichero = File.Create(rutaTarGz))
            using (var gzip = new GZipStream(fichero, CompressionLevel.Optimal))
            using (var tar = new TarWriter(gzip))
            {
                var buena = new PaxTarEntry(TarEntryType.RegularFile,
                    "demo/programa.prg")
                    { DataStream = new MemoryStream(new byte[2048]) };
                tar.WriteEntry(buena);
                var mala = new PaxTarEntry(TarEntryType.RegularFile,
                    "../fuera-tar.txt")
                    { DataStream = new MemoryStream(new byte[4]) };
                tar.WriteEntry(mala);
            }
            extraidos = Descompresor.DescomprimirPendientes(carpetaTar);
            Comprobar(extraidos.Count == 1 &&
                      File.Exists(Path.Combine(carpetaTar, "demo", "programa.prg")),
                ".tar.gz extraído con subcarpeta");
            Comprobar(!File.Exists(Path.Combine(temporal, "fuera-tar.txt")),
                "tar-slip bloqueado");
            Comprobar(Descompresor.DescomprimirPendientes(carpetaTar).Count == 0,
                "repetir no re-extrae el .tar.gz (marca)");

            // .tgz con un .crt dentro.
            string carpetaTgz = Path.Combine(temporal, "contgz");
            Directory.CreateDirectory(carpetaTgz);
            string rutaTgz = Path.Combine(carpetaTgz, "cartucho.tgz");
            using (var fichero = File.Create(rutaTgz))
            using (var gzip = new GZipStream(fichero, CompressionLevel.Optimal))
            using (var tar = new TarWriter(gzip))
            {
                var entrada = new PaxTarEntry(TarEntryType.RegularFile,
                    "cartucho.crt")
                    { DataStream = new MemoryStream(new byte[8192]) };
                tar.WriteEntry(entrada);
            }
            extraidos = Descompresor.DescomprimirPendientes(carpetaTgz);
            Comprobar(extraidos.Count == 1 &&
                      File.Exists(Path.Combine(carpetaTgz, "cartucho.crt")),
                ".tgz extraído");

            // Las marcas no salen en la lista de ficheros.
            Comprobar(ColeccionLocal.ListarFicheros(carpetaTar)
                          .All(f => !f.RutaRelativa.Contains(
                              Descompresor.PrefijoMarca)),
                "las marcas de descomprimido no se listan");
        }
        finally
        {
            Directory.Delete(temporal, recursive: true);
        }
    }


    // Descompresión .rar/.7z con archivos reales incrustados en
    // base64 (creados con RAR y 7-Zip oficiales; dentro van
    // demo/programa.prg de 152 bytes y demo/disco1.d64 de
    // 174848). Se comprueba extracción, tamaños, marca de «ya
    // descomprimido» y que repetir no re-extrae.
    private static void ProbarDescompresionRar7z()
    {
        Console.WriteLine("Descompresión .rar / .7z:");
        const string rarBase64 =
            "UmFyIRoHAQDKCwyNDAEFCAAHAQGAgICAAH20WNwvAgMLoAAEmAGwgwLqmPomgAsBEWRlbW8vcHJvZ3JhbWEucHJnCgMTcXEza3DAcBrHgB0kBC+zIc2GfFVP/RFEG/zNhHZ9aWcqrBQzeUwPLurhN2UvAgMLsIIABIDWCrCDAhAEPL2ACwEPZGVtby9kaXNjbzEuZDY0CgMTcXEzazQiCxvKvSwBQgTxNE9TAvp7r/rFC7FHBBilBVhmdbx/D+lx2kKrE3vkTLUdhe5Wvydz0/YnNEFOW2h1go+cqbbD0N3q8Xv/hadI6owtz3EStFX3mTrcfb9H1JjNATVpndIGOm6i1ws/c6fD7v2WHKMpsDa9Q8pQ113kavF2vP9CUyP0xZZnOAjZqntMHO2+jwe39FZwiqS+2PMNJ0FbdY+pw9nzfMkMT5LWGVyf4yZprPAzdrn7/s/JUboiivNbxCyU/WXONp8HY8vy/5gepSuyOL9FzFLZX+Zs83e9f4KTZDUF1qd4SRnqu4xdLf6/k+P+LzxJVmNwfYqXpLG+y9jl7vq+5QaoSeuNLtByE7VW+Jo7xH/cAAAACDmkf9wAAAAIV8R/3AAAAAhXxH/cAAAACFfAHXdWUQMFBAA=";
        const string sieteZBase64 =
            "N3q8ryccAAQ39o2f4AEAAAAAAAAjAAAAAAAAAIodV0niq5cBV10AAAO4A7IN17+ygW03NQCk/OKnDa8gtpGDh5oRlKDhTQxzSoJv6nH332qZ+qjaMjx+207+Xln5iKzDEE3GByzK6hsiok0Gb0artQUfEUS6XQnHkryCEH4mV/wlXLB9Uj/ZDYJi0nKsqBhGIo8USrhAusCut1IIDmGbz09HHTzGKi8wE9a0UfUVXecqwuRYVytlKSZ/dFkbfd7lDMA73ksHh/uoldEQ40X8BzBumrXAQKo7ThlG+ObeHGrXGA9ZHtjME4UCKo3OOS7PlHEQqyyC0SI4pAtlLqV8FRWCIvRhYzZsyq/lUt8Cw2STag2aM6bzjXHhLTuQlXiRgwNlN+45Z54Z0Ba5vkoqpyT8EsmQs5a3hm1qz7ihSTtj6nWM/kMTK8scdBdU7puNw1m+pggnpZYj1ZLMk+wLFzfSfqA92FF2JbFuHKEMdtA/aH29l8xOE2DYOAQAAAAAAIEzB64P1TnsvNck0/6zcBaxayIiL9MydYwk0dLXBZBbZLqBmRr51RGllyA6MPOuy/GvG8O3ADC6AjIL1g0xT7g38RZYxzrL2xp7vvUC8D/I7Frzg+cpGHJTMEEf0VKp/nkQQ+REx9oTKwfnfFDmxE7QVV/naatJH4GNb4pJAAAXBoFfAQmAgQAHCwEAASMDAQEFXQAQAAAMgKYKAcPsjE0AAA==";

        foreach (var (nombre, base64) in new[]
                 { ("demo.rar", rarBase64), ("demo.7z", sieteZBase64) })
        {
            string temporal = Path.Combine(Path.GetTempPath(),
                "explorador-csdb-autoprueba-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporal);
            try
            {
                File.WriteAllBytes(Path.Combine(temporal, nombre),
                    Convert.FromBase64String(base64));
                var extraidos = Descompresor.DescomprimirPendientes(temporal);
                string prg = Path.Combine(temporal, "demo", "programa.prg");
                string d64 = Path.Combine(temporal, "demo", "disco1.d64");
                Comprobar(extraidos.Count == 2 && File.Exists(prg) &&
                          new FileInfo(prg).Length == 152 &&
                          File.Exists(d64) &&
                          new FileInfo(d64).Length == 174848,
                    nombre + " extraído con subcarpeta (.prg + .d64)");
                Comprobar(File.Exists(Path.Combine(temporal,
                              Descompresor.PrefijoMarca + nombre)),
                    nombre + " deja marca de ya descomprimido");
                Comprobar(Descompresor.DescomprimirPendientes(temporal)
                              .Count == 0,
                    "repetir no re-extrae el " + nombre + " (marca)");
                Comprobar(ColeccionLocal.ListarFicheros(temporal)
                              .Any(f => f.EsLanzable &&
                                   f.RutaRelativa.EndsWith("disco1.d64")),
                    "el .d64 del " + nombre + " cuenta como lanzable");
            }
            finally
            {
                Directory.Delete(temporal, recursive: true);
            }
        }
        Comprobar(Descompresor.EsComprimido("demo.RAR") &&
                  Descompresor.EsComprimido("demo.7z") &&
                  !Descompresor.EsComprimido("demo.lha"),
            ".rar/.7z son comprimidos conocidos; .lha no");
    }

    // Contraseña MiSTer cifrada en el JSON con clave separada
    // (AES-GCM): ida y vuelta, el JSON no lleva el claro ni su
    // base64 trivial, la clave va en otro fichero con permisos
    // 600, y manipulado/clave errónea/clave ausente fallan de
    // forma controlada. También la migración de un JSON antiguo
    // con la contraseña en claro.
    private static void ProbarCifradoContrasena()
    {
        Console.WriteLine("Contraseña MiSTer cifrada (AES-GCM, clave separada):");
        const string contrasena = "ContrasenaDePrueba-123";
        string temporal = Path.Combine(Path.GetTempPath(),
            "explorador-csdb-cifrado-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporal);
        string rutaClave = Path.Combine(temporal,
            CifradoContrasena.NombreFicheroClave);
        try
        {
            // Ida y vuelta directa y nonce distinto cada vez.
            string cifrada1 = CifradoContrasena.Cifrar(contrasena, rutaClave);
            string cifrada2 = CifradoContrasena.Cifrar(contrasena, rutaClave);
            Comprobar(cifrada1.StartsWith("v1:") &&
                      CifradoContrasena.Descifrar(cifrada1, rutaClave) ==
                          contrasena,
                "cifrar/descifrar ida y vuelta");
            Comprobar(cifrada1 != cifrada2 &&
                      CifradoContrasena.Descifrar(cifrada2, rutaClave) ==
                          contrasena,
                "nonce aleatorio: dos cifrados distintos, ambos válidos");
            Comprobar(!cifrada1.Contains(contrasena) &&
                      !cifrada1.Contains(Convert.ToBase64String(
                          System.Text.Encoding.UTF8.GetBytes(contrasena))),
                "el cifrado no lleva el claro ni su base64 trivial");

            // Manipulado: cambiar un carácter del paquete debe
            // fallar la etiqueta GCM, de forma controlada.
            char[] tocada = cifrada1.ToCharArray();
            int pos = tocada.Length - 5;
            tocada[pos] = tocada[pos] == 'A' ? 'B' : 'A';
            bool falloControlado = false;
            try
            {
                CifradoContrasena.Descifrar(new string(tocada), rutaClave);
            }
            catch (InvalidOperationException) { falloControlado = true; }
            Comprobar(falloControlado,
                "cifrado manipulado: error controlado, sin descifrar");

            // Clave errónea: otro fichero de clave no descifra.
            string rutaClaveMala = Path.Combine(temporal, "otra-clave.key");
            File.WriteAllBytes(rutaClaveMala,
                RandomNumberGenerator.GetBytes(32));
            falloControlado = false;
            try { CifradoContrasena.Descifrar(cifrada1, rutaClaveMala); }
            catch (InvalidOperationException) { falloControlado = true; }
            Comprobar(falloControlado,
                "clave errónea: error controlado, sin descifrar");

            // Nivel Ajustes: guardar y releer el JSON de verdad,
            // en una carpeta de datos temporal. Si junto al
            // ejecutable hubiera un ajustes.json portable real,
            // no se toca: se salta esta parte.
            string portable = Path.Combine(AppContext.BaseDirectory,
                                           "ajustes.json");
            if (File.Exists(portable))
            {
                Console.WriteLine("  (ajustes.json portable junto al " +
                    "ejecutable: no se toca, parte de fichero saltada)");
                return;
            }
            string? datosAntes = Environment.GetEnvironmentVariable(
                "EXPLORADORCSDB_DATOS");
            Environment.SetEnvironmentVariable(
                "EXPLORADORCSDB_DATOS", temporal);
            try
            {
                var ajustes = new Ajustes
                {
                    MisterHost = "192.168.1.50",
                    MisterUsuario = "root",
                    MisterContrasena = contrasena,
                };
                Comprobar(ajustes.Guardar(), "ajustes guardados");
                string rutaJson = Ajustes.RutaAjustes;
                string json = File.ReadAllText(rutaJson);
                Comprobar(!json.Contains(contrasena) &&
                          !json.Contains(Convert.ToBase64String(
                              System.Text.Encoding.UTF8.GetBytes(
                                  contrasena))) &&
                          json.Contains("MisterContrasenaCifrada") &&
                          json.Contains("v1:"),
                    "el JSON guardado no lleva la contraseña en claro");
                string claveJuntoAlJson =
                    CifradoContrasena.RutaClavePara(rutaJson);
                Comprobar(claveJuntoAlJson != rutaJson &&
                          File.Exists(claveJuntoAlJson) &&
                          new FileInfo(claveJuntoAlJson).Length == 32 &&
                          !json.Contains(Convert.ToBase64String(
                              File.ReadAllBytes(claveJuntoAlJson))),
                    "clave de 256 bits en fichero separado, no en el JSON");
                if (!OperatingSystem.IsWindows())
                    Comprobar(File.GetUnixFileMode(claveJuntoAlJson) ==
                              (UnixFileMode.UserRead |
                               UnixFileMode.UserWrite),
                        "fichero de clave con permisos 600");
                var releidos = Ajustes.Cargar();
                Comprobar(releidos.MisterContrasena == contrasena &&
                          releidos.MisterContrasenaError == null,
                    "releídos: contraseña descifrada correctamente");

                // Sin clave: error claro, contraseña vacía y la
                // carga NO inventa una clave nueva.
                File.Delete(claveJuntoAlJson);
                var sinClave = Ajustes.Cargar();
                Comprobar(sinClave.MisterContrasena.Length == 0 &&
                          sinClave.MisterContrasenaError != null &&
                          sinClave.MisterContrasenaError.Contains("MiSTer") &&
                          !File.Exists(claveJuntoAlJson),
                    "sin clave: error en español y no se inventa otra");

                // Migración: JSON antiguo con el claro. Al cargar
                // se cifra, se reescribe sin claro y relee bien.
                File.WriteAllText(rutaJson,
                    "{\"MisterHost\":\"192.168.1.50\"," +
                    "\"MisterUsuario\":\"root\"," +
                    "\"MisterContrasena\":\"" + contrasena + "\"}");
                var migrados = Ajustes.Cargar();
                string jsonMigrado = File.ReadAllText(rutaJson);
                Comprobar(migrados.MisterContrasena == contrasena &&
                          !jsonMigrado.Contains(contrasena) &&
                          jsonMigrado.Contains("MisterContrasenaCifrada") &&
                          Ajustes.Cargar().MisterContrasena == contrasena,
                    "migración del claro antiguo: cifrado y sin rastro");
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    "EXPLORADORCSDB_DATOS", datosAntes);
            }
        }
        finally
        {
            Directory.Delete(temporal, recursive: true);
        }
    }

    // Lógica MiSTer sin MiSTer de verdad: validación de ajustes,
    // MGL generado, rutas remotas saneadas, comandos SSH, huella
    // de host, formatos y conexión fallida controlada contra un
    // puerto local cerrado (debe dar error claro, no colgarse).
    private static void ProbarMister()
    {
        Console.WriteLine("MiSTer (lógica, sin hardware):");
        var ajustes = new Ajustes
        {
            MisterHost = "192.168.1.50",
            MisterUsuario = "root",
            MisterContrasena = "de-prueba",
        };
        Comprobar(MisterLanzador.Validar(ajustes) == null,
            "ajustes MiSTer válidos pasan");
        Comprobar(MisterLanzador.Validar(new Ajustes()) != null,
            "sin IP de MiSTer no valida");
        ajustes.MisterPuerto = 99999;
        Comprobar(MisterLanzador.Validar(ajustes) != null,
            "puerto imposible no valida");
        ajustes.MisterPuerto = 22;
        ajustes.MisterCoreC64 = "../C64";
        Comprobar(MisterLanzador.Validar(ajustes) != null,
            "core con .. no valida");
        ajustes.MisterCoreC64 = "_Computer/C64";

        var demo = new Demo
        {
            Nombre = "Demo & Prueba", IdCsdb = 12345,
        };
        var fichero = new FicheroDemo
        {
            RutaRelativa = "pack/side1.d64",
            RutaCompleta = "/tmp/pack/side1.d64",
        };
        Comprobar(MisterLanzador.RutaEnMgl(demo, fichero) ==
                  "ExploradorCSDb/12345-Demo & Prueba/pack/side1.d64",
            "ruta MGL relativa a games/C64");
        // Un disco se monta en la unidad #8 (s/0); un PRG se
        // carga por la ranura f/1 (CONF_STR del core C64).
        string mgl = MisterLanzador.GenerarMgl(
            "_Computer/C64", MisterLanzador.RutaEnMgl(demo, fichero));
        Comprobar(mgl.Contains("<rbf>_Computer/C64</rbf>") &&
                  mgl.Contains("type=\"s\" index=\"0\"") &&
                  mgl.Contains("Demo &amp; Prueba"),
            "MGL disco .d64 montado en #8 (s/0) y XML escapado");
        string mglPrg = MisterLanzador.GenerarMgl(
            "_Computer/C64", "ExploradorCSDb/12345-Demo/demo.prg");
        Comprobar(mglPrg.Contains("type=\"f\" index=\"1\""),
            "MGL PRG cargado por ranura f/1");
        // Multidisco: al lanzar un disco se suben todos los
        // discos hermanos (con subcarpetas), no el .prg ni notas.
        var demoMulti = new Demo
        {
            Nombre = "Multi", IdCsdb = 999,
            Ficheros = new List<FicheroDemo>
            {
                new() { RutaRelativa = "pack/side1.d64" },
                new() { RutaRelativa = "pack/side2.d64" },
                new() { RutaRelativa = "extra/side3.g64" },
                new() { RutaRelativa = "pack/loader.prg" },
                new() { RutaRelativa = "pack/notas.txt" },
            },
        };
        var aSubir = MisterLanzador.FicherosASubir(
            demoMulti, demoMulti.Ficheros[0]);
        Comprobar(aSubir.Count == 3 &&
                  aSubir.All(f => MisterLanzador.EsDisco(f.RutaRelativa)),
            "multidisco: se suben los 3 discos hermanos");
        Comprobar(MisterLanzador.RutaEnMgl(demoMulti, aSubir[2]) ==
                  "ExploradorCSDb/999-Multi/extra/side3.g64",
            "multidisco: subcarpeta del paquete respetada");
        Comprobar(MisterLanzador.SanearRutaRelativa(
                      "../fuera\\..\\disco1.d64") == "fuera/disco1.d64",
            "ruta remota saneada sin .. ni barras invertidas");
        Comprobar(MisterLanzador.RutaMglRemota ==
                  "/media/fat/_Utility/ExploradorCSDb.mgl" &&
                  MisterLanzador.ComandoLoadCore() ==
                  "echo 'load_core " +
                  "/media/fat/_Utility/ExploradorCSDb.mgl' " +
                  "> /dev/MiSTer_cmd",
            "lanzador en _Utility, no en la raíz de la SD");
        Comprobar(MisterLanzador.ComandoLimpiarMglAntiguo() ==
                  "rm -f '/media/fat/ExploradorCSDb.mgl' " +
                  "'/media/fat/Utility/ExploradorCSDb.mgl'",
            "limpieza: solo los dos .mgl antiguos exactos");
        Comprobar(!MisterLanzador.ComandoLimpiarMglAntiguo()
                      .Contains("*") &&
                  !MisterLanzador.ComandoLimpiarMglAntiguo()
                      .Contains("-r"),
            "limpieza sin comodines ni recursivo: nada más se borra");
        // Tema: por defecto claro; oscuro/sistema se respetan
        // y cualquier valor raro cae a claro. Y viaja en JSON.
        Comprobar(new Ajustes().Tema == "claro" &&
                  Ajustes.NormalizarTema("oscuro") == "oscuro" &&
                  Ajustes.NormalizarTema(" Sistema ") == "sistema" &&
                  Ajustes.NormalizarTema("morado") == "claro" &&
                  Ajustes.NormalizarTema(null) == "claro",
            "tema: claro por defecto, valores raros a claro");
        var ajustesTema = System.Text.Json.JsonSerializer
            .Deserialize<Ajustes>(System.Text.Json.JsonSerializer
                .Serialize(new Ajustes { Tema = "oscuro" }))!;
        Comprobar(ajustesTema.Tema == "oscuro",
            "tema guardado y releído del JSON");
        Comprobar(MisterLanzador.ComandoComprobarCore("_Computer/C64") ==
                  "ls '/media/fat/_Computer/C64'*.rbf 2>/dev/null",
            "comando de comprobación del core");
        Comprobar(MisterLanzador.DecidirHuella("", "SHA256:abc") ==
                      MisterLanzador.DecisionHuella.AceptarYGuardar &&
                  MisterLanzador.DecidirHuella("SHA256:abc", "SHA256:abc") ==
                      MisterLanzador.DecisionHuella.Aceptar &&
                  MisterLanzador.DecidirHuella("SHA256:abc", "SHA256:xyz") ==
                      MisterLanzador.DecisionHuella.Rechazar,
            "huella SSH: primera vez guarda, cambio rechaza");
        Comprobar(MisterLanzador.EsFormatoMister("demo.prg") &&
                  MisterLanzador.EsFormatoMister("demo.D64") &&
                  MisterLanzador.EsFormatoMister("demo.crt") &&
                  MisterLanzador.EsFormatoMister("demo.tap") &&
                  !MisterLanzador.EsFormatoMister("demo.x64") &&
                  !MisterLanzador.EsFormatoMister("musica.sid"),
            "formatos MiSTer: prg/d64/crt/tap sí, x64/sid no");
        Comprobar(MisterLanzador.ArrancaSolo("demo.prg") &&
                  MisterLanzador.ArrancaSolo("demo.crt") &&
                  !MisterLanzador.ArrancaSolo("demo.d64"),
            "arranque solo: prg/crt sí, disco no");

        // Los ajustes MiSTer viajan en el JSON local y vuelven.
        string json = System.Text.Json.JsonSerializer.Serialize(ajustes);
        var releidos = System.Text.Json.JsonSerializer
            .Deserialize<Ajustes>(json)!;
        Comprobar(releidos.MisterHost == "192.168.1.50" &&
                  releidos.MisterUsuario == "root" &&
                  releidos.MisterCoreC64 == "_Computer/C64",
            "ajustes MiSTer guardados y releídos del JSON");

        // Conexión fallida controlada: puerto 1 de localhost,
        // cerrado. Debe volver con error claro y rápido.
        var ajustesMalos = new Ajustes
        {
            MisterHost = "127.0.0.1", MisterPuerto = 1,
            MisterUsuario = "root", MisterContrasena = "de-prueba",
        };
        var lanzador = new MisterLanzador(ajustesMalos);
        var (error, _) = lanzador.ProbarConexionAsync()
            .GetAwaiter().GetResult();
        Comprobar(error != null && error.Contains("127.0.0.1"),
            "conexión fallida controlada da error claro");
    }

    // Escaneo de colección local: la carpeta dada o una sintética
    // con dos meses y un zip extraído en subcarpeta.
    private static void ProbarEscaneoLocal(string? carpeta)
    {
        Console.WriteLine("Escaneo de colección local:");
        string raiz;
        bool sintetica = carpeta == null;
        if (sintetica)
        {
            raiz = Path.Combine(Path.GetTempPath(),
                "explorador-csdb-coleccion-" + Guid.NewGuid().ToString("N"));
            CrearDemoSintetica(raiz, "2026-11", "C64 Basic Demo",
                "2026-11-01 - Rings Of Medusa - AMID [265613]",
                "Rings Of Medusa", "AMID", "2026-11-01", 265613,
                new[] { "rings.prg" });
            CrearDemoSintetica(raiz, "2026-11", "C64 Demo",
                "2026-11-01 - Breadbin - Atlantis [265512]",
                "Breadbin", "Atlantis", "2026-11-01", 265512,
                new[] { "pack/side2.d64", "pack/side1.d64", "pack/notas.txt" });
            CrearDemoSintetica(raiz, "2026-10", "C64 One-File Demo",
                "2026-10-05 - Otra - Grupo [1]",
                "Otra", "Grupo", "2026-10-05", 1, new[] { "otra.prg" });
            // Carpeta ajena que debe ignorarse sin romper.
            Directory.CreateDirectory(Path.Combine(raiz, "no-es-un-mes", "x"));
        }
        else
        {
            raiz = carpeta!;
        }

        try
        {
            var demos = ColeccionLocal.Escanear(raiz);
            Console.WriteLine("  Carpeta: " + ColeccionLocal.NormalizarRaiz(raiz));
            Console.WriteLine("  Demos encontradas: " + demos.Count);
            foreach (var grupoMes in demos.GroupBy(d => d.Mes)
                         .OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var porTipo = grupoMes.GroupBy(d => d.Tipo)
                    .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.Key + "=" + g.Count());
                Console.WriteLine("    " + grupoMes.Key + ": " +
                                  grupoMes.Count() + " (" +
                                  string.Join(", ", porTipo) + ")");
            }
            int conPrincipal = demos.Count(d => d.FicheroPrincipal != null);
            Console.WriteLine("  Con fichero principal lanzable: " + conPrincipal);
            foreach (var demo in demos.Take(3))
                Console.WriteLine("    ej. " + demo.Fecha + " " + demo.Nombre +
                                  " → " + (demo.FicheroPrincipal?.RutaRelativa ?? "(sin lanzable)"));

            Comprobar(demos.Count > 0, "se encontraron demos");
            Comprobar(demos.All(d => d.Nombre.Length > 0 && d.Tipo.Length > 0),
                "todas con nombre y tipo");
            if (sintetica)
            {
                Comprobar(demos.Count == 3, "sintética: 3 demos, carpeta ajena ignorada");
                var breadbin = demos.First(d => d.Nombre == "Breadbin");
                Comprobar(breadbin.FicheroPrincipal!.RutaRelativa
                              .EndsWith("side1.d64"),
                    "sintética: principal side1 en subcarpeta de zip");
            }
        }
        finally
        {
            if (sintetica) Directory.Delete(raiz, recursive: true);
        }
    }

    private static void CrearDemoSintetica(string raiz, string mes, string tipo,
        string carpeta, string nombre, string grupo, string fecha, int id,
        string[] ficheros)
    {
        string ruta = Path.Combine(raiz, mes, tipo, carpeta);
        Directory.CreateDirectory(ruta);
        foreach (string fichero in ficheros)
        {
            string destino = Path.Combine(ruta, fichero);
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            File.WriteAllBytes(destino, new byte[1024]);
        }
        var demo = new Demo
        {
            Nombre = nombre, Grupo = grupo, Tipo = tipo, Fecha = fecha,
            Mes = mes, IdCsdb = id,
            Url = "https://csdb.dk/release/?id=" + id, CarpetaLocal = ruta,
        };
        ColeccionLocal.EscribirInfoTxt(demo,
            ficheros.Select(f => "  " + f));
    }

    // ---------- Autoprueba contra CSDb de verdad ----------

    public static int EjecutarRed(string mes)
    {
        Console.WriteLine("Autoprueba en red contra CSDb, mes " + mes +
                          " (con las pausas de prudencia de la app)");
        try
        {
            EjecutarRedAsync(mes).GetAwaiter().GetResult();
        }
        catch (CsdbException ex)
        {
            Console.WriteLine("  MAL  " + ex.Message);
            _mal++;
        }
        Console.WriteLine("Resultado: " + _bien + " bien, " + _mal + " mal.");
        return _mal == 0 ? 0 : 1;
    }

    // Búsqueda global contra CSDb de verdad: dos peticiones
    // (nombre y grupo) con las pausas de la app, conteos por
    // vía y la ficha de un resultado para comprobar que se
    // rellena igual que desde el mes. No descarga la demo.
    public static int EjecutarBusquedaRed(string texto)
    {
        Console.WriteLine("Autoprueba de búsqueda global contra CSDb: «" +
                          texto + "» (con las pausas de prudencia)");
        try
        {
            EjecutarBusquedaRedAsync(texto).GetAwaiter().GetResult();
        }
        catch (CsdbException ex)
        {
            Console.WriteLine("  MAL  " + ex.Message);
            _mal++;
        }
        Console.WriteLine("Resultado: " + _bien + " bien, " + _mal + " mal.");
        return _mal == 0 ? 0 : 1;
    }

    private static async Task EjecutarBusquedaRedAsync(string texto)
    {
        // Caché temporal para no tocar los datos reales.
        string temporal = Path.Combine(Path.GetTempPath(),
            "explorador-csdb-busqueda-" + Guid.NewGuid().ToString("N"));
        // También las cachés de fichas/capturas van a lo temporal.
        Environment.SetEnvironmentVariable("EXPLORADORCSDB_DATOS", temporal);
        var ajustes = new Ajustes
        {
            CarpetaCache = Path.Combine(temporal, "cache"),
        };
        var cliente = new ClienteCsdb(ajustes);
        try
        {
            var resultado = await cliente.BuscarGlobalAsync(
                texto, tipo: null,
                mensaje => Console.WriteLine("  " + mensaje));
            Console.WriteLine("  Por nombre: " + resultado.TotalPorNombre +
                              " en CSDb; por grupo: " +
                              resultado.TotalPorGrupo +
                              "; mostradas sin duplicados: " +
                              resultado.Demos.Count);
            foreach (var demo in resultado.Demos.Take(10))
                Console.WriteLine("    #" + demo.IdCsdb + " " + demo.Nombre +
                                  " (coincide por " +
                                  demo.CoincidenciaBusqueda + ")");
            Comprobar(resultado.Demos.Count > 0,
                "la búsqueda global devuelve demos");
            Comprobar(resultado.Demos
                          .Select(d => d.IdCsdb).Distinct().Count() ==
                      resultado.Demos.Count,
                "sin duplicados entre las dos vías");
            Comprobar(resultado.Demos.All(d =>
                          d.CoincidenciaBusqueda.Length > 0),
                "cada resultado dice si coincide por demo o grupo");

            // Ficha de «Edge of Disgrace» si salió; si no, la
            // primera. Debe rellenar grupo, tipo, fecha y mes.
            var elegida = resultado.Demos.FirstOrDefault(d =>
                              d.Nombre.Contains("Edge of Disgrace",
                                  StringComparison.OrdinalIgnoreCase))
                          ?? resultado.Demos[0];
            await cliente.CargarFichaAsync(elegida);
            Console.WriteLine("  Ficha: #" + elegida.IdCsdb + " " +
                              elegida.Nombre + " · " + elegida.Grupo +
                              " · " + elegida.Tipo + " · " +
                              elegida.Fecha + " · mes " + elegida.Mes +
                              " · enlaces " + elegida.Enlaces.Count +
                              " · captura " +
                              (elegida.UrlCaptura ?? "(sin)"));
            Comprobar(elegida.Grupo.Length > 0 &&
                      ColeccionLocal.TiposDemo.Contains(elegida.Tipo) &&
                      elegida.Fecha.Length >= 4,
                "la ficha rellena grupo, tipo demo y fecha");
            Comprobar(elegida.Mes.Length == 0 ||
                      elegida.Fecha.StartsWith(elegida.Mes,
                          StringComparison.Ordinal),
                "el mes sale de la fecha de la ficha");
        }
        finally
        {
            if (Directory.Exists(temporal))
                Directory.Delete(temporal, recursive: true);
        }
    }

    private static async Task EjecutarRedAsync(string mes)
    {
        // Caché temporal para no tocar los datos reales del usuario.
        string temporal = Path.Combine(Path.GetTempPath(),
            "explorador-csdb-red-" + Guid.NewGuid().ToString("N"));
        var ajustes = new Ajustes { CarpetaCache = Path.Combine(temporal, "cache") };
        var cliente = new ClienteCsdb(ajustes);
        try
        {
            var demos = await cliente.DescargarCatalogoAsync(mes);
            Console.WriteLine("  Catálogo " + mes + ": " + demos.Count + " demos");
            foreach (var porTipo in demos.GroupBy(d => d.Tipo)
                         .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                Console.WriteLine("    " + porTipo.Key + "=" + porTipo.Count());
            Comprobar(demos.Count > 0, "catálogo del mes con demos");
            Comprobar(demos.All(d => d.Mes == mes), "todas del mes pedido");

            // Ficha + descarga de una demo pequeña y conocida si está
            // en el mes; si no, la primera del catálogo. La 10253
            // («Rambo Music Selector», 1985-12) trae un .d64.gz:
            // sirve para comprobar la descompresión en red.
            var demo = demos.FirstOrDefault(d => d.IdCsdb == 10253)
                       ?? demos.FirstOrDefault(d => d.IdCsdb == 265613)
                       ?? demos[0];
            await cliente.CargarFichaAsync(demo);
            Console.WriteLine("  Ficha: " + demo.Nombre + " · " + demo.Grupo +
                              " · enlaces " + demo.Enlaces.Count +
                              " · captura " + (demo.UrlCaptura ?? "(sin)"));
            Comprobar(demo.Enlaces.Any(e => e.EsInterno),
                "la ficha trae descargas internas");

            await cliente.DescargarDemoAsync(demo,
                mensaje => Console.WriteLine("  " + mensaje));
            Comprobar(demo.Descargada && demo.FicheroPrincipal != null,
                "demo descargada a la caché con fichero principal");
            if (demo.FicheroPrincipal != null)
            {
                string ruta = demo.FicheroPrincipal.RutaCompleta;
                using var sha = SHA256.Create();
                string huella = Convert.ToHexString(
                    sha.ComputeHash(File.ReadAllBytes(ruta))).ToLowerInvariant();
                Console.WriteLine("  Principal: " + demo.FicheroPrincipal.RutaRelativa +
                                  " (" + demo.FicheroPrincipal.Bytes +
                                  " bytes, sha256 " + huella + ")");
            }
        }
        finally
        {
            if (Directory.Exists(temporal))
                Directory.Delete(temporal, recursive: true);
        }
    }
}
