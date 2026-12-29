// CifradoContrasena.cs
// Cifrado de la contraseña SSH de la MiSTer dentro del JSON de
// ajustes, con una clave local separada.
//
// Cómo funciona:
//   - La clave es aleatoria de 256 bits y vive en un fichero
//     aparte («clave-local.key») junto al ajustes.json, nunca
//     dentro del JSON. En Linux/macOS se deja con permisos 600
//     (solo su dueño); en Windows queda dentro de %APPDATA%,
//     cuya ACL ya es solo del usuario actual.
//   - La contraseña se cifra con AES-GCM: nonce aleatorio de
//     12 bytes en cada cifrado y etiqueta de autenticación de
//     16 bytes que se verifica al descifrar. En el JSON va como
//     «v1:<base64 de nonce+etiqueta+cifrado>».
//
// Nivel real de protección, sin exagerar: si alguien se copia
// solo el ajustes.json (una copia de seguridad, un pantallazo,
// un adjunto), no obtiene la contraseña. Si se lleva la carpeta
// completa de configuración (JSON y clave), puede descifrarla:
// esto no sustituye al llavero del sistema operativo, es la
// opción sencilla y multiplataforma que se eligió.
//
// Si la clave falta o está dañada, o el texto cifrado fue
// manipulado, el descifrado falla de forma controlada y la app
// pide reintroducir la contraseña; nunca se inventa una clave
// nueva encima de un cifrado existente, porque eso lo haría
// indescifrable para siempre.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ExploradorCSDb;

public static class CifradoContrasena
{
    // Nombre del fichero de clave, junto al ajustes.json.
    public const string NombreFicheroClave = "clave-local.key";

    private const string PrefijoVersion = "v1:";
    private const int BytesClave = 32;   // AES-256
    private const int BytesNonce = 12;   // recomendado para GCM
    private const int BytesEtiqueta = 16;

    // Ruta de la clave para un ajustes.json dado: mismo
    // directorio, fichero distinto.
    public static string RutaClavePara(string rutaAjustes) =>
        Path.Combine(Path.GetDirectoryName(
            Path.GetFullPath(rutaAjustes))!, NombreFicheroClave);

    // Cifra la contraseña. Crea la clave local si aún no existe
    // (solo se crea cuando hay algo que cifrar).
    public static string Cifrar(string contrasena, string rutaClave)
    {
        byte[] clave = LeerOCrearClave(rutaClave);
        try
        {
            byte[] nonce = RandomNumberGenerator.GetBytes(BytesNonce);
            byte[] claro = Encoding.UTF8.GetBytes(contrasena);
            byte[] cifrado = new byte[claro.Length];
            byte[] etiqueta = new byte[BytesEtiqueta];
            using (var aes = new AesGcm(clave, BytesEtiqueta))
                aes.Encrypt(nonce, claro, cifrado, etiqueta);

            // nonce + etiqueta + cifrado, en base64 con versión.
            byte[] paquete = new byte[BytesNonce + BytesEtiqueta +
                                      cifrado.Length];
            Buffer.BlockCopy(nonce, 0, paquete, 0, BytesNonce);
            Buffer.BlockCopy(etiqueta, 0, paquete, BytesNonce,
                             BytesEtiqueta);
            Buffer.BlockCopy(cifrado, 0, paquete,
                             BytesNonce + BytesEtiqueta, cifrado.Length);
            CryptographicOperations.ZeroMemory(claro);
            return PrefijoVersion + Convert.ToBase64String(paquete);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clave);
        }
    }

    // Descifra. Lanza InvalidOperationException con mensaje en
    // español si falta la clave, está dañada o el cifrado no
    // verifica (manipulado o de otra clave): quien llama lo
    // convierte en «vuelve a introducir la contraseña».
    public static string Descifrar(string textoCifrado, string rutaClave)
    {
        if (!textoCifrado.StartsWith(PrefijoVersion,
                                     StringComparison.Ordinal))
            throw new InvalidOperationException(
                "El formato de la contraseña guardada no se reconoce.");
        byte[] paquete;
        try
        {
            paquete = Convert.FromBase64String(
                textoCifrado.Substring(PrefijoVersion.Length));
        }
        catch (FormatException)
        {
            throw new InvalidOperationException(
                "La contraseña guardada está dañada.");
        }
        if (paquete.Length < BytesNonce + BytesEtiqueta)
            throw new InvalidOperationException(
                "La contraseña guardada está dañada.");

        byte[] clave = LeerClave(rutaClave); // lanza si falta/dañada
        try
        {
            byte[] nonce = paquete[..BytesNonce];
            byte[] etiqueta = paquete[BytesNonce..
                                      (BytesNonce + BytesEtiqueta)];
            byte[] cifrado = paquete[(BytesNonce + BytesEtiqueta)..];
            byte[] claro = new byte[cifrado.Length];
            using (var aes = new AesGcm(clave, BytesEtiqueta))
                aes.Decrypt(nonce, cifrado, etiqueta, claro);
            string contrasena = Encoding.UTF8.GetString(claro);
            CryptographicOperations.ZeroMemory(claro);
            return contrasena;
        }
        catch (CryptographicException)
        {
            // Etiqueta GCM no verifica: clave equivocada o
            // cifrado manipulado. No se distingue a propósito.
            throw new InvalidOperationException(
                "No pude descifrar la contraseña guardada " +
                "(clave local distinta o datos dañados).");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clave);
        }
    }

    // Lee la clave existente; error claro si falta o no mide
    // lo que debe. Nunca crea una aquí: descifrar con una clave
    // recién inventada jamás funcionaría.
    private static byte[] LeerClave(string rutaClave)
    {
        if (!File.Exists(rutaClave))
            throw new InvalidOperationException(
                "Falta el fichero de clave local (" +
                NombreFicheroClave + ") junto a los ajustes.");
        byte[] clave = File.ReadAllBytes(rutaClave);
        if (clave.Length != BytesClave)
            throw new InvalidOperationException(
                "El fichero de clave local (" + NombreFicheroClave +
                ") está dañado.");
        return clave;
    }

    // Lee la clave o la crea (aleatoria, 256 bits) con permisos
    // restrictivos. Solo al cifrar por primera vez.
    private static byte[] LeerOCrearClave(string rutaClave)
    {
        if (File.Exists(rutaClave)) return LeerClave(rutaClave);
        Directory.CreateDirectory(Path.GetDirectoryName(rutaClave)!);
        byte[] clave = RandomNumberGenerator.GetBytes(BytesClave);
        // CreateNew: si dos procesos compiten, gana el primero y
        // el otro relee la suya en vez de pisarla.
        try
        {
            using var flujo = new FileStream(rutaClave, FileMode.CreateNew,
                                             FileAccess.Write);
            flujo.Write(clave, 0, clave.Length);
        }
        catch (IOException) when (File.Exists(rutaClave))
        {
            CryptographicOperations.ZeroMemory(clave);
            return LeerClave(rutaClave);
        }
        RestringirPermisos(rutaClave);
        return clave;
    }

    // Deja un fichero legible solo por su dueño donde el sistema
    // lo permite sin dependencias: 600 en Linux/macOS. En
    // Windows la carpeta %APPDATA% ya lleva ACL solo del usuario
    // actual, que es donde viven ajustes y clave por defecto.
    public static void RestringirPermisos(string ruta)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(ruta,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch
        {
            // Sistema de ficheros sin permisos Unix (p. ej. un
            // pendrive FAT en modo portable): se sigue igual.
        }
    }
}
