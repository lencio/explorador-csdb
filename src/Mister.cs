// Mister.cs
// Lanzamiento de demos en una MiSTer por red, además de en VICE.
//
// Método (documentado por el proyecto MiSTer):
//   1. La MiSTer trae SSH/SFTP de serie (usuario root). Se sube
//      el fichero de la demo por SFTP a su carpeta de juegos del
//      core C64: /media/fat/games/C64/ExploradorCSDb/<demo>/,
//      junto con los demás ficheros lanzables de la demo (así un
//      disco 2 queda a mano en el OSD para cambiar de disco).
//   2. Se sube un fichero .mgl (MiSTer Game List) que dice qué
//      core cargar y qué fichero entregarle. Para el C64 la
//      tabla oficial MGL da: rbf _Computer/C64, type="f",
//      index="1" (la ranura «Load Disk/Cart/Program» del OSD;
//      Main distingue .prg/.crt/.d64/.tap… por la extensión).
//   3. Por SSH se escribe «load_core
//      /media/fat/_Utility/ExploradorCSDb.mgl» en
//      /dev/MiSTer_cmd, la interfaz de comandos de Main. El
//      lanzador vive en _Utility (la carpeta de utilidades de
//      la MiSTer, con guion bajo; no en la raíz de la SD) para
//      que no salga en el menú principal de cores; si quedan
//      los antiguos /media/fat/ExploradorCSDb.mgl (≤1.3.2) o
//      /media/fat/Utility/ExploradorCSDb.mgl (1.3.3), al lanzar
//      se borran solo esos dos ficheros exactos.
//
// Qué arranca solo y qué no: el .prg se inyecta y se ejecuta y
// el .crt arranca como cartucho. Los discos (.d64/.g64/.d81)
// quedan montados en la unidad 8 y las cintas (.tap/.t64)
// cargadas, pero el C64 no los autoarranca: hay que teclear
// LOAD"*",8,1 y RUN (o Shift+Esc con JiffyDOS) en la MiSTer.
// El .x64 no lo acepta el core C64: para ese formato, VICE.
//
// Credenciales: las introduce el usuario en el diálogo
// «MiSTer…» y solo viven en local, cifradas en su ajustes.json
// con una clave separada (ver CifradoContrasena.cs). Aquí no
// hay ninguna credencial real ni se escribe ninguna en
// mensajes.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace ExploradorCSDb;

// Lanza la demo en la MiSTer configurada en los ajustes.
public class MisterLanzador : ILanzador
{
    private readonly Ajustes _ajustes;

    public MisterLanzador(Ajustes ajustes) => _ajustes = ajustes;

    public string Nombre => "MiSTer";

