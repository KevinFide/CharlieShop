using System;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace CharlieShop.Services
{
    public class ImagenProductoService
    {
        private readonly string _carpetaImagenes;

        private const string RutaPublica = "/images/productos/";

        private const long TamanoMaximo = 5 * 1024 * 1024;

        private static readonly HashSet<string> ExtensionesPermitidas =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ".jpg",
                ".jpeg",
                ".png",
                ".webp",
                ".gif",
                ".bmp"
            };

        public ImagenProductoService(IWebHostEnvironment environment)
        {
            _carpetaImagenes = Path.Combine(
                environment.WebRootPath,
                "images",
                "productos"
            );

            Directory.CreateDirectory(_carpetaImagenes);
        }

        // =========================================
        // VALIDAR IMAGEN
        // =========================================

        public async Task<string?> ValidarImagenAsync(IFormFile archivo)
        {
            if (archivo.Length <= 0)
            {
                return "La imagen seleccionada está vacía.";
            }

            if (archivo.Length > TamanoMaximo)
            {
                return "La imagen no puede superar los 5 MB.";
            }

            string extension = Path
                .GetExtension(archivo.FileName)
                .ToLowerInvariant();

            if (!ExtensionesPermitidas.Contains(extension))
            {
                return "Formato no permitido. Utilice JPG, JPEG, PNG, WEBP, GIF o BMP.";
            }

            using var stream = archivo.OpenReadStream();

            byte[] encabezado = new byte[12];

            int totalLeido = 0;

            while (totalLeido < encabezado.Length)
            {
                int leido = await stream.ReadAsync(
                    encabezado,
                    totalLeido,
                    encabezado.Length - totalLeido
                );

                if (leido == 0)
                    break;

                totalLeido += leido;
            }

            if (!ValidarFirmaArchivo(
                encabezado,
                totalLeido,
                extension))
            {
                return "El contenido del archivo no corresponde a una imagen del formato seleccionado.";
            }

            return null;
        }

        // =========================================
        // GUARDAR IMAGEN FISICAMENTE
        // =========================================

        public async Task<string> GuardarImagenAsync(
            IFormFile archivo)
        {
            string? error = await ValidarImagenAsync(archivo);

            if (error != null)
            {
                throw new InvalidDataException(error);
            }

            Directory.CreateDirectory(_carpetaImagenes);

            string extension = Path
                .GetExtension(archivo.FileName)
                .ToLowerInvariant();

            string nombreArchivo =
                Guid.NewGuid().ToString("N") + extension;

            string rutaFisica = Path.Combine(
                _carpetaImagenes,
                nombreArchivo
            );

            bool archivoCreado = false;

            try
            {
                using var stream = new FileStream(
                    rutaFisica,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None
                );

                archivoCreado = true;

                await archivo.CopyToAsync(stream);
            }
            catch
            {
                if (archivoCreado && File.Exists(rutaFisica))
                {
                    File.Delete(rutaFisica);
                }

                throw;
            }

            return RutaPublica + nombreArchivo;
        }

        // =========================================
        // ELIMINAR IMAGEN FISICA
        // =========================================

        public bool EliminarImagen(string? imagenUrl)
        {
            string? rutaFisica = ObtenerRutaFisica(imagenUrl);

            if (rutaFisica == null)
            {
                return false;
            }

            if (!File.Exists(rutaFisica))
            {
                return false;
            }

            File.Delete(rutaFisica);

            return true;
        }

        // =========================================
        // COMPROBAR EXISTENCIA DE IMAGEN
        // =========================================

        public bool ExisteImagen(string? imagenUrl)
        {
            string? rutaFisica = ObtenerRutaFisica(imagenUrl);

            return rutaFisica != null &&
                   File.Exists(rutaFisica);
        }

        // =========================================
        // OBTENER RUTA FISICA SEGURA
        // =========================================

        private string? ObtenerRutaFisica(string? imagenUrl)
        {
            if (string.IsNullOrWhiteSpace(imagenUrl))
            {
                return null;
            }

            if (!imagenUrl.StartsWith(
                RutaPublica,
                StringComparison.Ordinal))
            {
                return null;
            }

            string nombreArchivo =
                imagenUrl.Substring(RutaPublica.Length);

            if (string.IsNullOrWhiteSpace(nombreArchivo))
            {
                return null;
            }

            string extension = Path
                .GetExtension(nombreArchivo)
                .ToLowerInvariant();

            if (!ExtensionesPermitidas.Contains(extension))
            {
                return null;
            }

            // Solo administrar archivos generados por el servicio.

            string nombreSinExtension =
                Path.GetFileNameWithoutExtension(nombreArchivo);

            if (!Guid.TryParseExact(
                nombreSinExtension,
                "N",
                out _))
            {
                return null;
            }

            if (nombreArchivo != Path.GetFileName(nombreArchivo) ||
                nombreArchivo.Contains('/') ||
                nombreArchivo.Contains('\\'))
            {
                return null;
            }

            return Path.Combine(
                _carpetaImagenes,
                nombreArchivo
            );
        }

        // =========================================
        // VALIDAR FIRMA DEL ARCHIVO
        // =========================================

        private static bool ValidarFirmaArchivo(
            byte[] datos,
            int longitud,
            string extension)
        {
            switch (extension)
            {
                case ".jpg":
                case ".jpeg":

                    return longitud >= 3 &&
                           datos[0] == 0xFF &&
                           datos[1] == 0xD8 &&
                           datos[2] == 0xFF;

                case ".png":

                    return longitud >= 8 &&
                           datos[0] == 0x89 &&
                           datos[1] == 0x50 &&
                           datos[2] == 0x4E &&
                           datos[3] == 0x47 &&
                           datos[4] == 0x0D &&
                           datos[5] == 0x0A &&
                           datos[6] == 0x1A &&
                           datos[7] == 0x0A;

                case ".gif":

                    return longitud >= 6 &&
                           datos[0] == 0x47 &&
                           datos[1] == 0x49 &&
                           datos[2] == 0x46 &&
                           datos[3] == 0x38 &&
                           (datos[4] == 0x37 ||
                            datos[4] == 0x39) &&
                           datos[5] == 0x61;

                case ".webp":

                    return longitud >= 12 &&
                           datos[0] == 0x52 &&
                           datos[1] == 0x49 &&
                           datos[2] == 0x46 &&
                           datos[3] == 0x46 &&
                           datos[8] == 0x57 &&
                           datos[9] == 0x45 &&
                           datos[10] == 0x42 &&
                           datos[11] == 0x50;

                case ".bmp":

                    return longitud >= 2 &&
                           datos[0] == 0x42 &&
                           datos[1] == 0x4D;

                default:

                    return false;
            }
        }
    }
}