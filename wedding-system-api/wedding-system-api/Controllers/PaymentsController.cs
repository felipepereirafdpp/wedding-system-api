using MercadoPago.Error;
using MercadoPago.Webhook;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using wedding_system_api.Dtos;
using wedding_system_api.InterfaceServices;
using wedding_system_api.Settings;

namespace wedding_system_api.Constructs
{
    [Route("api/[controller]")]
    [ApiController]
    public class PaymentsController : ControllerBase
    {
        private readonly IPaymentInterface _paymentService;
        private readonly ILogger<PaymentsController> _logger;
        private readonly MercadoPagoSettings _settings;

        public PaymentsController(
            IPaymentInterface paymentService,
            ILogger<PaymentsController> logger,
            IOptions<MercadoPagoSettings> options)
        {
            _paymentService = paymentService;
            _logger = logger;
            _settings = options.Value;
        }

        // POST: api/payments/checkout/{presentId}
        [HttpPost("checkout/{presentId}")]
        public async Task<ActionResult<CreatePaymentResponseDto>> CreateCheckout(Guid presentId)
        {
            try
            {
                var result = await _paymentService.CreateCheckoutAsync(presentId);

                if (result == null)
                {
                    return NotFound();
                }

                return Ok(result);
            }
            catch (Exception ex)
            {
                // O detalhe do erro vai só para o log do servidor, nunca para quem chamou a API
                _logger.LogError(ex, "Falha ao criar o checkout do presente {PresentId}", presentId);

                return StatusCode(
                    StatusCodes.Status502BadGateway,
                    new { message = "Não foi possível iniciar o pagamento. Tente novamente em instantes." });
            }
        }

        // GET: api/payments/{paymentId}
        [HttpGet("{paymentId:guid}")]
        public async Task<ActionResult<PaymentStatusResponseDto>> GetStatus(Guid paymentId)
        {
            var result = await _paymentService.GetStatusAsync(paymentId);

            if (result == null)
            {
                return NotFound();
            }

            return Ok(result);
        }

        // POST: api/payments/webhook
        // 1) valida a assinatura  2) processa só notificações de pagamento
        [HttpPost("webhook")]
        public async Task<IActionResult> ReceiveWebhook()
        {
            // Sem a chave secreta configurada, não aceitamos nada
            if (string.IsNullOrWhiteSpace(_settings.WebhookSecret))
            {
                _logger.LogError("MercadoPago:WebhookSecret não está configurado. Webhook recusado.");
                return StatusCode(StatusCodes.Status500InternalServerError);
            }

            var xSignature = Request.Headers["x-signature"].ToString();
            var xRequestId = Request.Headers["x-request-id"].ToString();
            var dataId = Request.Query["data.id"].ToString();
            var type = Request.Query["type"].ToString();

            // Falta algum dado necessário para validar: recusa
            if (string.IsNullOrWhiteSpace(xSignature) ||
                string.IsNullOrWhiteSpace(xRequestId) ||
                string.IsNullOrWhiteSpace(dataId))
            {
                _logger.LogWarning("Webhook recusado: faltam x-signature, x-request-id ou data.id.");
                return Unauthorized();
            }

            try
            {
                WebhookSignatureValidator.Validate(
                    xSignature: xSignature,
                    xRequestId: xRequestId,
                    dataId: dataId,
                    secret: _settings.WebhookSecret);
            }
            catch (InvalidWebhookSignatureException)
            {
                _logger.LogWarning("Webhook recusado: assinatura inválida. data.id={DataId}", dataId);
                return Unauthorized();
            }

            // Assinatura válida. Só nos interessam notificações de pagamento.
            if (!string.Equals(type, "payment", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Webhook válido de tipo '{Type}' ignorado.", type);
                return Ok();
            }

            try
            {
                await _paymentService.ProcessPaymentNotificationAsync(dataId);
            }
            catch (Exception ex)
            {
                // Erro inesperado: respondemos 500 para o Mercado Pago tentar de novo mais tarde
                _logger.LogError(ex, "Falha ao processar a notificação do pagamento {DataId}", dataId);
                return StatusCode(StatusCodes.Status500InternalServerError);
            }

            return Ok();
        }
    }
}