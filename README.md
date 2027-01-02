# Explorador CSDb — demos C64

App de escritorio multiplataforma (Windows, macOS y Linux) para
navegar las demos de Commodore 64 de [csdb.dk](https://csdb.dk),
ver su ficha con captura y lanzarlas en VICE en el propio
ordenador o en una MiSTer por red. Firma: LencioAsimov.

No lee de ningún recurso local por defecto: navega el catálogo en
línea de CSDb por meses, **desde enero de 1982** (el año del C64)
hasta hoy y **descarga la demo solo cuando la
lanzas** (o con «Descargar sin lanzar»), a una caché local. Si ya
está en la caché, no vuelve a descargar. Como alternativa, puede
navegar sin red una colección local con la estructura
`2026-MM/<tipo>/<fecha - nombre - grupo [id]>/` (la que se
descarga en el HP).

## Primer arranque

1. Copia el ejecutable de tu plataforma donde quieras y ábrelo.
   Es un único fichero autocontenido: no hay que instalar .NET.
   - `binarios/win-x64/ExploradorCSDb.exe` — Windows 64 bits.
     SmartScreen puede avisar por no estar firmado: «Más
     información» → «Ejecutar de todas formas».
   - `binarios/osx-arm64/ExploradorCSDb` — Mac Apple Silicon.
   - `binarios/osx-x64/ExploradorCSDb` — Mac Intel.
     En macOS, al no estar firmado, la primera vez hay que abrirlo
     con clic derecho → «Abrir» (o quitar la cuarentena con
     `xattr -d com.apple.quarantine ExploradorCSDb`).
   - `binarios/linux-x64/ExploradorCSDb` — Linux 64 bits
     (`chmod +x ExploradorCSDb` si pierde el permiso al copiarlo).
2. Se abre en modo **En línea (CSDb)** con el mes actual. Elige
   mes arriba a la izquierda (desde 1982); la primera vez pide el
   catálogo a CSDb y lo cachea.
3. Busca por nombre/grupo dentro del mes y filtra por tipo y
   grupo, o pulsa **«Buscar en todo CSDb»** (o Enter en el
   buscador) para buscar por nombre de demo y por grupo en
   todo CSDb, no solo en ese mes: cada resultado dice si
   coincide por demo o por grupo, y su ficha y lanzamiento
   son los mismos que desde el mes. El tipo elegido limita
   también la búsqueda global. Al seleccionar una demo se
   pide su ficha (con captura, créditos y descargas) y
   también se cachea. Para volver al mes, elige un mes en el
   selector.
4. **Doble clic** en una demo (o botón «Lanzar»): si no
   está en la caché, la descarga entonces, descomprime lo que
   traiga (`.zip`, `.tar.gz`, `.tgz`, `.tar`, `.rar`, `.7z` o `.gz` suelto,
   típicos en demos antiguas) y abre el ejecutable principal en
   el destino elegido junto al botón: **VICE** en este ordenador
   (`x64sc -autostart <fichero>`) o la **MiSTer** por red.
5. VICE se autodetecta (PATH y rutas típicas de cada sistema). Si
   no lo encuentra, indícalo en el botón **VICE…**. Para la
   MiSTer, pon su IP, usuario y contraseña en el botón
   **MiSTer…** (ver abajo).

Modo **Carpeta local**: botón «Carpeta…» y elige tu carpeta
`CSDB` (la que contiene `2026-11/`, `2026-10/`…). Navega esa
colección sin red, con filtro de mes incluido.

## Lanzar en la MiSTer

Con el selector de destino en **MiSTer**, al lanzar una demo la
app hace lo siguiente por la red local, usando el SSH/SFTP que
la MiSTer trae de serie:

1. Comprueba que el core C64 existe en la SD
   (`_Computer/C64*.rbf`; la ruta se puede cambiar en el diálogo
   **MiSTer…** si tu core se llama de otra forma).
2. Sube por SFTP el fichero principal y los demás lanzables de
   la demo (disco 2, etc.) a
   `/media/fat/games/C64/ExploradorCSDb/<demo>/`.
3. Sube el lanzador a `/media/fat/_Utility/ExploradorCSDb.mgl`
   (la carpeta de utilidades de la MiSTer, con guion bajo,
   creándola si no existe; formato MGL
   oficial: core `_Computer/C64`, discos montados en la unidad
   #8 con `type="s"`, `index="0"`, y PRG/CRT/TAP cargados con
   `type="f"`, `index="1"`; se sobrescribe en cada lanzamiento)
   y pide a Main que lo cargue escribiendo `load_core` en
   `/dev/MiSTer_cmd`. El lanzador vive en **_Utility**, no en
   la raíz de la SD, para que no salga en el menú principal de
   cores; si quedan los antiguos `/media/fat/ExploradorCSDb.mgl`
   (hasta la v1.3.2) o `/media/fat/Utility/ExploradorCSDb.mgl`
   (v1.3.3), al lanzar se borran solo esos dos ficheros exactos
   y desaparecen del menú raíz.

Datos de conexión: botón **MiSTer…** de arriba — IP o nombre,
puerto SSH (22), usuario y contraseña. Si no cambiaste nada en
tu MiSTer, el usuario es `root` y la contraseña es la de
fábrica que documenta el proyecto MiSTer. Los datos se guardan
solo en local: la contraseña va **cifrada en tu
`ajustes.json`** (AES-GCM, nonce aleatorio en cada guardado)
con una clave aleatoria de 256 bits en un fichero separado,
`clave-local.key`, junto al JSON y con permisos 600 en
Linux/macOS (en Windows, dentro de `%APPDATA%`, cuya ACL ya
es solo de tu usuario). Se escribe oculta y no se muestra en
claro al reabrir el diálogo. Nivel real de protección, sin
exagerar: si alguien se copia solo el `ajustes.json`, no
obtiene la contraseña; si se lleva la carpeta completa de
configuración (JSON y clave), puede descifrarla. No sustituye
al llavero del sistema operativo. Si falta la clave o está
dañada, la app lo dice y pide reintroducir la contraseña. La
huella SSH de la MiSTer se fija en la primera conexión y, si
luego cambia, la app se niega a conectar hasta que la borres
en el mismo diálogo. El botón «Probar conexión» comprueba
credenciales y core sin lanzar nada.

Qué arranca solo: el `.prg` se inyecta y se ejecuta, y el
`.crt` arranca como cartucho. Los discos (`.d64`, `.g64`,
`.d81`) quedan montados en la unidad 8 y las cintas (`.tap`,
`.t64`) cargadas, pero el C64 no los autoarranca: teclea
`LOAD"*",8,1` y `RUN` (o Shift+Esc si usas JiffyDOS). El
`.x64` no lo acepta el core C64; para ese formato, VICE.

## Cómo habla con CSDb (y por qué así)

Investigado contra csdb.dk el 2026-12-27, con peticiones
espaciadas y respuestas cacheadas en `investigacion/`:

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
- **Búsqueda global**: dos peticiones a la búsqueda avanzada
  de CSDb (`search/advancedresult.php`), una por nombre de
  release (`form[release_name]`) y otra por grupo
  (`form[group_name]` con `release_group_rel`), limitadas a
  los cuatro tipos demo (o al tipo elegido) y a 100
  resultados por vía, sin duplicados e indicando si cada
  demo coincide por nombre, por grupo o por ambos. Si hay
  más de 100 por vía se avisa para afinar el texto. Como
  todo lo demás, pasa por la puerta espaciada. Los
  resultados llegan solo con nombre; grupo, tipo y fecha los
  rellena la ficha al seleccionar, igual que en Android TV
  v0.61, de donde viene esta búsqueda.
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
  - User-Agent: `ExploradorCSDb/1.4.0 (LencioAsimov)`. CSDb pide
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
  del HP** (`2026-11/C64 Basic Demo/2026-11-01 - Rings Of Medusa
  - AMID [265613]/` con su `info.txt`), así que la caché se puede
  navegar también en modo carpeta local y viceversa. La carpeta
  caché se puede cambiar con el botón **Caché…**.
- Los ajustes recuerdan fuente, carpeta local, caché, ruta de
  VICE, último mes y tema.
- **Tema claro / oscuro / sistema**: selector en la cabecera.
  Por defecto claro, el aspecto de siempre; «Sistema» sigue el
  tema del sistema operativo, también si este cambia con la
  app abierta. La elección se guarda en los ajustes.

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
VICE directamente (p. ej. el disco 2 o la versión `.prg`). Los
comprimidos (`.zip`, `.tar.gz`, `.tgz`, `.tar`, `.rar`, `.7z`, `.gz` suelto como
`nombre.d64.gz`) se descomprimen en la carpeta de la demo al
descargarla, al seleccionarla si ya estaba en disco (caché o
carpeta local) y al lanzar; doble clic en un comprimido lo abre
y lanza su contenido. Ninguna ruta extraída puede salir de la
carpeta de la demo.

El lanzamiento está detrás de una interfaz (`ILanzador`):
`ViceLanzador` en `src/Vice.cs` y `MisterLanzador` en
`src/Mister.cs`.

## Autoprueba y opciones de arranque

```
ExploradorCSDb --autoprueba [carpetaCSDB]   # sin ventana ni red
ExploradorCSDb --autoprueba-red 2026-11     # contra CSDb de verdad
ExploradorCSDb --autoprueba-busqueda "Booze Design"  # búsqueda global real
ExploradorCSDb --mes 2026-11 --demo 265613  # abre en ese mes/demo
ExploradorCSDb --carpeta <rutaCSDB>         # abre en modo local
```

La autoprueba comprueba parseo de catálogo y ficha, criterio de
fichero principal, comando de VICE, descompresión de zip,
`.gz`, `.tar.gz`, `.rar` y `.7z` (con bloqueo zip/tar-slip),
el cifrado de la contraseña MiSTer (ida y vuelta, JSON sin
claro, clave separada, manipulado/clave errónea controlados y
migración del claro antiguo), la lógica MiSTer (MGL,
validación, rutas, conexión fallida controlada) y escaneo
local, imprimiendo conteos por mes/tipo.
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

- La búsqueda global muestra hasta 100 resultados por vía
  (nombre y grupo); si CSDb encuentra más, hay que afinar el
  texto o limitar por tipo. En modo carpeta local la
  búsqueda es solo dentro de la colección local.
- El catálogo pide 1200 releases hasta fin de mes y sube a
  3000/6000 si el mes no cabe (época dorada). Un mes hipotético
  con más de 6000 releases de todo tipo quedaría cortado por el
  principio; el mes más cargado conocido está muy por debajo.
- Muchas demos de los 80 solo tienen año (o año y mes) en CSDb:
  las de solo año no aparecen en ningún mes concreto.
- Los enlaces de descarga externos no se bajan automáticamente.
- Comprimidos `.bz2`/`.xz`/`.lha` no se descomprimen; si una
  demo solo trae eso, hay que abrirlo a mano en su carpeta.
  `.rar` y `.7z` sí se descomprimen desde la v1.3, con la
  librería SharpCompress.
- VICE instalado como flatpak en Linux no se autodetecta (indica
  la ruta a mano si es tu caso).
- Binarios sin firmar: avisos de SmartScreen/Gatekeeper la
  primera vez, como se explica arriba.
- MiSTer: el lanzamiento está implementado por SSH/SFTP + MGL,
  pero la prueba final con hardware real depende de cada
  instalación (IP, credenciales, nombre del core).

## Carpetas de este proyecto

- `src/` — código fuente comentado en español.
- `binarios/` — ejecutables por plataforma.
- `captura-linux.png`, `captura-linux-local.png` — la app en
  Linux, modos en línea y local.
- `investigacion/` — respuestas reales de CSDb cacheadas al
  investigar la vía de acceso (listado, ficha XML, captura y una
  demo pequeña de 508 bytes).
- `datos-prueba/CSDB/` — estructura real de noviembre 2026
  (58 `info.txt` copiados del HP) con ficheros de relleno de los
  tamaños reales, para probar el modo local y la autoprueba.

## Créditos

**LencioAsimov**, con la ayuda de **Muse** (asistente personal de
Meta), que escribió el código comentado y preparó las releases.

La descompresión `.rar`/`.7z` usa
[SharpCompress](https://github.com/adamhathcock/sharpcompress)
(licencia MIT, Copyright (c) Adam Hathcock) y la conexión
SSH/SFTP con la MiSTer usa
[SSH.NET](https://github.com/sshnet/SSH.NET) (licencia MIT).
