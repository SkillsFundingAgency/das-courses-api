using System;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SFA.DAS.Courses.Api.Infrastructure;
using SFA.DAS.Courses.Application.Courses.Services;
using SFA.DAS.Courses.Application.CoursesImport.Services;
using SFA.DAS.Courses.Data.Repository;
using SFA.DAS.Courses.Data.Search;
using SFA.DAS.Courses.Domain.Configuration;
using SFA.DAS.Courses.Domain.Interfaces;
using SFA.DAS.Courses.Infrastructure.Api;
using SFA.DAS.Courses.Infrastructure.FileHelper;
using SFA.DAS.Courses.Infrastructure.PageParsing;
using SFA.DAS.Courses.Infrastructure.StreamHelper;

namespace SFA.DAS.Courses.Api.AppStart
{
    public static class AddServiceRegistrationExtension
    {
        public static void AddServiceRegistration(this IServiceCollection services)
        {
            services.AddSingleton<IDirectoryFactory>(new DirectoryFactory());
            services.AddTransient<IIndexBuilder, CoursesIndexBuilder>();
            services.AddTransient<ISearchManager, CoursesSearchManager>();
            services.AddHttpClient<ISkillsEnglandService, SkillsEnglandService>();
            services.AddTeamsNotification();
            services.AddTransient<IStandardsImportService, StandardsImportService>();
            services.AddTransient<IStandardsService, StandardsService>();
            services.AddTransient<IStandardsSortOrderService, StandardsSortOrderService>();
            services.AddTransient<ILarsPageParser, LarsPageParser>();
            services.AddTransient<ILevelsService, LevelsService>();
            services.AddTransient<IZipArchiveHelper, ZipArchiveHelper>();
            services.AddTransient<ILarsDataImportService, LarsDataImportService>();
            services.AddTransient<IFrameworksImportService, FrameworksImportService>();
            services.AddTransient<IJsonFileHelper, JsonFileHelper>();
            services.AddTransient<IFrameworksService, FrameworksService>();
            services.AddTransient<IRouteService, RouteService>();
            services.AddTransient<ICoursesCacheService, CoursesCacheService>();
            services.AddHttpClient<IQualificationSectorSubjectAreaService, QualificationSectorSubjectAreaService>();

            services.AddHttpClient<IDataDownloadService, DataDownloadService>();

            AddDatabaseRegistrations(services);
        }

        public const string SharePointCredentialKey = "SharePoint";

        public static void AddTeamsNotification(this IServiceCollection services)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.TryAddSingleton<IKeyVaultSecretClient, AzureKeyVaultSecretClient>();
            services.AddSingleton<SharePointClientSecretHolder>();
            services.AddHostedService<SharePointClientSecretLoader>();

            // keyed so it never competes with the unkeyed TokenCredential used for database access
            services.TryAddKeyedSingleton<TokenCredential>(SharePointCredentialKey, (serviceProvider, _) => CreateSharePointCredential(serviceProvider));

            services.AddHttpClient<IReportStore, SharePointReportStore>()
                .AddTypedClient<IReportStore>((httpClient, serviceProvider) => new SharePointReportStore(
                    httpClient,
                    serviceProvider.GetRequiredKeyedService<TokenCredential>(SharePointCredentialKey),
                    serviceProvider.GetRequiredService<IOptions<TeamsNotificationConfiguration>>()));

            // the webhook URL contains a secret in its query string, so HttpClient request logging is removed
            services.AddHttpClient<ITeamsWebhookClient, TeamsWebhookClient>()
                .RemoveAllLoggers();

            services.AddTransient<IImportNotificationService, TeamsImportNotificationService>();
        }

        private static TokenCredential CreateSharePointCredential(IServiceProvider serviceProvider)
        {
            var configuration = serviceProvider
                .GetRequiredService<IOptions<TeamsNotificationConfiguration>>()
                .Value;

            var keyVaultConfiguration = configuration.SharePointClientSecretConfiguration;
            var secret = serviceProvider.GetRequiredService<SharePointClientSecretHolder>().Value;
            var crossTenantSettings = new[]
            {
                configuration.SharePointTenantId,
                configuration.SharePointClientId,
                keyVaultConfiguration?.KeyVaultIdentifier,
                keyVaultConfiguration?.KeyVaultSecretName,
                secret
            };
            var hasCrossTenantSetting = Array.Exists(crossTenantSettings, value => !string.IsNullOrWhiteSpace(value));

            if (!hasCrossTenantSetting)
            {
                return new DefaultAzureCredential();
            }

            if (Array.Exists(crossTenantSettings, value => string.IsNullOrWhiteSpace(value)))
            {
                // deferred to token acquisition so a bad configuration cannot stop the import service being constructed
                return new MisconfiguredTokenCredential(
                    "SharePointTenantId, SharePointClientId and SharePointClientSecretConfiguration:KeyVaultIdentifier and KeyVaultSecretName must all be configured for cross-tenant SharePoint access, and the secret must be loaded.");
            }

            return new ClientSecretCredential(
                configuration.SharePointTenantId,
                configuration.SharePointClientId,
                secret);
        }

        private static void AddDatabaseRegistrations(IServiceCollection services)
        {
            services.AddTransient<IStandardImportRepository, StandardImportRepository>();
            services.AddTransient<IStandardRepository, StandardRepository>();
            services.AddTransient<IImportAuditRepository, ImportAuditRepository>();
            services.AddTransient<IApprenticeshipFundingImportRepository, ApprenticeshipFundingImportRepository>();
            services.AddTransient<IApprenticeshipFundingRepository, ApprenticeshipFundingRepository>();
            services.AddTransient<ILarsStandardImportRepository, LarsStandardImportRepository>();
            services.AddTransient<ILarsStandardRepository, LarsStandardRepository>();
            services.AddTransient<IFrameworkRepository, FrameworkRepository>();
            services.AddTransient<IFrameworkImportRepository, FrameworkImportRepository>();
            services.AddTransient<IFrameworkFundingImportRepository, FrameworkFundingImportRepository>();
            services.AddTransient<IFrameworkFundingRepository, FrameworkFundingRepository>();
            services.AddTransient<IFundingImportRepository, FundingImportRepository>();
            services.AddTransient<ISectorSubjectAreaTier2Repository, SectorSubjectAreaTier2Repository>();
            services.AddTransient<ISectorSubjectAreaTier2ImportRepository, SectorSubjectAreaTier2ImportRepository>();
            services.AddTransient<ISectorSubjectAreaTier1ImportRepository, SectorSubjectAreaTier1ImportRepository>();
            services.AddTransient<ISectorSubjectAreaTier1Repository, SectorSubjectAreaTier1Repository>();
            services.AddTransient<IRouteRepository, RouteRepository>();
            services.AddTransient<IRouteImportRepository, RouteImportRepository>();
        }
    }
}
