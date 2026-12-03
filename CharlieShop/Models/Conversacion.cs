namespace CharlieShop.Models
{
    public class Conversacion
    {
        public int IdConversacion { get; set; }
        public int UsuarioId { get; set; }
        public string Titulo { get; set; } = "Nueva conversación";
        public DateTime FechaCreacion { get; set; }
        public DateTime FechaActualizacion { get; set; }
        public bool Activa { get; set; }
    }
}
