namespace wedding_system_api.Settings
{
    public class MercadoPagoSettings
    {
        // Nome da seção na configuração. Corresponde ao prefixo "MercadoPago:"
        // usado no comando dotnet user-secrets set.
        public const string SectionName = "MercadoPago";

        // Token privado do Mercado Pago. Vem do User Secrets (desenvolvimento)
        // ou de variável de ambiente (produção). Nunca fica no código.
        public string AccessToken { get; set; } = string.Empty;

        // NOVO: chave secreta usada para validar a assinatura (x-signature) dos webhooks.
        // Também vem do User Secrets ou de variável de ambiente.
        public string WebhookSecret { get; set; } = string.Empty;
    }
}