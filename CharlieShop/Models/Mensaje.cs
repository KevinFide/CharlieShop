namespace CharlieShop.Models
{
    public class Mensaje
    {
        public int IdMensaje { get; set; }
        public int ConversacionId { get; set; }
        public string Rol { get; set; } = string.Empty;
        public string Contenido { get; set; } = string.Empty;
        public DateTime FechaCreacion { get; set; }
        public bool EstadoLectura { get; set; }
        public DateTime? FechaLectura { get; set; }
        public string EstadoProcesamiento { get; set; } = "completado";
    }
}