    // Formatos que acepta la ranura de carga del core C64.
    // (.x64 es de VICE; el core no lo lista.)
    public static readonly HashSet<string> ExtensionesMister =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".prg", ".crt", ".d64", ".g64", ".d81", ".t64", ".tap",
        };

    public static bool EsFormatoMister(string nombreFichero) =>
        ExtensionesMister.Contains(Path.GetExtension(nombreFichero));

    // ¿Es una imagen de disco? Se monta en la unidad #8
    // (S0 del CONF_STR), no se carga como cartucho.
    public static bool EsDisco(string nombreFichero)
    {
        string ext = Path.GetExtension(nombreFichero).ToLowerInvariant();
        return ext == ".d64" || ext == ".g64" ||
               ext == ".d81" || ext == ".t64";
    }

    // Ficheros del paquete que se suben a la MiSTer: el elegido
    // y los demás lanzables; si el elegido es un disco, TODOS
    // los discos hermanos del paquete (multidisco: cuando la
    // demo pida el siguiente, se elige desde el OSD, Mount #8,
    // en la carpeta de la demo). Solo se monta el elegido.
    // Sin repetir destino remoto; respeta subcarpetas.
    public static List<FicheroDemo> FicherosASubir(
        Demo demo, FicheroDemo elegido)
    {
        var aSubir = new List<FicheroDemo> { elegido };
        foreach (var otro in demo.Ficheros)
        {
            bool hermano = EsDisco(elegido.RutaRelativa)
                ? EsDisco(otro.RutaRelativa)
                : otro.EsLanzable && EsFormatoMister(otro.RutaRelativa);
            if (hermano &&
                aSubir.All(f => RutaAbsolutaRemota(demo, f) !=
                                RutaAbsolutaRemota(demo, otro)))
                aSubir.Add(otro);
        }
        return aSubir;
    }

    // ¿El formato arranca solo al cargarlo en el core?
    public static bool ArrancaSolo(string nombreFichero)
    {
        string ext = Path.GetExtension(nombreFichero).ToLowerInvariant();
        return ext == ".prg" || ext == ".crt";
    }

    // ---------- Validación de los ajustes ----------

    // Comprueba los datos de conexión antes de tocar la red.
    // Devuelve el error en español, o null si están bien.
    public static string? Validar(Ajustes ajustes)
    {
        string host = ajustes.MisterHost.Trim();
        if (host.Length == 0)
            return "Falta la IP o el nombre de la MiSTer. " +
                   "Ponlo en el botón «MiSTer…» de arriba.";
        // IP o nombre de host sencillo; nada de URL ni espacios.
        if (!Regex.IsMatch(host, @"^[A-Za-z0-9][A-Za-z0-9._-]*$"))
            return "«" + host + "» no parece una IP ni un nombre de " +
                   "host válido para la MiSTer (sin http:// ni espacios).";
        if (ajustes.MisterPuerto < 1 || ajustes.MisterPuerto > 65535)
            return "El puerto SSH de la MiSTer debe estar entre 1 y 65535 " +
                   "(el normal es 22).";
        if (ajustes.MisterUsuario.Trim().Length == 0 ||
            ajustes.MisterUsuario.Any(char.IsWhiteSpace))
            return "Falta el usuario SSH de la MiSTer (el de fábrica es root).";
        if (ajustes.MisterContrasena.Length == 0)
            // Si había una guardada pero no se pudo descifrar, se
            // dice el motivo en vez del genérico «falta».
            return ajustes.MisterContrasenaError ??
                   "Falta la contraseña SSH de la MiSTer. Ponla en el " +
                   "botón «MiSTer…» (si no la cambiaste, la de fábrica " +
                   "es la que documenta MiSTer).";
        string core = ajustes.MisterCoreC64.Trim();
        if (core.Length == 0 || core.StartsWith("/") ||
            core.Contains("..") || core.EndsWith("/") ||
            !Regex.IsMatch(core, @"^[A-Za-z0-9_][A-Za-z0-9_./ -]*$"))
            return "La ruta del core C64 («" + core + "») no es válida: " +
                   "debe ser relativa a la SD, sin extensión, p. ej. " +
                   "_Computer/C64.";
        return null;
    }

    // ---------- Rutas y MGL (sin red, para la autoprueba) ----------

    // Deja un nombre seguro para la SD de la MiSTer: fuera
    // separadores y caracteres que rompen rutas o el MGL.
    public static string SanearSegmento(string segmento)
    {
        var sb = new StringBuilder();
        foreach (char c in segmento)
        {
            if (char.IsControl(c) || "\\/:*?\"<>|".Contains(c))
                sb.Append('_');
            else
                sb.Append(c);
        }
        string limpio = sb.ToString().Trim().Trim('.').Trim();
        return limpio.Length == 0 ? "_" : limpio;
    }

    // Sanea una ruta relativa completa, segmento a segmento, para
    // que ningún «..» pueda salir de la carpeta de la demo.
    public static string SanearRutaRelativa(string ruta)
    {
        string[] segmentos = ruta.Split('/', '\\')
            .Where(s => s.Length > 0 && s != "." && s != "..")
            .Select(SanearSegmento)
            .ToArray();
        return segmentos.Length == 0
            ? "_"
            : string.Join("/", segmentos);
    }

    // Carpeta de la demo dentro de games/C64/ExploradorCSDb/.
    public static string CarpetaRemotaDemo(Demo demo)
    {
        string nombre = SanearSegmento(demo.Nombre);
        if (nombre.Length > 60) nombre = nombre.Substring(0, 60).Trim();
        return (demo.IdCsdb.HasValue ? demo.IdCsdb.Value + "-" : "") + nombre;
    }

    // Ruta del fichero relativa a la carpeta de juegos del core
    // (games/C64), que es lo que pide el atributo path del MGL.
    public static string RutaEnMgl(Demo demo, FicheroDemo fichero) =>
        "ExploradorCSDb/" + CarpetaRemotaDemo(demo) + "/" +
        SanearRutaRelativa(fichero.RutaRelativa);

    // Ruta absoluta en la MiSTer donde se sube el fichero.
    public static string RutaAbsolutaRemota(Demo demo, FicheroDemo fichero) =>
        "/media/fat/games/C64/" + RutaEnMgl(demo, fichero);

    // Contenido del .mgl: core C64 + fichero en la ranura que
    // le toca según su extensión. El CONF_STR del core C64 dice:
    //   S0,D64G64T64D81,Mount #8 / S1,...,Mount #9 /
    //   F1,PRGCRTREUTAP
    // Es decir, los discos se MONTAN (type s) en la unidad #8
    // (index 0) y los PRG/CRT/TAP se CARGAN (type f) por la
    // ranura 1. Hasta la v1.3.1 todo iba como f/1 y un .d64
    // entraba como si fuera un cartucho y no cargaba; probado
    // en una MiSTer real el 2026-12-29: con s/0 el disco se
    // monta en #8 y carga con LOAD"*",8,1.
    // Delay 2 s para que el core asiente antes de recibirlo.
    public static string GenerarMgl(string coreC64, string rutaEnMgl)
    {
        bool esDisco = EsDisco(rutaEnMgl);
        string tipo = esDisco ? "s" : "f";
        string indice = esDisco ? "0" : "1";
        return "<mistergamedescription>\n" +
               "\t<rbf>" + EscaparXml(coreC64.Trim()) + "</rbf>\n" +
               "\t<file delay=\"2\" type=\"" + tipo +
               "\" index=\"" + indice + "\" path=\"" +
               EscaparXml(rutaEnMgl) + "\"/>\n" +
               "</mistergamedescription>\n";
    }

    private static string EscaparXml(string texto) => texto
        .Replace("&", "&amp;").Replace("<", "&lt;")
        .Replace(">", "&gt;").Replace("\"", "&quot;");

    // Lanzador MGL dentro de _Utility (la carpeta de
    // utilidades de la MiSTer, con guion bajo): así no aparece
    // en el menú principal de cores, solo dentro de _Utility.
    // La carpeta se crea si no existe (en una MiSTer normal ya
    // existe).
    public const string CarpetaMglRemota = "/media/fat/_Utility";
    public const string RutaMglRemota =
        CarpetaMglRemota + "/ExploradorCSDb.mgl";

    // Lanzadores antiguos: en la raíz de la SD (hasta la
    // v1.3.2) y en Utility sin guion bajo (v1.3.3). Al lanzar
    // se borran solo esos dos ficheros exactos, para que
    // desaparezcan del menú principal; nada más se toca (ni
    // siquiera la carpeta Utility aunque quede vacía).
    public const string RutaMglAntigua = "/media/fat/ExploradorCSDb.mgl";
    public const string RutaMglAntiguaUtility =
        "/media/fat/Utility/ExploradorCSDb.mgl";

    // Comando SSH que pide a Main cargar el MGL subido.
    public static string ComandoLoadCore() =>
        "echo 'load_core " + RutaMglRemota + "' > /dev/MiSTer_cmd";

    // Comando SSH que borra los dos lanzadores antiguos.
    // OJO, acotado a propósito (pedido expreso del usuario):
    // únicamente esos dos ficheros exactos, sin comodines ni
    // recursivo; ningún otro .mgl, ninguna carpeta (ni la
    // Utility de la v1.3.3 aunque quede vacía) y ningún otro
    // fichero de la SD se toca. rm -f: si ya no existen, no
    // borra nada y no es un error.
    public static string ComandoLimpiarMglAntiguo() =>
        "rm -f " + CitarShell(RutaMglAntigua) + " " +
        CitarShell(RutaMglAntiguaUtility);

    // Comando SSH que comprueba que el core C64 existe en la SD
    // (con o sin fecha en el nombre: C64_20261227.rbf, etc.).
    public static string ComandoComprobarCore(string coreC64) =>
        "ls " + CitarShell("/media/fat/" + coreC64.Trim()) +
        "*.rbf 2>/dev/null";

    // Comillas simples de shell, escapando las que lleve dentro.
    public static string CitarShell(string texto) =>
        "'" + texto.Replace("'", "'\\''") + "'";

    // Decisión sobre la huella de host SSH (TOFU): si no había
    // ninguna guardada se acepta y se guarda; si coincide se
    // acepta; si cambió, se rechaza la conexión.
    public enum DecisionHuella { AceptarYGuardar, Aceptar, Rechazar }

    public static DecisionHuella DecidirHuella(string guardada, string recibida)
    {
        if (guardada.Length == 0) return DecisionHuella.AceptarYGuardar;
        return string.Equals(guardada, recibida, StringComparison.Ordinal)
            ? DecisionHuella.Aceptar
            : DecisionHuella.Rechazar;
    }

    // ---------- Conexión SSH/SFTP ----------

    // Prepara la conexión con contraseña (y el método
    // keyboard-interactive con la misma contraseña, que es el
    // que piden algunos servidores SSH pequeños).
    private ConnectionInfo CrearConexion()
    {
        string usuario = _ajustes.MisterUsuario.Trim();
        string contrasena = _ajustes.MisterContrasena;
        var teclado = new KeyboardInteractiveAuthenticationMethod(usuario);
        teclado.AuthenticationPrompt += (_, e) =>
        {
            foreach (var aviso in e.Prompts) aviso.Response = contrasena;
        };
        return new ConnectionInfo(
            _ajustes.MisterHost.Trim(), _ajustes.MisterPuerto, usuario,
            new PasswordAuthenticationMethod(usuario, contrasena),
            teclado)
        {
            // Una MiSTer apagada o con otra IP no debe colgar la app.
            Timeout = TimeSpan.FromSeconds(8),
        };
    }

    // Engancha la comprobación de huella a un cliente SSH o SFTP.
    // Devuelve un objeto donde queda si la huella cambió.
    private class EstadoHuella
    {
        public bool Cambiada;
        public string? Nueva;
    }

    private EstadoHuella VigilarHuella(BaseClient cliente)
    {
        var estado = new EstadoHuella();
        cliente.HostKeyReceived += (_, e) =>
        {
            string recibida = e.FingerPrintSHA256 ?? "";
            switch (DecidirHuella(_ajustes.MisterHuellaHost, recibida))
            {
                case DecisionHuella.AceptarYGuardar:
                    e.CanTrust = true;
                    estado.Nueva = recibida;
                    break;
                case DecisionHuella.Aceptar:
                    e.CanTrust = true;
                    break;
                default:
                    e.CanTrust = false;
                    estado.Cambiada = true;
                    break;
            }
        };
        return estado;
    }

    // Si la primera conexión fijó huella, se guarda en ajustes.
    private void GuardarHuellaSiNueva(params EstadoHuella[] estados)
    {
        string? nueva = estados.Select(e => e.Nueva)
            .FirstOrDefault(n => !string.IsNullOrEmpty(n));
        if (nueva != null && _ajustes.MisterHuellaHost.Length == 0)
        {
            _ajustes.MisterHuellaHost = nueva;
            _ajustes.Guardar();
        }
    }

    private string ErrorHuella() =>
        "La clave SSH de «" + _ajustes.MisterHost.Trim() + "» ha " +
        "cambiado desde la primera conexión. No he conectado, por " +
        "si esa IP ahora es otro aparato. Si cambiaste la SD o " +
        "reinstalaste la MiSTer, borra la huella en «MiSTer…» y " +
        "vuelve a intentarlo.";

    // Traduce los fallos de red/SSH a mensajes claros. Nunca
    // incluye la contraseña.
    public static string MensajeError(Exception ex, string host)
    {
        switch (ex)
        {
            case SshAuthenticationException:
                return "La MiSTer (" + host + ") rechazó el usuario o " +
                       "la contraseña SSH. Revísalos en «MiSTer…».";
            case SshOperationTimeoutException:
            case TimeoutException:
                return "La MiSTer (" + host + ") no respondió a tiempo. " +
                       "¿Está encendida y en la misma red?";
            case SocketException:
                return "No pude conectar con la MiSTer (" + host + "). " +
                       "¿Está encendida, con esa IP y en la misma red?";
            case SftpPermissionDeniedException:
                return "La MiSTer (" + host + ") no dejó escribir en " +
                       "/media/fat/games/C64 (permiso denegado).";
            case SftpPathNotFoundException:
                return "En la MiSTer (" + host + ") no existe la carpeta " +
                       "/media/fat/games/C64. ¿Es una MiSTer con la SD " +
                       "de siempre?";
            default:
                return "Fallo hablando con la MiSTer (" + host + "): " +
                       ex.Message;
        }
    }

    // Prueba de conexión para el diálogo: conecta por SSH y
    // comprueba que el core C64 está en la SD. Devuelve null si
    // todo bien (con el nombre del core en mensajeOk) o el error.
    public async Task<(string? Error, string? MensajeOk)> ProbarConexionAsync()
    {
        string? errorValidacion = Validar(_ajustes);
        if (errorValidacion != null) return (errorValidacion, null);
        string host = _ajustes.MisterHost.Trim();
        return await Task.Run<(string? Error, string? MensajeOk)>(() =>
        {
            try
            {
                using var ssh = new SshClient(CrearConexion());
                var huella = VigilarHuella(ssh);
                ssh.Connect();
                GuardarHuellaSiNueva(huella);
                var comando = ssh.RunCommand(
                    ComandoComprobarCore(_ajustes.MisterCoreC64));
                string cores = (comando.Result ?? "").Trim();
                ssh.Disconnect();
                if (cores.Length == 0)
                    return ("Conecté con la MiSTer (" + host + "), pero no " +
                            "encuentro el core C64 («" +
                            _ajustes.MisterCoreC64.Trim() +
                            "*.rbf») en su SD. Revisa la ruta del core " +
                            "en «MiSTer…».", null);
                string primero = cores.Split('\n')[0].Trim();
                return (null, "Conexión correcta con la MiSTer (" + host +
                              "). Core encontrado: " +
                              Path.GetFileName(primero) + ".");
            }
            catch (Exception ex)
            {
                // Huella cambiada: SSH.NET lo da como fallo de
                // conexión genérico; se detecta por el estado.
                return (MensajeError(ex, host), null);
            }
        });
    }

    // ---------- Lanzar ----------

    public async Task<string?> LanzarAsync(
        Demo demo, FicheroDemo fichero, Action<string> progreso)
    {
        string? errorValidacion = Validar(_ajustes);
        if (errorValidacion != null) return errorValidacion;
        if (!EsFormatoMister(fichero.RutaRelativa))
            return "«" + fichero.RutaRelativa + "» no lo acepta el core " +
                   "C64 de la MiSTer (.prg, .crt, .d64, .g64, .d81, " +
                   ".t64, .tap). Para ese formato usa VICE.";
        if (!File.Exists(fichero.RutaCompleta))
            return "El fichero ya no está en disco: " + fichero.RutaRelativa;

        // Se sube el fichero elegido y sus hermanos (multidisco:
        // todos los discos del paquete, para elegir el siguiente
        // desde el OSD). Solo existen los que están en disco.
        var aSubir = FicherosASubir(demo, fichero)
            .Where(f => File.Exists(f.RutaCompleta)).ToList();
        int discos = aSubir.Count(f => EsDisco(f.RutaRelativa));

        string host = _ajustes.MisterHost.Trim();
        string mgl = GenerarMgl(_ajustes.MisterCoreC64,
                                RutaEnMgl(demo, fichero));
        return await Task.Run(() =>
        {
            EstadoHuella? huellaSsh = null;
            EstadoHuella? huellaSftp = null;
            try
            {
                progreso("Conectando con la MiSTer (" + host + ")…");
                using var ssh = new SshClient(CrearConexion());
                huellaSsh = VigilarHuella(ssh);
                ssh.Connect();
                if (huellaSsh.Cambiada) return ErrorHuella();

                // El core tiene que existir antes de subir nada.
                var comprobar = ssh.RunCommand(
                    ComandoComprobarCore(_ajustes.MisterCoreC64));
                if ((comprobar.Result ?? "").Trim().Length == 0)
                    return "No encuentro el core C64 («" +
                           _ajustes.MisterCoreC64.Trim() +
                           "*.rbf») en la SD de la MiSTer. Revisa la " +
                           "ruta del core en «MiSTer…».";

                // Carpetas destino en la SD: la de la demo y
                // _Utility, donde va el lanzador .mgl.
                var carpetas = aSubir
                    .Select(f => Path.GetDirectoryName(
                        RutaAbsolutaRemota(demo, f))!.Replace('\\', '/'))
                    .Distinct()
                    .Append(CarpetaMglRemota)
                    .Select(CitarShell);
                var mkdir = ssh.RunCommand(
                    "mkdir -p " + string.Join(" ", carpetas));
                if (mkdir.ExitStatus != 0)
                    return "La MiSTer no dejó crear la carpeta de la " +
                           "demo en /media/fat/games/C64: " +
                           (mkdir.Error ?? "").Trim();

                // Subida por SFTP de los ficheros y del MGL.
                using var sftp = new SftpClient(CrearConexion());
                huellaSftp = VigilarHuella(sftp);
                sftp.OperationTimeout = TimeSpan.FromSeconds(30);
                sftp.Connect();
                if (huellaSftp.Cambiada) return ErrorHuella();
                if (discos > 1)
                    progreso("Demo multidisco: subo los " + discos +
                             " discos del paquete; se monta el " +
                             "elegido en #8 y los demás quedan en " +
                             "la carpeta para el OSD.");
                foreach (var f in aSubir)
                {
                    progreso("Subiendo " + f.RutaRelativa +
                             " a la MiSTer…");
                    using var flujo = File.OpenRead(f.RutaCompleta);
                    sftp.UploadFile(flujo, RutaAbsolutaRemota(demo, f),
                                    canOverride: true);
                }
                using (var flujoMgl = new MemoryStream(
                           Encoding.UTF8.GetBytes(mgl)))
                    sftp.UploadFile(flujoMgl, RutaMglRemota,
                                    canOverride: true);
                sftp.Disconnect();

                // Limpieza del lanzador antiguo en la raíz de la
                // SD (versiones anteriores lo dejaban ahí y
                // salía en el menú principal). Solo ese fichero
                // exacto; si fallara, se lanza igual.
                ssh.RunCommand(ComandoLimpiarMglAntiguo());

                // Y a cargar: Main lee el MGL y arranca el core.
                progreso("Pidiendo a la MiSTer que cargue «" +
                         demo.Nombre + "»…");
                var cargar = ssh.RunCommand(ComandoLoadCore());
                ssh.Disconnect();
                GuardarHuellaSiNueva(huellaSsh, huellaSftp);
                if (cargar.ExitStatus != 0)
                    return "Subí la demo a la MiSTer, pero el comando " +
                           "de carga falló: " +
                           (cargar.Error ?? "").Trim();
                return null;
            }
            catch (Exception ex)
            {
                if ((huellaSsh?.Cambiada ?? false) ||
                    (huellaSftp?.Cambiada ?? false))
                    return ErrorHuella();
                return MensajeError(ex, host);
            }
        });
    }
}
