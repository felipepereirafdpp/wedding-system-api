using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using wedding_system_api.Data;
using wedding_system_api.InterfaceServices;
using wedding_system_api.Services;
using wedding_system_api.Settings;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<wedding_system_apiContext>(options =>
   options.UseSqlServer(builder.Configuration.GetConnectionString("wedding_system_apiContext") ?? throw new InvalidOperationException("Connection string 'wedding_system_apiContext' not found.")));

builder.Services.AddScoped<IPresentInterface, PresentService>();

// Serviço que cria pagamentos e preferências do Mercado Pago
builder.Services.AddScoped<IPaymentInterface, PaymentService>();

// Lê a seção "MercadoPago" da configuração (User Secrets em desenvolvimento)
builder.Services.Configure<MercadoPagoSettings>(
    builder.Configuration.GetSection(MercadoPagoSettings.SectionName));

// CORS: libera o front-end a chamar a API
// CORS: libera o front-end (e o Swagger aberto por outros endereços) a chamar a API
builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(
                "http://localhost:3000",   // React/Next
                "http://localhost:5173",   // Vite
                "http://localhost:4200",   // Angular
                "https://localhost:7147",  // Swagger local (https)
                "http://localhost:5033",   // Swagger local (http)
                "https://tttzjnjz-7147.brs.devtunnels.ms", // Swagger pelo túnel
                "https://thaisejosehenrique.com.br")       // Site em produção
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// A API não sobe se o token do Mercado Pago não estiver configurado
var mercadoPagoSettings = app.Services.GetRequiredService<IOptions<MercadoPagoSettings>>().Value;
if (string.IsNullOrWhiteSpace(mercadoPagoSettings.AccessToken))
{
    throw new InvalidOperationException(
        "MercadoPago:AccessToken não está configurado. " +
        "Em desenvolvimento use: dotnet user-secrets set \"MercadoPago:AccessToken\" \"SEU_TOKEN\".");
}

// Configure the HTTP request pipeline.
// Swagger ativo também em produção (sem o if IsDevelopment)
app.MapOpenApi();

app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "v1");
});

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

// Precisa vir depois do UseRouting e antes do UseAuthorization
app.UseCors("FrontendPolicy");

app.UseAuthorization();

app.MapControllers();

app.Run();