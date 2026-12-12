
namespace CharlieShop.Models
{
    // Configuración de los respaldos automáticos
    public class BackupSchedule
    {
        public int Id { get; set; } = 1;
        public bool Habilitado { get; set; }
        public string Frecuencia { get; set; } = "DIARIA";
        public TimeSpan HoraProgramada { get; set; }
        public int DiaSemana { get; set; } = 1;
        public DateTime? UltimaEjecucion { get; set; }
        public DateTime FechaActualizacion { get; set; }
        public int? UsuarioActualizacion { get; set; }
    }

    // Información de los respaldos registrados
    public class BackupRecord
    {
        public int IdRespaldo { get; set; }
        public DateTime FechaHora { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string RutaArchivo { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
        public int? UsuarioId { get; set; }
    }

    // Historial de restauraciones
    public class RestoreHistoryRecord
    {
        public int IdHistorialRestauracion { get; set; }
        public DateTime FechaHora { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
        public string Archivo { get; set; } = string.Empty;
        public string? Usuario { get; set; }
    }

    // Modelo principal de la pantalla de respaldos
    public class BackupIndexViewModel
    {
        public BackupSchedule Configuracion { get; set; } = new();

        public List<BackupRecord> Respaldos { get; set; } = new();

        public List<RestoreHistoryRecord> Restauraciones { get; set; } = new();
    }
}
