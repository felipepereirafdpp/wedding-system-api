using wedding_system_api.Dtos;

namespace wedding_system_api.InterfaceServices
{
    public interface IPaymentInterface
    {
        // Cria o pagamento para um presente e devolve os dados do checkout.
        // Retorna null se o presente não existir.
        Task<CreatePaymentResponseDto?> CreateCheckoutAsync(Guid presentId);

        // Devolve o status de um pagamento. Retorna null se não existir.
        Task<PaymentStatusResponseDto?> GetStatusAsync(Guid paymentId);

        // NOVO: processa uma notificação de pagamento já VALIDADA (assinatura ok).
        // Consulta o pagamento no Mercado Pago e atualiza o nosso registro.
        Task ProcessPaymentNotificationAsync(string mercadoPagoPaymentId);
    }
}