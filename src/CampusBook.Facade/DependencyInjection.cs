using CampusBook.DataAccess;
using CampusBook.DataAccess.Implementation;
using CampusBook.DataAccess.Interface;
using CampusBook.Entities;
using CampusBook.Facade.Implementation;
using CampusBook.Facade.Interface;
using CampusBook.Facade.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CampusBook.Facade;

public static class DependencyInjection
{
    public static IServiceCollection AddCampusBookFacade(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // 1. Database Context
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=.\\SQLEXPRESS;Database=CampusBookDb;Trusted_Connection=True;TrustServerCertificate=True;";

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString));

        // 2. Base Repositories
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IStudentProfileRepository, StudentProfileRepository>();
        services.AddScoped<IBookRepository, BookRepository>();
        services.AddScoped<IBookRequestRepository, BookRequestRepository>();
        services.AddScoped<ILookupRepository, LookupRepository>();
        services.AddScoped<IWishlistRepository, WishlistRepository>();
        services.AddScoped<IWantedBookRepository, WantedBookRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<IPermissionRepository, PermissionRepository>();
        services.AddScoped<IAdminRepository, AdminRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();

        // 3. Application Infrastructure Services
        services.AddMemoryCache();
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<IFileStorageService, FileStorageService>();
        services.AddSingleton<IEmailSender, DevelopmentEmailSender>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<ISslCommerzService, SslCommerzService>();
        services.Configure<GeminiOptions>(configuration.GetSection("Gemini"));
        services.AddHttpClient<IGeminiClient, GeminiClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<GeminiOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(opts.TimeoutSeconds, 5, 60));
        });

        // 4. Business Facades
        services.AddScoped<IUserFacade, UserFacade>();
        services.AddScoped<IStudentProfileFacade, StudentProfileFacade>();
        services.AddScoped<IBookFacade, BookFacade>();
        services.AddScoped<IBookRequestFacade, BookRequestFacade>();
        services.AddScoped<IDashboardFacade, DashboardFacade>();
        services.AddScoped<IWishlistFacade, WishlistFacade>();
        services.AddScoped<IWantedBookFacade, WantedBookFacade>();
        services.AddScoped<INotificationFacade, NotificationFacade>();
        services.AddScoped<IConversationFacade, ConversationFacade>();
        services.AddScoped<IExchangeHistoryFacade, ExchangeHistoryFacade>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IAdminFacade, AdminFacade>();
        services.AddScoped<IPaymentFacade, PaymentFacade>();
        services.AddScoped<IAiAssistantFacade, AiAssistantFacade>();

        return services;
    }
}

