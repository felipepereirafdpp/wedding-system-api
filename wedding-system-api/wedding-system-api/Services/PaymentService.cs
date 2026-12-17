using MercadoPago.Client;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using MercadoPago.Error;
using MercadoPago.Resource.Preference;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using wedding_system_api.Data;
using wedding_system_api.Dtos;
using wedding_system_api.InterfaceServices;
using wedding_system_api.Models;
using wedding_system_api.Settings;

namespace wedding_system_api.Services
{
    public class PaymentService : IPaymentInterface
    {
        private readonly wedding_system_apiContext _context;
        private readonly MercadoPagoSettings _settings;
        private readonly ILogger<PaymentService> _logger;

        public PaymentService(
            wedding_system_apiContext context,
            IOptions<MercadoPagoSettings> options,
            ILogger<PaymentService> logger)
        {
            _context = context;
            _settings = options.Value;
            _logger = logger;
        }

        public async Task<CreatePaymentResponseDto?> CreateCheckoutAsync(Guid presentId)
        {
            // 1. O preço vem SEMPRE do banco, nunca do cliente
            var present = await _context.presentsModel.FindAsync(presentId);

            if (present == null)
            {
                return null;
            }

            if (present.PricePresent <= 0)
            {
                throw new InvalidOperationException("O presente não tem um preço válido para cobrança.");
            }

            // 2. Registra a tentativa de pagamento como Pendente
            var payment = new PaymentModel
            {
                Id = Guid.NewGuid(),
                PresentId = present.Id,
                Amount = present.PricePresent,
                Status = PaymentStatus.Pending,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.Payments.Add(payment);
            await _context.SaveChangesAsync();

            // 3. Monta a preferência. O external_reference liga o Mercado Pago ao nosso registro
            var request = new PreferenceRequest
            {
                Items = new List<PreferenceItemRequest>
                {
                    new PreferenceItemRequest
                    {
                        Id = present.Id.ToString(),
                        Title = present.NamePresent,
                        Description = present.DescriptionPresent,
                        Quantity = 1,
                        CurrencyId = "BRL",
                        UnitPrice = payment.Amount
                    }
                },
                ExternalReference = payment.Id.ToString()
            };

            var requestOptions = new RequestOptions
            {
                AccessToken = _settings.AccessToken
            };

            // 4. Envia ao Mercado Pago
            Preference preference;

            try
            {
                var client = new PreferenceClient();
                preference = await client.CreateAsync(request, requestOptions);
            }
            catch (Exception)
            {
                // Se o Mercado Pago falhar, não deixamos um pagamento "Pendente" para sempre
                payment.Status = PaymentStatus.Cancelled;
                payment.MercadoPagoStatus = "preference_creation_failed";
                payment.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                throw;
            }

            // 5. Guarda o id da preferência e devolve o link do checkout
            payment.MercadoPagoReferenceId = preference.Id;
            payment.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return new CreatePaymentResponseDto
            {
                PaymentId = payment.Id,
                PreferenceId = preference.Id,
                CheckoutUrl = preference.InitPoint
            };
        }

        public async Task<PaymentStatusResponseDto?> GetStatusAsync(Guid paymentId)
        {
            var payment = await _context.Payments
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == paymentId);

            if (payment == null)
            {
                return null;
            }

            return new PaymentStatusResponseDto
            {
                PaymentId = payment.Id,
                PresentId = payment.PresentId,
                Amount = payment.Amount,
                Status = payment.Status.ToString(),
                MercadoPagoStatus = payment.MercadoPagoStatus,
                UpdatedAt = payment.UpdatedAt
            };
        }

