using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using WorkshopOS.Application.Abstractions;
using WorkshopOS.Infrastructure.Persistence;
using WorkshopOS.Infrastructure.Security;
using WorkshopOS.Infrastructure.Services;

namespace WorkshopOS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddWorkshopInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<JwtOptions>(config.GetSection(JwtOptions.SectionName));
        services.AddDbContext<WorkshopDbContext>(opt =>
            opt.UseNpgsql(config.GetConnectionString("Default")));

        services.AddScoped<TokenService>();
        services.AddSingleton<SecretProtector>();
        services.AddScoped<IIntegrationCredentialService, IntegrationCredentialService>();
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<IDeviceIdentificationService, DeviceIdentificationService>();
        services.AddScoped<IUserPreferenceService, UserPreferenceService>();
        services.AddScoped<IClock, SystemClock>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<ISetupService, SetupService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IDeviceService, DeviceService>();
        services.AddScoped<IRepairService, RepairService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IPricingSettingsService, PricingSettingsService>();
        services.AddScoped<IServiceCatalogueService, ServiceCatalogueService>();
        services.AddScoped<IQuoteService, QuoteService>();
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<IPromoCodeService, PromoCodeService>();
        services.AddScoped<IPosService, PosService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IPurchasingService, PurchasingService>();
        services.AddScoped<IStocktakeService, StocktakeService>();
        services.AddScoped<IDonorService, DonorService>();
        services.AddScoped<ILoanService, LoanService>();
        services.AddScoped<IWarrantyClaimService, WarrantyClaimService>();
        services.AddScoped<IRefundService, RefundService>();
        services.AddScoped<IRepairMediaService, RepairMediaService>();
        services.AddScoped<IPrinterProfileService, PrinterProfileService>();
        services.AddScoped<IIntegrationHealthService, IntegrationHealthService>();
        services.AddScoped<IPartFitmentService, PartFitmentService>();
        services.AddScoped<ISyncService, SyncService>();
        services.AddScoped<IWorkshopLocationService, WorkshopLocationService>();
        services.AddScoped<IInventoryBinService, InventoryBinService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IOfferedRepairsService, OfferedRepairsService>();
        services.AddScoped<IShopFloorService, ShopFloorService>();
        services.AddScoped<IKnowledgeService, KnowledgeService>();
        services.AddScoped<IPcBuildService, PcBuildService>();
        services.AddScoped<IUsedTechService, UsedTechService>();
        services.AddScoped<IRefurbDashboardService, RefurbDashboardService>();
        services.AddScoped<IRefurbBuyCalculatorService, RefurbBuyCalculatorService>();
        services.AddScoped<IAcquisitionService, AcquisitionService>();
        services.AddScoped<IQaService, QaService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IAiService, AiService>();
        services.AddScoped<IBackupService, BackupService>();
        services.AddScoped<ILabelPrintService, LabelPrintService>();
        services.AddScoped<IWebsitePublicService, WebsitePublicService>();
        services.AddScoped<ICustomerPortalService, CustomerPortalService>();
        services.AddScoped<ISellTechService, SellTechService>();
        services.AddScoped<IMessagingService, MessagingService>();
        services.AddScoped<IWarrantyService, WarrantyService>();
        services.AddScoped<INotificationTemplateService, NotificationTemplateService>();
        services.AddScoped<IWebsiteIntegrationService, WebsiteIntegrationService>();
        services.AddScoped<ICustomPcRequestService, CustomPcRequestService>();
        services.AddScoped<IRefurbDiagnosticService, RefurbDiagnosticService>();
        services.AddScoped<INotificationOutboxProcessor, NotificationOutboxProcessor>();
        services.AddHttpClient("ollama");
        services.AddHttpClient("woocommerce");
        services.AddHttpClient("imei.info");

        var jwt = config.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudiences = new[] { jwt.Audience, jwt.CustomerAudience },
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                            context.Token = accessToken;
                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorization(options =>
        {
            foreach (var key in Domain.Security.PermissionKeys.AllKeys)
            {
                options.AddPolicy($"perm:{key}", policy =>
                    policy.RequireAssertion(ctx =>
                        ctx.User.HasClaim("is_owner", "true") ||
                        ctx.User.HasClaim("permission", key)));
            }
            options.AddPolicy("portal:customer", policy =>
                policy.RequireAssertion(ctx =>
                    ctx.User.HasClaim("portal", "customer") &&
                    (ctx.User.HasClaim(c => c.Type == "customer_id") ||
                     ctx.User.HasClaim(c => c.Type == ClaimTypes.NameIdentifier || c.Type == "sub"))));
        });

        return services;
    }
}
