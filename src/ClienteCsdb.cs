// ClienteCsdb.cs
// Acceso en línea a csdb.dk, con mucha prudencia:
//
//   - Catálogo del mes: UNA petición a latestreleases.php (el
//     listado de releases hasta fin de mes) y se filtran en local
//     los cuatro tipos demo. El webservice XML no tiene listado,
//     solo fichas por id, por eso el catálogo sale del listado.
//   - Búsqueda global en todo CSDb (v1.4, como la de Android TV
//     v0.61): DOS peticiones a la búsqueda avanzada de csdb.dk,
//     una por nombre de release y otra por grupo, limitadas a
//     los cuatro tipos demo, hasta 100 resultados por vía.
//   - Ficha de una demo: webservice XML
//     (csdb.dk/webservice/?type=release&id=...), que trae grupos,
//     evento, créditos, captura y enlaces de descarga internos.
//     Solo se pide al seleccionar la demo, nunca en ráfaga.
//   - Descarga al lanzar: los ficheros internos de la ficha, a la
//     caché local con la misma estructura que la colección del HP,
//     descomprimiendo .zip/.tar.gz/.tgz/.tar/.rar/.7z/.gz (Descompresor.cs).
//
// Prudencia obligatoria (CSDb limita y devuelve 429 si se le
// martillea; sus reglas del webservice piden User-Agent propio con
// contacto, una petición cada vez, pausas generosas y cachear):
//   - Todas las peticiones pasan por una puerta que las serializa
//     y deja al menos 3 segundos entre una y otra.
//   - Catálogo, fichas y capturas se cachean en disco con fecha;
//     con caché, la app funciona sin red.
//   - Ante un 429 no se reintenta en bucle: se avisa al usuario y
//     se sigue con lo cacheado.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace ExploradorCSDb;

// Error de comunicación con CSDb con mensaje listo para mostrar.
public class CsdbException : Exception
{
    public bool Es429 { get; }
    public CsdbException(string mensaje, bool es429 = false) : base(mensaje)
        => Es429 = es429;
}

public class ClienteCsdb
{
    // Pausa mínima entre peticiones a csdb.dk.
    private static readonly TimeSpan PausaMinima = TimeSpan.FromSeconds(3);

    private readonly Ajustes _ajustes;
    private readonly HttpClient _http;

    // Puerta de peticiones: una cada vez y espaciadas.
    private readonly SemaphoreSlim _puerta = new SemaphoreSlim(1, 1);
    private DateTime _ultimaPeticion = DateTime.MinValue;

    public ClienteCsdb(Ajustes ajustes)
    {
        _ajustes = ajustes;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        // User-Agent propio, como piden las reglas del webservice.
        string contacto = ajustes.Contacto.Trim();
        string ua = contacto.Length > 0
            ? "ExploradorCSDb/1.4.0 (LencioAsimov; " + contacto + ")"
            : "ExploradorCSDb/1.4.0 (LencioAsimov)";
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(ua);
    }

    // ---------- Puerta de peticiones ----------

    // Ejecuta una petición GET respetando la pausa y traduciendo
    // los errores a mensajes claros. Devuelve los bytes.
    private async Task<byte[]> PedirAsync(string url, string queEs)
    {
        await _puerta.WaitAsync();
        try
        {
            var espera = _ultimaPeticion + PausaMinima - DateTime.UtcNow;
            if (espera > TimeSpan.Zero) await Task.Delay(espera);
            _ultimaPeticion = DateTime.UtcNow;

            using var respuesta = await _http.GetAsync(url);
            if (respuesta.StatusCode == HttpStatusCode.TooManyRequests)
            {
                string reintento = respuesta.Headers.RetryAfter?.Delta is TimeSpan t
                    ? " Pide esperar unos " + Math.Ceiling(t.TotalMinutes) + " min."
                    : "";
                throw new CsdbException(
                    "CSDb está limitando las peticiones (429) al pedir " + queEs + "." +
                    reintento + " Espera un rato y vuelve a intentarlo; " +
                    "mientras tanto puedes usar lo ya cacheado o tu carpeta local.",
                    es429: true);
            }
            if (!respuesta.IsSuccessStatusCode)
                throw new CsdbException(
                    "CSDb respondió " + (int)respuesta.StatusCode +
                    " al pedir " + queEs + ".");
            return await respuesta.Content.ReadAsByteArrayAsync();
        }
        catch (HttpRequestException ex)
        {
            throw new CsdbException(
                "Sin conexión con CSDb al pedir " + queEs + " (" + ex.Message +
                "). Puedes seguir con lo cacheado o con tu carpeta local.");
        }
        catch (TaskCanceledException)
        {
            throw new CsdbException(
                "CSDb tardó demasiado al pedir " + queEs +
                ". Puedes seguir con lo cacheado o con tu carpeta local.");
        }
        finally
        {
            _puerta.Release();
        }
    }

