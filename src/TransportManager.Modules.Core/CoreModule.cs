using TransportManager.Modules.Core.Application;
using TransportManager.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace TransportManager.Modules.Core;

public static class CoreModule
{
    public static IServiceCollection AddCoreModule(this IServiceCollection s)
    {
        s.AddScoped<AuthService>();
        s.AddScoped<UserAdminService>();
        s.AddScoped<RoleService>();
        s.AddScoped<AppAccountService>();
        s.AddScoped<CatalogService>();
        s.AddScoped<IDirectory, DirectoryService>();
        s.AddScoped<INotificationService, NotificationService>();
        s.AddScoped<MyNotifications>();
        s.AddScoped<AttachmentService>();
        s.AddScoped<AuditQueryService>();
        s.AddScoped<PreferenceService>();
        s.AddScoped<IActivityLog, ActivityLog>();
        s.AddScoped<IDataScope, DataScopeService>();
        s.AddScoped<CustomReportService>();
        s.AddScoped<PartnerService>();
        s.AddScoped<LocationService>();
        s.AddScoped<CompanyService>();
        return s;
    }
}

