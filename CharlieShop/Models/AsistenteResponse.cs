namespace CharlieShop.Models
{
    public class AsistenteResponse
    {
        public bool Exito { get; set; }
        public string Respuesta { get; set; } = string.Empty;
        public string? Error { get; set; }
    }
}