    // ---------- Catálogo del mes ----------

    // Envoltorio de la caché de catálogo: mes, cuándo se bajó y demos.
    private class CatalogoCache
    {
        public string Mes { get; set; } = "";
        public string FechaDescarga { get; set; } = "";
        public List<Demo> Demos { get; set; } = new List<Demo>();
    }

    private static string RutaCatalogo(string mes) =>
        Path.Combine(Ajustes.CacheCatalogo, mes + ".json");

    // Catálogo cacheado del mes, o null si nunca se bajó.
    public (List<Demo> Demos, string FechaDescarga)? CatalogoEnCache(string mes)
    {
        try
        {
            string ruta = RutaCatalogo(mes);
            if (!File.Exists(ruta)) return null;
            var cache = JsonSerializer.Deserialize<CatalogoCache>(File.ReadAllText(ruta));
            if (cache == null) return null;
            // Marca las que ya están descargadas en la caché local.
            foreach (var demo in cache.Demos) MarcarSiDescargada(demo);
            return (cache.Demos, cache.FechaDescarga);
        }
        catch
        {
            return null;
        }
    }

    // Descarga el catálogo del mes y lo cachea.
    // latestreleases.php devuelve las releases hasta el día dado;
    // pidiendo hasta fin de mes con count amplio entra el mes
    // entero (noviembre 2026: 460 releases de todo tipo, 58 demos).
    // En los meses de la época dorada (1986-1990) puede haber más
    // de 1200 releases de todo tipo en un solo mes, así que si el
    // listado no llega a antes del día 1 se repite la petición
    // con un count mayor (cada petición sigue pasando por la
    // puerta espaciada; lo normal es una sola).
    public async Task<List<Demo>> DescargarCatalogoAsync(string mes)
    {
        var partes = mes.Split('-');
        int ano = int.Parse(partes[0]);
        int mesNum = int.Parse(partes[1]);
        int ultimoDia = DateTime.DaysInMonth(ano, mesNum);
        List<Demo> demos = new List<Demo>();
        foreach (int count in new[] { 1200, 3000, 6000 })
        {
            string url = "https://csdb.dk/latestreleases.php?count=" + count +
                         "&day=" + ultimoDia + "&month=" + mesNum +
                         "&year=" + ano + "&page=1";
            byte[] bytes = await PedirAsync(url,
                "el catálogo de " + Formato.NombreMes(mes));
            string html = System.Text.Encoding.UTF8.GetString(bytes);
            demos = ParsearListado(html, mes);
            if (ListadoCubreMes(html, mes)) break;
        }
        foreach (var demo in demos) MarcarSiDescargada(demo);

        Directory.CreateDirectory(Ajustes.CacheCatalogo);
        var cache = new CatalogoCache
        {
            Mes = mes,
            FechaDescarga = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            Demos = demos,
        };
        File.WriteAllText(RutaCatalogo(mes),
            JsonSerializer.Serialize(cache, new JsonSerializerOptions { WriteIndented = true }));
        return demos;
    }