        // NOVO: processa uma notificação JÁ VALIDADA pelo controller
        public async Task ProcessPaymentNotificationAsync(string mercadoPagoPaymentId)
        {
            if (!long.TryParse(mercadoPagoPaymentId, out var mpId))
            {
                _logger.LogWarning("Notificação ignorada: data.id não é numérico ({DataId}).", mercadoPagoPaymentId);
                return;
            }

            // 1. A fonte da verdade é o Mercado Pago: consultamos o pagamento com o nosso token
            var requestOptions = new RequestOptions { AccessToken = _settings.AccessToken };

            try
            {
                var mp = await new PaymentClient().GetAsync(mpId, requestOptions);

                // 2. Achamos o NOSSO registro pelo external_reference
                if (!Guid.TryParse(mp.ExternalReference, out var ourId))
                {
                    _logger.LogWarning("Pagamento {MpId} sem external_reference válido. Ignorado.", mpId);
                    return;
                }

                var payment = await _context.Payments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == ourId);

                if (payment == null)
                {
                    _logger.LogWarning("Pagamento {MpId} aponta para um registro inexistente ({OurId}). Ignorado.", mpId, ourId);
                    return;
                }

                // 3. Valor e moeda precisam bater com o que NÓS registramos
                if (mp.TransactionAmount != payment.Amount || mp.CurrencyId != "BRL")
                {
                    _logger.LogError(
                        "Divergência no pagamento {OurId}: esperado {Expected} BRL, Mercado Pago informou {Actual} {Currency}. Nada foi alterado.",
                        ourId, payment.Amount, mp.TransactionAmount, mp.CurrencyId);
                    return;
                }

                // 4. Traduz o status do Mercado Pago para o nosso
                var newStatus = MapStatus(mp.Status);

                if (newStatus == null)
                {
                    _logger.LogWarning("Status desconhecido do Mercado Pago ({Status}) no pagamento {OurId}. Nada foi alterado.", mp.Status, ourId);
                    return;
                }

                // 5. Atualização atômica que NUNCA rebaixa o status (protege contra notificações
                //    repetidas, atrasadas ou fora de ordem): só atualiza se o status atual
                //    tiver "peso" menor ou igual ao novo.
                var allowedCurrent = Enum.GetValues<PaymentStatus>()
                    .Where(s => Rank(s) <= Rank(newStatus.Value))
                    .ToList();

                var mpStatus = mp.Status;
                var mpIdText = mpId.ToString();
                var now = DateTime.UtcNow;
                var statusToSave = newStatus.Value;

                var rows = await _context.Payments
                    .Where(p => p.Id == ourId && allowedCurrent.Contains(p.Status))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.Status, statusToSave)
                        .SetProperty(p => p.MercadoPagoStatus, mpStatus)
                        .SetProperty(p => p.MercadoPagoPaymentId, mpIdText)
                        .SetProperty(p => p.UpdatedAt, now));

                _logger.LogInformation(
                    "Pagamento {OurId}: mp_status={MpStatus} novo_status={NewStatus} linhas_atualizadas={Rows}",
                    ourId, mpStatus, statusToSave, rows);
            }
            catch (MercadoPagoApiException ex) when ((int)ex.StatusCode == 404)
            {
                // Esperado na simulação do painel (id 123456 não existe de verdade)
                _logger.LogWarning("Pagamento {MpId} não encontrado no Mercado Pago. Ignorado.", mpId);
            }
        }

        // Traduz status do Mercado Pago para o status do nosso sistema
        private static PaymentStatus? MapStatus(string? mpStatus) => mpStatus switch
        {
            "approved" => PaymentStatus.Approved,
            "rejected" => PaymentStatus.Rejected,
            "cancelled" => PaymentStatus.Cancelled,
            "refunded" or "charged_back" => PaymentStatus.Refunded,
            "pending" or "in_process" or "authorized" or "in_mediation" => PaymentStatus.Pending,
            _ => null
        };

        // "Peso" de cada status: um status nunca é substituído por outro de peso menor
        private static int Rank(PaymentStatus status) => status switch
        {
            PaymentStatus.Pending => 0,
            PaymentStatus.Rejected => 1,
            PaymentStatus.Cancelled => 1,
            PaymentStatus.Approved => 2,
            PaymentStatus.Refunded => 3,
            _ => 0
        };
    }
}