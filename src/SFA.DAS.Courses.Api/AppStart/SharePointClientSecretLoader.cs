using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SFA.DAS.Courses.Domain.Configuration;

namespace SFA.DAS.Courses.Api.AppStart
{
    public sealed class SharePointClientSecretHolder
    {
        public string Value { get; set; }
    }

    public sealed class SharePointClientSecretLoader : IHostedService
    {
        private readonly TeamsNotificationConfiguration _configuration;
        private readonly SharePointClientSecretHolder _secretHolder;
        private readonly IKeyVaultSecretClient _secretClient;

        public SharePointClientSecretLoader(
            IOptions<TeamsNotificationConfiguration> options,
            SharePointClientSecretHolder secretHolder,
            IKeyVaultSecretClient secretClient)
        {
            _configuration = options.Value;
            _secretHolder = secretHolder;
            _secretClient = secretClient;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            var keyVaultConfiguration = _configuration.SharePointClientSecretConfiguration;
            var settings = new[]
            {
                _configuration.SharePointTenantId,
                _configuration.SharePointClientId,
                keyVaultConfiguration?.KeyVaultIdentifier,
                keyVaultConfiguration?.KeyVaultSecretName
            };
            var hasCrossTenantSetting = Array.Exists(settings, value => !string.IsNullOrWhiteSpace(value));

            if (!hasCrossTenantSetting)
            {
                return;
            }

            if (Array.Exists(settings, value => string.IsNullOrWhiteSpace(value)))
            {
                throw new InvalidOperationException(
                    "SharePointTenantId, SharePointClientId, SharePointClientSecretConfiguration:KeyVaultIdentifier and KeyVaultSecretName must all be configured for cross-tenant SharePoint access.");
            }

            var secret = await _secretClient.GetSecretAsync(
                keyVaultConfiguration.KeyVaultIdentifier,
                keyVaultConfiguration.KeyVaultSecretName,
                cancellationToken);

            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException("The SharePoint client secret retrieved from Key Vault is empty.");
            }

            _secretHolder.Value = secret;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
