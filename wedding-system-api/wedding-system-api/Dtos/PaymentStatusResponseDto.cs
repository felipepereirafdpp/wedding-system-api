namespace wedding_system_api.Dtos
{
    public class PaymentStatusResponseDto
    {
        public Guid PaymentId { get; set; }
        public Guid PresentId { get; set; }
        public decimal Amount { get; set; }

        // Status do nosso sistema: Pending, Approved, Rejected, Cancelled ou Refunded
        public string Status { get; set; } = string.Empty;

        // Status original do Mercado Pago (vazio até o webhook atualizar)
        public string? MercadoPagoStatus { get; set; }

        public DateTime UpdatedAt { get; set; }
    }
}