    // ¿El listado llega a antes del día 1 del mes pedido? Si la
    // fecha más antigua del listado es anterior al mes, el mes
    // entero está dentro; si no, count se quedó corto y hay que
    // pedir más (meses con miles de releases, años 80).
    public static bool ListadoCubreMes(string html, string mes)
    {
        string inicio = mes + "-01";
        foreach (Match fecha in Regex.Matches(html, @"\d{4}-\d{2}-\d{2}"))
            if (string.CompareOrdinal(fecha.Value, inicio) < 0)
                return true;
        return false;
    }

    // Extrae las demos del mes del HTML del listado. Cada fila trae
    // enlace a la release, tipo y fecha; los grupos son los enlaces
    // a /group/ o /scener/ de la misma fila.
    public static List<Demo> ParsearListado(string html, string mes)
    {
        var demos = new List<Demo>();
        var vistos = new HashSet<int>();
        foreach (Match fila in Regex.Matches(html, @"<tr>(.*?)</tr>",
                     RegexOptions.Singleline))
        {
            var m = Regex.Match(fila.Groups[1].Value,
                @"release/\?id=(\d+)"">([^<]+)</a>.*?releasetype_id=\d+[^>]*>([^<]+)</a>.*?(\d{4}-\d{2}-(?:\d{2}|\?\?))",
                RegexOptions.Singleline);
            if (!m.Success) continue;
            string tipo = WebUtility.HtmlDecode(m.Groups[3].Value).Trim();
            string fecha = m.Groups[4].Value;
            // Demos antiguas sin día conocido ("1988-06-??"): la
            // fecha queda como "1988-06" (el "?" no vale en nombres
            // de carpeta en Windows y el mes sí se conoce).
            if (fecha.EndsWith("-??", StringComparison.Ordinal))
                fecha = fecha.Substring(0, 7);
            if (!ColeccionLocal.TiposDemo.Contains(tipo)) continue;
            if (!fecha.StartsWith(mes, StringComparison.Ordinal)) continue;
            int id = int.Parse(m.Groups[1].Value);
            if (!vistos.Add(id)) continue;

            var grupos = Regex.Matches(fila.Groups[1].Value,
                    @"href=""/(?:group|scener)/\?id=\d+"">([^<]+)</a>")
                .Select(g => WebUtility.HtmlDecode(g.Groups[1].Value).Trim())
                .Where(g => g.Length > 0)
                .ToList();

            demos.Add(new Demo
            {
                IdCsdb = id,
                Nombre = WebUtility.HtmlDecode(m.Groups[2].Value).Trim(),
                Grupo = string.Join(", ", grupos),
                Tipo = tipo,
                Fecha = fecha,
                Mes = mes,
                Url = "https://csdb.dk/release/?id=" + id,
            });
        }
        return demos
            .OrderByDescending(d => d.Fecha, StringComparer.Ordinal)
            .ThenBy(d => d.Nombre, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Si la demo ya está en la caché de descargas, enlaza su carpeta
    // y sus ficheros para poder lanzarla sin red.
    public void MarcarSiDescargada(Demo demo)
    {
        string carpeta = demo.RutaEnRaiz(_ajustes.CacheEfectiva);
        if (!Directory.Exists(carpeta)) return;
        // Demos bajadas con versiones anteriores pueden traer
        // .gz/.tar.gz sin descomprimir: se abren ahora.
        Descompresor.DescomprimirPendientes(carpeta);
        var ficheros = ColeccionLocal.ListarFicheros(carpeta);
        if (ficheros.Count == 0) return;
        demo.CarpetaLocal = carpeta;
        demo.Ficheros = ficheros;
    }

    // ---------- Ficha (webservice XML) ----------

    private static string RutaFicha(int id) =>
        Path.Combine(Ajustes.CacheFichas, id + ".json");

    // Rellena la demo con su ficha: primero de la caché en disco;
    // si no está, una petición al webservice y a cachearla.
    // Devuelve true si la ficha vino de la red.
    public async Task<bool> CargarFichaAsync(Demo demo)
    {
        if (demo.FichaCargada || demo.IdCsdb == null) return false;
        int id = demo.IdCsdb.Value;

        string rutaCache = RutaFicha(id);
        if (File.Exists(rutaCache))
        {
            try
            {
                var guardada = JsonSerializer.Deserialize<Demo>(File.ReadAllText(rutaCache));
                if (guardada != null)
                {
                    AplicarFicha(demo, guardada);
                    return false;
                }
            }
            catch
            {
                // Caché dañada: se vuelve a pedir.
            }
        }

        byte[] bytes = await PedirAsync(
            "https://csdb.dk/webservice/?type=release&id=" + id,
            "la ficha de «" + demo.Nombre + "»");
        var ficha = ParsearFichaXml(System.Text.Encoding.UTF8.GetString(bytes), demo);
        AplicarFicha(demo, ficha);

        Directory.CreateDirectory(Ajustes.CacheFichas);
        File.WriteAllText(rutaCache,
            JsonSerializer.Serialize(ficha, new JsonSerializerOptions { WriteIndented = true }));
        return true;
    }

    // Copia los datos de ficha sobre la demo sin pisar su estado
    // local (carpeta/ficheros descargados). Público para la
    // autoprueba. Un resultado de la búsqueda global llega solo
    // con id y nombre: la ficha le rellena grupo, tipo, fecha y
    // mes (el mes hace falta para su carpeta en la caché, igual
    // que una demo del catálogo del mes). La fecha de la ficha
    // solo pisa la que hubiera si es más completa (una demo del
    // mes ya trae su día del listado).
    public static void AplicarFicha(Demo destino, Demo ficha)
    {
        destino.Enlaces = ficha.Enlaces;
        destino.UrlCaptura = ficha.UrlCaptura;
        destino.Evento = ficha.Evento;
        destino.Puesto = ficha.Puesto;
        destino.Creditos = ficha.Creditos;
        if (ficha.Grupo.Length > 0) destino.Grupo = ficha.Grupo;
        if (destino.Tipo.Length == 0 && ficha.Tipo.Length > 0)
            destino.Tipo = ficha.Tipo;
        if (ficha.Fecha.Length > destino.Fecha.Length)
            destino.Fecha = ficha.Fecha;
        if (destino.Mes.Length == 0 && destino.Fecha.Length >= 7)
            destino.Mes = destino.Fecha.Substring(0, 7);
        destino.FichaCargada = true;
    }

    // Parsea el XML del webservice. La demo base aporta id/mes/tipo
    // del catálogo; el XML aporta el resto.
    public static Demo ParsearFichaXml(string xml, Demo baseDemo)
    {
        var doc = XDocument.Parse(xml);
        var release = doc.Root?.Element("Release")
            ?? throw new CsdbException("La ficha de CSDb vino vacía o con otro formato.");

        string Texto(string nombre) =>
            release.Element(nombre)?.Value.Trim() ?? "";

        var ficha = new Demo
        {
            IdCsdb = baseDemo.IdCsdb,
            Nombre = Texto("Name") is { Length: > 0 } n ? n : baseDemo.Nombre,
            Tipo = Texto("Type") is { Length: > 0 } t ? t : baseDemo.Tipo,
            Mes = baseDemo.Mes,
            Url = baseDemo.Url,
            FichaCargada = true,
        };

        // Fecha: con día si viene completo; si solo hay año y mes
        // (frecuente en demos de los 80), queda como "1988-06"; y
        // si solo hay año (las que solo salen en la búsqueda
        // global, en ningún mes concreto), queda el año "1988".
        if (int.TryParse(Texto("ReleaseYear"), out int ano) && ano > 0)
        {
            ficha.Fecha = ano.ToString("0000");
            if (int.TryParse(Texto("ReleaseMonth"), out int mes) &&
                mes >= 1 && mes <= 12)
            {
                ficha.Fecha += "-" + mes.ToString("00");
                if (int.TryParse(Texto("ReleaseDay"), out int dia) &&
                    dia >= 1 && dia <= 31)
                    ficha.Fecha += "-" + dia.ToString("00");
            }
        }
        // Mes derivado de la fecha si la demo base no lo traía
        // (resultado de búsqueda global): así la ficha cacheada
        // ya sabe en qué mes va su carpeta de la caché.
        if (ficha.Mes.Length == 0 && ficha.Fecha.Length >= 7)
            ficha.Mes = ficha.Fecha.Substring(0, 7);

        // Grupos que la publicaron.
        var grupos = release.Element("ReleasedBy")?
            .Elements("Group")
            .Select(g => g.Element("Name")?.Value.Trim() ?? "")
            .Where(g => g.Length > 0)
            .ToList() ?? new List<string>();
        ficha.Grupo = string.Join(", ", grupos);

        // Party y puesto en la compo, si salió en una.
        ficha.Evento = release.Element("ReleasedAt")?.Element("Event")?
            .Element("Name")?.Value.Trim();
        var logro = release.Element("Achievement");
        if (logro != null)
        {
            string compo = logro.Element("Compo")?.Value.Trim() ?? "";
            string puesto = logro.Element("Place")?.Value.Trim() ?? "";
            if (compo.Length > 0)
                ficha.Puesto = (puesto.Length > 0 ? puesto + "º en " : "") + compo;
        }

        // Captura de pantalla (URL; se baja aparte y se cachea).
        string captura = Texto("ScreenShot");
        ficha.UrlCaptura = captura.Length > 0 ? captura : null;

        // Créditos resumidos: "Code: Harvey", "Music: ...".
        ficha.Creditos = release.Element("Credits")?.Elements("Credit")
            .Select(c =>
            {
                string tipo = c.Element("CreditType")?.Value.Trim() ?? "";
                string quien = c.Element("Handle")?.Element("Handle")?.Value.Trim() ?? "";
                return tipo.Length > 0 && quien.Length > 0 ? tipo + ": " + quien : "";
            })
            .Where(c => c.Length > 0)
            .ToList() ?? new List<string>();

        // Enlaces de descarga (internos de csdb.dk y externos).
        ficha.Enlaces = release.Element("DownloadLinks")?.Elements("DownloadLink")
            .Select(e =>
            {
                string link = e.Element("Link")?.Value.Trim() ?? "";
                string estado = e.Element("Status")?.Value.Trim() ?? "";
                return new EnlaceDescarga
                {
                    Url = link,
                    NombreFichero = NombreDesdeUrl(link),
                    Descargas = e.Element("Downloads")?.Value.Trim() ?? "",
                    // Estado distinto de Ok = enlace roto en CSDb;
                    // se marca en el nombre para que se vea.
                    // (Se filtra abajo si está vacío.)
                };
            })
            .Where(e => e.Url.Length > 0)
            .ToList() ?? new List<EnlaceDescarga>();

        return ficha;
    }

    // Nombre de fichero deducido de una URL de descarga.
    public static string NombreDesdeUrl(string url)
    {
        try
        {
            string ruta = new Uri(url).AbsolutePath;
            string nombre = Uri.UnescapeDataString(
                ruta.Substring(ruta.LastIndexOf('/') + 1));
            return ColeccionLocal.LimpiarNombre(nombre, 150);
        }
        catch
        {
            return "descarga";
        }
    }

    // ---------- Búsqueda global en todo CSDb ----------

    // Ids de tipo de release en la búsqueda avanzada de CSDb,
    // para limitarla a los cuatro tipos demo (los mismos que
    // usa la versión Android TV v0.61).
    private static readonly Dictionary<string, int> IdsTipoBusqueda =
        new Dictionary<string, int>
        {
            { "C64 Demo", 1 },
            { "C64 One-File Demo", 2 },
            { "C64 Basic Demo", 22 },
            { "C64 Fake Demo", 24 },
        };

    // Resultado de una búsqueda global: demos sin duplicados
    // (cada una con su coincidencia demo/grupo) y cuántas
    // encontró CSDb por cada vía, aunque solo se muestren las
    // primeras 100 de cada una.
    public class ResultadoBusquedaGlobal
    {
        public List<Demo> Demos { get; set; } = new List<Demo>();
        public int TotalPorNombre { get; set; }
        public int TotalPorGrupo { get; set; }
    }

    // URL de la búsqueda avanzada de CSDb para una de las dos
    // vías: por nombre de release (form[release_name]) o por
    // grupo (form[group_name] con release_group_rel, que pide
    // las releases de los grupos que coinciden). Rango de
    // fechas 1982 hasta el año que viene (incluye las demos
    // sin mes concreto que el catálogo por meses no enseña) y
    // solo tipos demo: los cuatro, o uno si se pide tipo.
    // Público para la autoprueba.
    public static string UrlBusquedaGlobal(string texto, bool porGrupo,
                                           string? tipo)
    {
        var parametros = new List<string>();
        void Pon(string nombre, string valor) => parametros.Add(
            Uri.EscapeDataString(nombre) + "=" +
            Uri.EscapeDataString(valor));
        Pon("form[category]", "releases");
        Pon("showprpage", "100");
        Pon("form[release_rday1]", "1");
        Pon("form[release_rmonth1]", "1");
        Pon("form[release_ryear1]", "1982");
        Pon("form[release_rday2]", "31");
        Pon("form[release_rmonth2]", "12");
        Pon("form[release_ryear2]",
            (DateTime.Now.Year + 1).ToString());
        if (porGrupo)
        {
            Pon("form[group_name]", texto);
            Pon("form[release_group_rel]", "on");
        }
        else
        {
            Pon("form[release_name]", texto);
        }
        var ids = tipo != null &&
                  IdsTipoBusqueda.TryGetValue(tipo, out int idTipo)
            ? new[] { idTipo }
            : IdsTipoBusqueda.Values.ToArray();
        foreach (int id in ids) Pon("rrelease_type[]", id.ToString());
        return "https://csdb.dk/search/advancedresult.php?" +
               string.Join("&", parametros);
    }

    // Extrae los resultados de una página de búsqueda avanzada:
    // el total («Found: N matches») y los enlaces a releases
    // del bloque principal de resultados. Fuera del bloque
    // quedan los «Top Demos» de la barra lateral, que también
    // enlazan releases y no son resultados. Cada demo sale solo
    // con id, nombre y coincidencia: grupo, tipo y fecha los
    // rellena su ficha al seleccionarla, como en la TV.
    // Público para la autoprueba.
    public static (int Total, List<Demo> Demos) ParsearBusquedaGlobal(
        string html, string coincidencia)
    {
        var mTotal = Regex.Match(html, @"Found:\s*(\d+)\s+matches");
        int total = mTotal.Success ? int.Parse(mTotal.Groups[1].Value) : 0;

        // Bloque principal: tras «Showing 1 - 100» y hasta el
        // primer <hr> que lo cierra.
        string bloque = "";
        var mBloque = Regex.Match(html, @"Showing\s+\d+\s*-\s*\d+");
        if (mBloque.Success)
        {
            bloque = html.Substring(mBloque.Index + mBloque.Length);
            int fin = bloque.IndexOf("<hr>", StringComparison.Ordinal);
            if (fin >= 0) bloque = bloque.Substring(0, fin);
        }

        var demos = new List<Demo>();
        var vistos = new HashSet<int>();
        foreach (Match m in Regex.Matches(bloque,
                     @"href=""/release/\?id=(\d+)"">([^<]+)</a>"))
        {
            int id = int.Parse(m.Groups[1].Value);
            if (!vistos.Add(id)) continue;
            demos.Add(new Demo
            {
                IdCsdb = id,
                Nombre = WebUtility.HtmlDecode(m.Groups[2].Value).Trim(),
                Url = "https://csdb.dk/release/?id=" + id,
                CoincidenciaBusqueda = coincidencia,
            });
        }
        return (total, demos);
    }

    // Funde las dos vías sin duplicados: si una demo coincidió
    // por nombre y por grupo, su coincidencia queda «demo y
    // grupo». Orden final por nombre, como en la TV.
    // Público para la autoprueba.
    public static List<Demo> FusionarResultadosBusqueda(
        List<Demo> porNombre, List<Demo> porGrupo)
    {
        var porId = new Dictionary<int, Demo>();
        foreach (var demo in porNombre.Concat(porGrupo))
        {
            if (demo.IdCsdb == null) continue;
            if (porId.TryGetValue(demo.IdCsdb.Value, out var antes))
            {
                if (antes.CoincidenciaBusqueda != demo.CoincidenciaBusqueda)
                    antes.CoincidenciaBusqueda = "demo y grupo";
            }
            else
            {
                porId[demo.IdCsdb.Value] = demo;
            }
        }
        return porId.Values
            .OrderBy(d => d.Nombre, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Busca en todo CSDb por nombre de demo y por grupo: dos
    // peticiones, cada una por la puerta espaciada (≥3 s entre
    // ellas, como todo lo demás). tipo limita a un tipo demo
    // concreto; null busca en los cuatro. progreso avisa de
    // cada vía para la barra de estado. Ante un 429 salta
    // CsdbException y no se reintenta en bucle.
    public async Task<ResultadoBusquedaGlobal> BuscarGlobalAsync(
        string texto, string? tipo, Action<string>? progreso = null)
    {
        progreso?.Invoke("Buscando «" + texto +
                         "» en todo CSDb por nombre de demo…");
        byte[] porNombreBytes = await PedirAsync(
            UrlBusquedaGlobal(texto, porGrupo: false, tipo),
            "la búsqueda global de «" + texto + "» por nombre");
        var porNombre = ParsearBusquedaGlobal(
            System.Text.Encoding.UTF8.GetString(porNombreBytes), "demo");

        progreso?.Invoke("Buscando «" + texto +
                         "» en todo CSDb por grupo…");
        byte[] porGrupoBytes = await PedirAsync(
            UrlBusquedaGlobal(texto, porGrupo: true, tipo),
            "la búsqueda global de «" + texto + "» por grupo");
        var porGrupo = ParsearBusquedaGlobal(
            System.Text.Encoding.UTF8.GetString(porGrupoBytes), "grupo");

        var demos = FusionarResultadosBusqueda(
            porNombre.Demos, porGrupo.Demos);
        // Las que ya estén descargadas en la caché se marcan
        // (sin ficha aún no se sabe su mes/tipo, así que esto
        // solo acierta si la carpeta coincide; al seleccionar
        // una, su ficha rellena mes/tipo y se vuelve a marcar).
        foreach (var demo in demos) MarcarSiDescargada(demo);
        return new ResultadoBusquedaGlobal
        {
            Demos = demos,
            TotalPorNombre = porNombre.Total,
            TotalPorGrupo = porGrupo.Total,
        };
    }

    // ---------- Captura de pantalla ----------

    // Descarga la captura a la caché si no está, y devuelve su ruta
    // (o null si la demo no tiene captura). Una petición como mucho,
    // por la misma puerta espaciada.
    public async Task<string?> ObtenerCapturaAsync(Demo demo)
    {
        if (demo.IdCsdb == null || string.IsNullOrEmpty(demo.UrlCaptura)) return null;
        string extension = Path.GetExtension(new Uri(demo.UrlCaptura).AbsolutePath);
        if (extension.Length == 0) extension = ".png";
        string ruta = Path.Combine(Ajustes.CacheCapturas, demo.IdCsdb.Value + extension);
        if (File.Exists(ruta))
        {
            demo.RutaCaptura = ruta;
            return ruta;
        }
        byte[] bytes = await PedirAsync(demo.UrlCaptura,
            "la captura de «" + demo.Nombre + "»");
        Directory.CreateDirectory(Ajustes.CacheCapturas);
        File.WriteAllBytes(ruta, bytes);
        demo.RutaCaptura = ruta;
        return ruta;
    }

    // ---------- Descarga de la demo a la caché ----------

    // Descarga los ficheros internos de la demo a la caché local
    // (estructura compatible con la colección), descomprime los
    // comprimidos (.zip/.tar.gz/.tgz/.tar/.rar/.7z/.gz) y
    // escribe el info.txt. Si ya estaba descargada, no pide nada.
    // progreso recibe mensajes para la barra de estado.
    public async Task DescargarDemoAsync(Demo demo, Action<string> progreso)
    {
        MarcarSiDescargada(demo);
        if (demo.Descargada)
        {
            progreso("«" + demo.Nombre + "» ya estaba en la caché local.");
            return;
        }

        await CargarFichaAsync(demo);
        // Con la ficha ya se saben mes y tipo (un resultado de
        // la búsqueda global no los traía): puede que ya
        // estuviera en la caché y el primer marcado no la viera.
        MarcarSiDescargada(demo);
        if (demo.Descargada)
        {
            progreso("«" + demo.Nombre + "» ya estaba en la caché local.");
            return;
        }
        var internos = demo.Enlaces.Where(e => e.EsInterno).ToList();
        if (internos.Count == 0)
            throw new CsdbException(
                "«" + demo.Nombre + "» no tiene descargas internas en CSDb" +
                (demo.Enlaces.Count > 0
                    ? "; solo enlaces externos, ábrelos desde su ficha web."
                    : "."));

        string carpeta = demo.RutaEnRaiz(_ajustes.CacheEfectiva);
        Directory.CreateDirectory(carpeta);
        demo.CarpetaLocal = carpeta;

        var lineasInfo = new List<string>();
        int numero = 0;
        foreach (var enlace in internos)
        {
            numero++;
            string nombre = enlace.NombreFichero;
            string destino = Path.Combine(carpeta, nombre);
            if (!File.Exists(destino))
            {
                progreso("Descargando " + nombre + " (" + numero + "/" +
                         internos.Count + ") de «" + demo.Nombre + "»…");
                byte[] bytes = await PedirAsync(enlace.Url, "el fichero " + nombre);
                // Escritura atómica: primero .part, luego renombrar,
                // para no dejar ficheros a medias si se corta.
                string parcial = destino + ".part";
                File.WriteAllBytes(parcial, bytes);
                File.Move(parcial, destino, overwrite: true);
            }
            lineasInfo.Add("  " + nombre);

            // Los comprimidos se extraen en la misma carpeta
            // (.zip, .tar.gz, .tgz, .tar, .rar, .7z y .gz suelto, con
            // protección contra rutas que salgan de ella).
            if (Descompresor.EsComprimido(nombre))
            {
                try
                {
                    foreach (string extraido in
                             Descompresor.DescomprimirUno(destino, carpeta))
                        lineasInfo.Add("    extraído: " + extraido);
                    // Y lo que viniera anidado dentro de lo extraído.
                    foreach (string extraido in
                             Descompresor.DescomprimirPendientes(carpeta))
                        lineasInfo.Add("    extraído: " + extraido);
                }
                catch (Exception ex)
                {
                    lineasInfo.Add("    no se pudo descomprimir " +
                                   nombre + ": " + ex.Message);
                }
            }
        }

        ColeccionLocal.EscribirInfoTxt(demo, lineasInfo);
        demo.Ficheros = ColeccionLocal.ListarFicheros(carpeta);
        progreso("«" + demo.Nombre + "» descargada en la caché (" +
                 demo.Ficheros.Count + " ficheros).");
    }

    // Extrae un zip dentro de la carpeta de la demo. Devuelve las
    // rutas relativas extraídas. (La lógica vive en Descompresor,
    // que también abre .tar.gz/.tgz/.tar/.gz.)
    public static List<string> ExtraerZip(string rutaZip, string carpetaDestino)
        => Descompresor.ExtraerZip(rutaZip, carpetaDestino);
}
