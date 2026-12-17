namespace wedding_system_api.Models
{
    public class presentsModel
    {
        public Guid Id { get; set; }
        public string NamePresent { get; set; } = string.Empty;
        public decimal PricePresent { get; set; } = 0;
        public string? DescriptionPresent { get; set; } = string.Empty;
        public string? UrlFoto { get; set; }
        public bool Available { get; set; } = true;
    }
}