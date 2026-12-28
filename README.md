# Explorador CSDb — demos C64

App de escritorio multiplataforma (Windows, macOS y Linux) para
navegar las demos de Commodore 64 de [csdb.dk](https://csdb.dk),
ver su ficha con captura y lanzarlas en VICE en el propio
ordenador. Firma: LencioAsimov.

No lee de ningún recurso local por defecto: navega el catálogo en
línea de CSDb por meses, **desde enero de 1982** (el año del C64)
hasta hoy y **descarga la demo solo cuando la
lanzas** (o con «Descargar sin lanzar»), a una caché local. Si ya
está en la caché, no vuelve a descargar. Como alternativa, puede
navegar sin red una colección local con la estructura
`2026-MM/<tipo>/<fecha - nombre - grupo [id]>/`.

![Explorador CSDb en Linux, modo en línea](docs/captura-linux.png)

## Primer arranque

1. Descarga de la release la versión de tu plataforma y ábrela.
   Es un único fichero autocontenido: no hay que instalar .NET.
   - `ExploradorCSDb-win-x64.exe` — Windows 64 bits.
     SmartScreen puede avisar por no estar firmado: «Más
     información» → «Ejecutar de todas formas».
   - `ExploradorCSDb-osx-arm64.zip` — Mac Apple Silicon.
   - `ExploradorCSDb-osx-x64.zip` — Mac Intel.
     Descomprime y arrastra `ExploradorCSDb.app` a Aplicaciones.
     Al no estar firmada con certificado de Apple, macOS la
     bloquea la primera vez: descárgate también
     `Autorizar-ExploradorCSDb.zip`, descomprímelo y haz doble
     clic en `Autorizar-ExploradorCSDb.command` (también está en
     la raíz de este repo): quita la cuarentena, firma la app en
     tu Mac y la abre. Sin copiar ni pegar comandos en Terminal.
   - `ExploradorCSDb-linux-x64` — Linux 64 bits
     (`chmod +x` si pierde el permiso de ejecución al copiarlo).
2. Se abre en modo **En línea (CSDb)** con el mes actual. Elige
   mes arriba a la izquierda (desde 1982); la primera vez pide el
   catálogo a CSDb y lo cachea.
3. Busca por nombre/grupo y filtra por tipo y grupo. Al
   seleccionar una demo se pide su ficha (con captura, créditos y
   descargas) y también se cachea.
4. **Doble clic** en una demo (o botón «Lanzar en VICE»): si no
   está en la caché, la descarga entonces, descomprime lo que
   traiga (`.zip`, `.tar.gz`, `.tgz`, `.tar` o `.gz` suelto,
   típicos en demos antiguas) y abre el ejecutable principal en VICE con
   `x64sc -autostart <fichero>`. La app no se bloquea mientras
   VICE corre.
5. VICE se autodetecta (PATH y rutas típicas de cada sistema). Si
   no lo encuentra, indícalo en el botón **VICE…**.

Modo **Carpeta local**: botón «Carpeta…» y elige tu carpeta
`CSDB` (la que contiene `2026-11/`, `2026-10/`…). Navega esa
colección sin red, con filtro de mes incluido.

## Cómo habla con CSDb (y por qué así)

Investigado contra csdb.dk el 2026-12-27, con peticiones
espaciadas y con las respuestas cacheadas:

- **Catálogo del mes**: el webservice XML de CSDb
  (`csdb.dk/webservice/?type=release&id=…`) solo da fichas por id,
  no listados. El catálogo sale de **una** petición a
  `latestreleases.php?count=1200&day=<fin de mes>&month=…&year=…`,
  filtrando en local los tipos `C64 Demo`, `C64 One-File Demo`,
  `C64 Basic Demo` y `C64 Fake Demo`. Noviembre 2026: 460
  releases de todo tipo → 58 demos (20/28/9/1). En los meses de
  la época dorada (1986–1990) puede haber más de 1200 releases
  de todo tipo en un mes: si el listado no llega a antes del
  día 1, se repite con `count` mayor (3000, 6000), siempre por
  la puerta espaciada. Junio de 1988, por ejemplo, trae 312
  demos (302 one-file y 10 multipartes). Las demos antiguas
  sin día conocido en CSDb (`1988-06-??`) se muestran con
  fecha `1988-06`.
- **Ficha**: webservice XML, solo al seleccionar la demo. Trae
  grupos, party y puesto, créditos, URL de captura y enlaces de
  descarga. La captura se baja una vez y se cachea.
- **Descarga**: los enlaces internos
  (`csdb.dk/getinternalfile.php/…`) se bajan directamente al
  lanzar. Los enlaces externos (webs de grupos) no se bajan solos:
  se abren en el navegador con doble clic.
- **Prudencia** (CSDb limita y devuelve 429 si se le martillea;
  sus reglas del webservice piden User-Agent propio con contacto,
  una petición cada vez, pausas generosas y cachear):
  - Todas las peticiones pasan por una puerta que las serializa y
    deja **al menos 3 segundos** entre una y otra.
  - Catálogo, fichas y capturas se cachean en disco con fecha;
    con caché, la app funciona sin red.
  - Ante un **429** no reintenta en bucle: avisa en la barra de
    estado y se sigue con lo cacheado o con la carpeta local.
  - User-Agent: `ExploradorCSDb/1.2 (LencioAsimov)`. CSDb pide
    además un contacto; se puede poner en el ajuste `Contacto`
    del JSON de ajustes (ver abajo) y se añade al User-Agent.
- En las pruebas desde la nube, CSDb respondió sin antibot ni 429
  a este ritmo (eso sí, despacio: la autoprueba en red tardó
  ~45 s en 3 peticiones). Si algún día bloquea, la app lo dice
  claro y el modo carpeta local sigue funcionando.

## Caché y ajustes

- Carpeta de datos: `%APPDATA%\ExploradorCSDb\` (Windows),
  `~/Library/Application Support/ExploradorCSDb/` (macOS),
  `~/.config/ExploradorCSDb/` (Linux). Ahí van `ajustes.json` y
  las cachés `cache-catalogo/`, `cache-fichas/` y
  `cache-capturas/`. Si junto al ejecutable existe un
  `ajustes.json`, se usa ese (modo portable).
- Las demos descargadas van por defecto a `cache/` dentro de la
  carpeta de datos, con la **misma estructura que la colección
  local** (`2026-11/C64 Basic Demo/2026-11-01 - Rings Of Medusa
  - AMID [265613]/` con su `info.txt`), así que la caché se puede
  navegar también en modo carpeta local y viceversa. La carpeta
  caché se puede cambiar con el botón **Caché…**.
- Los ajustes recuerdan fuente, carpeta local, caché, ruta de
  VICE y último mes.

## Qué fichero se lanza

Con doble clic se lanza el **ejecutable principal**, con este
criterio:

1. Por formato: disco (`.d64`/`.g64`/`.x64`, luego `.d81`) antes
   que cartucho (`.crt`), antes que programa (`.prg`), antes que
   cinta (`.t64`/`.tap`).
2. Dentro del mismo formato, el primer disco gana
   (`side1`/`disk1`/`disco1`/`part1` o sufijo `-a`/`_a`); los
   `side2`…`side9` bajan.
3. A igualdad, ruta más corta y orden alfabético.

En la ficha, doble clic en cualquier fichero lanzable lo abre en
VICE directamente (p. ej. el disco 2 o la versión `.prg`).
Los
comprimidos (`.zip`, `.tar.gz`, `.tgz`, `.tar`, `.gz` suelto como
`nombre.d64.gz`) se descomprimen en la carpeta de la demo al
descargarla, al seleccionarla si ya estaba en disco (caché o
carpeta local) y al lanzar; doble clic en un comprimido lo abre
y lanza su contenido. Ninguna ruta extraída puede salir de la
carpeta de la demo.

El lanzamiento está detrás de una interfaz (`ILanzador` en
`src/Vice.cs`): hoy solo VICE local; lanzar en la MiSTer por red
será otra implementación sin tocar la ventana.

## Autoprueba y opciones de arranque

```
ExploradorCSDb --autoprueba [carpetaCSDB]   # sin ventana ni red
ExploradorCSDb --autoprueba-red 2026-11     # contra CSDb de verdad
ExploradorCSDb --mes 2026-11 --demo 265613  # abre en ese mes/demo
ExploradorCSDb --carpeta <rutaCSDB>         # abre en modo local
```

La autoprueba comprueba parseo de catálogo y ficha, criterio de
fichero principal, comando de VICE, descompresión de zip,
`.gz` y `.tar.gz` (con bloqueo zip/tar-slip) y escaneo local,
imprimiendo conteos por mes/tipo.
Sale con código 0 si todo va bien, 1 si algo falla. En Windows
(WinExe) no se ve la salida por consola, solo el código.

## Compilar

.NET 8 + Avalonia 11.3, interfaz en código C# sin XAML, fuente
comentado en español en `src/`. Publicación autocontenida de un
solo fichero por plataforma:

```
cd src
dotnet publish -c Release -r win-x64   --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ../binarios/win-x64
dotnet publish -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ../binarios/linux-x64
dotnet publish -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ../binarios/osx-arm64
dotnet publish -c Release -r osx-x64   --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ../binarios/osx-x64
```

(`IncludeAllContentForSelfExtract` es lo que mete las librerías
nativas de Avalonia dentro del único fichero también en macOS.)

## Limitaciones conocidas

- La búsqueda es dentro del mes cargado (en línea) o de la
  colección local; no hay buscador global de CSDb (el webservice
  no lo ofrece y raspar su buscador sería justo lo que sus reglas
  prohíben).
- El catálogo pide 1200 releases hasta fin de mes y sube a
  3000/6000 si el mes no cabe (época dorada). Un mes hipotético
  con más de 6000 releases de todo tipo quedaría cortado por el
  principio; el mes más cargado conocido está muy por debajo.
- Muchas demos de los 80 solo tienen año (o año y mes) en CSDb:
  las de solo año no aparecen en ningún mes concreto.
- Los enlaces de descarga externos no se bajan automáticamente.
- Comprimidos `.bz2`/`.xz`/`.rar`/`.7z` no se descomprimen
  (no vienen en la librería estándar de .NET); si una demo solo
  trae eso, hay que abrirlo a mano en su carpeta.
- VICE instalado como flatpak en Linux no se autodetecta (indica
  la ruta a mano si es tu caso).
- Binarios sin firmar: avisos de SmartScreen/Gatekeeper la
  primera vez, como se explica arriba.
- MiSTer: preparado en el diseño, no implementado todavía.

## Carpetas de este repositorio

- `src/` — código fuente comentado en español (incluye
  `src/icono/` con el icono en PNG, ICO e ICNS).
- `docs/captura-linux.png` — la app en Linux, modo en línea.
- `generar-icono.py` — regenera el icono desde el logo oficial
  de CSDb (`logo-csdb.gif`, de csdb.dk).
- `Autorizar-ExploradorCSDb.command` — autorizador de doble clic
  para macOS (ver «Primer arranque»).
- Los binarios de las cuatro plataformas están como assets de la
  release, no en el historial git.

## Créditos

**LencioAsimov**, con la ayuda de **Muse** (asistente personal de
Meta), que escribió el código comentado y preparó las releases.
